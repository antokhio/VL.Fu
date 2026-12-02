using Stride.Core.Mathematics;
using VL.Core;
using VL.Fu.Behaviors;
using VL.Fu.Core.Interaction;

namespace VL.Fu.Tests.Behaviors
{
    /// <summary>
    /// Selection with a hit test on the item (task 18a): the hit test decides what a press reaches,
    /// while a marquee and the selection bounds still measure the item's box.
    /// </summary>
    /// <remarks>
    /// The provider is on Root and Front (30–70) is its item, a hollow frame with a 4 wide border, so (60, 60) is its hole:
    /// background, since nothing else is there. Back (10–50) carries nothing.
    /// </remarks>
    [TestClass]
    public sealed class HitTestSelectionTests
    {
        private sealed class Frame : IDisposable
        {
            public Frame(bool movable = false)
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
                Scene.Front.SetHitTest(new OutlineShape(Thickness: 4));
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

        [TestMethod]
        public void Border_IsTheItem()
        {
            using var f = new Frame();

            f.Click(68, 50);

            Assert.IsTrue(f.Front.Value);
        }

        [TestMethod]
        public void Drag_InTheHole_StartsAMarquee()
        {
            using var f = new Frame();

            f.Drag(60, 60, 64, 64);

            Assert.IsTrue(f.Marquee.Values.Any(m => m.HasValue));
            Assert.IsFalse(f.Front.Value);
        }

        [TestMethod]
        public void Click_InTheHole_Clears()
        {
            using var f = new Frame();
            f.Front.Channel.Value = true;

            f.Click(60, 60);

            Assert.IsFalse(f.Front.Value);
        }

        /// <summary>
        /// The hole is inside the selection bounds, so a drag there follows the rule for empty space inside them:
        /// it moves a selection that can move, and draws a marquee otherwise.
        /// </summary>
        [TestMethod]
        [DataRow(true, DisplayName = "Movable")]
        [DataRow(false, DisplayName = "Not movable")]
        public void Drag_InTheHoleOfASelectedFrame_MovesTheGroupIfItCanMove_ElseStartsAMarquee(bool movable)
        {
            using var f = new Frame(movable);
            f.Front.Channel.Value = true;

            f.Drag(60, 60, 70, 70);

            Assert.AreEqual(movable, f.Position.Value == new Vector2(40, 40), "The group moved.");
            Assert.AreEqual(!movable, f.Marquee.Values.Any(m => m.HasValue), "A marquee was drawn.");
        }

        [TestMethod]
        public void Marquee_InTheHole_SelectsTheChildNotTheFrame()
        {
            using var f = new Frame();
            using var child = new Recorder<bool>(false);
            var childItem = new SelectableBehavior(null!);
            childItem.SetIsSelected(child.Channel);
            f.Scene.Attach(f.Scene.AddChild(f.Scene.Front, 15, 15, 10, 10), childItem);

            f.Drag(42, 42, 58, 58);

            Assert.IsTrue(child.Value);
            Assert.IsFalse(f.Front.Value);
        }

        /// <summary>
        /// A hit rectangle inflated by 10 makes Front pressable on 20–80, but its box stays 30–70:
        /// a marquee from (85, 85) to (29, 29) holds the box, not the hit rectangle, and still selects it.
        /// </summary>
        [TestMethod]
        public void RectShape_Inflate_ClickOutsideLayoutHits_ButMarqueeAndSelectionBoundsStayOnLayout()
        {
            using var f = new Frame();
            f.Scene.Front.SetHitTest(new RectShape(Inflate: 10));

            f.Click(75, 75);
            Assert.IsTrue(f.Front.Value, "The click outside the box hit Front.");

            f.Scene.Frame();
            Assert.AreEqual(new RectangleF(30, 30, 40, 40), f.Bounds.Value.Value, "The selection bounds are the box.");

            f.Front.Channel.Value = false;
            f.Drag(85, 85, 29, 29);
            Assert.IsTrue(f.Front.Value, "The marquee holds the box, which is enough.");

            f.Scene.Frame();
            Assert.AreEqual(new RectangleF(30, 30, 40, 40), f.Bounds.Value.Value);
        }
    }
}
