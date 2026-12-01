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
    /// Reports when the user asks for a context menu on the node it is attached to or anything below it: a click with
    /// <see cref="Buttons"/>, right by default, that doesn't move past the click threshold. Connect a channel to
    /// <see cref="OnContextMenu"/> and open the menu from it; the provider draws nothing.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The request is written on the release and the click is reported as processed, so a provider further up doesn't open a second menu.
    /// A drag cancels it, so a right-drag pan of a <see cref="CanvasProvider"/> on the same node still works.
    /// </para>
    /// <para>
    /// With <see cref="SelectFirst"/> on, a <see cref="SelectionProvider"/> on the same node is updated at the press, as in Explorer:
    /// an unselected item under the pointer becomes the only selected one, a selected item keeps the selection, and the background
    /// clears it. Modifier keys don't add or toggle. Items of a nested selection provider are left alone.
    /// </para>
    /// <para>
    /// <see cref="ContextMenuRequest.PositionInWindow"/> is in window pixels, which is what VL.Avalonia takes for its overlay.
    /// </para>
    /// </remarks>
    [ProcessNode(
        Name = "ContextMenuProvider (Behavior)",
        HasStateOutput = true,
        FragmentSelection = FragmentSelection.Explicit
    )]
    public sealed class ContextMenuProvider : NodeBase, IBehavior
    {
        private readonly ClickGestureRecognizer _click = new();

        private IChannel<ContextMenuRequest>? _onContextMenu = null;
        private bool _selectFirst = true;
        private bool _enabled = true;

        [Fragment]
        public ContextMenuProvider([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
            : base(nodeContext)
        {
            _click.SetButtons(MouseButtons.Right);
        }

        /// <summary>
        /// Receives a request every time the user asks for a context menu, also twice at the same spot.
        /// </summary>
        public IChannel<ContextMenuRequest>? OnContextMenu => _onContextMenu;

        /// <summary>
        /// Connects the channel that receives the requests. Changing it during a press cancels the press.
        /// </summary>
        [Fragment(Order = PinOrder.Behavior)]
        public void SetOnContextMenu(IChannel<ContextMenuRequest>? onContextMenu)
        {
            if (ReferenceEquals(onContextMenu, _onContextMenu))
                return;

            _click.Cancel();
            _onContextMenu = onContextMenu;
        }

        /// <summary>
        /// The buttons that ask for a context menu; a touch counts as <see cref="MouseButtons.Left"/>.
        /// </summary>
        public MouseButtons Buttons => _click.Buttons;

        /// <summary>
        /// Sets the buttons that ask for a context menu. Applies from the next press.
        /// </summary>
        [Fragment(Order = PinOrder.Behavior)]
        public void SetButtons(MouseButtons buttons = MouseButtons.Right)
        {
            if (buttons == _click.Buttons)
                return;

            if (buttons == MouseButtons.None)
                this.LogWarning("Buttons is None, so no context menu can be asked for.");

            _click.SetButtons(buttons);
        }

        /// <summary>
        /// Whether the press updates the selection of a <see cref="SelectionProvider"/> on the same node before the menu opens.
        /// </summary>
        public bool SelectFirst => _selectFirst;

        /// <summary>
        /// Turns selecting on press on or off. Applies from the next press.
        /// </summary>
        [Fragment(Order = PinOrder.Behavior)]
        public void SetSelectFirst([Pin(Visibility = PinVisibility.Optional)] bool selectFirst = true) =>
            _selectFirst = selectFirst;

        public bool Enabled => _enabled;

        /// <summary>
        /// Disabling cancels a press at once, so its release asks for nothing.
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

            if (notification is PointerCancelNotification cancel)
            {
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
                    if (_selectFirst)
                        Select(notification, in sample);
                    return false;
                case ClickPhase.Clicked:
                    Request(in sample);
                    return true;
                default:
                    return false;
            }
        }

        private void Request(in PointerSample sample)
        {
            if (!sample.TryGetPositionInNode(out var position))
                return;

            _onContextMenu?.EnsureValue(
                new ContextMenuRequest(sample.PositionInWindow, position, PointerSample.DipScaling(sample.Scaling)),
                force: true
            );
        }

        /// <summary>
        /// Selects the item under the pointer unless it is selected already, or clears the selection on the background.
        /// The item is the deepest node on the hit path, below this node, with an enabled <see cref="SelectableBehavior"/>.
        /// </summary>
        private static void Select(INotification notification, in PointerSample sample)
        {
            var node = sample.Node;
            if (!TryGetSelectionProvider(node, out var provider))
                return;

            var path = InteractionPass.Current?.Route.Path;
            var own = path is null ? -1 : IndexOf(path, node);
            if (own < 0)
                return;

            for (var i = path!.Count - 1; i > own; i--)
            {
                var item = path[i];
                if (!HasSelectable(item))
                    continue;

                if (
                    SelectionProvider.TryFind(item, out var itemProvider, out _)
                    && ReferenceEquals(itemProvider, provider)
                    && !SelectableBehavior.IsSelectedOn(item)
                )
                    provider.Send(notification, node, SelectionAction.Replace, item, sample.Modifiers);
                return;
            }

            provider.Send(notification, node, SelectionAction.Clear, null, sample.Modifiers);
        }

        private static bool TryGetSelectionProvider(IInteractive node, out SelectionProvider provider)
        {
            var behaviors = node.Behaviors;
            for (var i = 0; i < behaviors.Count; i++)
            {
                if (behaviors[i] is SelectionProvider { Enabled: true } found)
                {
                    provider = found;
                    return true;
                }
            }

            provider = null!;
            return false;
        }

        private static bool HasSelectable(IInteractive node)
        {
            var behaviors = node.Behaviors;
            for (var i = 0; i < behaviors.Count; i++)
            {
                if (behaviors[i] is SelectableBehavior { Enabled: true })
                    return true;
            }

            return false;
        }

        private static int IndexOf(IReadOnlyList<IInteractive> path, IInteractive node)
        {
            for (var i = 0; i < path.Count; i++)
            {
                if (ReferenceEquals(path[i], node))
                    return i;
            }

            return -1;
        }
    }
}
