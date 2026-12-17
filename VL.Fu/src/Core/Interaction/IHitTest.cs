using Stride.Core.Mathematics;
using VL.Fu.Core.Styles;

namespace VL.Fu.Core.Interaction
{
    /// <summary>
    /// Decides whether a point hits a node itself, replacing the node's box.
    /// Set it with the SetHitTest style; Fu ships EmptyShape, RectShape, OutlineShape and <see cref="PolylineHitTest"/>,
    /// and a patch can implement its own.
    /// </summary>
    /// <remarks>
    /// It is asked only after the node's children missed, and only while the node is hit-testable: laid out, displayed,
    /// not <see cref="PointerEvents.None"/> and not scaled to zero. A false lets the point reach the siblings behind the node.
    /// The shape may reach outside the node's box, but an ancestor that clips still limits it to its clip area.
    /// Fu doesn't catch exceptions thrown here.
    /// </remarks>
    public interface IHitTest
    {
        /// <summary>
        /// Returns true when <paramref name="localPoint"/> hits the node.
        /// </summary>
        /// <param name="layout">The node's box in its own space, (0, 0, Width, Height).</param>
        /// <param name="localPoint">The point in the same space, so the test turns, scales and pans with the node and its ancestors.</param>
        bool HitTest(RectangleF layout, Vector2 localPoint);
    }
}
