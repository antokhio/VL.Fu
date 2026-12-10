using System.Reactive;
using System.Runtime.CompilerServices;
using SkiaSharp;
using Stride.Core.Mathematics;
using VL.Core;
using VL.Core.Import;
using VL.Fu.Core.Base;
using VL.Fu.Core.Constants;
using VL.Fu.Core.Interaction;
using VL.Fu.Core.Interaction.Recognizers;
using VL.Fu.Core.Tree;
using VL.Lib.Collections;
using VL.Lib.IO;
using VL.Lib.IO.Notifications;
using VL.Lib.Reactive;
using VL.Model;
using VL.Skia;

namespace VL.Fu.Behaviors
{
    /// <summary>
    /// How many items of a <see cref="SelectionProvider"/> the user can select.
    /// </summary>
    public enum SelectionMode
    {
        /// <summary>
        /// One item at a time: Shift and Ctrl replace the selection like a plain press, and there is no marquee.
        /// </summary>
        Single,

        /// <summary>
        /// Any number of items: Shift adds, Ctrl toggles, and dragging on the background draws a marquee.
        /// </summary>
        Multi,
    }

    /// <summary>
    /// Makes the node it is attached to a selection scope: the <see cref="SelectableBehavior"/> items below it select together,
    /// and its own background clears the selection on a click and draws a marquee on a drag.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The provider stores no selection: each item's <c>IsSelected</c> channel is the truth. To change it, the provider sends a
    /// <see cref="SelectionNotification"/> request into its subtree. When the request reaches it, it asks its items for their channels,
    /// decides the change, and writes every deselect before any select, so an observer never sees the old and the new selection at once.
    /// Items of a nested provider stay out of it.
    /// </para>
    /// <para>
    /// A drag on the background that starts outside <see cref="SelectionBounds"/> draws a marquee, and so does one that starts on an item
    /// nothing on which drags with that button (see <see cref="SelectableBehavior"/>); a deeper drag that asks for the pointer
    /// at the same move wins. It asks for the pointer when
    /// it passes the threshold and, once granted, writes <see cref="MarqueeRect"/>. While it is drawn, the outermost items it fully
    /// contains are selected: an item inside it hides the items below it that are inside too, in every mode. Shift adds them, Ctrl
    /// flips them, and neither deselects anything else. Each move decides against the selection the marquee started from and writes
    /// only what changed, every deselect before any select. On release <see cref="MarqueeRect"/> returns to no value and the
    /// selection stays; a cancelled marquee writes back the selection it started from.
    /// </para>
    /// <para>
    /// A click on the background deselects every item the provider reaches, then fires <see cref="OnSelectionClear"/>, also when
    /// nothing changed. Items that aren't displayed aren't reached and keep their state, so a host that selects them elsewhere,
    /// such as in an outliner, clears them from that event. A marquee never fires it.
    /// </para>
    /// <para>
    /// Likewise, every Replace the provider resolves, from a press or click on an item or from a <see cref="ContextMenuProvider"/>
    /// selecting the item under it, writes the channels it kept to <see cref="OnSelectionReplace"/>, also when nothing changed.
    /// The host keeps those and deselects the rest. Add, Toggle, Clear and the marquee don't write it.
    /// </para>
    /// <para>
    /// The selection holds one <see cref="SelectableBehavior.Kind"/>. A marquee keeps the outermost contained items of the selection's kind,
    /// where items of other kinds hide nothing. If none is contained, a plain marquee keeps the outermost contained items of the kind
    /// of the shallowest of them, front-most among equals; Shift and Ctrl keep none. Without kinds, every outermost item counts.
    /// </para>
    /// <para>
    /// A drag on the background that starts inside <see cref="SelectionBounds"/> moves the selected items together instead, with the same
    /// buttons, in both modes and whether the marquee is on or not. The items follow through their <see cref="MovableBehavior"/> or
    /// <see cref="TransformableBehavior"/>, see <see cref="GroupTransaction"/>. When no selected item has one, there is nothing to move,
    /// and the drag draws a marquee like one outside. Dragging a selected item moves the group the same way.
    /// </para>
    /// <para>
    /// Every group move, whoever drives it, is bracketed once here by <see cref="IsManipulating"/>, <see cref="OnManipulationStart"/>,
    /// <see cref="OnManipulationEnd"/> and <see cref="OnManipulationCancel"/>; the items' own brackets don't fire. It opens before
    /// any item writes a value, and closes once every item wrote its last or restored value: <see cref="IsManipulating"/> turns false,
    /// then the end or cancel fires. A marquee isn't bracketed.
    /// </para>
    /// <para>
    /// <see cref="SelectionBounds"/> and <see cref="MarqueeRect"/> are in this node's space, so their visuals are drawn on this node,
    /// outside a canvas's content, and keep their size at any zoom. The bounds are measured on every frame, after the patch applied
    /// its values, and after every change the provider makes, so a change the patch makes through an item's channel shows up with
    /// the next frame. While the group moves, the bounds are moved with the items in the same delivery, so the patch reads both
    /// together; with a rotation they are the box of the turned bounds until the frame measures them. When a
    /// <see cref="CanvasProvider"/> on this node writes its view, the bounds are mapped through the new view in the same delivery,
    /// so they move with the content; once the content shows the view, or after two frames, they are measured again.
    /// </para>
    /// </remarks>
    [ProcessNode(Name = "SelectionProvider (Behavior)", HasStateOutput = true, FragmentSelection = FragmentSelection.Explicit)]
    public sealed class SelectionProvider : NodeBase, IBehavior, IFrameReceiver
    {
        private readonly ClickGestureRecognizer _click = new();
        private readonly DragGestureRecognizer _drag = new();

        private IChannel<Optional<RectangleF>>? _selectionBounds = null;
        private IChannel<Optional<RectangleF>>? _marqueeRect = null;
        private IChannel<bool>? _isManipulating = null;
        private IChannel<Unit>? _onManipulationStart = null;
        private IChannel<Unit>? _onManipulationEnd = null;
        private IChannel<Unit>? _onManipulationCancel = null;
        private IChannel<Unit>? _onSelectionClear = null;
        private IChannel<IReadOnlyList<IChannel<bool>>>? _onSelectionReplace = null;
        private readonly GestureBracket _bracket = new();
        private SelectionMode _mode = SelectionMode.Multi;
        private bool _marqueeEnabled = true;
        private bool _enabled = true;

        private bool _granted = false;
        private int? _owedRelease = null;
        private SKMatrix _windowToNodeAtPress = SKMatrix.Identity;
        private Vector2 _marqueeStart = Vector2.Zero;
        private Vector2 _lastInWindow = Vector2.Zero;
        private INotification? _itemPress = null;
        private int _itemPressPointerId = 0;
        private bool _itemPressMarquee = false;

        private bool _groupDrag = false;
        private Vector2 _pressInWindow = Vector2.Zero;
        private GroupTransaction? _group = null;
        private GroupTransaction? _drive = null;
        private GroupTransaction? _owedGroupCancel = null;

        private Keys _lastModifiers = Keys.None;
        private readonly List<BaselineEntry> _baseline = new();
        private readonly Dictionary<(object Node, object? Channel), int> _baselineIndex = new(ItemKeyComparer.Instance);
        private bool _warnedInvalidBounds = false;
        private bool _warnedInvalidItemBounds = false;

        private GroupTransaction? _predicted = null;
        private RectangleF _boundsAtStart;
        private SKMatrix _windowToNodeAtStart = SKMatrix.Identity;
        private SKMatrix _nodeToWindowAtStart = SKMatrix.Identity;

        private SKMatrix? _viewContentToNode = null;
        private SKMatrix _contentAtView = SKMatrix.Identity;
        private int _framesSinceView = 0;

        [Fragment]
        public SelectionProvider([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
            : base(nodeContext) { }

        /// <summary>
        /// The bounds of the selected items in this node's space, or no value while nothing is selected.
        /// </summary>
        public IChannel<Optional<RectangleF>>? SelectionBounds => _selectionBounds;

        /// <summary>
        /// Connects the channel that receives the selection bounds. They are written with the next frame or selection change.
        /// </summary>
        [Fragment(Order = PinOrder.Behavior)]
        public void SetSelectionBounds(IChannel<Optional<RectangleF>>? selectionBounds)
        {
            if (ReferenceEquals(selectionBounds, _selectionBounds))
                return;

            _selectionBounds = selectionBounds;
        }

        /// <summary>
        /// The marquee being drawn, in this node's space, or no value while there is none.
        /// </summary>
        public IChannel<Optional<RectangleF>>? MarqueeRect => _marqueeRect;

        /// <summary>
        /// Connects the channel that receives the marquee. Changing it while a marquee is drawn cancels the marquee,
        /// which writes no value to the previous channel.
        /// </summary>
        [Fragment(Order = PinOrder.Behavior)]
        public void SetMarqueeRect(IChannel<Optional<RectangleF>>? marqueeRect)
        {
            if (ReferenceEquals(marqueeRect, _marqueeRect))
                return;

            CancelMarquee();
            _marqueeRect = marqueeRect;
        }

        /// <summary>
        /// True while the selected items are moved or transformed as a group, from the start of the gesture until every item
        /// wrote its last or restored value.
        /// </summary>
        public IChannel<bool>? IsManipulating => _isManipulating;

        /// <summary>
        /// Connects the channel that receives whether the group is manipulated. A group move that runs already closes on
        /// the channels it opened on.
        /// </summary>
        [Fragment(Order = PinOrder.Behavior)]
        public void SetIsManipulating(IChannel<bool>? isManipulating) => _isManipulating = isManipulating;

        /// <summary>
        /// Fires when a group move starts, after <see cref="IsManipulating"/> turned true and before any item writes a value.
        /// </summary>
        public IChannel<Unit>? OnManipulationStart => _onManipulationStart;

        /// <summary>
        /// Connects the channel that fires when a group move starts.
        /// </summary>
        [Fragment(Order = PinOrder.BehaviorEvent)]
        public void SetOnManipulationStart(
            [Pin(Visibility = PinVisibility.Optional)] IChannel<Unit>? onManipulationStart
        ) => _onManipulationStart = onManipulationStart;

        /// <summary>
        /// Fires when a group move ends, after every item wrote its last value and <see cref="IsManipulating"/> turned false.
        /// </summary>
        public IChannel<Unit>? OnManipulationEnd => _onManipulationEnd;

        /// <summary>
        /// Connects the channel that fires when a group move ends. A group move that runs already fires the previous channel.
        /// </summary>
        [Fragment(Order = PinOrder.BehaviorEvent)]
        public void SetOnManipulationEnd(
            [Pin(Visibility = PinVisibility.Optional)] IChannel<Unit>? onManipulationEnd
        ) => _onManipulationEnd = onManipulationEnd;

        /// <summary>
        /// Fires when a group move is cancelled, after every item wrote back its value at the start and
        /// <see cref="IsManipulating"/> turned false.
        /// </summary>
        public IChannel<Unit>? OnManipulationCancel => _onManipulationCancel;

        /// <summary>
        /// Connects the channel that fires when a group move is cancelled. A group move that runs already fires the previous channel.
        /// </summary>
        [Fragment(Order = PinOrder.BehaviorEvent)]
        public void SetOnManipulationCancel(
            [Pin(Visibility = PinVisibility.Optional)] IChannel<Unit>? onManipulationCancel
        ) => _onManipulationCancel = onManipulationCancel;

        /// <summary>
        /// Fires once for every background click this provider accepts as a Clear, after the items it reached were deselected
        /// and <see cref="SelectionBounds"/> was refreshed, even when nothing was selected.
        /// </summary>
        public IChannel<Unit>? OnSelectionClear => _onSelectionClear;

        /// <summary>
        /// Connects the channel that fires when a background click clears the selection. A host uses it to clear what the provider
        /// can't reach, such as items that aren't displayed. A marquee, even one that deselects everything, doesn't fire it.
        /// </summary>
        [Fragment(Order = PinOrder.BehaviorEvent)]
        public void SetOnSelectionClear(
            [Pin(Visibility = PinVisibility.Optional)] IChannel<Unit>? onSelectionClear
        ) => _onSelectionClear = onSelectionClear;

        /// <summary>
        /// Receives, for every Replace this provider resolves, the selection channels it kept: those of the item that was pressed,
        /// clicked or right-clicked, in the order the item offered them. It is written after every other item was deselected and
        /// <see cref="SelectionBounds"/> was refreshed, also when nothing changed, and not when the Replace kept no channel.
        /// </summary>
        public IChannel<IReadOnlyList<IChannel<bool>>>? OnSelectionReplace => _onSelectionReplace;

        /// <summary>
        /// Connects the channel that receives the channels a Replace kept. A host keeps those and deselects what the provider
        /// can't reach, such as items that aren't displayed. Add, Toggle, Clear and the marquee don't write it.
        /// </summary>
        [Fragment(Order = PinOrder.BehaviorEvent)]
        public void SetOnSelectionReplace(
            [Pin(Visibility = PinVisibility.Optional)] IChannel<IReadOnlyList<IChannel<bool>>>? onSelectionReplace
        ) => _onSelectionReplace = onSelectionReplace;

        public SelectionMode Mode => _mode;

        /// <summary>
        /// Sets how many items the user can select. Switching to <see cref="SelectionMode.Single"/> cancels a marquee and keeps
        /// the current selection: only the next user interaction reduces it to one item.
        /// </summary>
        [Fragment(Order = PinOrder.Behavior)]
        public void SetMode(SelectionMode mode = SelectionMode.Multi)
        {
            if (mode == _mode)
                return;

            if (!Enum.IsDefined(mode))
            {
                this.LogWarning($"Mode can't be {mode}. It is ignored.");
                return;
            }

            if (mode == SelectionMode.Single)
                CancelMarquee();

            _mode = mode;
        }

        /// <summary>
        /// Whether a drag on the background draws a marquee. Only in <see cref="SelectionMode.Multi"/>.
        /// </summary>
        public bool MarqueeEnabled => _marqueeEnabled;

        /// <summary>
        /// The buttons that draw a marquee; a touch counts as <see cref="MouseButtons.Left"/>.
        /// </summary>
        public MouseButtons MarqueeButtons => _drag.Buttons;

        /// <summary>
        /// Turns the marquee on or off and sets its buttons, which apply from the next press. Turning it off cancels a marquee.
        /// </summary>
        [Fragment(Order = PinOrder.Behavior)]
        public void SetMarquee(
            bool marquee = true,
            [Pin(Visibility = PinVisibility.Optional)] MouseButtons marqueeButtons = MouseButtons.Left
        )
        {
            if (marquee == _marqueeEnabled && marqueeButtons == _drag.Buttons)
                return;

            if (marquee && marqueeButtons == MouseButtons.None)
                this.LogWarning("The marquee buttons are None, so no marquee can be drawn.");

            if (!marquee)
                CancelMarquee();

            _marqueeEnabled = marquee;
            _drag.SetButtons(marqueeButtons);
        }

        public bool Enabled => _enabled;

        /// <summary>
        /// Disabling cancels a marquee or a group move at once and turns selection off for the items in this provider's scope.
        /// They don't fall through to a provider further up. A group move an item drives is cancelled with the next input of its pointer.
        /// </summary>
        [Fragment(Order = PinOrder.Enabled)]
        public void SetEnabled(bool enabled = true)
        {
            if (enabled == _enabled)
                return;

            if (!enabled)
            {
                _click.Cancel();
                Reset(null, owesRelease: true);
                _group?.MarkCancelled();
                _itemPress = null;
            }

            _enabled = enabled;
        }

        bool IFrameReceiver.WantsFrame => _enabled && (_selectionBounds is not null || _viewContentToNode is not null);

        public bool Notify(INotification notification, CallerInfo caller)
        {
            ReleaseOwedClaim(notification);

            // A group move closes with its end or cancel even when the provider was disabled in between.
            if (notification is GroupManipulationNotification group && ReferenceEquals(group.Transaction.Provider, this))
            {
                PredictBounds(group);
                return false;
            }

            if (!_enabled)
                return false;

            switch (notification)
            {
                case FrameNotification:
                    AgeView();
                    RefreshBounds(notification);
                    return false;
                case SelectionNotification selection:
                    if (ReferenceEquals(selection.Provider, this) && selection.Action is not (SelectionAction.CollectBounds or SelectionAction.CollectItems))
                    {
                        var resolved = Resolve(selection);
                        RefreshBounds(notification);
                        if (resolved is not null && selection.Action == SelectionAction.Clear)
                            _onSelectionClear?.EnsureValue(Unit.Default, force: true);
                        else if (resolved is not null && selection.Action == SelectionAction.Replace)
                            PublishReplace(selection.Target, resolved);
                    }
                    return false;
                case PointerCaptureNotification capture when capture.Grants(this):
                    return OnGranted(capture);
                case PointerCancelNotification cancel:
                    OnCancelled(cancel);
                    return false;
            }

            if (!PointerInput.TryRead(notification, out var sample))
                return false;

            var isDown = sample.Kind == PointerSampleKind.Down;
            var marqueeFromItem = false;
            var itemPress = isDown && TakeItemPress(in sample, out marqueeFromItem);
            if (itemPress && !marqueeFromItem)
                return false;

            // While a group moves, the bounds written are the predicted ones; the measured ones are a step behind.
            var bounds = RefreshBounds(notification, write: _predicted is null, out var movable);
            _lastInWindow = sample.PositionInWindow;
            _lastModifiers = sample.Modifiers;

            // An item's press ends in the item's click, not in one on the background.
            if (!itemPress && _click.Process(in sample).Phase == ClickPhase.Clicked)
            {
                notification.Dispatch(
                    new SelectionNotification(this, SelectionAction.Clear, null, default, null, sample.Modifiers)
                );
                return true;
            }

            if (isDown && _drag.Current.Phase == DragPhase.Idle)
            {
                // Whether the drag moves the selection or draws a marquee is decided at the press. A drag that would move
                // nothing draws a marquee: one from an item that doesn't drag, or one inside bounds no selected item follows.
                _groupDrag = !itemPress && movable && IsInside(in sample, bounds);
                if (!_groupDrag && !CanStartMarquee(in sample))
                    return false;
            }

            var drag = _drag.Process(in sample);
            switch (drag.Phase)
            {
                case DragPhase.Pressed:
                    _windowToNodeAtPress = sample.WindowToNode!.Value;
                    _marqueeStart = GestureMath.Map(in _windowToNodeAtPress, sample.PositionInWindow);
                    _pressInWindow = sample.PositionInWindow;
                    return false;
                case DragPhase.Started:
                    // A drag is no click; ancestors still see this move and may ask for the pointer too.
                    _click.Cancel();
                    notification.RequestPointerCapture(this, GestureKind.Drag);
                    return false;
                case DragPhase.Moved when _granted && _groupDrag:
                    _drive?.Apply(notification, GroupDelta());
                    return true;
                case DragPhase.Moved when _granted:
                    _marqueeRect?.EnsureValue(new Optional<RectangleF>(CurrentMarquee()));
                    UpdateMarquee(notification);
                    return true;
                case DragPhase.Ended when _granted && _groupDrag:
                    _granted = false;
                    if (_drive is { } transaction)
                    {
                        _drive = null;
                        transaction.Apply(notification, GroupDelta());
                        transaction.End(notification);
                    }
                    return true;
                case DragPhase.Ended when _granted:
                    _granted = false;
                    UpdateMarquee(notification);
                    ForgetBaseline();
                    _marqueeRect?.EnsureValue(default);
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// The nearest provider above <paramref name="item"/>, starting at its parent, and the node it is attached to (S1).
        /// A node that is both an item and a provider belongs to the provider above it.
        /// </summary>
        internal static bool TryFind(IInteractive item, out SelectionProvider provider, out IInteractive providerNode)
        {
            for (var current = item.Parent; current is not null; current = current.Parent)
            {
                if (current is not IInteractive node)
                    continue;

                var behaviors = node.Behaviors;
                for (var i = 0; i < behaviors.Count; i++)
                {
                    if (behaviors[i] is SelectionProvider found)
                    {
                        provider = found;
                        providerNode = node;
                        return true;
                    }
                }
            }

            provider = null!;
            providerNode = null!;
            return false;
        }

        /// <summary>
        /// Starts a group manipulation for <paramref name="driver"/>, which holds <paramref name="pointerId"/>.
        /// False while another one runs: one transaction at a time (D5).
        /// </summary>
        /// <remarks>
        /// A transaction whose driver doesn't hold its pointer any more, because it was removed or its node left the tree,
        /// would never end, so it doesn't count as running.
        /// </remarks>
        internal bool TryBeginGroup(object driver, int pointerId, IInteractive providerNode, out GroupTransaction transaction)
        {
            if (_group is { } running && IsRunning(running))
            {
                transaction = null!;
                return false;
            }

            _group = transaction = new GroupTransaction(this, providerNode, driver, pointerId);
            return true;
        }

        /// <summary>
        /// <paramref name="transaction"/> sent its end or cancel, so the next one may begin.
        /// </summary>
        internal void EndGroup(GroupTransaction transaction)
        {
            if (ReferenceEquals(_group, transaction))
                _group = null;
        }

        /// <summary>
        /// <paramref name="transaction"/> begins: its bracket opens. A bracket still open belongs to a transaction that never
        /// closed, because its driver lost the pointer, and closes as cancelled first.
        /// </summary>
        internal void OpenBracket(GroupTransaction transaction)
        {
            _bracket.Cancel();
            _bracket.Open(transaction, _isManipulating, _onManipulationStart, _onManipulationEnd, _onManipulationCancel);
        }

        /// <summary>
        /// Every member handled the last phase of <paramref name="transaction"/>: its bracket closes, unless a later transaction
        /// took it over.
        /// </summary>
        internal void CloseBracket(GroupTransaction transaction, bool cancelled)
        {
            if (!ReferenceEquals(_bracket.Owner, transaction))
                return;

            if (cancelled)
                _bracket.Cancel();
            else
                _bracket.End();
        }

        private static bool IsRunning(GroupTransaction transaction) =>
            !transaction.IsClosed
            && !transaction.IsCancelled
            && InteractionPass.Current?.Dispatcher.Claims.ClaimOf(transaction.PointerId)?.HasMember(transaction.Driver) == true;

        /// <summary>
        /// An item of this provider was pressed in the running delivery, so the press starts no click on the background.
        /// With <paramref name="marquee"/>, nothing on the item drags with the pressed button, and a drag draws a marquee from the press;
        /// otherwise the press starts no marquee either.
        /// </summary>
        internal void NoteItemPress(int pointerId, bool marquee)
        {
            _itemPress = InteractionPass.Current?.Notification;
            _itemPressPointerId = pointerId;
            _itemPressMarquee = marquee;
        }

        /// <summary>
        /// Whether a press with <paramref name="button"/> may draw a marquee: it is on, in <see cref="SelectionMode.Multi"/>, with that
        /// button, and no marquee is being drawn.
        /// </summary>
        internal bool CanMarqueeFrom(MouseButtons button) =>
            _marqueeEnabled
            && _mode == SelectionMode.Multi
            && (button & _drag.Buttons) != 0
            && _drag.Current.Phase == DragPhase.Idle;

        /// <summary>
        /// Whether an item of this provider already took the press of <paramref name="pointerId"/> in the running delivery.
        /// The press bubbles from the deepest node, so that item is inside any item asking now.
        /// </summary>
        internal bool HasItemPress(int pointerId) =>
            _itemPress is not null
            && pointerId == _itemPressPointerId
            && ReferenceEquals(_itemPress, InteractionPass.Current?.Notification);

        /// <summary>
        /// Sends <paramref name="action"/> about <paramref name="target"/> into the subtree of <paramref name="providerNode"/>,
        /// on behalf of the item receiving <paramref name="notification"/>.
        /// </summary>
        internal void Send(
            INotification notification,
            IInteractive providerNode,
            SelectionAction action,
            IInteractive target,
            Keys modifiers
        ) =>
            notification.DispatchInto(
                providerNode,
                new SelectionNotification(this, action, target, default, null, modifiers)
            );

        /// <summary>
        /// Makes <paramref name="target"/> the only selected item now, inside the running delivery, so whatever is written after
        /// this call sees the new selection. <paramref name="notification"/> must be one this provider's node is receiving.
        /// </summary>
        internal void ReplaceNow(INotification notification, IInteractive target, Keys modifiers)
        {
            var resolved = Resolve(notification, SelectionAction.Replace, modifiers, target, default);
            RefreshBounds(notification);
            if (resolved is not null)
                PublishReplace(target, resolved);
        }

        /// <summary>
        /// A <see cref="CanvasProvider"/> on <paramref name="node"/>, this provider's node, wrote a view that maps the content into
        /// the node as <paramref name="contentToNode"/>. Until the content shows it, the bounds are mapped through it, and with
        /// <paramref name="via"/>, the notification the node is receiving, they are written now.
        /// </summary>
        internal void OnViewWritten(INotification? via, IInteractive node, SKMatrix contentToNode)
        {
            if (!TryGetContent(node, out var content))
                return;

            _viewContentToNode = contentToNode;
            _contentAtView = content.LocalTransformation;
            _framesSinceView = 0;

            // A group move writes its own prediction; the camera shows in it with the next frame.
            if (via is not null && _enabled && _predicted is null)
                RefreshBounds(via);
        }

        /// <summary>
        /// Whether this press is the one an item noted, and with <paramref name="marquee"/> whether a drag from it draws a marquee.
        /// Any press consumes the note, so one the provider never saw doesn't linger.
        /// </summary>
        private bool TakeItemPress(in PointerSample sample, out bool marquee)
        {
            var itemPress = _itemPress;
            _itemPress = null;
            marquee = _itemPressMarquee;
            return itemPress is not null
                && sample.PointerId == _itemPressPointerId
                && ReferenceEquals(itemPress, InteractionPass.Current?.Notification);
        }

        private bool CanStartMarquee(in PointerSample sample) =>
            _marqueeEnabled && _mode == SelectionMode.Multi && sample.WindowToNode is not null;

        private static bool IsInside(in PointerSample sample, RectangleF? bounds) =>
            bounds is { } b && sample.TryGetPositionInNode(out var position) && b.Contains(position);

        /// <summary>
        /// How far the pointer moved since the press, as a translation in window pixels.
        /// </summary>
        private SKMatrix GroupDelta() =>
            SKMatrix.CreateTranslation(_lastInWindow.X - _pressInWindow.X, _lastInWindow.Y - _pressInWindow.Y);

        /// <summary>
        /// Decides <paramref name="request"/> from what the items offer and writes their channels: every deselect, then every select,
        /// each in the order the items offered (task 10b).
        /// </summary>
        private IReadOnlyList<SelectionItem>? Resolve(SelectionNotification request) =>
            Resolve(request, request.Action, request.ModifierKeys, request.Target, request.Area);

        /// <summary>
        /// Collects the items through <paramref name="via"/>, a notification this provider's node is receiving, writes the change,
        /// and returns the items it decided it from. Returns null when it can't, while a query is being answered, and then nothing
        /// is written.
        /// </summary>
        private IReadOnlyList<SelectionItem>? Resolve(
            INotification via,
            SelectionAction action,
            Keys modifiers,
            IInteractive? target,
            RectangleF area
        )
        {
            if (InteractionPass.Current is not { IsQuery: false })
                return null;

            var items = CollectItems(via, modifiers);
            SelectionResolver.Link(items);
            var writes = SelectionResolver.Resolve(action, modifiers, target, area, items);
            foreach (var i in writes.Deselect)
                items[i].IsSelected?.EnsureValue(false);
            foreach (var i in writes.Select)
                items[i].IsSelected?.EnsureValue(true);
            return items;
        }

        /// <summary>
        /// Writes the channels a Replace about <paramref name="target"/> kept to <see cref="OnSelectionReplace"/>, in the order
        /// the items offered them. Offers without a channel are left out; when none is left, nothing is written.
        /// </summary>
        private void PublishReplace(IInteractive? target, IReadOnlyList<SelectionItem> items)
        {
            if (_onSelectionReplace is not { } onSelectionReplace)
                return;

            var kept = SelectionResolver.Kept(target, items);
            var channels = Spread.CreateBuilder<IChannel<bool>>(kept.Count);
            foreach (var i in kept)
            {
                if (items[i].IsSelected is { } isSelected)
                    channels.Add(isSelected);
            }

            if (channels.Count > 0)
                onSelectionReplace.EnsureValue(channels.ToSpread(), force: true);
        }

        /// <summary>
        /// Asks the items through <paramref name="via"/> for their channels, with their areas in this node's space.
        /// </summary>
        private IReadOnlyList<SelectionItem> CollectItems(INotification via, Keys modifiers)
        {
            var windowToNode = (via.Sender as FuNotificationSender)?.WindowToNodeMatrix;
            var query = new SelectionNotification(this, SelectionAction.CollectItems, null, default, windowToNode, modifiers);
            via.Query(query);
            if (WarnAboutInvalidBounds(query.CollectedInvalid, ref _warnedInvalidItemBounds))
                InvalidItemBoundsWarnings++;

            return query.CollectedItems;
        }

        /// <summary>
        /// Asks the items for their bounds in this node's space and, with <paramref name="write"/>, writes them to
        /// <see cref="SelectionBounds"/>. Returns them for the press to test. While the content doesn't show the view a canvas
        /// wrote yet, they are asked for in the content's space and mapped through that view.
        /// </summary>
        private RectangleF? RefreshBounds(INotification notification, bool write = true) =>
            RefreshBounds(notification, write, out _);

        /// <summary>
        /// Like <see cref="RefreshBounds(INotification, bool)"/>, and <paramref name="movable"/> tells whether a selected item follows
        /// a group move.
        /// </summary>
        private RectangleF? RefreshBounds(INotification notification, bool write, out bool movable)
        {
            movable = false;
            if (InteractionPass.Current is not { IsQuery: false })
                return null;

            RectangleF? bounds = null;
            if (notification.Sender is FuNotificationSender { WindowToNodeMatrix: { } windowToNode, Node: var node })
            {
                if (TryGetViewMapping(node, out var contentToNode, out var nodeToContent))
                {
                    var inContent = CollectBounds(notification, nodeToContent.PreConcat(windowToNode), out movable);
                    if (inContent is { } c)
                    {
                        var mapped = contentToNode.MapRect(SKRect.Create(c.X, c.Y, c.Width, c.Height));
                        bounds = new RectangleF(mapped.Left, mapped.Top, mapped.Width, mapped.Height);
                    }
                }
                else
                {
                    bounds = CollectBounds(notification, windowToNode, out movable);
                }
            }

            if (write)
                WriteBounds(bounds);

            return bounds;
        }

        private RectangleF? CollectBounds(INotification via, SKMatrix windowToBounds, out bool movable)
        {
            var modifiers = (via as NotificationBase)?.ModifierKeys ?? Keys.None;
            var query = new SelectionNotification(this, SelectionAction.CollectBounds, null, default, windowToBounds, modifiers);
            via.Query(query);
            if (WarnAboutInvalidBounds(query.CollectedInvalid, ref _warnedInvalidBounds))
                InvalidBoundsWarnings++;

            movable = query.CollectedMovable;
            return query.CollectedBounds;
        }

        /// <summary>
        /// How often the provider warned that an item included bounds that aren't finite or have a negative size. For tests,
        /// which have no patch to show the warning on.
        /// </summary>
        internal int InvalidBoundsWarnings { get; private set; }

        /// <summary>
        /// How often the provider warned that an item offered an area that isn't finite or has a negative size, like
        /// <see cref="InvalidBoundsWarnings"/> for the items a click or a marquee collects.
        /// </summary>
        internal int InvalidItemBoundsWarnings { get; private set; }

        /// <summary>
        /// Warns once about dropped bounds, then stays quiet until a whole collection of the same path without any re-arms
        /// <paramref name="warned"/>. Returns whether it warned.
        /// </summary>
        /// <remarks>
        /// Bounds are collected every frame and items on every marquee update, and a valid item in the same collection doesn't
        /// mean the invalid one was fixed. Each path has its own flag, so a clean bounds pass can't re-arm a warning the marquee
        /// keeps raising, for an item that isn't selected and so includes no bounds.
        /// </remarks>
        private bool WarnAboutInvalidBounds(bool invalid, ref bool warned)
        {
            if (!invalid)
            {
                warned = false;
                return false;
            }

            if (warned)
                return false;

            warned = true;
            this.LogWarning("An item included selection bounds that aren't finite or have a negative size. They are ignored.");
            return true;
        }

        private void WriteBounds(RectangleF? bounds) =>
            _selectionBounds?.EnsureValue(bounds is { } b ? new Optional<RectangleF>(b) : default);

        /// <summary>
        /// The view a canvas wrote, while the content of <paramref name="node"/> doesn't show it yet: its transformation is still
        /// the one it had when the view was written. Once it changed, the patch applied the view, and the mapping is dropped.
        /// </summary>
        private bool TryGetViewMapping(IInteractive node, out SKMatrix contentToNode, out SKMatrix nodeToContent)
        {
            contentToNode = SKMatrix.Identity;
            nodeToContent = SKMatrix.Identity;
            if (_viewContentToNode is not { } predicted)
                return false;

            if (
                !TryGetContent(node, out var content)
                || !content.LocalTransformation.Equals(_contentAtView)
                || !content.LocalTransformation.TryInvert(out nodeToContent)
            )
            {
                _viewContentToNode = null;
                return false;
            }

            contentToNode = predicted;
            return true;
        }

        /// <summary>
        /// Counts the frames since a canvas wrote its view. A patch that doesn't apply the view as it is never changes the content
        /// to match it, so after two frames the bounds are measured again.
        /// </summary>
        private void AgeView()
        {
            if (_viewContentToNode is not null && ++_framesSinceView >= 2)
                _viewContentToNode = null;
        }

        private static bool TryGetContent(IInteractive node, out IInteractionNode content)
        {
            var children = node.Children;
            if (children.Count > 0 && children[0] is IInteractionNode first)
            {
                content = first;
                return true;
            }

            content = null!;
            return false;
        }

        /// <summary>
        /// Keeps <see cref="SelectionBounds"/> on time while the group moves (task 14 §3). At the start it measures the bounds;
        /// with each step it writes them moved by the step's delta, in the delivery the items write their values in; on a cancel
        /// it writes back the bounds at the start. The frame refresh replaces them with the measured ones.
        /// </summary>
        private void PredictBounds(GroupManipulationNotification group)
        {
            var transaction = group.Transaction;
            switch (group.Phase)
            {
                case GroupPhase.Begin:
                    _predicted = null;
                    if (
                        _selectionBounds is not null
                        && group.Sender is FuNotificationSender { WindowToNodeMatrix: { } windowToNode }
                        && windowToNode.TryInvert(out var nodeToWindow)
                        && RefreshBounds(group) is { } bounds
                    )
                    {
                        _predicted = transaction;
                        _boundsAtStart = bounds;
                        _windowToNodeAtStart = windowToNode;
                        _nodeToWindowAtStart = nodeToWindow;
                    }
                    return;
                case GroupPhase.Apply when ReferenceEquals(_predicted, transaction):
                    var delta = GestureMath.Conjugate(group.DeltaInWindow, in _windowToNodeAtStart, in _nodeToWindowAtStart);
                    var moved = delta.MapRect(SKRect.Create(_boundsAtStart.X, _boundsAtStart.Y, _boundsAtStart.Width, _boundsAtStart.Height));
                    WriteBounds(new RectangleF(moved.Left, moved.Top, moved.Width, moved.Height));
                    return;
                case GroupPhase.Cancel when ReferenceEquals(_predicted, transaction):
                    _predicted = null;
                    WriteBounds(_boundsAtStart);
                    return;
                case GroupPhase.End when ReferenceEquals(_predicted, transaction):
                    _predicted = null;
                    return;
            }
        }

        /// <summary>
        /// Selects what the marquee covers now (task 14 §5). The items are collected again, so their bounds follow a camera that
        /// moved; each is decided from the state it had when the marquee first saw it, and only the items whose state differs
        /// from what they show are written, every deselect before any select. <paramref name="via"/> is a notification this node receives.
        /// </summary>
        private void UpdateMarquee(INotification via)
        {
            if (InteractionPass.Current is not { IsQuery: false })
                return;

            var items = CollectItems(via, _lastModifiers);
            var baseline = new SelectionItem[items.Count];
            for (var i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (!_baselineIndex.TryGetValue((item.Node, item.IsSelected), out var index))
                {
                    index = _baseline.Count;
                    _baselineIndex.Add((item.Node, item.IsSelected), index);
                    _baseline.Add(new BaselineEntry(item.IsSelected, item.Selected));
                }

                baseline[i] = item with { Selected = _baseline[index].Selected };
            }

            SelectionResolver.Link(baseline);
            var writes = SelectionResolver.Resolve(SelectionAction.Marquee, _lastModifiers, null, CurrentMarquee(), baseline);

            var target = new bool[items.Count];
            for (var i = 0; i < items.Count; i++)
                target[i] = baseline[i].Selected;
            foreach (var i in writes.Deselect)
                target[i] = false;
            foreach (var i in writes.Select)
                target[i] = true;

            var changed = false;
            for (var i = 0; i < items.Count; i++)
            {
                if (items[i].Selected && !target[i])
                {
                    items[i].IsSelected?.EnsureValue(false);
                    changed = true;
                }
            }

            for (var i = 0; i < items.Count; i++)
            {
                if (!items[i].Selected && target[i])
                {
                    items[i].IsSelected?.EnsureValue(true);
                    changed = true;
                }
            }

            if (changed)
                RefreshBounds(via);
        }

        /// <summary>
        /// Writes back the selection a cancelled marquee started from, every deselect before any select. Needs no delivery,
        /// so a setter can cancel too.
        /// </summary>
        private void RestoreBaseline()
        {
            foreach (var entry in _baseline)
            {
                if (!entry.Selected && entry.IsSelected is { Value: true } channel)
                    channel.EnsureValue(false);
            }

            foreach (var entry in _baseline)
            {
                if (entry.Selected && entry.IsSelected is { Value: false } channel)
                    channel.EnsureValue(true);
            }

            ForgetBaseline();
        }

        private void ForgetBaseline()
        {
            _baseline.Clear();
            _baselineIndex.Clear();
        }

        private RectangleF CurrentMarquee()
        {
            var current = GestureMath.Map(in _windowToNodeAtPress, _lastInWindow);
            var left = MathF.Min(_marqueeStart.X, current.X);
            var top = MathF.Min(_marqueeStart.Y, current.Y);
            return new RectangleF(
                left,
                top,
                MathF.Max(_marqueeStart.X, current.X) - left,
                MathF.Max(_marqueeStart.Y, current.Y) - top
            );
        }

        private bool OnGranted(PointerCaptureNotification capture)
        {
            if (_drag.Current.Phase is not (DragPhase.Started or DragPhase.Moved))
            {
                // The marquee was cancelled after it asked: the pointer is of no use any more.
                capture.ReleasePointerCapture(this);
                return false;
            }

            if (_groupDrag)
            {
                if (
                    capture.Sender is not FuNotificationSender { Node: var node }
                    || !TryBeginGroup(this, capture.PointerId, node, out var transaction)
                )
                {
                    // The selection is moved already: this drag does nothing.
                    capture.ReleasePointerCapture(this);
                    _drag.Cancel();
                    return false;
                }

                _granted = true;
                _drive = transaction;
                transaction.Begin(capture);
                transaction.Apply(capture, GroupDelta());
                return true;
            }

            _granted = true;
            ForgetBaseline();
            _marqueeRect?.EnsureValue(new Optional<RectangleF>(CurrentMarquee()));
            UpdateMarquee(capture);
            return true;
        }

        /// <summary>
        /// Forgets a press of the cancelled pointer. A marquee resets unless it is a member of the claim,
        /// or still pending while a weaker gesture holds the pointer.
        /// </summary>
        private void OnCancelled(PointerCancelNotification cancel)
        {
            if (cancel.IsMember(this))
                return;

            var click = _click.Current;
            if (click.Phase != ClickPhase.Idle && click.PointerId == cancel.PointerId)
                _click.Cancel();

            var drag = _drag.Current;
            if (drag.Phase == DragPhase.Idle || drag.PointerId != cancel.PointerId)
                return;

            if (!_granted && cancel.SparesPending(GestureKind.Drag))
                return;

            // The claim was taken away or ended, so there is nothing to let go.
            Reset(cancel, owesRelease: false);
        }

        /// <summary>
        /// Cancels a marquee from a setter, which has no notification to let go of the pointer with.
        /// The release is owed until the next notification of that pointer. A group move isn't affected.
        /// </summary>
        private void CancelMarquee()
        {
            if (!_groupDrag)
                Reset(null, owesRelease: true);
        }

        /// <summary>
        /// Returns the drag to idle. A marquee that was drawn writes its idle fact: no value, and nothing is selected.
        /// A group move is cancelled with <paramref name="notification"/>, or without one with the owed release (D4).
        /// </summary>
        private void Reset(INotification? notification, bool owesRelease)
        {
            if (_granted)
            {
                if (owesRelease)
                    _owedRelease = _drag.Current.PointerId;

                if (_drive is { } transaction)
                {
                    _drive = null;
                    if (notification is not null)
                        transaction.Cancel(notification);
                    else
                        _owedGroupCancel = transaction;
                }
                else if (!_groupDrag)
                {
                    RestoreBaseline();
                    _marqueeRect?.EnsureValue(default);
                    if (notification is not null)
                        RefreshBounds(notification, write: _predicted is null);
                }
            }

            _granted = false;
            _drag.Cancel();
        }

        private void ReleaseOwedClaim(INotification notification)
        {
            if (_owedRelease is not { } pointerId || !PointerIds.TryGet(notification, out var id) || id != pointerId)
                return;

            _owedRelease = null;
            if (_owedGroupCancel is { } transaction)
            {
                _owedGroupCancel = null;
                transaction.Cancel(notification);
            }

            notification.ReleasePointerCapture(this);
        }

        /// <summary>
        /// An item's channel and whether it was selected when the marquee first saw it, one per node and channel.
        /// </summary>
        private readonly record struct BaselineEntry(IChannel<bool>? IsSelected, bool Selected);

        /// <summary>
        /// Compares an item's node and channel by reference, as <see cref="SelectionNotification.Offer"/> tells items apart.
        /// </summary>
        private sealed class ItemKeyComparer : IEqualityComparer<(object Node, object? Channel)>
        {
            public static ItemKeyComparer Instance { get; } = new();

            public bool Equals((object Node, object? Channel) x, (object Node, object? Channel) y) =>
                ReferenceEquals(x.Node, y.Node) && ReferenceEquals(x.Channel, y.Channel);

            public int GetHashCode((object Node, object? Channel) key) =>
                HashCode.Combine(RuntimeHelpers.GetHashCode(key.Node), key.Channel is null ? 0 : RuntimeHelpers.GetHashCode(key.Channel));
        }
    }
}
