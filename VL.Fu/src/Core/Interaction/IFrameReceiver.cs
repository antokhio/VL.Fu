namespace VL.Fu.Core.Interaction
{
    /// <summary>
    /// A behavior that needs a turn once per frame, after the patch has applied its values and before the tree renders.
    /// While <see cref="WantsFrame"/> is true, the behavior receives one <see cref="FrameNotification"/> each frame,
    /// in its node's space, with the caller the root renders with.
    /// </summary>
    /// <remarks>
    /// Only the behavior itself receives it: not the node's layer, not the other behaviors on the node, not its ancestors.
    /// Nodes that aren't laid out or displayed skip their subtree. Values written in the frame go through the outbox like
    /// any other pass, so they reach the patch before it reads them on the next frame.
    /// </remarks>
    internal interface IFrameReceiver
    {
        /// <summary>
        /// Whether the behavior wants a <see cref="FrameNotification"/> this frame. Read once per frame by the root,
        /// so keep it cheap.
        /// </summary>
        bool WantsFrame { get; }
    }
}
