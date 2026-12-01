using VL.Fu.Core.Styles;
using VL.Fu.Core.Styling;
using Stride.Core.Mathematics;
using VL.Core;
using VL.Core.Import;
using VL.Model;
using YogaSharp;

namespace VL.Fu.Styles
{
    /// <summary>
    /// Sets the horizontal anchor in layout units from the left edge: the point of the node that lands on its position.
    /// Without a value it is not set here, so an earlier setter or the default, the left edge, holds.
    /// </summary>
    /// <remarks>
    /// The anchor moves the node without affecting the layout, so siblings keep their places.
    /// </remarks>
    [ProcessNode(Name = "SetAnchorX")]
    public sealed class SetAnchorXNode : StyleNode
    {
        private Optional<float> _x;

        public SetAnchorXNode([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
            : base(nodeContext) => RebuildStyle();

        public void SetAnchorX(Optional<float> x = default)
        {
            if (SetValue(ref _x, ValidateFinite(x, "AnchorX")))
                RebuildStyle();
        }

        protected override IStyle? BuildStyle(IReadOnlyList<IStyle> inputs) =>
            _x.HasValue ? new AnchorXStyle(inputs, YGValue.Point(_x.Value)) : null;
    }

    /// <summary>
    /// Sets the horizontal anchor relative to the node's width: 0 is the left edge, 0.5 the center and 1 the right edge.
    /// Without a value it is not set here, so an earlier setter or the default, the left edge, holds.
    /// </summary>
    /// <remarks>
    /// The anchor moves the node without affecting the layout, so siblings keep their places.
    /// Values beyond 0 and 1 put the anchor outside the node.
    /// </remarks>
    [ProcessNode(Name = "SetAnchorX (Ratio)")]
    public sealed class SetAnchorXRatioNode : StyleNode
    {
        private Optional<float> _ratio;

        public SetAnchorXRatioNode([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
            : base(nodeContext) => RebuildStyle();

        public void SetAnchorXRatio(Optional<float> ratio = default)
        {
            if (SetValue(ref _ratio, ValidateFinite(ratio, "Ratio")))
                RebuildStyle();
        }

        protected override IStyle? BuildStyle(IReadOnlyList<IStyle> inputs) =>
            _ratio.HasValue ? new AnchorXStyle(inputs, YogaValues.Ratio(_ratio.Value)) : null;
    }

    /// <summary>
    /// Sets the vertical anchor in layout units from the top edge: the point of the node that lands on its position.
    /// Without a value it is not set here, so an earlier setter or the default, the top edge, holds.
    /// </summary>
    /// <remarks>
    /// The anchor moves the node without affecting the layout, so siblings keep their places.
    /// </remarks>
    [ProcessNode(Name = "SetAnchorY")]
    public sealed class SetAnchorYNode : StyleNode
    {
        private Optional<float> _y;

        public SetAnchorYNode([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
            : base(nodeContext) => RebuildStyle();

        public void SetAnchorY(Optional<float> y = default)
        {
            if (SetValue(ref _y, ValidateFinite(y, "AnchorY")))
                RebuildStyle();
        }

        protected override IStyle? BuildStyle(IReadOnlyList<IStyle> inputs) =>
            _y.HasValue ? new AnchorYStyle(inputs, YGValue.Point(_y.Value)) : null;
    }

    /// <summary>
    /// Sets the vertical anchor relative to the node's height: 0 is the top edge, 0.5 the center and 1 the bottom edge.
    /// Without a value it is not set here, so an earlier setter or the default, the top edge, holds.
    /// </summary>
    /// <remarks>
    /// The anchor moves the node without affecting the layout, so siblings keep their places.
    /// Values beyond 0 and 1 put the anchor outside the node.
    /// </remarks>
    [ProcessNode(Name = "SetAnchorY (Ratio)")]
    public sealed class SetAnchorYRatioNode : StyleNode
    {
        private Optional<float> _ratio;

        public SetAnchorYRatioNode([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
            : base(nodeContext) => RebuildStyle();

        public void SetAnchorYRatio(Optional<float> ratio = default)
        {
            if (SetValue(ref _ratio, ValidateFinite(ratio, "Ratio")))
                RebuildStyle();
        }

        protected override IStyle? BuildStyle(IReadOnlyList<IStyle> inputs) =>
            _ratio.HasValue ? new AnchorYStyle(inputs, YogaValues.Ratio(_ratio.Value)) : null;
    }

    /// <summary>
    /// Sets both axes of the anchor in layout units from the top-left corner: the point of the node that lands on its position.
    /// Without a value it is not set here, so earlier setters or the default, the top-left corner, hold.
    /// </summary>
    /// <remarks>
    /// The anchor moves the node without affecting the layout, so siblings keep their places.
    /// </remarks>
    [ProcessNode(Name = "SetAnchor")]
    public sealed class SetAnchorNode : StyleNode
    {
        private Optional<Vector2> _anchor;

        public SetAnchorNode([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
            : base(nodeContext) => RebuildStyle();

        public void SetAnchor(Optional<Vector2> anchor = default)
        {
            if (SetValue(ref _anchor, ValidateFinite(anchor, "Anchor")))
                RebuildStyle();
        }

        protected override IStyle? BuildStyle(IReadOnlyList<IStyle> inputs) =>
            _anchor.HasValue
                ? new AnchorStyle(inputs, YGValue.Point(_anchor.Value.X), YGValue.Point(_anchor.Value.Y))
                : null;
    }

    /// <summary>
    /// Sets both axes of the anchor relative to the node's size: (0, 0) is the top-left corner,
    /// (0.5, 0.5) the center and (1, 1) the bottom-right corner.
    /// Without a value it is not set here, so earlier setters or the default, the top-left corner, hold.
    /// </summary>
    /// <remarks>
    /// The anchor moves the node without affecting the layout, so siblings keep their places.
    /// Values beyond 0 and 1 put the anchor outside the node.
    /// </remarks>
    [ProcessNode(Name = "SetAnchor (Ratio)")]
    public sealed class SetAnchorRatioNode : StyleNode
    {
        private Optional<Vector2> _ratio;

        public SetAnchorRatioNode([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
            : base(nodeContext) => RebuildStyle();

        public void SetAnchorRatio(Optional<Vector2> ratio = default)
        {
            if (SetValue(ref _ratio, ValidateFinite(ratio, "Ratio")))
                RebuildStyle();
        }

        protected override IStyle? BuildStyle(IReadOnlyList<IStyle> inputs) =>
            _ratio.HasValue
                ? new AnchorStyle(inputs, YogaValues.Ratio(_ratio.Value.X), YogaValues.Ratio(_ratio.Value.Y))
                : null;
    }
}
