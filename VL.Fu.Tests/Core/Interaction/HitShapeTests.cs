using SkiaSharp;
using Stride.Core.Mathematics;
using VL.Fu.Core.Extensions;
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

        private static RectangleF? Bounds(IAreaTest shape, Matrix localToTarget, RectangleF? layout = null)
        {
            var bounds = shape.GetBounds(layout ?? Box, localToTarget);
            return bounds.HasValue ? bounds.Value : null;
        }

        [TestMethod]
        public void GetBounds_AtIdentity_IsTheShapesRectangle()
        {
            Assert.AreEqual(Box, Bounds(new RectShape(), Matrix.Identity));
            Assert.AreEqual(new RectangleF(-5, -5, 110, 60), Bounds(new RectShape(Inflate: 5), Matrix.Identity));
            Assert.AreEqual(new RectangleF(10, 10, 20, 20), Bounds(new RectShape(new RectangleF(10, 10, 20, 20)), Matrix.Identity));
            Assert.AreEqual(Box, Bounds(new OutlineShape(Thickness: 4), Matrix.Identity), "The hole doesn't matter.");
            Assert.AreEqual(Box, Bounds(new OutlineShape(Thickness: 40), Matrix.Identity));
        }

        /// <summary>
        /// Turned by 90° and moved by (200, 0), the 100 × 50 box covers (150, 0)–(200, 100).
        /// </summary>
        [TestMethod]
        public void GetBounds_UnderARotation_AreTheBoundsOfTheMappedCorners()
        {
            var matrix = SKMatrix.CreateRotationDegrees(90).PostConcat(SKMatrix.CreateTranslation(200, 0)).ToMatrix();

            foreach (var shape in new IAreaTest[] { new RectShape(), new OutlineShape(Thickness: 4) })
            {
                var bounds = Bounds(shape, matrix)!.Value;
                Assert.AreEqual(150, bounds.X, 1e-3f);
                Assert.AreEqual(0, bounds.Y, 1e-3f);
                Assert.AreEqual(50, bounds.Width, 1e-3f);
                Assert.AreEqual(100, bounds.Height, 1e-3f);
            }
        }

        [TestMethod]
        public void GetBounds_Area_OnAZeroSizedLayout_IsTheArea()
        {
            var layout = new RectangleF(0, 0, 0, 0);
            var area = new RectangleF(-5, -5, 10, 10);
            var moved = Matrix.Translation(30, 30, 0);

            Assert.AreEqual(new RectangleF(25, 25, 10, 10), Bounds(new RectShape(area), moved, layout));
            Assert.AreEqual(new RectangleF(25, 25, 10, 10), Bounds(new OutlineShape(area, 2), moved, layout));
            Assert.IsNull(Bounds(new RectShape(), moved, layout), "The zero-sized box has no area.");
            Assert.IsNull(Bounds(new OutlineShape(), moved, layout));
        }

        [TestMethod]
        public void GetBounds_OfAShapeThatHitsNothing_IsEmpty()
        {
            Assert.IsNull(Bounds(new EmptyShape(), Matrix.Identity));
            Assert.IsNull(Bounds(new OutlineShape(Thickness: 0), Matrix.Identity));
            Assert.IsNull(Bounds(new RectShape(Inflate: -25), Matrix.Identity), "The 50 high box shrunk to zero.");
            Assert.IsNull(Bounds(new RectShape(Inflate: -60), Matrix.Identity));
        }

        [TestMethod]
        public void GetBounds_NaN_GivesBoundsThatArentFinite()
        {
            var bounds = Bounds(new RectShape(Inflate: float.NaN), Matrix.Identity);

            Assert.IsTrue(bounds.HasValue);
            Assert.IsFalse(float.IsFinite(bounds.Value.X) && float.IsFinite(bounds.Value.Width));
        }
    }
}
