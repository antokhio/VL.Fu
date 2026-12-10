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

        // Task 17: several offers from one node.

        /// <summary>
        /// The marquee covers Front from its first live step on, so Front's channel has no reason to change on the way.
        /// </summary>
        [TestMethod]
        [DataRow(true, DisplayName = "Selected at the start")]
        [DataRow(false, DisplayName = "Unselected at the start")]
        public void Offer_SameChannelTwiceOnOneNode_IsOneItem_LaterKindWins_WithoutATransientDeselect(bool selected)
        {
            using var s = new Scope();
            IReadOnlyList<SelectionItem>? offered = null;
            s.FrontItem.SetKind("a");
            s.Scene.Attach(
                s.Scene.Front,
                s.FrontItem,
                Offering(s.Front, "b"),
                new Probe(
                    (_, n) =>
                    {
                        if (n is SelectionNotification { Action: SelectionAction.CollectItems } query)
                            offered = query.CollectedItems.ToArray();
                        return false;
                    }
                )
            );
            s.Front.Value = selected;
            s.Log.Entries.Clear();

            s.Scene.Down(75, 75);
            s.Scene.Move(28, 28);
            s.Scene.Move(25, 25);
            s.Scene.Up(25, 25);

            CollectionAssert.AreEqual(selected ? Array.Empty<string>() : new[] { "Front True" }, s.Log.Entries);
            var front = offered!.Where(i => ReferenceEquals(i.Node, s.Scene.Front)).ToArray();
            Assert.AreEqual(1, front.Length);
            Assert.AreEqual("b", front[0].Kind);
            Assert.AreSame(front[0], offered![^1], "In the slot of the first offer, after Front's children.");
        }

        [TestMethod]
        public void Offer_DifferentChannelsOnOneNode_SameKind_StayTwoItems_BothReachableBySelectionAndClear()
        {
            using var s = new Scope();
            var second = s.Log.Watch("Second", false);
            s.Scene.Attach(s.Scene.Front, s.FrontItem, Offering(second));

            s.Click(60, 60);
            Assert.IsTrue(s.Front.Value);
            Assert.IsTrue(second.Value);

            s.Click(90, 10);
            Assert.IsFalse(s.Front.Value);
            Assert.IsFalse(second.Value);

            s.Marquee(75, 75, 25, 25);
            Assert.IsTrue(s.Front.Value);
            Assert.IsTrue(second.Value);

            // Each channel is decided from, and goes back to, its own state at the start.
            second.Value = false;
            s.Scene.Down(75, 75);
            s.Scene.Move(28, 28);
            s.Scene.Move(25, 25);
            Assert.IsTrue(second.Value, "The live marquee selects the second channel.");
            s.Log.Entries.Clear();

            s.Scene.Escape();
            Assert.IsTrue(s.Front.Value);
            Assert.IsFalse(second.Value);
            CollectionAssert.AreEqual(new[] { "Second False" }, s.Log.Entries);
        }

        [TestMethod]
        public void Offer_DifferentChannelsOnOneNode_MixedKinds_AClickSelectsOnlyTheFirstKind()
        {
            using var s = new Scope();
            var second = s.Log.Watch("Second", false);
            s.FrontItem.SetKind("a");
            s.Scene.Attach(s.Scene.Front, s.FrontItem, Offering(second, "b"));

            s.Click(60, 60);
            Assert.IsTrue(s.Front.Value);
            Assert.IsFalse(second.Value, "Its kind isn't the one the first item of Front set.");

            s.Click(90, 10);
            Assert.IsFalse(s.Front.Value);
            Assert.IsFalse(second.Value);
        }

        // Task 20: what a click on a node with several offers publishes.

        [TestMethod]
        public void Offer_DifferentChannelsOnOneNode_SameKind_AClickPublishesBoth_InOfferOrder()
        {
            using var s = new Scope();
            using var replaces = SelectionTests.RecordReplaces(s.Provider);
            var second = s.Log.Watch("Second", false);
            s.Scene.Attach(s.Scene.Front, s.FrontItem, Offering(second));

            s.Click(60, 60);

            SelectionTests.AssertPublished(replaces, new[] { s.Front, second });
        }

        [TestMethod]
        public void Offer_DifferentChannelsOnOneNode_MixedKinds_AClickPublishesOnlyTheFirstKind()
        {
            using var s = new Scope();
            using var replaces = SelectionTests.RecordReplaces(s.Provider);
            var second = s.Log.Watch("Second", false);
            s.FrontItem.SetKind("a");
            s.Scene.Attach(s.Scene.Front, s.FrontItem, Offering(second, "b"));

            s.Click(60, 60);

            SelectionTests.AssertPublished(replaces, new[] { s.Front });
            Assert.IsFalse(second.Value);
        }

        [TestMethod]
        public void Offer_SameChannelTwiceOnOneNode_AClickPublishesItOnce()
        {
            using var s = new Scope();
            using var replaces = SelectionTests.RecordReplaces(s.Provider);
            s.Scene.Attach(s.Scene.Front, s.FrontItem, Offering(s.Front));

            s.Click(60, 60);

            SelectionTests.AssertPublished(replaces, new[] { s.Front });
        }

        /// <summary>
        /// A patched behavior that offers its node with <paramref name="isSelected"/> and <paramref name="kind"/>.
        /// </summary>
        private static Probe Offering(IChannel<bool> isSelected, object? kind = null) =>
            new(
                (_, n) =>
                {
                    if (n is SelectionNotification { Action: SelectionAction.CollectItems } query)
                        query.Offer(isSelected, kind);
                    return false;
                }
            );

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
