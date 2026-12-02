using Stride.Core.Mathematics;
using VL.Core;
using VL.Fu.Behaviors;
using VL.Fu.Core.Interaction.Recognizers;
using VL.Lib.IO;

namespace VL.Fu.Tests.Behaviors
{
    /// <summary>
    /// <see cref="CanvasProvider.PanLimit"/> with the canvas on Front (at (30, 30), 40 × 40) and Child as the content.
    /// With an identity view a point of Child shows at the same point of Front, so the limit is easy to read in Front's space.
    /// </summary>
    [TestClass]
    public sealed class CanvasPanLimitTests
    {
        private static readonly Vector2 ChildPosition = new(30, 30);
        private const float ChildSize = 10;

        [TestMethod]
        [DataRow(90f, 20f)]
        [DataRow(30f, -20f)]
        public void Pan_StopsWhereAnEdgeOfTheLimitMeetsTheEdgeOfTheCanvas(float toX, float expectedX)
        {
            using var scene = new BehaviorScene();
            using var view = new Recorder<Matrix>(Matrix.Identity);
            var canvas = Connect(new CanvasProvider(null!), view);
            canvas.SetPanLimit(Limit(-20, -20, 80, 80));
            scene.Attach(scene.Front, canvas);

            scene.Down(60, 60, MouseButtons.Right);
            scene.Move(toX, 60);

            Assert.AreEqual(Matrix.Translation(expectedX, 0, 0), view.Value);
        }

        [TestMethod]
        public void Pan_InsideTheLimit_IsUnchanged()
        {
            using var scene = new BehaviorScene();
            using var view = new Recorder<Matrix>(Matrix.Identity);
            var canvas = Connect(new CanvasProvider(null!), view);
            canvas.SetPanLimit(Limit(-20, -20, 80, 80));
            scene.Attach(scene.Front, canvas);

            scene.Down(60, 60, MouseButtons.Right);
            scene.Move(70, 65);

            Assert.AreEqual(Matrix.Translation(10, 5, 0), view.Value);
        }

        [TestMethod]
        public void Pan_OfALimitSmallerThanTheCanvas_KeepsItCentered()
        {
            using var scene = new BehaviorScene();
            using var view = new Recorder<Matrix>(Matrix.Translation(15, 15, 0));
            var canvas = Connect(new CanvasProvider(null!), view);
            canvas.SetPanLimit(Limit(0, 0, 10, 10));
            scene.Attach(scene.Front, canvas);

            scene.Down(60, 60, MouseButtons.Right);
            scene.Move(70, 45);

            Assert.AreEqual(Matrix.Translation(15, 15, 0), view.Value);
        }

        [TestMethod]
        public void WheelOut_PastTheLimit_CentersIt()
        {
            using var scene = new BehaviorScene();
            using var view = new Recorder<Matrix>(Matrix.Identity);
            var canvas = Connect(new CanvasProvider(null!), view);
            canvas.SetZoom(wheelStep: 2f);
            canvas.SetPanLimit(Limit(0, 0, 40, 40));
            scene.Attach(scene.Front, canvas);

            scene.Wheel(31, 31, -1);

            Assert.AreEqual(0.5f, GestureMath.ScaleOf(view.Value), 1e-5f);
            AssertClose(new Vector2(50, 50), Shown(view.Value, new Vector2(20, 20)));
        }

        [TestMethod]
        public void WheelIn_KeepsTheCursorPoint_WhileTheLimitCoversTheCanvas()
        {
            using var scene = new BehaviorScene();
            using var view = new Recorder<Matrix>(Matrix.Identity);
            var canvas = Connect(new CanvasProvider(null!), view);
            canvas.SetZoom(wheelStep: 2f);
            canvas.SetPanLimit(Limit(0, 0, 40, 40));
            scene.Attach(scene.Front, canvas);

            scene.Wheel(65, 45, 1);

            AssertClose(new Vector2(65, 45), Shown(view.Value, new Vector2(35, 15)));
        }

        [TestMethod]
        public void Pan_OfAViewOutsideTheLimit_DoesntJump_AndMovesBackTowardsIt()
        {
            using var scene = new BehaviorScene();
            using var view = new Recorder<Matrix>(Matrix.Translation(30, 0, 0));
            var canvas = Connect(new CanvasProvider(null!), view);
            canvas.SetPanLimit(Limit(0, 0, 40, 40));
            scene.Attach(scene.Front, canvas);

            scene.Down(60, 60, MouseButtons.Right);
            scene.Move(70, 60);
            Assert.AreEqual(Matrix.Translation(30, 0, 0), view.Value);

            scene.Move(50, 60);
            Assert.AreEqual(Matrix.Translation(20, 0, 0), view.Value);
        }

        [TestMethod]
        public void WithoutALimit_PansFreely()
        {
            using var scene = new BehaviorScene();
            using var view = new Recorder<Matrix>(Matrix.Identity);
            var canvas = Connect(new CanvasProvider(null!), view);
            canvas.SetPanLimit(Limit(0, 0, 40, 40));
            canvas.SetPanLimit(default);
            scene.Attach(scene.Front, canvas);

            scene.Down(60, 60, MouseButtons.Right);
            scene.Move(90, 60);

            Assert.IsFalse(canvas.PanLimit.HasValue);
            Assert.AreEqual(Matrix.Translation(30, 0, 0), view.Value);
        }

        [TestMethod]
        [DataRow(0f, 0f, -1f, 10f)]
        [DataRow(0f, 0f, 10f, -1f)]
        [DataRow(float.NaN, 0f, 10f, 10f)]
        [DataRow(0f, 0f, float.PositiveInfinity, 10f)]
        public void InvalidPanLimit_IsIgnored(float x, float y, float width, float height)
        {
            var canvas = new CanvasProvider(null!);
            canvas.SetPanLimit(Limit(1, 2, 3, 4));

            canvas.SetPanLimit(Limit(x, y, width, height));

            Assert.AreEqual(new RectangleF(1, 2, 3, 4), canvas.PanLimit.Value);
        }

        private static Optional<RectangleF> Limit(float x, float y, float width, float height) =>
            new(new RectangleF(x, y, width, height));

        private static CanvasProvider Connect(CanvasProvider canvas, Recorder<Matrix> view)
        {
            canvas.SetView(view.Channel);
            return canvas;
        }

        private static Vector2 Shown(Matrix view, Vector2 pointInChild) =>
            TransformableTests.Shown(ChildPosition, ChildSize, view, Vector2.Zero, pointInChild);

        private static void AssertClose(Vector2 expected, Vector2 actual) => TransformableTests.AssertClose(expected, actual);
    }
}
