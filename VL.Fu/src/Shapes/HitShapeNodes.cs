using Stride.Core.Mathematics;
using VL.Core;
using VL.Core.Import;
using VL.Fu.Core.Base;
using VL.Fu.Core.Interaction;
using VL.Lib.Collections;
using VL.Model;

namespace VL.Fu.Shapes
{
    /// <summary>
    /// A shape that never hits the node itself, so the pointer reaches what is behind it while its children are still hit.
    /// As an area it is empty, so a marquee never selects the node. Connect it to SetHitTest or SetAreaTest.
    /// </summary>
    [ProcessNode(Name = "EmptyShape")]
    public sealed class EmptyShapeNode : NodeBase
    {
        private static readonly EmptyShape Shape = new();

        public EmptyShapeNode([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
            : base(nodeContext) { }

        public IShape Output => Shape;
    }

    /// <summary>
    /// A rectangle shape: Area, or the node's box without one, grown by Inflate on every side, in the node's units.
    /// A positive Inflate gives a small handle a forgiving target; a negative one shrinks it.
    /// Without values it equals the node's box, so it undoes an earlier shape. Connect it to SetHitTest or SetAreaTest.
    /// </summary>
    /// <remarks>
    /// As an area it is the same rectangle, and it has none once a side reaches zero. For a hit slop the selection shouldn't see,
    /// connect it to SetHitTest only.
    /// The output keeps its reference while the values don't change. Invalid values are ignored with a warning and give no output,
    /// so SetHitTest and SetAreaTest leave the test to earlier setters.
    /// </remarks>
    [ProcessNode(Name = "RectShape")]
    public sealed class RectShapeNode : NodeBase
    {
        private Optional<RectangleF> _area;
        private float _inflate;
        private IShape? _output = new RectShape();

        public RectShapeNode([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
            : base(nodeContext) { }

        public IShape? Output => _output;

        public void SetRectShape(Optional<RectangleF> area = default, float inflate = 0)
        {
            // Checked on every call, so the warning stays on the node while the value is invalid.
            var valid = ShapeValues.IsValidArea(this, area) && ShapeValues.IsFinite(this, inflate, "Inflate");
            if (ShapeValues.Same(_area, area) && _inflate.Equals(inflate))
                return;

            _area = area;
            _inflate = inflate;
            _output = valid ? new RectShape(ShapeValues.ToNullable(area), inflate) : null;
        }
    }

    /// <summary>
    /// A hollow shape: a band Thickness wide along the inside of Area, or of the node's box without one, in the node's units.
    /// The border hits the node; the hole lets the pointer reach what is behind it, while the node's children are still hit.
    /// A zero Thickness hits nothing. Connect it to SetHitTest or SetAreaTest.
    /// </summary>
    /// <remarks>
    /// The band lies inside the box like a Yoga border. To match a Skia stroke of width t centered on the box,
    /// pass the box grown by t / 2 as Area and t as Thickness.
    /// As an area it is the whole rectangle, since a marquee contains the band exactly when it contains the rectangle;
    /// a zero Thickness has no area.
    /// The output keeps its reference while the values don't change. Invalid values are ignored with a warning and give no output,
    /// so SetHitTest and SetAreaTest leave the test to earlier setters.
    /// </remarks>
    [ProcessNode(Name = "OutlineShape")]
    public sealed class OutlineShapeNode : NodeBase
    {
        private Optional<RectangleF> _area;
        private float _thickness = 1;
        private IShape? _output = new OutlineShape();

        public OutlineShapeNode([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
            : base(nodeContext) { }

        public IShape? Output => _output;

        public void SetOutlineShape(Optional<RectangleF> area = default, float thickness = 1)
        {
            // Checked on every call, so the warning stays on the node while the value is invalid.
            var valid = ShapeValues.IsValidArea(this, area) && ShapeValues.IsNonNegative(this, thickness, "Thickness");
            if (ShapeValues.Same(_area, area) && _thickness.Equals(thickness))
                return;

            _area = area;
            _thickness = thickness;
            _output = valid ? new OutlineShape(ShapeValues.ToNullable(area), thickness) : null;
        }
    }

    /// <summary>
    /// A hit test on the segments of a line strip: a point hits within Tolerance of a segment, in the node's units.
    /// Closed connects the last point back to the first; the interior is never hit. Connect it to SetHitTest or the node's HitTest pin.
    /// </summary>
    /// <remarks>
    /// The node's box is ignored, so put the strip on a 0 × 0 node at the origin of the points' space.
    /// It is a hit test only, so a marquee and the selection bounds still measure the box of the node or its selectable ancestor.
    /// For points that change during an edit, use the node's HitTest pin: a new output through SetHitTest restyles the node.
    /// The points are copied, and the output keeps its reference while their values, Closed and Tolerance don't change,
    /// also when the same list was edited in place. Null points hit nothing. A point that isn't finite or a negative Tolerance
    /// is ignored with a warning and gives no output, so SetHitTest and the HitTest pin leave the test to earlier setters.
    /// </remarks>
    [ProcessNode(Name = "PolylineHitTest")]
    public sealed class PolylineHitTestNode : NodeBase
    {
        private Spread<Vector2> _points = Spread<Vector2>.Empty;
        private bool _closed;
        private float _tolerance = 1;
        private IHitTest? _output = new PolylineHitTest(Spread<Vector2>.Empty, false, 1);

        public PolylineHitTestNode([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
            : base(nodeContext) { }

        public IHitTest? Output => _output;

        public void SetPolylineHitTest(IReadOnlyList<Vector2>? points = null, bool closed = false, float tolerance = 1)
        {
            points ??= Spread<Vector2>.Empty;

            // Checked on every call, so the warning stays on the node while the value is invalid.
            var valid = ArePointsFinite(points) && ShapeValues.IsNonNegative(this, tolerance, "Tolerance");
            if (SamePoints(_points, points) && _closed == closed && _tolerance.Equals(tolerance))
                return;

            _points = Spread.Create(points.ToArray());
            _closed = closed;
            _tolerance = tolerance;
            _output = valid ? new PolylineHitTest(_points, closed, tolerance) : null;
        }

        private bool ArePointsFinite(IReadOnlyList<Vector2> points)
        {
            for (var i = 0; i < points.Count; i++)
            {
                var p = points[i];
                if (!float.IsFinite(p.X) || !float.IsFinite(p.Y))
                {
                    this.LogWarning($"Points must be finite, got {p} at {i}. It is ignored.");
                    return false;
                }
            }

            return true;
        }

        private static bool SamePoints(Spread<Vector2> snapshot, IReadOnlyList<Vector2> points)
        {
            if (snapshot.Count != points.Count)
                return false;

            for (var i = 0; i < points.Count; i++)
            {
                if (!snapshot[i].Equals(points[i]))
                    return false;
            }

            return true;
        }
    }

    /// <summary>
    /// Checks the pins of the shape nodes and reports invalid values on the node, in the wording of the style nodes.
    /// </summary>
    internal static class ShapeValues
    {
        public static bool Same(Optional<RectangleF> a, Optional<RectangleF> b) =>
            a.HasValue == b.HasValue && (!a.HasValue || a.Value.Equals(b.Value));

        public static RectangleF? ToNullable(Optional<RectangleF> area) =>
            area.HasValue ? area.Value : null;

        public static bool IsValidArea(NodeBase node, Optional<RectangleF> area)
        {
            if (!area.HasValue)
                return true;

            var a = area.Value;
            if (!float.IsFinite(a.X) || !float.IsFinite(a.Y) || !float.IsFinite(a.Width) || !float.IsFinite(a.Height))
            {
                node.LogWarning($"Area must have finite components, got {a}. It is ignored.");
                return false;
            }

            if (a.Width < 0 || a.Height < 0)
            {
                node.LogWarning($"Area can't have a negative size, got {a}. It is ignored.");
                return false;
            }

            return true;
        }

        public static bool IsFinite(NodeBase node, float value, string name)
        {
            if (float.IsFinite(value))
                return true;

            node.LogWarning($"{name} must be a finite number, got {value}. It is ignored.");
            return false;
        }

        public static bool IsNonNegative(NodeBase node, float value, string name)
        {
            if (!IsFinite(node, value, name))
                return false;

            if (value >= 0)
                return true;

            node.LogWarning($"{name} can't be negative, got {value}. It is ignored.");
            return false;
        }
    }
}
