using SkiaSharp;
using Stride.Core.Mathematics;
using VL.Core;
using VL.Fu.Core.Extensions;

namespace VL.Fu.Core.Interaction
{
    /// <summary>
    /// A shape that is both a hit test and an area test, so one shape can feed SetHitTest and SetAreaTest.
    /// The shapes Fu ships are <see cref="EmptyShape"/>, <see cref="RectShape"/> and <see cref="OutlineShape"/>.
    /// </summary>
    /// <remarks>
    /// A shape that hits nothing has no area. A patched class may implement <see cref="IHitTest"/> or <see cref="IAreaTest"/> alone.
    /// </remarks>
    public interface IShape : IHitTest, IAreaTest { }

    /// <summary>
    /// A shape that never hits the node itself, so the point reaches what is behind it.
    /// Its children are still hit. As an area it is empty: a marquee never selects the node and it adds no selection bounds.
    /// </summary>
    public sealed record EmptyShape : IShape
    {
        public bool HitTest(RectangleF layout, Vector2 localPoint) => false;

        public Optional<RectangleF> GetBounds(RectangleF layout, Matrix localToTarget) => default;
    }

    /// <summary>
    /// A shape on a rectangle: <see cref="Area"/>, or the node's box without one, grown by <see cref="Inflate"/> on every side.
    /// Without values it equals the node's own test, so it undoes an earlier shape.
    /// </summary>
    /// <remarks>
    /// The right and bottom edges belong to the neighbors, as for the box. A negative <see cref="Inflate"/> shrinks the rectangle,
    /// and nothing is hit once a side reaches zero; then it has no area either.
    /// </remarks>
    public sealed record RectShape(RectangleF? Area = null, float Inflate = 0) : IShape
    {
        public bool HitTest(RectangleF layout, Vector2 localPoint) =>
            HitShapes.Contains(HitShapes.Grow(Area ?? layout, Inflate), localPoint);

        public Optional<RectangleF> GetBounds(RectangleF layout, Matrix localToTarget) =>
            HitShapes.MapBounds(HitShapes.Grow(Area ?? layout, Inflate), localToTarget);
    }

    /// <summary>
    /// A shape on a band along the inside of <see cref="Area"/>, or of the node's box without one, <see cref="Thickness"/> wide.
    /// The hole lets the point reach what is behind the node, like the inside of a Yoga border.
    /// </summary>
    /// <remarks>
    /// When the band is wider than half the rectangle, the whole rectangle hits; a zero <see cref="Thickness"/> hits nothing.
    /// Each side of the band is half-open like the box: from 0 up to <see cref="Thickness"/> on the left,
    /// from Width − <see cref="Thickness"/> up to Width on the right.
    /// As an area it is the whole rectangle, since a marquee contains the band exactly when it contains the rectangle;
    /// with a zero <see cref="Thickness"/> it has none.
    /// </remarks>
    public sealed record OutlineShape(RectangleF? Area = null, float Thickness = 1) : IShape
    {
        public bool HitTest(RectangleF layout, Vector2 localPoint)
        {
            if (!(Thickness > 0))
                return false;

            var box = Area ?? layout;
            if (!HitShapes.Contains(box, localPoint))
                return false;

            var hole = HitShapes.Grow(box, -Thickness);
            return !HitShapes.Contains(hole, localPoint);
        }

        public Optional<RectangleF> GetBounds(RectangleF layout, Matrix localToTarget) =>
            Thickness > 0 ? HitShapes.MapBounds(Area ?? layout, localToTarget) : default;
    }

    internal static class HitShapes
    {
        /// <summary>
        /// The axis-aligned bounds of the corners of <paramref name="box"/> mapped by <paramref name="localToTarget"/>.
        /// Empty when a side of <paramref name="box"/> is zero or negative, since such a box contains no point.
        /// </summary>
        /// <remarks>
        /// Values that aren't finite pass through, so the selection provider can warn about them.
        /// </remarks>
        public static Optional<RectangleF> MapBounds(RectangleF box, in Matrix localToTarget)
        {
            if (box.Width <= 0 || box.Height <= 0)
                return default;

            var matrix = localToTarget.ToSKMatrix();
            var a = matrix.MapPoint(box.Left, box.Top);
            var b = matrix.MapPoint(box.Right, box.Top);
            var c = matrix.MapPoint(box.Right, box.Bottom);
            var d = matrix.MapPoint(box.Left, box.Bottom);
            var left = MathF.Min(MathF.Min(a.X, b.X), MathF.Min(c.X, d.X));
            var top = MathF.Min(MathF.Min(a.Y, b.Y), MathF.Min(c.Y, d.Y));
            var right = MathF.Max(MathF.Max(a.X, b.X), MathF.Max(c.X, d.X));
            var bottom = MathF.Max(MathF.Max(a.Y, b.Y), MathF.Max(c.Y, d.Y));
            return new RectangleF(left, top, right - left, bottom - top);
        }

        /// <summary>
        /// Grows <paramref name="box"/> by <paramref name="amount"/> on every side, keeping its center.
        /// A size that would turn negative is zero.
        /// </summary>
        public static RectangleF Grow(RectangleF box, float amount) =>
            new(
                box.X - amount,
                box.Y - amount,
                MathF.Max(0, box.Width + 2 * amount),
                MathF.Max(0, box.Height + 2 * amount)
            );

        /// <summary>
        /// Whether <paramref name="point"/> is inside <paramref name="box"/>, left and top edges included,
        /// right and bottom edges excluded, so an empty box contains nothing.
        /// </summary>
        public static bool Contains(RectangleF box, Vector2 point) =>
            point.X >= box.Left && point.X < box.Right && point.Y >= box.Top && point.Y < box.Bottom;
    }
}
