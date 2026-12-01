using VL.Fu.Core.Styling;
using VL.Fu.Core.Transform;
using Stride.Core.Mathematics;

namespace VL.Fu.Core.Styles
{
    /// <summary>
    /// Sets the transformation of the node, moving, rotating or scaling it about its transform origin,
    /// the top-left corner by default, without affecting the layout.
    /// </summary>
    /// <remarks>
    /// The pass commits only when the styled matrix changed, so a directly set transformation is kept until then,
    /// and removing the style commits identity. Mixing both on one node is defined but not intended.
    /// </remarks>
    public sealed record TransformStyle(IReadOnlyList<IStyle> Inputs, Matrix Transform) : Style<IFuNode>(Inputs)
    {
        // A node only styles itself, so an IFuNode here is a Fu node, which is transformable.
        public override void Build(IFuNode node) => ((Transformable<IFuNode>)node).StageTransformation(Transform);
    }
}
