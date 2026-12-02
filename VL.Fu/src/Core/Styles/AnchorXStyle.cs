using VL.Fu.Core.Styling;
using VL.Fu.Core.Transform;
using YogaSharp;

namespace VL.Fu.Core.Styles
{
    /// <summary>
    /// Sets the horizontal part of the anchor, the point of the node's box that lands on its layout position,
    /// from the left edge: points in layout units, or a ratio of the node's width (stored as Yoga percent).
    /// Sets the same value as the X of <see cref="AnchorStyle"/>, so the later instruction wins.
    /// </summary>
    /// <remarks>
    /// The anchor moves the node like a translation, without affecting the layout, so siblings keep their places.
    /// </remarks>
    public sealed record AnchorXStyle(IReadOnlyList<IStyle> Inputs, YGValue X) : Style<IFuNode>(Inputs)
    {
        public override void Build(IFuNode node)
        {
            YogaDimension.EnsureLength(X, "AnchorX");

            // A node only styles itself, so an IFuNode here is a Fu node, which is transformable.
            ((Transformable<IFuNode>)node).StageAnchorX(X);
        }
    }
}
