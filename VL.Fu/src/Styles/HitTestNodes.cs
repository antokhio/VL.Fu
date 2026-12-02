using VL.Core;
using VL.Core.Import;
using VL.Fu.Core.Interaction;
using VL.Fu.Core.Styles;
using VL.Fu.Core.Styling;
using VL.Model;

namespace VL.Fu.Styles
{
    /// <summary>
    /// Sets the test that decides whether a point hits the node itself, after its children missed:
    /// a shape from Fu.Shapes, or a class of the patch implementing IHitTest.
    /// Without a value it is not set here, so an earlier setter or the default, the node's box, holds.
    /// </summary>
    /// <remarks>
    /// Only the pointer uses it; a marquee and the selection bounds still measure the node's box.
    /// The test is compared by reference, so a new instance every frame rebuilds the style every frame.
    /// </remarks>
    [ProcessNode(Name = "SetHitTest")]
    public sealed class SetHitTestNode : StyleNode
    {
        private IHitTest? _hitTest;

        public SetHitTestNode([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
            : base(nodeContext) => RebuildStyle();

        public void SetHitTest(IHitTest? hitTest = null)
        {
            if (ReferenceEquals(_hitTest, hitTest))
                return;

            _hitTest = hitTest;
            RebuildStyle();
        }

        protected override IStyle? BuildStyle(IReadOnlyList<IStyle> inputs) =>
            _hitTest is null ? null : new HitTestStyle(inputs, _hitTest);
    }
}
