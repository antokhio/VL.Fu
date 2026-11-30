using Stride.Core.Mathematics;
using VL.Fu.Behaviors;
using VL.Lib.IO;

namespace VL.Fu.Tests.Behaviors
{
    /// <summary>
    /// The rules of <see cref="SelectionResolver"/> (task 10b), on hand-built items: what each request deselects and selects,
    /// and which covered items a marquee keeps.
    /// </summary>
    /// <remarks>
    /// The marquee area is (0, 0)–(100, 100); <see cref="Inside"/> lies in it and <see cref="Outside"/> doesn't.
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

        private static SelectionItem Item(bool selected = false, RectangleF? bounds = null, int parent = -1) =>
            new(new object(), null, selected, bounds) { Parent = parent };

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
