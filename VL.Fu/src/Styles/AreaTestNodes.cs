using VL.Core;
using VL.Core.Import;
using VL.Fu.Core.Interaction;
using VL.Fu.Core.Styles;
using VL.Fu.Core.Styling;
using VL.Model;

namespace VL.Fu.Styles
{
    /// <summary>
    /// Sets the test that gives the bounds a selection measures the node by, for the marquee and the selection bounds alike:
    /// a shape from Fu.Shapes, or a class of the patch implementing IAreaTest.
    /// Without a value it is not set here, so an earlier setter or the default, the node's box, holds.
    /// </summary>
    /// <remarks>
    /// The pointer doesn't use it; for that, connect the shape to SetHitTest as well. It doesn't make a selection movable.
    /// A marquee selects the node when it contains the bounds; with no bounds a marquee never selects it, while a click still can.
    /// The test is compared by reference, so a new instance every frame rebuilds the style every frame.
    /// </remarks>
    [ProcessNode(Name = "SetAreaTest")]
    public sealed class SetAreaTestNode : StyleNode
    {
        private IAreaTest? _areaTest;

        public SetAreaTestNode([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
            : base(nodeContext) => RebuildStyle();

        public void SetAreaTest(IAreaTest? areaTest = null)
        {
            if (ReferenceEquals(_areaTest, areaTest))
                return;

            _areaTest = areaTest;
            RebuildStyle();
        }

        protected override IStyle? BuildStyle(IReadOnlyList<IStyle> inputs) =>
            _areaTest is null ? null : new AreaTestStyle(inputs, _areaTest);
    }
}
