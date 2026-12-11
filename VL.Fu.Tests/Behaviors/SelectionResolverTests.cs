using Stride.Core.Mathematics;
using VL.Fu.Behaviors;
using VL.Lib.IO;

namespace VL.Fu.Tests.Behaviors
{
    /// <summary>
    /// The rules of <see cref="SelectionResolver"/> (tasks 10b and 10c), on hand-built items: what each request deselects and selects,
    /// and which covered items a marquee keeps.
    /// </summary>
    /// <remarks>
    /// The marquee area is (0, 0)–(100, 100); <see cref="Inside"/> lies in it and <see cref="Outside"/> doesn't. Items are listed
    /// front-most first, as the provider collects them. The kinds are strings.
    /// </remarks>
    [TestClass]
    public sealed class SelectionResolverTests
    {
        private static readonly RectangleF Area = new(0, 0, 100, 100);
        private static readonly RectangleF Inside = new(10, 10, 10, 10);
        private static readonly RectangleF Outside = new(90, 90, 20, 20);

        [TestMethod]
        public void Clear_DeselectsOnlyTheSelected()
        {
            var items = Items(Item(selected: true), Item());

            AssertWrites(new[] { 0 }, Array.Empty<int>(), Resolve(SelectionAction.Clear, items));
        }

        [TestMethod]
        public void Replace_DeselectsTheOthers_AndSelectsTheTarget()
        {
            var items = Items(Item(selected: true), Item(), Item());

            AssertWrites(new[] { 0 }, new[] { 1 }, Resolve(SelectionAction.Replace, items, target: items[1].Node));
        }

        [TestMethod]
        public void Replace_OfTheSelectedTarget_WritesOnlyTheOthers()
        {
            var items = Items(Item(selected: true), Item(selected: true));

            AssertWrites(new[] { 0 }, Array.Empty<int>(), Resolve(SelectionAction.Replace, items, target: items[1].Node));
        }

        [TestMethod]
        public void Replace_OfATargetThatDidntOffer_DeselectsEveryItem()
        {
            var items = Items(Item(selected: true), Item());

            AssertWrites(new[] { 0 }, Array.Empty<int>(), Resolve(SelectionAction.Replace, items, target: new object()));
        }

        [TestMethod]
        public void Add_SelectsTheTarget_AndLeavesTheOthers()
        {
            var items = Items(Item(selected: true), Item());

            AssertWrites(Array.Empty<int>(), new[] { 1 }, Resolve(SelectionAction.Add, items, target: items[1].Node));
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void Toggle_FlipsTheTarget_AndLeavesTheOthers(bool selected)
        {
            var items = Items(Item(selected: true), Item(selected: selected));

            var writes = Resolve(SelectionAction.Toggle, items, target: items[1].Node);

            AssertWrites(selected ? new[] { 1 } : Array.Empty<int>(), selected ? Array.Empty<int>() : new[] { 1 }, writes);
        }

        [TestMethod]
        [DataRow(SelectionAction.CollectBounds)]
        [DataRow(SelectionAction.CollectItems)]
        public void Queries_WriteNothing(SelectionAction action)
        {
            var items = Items(Item(selected: true, bounds: Inside), Item(bounds: Inside));

            AssertWrites(Array.Empty<int>(), Array.Empty<int>(), Resolve(action, items, target: items[0].Node));
        }

        [TestMethod]
        public void Marquee_SelectsTheCovered_AndDeselectsTheRest()
        {
            var items = Items(Item(bounds: Inside), Item(selected: true, bounds: Outside), Item(selected: true));

            AssertWrites(new[] { 1, 2 }, new[] { 0 }, Resolve(SelectionAction.Marquee, items));
        }

        [TestMethod]
        public void Marquee_ACoveredParent_HidesItsCoveredChild()
        {
            var items = Items(Item(bounds: Inside, parent: 1), Item(bounds: Inside));

            AssertWrites(Array.Empty<int>(), new[] { 1 }, Resolve(SelectionAction.Marquee, items));
        }

        [TestMethod]
        public void Marquee_AChildOfAnUncoveredParent_IsReached()
        {
            var items = Items(Item(bounds: Inside, parent: 1), Item(bounds: Outside));

            AssertWrites(Array.Empty<int>(), new[] { 0 }, Resolve(SelectionAction.Marquee, items));
        }

        [TestMethod]
        public void Marquee_AGrandchild_IsHiddenByACoveredGrandparent_ThroughAnUncoveredParent()
        {
            var items = Items(Item(bounds: Inside, parent: 1), Item(bounds: Outside, parent: 2), Item(bounds: Inside));

            AssertWrites(Array.Empty<int>(), new[] { 2 }, Resolve(SelectionAction.Marquee, items));
        }

        [TestMethod]
        public void Marquee_Replace_DeselectsASelectedChildOfTheCoveredParent()
        {
            var items = Items(Item(selected: true, bounds: Inside, parent: 1), Item(bounds: Inside));

            AssertWrites(new[] { 0 }, new[] { 1 }, Resolve(SelectionAction.Marquee, items));
        }

        [TestMethod]
        public void Marquee_Shift_KeepsASelectedChildOfTheCoveredParent()
        {
            var items = Items(Item(selected: true, bounds: Inside, parent: 1), Item(bounds: Inside), Item(selected: true));

            AssertWrites(Array.Empty<int>(), new[] { 1 }, Resolve(SelectionAction.Marquee, items, Keys.Shift));
        }

        [TestMethod]
        public void Marquee_Ctrl_FlipsTheOutermost_AndLeavesTheirChildrenAndTheRest()
        {
            var items = Items(
                Item(bounds: Inside, parent: 1),
                Item(selected: true, bounds: Inside),
                Item(bounds: Inside),
                Item(selected: true, bounds: Outside)
            );

            AssertWrites(new[] { 1 }, new[] { 2 }, Resolve(SelectionAction.Marquee, items, Keys.Control));
        }

        [TestMethod]
        public void Marquee_AnItemWithoutBounds_IsNotCovered_AndHidesNothing()
        {
            var items = Items(Item(bounds: Inside, parent: 1), Item());

            AssertWrites(Array.Empty<int>(), new[] { 0 }, Resolve(SelectionAction.Marquee, items));
        }

        [TestMethod]
        public void CurrentKind_IsNull_WhenNothingIsSelected_OrNoSelectedItemHasAKind()
        {
            Assert.IsNull(SelectionResolver.CurrentKind(Items(Item(kind: "A"), Item(kind: "B"))));
            Assert.IsNull(SelectionResolver.CurrentKind(Items(Item(selected: true), Item(kind: "B"))));
        }

        [TestMethod]
        public void CurrentKind_IsTheKindOfTheFrontMostSelectedItemThatHasOne()
        {
            var items = Items(Item(selected: true), Item(kind: "B"), Item(selected: true, kind: "A"), Item(selected: true, kind: "B"));

            Assert.AreEqual("A", SelectionResolver.CurrentKind(items));
        }

        [TestMethod]
        [DataRow(null, null, true)]
        [DataRow("A", null, true)]
        [DataRow(null, "A", true)]
        [DataRow("A", "A", true)]
        [DataRow("A", "B", false)]
        public void Matches_WhenEitherIsNull_OrTheyAreEqual(string? a, string? b, bool matches) =>
            Assert.AreEqual(matches, SelectionResolver.Matches(a, b));

        [TestMethod]
        [DataRow(SelectionAction.Add)]
        [DataRow(SelectionAction.Toggle)]
        public void AddOrToggle_OfAnotherKind_DoesNothing(SelectionAction action)
        {
            var items = Items(Item(selected: true, kind: "A"), Item(kind: "B"));

            AssertWrites(Array.Empty<int>(), Array.Empty<int>(), Resolve(action, items, target: items[1].Node));
        }

        [TestMethod]
        public void Toggle_DeselectsAnItemOfAnotherKind()
        {
            var items = Items(Item(selected: true, kind: "A"), Item(selected: true, kind: "B"));

            AssertWrites(new[] { 1 }, Array.Empty<int>(), Resolve(SelectionAction.Toggle, items, target: items[1].Node));
        }

        [TestMethod]
        public void Replace_SwitchesKinds()
        {
            var items = Items(Item(selected: true, kind: "A"), Item(kind: "B"));

            AssertWrites(new[] { 0 }, new[] { 1 }, Resolve(SelectionAction.Replace, items, target: items[1].Node));
        }

        [TestMethod]
        [DataRow("A", null)]
        [DataRow(null, "B")]
        public void Add_WithoutAKindOnEitherSide_Selects(string? selectedKind, string? targetKind)
        {
            var items = Items(Item(selected: true, kind: selectedKind), Item(kind: targetKind));

            AssertWrites(Array.Empty<int>(), new[] { 1 }, Resolve(SelectionAction.Add, items, target: items[1].Node));
        }

        [TestMethod]
        public void Add_WithMixedKindsSelected_AddsOnlyTheFrontMostKind()
        {
            var items = Items(Item(selected: true, kind: "A"), Item(selected: true, kind: "B"), Item(kind: "B"), Item(kind: "A"));

            AssertWrites(Array.Empty<int>(), Array.Empty<int>(), Resolve(SelectionAction.Add, items, target: items[2].Node));
            AssertWrites(Array.Empty<int>(), new[] { 3 }, Resolve(SelectionAction.Add, items, target: items[3].Node));
        }

        [TestMethod]
        public void Marquee_KeepsTheCoveredItemsOfTheCurrentKind_WhichOtherKindsDontHide()
        {
            var items = Items(
                Item(selected: true, bounds: Outside, kind: "Vertex", parent: 3),
                Item(bounds: Inside, kind: "Vertex", parent: 3),
                Item(bounds: Inside, kind: "Vertex", parent: 3),
                Item(bounds: Inside, kind: "Polygon")
            );

            AssertWrites(new[] { 0 }, new[] { 1, 2 }, Resolve(SelectionAction.Marquee, items));
        }

        [TestMethod]
        public void Marquee_OfTheCurrentKind_KeepsTheOutermostOfThem()
        {
            var items = Items(
                Item(selected: true, bounds: Outside, kind: "Vertex"),
                Item(bounds: Inside, kind: "Vertex", parent: 2),
                Item(bounds: Inside, kind: "Vertex")
            );

            AssertWrites(new[] { 0 }, new[] { 2 }, Resolve(SelectionAction.Marquee, items));
        }

        [TestMethod]
        public void Marquee_AnItemWithoutAKind_CountsAsTheCurrentKind()
        {
            var items = Items(Item(selected: true, bounds: Outside, kind: "Vertex"), Item(bounds: Inside), Item(bounds: Inside, kind: "Polygon"));

            AssertWrites(new[] { 0 }, new[] { 1 }, Resolve(SelectionAction.Marquee, items));
        }

        [TestMethod]
        public void Marquee_WithoutTheCurrentKind_KeepsTheKindOfTheShallowestOutermostItem()
        {
            var items = Items(
                Item(bounds: Inside, kind: "Sensor", parent: 3),
                Item(bounds: Inside, kind: "Sensor", parent: 2),
                Item(bounds: Outside, kind: "Rig"),
                Item(bounds: Inside, kind: "Rig")
            );

            AssertWrites(Array.Empty<int>(), new[] { 3 }, Resolve(SelectionAction.Marquee, items));
        }

        [TestMethod]
        public void Marquee_ADepthTie_GoesToTheFrontMost()
        {
            var items = Items(Item(bounds: Inside, kind: "A"), Item(bounds: Inside, kind: "B"), Item(bounds: Inside, kind: "A"));

            AssertWrites(Array.Empty<int>(), new[] { 0, 2 }, Resolve(SelectionAction.Marquee, items));
        }

        [TestMethod]
        public void Marquee_AShallowerItemWithoutAKind_DefersToTheShallowestKindedOne()
        {
            var items = Items(
                Item(bounds: Inside, kind: "B", parent: 3),
                Item(bounds: Inside),
                Item(bounds: Inside, kind: "A", parent: 4),
                Item(bounds: Outside, parent: 4),
                Item(bounds: Outside)
            );

            AssertWrites(Array.Empty<int>(), new[] { 1, 2 }, Resolve(SelectionAction.Marquee, items));
        }

        [TestMethod]
        public void Marquee_OfAnotherKind_ReplacesTheSelection()
        {
            var items = Items(Item(selected: true, bounds: Outside, kind: "A"), Item(bounds: Inside, kind: "B"));

            AssertWrites(new[] { 0 }, new[] { 1 }, Resolve(SelectionAction.Marquee, items));
        }

        [TestMethod]
        [DataRow(Keys.Shift)]
        [DataRow(Keys.Control)]
        public void Marquee_ShiftOrCtrl_OfAnotherKind_AddsNothing(Keys modifiers)
        {
            var items = Items(Item(selected: true, bounds: Outside, kind: "A"), Item(bounds: Inside, kind: "B"));

            AssertWrites(Array.Empty<int>(), Array.Empty<int>(), Resolve(SelectionAction.Marquee, items, modifiers));
        }

        [TestMethod]
        [DataRow(Keys.Shift)]
        [DataRow(Keys.Control)]
        public void Marquee_ShiftOrCtrl_WithoutACurrentKind_KeepsTheShallowestKind(Keys modifiers)
        {
            var items = Items(Item(selected: true, bounds: Outside), Item(bounds: Inside, kind: "B"), Item(bounds: Inside, kind: "C"));

            AssertWrites(Array.Empty<int>(), new[] { 1 }, Resolve(SelectionAction.Marquee, items, modifiers));
        }

        // Task 17: several items of one node.

        [TestMethod]
        public void Replace_OnANodeWithSeveralItems_SelectsThoseOfTheFirstKind()
        {
            var node = new object();
            var items = Items(
                Item(selected: true),
                ItemOf(node),
                ItemOf(node, kind: "a"),
                ItemOf(node, kind: "b"),
                ItemOf(node, kind: "a")
            );

            AssertWrites(new[] { 0 }, new[] { 1, 2, 4 }, Resolve(SelectionAction.Replace, items, target: node));
        }

        [TestMethod]
        public void Replace_OnANodeWithSeveralKindlessItems_SelectsAll()
        {
            var node = new object();
            var items = Items(ItemOf(node), ItemOf(node));

            AssertWrites(Array.Empty<int>(), new[] { 0, 1 }, Resolve(SelectionAction.Replace, items, target: node));
        }

        /// <summary>
        /// The child links to its parent node's first item, which isn't of the current kind; the node's other item is, and covers it.
        /// </summary>
        [TestMethod]
        public void Outermost_CountsEveryItemOfTheParentNode()
        {
            var front = new object();
            var items = Items(
                Item(bounds: Inside, kind: "b", parent: 1),
                ItemOf(front, bounds: Inside, kind: "a"),
                ItemOf(front, bounds: Inside, kind: "b"),
                Item(selected: true, bounds: Outside, kind: "b")
            );

            AssertWrites(new[] { 3 }, new[] { 2 }, Resolve(SelectionAction.Marquee, items));
        }

        [TestMethod]
        public void Link_ItemsOfOneNode_ArePeers()
        {
            using var scene = new BehaviorScene();
            var items = Items(
                new SelectionItem(scene.Child, null, false, null),
                new SelectionItem(scene.Front, null, false, null),
                new SelectionItem(scene.Front, null, false, null)
            );

            SelectionResolver.Link(items);

            Assert.AreEqual(1, items[0].Parent, "The child links to the first item of its parent node.");
            Assert.AreEqual(-1, items[1].Parent);
            Assert.AreEqual(-1, items[2].Parent);
        }

        private static SelectionItem ItemOf(object node, RectangleF? bounds = null, string? kind = null) =>
            new(node, null, false, bounds, kind);

        private static SelectionItem Item(bool selected = false, RectangleF? bounds = null, int parent = -1, string? kind = null) =>
            new(new object(), null, selected, bounds, kind) { Parent = parent };

        private static SelectionItem[] Items(params SelectionItem[] items) => items;

        private static SelectionWrites Resolve(
            SelectionAction action,
            IReadOnlyList<SelectionItem> items,
            Keys modifiers = Keys.None,
            object? target = null
        ) => SelectionResolver.Resolve(action, modifiers, target, action == SelectionAction.Marquee ? Area : default, items);

        private static void AssertWrites(int[] deselect, int[] select, SelectionWrites writes)
        {
            CollectionAssert.AreEqual(deselect, writes.Deselect.ToArray(), "deselect");
            CollectionAssert.AreEqual(select, writes.Select.ToArray(), "select");
        }
    }
}
