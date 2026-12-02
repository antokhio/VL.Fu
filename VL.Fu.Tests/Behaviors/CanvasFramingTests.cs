using Stride.Core.Mathematics;
using VL.Core;
using VL.Fu.Behaviors;
using VL.Fu.Core.Interaction;
using VL.Fu.Core.Interaction.Recognizers;
using VL.Lib.IO;
using YogaSharp;

namespace VL.Fu.Tests.Behaviors
{
    /// <summary>
    /// Framing through <see cref="CanvasProviderExtensions"/> (task 16), with the canvas on Front (at (30, 30), 40 × 40) and Child,
    /// 10 × 10 with its pivot at its center, as the content. The visible area's center is (50, 50) in the window.
    /// </summary>
    [TestClass]
    public sealed unsafe class CanvasFramingTests
    {
        private static readonly Vector2 ChildPosition = new(30, 30);
        private static readonly Vector2 FrontCenter = new(50, 50);
        private const float ChildSize = 10;
        private const float Tolerance = 1e-4f;

        [TestMethod]
        public void Frame_IsWrittenOnTheNextFrame_Once()
        {
            using var scene = new BehaviorScene();
            using var view = new Recorder<Matrix>(Matrix.Identity);
            var canvas = Attach(scene, view);
            var before = view.Values.Count;

            canvas.Frame(new RectangleF(0, 0, 10, 10));
            Assert.AreEqual(before, view.Values.Count);

            scene.Frame();
            Assert.AreEqual(before + 1, view.Values.Count);
            AssertFramed(view.Value, new Vector2(5, 5), 4f);

            scene.Frame();
            Assert.AreEqual(before + 1, view.Values.Count);
        }

        [TestMethod]
        public void LaterCall_BeforeTheFrame_ReplacesTheFirst()
        {
            using var scene = new BehaviorScene();
            using var view = new Recorder<Matrix>(Matrix.Identity);
            var canvas = Attach(scene, view);

            canvas.Frame(new RectangleF(0, 0, 10, 10));
            canvas.Frame(new Vector2(2, 2), 2f);
            scene.Frame();

            AssertFramed(view.Value, new Vector2(2, 2), 2f);
        }

        [TestMethod]
        [DataRow(0f, 0f, 20f, 10f, 0f, 2f)]
        [DataRow(0f, 0f, 10f, 20f, 0f, 2f)]
        [DataRow(0f, 0f, 10f, 10f, 5f, 3f)]
        [DataRow(0f, 0f, 0f, 20f, 0f, 2f)]
        [DataRow(0f, 0f, 20f, 0f, 0f, 2f)]
        public void FrameRect_FitsByTheNarrowerAxis_InsideThePadding(float x, float y, float width, float height, float padding, float scale)
        {
            using var scene = new BehaviorScene();
            using var view = new Recorder<Matrix>(Matrix.Identity);
            var canvas = Attach(scene, view);

            canvas.Frame(new RectangleF(x, y, width, height), padding);
            scene.Frame();

            AssertFramed(view.Value, new Vector2(x + width / 2, y + height / 2), scale);
        }

        [TestMethod]
        public void FrameRect_OfAPoint_KeepsTheZoom()
        {
            using var scene = new BehaviorScene();
            using var view = new Recorder<Matrix>(Matrix.Scaling(2, 2, 1));
            var canvas = Attach(scene, view);

            canvas.Frame(new RectangleF(3, 3, 0, 0));
            scene.Frame();

            AssertFramed(view.Value, new Vector2(3, 3), 2f);
        }

        [TestMethod]
        public void FrameCenter_CentersThePoint_AtTheZoom()
        {
            using var scene = new BehaviorScene();
            using var view = new Recorder<Matrix>(Matrix.Identity);
            var canvas = Attach(scene, view);

            canvas.Frame(new Vector2(2, 8), 0.5f);
            scene.Frame();

            AssertFramed(view.Value, new Vector2(2, 8), 0.5f);
        }

        [TestMethod]
        public void Frame_PastTheZoomLimits_IsClamped_AndStillCentered()
        {
            using var scene = new BehaviorScene();
            using var view = new Recorder<Matrix>(Matrix.Identity);
            var canvas = Attach(scene, view);
            canvas.SetZoom(0.5f, 2f);

            canvas.Frame(new RectangleF(0, 0, 1, 1));
            scene.Frame();
            AssertFramed(view.Value, new Vector2(0.5f, 0.5f), 2f);

            canvas.Frame(new Vector2(4, 4), 0.1f);
            scene.Frame();
            AssertFramed(view.Value, new Vector2(4, 4), 0.5f);
        }

        [TestMethod]
        public void Frame_IsMovedInsideThePanLimit_WithoutTolerance()
        {
            using var scene = new BehaviorScene();
            using var view = new Recorder<Matrix>(Matrix.Translation(100, 0, 0));
            var canvas = Attach(scene, view);
            canvas.SetPanLimit(new Optional<RectangleF>(new RectangleF(0, 0, 40, 40)));

            canvas.Frame(new Vector2(0, 0), 1f);
            scene.Frame();

            AssertClose(Matrix.Identity, view.Value);
        }

        [TestMethod]
        [DataRow(30f)]
        [DataRow(70f)]
        [DataRow(0.3f)]
        [DataRow(13f)]
        [DataRow(7f)]
        [DataRow(3f)]
        public void Frame_ToThePanLimit_ThenPanAndWheel_StayInsideIt(float size)
        {
            using var scene = new BehaviorScene();
            using var view = new Recorder<Matrix>(Matrix.Identity);
            var canvas = Attach(scene, view);
            var limit = new RectangleF(-size / 3f, size / 7f, size, size);
            canvas.SetZoom(0.001f, 1000f);
            canvas.SetPanLimit(new Optional<RectangleF>(limit));

            canvas.Frame(limit);
            scene.Frame();
            var framed = view.Value;

            scene.Down(60, 60, MouseButtons.Right);
            scene.Move(73, 41);
            scene.Move(47, 69);
            scene.Up(47, 69, MouseButtons.Right);
            Assert.AreEqual(GestureMath.ScaleOf(in framed), GestureMath.ScaleOf(view.Value), Tolerance);
            AssertFramed(view.Value, new Vector2(limit.X + size / 2f, limit.Y + size / 2f), GestureMath.ScaleOf(in framed));

            scene.Wheel(61, 43, -1);
            AssertFramed(view.Value, new Vector2(limit.X + size / 2f, limit.Y + size / 2f), GestureMath.ScaleOf(in framed) / 1.2f);
        }

        [TestMethod]
        public void Frame_DropsARotation()
        {
            using var scene = new BehaviorScene();
            using var view = new Recorder<Matrix>(Matrix.RotationZ(0.5f));
            var canvas = Attach(scene, view);

            canvas.Frame(new Vector2(5, 5), 1f);
            scene.Frame();

            AssertClose(Matrix.Translation(15, 15, 0), view.Value);
        }

        [TestMethod]
        public void Call_DuringAPan_CancelsIt()
        {
            using var scene = new BehaviorScene();
            using var view = new Recorder<Matrix>(Matrix.Identity);
            var canvas = Attach(scene, view);

            scene.Down(60, 60, MouseButtons.Right);
            scene.Move(70, 60);
            Assert.AreEqual(Matrix.Translation(10, 0, 0), view.Value);

            canvas.Frame(new Vector2(5, 5), 1f);
            Assert.AreEqual(Matrix.Identity, view.Value);

            scene.Frame();
            scene.Move(90, 60);
            scene.Up(90, 60, MouseButtons.Right);

            AssertClose(Matrix.Translation(15, 15, 0), view.Value);
        }

        [TestMethod]
        public void PanStartedAfterTheCall_IsCancelled_WhenTheRequestApplies()
        {
            using var scene = new BehaviorScene();
            using var view = new Recorder<Matrix>(Matrix.Identity);
            var canvas = Attach(scene, view);

            canvas.Frame(new Vector2(5, 5), 1f);
            scene.Down(60, 60, MouseButtons.Right);
            scene.Move(70, 60);
            Assert.AreEqual(Matrix.Translation(10, 0, 0), view.Value);

            scene.Frame();
            scene.Move(90, 60);
            scene.Up(90, 60, MouseButtons.Right);

            AssertClose(Matrix.Translation(15, 15, 0), view.Value);

            scene.Down(60, 60, MouseButtons.Right);
            scene.Move(70, 60);
            AssertClose(Matrix.Translation(25, 15, 0), view.Value);
        }

        [TestMethod]
        public void Frame_WhileDisabled_IsApplied()
        {
            using var scene = new BehaviorScene();
            using var view = new Recorder<Matrix>(Matrix.Identity);
            var canvas = Attach(scene, view);
            canvas.SetEnabled(false);

            canvas.Frame(new Vector2(5, 5), 2f);
            scene.Frame();

            AssertFramed(view.Value, new Vector2(5, 5), 2f);
        }

        [TestMethod]
        public void Frame_WaitsForContent()
        {
            using var scene = new BehaviorScene();
            using var view = new Recorder<Matrix>(Matrix.Identity);
            var canvas = new CanvasProvider(null!);
            canvas.SetView(view.Channel);
            scene.Attach(scene.Child, canvas);

            canvas.Frame(new Vector2(5, 5), 2f);
            scene.Frame();
            Assert.AreEqual(Matrix.Identity, view.Value);
            Assert.IsTrue(WantsFrame(canvas));

            scene.AddChild(scene.Child, 0, 0, 10, 10);
            scene.Frame();

            // Scaled about the content's top-left corner, then moved so (5, 5) stays in the middle.
            AssertClose(Matrix.Scaling(2, 2, 1) * Matrix.Translation(-5, -5, 0), view.Value);
            Assert.IsFalse(WantsFrame(canvas));
        }

        [TestMethod]
        public void Frame_WaitsWhileTheCanvasIsHidden()
        {
            using var scene = new BehaviorScene();
            using var view = new Recorder<Matrix>(Matrix.Identity);
            var canvas = Attach(scene, view);
            scene.Front.Native->SetDisplay(YGDisplay.None);

            canvas.Frame(new Vector2(5, 5), 2f);
            scene.Frame();
            Assert.AreEqual(Matrix.Identity, view.Value);

            scene.Front.Native->SetDisplay(YGDisplay.Flex);
            scene.Frame();

            AssertFramed(view.Value, new Vector2(5, 5), 2f);
        }

        [TestMethod]
        public void FrameRegion_FitsTheUnion()
        {
            using var scene = new BehaviorScene();
            using var view = new Recorder<Matrix>(Matrix.Identity);
            var canvas = Attach(scene, view);

            canvas.FrameRegion(new[] { new RectangleF(0, 0, 4, 4), new RectangleF(6, 2, 4, 4) });
            scene.Frame();

            AssertFramed(view.Value, new Vector2(5, 3), 4f);
        }

        [TestMethod]
        public void FrameRegion_SkipsInvalidAreas()
        {
            using var scene = new BehaviorScene();
            using var view = new Recorder<Matrix>(Matrix.Identity);
            var canvas = Attach(scene, view);

            canvas.FrameRegion(
                new[] { new RectangleF(float.NaN, 0, 4, 4), new RectangleF(0, 0, 10, 10), new RectangleF(0, 0, -1, 50) }
            );
            scene.Frame();

            AssertFramed(view.Value, new Vector2(5, 5), 4f);
        }

        [TestMethod]
        public void FrameRegion_WithoutValidAreas_IsIgnored()
        {
            using var scene = new BehaviorScene();
            using var view = new Recorder<Matrix>(Matrix.Identity);
            var canvas = Attach(scene, view);

            canvas.FrameRegion(Array.Empty<RectangleF>());
            canvas.FrameRegion(new[] { new RectangleF(0, 0, float.PositiveInfinity, 1) });
            canvas.FrameRegion(null!);

            Assert.IsFalse(WantsFrame(canvas));
        }

        [TestMethod]
        [DataRow(float.NaN, 0f, 10f, 10f, 0f)]
        [DataRow(0f, 0f, -1f, 10f, 0f)]
        [DataRow(0f, 0f, 10f, 10f, -1f)]
        [DataRow(0f, 0f, 10f, 10f, float.NaN)]
        public void FrameRect_WithInvalidArguments_IsIgnored(float x, float y, float width, float height, float padding)
        {
            var canvas = new CanvasProvider(null!);

            canvas.Frame(new RectangleF(x, y, width, height), padding);

            Assert.IsFalse(WantsFrame(canvas));
        }

        [TestMethod]
        [DataRow(float.NaN, 0f, 1f)]
        [DataRow(0f, 0f, 0f)]
        [DataRow(0f, 0f, -1f)]
        [DataRow(0f, 0f, float.PositiveInfinity)]
        public void FrameCenter_WithInvalidArguments_IsIgnored(float x, float y, float zoom)
        {
            var canvas = new CanvasProvider(null!);

            canvas.Frame(new Vector2(x, y), zoom);

            Assert.IsFalse(WantsFrame(canvas));
        }

        [TestMethod]
        public void Frame_WithoutRoomInsideThePadding_FitsWithoutIt()
        {
            using var scene = new BehaviorScene();
            using var view = new Recorder<Matrix>(Matrix.Identity);
            var canvas = Attach(scene, view);

            canvas.Frame(new RectangleF(0, 0, 10, 10), 20f);
            scene.Frame();

            AssertFramed(view.Value, new Vector2(5, 5), 4f);
            Assert.IsFalse(WantsFrame(canvas));
        }

        [TestMethod]
        public void Frame_DropsThePadding_OnlyOnTheAxisWithoutRoom()
        {
            using var scene = new BehaviorScene();
            using var view = new Recorder<Matrix>(Matrix.Identity);
            var canvas = Attach(scene, view);
            scene.Resize(scene.Front, 100, 40);

            canvas.Frame(new RectangleF(0, 0, 10, 10), 25f);
            scene.Frame();

            Assert.AreEqual(4f, GestureMath.ScaleOf(view.Value), Tolerance);

            canvas.Frame(new RectangleF(0, 0, 20, 10), 25f);
            scene.Frame();

            Assert.AreEqual(2.5f, GestureMath.ScaleOf(view.Value), Tolerance);
        }

        private static CanvasProvider Attach(BehaviorScene scene, Recorder<Matrix> view)
        {
            var canvas = new CanvasProvider(null!);
            canvas.SetView(view.Channel);
            scene.Attach(scene.Front, canvas);
            return canvas;
        }

        private static bool WantsFrame(CanvasProvider canvas) => ((IFrameReceiver)canvas).WantsFrame;

        /// <summary>
        /// The view only scales by <paramref name="scale"/> and shows <paramref name="center"/>, a point of the content,
        /// at the center of the canvas.
        /// </summary>
        private static void AssertFramed(Matrix view, Vector2 center, float scale)
        {
            Assert.AreEqual(scale, GestureMath.ScaleOf(in view), Tolerance, "scale");
            Assert.AreEqual(0f, view.M12, Tolerance, "rotation");
            AssertClose(FrontCenter, TransformableTests.Shown(ChildPosition, ChildSize, view, Vector2.Zero, center));
        }

        private static void AssertClose(Vector2 expected, Vector2 actual) => TransformableTests.AssertClose(expected, actual);

        private static void AssertClose(Matrix expected, Matrix actual)
        {
            for (var i = 0; i < 16; i++)
                Assert.AreEqual(expected[i], actual[i], Tolerance, $"element {i} of {actual}");
        }
    }
}
