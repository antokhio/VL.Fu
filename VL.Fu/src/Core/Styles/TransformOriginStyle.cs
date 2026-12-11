using VL.Fu.Core.Styling;
using VL.Fu.Core.Transform;
using Stride.Core.Mathematics;

namespace VL.Fu.Core.Styles
{
    /// <summary>
    /// Sets the point the node's transformation rotates and scales about, from its top-left corner:
    /// <see cref="Offset"/> in layout units plus <see cref="Ratio"/> of the node's size, so a ratio of (0.5, 0.5) is the center.
    /// Without it the top-left corner holds.
    /// </summary>
    /// <remarks>
    /// A ratio origin follows a size change; values beyond the box put the origin outside it. All values must be finite.
    /// The pass commits only when the styled origin changed, like <see cref="TransformStyle"/>.
    /// </remarks>
    public sealed record TransformOriginStyle(IReadOnlyList<IStyle> Inputs, Vector2 Offset, Vector2 Ratio) : Style<IFuNode>(Inputs)
    {
        public override void Build(IFuNode node)
        {
            if (!float.IsFinite(Offset.X) || !float.IsFinite(Offset.Y))
                throw new ArgumentOutOfRangeException(nameof(Offset), Offset, "Transform origin offset must be finite.");
            if (!float.IsFinite(Ratio.X) || !float.IsFinite(Ratio.Y))
                throw new ArgumentOutOfRangeException(nameof(Ratio), Ratio, "Transform origin ratio must be finite.");

            // A node only styles itself, so an IFuNode here is a Fu node, which is transformable.
            ((Transformable<IFuNode>)node).StageTransformOrigin(Offset, Ratio);
        }
    }
}
