using Stride.Core.Mathematics;
using VL.Core;

namespace VL.Fu.Core.Interaction
{
    /// <summary>
    /// Gives the bounds a selection measures a node by, replacing the node's box:
    /// a marquee selects the node when it contains them, and the selection bounds include them while the node is selected.
    /// Set it with the SetAreaTest style; Fu's shapes implement it, and a patch can implement its own.
    /// </summary>
    /// <remarks>
    /// Only the selection uses it; the pointer still hits the node by its box or its <see cref="IHitTest"/>.
    /// It doesn't make a selection movable either: that is up to the item's behaviors.
    /// Fu doesn't catch exceptions thrown here.
    /// </remarks>
    public interface IAreaTest
    {
        /// <summary>
        /// Returns the tight axis-aligned bounds of the node's geometry after mapping it by <paramref name="localToTarget"/>.
        /// Empty when the node has no area: a marquee never selects it and it adds nothing to the selection bounds,
        /// while a click can still select it.
        /// </summary>
        /// <param name="layout">The node's box in its own space, (0, 0, Width, Height).</param>
        /// <param name="localToTarget">Maps the node's own space into the space the selection measures in.</param>
        /// <remarks>
        /// Bounds that aren't finite or have a negative size are dropped, and the selection provider warns about them.
        /// </remarks>
        Optional<RectangleF> GetBounds(RectangleF layout, Matrix localToTarget);
    }
}
