using VL.Fu.Core.Styling;
using VL.Fu.Core.Transform;
using YogaSharp;

namespace VL.Fu.Core.Styles
{
    /// <summary>
    /// Sets the vertical part of the anchor, the point of the node's box that lands on its layout position,
    /// from the top edge: points in layout units, or a ratio of the node's height (stored as Yoga percent).
    /// Sets the same value as the Y of <see cref="AnchorStyle"/>, so the later instruction wins.
    /// </summary>
    /// <remarks>
    /// The anchor moves the node like a translation, without affecting the layout, so siblings keep their places.
    /// </remarks>
    public sealed record AnchorYStyle(IReadOnlyList<IStyle> Inputs, YGValue Y) : Style<IFuNode>(Inputs)
    {
        public override void Build(IFuNode node)
        {
            YogaDimension.EnsureLength(Y, "AnchorY");

            // A node only styles itself, so an IFuNode here is a Fu node, which is transformable.
            ((Transformable<IFuNode>)node).StageAnchorY(Y);
        }
    }
}
