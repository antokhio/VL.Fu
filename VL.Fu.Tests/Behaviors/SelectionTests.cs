using System.Reactive;
using Stride.Core.Mathematics;
using VL.Core;
using VL.Fu.Behaviors;
using VL.Lib.Collections;
using VL.Lib.IO;
using VL.Lib.Reactive;
using VL.Skia;
using YogaSharp;

namespace VL.Fu.Tests.Behaviors
{
    /// <summary>
    /// <see cref="SelectableBehavior"/> and <see cref="SelectionProvider"/>: the left-button rows of the canvas interaction table,
    /// the marquee, the bounds, and the scope rules (S1, S3).
    /// </summary>
    /// <remarks>
    /// The provider is on Root; Back (10–50) and Front (30–70) are its items. (15, 15) presses Back, (60, 60) presses Front,
    /// and (90, 10) and (60, 20) are background, the second inside the bounds of Back and Front together.
    /// </remarks>
    [TestClass]
    public sealed class SelectionTests
    {
        private sealed class Selection : IDisposable
        {
            public Selection(bool attach = true)
            {
                Provider.SetSelectionBounds(Bounds.Channel);
                Provider.SetMarqueeRect(Marquee.Channel);
                BackItem.SetIsSelected(Back.Channel);
                FrontItem.SetIsSelected(Front.Channel);
                if (!attach)
                    return;

                Scene.Attach(Scene.Root, Provider);
                Scene.Attach(Scene.Back, BackItem);
                Scene.Attach(Scene.Front, FrontItem);
            }

            public BehaviorScene Scene { get; } = new();
            public SelectionProvider Provider { get; } = new(null!);
            public SelectableBehavior BackItem { get; } = new(null!);
            public SelectableBehavior FrontItem { get; } = new(null!);
            public Recorder<bool> Back { get; } = new(false);
            public Recorder<bool> Front { get; } = new(false);
            public Recorder<Optional<RectangleF>> Bounds { get; } = new(default);
            public Recorder<Optional<RectangleF>> Marquee { get; } = new(default);

            public void Select(bool back, bool front)
            {
                Back.Channel.Value = back;
                Front.Channel.Value = front;
            }

            public bool Click(float x, float y, Keys modifiers = Keys.None, MouseButtons button = MouseButtons.Left)
            {
                Scene.Down(x, y, button, modifiers);
                return Scene.Up(x, y, button, modifiers);
            }

            public void Drag(float fromX, float fromY, float toX, float toY, Keys modifiers = Keys.None)
            {
                Scene.Down(fromX, fromY, MouseButtons.Left, modifiers);
                Scene.Move((fromX + toX) / 2, (fromY + toY) / 2, modifiers);
                Scene.Move(toX, toY, modifiers);
                Scene.Up(toX, toY, MouseButtons.Left, modifiers);
            }

            public void Dispose()
            {
                Scene.Dispose();
                Back.Dispose();
                Front.Dispose();
                Bounds.Dispose();
                Marquee.Dispose();
            }
        }

        [TestMethod]
        public void Press_OnUnselectedMovableItem_SelectsIt_AndDeselectsTheOthers()
        {
            using var s = new Selection();
            s.Scene.Attach(s.Scene.Back, s.BackItem, new MovableBehavior(null!));
            s.Select(back: false, front: true);

            Assert.IsFalse(s.Scene.Down(15, 15));

            Assert.IsTrue(s.Back.Value);
            Assert.IsFalse(s.Front.Value);
        }

        /// <summary>
        /// A drag on an item that can't move draws a marquee, so its press doesn't select yet: the click does.
        /// </summary>
        [TestMethod]
        public void Press_OnUnselectedItemThatCantMove_SelectsOnRelease()
        {
            using var s = new Selection();
            s.Select(back: false, front: true);
            s.Back.Values.Clear();
            s.Front.Values.Clear();

            s.Scene.Down(15, 15);
            Assert.AreEqual(0, s.Back.Values.Count + s.Front.Values.Count, "Nothing is written at the press.");

            Assert.IsTrue(s.Scene.Up(15, 15));
            CollectionAssert.AreEqual(new[] { true }, s.Back.Values);
            CollectionAssert.AreEqual(new[] { false }, s.Front.Values);
        }

        [TestMethod]
        public void ShiftPress_Adds_AndCtrlPress_Toggles()
        {
            using var s = new Selection();
            s.Scene.Attach(s.Scene.Back, s.BackItem, new MovableBehavior(null!));
            s.Select(back: false, front: true);

            s.Scene.Down(15, 15, MouseButtons.Left, Keys.Shift);
            Assert.IsTrue(s.Back.Value);
            Assert.IsTrue(s.Front.Value);
            s.Scene.Up(15, 15);

            s.Select(back: false, front: true);
            s.Scene.Down(15, 15, MouseButtons.Left, Keys.Control);
            Assert.IsTrue(s.Back.Value);
            Assert.IsTrue(s.Front.Value);
        }

        [TestMethod]
        public void ShiftClick_Adds_AndCtrlClick_Toggles_AnItemThatCantMove()
        {
            using var s = new Selection();
            s.Select(back: false, front: true);

            s.Click(15, 15, Keys.Shift);
            Assert.IsTrue(s.Back.Value);
            Assert.IsTrue(s.Front.Value);

            s.Select(back: false, front: true);
            s.Click(15, 15, Keys.Control);
            Assert.IsTrue(s.Back.Value);
            Assert.IsTrue(s.Front.Value);
        }

        [TestMethod]
        public void SingleMode_ShiftPress_Replaces()
        {
            using var s = new Selection();
            s.Provider.SetMode(SelectionMode.Single);
            s.Select(back: false, front: true);

            s.Scene.Down(15, 15, MouseButtons.Left, Keys.Shift);

            Assert.IsTrue(s.Back.Value);
            Assert.IsFalse(s.Front.Value);
        }

        [TestMethod]
        public void PressAndRelease_OnUnselectedItem_SelectsOnce_AndIsProcessed()
        {
            using var s = new Selection();
            s.Select(back: false, front: true);
            s.Back.Values.Clear();

            Assert.IsTrue(s.Click(15, 15));

            CollectionAssert.AreEqual(new[] { true }, s.Back.Values);
            Assert.IsFalse(s.Front.Value);
        }

        [TestMethod]
        public void Click_OnSelectedItem_CollapsesTheSelectionOnRelease()
        {
            using var s = new Selection();
            s.Select(back: true, front: true);

            s.Scene.Down(15, 15);
            Assert.IsTrue(s.Front.Value, "A press on a selected item keeps the selection, so a drag could move it.");

            Assert.IsTrue(s.Scene.Up(15, 15));
            Assert.IsTrue(s.Back.Value);
            Assert.IsFalse(s.Front.Value);
        }

        [TestMethod]
        public void CtrlClick_OnSelectedItem_DeselectsIt_AndShiftClick_KeepsTheSelection()
        {
            using var s = new Selection();
            s.Select(back: true, front: true);

            s.Click(15, 15, Keys.Shift);
            Assert.IsTrue(s.Back.Value);
            Assert.IsTrue(s.Front.Value);

            s.Click(15, 15, Keys.Control);
            Assert.IsFalse(s.Back.Value);
            Assert.IsTrue(s.Front.Value);
        }

        [TestMethod]
        public void BackgroundClick_Clears_AlsoInsideTheBounds()
        {
            using var s = new Selection();
            s.Select(back: true, front: true);

            Assert.IsTrue(s.Click(60, 20));
            Assert.IsFalse(s.Back.Value);
            Assert.IsFalse(s.Front.Value);

            s.Select(back: true, front: true);
            s.Click(90, 10);
            Assert.IsFalse(s.Back.Value);
            Assert.IsFalse(s.Front.Value);
        }

        [TestMethod]
        public void RightClick_OnBackground_DoesNothing()
        {
            using var s = new Selection();
            s.Select(back: true, front: true);

            s.Click(90, 10, button: MouseButtons.Right);

            Assert.IsTrue(s.Back.Value);
            Assert.IsTrue(s.Front.Value);
        }

        [TestMethod]
        public void SelectionBounds_FollowTheSelectedItems_InProviderSpace()
        {
            using var s = new Selection();

            s.Click(15, 15);
            Assert.AreEqual(new RectangleF(10, 10, 40, 40), s.Bounds.Value.Value);

            s.Click(60, 60, Keys.Shift);
            Assert.AreEqual(new RectangleF(10, 10, 60, 60), s.Bounds.Value.Value);

            s.Click(90, 10);
            Assert.IsFalse(s.Bounds.Value.HasValue);
        }

        [TestMethod]
        public void Marquee_SelectsOnlyFullyContainedItems_AndShowsItsRectWhileDragging()
        {
            using var s = new Selection();
            s.Select(back: false, front: true);

            s.Scene.Down(5, 5);
            s.Scene.Move(20, 20);
            s.Scene.Move(55, 55);
            Assert.AreEqual(new RectangleF(5, 5, 50, 50), s.Marquee.Value.Value);
            Assert.IsTrue(s.Back.Value, "The marquee selects while it is drawn.");
            Assert.IsFalse(s.Front.Value);

            Assert.IsTrue(s.Scene.Up(55, 55));
            Assert.IsTrue(s.Back.Value);
            Assert.IsFalse(s.Front.Value);
            Assert.IsFalse(s.Marquee.Value.HasValue);
        }

        [TestMethod]
        public void ShiftMarquee_Adds_AndCtrlMarquee_Toggles()
        {
            using var s = new Selection();
            s.Select(back: false, front: true);
            s.Drag(5, 5, 55, 55, Keys.Shift);
            Assert.IsTrue(s.Back.Value);
            Assert.IsTrue(s.Front.Value);

            s.Select(back: true, front: false);
            s.Drag(5, 5, 75, 75, Keys.Control);
            Assert.IsFalse(s.Back.Value);
            Assert.IsTrue(s.Front.Value);
        }

        [TestMethod]
        public void SingleMode_HasNoMarquee()
        {
            using var s = new Selection();
            s.Provider.SetMode(SelectionMode.Single);

            s.Drag(5, 5, 55, 55);

            Assert.AreEqual(0, s.Marquee.Values.Count);
            Assert.IsFalse(s.Back.Value);
        }

        [TestMethod]
        public void Drag_InsideTheBounds_WithNothingMovable_DrawsAMarquee()
        {
            using var s = new Selection();
            s.Select(back: true, front: true);

            s.Scene.Down(60, 20);
            s.Scene.Move(75, 50);
            s.Scene.Move(95, 95);

            Assert.AreEqual(new RectangleF(60, 20, 35, 75), s.Marquee.Value.Value);
            Assert.IsFalse(s.Back.Value);
            Assert.IsFalse(s.Front.Value, "Front isn't fully inside.");

            Assert.IsTrue(s.Scene.Up(95, 95));
            Assert.IsFalse(s.Marquee.Value.HasValue);
        }

        [TestMethod]
        public void Escape_CancelsTheMarquee_AndSelectsNothing()
        {
            using var s = new Selection();

            s.Scene.Down(5, 5);
            s.Scene.Move(20, 20);
            s.Scene.Move(55, 55);
            Assert.IsTrue(s.Marquee.Value.HasValue);

            s.Scene.Escape();
            Assert.IsFalse(s.Marquee.Value.HasValue);

            s.Scene.Up(55, 55);
            Assert.IsFalse(s.Back.Value);
        }

        [TestMethod]
        public void DraggingAMovableItem_DoesNotStartTheMarquee()
        {
            using var s = new Selection();
            s.Scene.Attach(s.Scene.Back, s.BackItem, new MovableBehavior(null!));
            s.Select(back: false, front: true);

            s.Drag(15, 15, 15, 60);

            Assert.AreEqual(0, s.Marquee.Values.Count);
            Assert.IsTrue(s.Back.Value);
            Assert.IsFalse(s.Front.Value);
        }

        [TestMethod]
        public void DraggingAnItemThatCantMove_DrawsAMarquee_FromThePress()
        {
            using var s = new Selection();
            s.Select(back: false, front: true);
            s.Back.Values.Clear();

            s.Scene.Down(15, 15);
            s.Scene.Move(40, 40);
            s.Scene.Move(75, 75);

            Assert.AreEqual(new RectangleF(15, 15, 60, 60), s.Marquee.Value.Value);
            Assert.AreEqual(0, s.Back.Values.Count, "Back is pressed, but neither selected nor inside.");
            Assert.IsTrue(s.Front.Value);

            Assert.IsTrue(s.Scene.Up(75, 75));
            Assert.IsFalse(s.Marquee.Value.HasValue);
            Assert.IsFalse(s.Back.Value, "The drag is no click.");
        }

        /// <summary>
        /// The item's click takes the release, so the provider never sees it: the drag the press started there must not outlive it.
        /// </summary>
        [TestMethod]
        public void AfterAClickOnAnItemThatCantMove_HoverDrawsNothing_AndTheNextDragDrawsAMarquee()
        {
            using var s = new Selection();
            s.Click(15, 15);
            Assert.IsTrue(s.Back.Value);

            s.Scene.Move(40, 80);
            s.Scene.Move(90, 90);
            Assert.AreEqual(0, s.Marquee.Values.Count, "Hovering after the click is no drag.");

            s.Drag(95, 5, 75, 25);
            CollectionAssert.Contains(s.Marquee.Values, new Optional<RectangleF>(new RectangleF(75, 5, 20, 20)));
        }

        [TestMethod]
        public void OuterClear_DoesNotTouchTheItemsOfANestedProvider()
        {
            using var s = new Selection();
            using var child = new Recorder<bool>(true);
            var childItem = new SelectableBehavior(null!);
            childItem.SetIsSelected(child.Channel);
            s.Scene.Attach(s.Scene.Front, s.FrontItem, new SelectionProvider(null!));
            s.Scene.Attach(s.Scene.Child, childItem);
            s.Select(back: true, front: true);

            s.Click(90, 10);

            Assert.IsFalse(s.Back.Value);
            Assert.IsFalse(s.Front.Value);
            Assert.IsTrue(child.Value);
        }

        [TestMethod]
        public void NestedProvider_SelectsWithinItsOwnScope()
        {
            using var s = new Selection();
            using var child = new Recorder<bool>(false);
            var childItem = new SelectableBehavior(null!);
            childItem.SetIsSelected(child.Channel);
            s.Scene.Attach(s.Scene.Front, s.FrontItem, new SelectionProvider(null!));
            s.Scene.Attach(s.Scene.Child, childItem);
            s.Select(back: true, front: false);

            s.Click(35, 35);

            Assert.IsTrue(child.Value);
            Assert.IsTrue(s.Front.Value, "Front is clicked too, as an item of the outer provider.");
            Assert.IsFalse(s.Back.Value);
        }

        [TestMethod]
        public void NestedItem_Press_SelectsTheInnerItemOnly_WithoutAnOuterWrite()
        {
            using var s = new Selection();
            using var child = new Recorder<bool>(false);
            var childItem = new SelectableBehavior(null!);
            childItem.SetIsSelected(child.Channel);
            s.Scene.Attach(s.Scene.Child, childItem);

            Assert.IsFalse(s.Scene.Down(35, 35));
            Assert.IsTrue(s.Scene.Up(35, 35));

            CollectionAssert.AreEqual(new[] { true }, child.Values);
            Assert.AreEqual(0, s.Front.Values.Count);
        }

        [TestMethod]
        public void NestedItem_PressWhileTheOuterIsSelected_MovesTheSelectionInward_InOneWriteEach()
        {
            using var s = new Selection();
            using var child = new Recorder<bool>(false);
            var childItem = new SelectableBehavior(null!);
            childItem.SetIsSelected(child.Channel);
            s.Scene.Attach(s.Scene.Child, childItem);
            s.Select(back: false, front: true);
            s.Front.Values.Clear();

            s.Click(35, 35);
            s.Click(35, 35);

            CollectionAssert.AreEqual(new[] { true }, child.Values);
            CollectionAssert.AreEqual(new[] { false }, s.Front.Values);
        }

        [TestMethod]
        public void NestedItem_ShiftPress_AddsTheInnerItemOnly()
        {
            using var s = new Selection();
            using var child = new Recorder<bool>(false);
            var childItem = new SelectableBehavior(null!);
            childItem.SetIsSelected(child.Channel);
            s.Scene.Attach(s.Scene.Child, childItem);
            s.Select(back: true, front: false);

            s.Click(35, 35, Keys.Shift);

            Assert.IsTrue(child.Value);
            Assert.IsTrue(s.Back.Value);
            Assert.IsFalse(s.Front.Value);
        }

        [TestMethod]
        public void NestedItem_PressOnTheOuterOutsideTheInner_SelectsTheOuter()
        {
            using var s = new Selection();
            using var child = new Recorder<bool>(true);
            var childItem = new SelectableBehavior(null!);
            childItem.SetIsSelected(child.Channel);
            s.Scene.Attach(s.Scene.Child, childItem);

            s.Click(60, 60);

            Assert.IsTrue(s.Front.Value);
            Assert.IsFalse(child.Value);
        }

        /// <summary>
        /// LidarKit's setup: Multi mode, a canvas on the provider's node, a nested item selected, nothing movable.
        /// A left drag on the background outside the bounds writes <see cref="SelectionProvider.MarqueeRect"/> once past the threshold.
        /// </summary>
        [TestMethod]
        public void Marquee_OutsideTheBounds_WithANestedItemSelected_StartsPastTheThreshold()
        {
            using var s = new Selection();
            using var child = new Recorder<bool>(true);
            using var view = new Recorder<Matrix>(Matrix.Identity);
            var canvas = new CanvasProvider(null!);
            canvas.SetView(view.Channel);
            var childItem = new SelectableBehavior(null!);
            childItem.SetIsSelected(child.Channel);
            s.Scene.Attach(s.Scene.Root, canvas, s.Provider);
            s.Scene.Attach(s.Scene.Child, childItem);
            s.Scene.Frame();
            Assert.AreEqual(new RectangleF(30, 30, 10, 10), s.Bounds.Value.Value);

            s.Scene.Down(5, 80);
            s.Scene.Move(7, 81);
            s.Scene.Frame();
            Assert.AreEqual(0, s.Marquee.Values.Count, "Within the threshold.");

            s.Scene.Move(20, 90);
            Assert.AreEqual(new RectangleF(5, 80, 15, 10), s.Marquee.Value.Value);

            Assert.IsTrue(s.Scene.Up(20, 90));
            Assert.IsFalse(s.Marquee.Value.HasValue);
            Assert.IsFalse(child.Value, "A plain marquee over nothing replaces the selection with nothing.");
        }

        /// <summary>
        /// LidarKit's repro: a nested item is selected and the press lands on its parent's body, outside it, where nothing can move.
        /// A click selects the parent on release, without a write at the press.
        /// </summary>
        [TestMethod]
        public void NestedItem_ClickOnTheParentBody_SelectsTheParent_OnRelease()
        {
            using var s = new Selection();
            using var child = new Recorder<bool>(true);
            var childItem = new SelectableBehavior(null!);
            childItem.SetIsSelected(child.Channel);
            s.Scene.Attach(s.Scene.Child, childItem);
            child.Values.Clear();
            s.Front.Values.Clear();

            s.Scene.Down(60, 60);
            Assert.AreEqual(0, s.Front.Values.Count + child.Values.Count, "Nothing is written at the press.");

            Assert.IsTrue(s.Scene.Up(60, 60));
            Assert.IsTrue(s.Front.Value);
            Assert.IsFalse(child.Value);
        }

        /// <summary>
        /// The same press, dragged past the threshold: a marquee from the press point, decided against the selection before the press,
        /// whether the parent's bounds cover the press or not.
        /// </summary>
        [TestMethod]
        [DataRow(false, DisplayName = "parent unselected")]
        [DataRow(true, DisplayName = "parent selected, so the bounds cover the press")]
        public void NestedItem_ShiftDragOnTheParentBody_DrawsAMarquee_AgainstTheSelectionBeforeThePress(bool parentSelected)
        {
            using var s = new Selection();
            using var child = new Recorder<bool>(true);
            var childItem = new SelectableBehavior(null!);
            childItem.SetIsSelected(child.Channel);
            s.Scene.Attach(s.Scene.Child, childItem);
            s.Front.Channel.Value = parentSelected;
            s.Scene.Frame();
            child.Values.Clear();
            s.Front.Values.Clear();

            s.Scene.Down(60, 60, MouseButtons.Left, Keys.Shift);
            s.Scene.Move(62, 61, Keys.Shift);
            Assert.AreEqual(0, s.Marquee.Values.Count, "Within the threshold.");

            s.Scene.Move(25, 25, Keys.Shift);
            Assert.AreEqual(new RectangleF(25, 25, 35, 35), s.Marquee.Value.Value);
            Assert.AreEqual(0, s.Front.Values.Count + child.Values.Count, "Shift keeps the selection the press found.");

            Assert.IsTrue(s.Scene.Up(25, 25, MouseButtons.Left, Keys.Shift));
            Assert.IsFalse(s.Marquee.Value.HasValue);
            Assert.IsTrue(child.Value);
            Assert.AreEqual(parentSelected, s.Front.Value);
        }

        [TestMethod]
        public void WithoutProvider_AClickTogglesTheItemAlone()
        {
            using var s = new Selection(attach: false);
            s.Scene.Attach(s.Scene.Back, s.BackItem);

            s.Click(15, 15);
            Assert.IsTrue(s.Back.Value);

            s.Click(15, 15);
            Assert.IsFalse(s.Back.Value);
        }

        [TestMethod]
        public void DisabledProvider_TurnsSelectionOffInItsScope()
        {
            using var s = new Selection();
            s.Provider.SetEnabled(false);
            s.Select(back: false, front: true);

            s.Click(15, 15);
            s.Click(90, 10);

            Assert.IsFalse(s.Back.Value);
            Assert.IsTrue(s.Front.Value);
        }

        /// <summary>
        /// A recorder on <see cref="SelectionProvider.SetOnSelectionClear"/> that starts empty.
        /// </summary>
        private static Recorder<Unit> RecordClears(SelectionProvider provider)
        {
            var clears = new Recorder<Unit>(Unit.Default);
            provider.SetOnSelectionClear(clears.Channel);
            clears.Values.Clear();
            return clears;
        }

        [TestMethod]
        public void BackgroundClick_PulsesOnSelectionClear_AfterTheSelectionAndBoundsAreCleared()
        {
            using var s = new Selection();
            using var clears = RecordClears(s.Provider);
            s.Click(60, 60);
            Assert.IsTrue(s.Front.Value);
            Assert.IsTrue(s.Bounds.Value.HasValue);
            var seen = new List<(bool Front, bool Bounds)>();
            using var watch = clears.Channel.Subscribe(_ => seen.Add((s.Front.Value, s.Bounds.Value.HasValue)));
            seen.Clear();

            s.Scene.Down(90, 10);
            Assert.AreEqual(0, clears.Values.Count, "The press doesn't fire.");

            Assert.IsTrue(s.Scene.Up(90, 10));
            Assert.AreEqual(1, clears.Values.Count);
            CollectionAssert.AreEqual(new[] { (false, false) }, seen, "The pulse comes after the deselection and the bounds.");
        }

        [TestMethod]
        public unsafe void BackgroundClick_OnAHiddenSelection_PulsesEveryTime_AndLeavesItsChannel()
        {
            using var s = new Selection();
            using var clears = RecordClears(s.Provider);
            s.Select(back: false, front: true);
            s.Scene.Front.Native->SetDisplay(YGDisplay.None);
            s.Front.Values.Clear();

            s.Click(90, 10);
            s.Click(90, 10);

            Assert.AreEqual(2, clears.Values.Count);
            Assert.IsTrue(s.Front.Value, "The provider doesn't reach a hidden item.");
            Assert.AreEqual(0, s.Front.Values.Count);
        }

        [TestMethod]
        public void BackgroundClick_WithNothingSelected_Pulses()
        {
            using var s = new Selection();
            using var clears = RecordClears(s.Provider);

            s.Click(90, 10);

            Assert.AreEqual(1, clears.Values.Count);
        }

        [TestMethod]
        public void OnSelectionClear_DoesNotPulse_OnAnItemClick_ABackgroundDrag_OrAMarquee()
        {
            using var s = new Selection();
            using var clears = RecordClears(s.Provider);

            s.Click(15, 15);
            Assert.IsTrue(s.Back.Value);
            Assert.AreEqual(0, clears.Values.Count, "An item click replaces.");

            s.Select(back: true, front: true);
            s.Drag(75, 5, 95, 25);
            Assert.IsFalse(s.Back.Value);
            Assert.IsFalse(s.Front.Value);
            Assert.AreEqual(0, clears.Values.Count, "A marquee around nothing deselects, but it is no Clear.");

            s.Select(back: true, front: false);
            s.Scene.Down(5, 5);
            s.Scene.Move(20, 20);
            s.Scene.Move(55, 55);
            s.Scene.Escape();
            s.Scene.Up(55, 55);
            Assert.AreEqual(0, clears.Values.Count, "A cancelled marquee doesn't fire.");
        }

        [TestMethod]
        public void OnSelectionClear_DoesNotPulse_WhenTheProviderIsDisabled()
        {
            using var s = new Selection();
            using var clears = RecordClears(s.Provider);
            s.Provider.SetEnabled(false);

            s.Click(90, 10);

            Assert.AreEqual(0, clears.Values.Count);
        }

        [TestMethod]
        public void OnSelectionClear_OfAnOuterProvider_DoesNotPulseANestedOne()
        {
            using var s = new Selection();
            using var outer = RecordClears(s.Provider);
            var nested = new SelectionProvider(null!);
            using var inner = RecordClears(nested);
            s.Scene.Attach(s.Scene.Front, s.FrontItem, nested);

            s.Click(90, 10);

            Assert.AreEqual(1, outer.Values.Count);
            Assert.AreEqual(0, inner.Values.Count);
        }

        // Task 20: OnSelectionReplace.

        /// <summary>
        /// A recorder on <see cref="SelectionProvider.SetOnSelectionReplace"/> that starts empty.
        /// </summary>
        internal static Recorder<IReadOnlyList<IChannel<bool>>> RecordReplaces(SelectionProvider provider)
        {
            var replaces = new Recorder<IReadOnlyList<IChannel<bool>>>(Array.Empty<IChannel<bool>>());
            provider.SetOnSelectionReplace(replaces.Channel);
            replaces.Values.Clear();
            return replaces;
        }

        internal static void AssertPublished(Recorder<IReadOnlyList<IChannel<bool>>> replaces, params IChannel<bool>[][] expected)
        {
            Assert.AreEqual(expected.Length, replaces.Values.Count, "Publications");
            for (var i = 0; i < expected.Length; i++)
                CollectionAssert.AreEqual(expected[i], replaces.Values[i].ToArray(), $"Publication {i}");
        }

        [TestMethod]
        public unsafe void ItemClick_PublishesTheVisibleTarget_NotAHiddenPeer()
        {
            using var s = new Selection();
            using var replaces = RecordReplaces(s.Provider);
            s.Select(back: true, front: true);
            s.Scene.Front.Native->SetDisplay(YGDisplay.None);
            s.Front.Values.Clear();
            var seen = new List<(bool Back, Optional<RectangleF> Bounds)>();
            using var watch = replaces.Channel.Subscribe(_ => seen.Add((s.Back.Value, s.Bounds.Value)));
            seen.Clear();

            s.Click(15, 15);

            AssertPublished(replaces, new[] { s.Back.Channel });
            Assert.IsTrue(s.Front.Value, "The provider doesn't reach a hidden item.");
            Assert.AreEqual(0, s.Front.Values.Count);
            CollectionAssert.AreEqual(
                new[] { (true, new Optional<RectangleF>(new RectangleF(10, 10, 40, 40))) },
                seen,
                "It is published after the selection and the bounds."
            );
        }

        [TestMethod]
        public void PressOnAnUnselectedMovableItem_PublishesAtThePress_Once()
        {
            using var s = new Selection();
            using var replaces = RecordReplaces(s.Provider);
            s.Scene.Attach(s.Scene.Back, s.BackItem, new MovableBehavior(null!));
            s.Click(60, 60);
            replaces.Values.Clear();
            Assert.AreEqual(new RectangleF(30, 30, 40, 40), s.Bounds.Value.Value);
            var seen = new List<(bool Front, Optional<RectangleF> Bounds)>();
            using var watch = replaces.Channel.Subscribe(_ => seen.Add((s.Front.Value, s.Bounds.Value)));
            seen.Clear();

            s.Scene.Down(15, 15);
            AssertPublished(replaces, new[] { s.Back.Channel });
            CollectionAssert.AreEqual(
                new[] { (false, new Optional<RectangleF>(new RectangleF(10, 10, 40, 40))) },
                seen,
                "It is published after the deselection and the bounds."
            );

            s.Scene.Up(15, 15);
            AssertPublished(replaces, new[] { s.Back.Channel });
        }

        [TestMethod]
        public void PressOnAnUnselectedItemThatCantMove_PublishesOnRelease()
        {
            using var s = new Selection();
            using var replaces = RecordReplaces(s.Provider);

            s.Scene.Down(15, 15);
            AssertPublished(replaces);

            s.Scene.Up(15, 15);
            AssertPublished(replaces, new[] { s.Back.Channel });
        }

        [TestMethod]
        public void Escape_AfterAPressThatSelected_DoesNotRetractIt()
        {
            using var s = new Selection();
            using var replaces = RecordReplaces(s.Provider);
            s.Scene.Attach(s.Scene.Back, s.BackItem, new MovableBehavior(null!));
            s.Select(back: false, front: true);

            s.Scene.Down(15, 15);
            s.Scene.Move(25, 25);
            s.Scene.Move(40, 40);
            s.Scene.Escape();
            s.Scene.Up(40, 40);

            AssertPublished(replaces, new[] { s.Back.Channel });
            Assert.IsTrue(s.Back.Value);
            Assert.IsFalse(s.Front.Value);
        }

        [TestMethod]
        public void ClickOnTheSelectedTarget_PublishesTheSameKeepSet_WithoutAVisibleChange()
        {
            using var s = new Selection();
            using var replaces = RecordReplaces(s.Provider);
            s.Select(back: false, front: true);
            s.Back.Values.Clear();
            s.Front.Values.Clear();

            s.Click(60, 60);
            s.Click(60, 60);

            AssertPublished(replaces, new[] { s.Front.Channel }, new[] { s.Front.Channel });
            Assert.AreEqual(0, s.Back.Values.Count + s.Front.Values.Count);
        }

        [TestMethod]
        public void ShiftAndCtrl_TheMarquee_AndClear_DoNotPublish()
        {
            using var s = new Selection();
            using var replaces = RecordReplaces(s.Provider);

            s.Click(15, 15, Keys.Shift);
            Assert.IsTrue(s.Back.Value, "Shift adds.");
            s.Click(60, 60, Keys.Control);
            Assert.IsTrue(s.Front.Value, "Ctrl toggles on.");
            s.Click(60, 60, Keys.Control);
            Assert.IsFalse(s.Front.Value, "Ctrl toggles off.");
            s.Click(15, 15, Keys.Shift);
            Assert.IsTrue(s.Back.Value, "Shift on a selected item keeps it.");

            s.Drag(5, 5, 75, 75);
            Assert.IsTrue(s.Back.Value);
            Assert.IsTrue(s.Front.Value, "The marquee replaced.");

            s.Scene.Down(95, 95);
            s.Scene.Move(80, 80);
            s.Scene.Move(5, 5);
            s.Scene.Escape();
            s.Scene.Up(5, 5);

            s.Click(90, 10);
            Assert.IsFalse(s.Back.Value);

            AssertPublished(replaces);
        }

        [TestMethod]
        [DataRow(Keys.None)]
        [DataRow(Keys.Shift)]
        [DataRow(Keys.Control)]
        public void SingleMode_AnyPress_Publishes(Keys modifiers)
        {
            using var s = new Selection();
            using var replaces = RecordReplaces(s.Provider);
            s.Provider.SetMode(SelectionMode.Single);
            s.Select(back: false, front: true);

            s.Scene.Down(15, 15, MouseButtons.Left, modifiers);

            AssertPublished(replaces, new[] { s.Back.Channel });
            Assert.IsFalse(s.Front.Value);
        }

        [TestMethod]
        public void UnboundTarget_DoesNotPublish()
        {
            using var s = new Selection();
            using var replaces = RecordReplaces(s.Provider);
            s.BackItem.SetIsSelected(null);
            s.Select(back: false, front: true);

            s.Click(15, 15);

            Assert.IsFalse(s.Front.Value, "The Replace still deselects the others.");
            AssertPublished(replaces);
        }

        [TestMethod]
        public void OnSelectionReplace_DoesNotPublish_WhenTheProviderIsDisabled()
        {
            using var s = new Selection();
            using var replaces = RecordReplaces(s.Provider);
            s.Provider.SetEnabled(false);

            s.Click(15, 15);

            AssertPublished(replaces);
        }

        [TestMethod]
        public void NestedProviders_EachPublishesOnlyItsOwnItem()
        {
            using var s = new Selection();
            using var outer = RecordReplaces(s.Provider);
            var nested = new SelectionProvider(null!);
            using var inner = RecordReplaces(nested);
            using var child = new Recorder<bool>(false);
            var childItem = new SelectableBehavior(null!);
            childItem.SetIsSelected(child.Channel);
            s.Scene.Attach(s.Scene.Front, s.FrontItem, nested);
            s.Scene.Attach(s.Scene.Child, childItem);

            s.Click(35, 35);

            AssertPublished(inner, new[] { child.Channel });
            AssertPublished(outer, new[] { s.Front.Channel });
        }
    }
}
