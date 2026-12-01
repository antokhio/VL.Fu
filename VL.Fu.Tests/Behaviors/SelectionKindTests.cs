using Stride.Core.Mathematics;
using VL.Fu.Behaviors;
using VL.Lib.IO;
using VL.Lib.Reactive;

namespace VL.Fu.Tests.Behaviors
{
    /// <summary>
    /// Selection kinds (task 10c) in a scene: the provider on Root, Back, Front and Child its items, with Child inside Front.
    /// Back and Front have a <see cref="MovableBehavior"/> too.
    /// </summary>
    /// <remarks>
    /// A marquee from (75, 75) to (25, 25) covers Front and Child but not Back; one from (5, 5) to (52, 52) covers Back and Child
    /// but not Front. (60, 60) is on Front only.
    /// </remarks>
    [TestClass]
    public sealed class SelectionKindTests
    {
        [TestMethod]
        [DataRow(Keys.Shift)]
        [DataRow(Keys.Control)]
        public void ShiftOrCtrlClickOnAnotherKind_LeavesTheSelection(Keys modifiers)
        {
            using var s = new Scope(back: "A", front: "B");
            s.Back.Value = true;

            s.Click(60, 60, modifiers);

            Assert.IsTrue(s.Back.Value);
            Assert.IsFalse(s.Front.Value);
        }

        [TestMethod]
        public void AClickOnAnotherKind_SwitchesKinds()
        {
            using var s = new Scope(back: "A", front: "B");
            s.Back.Value = true;
            s.Log.Entries.Clear();

            s.Click(60, 60);

            CollectionAssert.AreEqual(new[] { "Back False", "Front True" }, s.Log.Entries);
        }

        [TestMethod]
        public void AMarqueeOfAnotherKind_SwitchesKinds_DeselectingFirst()
        {
            using var s = new Scope(back: "A", front: "B", child: "B");
            s.Back.Value = true;
            s.Log.Entries.Clear();

            s.Marquee(75, 75, 25, 25);

            CollectionAssert.AreEqual(new[] { "Back False", "Front True" }, s.Log.Entries);
        }

        [TestMethod]
        public void AMarqueeOverAWholePolygon_KeepsSelectingItsVertices_WhileVerticesAreSelected()
        {
            using var s = new Scope(back: "Polygon", front: "Polygon", child: "Vertex");
            s.Child.Value = true;

            s.Marquee(75, 75, 25, 25);

            Assert.IsTrue(s.Child.Value);
            Assert.IsFalse(s.Front.Value);
        }

        [TestMethod]
        public void AMarqueeWithoutASelection_KeepsTheKindOfTheShallowestItem()
        {
            using var s = new Scope(back: "Rig", front: "Rig", child: "Sensor");

            s.Marquee(5, 5, 52, 52);

            Assert.IsTrue(s.Back.Value);
            Assert.IsFalse(s.Child.Value);
            Assert.IsFalse(s.Front.Value);
        }

        [TestMethod]
        public void ShiftDraggingAnItemOfAnotherKind_MovesItAlone()
        {
            using var s = new Scope(back: "A", front: "B");
            s.Back.Value = true;

            s.Scene.Down(60, 60, MouseButtons.Left, Keys.Shift);
            s.Scene.Move(70, 60, Keys.Shift);
            s.Scene.Up(70, 60, MouseButtons.Left, Keys.Shift);

            Assert.AreEqual(new Vector2(40, 30), s.FrontPosition.Value);
            Assert.AreEqual(0, s.BackPosition.Values.Count);
            Assert.IsTrue(s.Back.Value);
            Assert.IsFalse(s.Front.Value);
        }

        private sealed class Scope : IDisposable
        {
            public Scope(string? back = null, string? front = null, string? child = null)
            {
                Back = Log.Watch("Back", false);
                Front = Log.Watch("Front", false);
                Child = Log.Watch("Child", false);
                BackItem.SetIsSelected(Back);
                FrontItem.SetIsSelected(Front);
                ChildItem.SetIsSelected(Child);
                BackItem.SetKind(back);
                FrontItem.SetKind(front);
                ChildItem.SetKind(child);
                BackMove.SetPosition(BackPosition.Channel);
                FrontMove.SetPosition(FrontPosition.Channel);
                Scene.Attach(Scene.Root, Provider);
                Scene.Attach(Scene.Back, BackItem, BackMove);
                Scene.Attach(Scene.Front, FrontItem, FrontMove);
                Scene.Attach(Scene.Child, ChildItem);
            }

            public BehaviorScene Scene { get; } = new();
            public ChannelLog Log { get; } = new();
            public SelectionProvider Provider { get; } = new(null!);
            public SelectableBehavior BackItem { get; } = new(null!);
            public SelectableBehavior FrontItem { get; } = new(null!);
            public SelectableBehavior ChildItem { get; } = new(null!);
            public MovableBehavior BackMove { get; } = new(null!);
            public MovableBehavior FrontMove { get; } = new(null!);
            public Recorder<Vector2> BackPosition { get; } = new(new Vector2(10, 10));
            public Recorder<Vector2> FrontPosition { get; } = new(new Vector2(30, 30));
            public IChannel<bool> Back { get; }
            public IChannel<bool> Front { get; }
            public IChannel<bool> Child { get; }

            public void Click(float x, float y, Keys modifiers = Keys.None)
            {
                Scene.Down(x, y, MouseButtons.Left, modifiers);
                Scene.Up(x, y, MouseButtons.Left, modifiers);
            }

            public void Marquee(float fromX, float fromY, float toX, float toY, Keys modifiers = Keys.None)
            {
                Scene.Down(fromX, fromY, MouseButtons.Left, modifiers);
                Scene.Move((fromX + toX) / 2, (fromY + toY) / 2, modifiers);
                Scene.Move(toX, toY, modifiers);
                Scene.Up(toX, toY, MouseButtons.Left, modifiers);
            }

            public void Dispose()
            {
                Scene.Dispose();
                Log.Dispose();
                BackPosition.Dispose();
                FrontPosition.Dispose();
            }
        }
    }
}
