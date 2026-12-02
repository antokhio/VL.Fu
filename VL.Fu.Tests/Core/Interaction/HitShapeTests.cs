using Stride.Core.Mathematics;
using VL.Fu.Core.Interaction;

namespace VL.Fu.Tests.Core.Interaction
{
    /// <summary>
    /// The built-in hit shapes on a 100 × 50 box at the node's origin.
    /// </summary>
    [TestClass]
    public sealed class HitShapeTests
    {
        private static readonly RectangleF Box = new(0, 0, 100, 50);

        private static bool Hits(IHitTest shape, float x, float y) => shape.HitTest(Box, new Vector2(x, y));

        [TestMethod]
        [DataRow(0f, 0f)]
        [DataRow(50f, 25f)]
        [DataRow(150f, 25f)]
        public void EmptyShape_NeverHits(float x, float y)
        {
            Assert.IsFalse(Hits(new EmptyShape(), x, y));
        }

        [TestMethod]
        [DataRow(0f, 0f, true)]
        [DataRow(99.5f, 49.5f, true)]
        [DataRow(100f, 25f, false, DisplayName = "Right edge")]
        [DataRow(50f, 50f, false, DisplayName = "Bottom edge")]
        [DataRow(-0.5f, 25f, false)]
        public void RectShape_WithoutValues_IsTheBox_HalfOpen(float x, float y, bool hit)
        {
            Assert.AreEqual(hit, Hits(new RectShape(), x, y));
        }

        [TestMethod]
        public void RectShape_Area_ReplacesTheBox()
        {
            var shape = new RectShape(new RectangleF(10, 10, 20, 20));

            Assert.IsTrue(Hits(shape, 15, 15));
            Assert.IsFalse(Hits(shape, 5, 5));
            Assert.IsFalse(Hits(shape, 50, 25));
        }

        [TestMethod]
        public void RectShape_Inflate_HitsOutsideTheBox()
        {
            var shape = new RectShape(Inflate: 10);

            Assert.IsTrue(Hits(shape, -10, -10));
            Assert.IsTrue(Hits(shape, 109.5f, 59.5f));
            Assert.IsFalse(Hits(shape, 110, 25));
        }

        [TestMethod]
        public void RectShape_NegativeInflate_Shrinks_AndAnEmptiedBoxHitsNothing()
        {
            var shrunk = new RectShape(Inflate: -10);
            Assert.IsFalse(Hits(shrunk, 5, 25));
            Assert.IsTrue(Hits(shrunk, 10, 25));

            var emptied = new RectShape(Inflate: -25);
            Assert.IsFalse(Hits(emptied, 50, 25));
            Assert.IsFalse(Hits(emptied, 25, 25));
        }

        [TestMethod]
        [DataRow(0f, 25f, true, DisplayName = "Left edge")]
        [DataRow(5.5f, 25f, true, DisplayName = "Inside the left band")]
        [DataRow(6f, 25f, false, DisplayName = "Left edge of the hole")]
        [DataRow(50f, 25f, false, DisplayName = "Hole")]
        [DataRow(93.5f, 25f, false, DisplayName = "Right edge of the hole")]
        [DataRow(94f, 25f, true, DisplayName = "Right band")]
        [DataRow(99.5f, 25f, true)]
        [DataRow(100f, 25f, false, DisplayName = "Right edge of the box")]
        [DataRow(50f, 0f, true, DisplayName = "Top band")]
        [DataRow(50f, 44f, true, DisplayName = "Bottom band")]
        [DataRow(50f, 43.5f, false)]
        [DataRow(-1f, 25f, false, DisplayName = "Outside")]
        public void OutlineShape_HitsTheBandInsideTheBox_NotTheHole(float x, float y, bool hit)
        {
            Assert.AreEqual(hit, Hits(new OutlineShape(Thickness: 6), x, y));
        }

        [TestMethod]
        public void OutlineShape_ThickerThanHalfTheBox_IsSolid()
        {
            var shape = new OutlineShape(Thickness: 25);

            Assert.IsTrue(Hits(shape, 50, 25));
            Assert.IsTrue(Hits(shape, 50, 24.5f));
        }

        [TestMethod]
        [DataRow(0f, 0f)]
        [DataRow(50f, 25f)]
        [DataRow(99.5f, 49.5f)]
        public void OutlineShape_ZeroThickness_HitsNothing(float x, float y)
        {
            Assert.IsFalse(Hits(new OutlineShape(Thickness: 0), x, y));
        }

        [TestMethod]
        public void OutlineShape_Area_OnAZeroSizedLayout_HitsTheAreasBand()
        {
            var shape = new OutlineShape(new RectangleF(-10, -10, 20, 20), 2);
            var layout = new RectangleF(0, 0, 0, 0);

            Assert.IsTrue(shape.HitTest(layout, new Vector2(-10, 0)));
            Assert.IsTrue(shape.HitTest(layout, new Vector2(9, 0)));
            Assert.IsFalse(shape.HitTest(layout, new Vector2(0, 0)));
            Assert.IsFalse(shape.HitTest(layout, new Vector2(10, 0)));
        }
    }
}
