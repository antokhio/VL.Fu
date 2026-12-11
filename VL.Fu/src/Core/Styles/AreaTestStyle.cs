using System.Runtime.CompilerServices;
using VL.Fu.Core.Interaction;
using VL.Fu.Core.Styling;

namespace VL.Fu.Core.Styles
{
    /// <summary>
    /// Sets the test that gives the bounds a selection measures the node by, for the marquee and the selection bounds alike.
    /// Without it the node's box is measured.
    /// </summary>
    /// <remarks>
    /// The pass commits only when the styled test is another instance than at the last commit, like <see cref="HitTestStyle"/>,
    /// so a test set directly on the node is kept until the style changes it.
    /// <see cref="AreaTest"/> is compared by reference, here and at the commit: a patched test doesn't promise value equality.
    /// </remarks>
    public sealed record AreaTestStyle(IReadOnlyList<IStyle> Inputs, IAreaTest AreaTest) : Style<IFuNode>(Inputs)
    {
        public override void Build(IFuNode node)
        {
            if (AreaTest is null)
                throw new ArgumentNullException(nameof(AreaTest), "AreaTest can't be empty.");

            // A node only styles itself, so an IFuNode here is a Fu node, which is interactive.
            ((Interactive<IFuNode>)node).StageAreaTest(AreaTest);
        }

        public bool Equals(AreaTestStyle? other) =>
            base.Equals(other) && ReferenceEquals(AreaTest, other!.AreaTest);

        public override int GetHashCode() =>
            HashCode.Combine(base.GetHashCode(), RuntimeHelpers.GetHashCode(AreaTest));
    }
}
