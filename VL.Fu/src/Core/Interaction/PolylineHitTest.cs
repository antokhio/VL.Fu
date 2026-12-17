using Stride.Core.Mathematics;

namespace VL.Fu.Core.Interaction
{
    /// <summary>
    /// A hit test on the segments of a line strip: a point hits when it lies within <see cref="Tolerance"/> of a segment,
    /// measured in the node's own units. With <see cref="Closed"/> the last point connects back to the first.
    /// </summary>
    /// <remarks>
    /// The node's box is ignored, so the strip works on a 0 × 0 node placed at the origin of the points' space.
    /// The interior of a closed strip is never hit, and an empty strip hits nothing. A repeated point measures to itself,
    /// so a single point hits within <see cref="Tolerance"/> of it.
    /// It is a hit test only: a marquee and the selection bounds still measure the node's box.
    /// For a constant tolerance on screen, divide the DIP tolerance by the node's units per DIP, including the zoom;
    /// under a non-uniform scale the band is wider on screen along the stretched axis.
    /// Each query walks every segment, which suits hand-edited contours.
    /// </remarks>
    public sealed record PolylineHitTest(IReadOnlyList<Vector2> Points, bool Closed, float Tolerance) : IHitTest
    {
        public bool HitTest(RectangleF layout, Vector2 localPoint)
        {
            var points = Points;
            var count = points.Count;
            if (count == 0)
                return false;

            var toleranceSquared = Tolerance * Tolerance;
            if (count == 1)
                return Vector2.DistanceSquared(points[0], localPoint) <= toleranceSquared;

            for (var i = 0; i < count - 1; i++)
            {
                if (DistanceSquared(points[i], points[i + 1], localPoint) <= toleranceSquared)
                    return true;
            }

            return Closed && DistanceSquared(points[count - 1], points[0], localPoint) <= toleranceSquared;
        }

        /// <summary>
        /// The squared distance from <paramref name="point"/> to the segment from <paramref name="a"/> to <paramref name="b"/>,
        /// or to <paramref name="a"/> when the segment has no length.
        /// </summary>
        private static float DistanceSquared(Vector2 a, Vector2 b, Vector2 point)
        {
            var segment = b - a;
            var lengthSquared = segment.LengthSquared();
            if (lengthSquared <= 0)
                return Vector2.DistanceSquared(a, point);

            var t = Math.Clamp(Vector2.Dot(point - a, segment) / lengthSquared, 0f, 1f);
            return Vector2.DistanceSquared(a + segment * t, point);
        }
    }
}
