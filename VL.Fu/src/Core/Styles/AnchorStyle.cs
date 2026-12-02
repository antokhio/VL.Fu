using VL.Fu.Core.Styling;
using VL.Fu.Core.Transform;
using YogaSharp;

namespace VL.Fu.Core.Styles
{
    /// <summary>
    /// Sets the anchor, the point of the node's box that lands on its layout position, in one instruction.
    /// It sets the same values as <see cref="AnchorXStyle"/> and <see cref="AnchorYStyle"/>, so whichever runs later wins per axis.
    /// Without any anchor the top-left corner holds.
    /// </summary>
    /// <remarks>
    /// Each axis is points in layout units or a ratio of the node's size (stored as Yoga percent), so a ratio of 0.5 on both
    /// centers the node on its position. Both values are checked before anything is set,
    /// so an anchor with an unsupported value is skipped as a whole instead of setting only one axis.
    /// </remarks>
    public sealed record AnchorStyle(IReadOnlyList<IStyle> Inputs, YGValue X, YGValue Y) : Style<IFuNode>(Inputs)
    {
        public override void Build(IFuNode node)
        {
            YogaDimension.EnsureLength(X, "AnchorX");
            YogaDimension.EnsureLength(Y, "AnchorY");

            // A node only styles itself, so an IFuNode here is a Fu node, which is transformable.
            var transformable = (Transformable<IFuNode>)node;
            transformable.StageAnchorX(X);
            transformable.StageAnchorY(Y);
        }
    }
}
