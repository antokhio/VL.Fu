using SkiaSharp;
using Stride.Core.Mathematics;
using VL.Core;
using VL.Fu.Behaviors;
using VL.Fu.Core.Extensions;
using VL.Fu.Core.Interaction;

namespace VL.Fu.Tests.Behaviors
{
    /// <summary>
    /// Selection with an area test on the item (task 18b): the area replaces the box for the marquee and the selection bounds,
    /// while the pointer still hits the box and the item's behaviors still decide whether it moves.
    /// </summary>
    /// <remarks>
    /// The provider is on Root and Front (30–70) is its item. Back (10–50) carries nothing, and (90, 90) is background.
    /// </remarks>
    [TestClass]
    public sealed class AreaTestSelectionTests
    {
        private sealed class Selection : IDisposable
        {
            public Selection(bool movable = false)
            {
                Provider.SetSelectionBounds(Bounds.Channel);
                Provider.SetMarqueeRect(Marquee.Channel);
                FrontItem.SetIsSelected(Front.Channel);
                FrontMove.SetPosition(Position.Channel);
                Scene.Attach(Scene.Root, Provider);
                if (movable)
                    Scene.Attach(Scene.Front, FrontItem, FrontMove);
                else
                    Scene.Attach(Scene.Front, FrontItem);
            }

            public BehaviorScene Scene { get; } = new();
            public SelectionProvider Provider { get; } = new(null!);
            public SelectableBehavior FrontItem { get; } = new(null!);
            public MovableBehavior FrontMove { get; } = new(null!);
            public Recorder<bool> Front { get; } = new(false);
            public Recorder<Vector2> Position { get; } = new(new Vector2(30, 30));
            public Recorder<Optional<RectangleF>> Bounds { get; } = new(default);
            public Recorder<Optional<RectangleF>> Marquee { get; } = new(default);

            public void Click(float x, float y)
            {
                Scene.Down(x, y);
                Scene.Up(x, y);
            }

            public void Drag(float fromX, float fromY, float toX, float toY)
            {
                Scene.Down(fromX, fromY);
                Scene.Move((fromX + toX) / 2, (fromY + toY) / 2);
                Scene.Move(toX, toY);
                Scene.Up(toX, toY);
            }

            public void Dispose()
            {
                Scene.Dispose();
                Front.Dispose();
                Position.Dispose();
                Bounds.Dispose();
                Marquee.Dispose();
            }
        }

        /// <summary>
        /// An area test of the patch, which answers with <c>bounds</c>.
        /// </summary>
        private sealed class PatchedArea : IAreaTest
        {
            private readonly Func<RectangleF, Matrix, Optional<RectangleF>> _bounds;

            public PatchedArea(Func<RectangleF, Matrix, Optional<RectangleF>> bounds) => _bounds = bounds;

            public Optional<RectangleF> GetBounds(RectangleF layout, Matrix localToTarget) => _bounds(layout, localToTarget);
        }

        /// <summary>
        /// The area grown by 5 is 25–75: a marquee holding only the box no longer selects Front, one holding the area does,
        /// and the selection bounds are the area.
        /// </summary>
        [TestMethod]
        public void AreaTest_ReplacesTheBox_ForMarqueeAndSelectionBounds()
        {
            using var s = new Selection();
            s.Scene.Front.SetAreaTest(new RectShape(Inflate: 5));

            s.Drag(85, 85, 29, 29);
            Assert.IsFalse(s.Front.Value, "The marquee holds the box but not the area.");

            s.Drag(90, 90, 20, 20);
            Assert.IsTrue(s.Front.Value, "The marquee holds the area.");

            s.Scene.Frame();
            Assert.AreEqual(new RectangleF(25, 25, 50, 50), s.Bounds.Value.Value);
        }

        /// <summary>
        /// A pose node: 0 × 0 at (30, 30), drawing a 10 × 10 marker centered on it. Its area is the marker, 25–35.
        /// </summary>
        [TestMethod]
        public void AreaTest_OnAZeroSizedNode_IsMarqueedAndBoundedByItsArea()
        {
            using var s = new Selection();
            using var pose = new Recorder<bool>(false);
            var poseItem = new SelectableBehavior(null!);
            poseItem.SetIsSelected(pose.Channel);
            var node = s.Scene.AddChild(s.Scene.Back, 20, 20, 0, 0);
            node.SetAreaTest(new RectShape(new RectangleF(-5, -5, 10, 10)));
            s.Scene.Attach(node, poseItem);

            s.Drag(5, 5, 32, 32);
            Assert.IsFalse(pose.Value, "The marquee holds the node's point but not the marker.");

            s.Drag(5, 5, 40, 40);
            Assert.IsTrue(pose.Value);

            s.Scene.Frame();
            Assert.AreEqual(new RectangleF(25, 25, 10, 10), s.Bounds.Value.Value);
        }

        /// <summary>
        /// Front turned by 90° about its top-left corner: the test gets the layout and the matrix from Front's space into the
        /// provider's, and the selection bounds are what it returns.
        /// </summary>
        [TestMethod]
        public void AreaTest_GetsLayoutAndTheItemToProviderMatrix()
        {
            using var s = new Selection();
            var calls = new List<(RectangleF Layout, Matrix Matrix)>();
            s.Scene.Front.SetTransformation(Matrix.RotationZ(MathUtil.PiOverTwo));
            s.Scene.Front.SetAreaTest(
                new PatchedArea(
                    (layout, matrix) =>
                    {
                        calls.Add((layout, matrix));
                        return new RectShape().GetBounds(layout, matrix);
                    }
                )
            );
            s.Front.Channel.Value = true;

            s.Scene.Frame();

            Assert.IsTrue(calls.Count > 0, "The bounds pass asked the test.");
            var (layout, localToProvider) = calls[^1];
            Assert.AreEqual(new RectangleF(0, 0, 40, 40), layout);
            AssertClose(new SKPoint(30, 30), localToProvider.ToSKMatrix().MapPoint(0, 0));
            AssertClose(new SKPoint(30, 70), localToProvider.ToSKMatrix().MapPoint(40, 0));
            AssertClose(new RectangleF(-10, 30, 40, 40), s.Bounds.Value.Value);
        }

        /// <summary>
        /// An area that is empty drops the item's bounds, not the item: no marquee selects it and it adds no selection bounds,
        /// while a click on its box still selects it and a click on the background clears it.
        /// </summary>
        [TestMethod]
        [DataRow(0, DisplayName = "EmptyShape")]
        [DataRow(1, DisplayName = "OutlineShape, zero thickness")]
        [DataRow(2, DisplayName = "RectShape, shrunk to zero")]
        public void AreaTest_Empty_IsNeverMarqueed_AndAddsNoBounds_ButAClickSelectsAndABackgroundClickClears(int shape)
        {
            using var s = new Selection();
            s.Scene.Front.SetAreaTest(
                shape switch
                {
                    0 => new EmptyShape(),
                    1 => new OutlineShape(Thickness: 0),
                    _ => new RectShape(Inflate: -20),
                }
            );

            s.Drag(90, 90, 5, 5);
            Assert.IsFalse(s.Front.Value, "A marquee around everything doesn't select it.");

            s.Click(60, 60);
            Assert.IsTrue(s.Front.Value, "A click on the box selects it.");

            s.Scene.Frame();
            Assert.IsFalse(s.Bounds.Value.HasValue, "It adds no selection bounds.");

            s.Click(90, 90);
            Assert.IsFalse(s.Front.Value, "A click on the background clears it.");
        }

        [TestMethod]
        public void AreaTest_DoesNotChangeTheHitTest()
        {
            using var s = new Selection();
            s.Scene.Front.SetAreaTest(new RectShape(Inflate: 10));

            s.Click(75, 75);
            Assert.IsFalse(s.Front.Value, "Inside the area, outside the box: background.");

            s.Scene.Front.SetAreaTest(new RectShape(new RectangleF(0, 0, 5, 5)));
            s.Click(60, 60);
            Assert.IsTrue(s.Front.Value, "Outside the area, inside the box: Front.");
        }

        /// <summary>
        /// The area grown by 10 makes the selection bounds 20–80, so (75, 75) is empty space inside them: a drag there moves
        /// a selection that can move and draws a marquee otherwise, as for the box.
        /// </summary>
        [TestMethod]
        [DataRow(true, DisplayName = "Movable")]
        [DataRow(false, DisplayName = "Not movable")]
        public void AreaTest_DoesNotMakeASelectionMovable(bool movable)
        {
            using var s = new Selection(movable);
            s.Scene.Front.SetAreaTest(new RectShape(Inflate: 10));
            s.Front.Channel.Value = true;
            s.Scene.Frame();
            Assert.AreEqual(new RectangleF(20, 20, 60, 60), s.Bounds.Value.Value);

            s.Drag(75, 75, 85, 85);

            Assert.AreEqual(movable, s.Position.Value == new Vector2(40, 40), "The group moved.");
            Assert.AreEqual(!movable, s.Marquee.Values.Any(m => m.HasValue), "A marquee was drawn.");
        }

        [TestMethod]
        public void AreaTest_InvalidBounds_OnASelectedItem_AreDropped_AndWarnOnce()
        {
            using var s = new Selection();
            var invalid = true;
            s.Scene.Front.SetAreaTest(
                new PatchedArea(
                    (layout, matrix) => invalid ? new RectangleF(float.NaN, 0, 1, 1) : new RectShape().GetBounds(layout, matrix)
                )
            );
            s.Front.Channel.Value = true;

            s.Scene.Frame();
            s.Scene.Frame();
            s.Scene.Frame();
            Assert.AreEqual(1, s.Provider.InvalidBoundsWarnings);
            Assert.IsFalse(s.Bounds.Value.HasValue, "The invalid bounds are dropped.");

            invalid = false;
            s.Scene.Frame();
            Assert.AreEqual(new RectangleF(30, 30, 40, 40), s.Bounds.Value.Value);

            invalid = true;
            s.Scene.Frame();
            s.Scene.Frame();
            Assert.AreEqual(2, s.Provider.InvalidBoundsWarnings, "A pass without invalid bounds re-armed it.");
        }

        /// <summary>
        /// Front isn't selected, so its invalid area shows only in the items a marquee collects on every update. The frames in
        /// between collect bounds without any invalid ones, which must not re-arm the warning.
        /// </summary>
        [TestMethod]
        public void AreaTest_InvalidBounds_OnAnUnselectedItem_WarnOnceAcrossMarqueeUpdates()
        {
            using var s = new Selection();
            var invalid = true;
            s.Scene.Front.SetAreaTest(
                new PatchedArea(
                    (layout, matrix) => invalid ? new RectangleF(0, 0, -1, 1) : new RectShape().GetBounds(layout, matrix)
                )
            );

            s.Scene.Down(90, 90);
            foreach (var p in new[] { 80f, 60f, 40f, 20f })
            {
                s.Scene.Move(p, p);
                s.Scene.Frame();
            }

            s.Scene.Up(20, 20);
            Assert.AreEqual(1, s.Provider.InvalidItemBoundsWarnings);
            Assert.AreEqual(0, s.Provider.InvalidBoundsWarnings, "No selected item included bounds.");
            Assert.IsFalse(s.Front.Value, "The marquee doesn't select an item without valid bounds.");

            invalid = false;
            s.Click(90, 90);
            invalid = true;
            s.Drag(90, 90, 20, 20);
            Assert.AreEqual(2, s.Provider.InvalidItemBoundsWarnings, "The click's clean item pass re-armed it.");
        }

        private static void AssertClose(SKPoint expected, SKPoint actual)
        {
            Assert.AreEqual(expected.X, actual.X, 1e-3f);
            Assert.AreEqual(expected.Y, actual.Y, 1e-3f);
        }

        private static void AssertClose(RectangleF expected, RectangleF actual)
        {
            Assert.AreEqual(expected.X, actual.X, 1e-3f);
            Assert.AreEqual(expected.Y, actual.Y, 1e-3f);
            Assert.AreEqual(expected.Width, actual.Width, 1e-3f);
            Assert.AreEqual(expected.Height, actual.Height, 1e-3f);
        }
    }
}
