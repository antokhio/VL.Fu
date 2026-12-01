using VL.Lib.IO;
using VL.Lib.IO.Notifications;

namespace VL.Fu.Core.Interaction
{
    /// <summary>
    /// The turn an <see cref="IFrameReceiver"/> gets once per frame, when the root renders.
    /// It carries no input: the behavior uses it to apply what the patch asked for, with the tree laid out as it renders.
    /// </summary>
    /// <remarks>
    /// Delivered as a control notification to the receiving behavior alone, so nothing can block it, and its sender
    /// still maps between the window and the behavior's node.
    /// </remarks>
    internal sealed class FrameNotification : NotificationBase
    {
        /// <param name="sender">The sender; the dispatcher replaces it on the way down.</param>
        public FrameNotification(object sender)
            : base(sender, Keys.None) { }

        public override INotification WithSender(object sender) => new FrameNotification(sender);

        public override INotification Transform(INotificationSpaceTransformer transformer) => this;
    }
}
