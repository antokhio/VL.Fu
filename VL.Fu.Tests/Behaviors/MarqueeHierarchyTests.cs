using VL.Fu.Behaviors;
using VL.Lib.IO;
using VL.Lib.Reactive;
using VL.Skia;

namespace VL.Fu.Tests.Behaviors
{
    /// <summary>
    /// The hierarchical marquee and the provider's write order (task 10b), in a scene: the provider on Root, Back, Front and Child
    /// its items, with Child inside Front.
    /// </summary>
    /// <remarks>
    /// A marquee from (75, 75) to (25, 25) covers Front and Child but not Back; one from (5, 5) to (42, 42) covers Child only.
    /// Both start on the background, outside every item. (90, 10) is background too.
    /// </remarks>
    [TestClass]
    public sealed class MarqueeHierarchyTests
    {
        [TestMethod]
        [DataRow(Keys.None)]
        [DataRow(Keys.Shift)]
        [DataRow(Keys.Control)]
        public void MarqueeOverAWholeItem_SelectsIt_NotTheChildInsideIt(Keys modifiers)
        {
            using var s = new Scope();

            s.Marquee(75, 75, 25, 25, modifiers);

            Assert.IsTrue(s.Front.Value);
            Assert.IsFalse(s.Child.Value);
            Assert.IsFalse(s.Back.Value);
        }

        [TestMethod]
        public void MarqueeOverAChildOnly_SelectsTheChild()
        {
            using var s = new Scope();

            s.Marquee(5, 5, 42, 42);

            Assert.IsTrue(s.Child.Value);
            Assert.IsFalse(s.Front.Value);
            Assert.IsFalse(s.Back.Value);
        }

        [TestMethod]
        public void ADisabledParent_DoesntHideItsChild()
        {
            using var s = new Scope();
            s.FrontItem.SetEnabled(false);

            s.Marquee(75, 75, 25, 25);

            Assert.IsTrue(s.Child.Value);
            Assert.IsFalse(s.Front.Value);
        }

        [TestMethod]
        public void TheItemsOfANestedProvider_IgnoreTheOuterMarquee()
        {
            using var s = new Scope();
            s.Scene.Attach(s.Scene.Front, s.FrontItem, new SelectionProvider(null!));

            s.Marquee(75, 75, 25, 25);

            Assert.IsTrue(s.Front.Value);
            Assert.IsFalse(s.Child.Value);
            Assert.IsFalse(s.Log.Entries.Any(e => e.StartsWith("Child")));
        }

        [TestMethod]
        public void APatchedItemThatOffers_IsSelectedByAMarquee_AndClearedByTheBackground()
        {
            using var s = new Scope();
            var patched = s.Log.Watch("Patched", false);
            s.Scene.Attach(
                s.Scene.Front,
                new Probe(
                    (_, n) =>
                    {
                        if (n is SelectionNotification { Action: SelectionAction.CollectItems } query)
                            query.Offer(patched);
                        return false;
                    }
                )
            );

            s.Marquee(75, 75, 25, 25);
            Assert.IsTrue(patched.Value);

            s.Click(90, 10);
            Assert.IsFalse(patched.Value);
        }

        [TestMethod]
        public void AClickThatMovesTheSelection_DeselectsBeforeItSelects()
        {
            using var s = new Scope();
            s.Back.Value = true;
            s.Log.Entries.Clear();

            s.Click(60, 60);

            CollectionAssert.AreEqual(new[] { "Back False", "Front True" }, s.Log.Entries);
        }

        [TestMethod]
        public void AReplaceMarquee_DeselectsEverythingBeforeItSelects()
        {
            using var s = new Scope();
            s.Back.Value = true;
            s.Child.Value = true;
            s.Log.Entries.Clear();

            s.Marquee(75, 75, 25, 25);

            CollectionAssert.AreEqual(new[] { "Child False", "Back False", "Front True" }, s.Log.Entries);
        }

        private sealed class Scope : IDisposable
        {
            public Scope()
            {
                Back = Log.Watch("Back", false);
                Front = Log.Watch("Front", false);
                Child = Log.Watch("Child", false);
                BackItem.SetIsSelected(Back);
                FrontItem.SetIsSelected(Front);
                ChildItem.SetIsSelected(Child);
                Scene.Attach(Scene.Root, Provider);
                Scene.Attach(Scene.Back, BackItem);
                Scene.Attach(Scene.Front, FrontItem);
                Scene.Attach(Scene.Child, ChildItem);
            }

            public BehaviorScene Scene { get; } = new();
            public ChannelLog Log { get; } = new();
            public SelectionProvider Provider { get; } = new(null!);
            public SelectableBehavior BackItem { get; } = new(null!);
            public SelectableBehavior FrontItem { get; } = new(null!);
            public SelectableBehavior ChildItem { get; } = new(null!);
            public IChannel<bool> Back { get; }
            public IChannel<bool> Front { get; }
            public IChannel<bool> Child { get; }

            public void Click(float x, float y)
            {
                Scene.Down(x, y);
                Scene.Up(x, y);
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
            }
        }
    }
}
