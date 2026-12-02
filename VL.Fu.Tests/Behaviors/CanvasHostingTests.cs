using Stride.Core.Mathematics;
using VL.Core;
using VL.Fu.Behaviors;

namespace VL.Fu.Tests.Behaviors
{
    /// <summary>
    /// The verify-only items of the LidarKit canvas requirements (<c>.github\requirements\requirements-vl-fu-canvas.md</c>):
    /// moving under a rotated parent (V1), and marquee containment and selection bounds for rotated and counter-scaled items (V2).
    /// </summary>
    /// <remarks>
    /// The tests apply each written position to the node, as a patch does, and check the result on screen through the nodes' matrices.
    /// </remarks>
    [TestClass]
    public sealed class CanvasHostingTests
    {
        private const float Tolerance = 1e-3f;

        private static readonly Matrix RotatedAndMoved =
            Matrix.RotationZ(MathUtil.DegreesToRadians(30)) * Matrix.Translation(5, -3, 0);

        [TestMethod]
        public void V1_Movable_UnderARotatedAndMovedParent_KeepsTheNodeUnderThePointer()
        {
            using var scene = new BehaviorScene();
            using var position = new Recorder<Vector2>(Vector2.Zero);
            var movable = new MovableBehavior(null!);
            movable.SetPosition(position.Channel);
            scene.Attach(scene.Child, movable);
            scene.Front.SetTransformation(RotatedAndMoved);

            var grip = new Vector2(5, 5);
            var press = BehaviorScene.ToWindow(scene.Child, grip);
            scene.Down(press.X, press.Y);

            foreach (var step in new[] { new Vector2(10, 0), new Vector2(10, 12), new Vector2(-6, 20) })
            {
                var pointer = press + step;
                scene.Move(pointer.X, pointer.Y);
                scene.MoveTo(scene.Child, position.Value);

                AssertClose(pointer, BehaviorScene.ToWindow(scene.Child, grip));
            }

            Assert.IsTrue(scene.Up(press.X - 6, press.Y + 20));
        }

        [TestMethod]
        public void V1_GroupMember_UnderARotatedAndMovedParent_MovesLikeTheDriverOnScreen()
        {
            using var scene = new BehaviorScene();
            using var backSelected = new Recorder<bool>(true);
            using var childSelected = new Recorder<bool>(true);
            using var backPosition = new Recorder<Vector2>(new Vector2(10, 10));
            using var childPosition = new Recorder<Vector2>(Vector2.Zero);
            scene.Attach(scene.Root, new SelectionProvider(null!));
            scene.Attach(scene.Back, Item(backSelected), Mover(backPosition));
            scene.Attach(scene.Child, Item(childSelected), Mover(childPosition));
            scene.Front.SetTransformation(RotatedAndMoved);

            var childAtPress = BehaviorScene.ToWindow(scene.Child, Vector2.Zero);
            scene.Down(15, 15);
            scene.Move(25, 15);
            scene.Move(35, 25);
            scene.Up(35, 25);
            scene.MoveTo(scene.Back, backPosition.Value);
            scene.MoveTo(scene.Child, childPosition.Value);

            AssertClose(new Vector2(30, 20), backPosition.Value);
            AssertClose(childAtPress + new Vector2(20, 10), BehaviorScene.ToWindow(scene.Child, Vector2.Zero));
        }

        [TestMethod]
        public void V2_UnderARotatedParent_BoundsAndMarqueeUseTheItemsAxisAlignedScreenBox()
        {
            using var scene = new BehaviorScene();
            using var selected = new Recorder<bool>(false);
            using var bounds = new Recorder<Optional<RectangleF>>(default);
            var provider = new SelectionProvider(null!);
            provider.SetSelectionBounds(bounds.Channel);
            scene.Attach(scene.Root, provider);
            scene.Attach(scene.Child, Item(selected));
            scene.Front.SetTransformation(Matrix.RotationZ(MathUtil.DegreesToRadians(45)));

            var box = ScreenBox(scene.Child);
            Assert.AreEqual(10 * MathF.Sqrt(2), box.Width, Tolerance);

            // A start at the top-right corner of the box is on the background: above Front's diamond, right of Back.
            Marquee(scene, box.Right + 1, box.Top - 1, box.Left + 1, box.Bottom + 1);
            Assert.IsFalse(selected.Value, "A marquee that cuts the box selects nothing.");

            Marquee(scene, box.Right + 1, box.Top - 1, box.Left - 1, box.Bottom + 1);
            Assert.IsTrue(selected.Value);

            scene.Move(95, 95);
            AssertClose(box, bounds.Value.Value);
        }

        [TestMethod]
        public void V2_CounterScaledItem_KeepsItsPixelSize_InBoundsAndMarquee()
        {
            using var scene = new BehaviorScene();
            using var selected = new Recorder<bool>(false);
            using var bounds = new Recorder<Optional<RectangleF>>(default);
            var provider = new SelectionProvider(null!);
            provider.SetSelectionBounds(bounds.Channel);
            scene.Attach(scene.Root, provider);
            scene.Attach(scene.Child, Item(selected));

            // Front doubles about its center, and Child halves about its own, so it stays 10 × 10 pixels: (15, 15) to (25, 25).
            scene.Front.SetTransformOrigin(Vector2.Zero, new Vector2(0.5f, 0.5f));
            scene.Child.SetTransformOrigin(Vector2.Zero, new Vector2(0.5f, 0.5f));
            scene.Front.SetTransformation(Matrix.Scaling(2, 2, 1));
            scene.Child.SetTransformation(Matrix.Scaling(0.5f, 0.5f, 1));
            var expected = new RectangleF(15, 15, 10, 10);
            AssertClose(expected, ScreenBox(scene.Child));

            Marquee(scene, 5, 5, 24, 26);
            Assert.IsFalse(selected.Value, "A marquee that cuts the box selects nothing.");

            Marquee(scene, 5, 5, 26, 26);
            Assert.IsTrue(selected.Value);

            scene.Move(95, 95);
            AssertClose(expected, bounds.Value.Value);
        }

        private static SelectableBehavior Item(Recorder<bool> selected)
        {
            var item = new SelectableBehavior(null!);
            item.SetIsSelected(selected.Channel);
            return item;
        }

        private static MovableBehavior Mover(Recorder<Vector2> position)
        {
            var movable = new MovableBehavior(null!);
            movable.SetPosition(position.Channel);
            return movable;
        }

        private static void Marquee(BehaviorScene scene, float fromX, float fromY, float toX, float toY)
        {
            scene.Down(fromX, fromY);
            scene.Move((fromX + toX) / 2, (fromY + toY) / 2);
            scene.Move(toX, toY);
            scene.Up(toX, toY);
        }

        /// <summary>
        /// The axis-aligned window box around the four corners of <paramref name="node"/>'s layout box.
        /// </summary>
        private static RectangleF ScreenBox(BehaviorScene.Node node)
        {
            var size = new Vector2(node.Layout.Width, node.Layout.Height);
            var corners = new[]
            {
                BehaviorScene.ToWindow(node, Vector2.Zero),
                BehaviorScene.ToWindow(node, new Vector2(size.X, 0)),
                BehaviorScene.ToWindow(node, new Vector2(0, size.Y)),
                BehaviorScene.ToWindow(node, size),
            };
            var left = corners.Min(c => c.X);
            var top = corners.Min(c => c.Y);
            return new RectangleF(left, top, corners.Max(c => c.X) - left, corners.Max(c => c.Y) - top);
        }

        private static void AssertClose(Vector2 expected, Vector2 actual)
        {
            Assert.AreEqual(expected.X, actual.X, Tolerance, $"X of {actual}, expected {expected}");
            Assert.AreEqual(expected.Y, actual.Y, Tolerance, $"Y of {actual}, expected {expected}");
        }

        private static void AssertClose(RectangleF expected, RectangleF actual)
        {
            AssertClose(new Vector2(expected.X, expected.Y), new Vector2(actual.X, actual.Y));
            AssertClose(new Vector2(expected.Width, expected.Height), new Vector2(actual.Width, actual.Height));
        }
    }
}
