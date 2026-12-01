using VL.Fu.Core.Styles;
using VL.Fu.Core.Styling;
using Stride.Core.Mathematics;
using VL.Core;
using VL.Core.Import;
using VL.Model;

namespace VL.Fu.Styles
{
    /// <summary>
    /// Sets the transformation of the node, which moves, rotates and scales it about its transform origin,
    /// the top-left corner by default; set it with <c>SetTransformOrigin</c> or <c>SetTransformOrigin (Ratio)</c>.
    /// Without a value it is not set here, so an earlier setter or identity holds.
    /// </summary>
    [ProcessNode(Name = "SetTransform")]
    public sealed class SetTransformNode : StyleNode
    {
        private Optional<Matrix> _transform;

        public SetTransformNode([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
            : base(nodeContext) => RebuildStyle();

        public void SetTransform(Optional<Matrix> transform = default)
        {
            if (SetValue(ref _transform, ValidateFinite(transform, "Transform")))
                RebuildStyle();
        }

        protected override IStyle? BuildStyle(IReadOnlyList<IStyle> inputs) =>
            _transform.HasValue ? new TransformStyle(inputs, _transform.Value) : null;
    }

    /// <summary>
    /// Sets the point the node's transformation rotates and scales about, in layout units from its top-left corner.
    /// Without a value it is not set here, so an earlier setter or the default, the top-left corner, holds.
    /// </summary>
    /// <remarks>
    /// Layout units are DIPs for a root in a window, and the canvas's units under a canvas.
    /// It replaces an earlier <c>SetTransformOrigin (Ratio)</c>.
    /// </remarks>
    [ProcessNode(Name = "SetTransformOrigin")]
    public sealed class SetTransformOriginNode : StyleNode
    {
        private Optional<Vector2> _origin;

        public SetTransformOriginNode([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
            : base(nodeContext) => RebuildStyle();

        public void SetTransformOrigin(Optional<Vector2> origin = default)
        {
            if (SetValue(ref _origin, ValidateFinite(origin, "Origin")))
                RebuildStyle();
        }

        protected override IStyle? BuildStyle(IReadOnlyList<IStyle> inputs) =>
            _origin.HasValue ? new TransformOriginStyle(inputs, _origin.Value, Vector2.Zero) : null;
    }

    /// <summary>
    /// Sets the point the node's transformation rotates and scales about, relative to its size:
    /// (0, 0) is the top-left corner, (0.5, 0.5) the center and (1, 1) the bottom-right corner.
    /// Without a value it is not set here, so an earlier setter or the default, the top-left corner, holds.
    /// </summary>
    /// <remarks>
    /// The origin follows a size change. Values beyond 0 and 1 put it outside the node.
    /// It replaces an earlier <c>SetTransformOrigin</c>.
    /// </remarks>
    [ProcessNode(Name = "SetTransformOrigin (Ratio)")]
    public sealed class SetTransformOriginRatioNode : StyleNode
    {
        private Optional<Vector2> _ratio;

        public SetTransformOriginRatioNode([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
            : base(nodeContext) => RebuildStyle();

        public void SetTransformOriginRatio(Optional<Vector2> ratio = default)
        {
            if (SetValue(ref _ratio, ValidateFinite(ratio, "Ratio")))
                RebuildStyle();
        }

        protected override IStyle? BuildStyle(IReadOnlyList<IStyle> inputs) =>
            _ratio.HasValue ? new TransformOriginStyle(inputs, Vector2.Zero, _ratio.Value) : null;
    }
}
