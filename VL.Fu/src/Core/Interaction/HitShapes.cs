using Stride.Core.Mathematics;

namespace VL.Fu.Core.Interaction
{
    /// <summary>
    /// A hit test that never hits the node itself, so the point reaches what is behind it.
    /// Its children are still hit.
    /// </summary>
    public sealed record EmptyShape : IHitTest
    {
        public bool HitTest(RectangleF layout, Vector2 localPoint) => false;
    }

    /// <summary>
    /// A hit test on a rectangle: <see cref="Area"/>, or the node's box without one, grown by <see cref="Inflate"/> on every side.
    /// Without values it equals the node's own test, so it undoes an earlier shape.
    /// </summary>
    /// <remarks>
    /// The right and bottom edges belong to the neighbors, as for the box. A negative <see cref="Inflate"/> shrinks the rectangle,
    /// and nothing is hit once a side reaches zero.
    /// </remarks>
    public sealed record RectShape(RectangleF? Area = null, float Inflate = 0) : IHitTest
    {
        public bool HitTest(RectangleF layout, Vector2 localPoint) =>
            HitShapes.Contains(HitShapes.Grow(Area ?? layout, Inflate), localPoint);
    }

    /// <summary>
    /// A hit test on a band along the inside of <see cref="Area"/>, or of the node's box without one, <see cref="Thickness"/> wide.
    /// The hole lets the point reach what is behind the node, like the inside of a Yoga border.
    /// </summary>
    /// <remarks>
    /// When the band is wider than half the rectangle, the whole rectangle hits; a zero <see cref="Thickness"/> hits nothing.
    /// Each side of the band is half-open like the box: from 0 up to <see cref="Thickness"/> on the left,
    /// from Width − <see cref="Thickness"/> up to Width on the right.
    /// </remarks>
    public sealed record OutlineShape(RectangleF? Area = null, float Thickness = 1) : IHitTest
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
    }

    internal static class HitShapes
    {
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
