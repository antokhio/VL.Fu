using System.Runtime.CompilerServices;
using VL.Fu.Core.Interaction;
using VL.Fu.Core.Styling;

namespace VL.Fu.Core.Styles
{
    /// <summary>
    /// Sets the test that decides whether a point hits the node itself, after its children missed.
    /// Without it the node's box is hit.
    /// </summary>
    /// <remarks>
    /// The pass commits only when the styled test is another instance than at the last commit, like <see cref="PointerEventsStyle"/>,
    /// so a test set directly on the node is kept until the style changes it.
    /// <see cref="HitTest"/> is compared by reference, here and at the commit: a patched test doesn't promise value equality.
    /// </remarks>
    public sealed record HitTestStyle(IReadOnlyList<IStyle> Inputs, IHitTest HitTest) : Style<IFuNode>(Inputs)
    {
        public override void Build(IFuNode node)
        {
            if (HitTest is null)
                throw new ArgumentNullException(nameof(HitTest), "HitTest can't be empty.");

            // A node only styles itself, so an IFuNode here is a Fu node, which is interactive.
            ((Interactive<IFuNode>)node).StageHitTest(HitTest);
        }

        public bool Equals(HitTestStyle? other) =>
            base.Equals(other) && ReferenceEquals(HitTest, other!.HitTest);

        public override int GetHashCode() =>
            HashCode.Combine(base.GetHashCode(), RuntimeHelpers.GetHashCode(HitTest));
    }
}
