using VL.Core;
using VL.Core.Import;
using VL.Fu.Core.Base;
using VL.Fu.Core.Constants;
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
    /// Makes the node it is attached to an item of the nearest <see cref="SelectionProvider"/> above it.
    /// Connect a channel to <see cref="IsSelected"/>: it is the truth, and both the patch and the provider write it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Pressing an unselected item selects it and replaces the selection; Shift adds it, Ctrl toggles it. Clicking an item that was
    /// selected at the press collapses the selection to it; Ctrl deselects it, Shift keeps everything. In
    /// <see cref="SelectionMode.Single"/>, Shift and Ctrl on an unselected item replace like a plain press.
    /// </para>
    /// <para>
    /// An item that can't be dragged with the pressed button, because no enabled <see cref="MovableBehavior"/>, translating
    /// <see cref="TransformableBehavior"/> or <see cref="DraggableBehavior"/> on its node takes it, leaves a drag to its provider:
    /// past the threshold it draws a marquee from the press, against the selection before the press. While the provider can draw one,
    /// such an unselected item selects with the click instead of the press, so a marquee never starts from a selection the press made.
    /// </para>
    /// <para>
    /// A selection holds one <see cref="Kind"/>. Shift and Ctrl don't select an item whose kind doesn't match the selection's, so
    /// a drag that follows moves that item alone; a plain press replaces the selection whatever its kind.
    /// </para>
    /// <para>
    /// Items may nest. A press on an item inside another item of the same provider selects the inner one only, and the outer one
    /// ignores that press and its click. An item of an outer provider is pressed too, within its own provider, and selects at the press.
    /// </para>
    /// <para>
    /// The press never asks for the pointer, so a drag on the same node still wins. Whatever the press selected stays selected
    /// when a drag takes the pointer; a select left for the click is dropped. A click on an item is reported as processed, so it doesn't
    /// count as a click on the background. Without a provider above it, a click toggles the item alone.
    /// </para>
    /// </remarks>
    [ProcessNode(Name = "Selectable (Behavior)", HasStateOutput = true, FragmentSelection = FragmentSelection.Explicit)]
    public sealed class SelectableBehavior : NodeBase, IBehavior
    {
        private readonly ClickGestureRecognizer _click = new();

        // The press an item took in the running delivery, in any provider. Notifications are compared by reference, so it never matches a later one.
        [ThreadStatic]
        private static INotification? t_takenPress;

        [ThreadStatic]
        private static int t_takenPointerId;

        private IChannel<bool>? _isSelected = null;
        private object? _kind = null;
        private bool _enabled = true;

        private bool _selectedAtPress = false;
        private bool _selectOnClick = false;
        private Keys _pressModifiers = Keys.None;
        private bool _warnedNoProvider = false;

        [Fragment]
        public SelectableBehavior([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
            : base(nodeContext) { }

        /// <summary>
        /// Whether the item is selected. The patch may write it too; the provider only changes it on user interaction.
        /// </summary>
        public IChannel<bool>? IsSelected => _isSelected;

        /// <summary>
        /// Connects the channel that holds whether the item is selected. Changing it forgets a press in progress.
        /// </summary>
        [Fragment(Order = PinOrder.Behavior)]
        public void SetIsSelected(IChannel<bool>? isSelected)
        {
            if (ReferenceEquals(isSelected, _isSelected))
                return;

            _click.Cancel();
            _isSelected = isSelected;
        }

        public object? Kind => _kind;

        /// <summary>
        /// What kind of item this is, compared with Equals. A selection holds one kind: Shift and Ctrl don't add an item of
        /// another kind, and a marquee keeps one kind. Null, the default, matches every kind.
        /// </summary>
        /// <remarks>
        /// Changing the kind of a selected item leaves the selection as it is; the next change by the user applies the rule.
        /// </remarks>
        [Fragment(Order = PinOrder.Behavior)]
        public void SetKind(object? kind = null) => _kind = kind;

        public bool Enabled => _enabled;

        /// <summary>
        /// Disabling forgets a press in progress. A disabled item keeps its state and ignores the provider.
        /// </summary>
        [Fragment(Order = PinOrder.Enabled)]
        public void SetEnabled(bool enabled = true)
        {
            if (enabled == _enabled)
                return;

            if (!enabled)
                _click.Cancel();

            _enabled = enabled;
        }

        public bool Notify(INotification notification, CallerInfo caller)
        {
            if (!_enabled)
                return false;

            switch (notification)
            {
                case SelectionNotification selection:
                    Apply(selection);
                    return false;
                case PointerCancelNotification cancel:
                    var current = _click.Current;
                    if (current.Phase != ClickPhase.Idle && current.PointerId == cancel.PointerId && !cancel.IsMember(this))
                        _click.Cancel();
                    return false;
            }

            if (!PointerInput.TryRead(notification, out var sample))
                return false;

            var click = _click.Process(in sample);
            switch (click.Phase)
            {
                case ClickPhase.Pressed:
                    OnPressed(notification, in sample);
                    return false;
                case ClickPhase.Clicked:
                    return OnClicked(notification, in sample);
                default:
                    return false;
            }
        }

        private bool Selected => _isSelected?.Value ?? false;

        /// <summary>
        /// Whether an enabled <see cref="SelectableBehavior"/> on <paramref name="node"/> reports it selected.
        /// A disabled one stays out of its provider, so it doesn't count.
        /// </summary>
        internal static bool IsSelectedOn(IInteractive node)
        {
            var behaviors = node.Behaviors;
            for (var i = 0; i < behaviors.Count; i++)
            {
                if (behaviors[i] is SelectableBehavior { _enabled: true, Selected: true })
                    return true;
            }

            return false;
        }

        /// <summary>
        /// An unselected item selects at once (S2), so a drag that follows moves it. A selected one waits for the click,
        /// so a drag that follows keeps the selection. An item of the same provider inside this one that took the press already
        /// is the one pressed, so this one forgets the press.
        /// </summary>
        /// <remarks>
        /// When nothing on this node drags with the pressed button and the provider can draw a marquee, a drag draws one, and
        /// an unselected item waits for the click too. Not when an item of a nested provider inside this one took the press: the drag
        /// is that item's, and its click doesn't reach this one.
        /// </remarks>
        private void OnPressed(INotification notification, in PointerSample sample)
        {
            _selectedAtPress = Selected;
            _selectOnClick = false;
            _pressModifiers = sample.Modifiers;
            if (!SelectionProvider.TryFind(sample.Node, out var provider, out var providerNode) || !provider.Enabled)
                return;

            if (provider.HasItemPress(sample.PointerId))
            {
                _click.Cancel();
                return;
            }

            var nestedTook = TakePress(sample.PointerId);
            var marquee = !nestedTook && !CanDrag(sample.Node, sample.Button) && provider.CanMarqueeFrom(sample.Button);
            provider.NoteItemPress(sample.PointerId, marquee);
            if (_selectedAtPress)
                return;

            if (marquee)
            {
                _selectOnClick = true;
                return;
            }

            provider.Send(notification, providerNode, PressAction(provider, sample.Modifiers), sample.Node, sample.Modifiers);
        }

        private bool OnClicked(INotification notification, in PointerSample sample)
        {
            if (!SelectionProvider.TryFind(sample.Node, out var provider, out var providerNode))
            {
                if (!_warnedNoProvider)
                {
                    _warnedNoProvider = true;
                    this.LogWarning("No SelectionProvider above this item, so a click only toggles the item itself.");
                }

                _isSelected?.EnsureValue(!Selected);
                return true;
            }

            if (!provider.Enabled)
                return false;

            if (_selectOnClick)
            {
                _selectOnClick = false;
                provider.Send(notification, providerNode, PressAction(provider, _pressModifiers), sample.Node, _pressModifiers);
                return true;
            }

            if (!_selectedAtPress || Has(sample.Modifiers, Keys.Shift))
                return true;

            var action = Has(sample.Modifiers, Keys.Control) ? SelectionAction.Toggle : SelectionAction.Replace;
            provider.Send(notification, providerNode, action, sample.Node, sample.Modifiers);
            return true;
        }

        /// <summary>
        /// Answers the provider's queries. Changes are decided and written by the provider, so the other actions need nothing here.
        /// </summary>
        private void Apply(SelectionNotification selection)
        {
            if (selection.Sender is not FuNotificationSender { Node: var node } || !selection.Concerns(node))
                return;

            switch (selection.Action)
            {
                case SelectionAction.CollectItems:
                    selection.Offer(_isSelected, _kind);
                    break;
                case SelectionAction.CollectBounds when Selected:
                    if (selection.TryGetItemBounds(out var own))
                        selection.IncludeBounds(own, FollowsGroup(node));
                    break;
            }
        }

        /// <summary>
        /// Marks the press of <paramref name="pointerId"/> in the running delivery as taken by an item, and returns whether an item
        /// further in had taken it already.
        /// </summary>
        private static bool TakePress(int pointerId)
        {
            var press = InteractionPass.Current?.Notification;
            var taken = press is not null && ReferenceEquals(t_takenPress, press) && t_takenPointerId == pointerId;
            t_takenPress = press;
            t_takenPointerId = pointerId;
            return taken;
        }

        private static SelectionAction PressAction(SelectionProvider provider, Keys modifiers) =>
            provider.Mode == SelectionMode.Single ? SelectionAction.Replace
            : Has(modifiers, Keys.Control) ? SelectionAction.Toggle
            : Has(modifiers, Keys.Shift) ? SelectionAction.Add
            : SelectionAction.Replace;

        /// <summary>
        /// Whether a drag with <paramref name="button"/> that starts on <paramref name="node"/> is taken by a behavior on it:
        /// an enabled <see cref="MovableBehavior"/> or <see cref="DraggableBehavior"/> with that button, or an enabled
        /// <see cref="TransformableBehavior"/> that may translate, which drags with the left button.
        /// </summary>
        private static bool CanDrag(IInteractive node, MouseButtons button)
        {
            var behaviors = node.Behaviors;
            for (var i = 0; i < behaviors.Count; i++)
            {
                switch (behaviors[i])
                {
                    case MovableBehavior { Enabled: true } movable when (movable.Buttons & button) != 0:
                    case DraggableBehavior { Enabled: true } draggable when (draggable.Buttons & button) != 0:
                    case TransformableBehavior { Enabled: true, AllowTranslate: true } when (button & MouseButtons.Left) != 0:
                        return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Whether <paramref name="node"/> follows a group move: an enabled <see cref="MovableBehavior"/> or
        /// <see cref="TransformableBehavior"/> is on it.
        /// </summary>
        private static bool FollowsGroup(IInteractive node)
        {
            var behaviors = node.Behaviors;
            for (var i = 0; i < behaviors.Count; i++)
            {
                if (behaviors[i] is MovableBehavior { Enabled: true } or TransformableBehavior { Enabled: true })
                    return true;
            }

            return false;
        }

        private static bool Has(Keys modifiers, Keys key) => (modifiers & key) == key;
    }
}
