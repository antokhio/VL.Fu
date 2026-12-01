using SkiaSharp;
using Stride.Core.Mathematics;

namespace VL.Fu.Core.Interaction
{
    /// <summary>
    /// What the dispatcher needs from every node of a Fu tree, which the public <see cref="IInteractive"/> doesn't show.
    /// </summary>
    internal interface IInteractionNode : IInteractive
    {
        /// <summary>
        /// Whether the hit test considers this node at all: laid out, displayed and not <see cref="PointerEvents.None"/>.
        /// Its ancestors aren't looked at.
        /// </summary>
        bool IsHitTestable { get; }

        /// <summary>
        /// The point <see cref="Transform.ITransformable.Transformation"/> turns and scales around, in the parent's space,
        /// leaving the transformation out. A behavior that changes the transformation about another point compensates with it.
        /// </summary>
        Vector2 TransformPivotInParent { get; }

        /// <inheritdoc cref="Transform.Transformable{TSelf}.BoxInParent"/>
        RectangleF BoxInParent { get; }

        /// <summary>
        /// Maps the node's own space into its parent's: its position, then its transformation about its pivot.
        /// </summary>
        SKMatrix LocalTransformation { get; }

        /// <summary>
        /// The area the node's children are clipped to, in its own space: its padding box.
        /// Null when it wasn't laid out yet or its overflow is visible.
        /// </summary>
        RectangleF? ClipArea { get; }
    }

    /// <summary>
    /// What <see cref="NotificationDispatcher"/> needs from the root it belongs to:
    /// the hit test, and the start of a delivery along the running pass's route.
    /// </summary>
    internal interface INotificationRoot : IInteractionNode
    {
        /// <summary>
        /// Delivers the pass's notification along its route, starting at this root, and returns
        /// what the delivery class makes of the answers: true when input was processed, otherwise false.
        /// </summary>
        bool Forward(InteractionPass pass);

        /// <inheritdoc cref="Interactive{TSelf}.TryBuildHitPath"/>
        bool TryBuildHitPath(Vector2 position, SKMatrix parentToWindow, List<IInteractive> path);

        /// <summary>
        /// Adds a frame delivery to <paramref name="output"/> for every behavior of the displayed tree that wants one.
        /// <paramref name="path"/> is a buffer, empty before and after.
        /// </summary>
        void CollectFrames(List<IInteractive> path, List<PendingNotification> output);
    }
}
