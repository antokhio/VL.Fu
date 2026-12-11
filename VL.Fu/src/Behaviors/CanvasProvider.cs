using SkiaSharp;
using Stride.Core.Mathematics;
using VL.Core;
using VL.Core.Import;
using VL.Fu.Core.Base;
using VL.Fu.Core.Constants;
using VL.Fu.Core.Extensions;
using VL.Fu.Core.Interaction;
using VL.Fu.Core.Interaction.Recognizers;
using VL.Lib.IO;
using VL.Lib.IO.Notifications;
using VL.Lib.Reactive;
using VL.Model;
using VL.Skia;

namespace VL.Fu.Behaviors
{
    /// <summary>
    /// Makes the node it is attached to a pannable, zoomable view of its content: the right button drags to pan,
    /// the wheel zooms about the cursor, and two touches zoom about their center and pan with it.
    /// Connect a channel to <see cref="View"/> and apply it to the content node's transformation.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The content is the node's first child. Changes are applied about the content's transform origin, so the point under
    /// the cursor or the touches stays under them whatever origin the content has. The default origin, the top-left corner,
    /// doesn't move when the content grows; a ratio origin does, which shifts a zoomed view.
    /// </para>
    /// <para>
    /// The view only scales and translates, and the scale stays between the limits of <see cref="SetZoom"/>. With a
    /// <see cref="PanLimit"/> the visible area stays inside that area of the content, which is centered where it is smaller.
    /// A view set outside the limits stays where it is and can only move back towards them. The wheel bubbles from the node under the cursor,
    /// so an inner canvas or scroll view that takes it wins, and this canvas takes it even at a limit, so an outer one doesn't zoom instead.
    /// </para>
    /// <para>
    /// A pan and a pinch don't run together, and the wheel does nothing while either runs. When a pan or a pinch is cancelled,
    /// because another gesture took the pointer, Esc was pressed, the pointer was lost or the behavior was disabled,
    /// <see cref="View"/> returns to its value at the start of the gesture.
    /// </para>
    /// <para>
    /// The <c>Frame</c> and <c>FrameRegion</c> nodes of <see cref="CanvasProviderExtensions"/> move the view to show an area or a point
    /// of the content. The last call is applied on the next frame, within the zoom limits and the pan limit; it cancels a running pan
    /// or pinch, and works while the canvas is disabled.
    /// </para>
    /// </remarks>
    [ProcessNode(Name = "CanvasProvider (Behavior)", HasStateOutput = true, FragmentSelection = FragmentSelection.Explicit)]
    public sealed class CanvasProvider : NodeBase, IBehavior, IFrameReceiver
    {
        private readonly DragGestureRecognizer _pan = new();
        private readonly PinchGestureRecognizer _pinch = new();
        private readonly int[] _pointers = new int[2];

        private IChannel<Matrix>? _view = null;
        private float _zoomMin = 0.1f;
        private float _zoomMax = 10f;
        private float _wheelStep = 1.2f;
        private Optional<RectangleF> _panLimit;
        private bool _enabled = true;

        private bool _panGranted = false;
        private bool _pinchGranted = false;
        private int? _owedRelease = null;
        private int? _owedSecond = null;
        private Matrix _viewAtStart = Matrix.Identity;
        private Vector2 _pivotAtStart = Vector2.Zero;
        private ContentFrame? _frameAtStart = null;
        private SKMatrix _panWindowToNode = SKMatrix.Identity;
        private Vector2 _panPressInWindow = Vector2.Zero;
        private Vector2 _panLastInWindow = Vector2.Zero;
        private SKMatrix _pinchParentToNode = SKMatrix.Identity;
        private IInteractive? _gestureNode = null;
        private FrameRequest? _frameRequest = null;

        [Fragment]
        public CanvasProvider([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
            : base(nodeContext)
        {
            _pan.SetButtons(MouseButtons.Right);
        }

        /// <summary>
        /// The content's transformation: how far it is panned and zoomed, about its transform origin.
        /// </summary>
        public IChannel<Matrix>? View => _view;

        /// <summary>
        /// Connects the channel that holds the view. Changing it during a pan or a pinch cancels the gesture,
        /// which writes the value at its start to the previous channel.
        /// </summary>
        [Fragment(Order = PinOrder.Behavior)]
        public void SetView(IChannel<Matrix>? view)
        {
            if (ReferenceEquals(view, _view))
                return;

            CancelGesture();
            _view = view;
        }

        /// <summary>
        /// The buttons that pan.
        /// </summary>
        public MouseButtons PanButtons => _pan.Buttons;

        /// <summary>
        /// Sets the mouse buttons that pan; <see cref="MouseButtons.None"/> turns panning with the mouse off.
        /// Touches don't pan alone: two of them pan through the pinch. Applies from the next press.
        /// </summary>
        [Fragment(Order = PinOrder.Behavior)]
        public void SetPan(MouseButtons buttons = MouseButtons.Right) => _pan.SetButtons(buttons);

        /// <summary>
        /// The smallest scale of <see cref="View"/>.
        /// </summary>
        public float ZoomMin => _zoomMin;

        /// <summary>
        /// The largest scale of <see cref="View"/>.
        /// </summary>
        public float ZoomMax => _zoomMax;

        public float WheelStep => _wheelStep;

        /// <summary>
        /// Sets the smallest and the largest scale, and the factor one wheel notch zooms by; a step of 1 turns zooming with
        /// the wheel off. Limits that aren't positive finite numbers, a minimum above the maximum, or a step that isn't
        /// a positive finite number are reported, and the call is ignored.
        /// </summary>
        [Fragment(Order = PinOrder.Behavior)]
        public void SetZoom(float zoomMin = 0.1f, float zoomMax = 10f, float wheelStep = 1.2f)
        {
            if (zoomMin == _zoomMin && zoomMax == _zoomMax && wheelStep == _wheelStep)
                return;

            if (!IsPositive(zoomMin) || !IsPositive(zoomMax) || zoomMin > zoomMax || !IsPositive(wheelStep))
            {
                this.LogWarning(
                    $"Zoom needs 0 < Zoom Min ≤ Zoom Max and a positive Wheel Step, all finite, got {zoomMin}, {zoomMax} and {wheelStep}. It is ignored."
                );
                return;
            }

            _zoomMin = zoomMin;
            _zoomMax = zoomMax;
            _wheelStep = wheelStep;
        }

        /// <summary>
        /// The area of the content, in the content's own space, the view doesn't show past. Unlimited without a value.
        /// </summary>
        public Optional<RectangleF> PanLimit => _panLimit;

        /// <summary>
        /// Sets the area of the content, in the content's own space, that the view doesn't show past: a pan, a pinch or the wheel
        /// stops where an edge of the area meets the same edge of this node's visible area. On an axis where the area is smaller
        /// than the visible area, the area is centered and doesn't pan. Without a value the view pans freely.
        /// An area that isn't finite or has a negative size is reported, and the call is ignored.
        /// </summary>
        [Fragment(Order = PinOrder.Behavior)]
        public void SetPanLimit(Optional<RectangleF> panLimit = default)
        {
            if (panLimit.HasValue == _panLimit.HasValue && (!panLimit.HasValue || panLimit.Value == _panLimit.Value))
                return;

            if (panLimit.HasValue && !IsValidArea(panLimit.Value))
            {
                this.LogWarning(
                    $"Pan Limit needs a finite area with a size of 0 or more, got {panLimit.Value}. It is ignored."
                );
                return;
            }

            _panLimit = panLimit;
        }

        public bool Enabled => _enabled;

        /// <summary>
        /// Disabling cancels a pan or a pinch at once, writing the view at its start, and lets go of the pointers with the next
        /// notification of one of them the node receives.
        /// </summary>
        [Fragment(Order = PinOrder.Enabled)]
        public void SetEnabled(bool enabled = true)
        {
            if (enabled == _enabled)
                return;

            if (!enabled)
                CancelGesture();

            _enabled = enabled;
        }

        bool IFrameReceiver.WantsFrame => _frameRequest.HasValue;

        /// <summary>
        /// Stores <paramref name="request"/> to be applied on the next frame, replacing one that is still pending,
        /// and cancels a running pan or pinch like <see cref="SetView"/>. The extensions in <see cref="CanvasProviderExtensions"/>
        /// validate the request before they call this.
        /// </summary>
        internal void RequestFrame(FrameRequest request)
        {
            CancelGesture();
            _frameRequest = request;
        }

        public bool Notify(INotification notification, CallerInfo caller)
        {
            SettleOwed(notification);

            // Framing works while disabled: Enabled only turns user input off.
            if (notification is FrameNotification)
            {
                ApplyFrameRequest(notification);
                return false;
            }

            if (!_enabled)
                return false;

            switch (notification)
            {
                case PointerCaptureNotification capture when capture.Grants(this):
                    return capture.Claim.Kind == GestureKind.Pinch ? OnPinchGranted(capture) : OnPanGranted(capture);
                case PointerCancelNotification cancel:
                    OnCancelled(cancel);
                    return false;
            }

            if (!PointerInput.TryRead(notification, out var sample))
                return false;

            if (sample.Kind == PointerSampleKind.Wheel)
                return OnWheel(notification, in sample);

            // The mouse pans and touches pinch (D5): a touch is the left button, which belongs to selection and items.
            return sample.PointerId == PointerIds.Mouse
                ? OnPanSample(notification, in sample)
                : OnPinchSample(notification, in sample);
        }

        private bool OnPinchSample(INotification notification, in PointerSample sample)
        {
            var pinch = _pinch.Process(in sample);
            switch (pinch.Phase)
            {
                case PinchPhase.Pressed:
                    if (!TryFreezeParentToNode(in sample))
                        _pinch.Cancel();
                    return false;
                case PinchPhase.Paired:
                case PinchPhase.Started:
                    if (_panGranted)
                    {
                        // The mouse pans: the touches don't zoom until it lets go (D4).
                        _pinch.Cancel();
                        return false;
                    }

                    if (pinch.Phase == PinchPhase.Started)
                    {
                        _pointers[0] = pinch.FirstPointerId;
                        _pointers[1] = pinch.SecondPointerId;
                        notification.RequestPointerCapture(this, GestureKind.Pinch, _pointers);
                    }
                    return false;
                case PinchPhase.Moved when _pinchGranted:
                    PublishPinch(notification, in pinch);
                    return true;
                case PinchPhase.Ended when _pinchGranted:
                    _pinchGranted = false;
                    PublishPinch(notification, in pinch);
                    // The other touch is still down, but this pinch is over: let it go back to the nodes it was pressed on.
                    notification.ReleasePointerCapture(this);
                    return true;
                default:
                    return false;
            }
        }
        private bool OnPanSample(INotification notification, in PointerSample sample)
        {
            var pan = _pan.Process(in sample);
            switch (pan.Phase)
            {
                case DragPhase.Pressed:
                    if (sample.WindowToNode is not { } windowToNode)
                    {
                        _pan.Cancel();
                        return false;
                    }

                    _panWindowToNode = windowToNode;
                    _panPressInWindow = sample.PositionInWindow;
                    _panLastInWindow = sample.PositionInWindow;
                    return false;
                case DragPhase.Started:
                    _panLastInWindow = sample.PositionInWindow;
                    if (_pinchGranted)
                    {
                        _pan.Cancel();
                        return false;
                    }

                    notification.RequestPointerCapture(this, GestureKind.Drag);
                    return false;
                case DragPhase.Moved when _panGranted:
                    _panLastInWindow = sample.PositionInWindow;
                    PublishPan(notification);
                    return true;
                case DragPhase.Ended when _panGranted:
                    _panLastInWindow = sample.PositionInWindow;
                    _panGranted = false;
                    PublishPan(notification);
                    return true;
                default:
                    return false;
            }
        }

        private bool OnPanGranted(PointerCaptureNotification capture)
        {
            if (_pan.Current.Phase is not (DragPhase.Started or DragPhase.Moved) || _pinchGranted || !TryFreeze(capture))
            {
                // The pan was cancelled after it asked, or a pinch runs: the pointer is of no use.
                capture.ReleasePointerCapture(this);
                _pan.Cancel();
                return false;
            }

            _panGranted = true;
            PublishPan(capture);
            return true;
        }

        private bool OnPinchGranted(PointerCaptureNotification capture)
        {
            var current = _pinch.Current;
            if (current.Phase is not (PinchPhase.Started or PinchPhase.Moved) || _panGranted || !TryFreeze(capture))
            {
                // The pinch was cancelled after it asked, or a pan runs: the touches are of no use.
                capture.ReleasePointerCapture(this);
                _pinch.Cancel();
                return false;
            }

            _pinchGranted = true;
            PublishPinch(capture, in current);
            return true;
        }

        /// <summary>
        /// A vertical notch zooms about the cursor. Processed even at a limit or during a pan or a pinch, so an outer canvas
        /// doesn't zoom instead.
        /// </summary>
        private bool OnWheel(INotification notification, in PointerSample sample)
        {
            var notches = sample.WheelDelta.Y;
            if (notches == 0f || _wheelStep == 1f)
                return false;

            if (_panGranted || _pinchGranted)
                return true;

            if (!sample.TryGetPositionInNode(out var cursorInNode))
                return false;

            var view = _view?.Value ?? Matrix.Identity;
            var factor = ClampFactor(GestureMath.ScaleOf(in view), MathF.Pow(_wheelStep, notches));
            var delta = SKMatrix
                .CreateTranslation(cursorInNode.X, cursorInNode.Y)
                .PreConcat(SKMatrix.CreateScale(factor, factor))
                .PreConcat(SKMatrix.CreateTranslation(-cursorInNode.X, -cursorInNode.Y));

            var zoomed = GestureMath.ComposeAboutPivot(in view, PivotOfContent(sample.Node), in delta);
            WriteView(notification, sample.Node, LimitPan(zoomed, view, FrameOf(sample.Node)));
            return true;
        }

        /// <summary>
        /// Translates by the pointer's offset since the press, in the node's space. A translation needs no pivot compensation.
        /// </summary>
        private void PublishPan(INotification notification)
        {
            var offsetInNode =
                GestureMath.Map(in _panWindowToNode, _panLastInWindow) - GestureMath.Map(in _panWindowToNode, _panPressInWindow);

            var panned = _viewAtStart * Matrix.Translation(offsetInNode.X, offsetInNode.Y, 0f);
            WriteView(notification, _gestureNode, LimitPan(panned, _viewAtStart, _frameAtStart));
        }

        /// <summary>
        /// Scales about the center at pairing and moves it to the current center, both in the node's space:
        /// <c>T(center) · S(k) · T(−centerAtPair)</c>. The rotation is ignored.
        /// </summary>
        private void PublishPinch(INotification notification, in PinchGestureState pinch)
        {
            var centerInNode = GestureMath.Map(in _pinchParentToNode, pinch.CenterInParent);
            var atPairInNode = GestureMath.Map(in _pinchParentToNode, pinch.CenterInParent - pinch.TranslationInParent);
            var factor = ClampFactor(GestureMath.ScaleOf(in _viewAtStart), pinch.Scale);
            var delta = SKMatrix
                .CreateTranslation(centerInNode.X, centerInNode.Y)
                .PreConcat(SKMatrix.CreateScale(factor, factor))
                .PreConcat(SKMatrix.CreateTranslation(-atPairInNode.X, -atPairInNode.Y));

            var pinched = GestureMath.ComposeAboutPivot(in _viewAtStart, _pivotAtStart, in delta);
            WriteView(notification, _gestureNode, LimitPan(pinched, _viewAtStart, _frameAtStart));
        }

        /// <summary>
        /// Applies the pending frame request with the layout of the node <paramref name="notification"/> came through, cancelling
        /// a gesture that started since the request. A canvas without content keeps the request for a later frame.
        /// </summary>
        private void ApplyFrameRequest(INotification notification)
        {
            if (_frameRequest is not { } request)
                return;

            if (notification.Sender is not FuNotificationSender { Node: var node } || FrameOf(node) is not { } frame)
                return;

            _frameRequest = null;
            CancelGesture();
            WriteView(notification, node, FramedView(in request, in frame));
        }

        /// <summary>
        /// Writes <paramref name="view"/> when it changes and hands the content's new mapping to a <see cref="SelectionProvider"/>
        /// on <paramref name="node"/>, so its bounds move with the camera before the patch applies the view.
        /// <paramref name="via"/> is the notification this node is receiving, or null from a setter.
        /// </summary>
        private void WriteView(INotification? via, IInteractive? node, Matrix view)
        {
            if (_view is not { } channel || channel.Value == view)
                return;

            channel.EnsureValue(view);
            if (node is null || FrameOf(node) is not { } frame)
                return;

            var contentToNode = frame.ContentToNode(in view);
            var behaviors = node.Behaviors;
            for (var i = 0; i < behaviors.Count; i++)
            {
                if (behaviors[i] is SelectionProvider selection)
                    selection.OnViewWritten(via, node, contentToNode);
            }
        }

        /// <summary>
        /// The view that shows the centre of the request's area at the centre of the visible area, scaled to the request's zoom
        /// or to fit the area inside the padding, within the zoom limits and moved inside <see cref="PanLimit"/>.
        /// </summary>
        /// <remarks>
        /// The content maps into this node's space as <c>q → Q + s·(q − P) + t</c>, so the area's centre <c>c</c> lands on
        /// the visible area's centre <c>k</c> with <c>t = k − Q − s·(c − P)</c>.
        /// </remarks>
        private Matrix FramedView(in FrameRequest request, in ContentFrame frame)
        {
            var area = request.Area;
            var visible = frame.Visible;
            float scale;
            if (!float.IsNaN(request.Zoom))
            {
                scale = request.Zoom;
            }
            else if (area.Width > 0f || area.Height > 0f)
            {
                scale = float.PositiveInfinity;
                if (area.Width > 0f)
                    scale = MathF.Min(scale, Room(visible.Width, request.Padding) / area.Width);
                if (area.Height > 0f)
                    scale = MathF.Min(scale, Room(visible.Height, request.Padding) / area.Height);
            }
            else
            {
                var current = _view!.Value;
                scale = GestureMath.ScaleOf(in current);
                if (!IsPositive(scale))
                    scale = 1f;
            }

            scale = Math.Clamp(scale, _zoomMin, _zoomMax);

            var center = new Vector2(area.X + area.Width / 2f, area.Y + area.Height / 2f);
            var visibleCenter = new Vector2(visible.X + visible.Width / 2f, visible.Y + visible.Height / 2f);
            var t = visibleCenter - frame.PivotInNode - scale * (center - frame.PivotInContent);
            var view = Matrix.Scaling(scale, scale, 1f) * Matrix.Translation(t.X, t.Y, 0f);
            return LimitPan(view, null, frame);
        }

        /// <summary>
        /// What is left of <paramref name="extent"/> inside <paramref name="padding"/> on both sides, or the whole extent
        /// when the padding leaves nothing: the area is fitted without it rather than not at all.
        /// </summary>
        private static float Room(float extent, float padding)
        {
            var inside = extent - 2f * padding;
            return inside > 0f ? inside : extent;
        }

        /// <summary>
        /// <paramref name="view"/> moved the least so that <see cref="PanLimit"/> covers the visible area, or centered on an axis
        /// where it is smaller. As much as <paramref name="reference"/>, the view the gesture started from, already shows past it
        /// is tolerated, so a view set outside doesn't jump and can only move back. Without a reference nothing is tolerated.
        /// </summary>
        private Matrix LimitPan(Matrix view, Matrix? reference, ContentFrame? frame)
        {
            if (!_panLimit.HasValue || frame is not { } f)
                return view;

            var limit = _panLimit.Value;
            var (low, high) = ShiftRange(in view, in f, limit);
            var (referenceLow, referenceHigh) = reference is { } r ? ShiftRange(in r, in f, limit) : (Vector2.Zero, Vector2.Zero);
            var shift = new Vector2(
                Shift(low.X, high.X, referenceLow.X, referenceHigh.X),
                Shift(low.Y, high.Y, referenceLow.Y, referenceHigh.Y)
            );

            view.M41 += shift.X;
            view.M42 += shift.Y;
            return view;
        }

        /// <summary>
        /// The smallest shift within [<paramref name="low"/>, <paramref name="high"/>], widened by the shift the reference would
        /// need, so the view is held no tighter than where the gesture started. 0 when any of them isn't finite.
        /// </summary>
        private static float Shift(float low, float high, float referenceLow, float referenceHigh)
        {
            if (!float.IsFinite(low) || !float.IsFinite(high) || !float.IsFinite(referenceLow) || !float.IsFinite(referenceHigh))
                return 0f;

            var owed = Math.Clamp(0f, referenceLow, referenceHigh);
            return Math.Clamp(0f, low - MathF.Max(0f, owed), high - MathF.Min(0f, owed));
        }

        /// <summary>
        /// The shifts, in this node's space, that make the limit shown by <paramref name="view"/> cover the visible area on each axis:
        /// a range where the limit is larger, the one shift that centers it where it is smaller.
        /// </summary>
        private static (Vector2 Low, Vector2 High) ShiftRange(in Matrix view, in ContentFrame frame, RectangleF limit)
        {
            var contentToNode = frame.ContentToNode(in view);
            var shown = contentToNode.MapRect(new SKRect(limit.Left, limit.Top, limit.Right, limit.Bottom));
            var visible = frame.Visible;

            var (lowX, highX) = AxisRange(shown.Left, shown.Right, visible.Left, visible.Right);
            var (lowY, highY) = AxisRange(shown.Top, shown.Bottom, visible.Top, visible.Bottom);
            return (new Vector2(lowX, lowY), new Vector2(highX, highY));
        }

        /// <remarks>
        /// The range is inverted exactly when the limit is smaller, so that is what decides: comparing the widths separately can
        /// disagree by a rounding error when the limit just fits, as after framing it, and leave an inverted range.
        /// </remarks>
        private static (float Low, float High) AxisRange(float shownFrom, float shownTo, float visibleFrom, float visibleTo)
        {
            var low = visibleTo - shownTo;
            var high = visibleFrom - shownFrom;
            if (low > high)
            {
                var center = (low + high) / 2f;
                return (center, center);
            }

            return (low, high);
        }

        /// <summary>
        /// The factor that takes <paramref name="scale"/> by <paramref name="factor"/> but not past the limits, which widen to
        /// include <paramref name="scale"/>, so a view outside them doesn't jump. 1 for a view that doesn't scale.
        /// </summary>
        private float ClampFactor(float scale, float factor)
        {
            if (!IsPositive(scale) || !float.IsFinite(factor))
                return 1f;

            var lowest = MathF.Min(_zoomMin, scale);
            var highest = MathF.Max(_zoomMax, scale);
            return Math.Clamp(scale * factor, lowest, highest) / scale;
        }

        /// <summary>
        /// A gesture that published resets, unless this behavior is a member of the claim. A pending one resets unless a weaker
        /// gesture holds the pointer, so a pinch waiting for its second touch survives a child's drag.
        /// </summary>
        private void OnCancelled(PointerCancelNotification cancel)
        {
            if (cancel.IsMember(this))
                return;

            var pan = _pan.Current;
            var panTracks = pan.Phase != DragPhase.Idle && pan.PointerId == cancel.PointerId;
            var pinchTracks = PinchTracks(cancel.PointerId);
            if ((panTracks && _panGranted) || (pinchTracks && _pinchGranted))
            {
                // The claim was taken away or ended, so there is nothing to let go.
                Reset(owesRelease: false, cancel);
                return;
            }

            if (panTracks && !cancel.SparesPending(GestureKind.Drag))
                _pan.Cancel();

            if (pinchTracks && !cancel.SparesPending(GestureKind.Pinch))
                _pinch.Cancel();
        }

        private bool PinchTracks(int pointerId)
        {
            var current = _pinch.Current;
            return current.Phase switch
            {
                PinchPhase.Idle => false,
                PinchPhase.Pressed => current.FirstPointerId == pointerId,
                _ => current.FirstPointerId == pointerId || current.SecondPointerId == pointerId,
            };
        }

        /// <summary>
        /// Cancels the gesture from a setter, which has no notification to let go of the pointers with.
        /// The release is owed until the next notification of one of them.
        /// </summary>
        private void CancelGesture() => Reset(owesRelease: true);

        /// <summary>
        /// Returns to idle. A gesture that published writes the view it started from.
        /// </summary>
        /// <param name="via">The notification this node is receiving, or null from a setter.</param>
        private void Reset(bool owesRelease, INotification? via = null)
        {
            if (_panGranted || _pinchGranted)
            {
                if (owesRelease)
                {
                    var pinch = _pinch.Current;
                    _owedRelease = _pinchGranted ? pinch.FirstPointerId : _pan.Current.PointerId;
                    _owedSecond = _pinchGranted ? pinch.SecondPointerId : null;
                }

                WriteView(via, _gestureNode, _viewAtStart);
            }

            _panGranted = false;
            _pinchGranted = false;
            _pan.Cancel();
            _pinch.Cancel();
        }

        // A pinch's claim holds both touches, so releasing through either of them lets go of both.
        private void SettleOwed(INotification notification)
        {
            if (_owedRelease is not { } first || !PointerIds.TryGet(notification, out var id))
                return;

            if (id != first && id != _owedSecond)
                return;

            _owedRelease = null;
            _owedSecond = null;
            notification.ReleasePointerCapture(this);
        }

        /// <summary>
        /// Remembers the view and the content's pivot the granted gesture starts from.
        /// </summary>
        private bool TryFreeze(PointerCaptureNotification capture)
        {
            if (capture.Sender is not FuNotificationSender { Node: var node })
                return false;

            _gestureNode = node;
            _viewAtStart = _view?.Value ?? Matrix.Identity;
            _pivotAtStart = PivotOfContent(node);
            _frameAtStart = FrameOf(node);
            return true;
        }

        /// <summary>
        /// The pinch measures in the parent's space frozen at the first press; the view works in the node's own space.
        /// </summary>
        private bool TryFreezeParentToNode(in PointerSample sample)
        {
            if (
                sample.WindowToNode is not { } windowToNode
                || sample.WindowToParent is not { } windowToParent
                || !windowToParent.TryInvert(out var parentToWindow)
            )
                return false;

            _pinchParentToNode = windowToNode.PreConcat(parentToWindow);
            return true;
        }

        /// <summary>
        /// The pivot of the first child, the content, in this node's space; the origin without one.
        /// </summary>
        private static Vector2 PivotOfContent(IInteractive node)
        {
            var children = node.Children;
            return children.Count > 0 && children[0] is IInteractionNode content ? content.TransformPivotInParent : Vector2.Zero;
        }

        /// <summary>
        /// Where the content's pivot is in this node's space and in the content's own, and the area of this node that shows the
        /// content: its padding box when it clips, otherwise its box. Null without content.
        /// </summary>
        private static ContentFrame? FrameOf(IInteractive node)
        {
            var children = node.Children;
            if (node is not IInteractionNode viewport || children.Count == 0 || children[0] is not IInteractionNode content)
                return null;

            var box = content.BoxInParent;
            var pivot = content.TransformPivotInParent;
            var own = viewport.BoxInParent;
            var visible = viewport.ClipArea ?? new RectangleF(0f, 0f, own.Width, own.Height);
            return new ContentFrame(pivot, pivot - new Vector2(box.X, box.Y), visible);
        }

        internal static bool IsPositive(float value) => float.IsFinite(value) && value > 0f;

        internal static bool IsValidArea(RectangleF area) =>
            float.IsFinite(area.X)
            && float.IsFinite(area.Y)
            && float.IsFinite(area.Width)
            && float.IsFinite(area.Height)
            && area.Width >= 0f
            && area.Height >= 0f;

        /// <summary>
        /// The geometry <see cref="PanLimit"/> is checked in. The content maps into this node's space as
        /// <c>T(PivotInNode) · View · T(−PivotInContent)</c>.
        /// </summary>
        private readonly record struct ContentFrame(Vector2 PivotInNode, Vector2 PivotInContent, RectangleF Visible)
        {
            public SKMatrix ContentToNode(in Matrix view) =>
                SKMatrix
                    .CreateTranslation(PivotInNode.X, PivotInNode.Y)
                    .PreConcat(view.ToSKMatrix())
                    .PreConcat(SKMatrix.CreateTranslation(-PivotInContent.X, -PivotInContent.Y));
        }

        /// <summary>
        /// What a framing call asks for: an area of the content, in its own space, to centre in the visible area,
        /// and the scale to show it at.
        /// </summary>
        /// <param name="Padding">Kept free on every side of a fitted area, in this node's units.</param>
        /// <param name="Zoom">The scale of the view; NaN fits the area inside the padding instead.</param>
        internal readonly record struct FrameRequest(RectangleF Area, float Padding, float Zoom)
        {
            public static FrameRequest Fit(RectangleF area, float padding) => new(area, padding, float.NaN);

            public static FrameRequest At(Vector2 center, float zoom) => new(new RectangleF(center.X, center.Y, 0f, 0f), 0f, zoom);
        }
    }
}
