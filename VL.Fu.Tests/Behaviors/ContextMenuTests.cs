using Stride.Core.Mathematics;
using VL.Fu.Behaviors;
using VL.Lib.IO;
using VL.Skia;

namespace VL.Fu.Tests.Behaviors
{
    /// <summary>
    /// <see cref="ContextMenuProvider"/>: a right click without a drag requests a menu, and the press first updates
    /// the selection of a <see cref="SelectionProvider"/> on the same node, Explorer style.
    /// </summary>
    /// <remarks>
    /// Both providers are on Root; Back (10–50) and Front (30–70) are items. (15, 15) presses Back, (60, 60) presses Front,
    /// and (90, 10) is background.
    /// </remarks>
    [TestClass]
    public sealed class ContextMenuTests
    {
        private sealed class Menu : IDisposable
        {
            public Menu(bool selection = true)
            {
                Provider.SetOnContextMenu(Requests.Channel);
                BackItem.SetIsSelected(Back.Channel);
                FrontItem.SetIsSelected(Front.Channel);
                Scene.Attach(Scene.Root, selection ? new IBehavior[] { Selection, Provider } : new IBehavior[] { Provider });
                Scene.Attach(Scene.Back, BackItem);
                Scene.Attach(Scene.Front, FrontItem);
            }

            public BehaviorScene Scene { get; } = new();
            public ContextMenuProvider Provider { get; } = new(null!);
            public SelectionProvider Selection { get; } = new(null!);
            public SelectableBehavior BackItem { get; } = new(null!);
            public SelectableBehavior FrontItem { get; } = new(null!);
            public Recorder<bool> Back { get; } = new(false);
            public Recorder<bool> Front { get; } = new(false);
            public Recorder<ContextMenuRequest> Requests { get; } = new(default);

            public void Select(bool back, bool front)
            {
                Back.Channel.Value = back;
                Front.Channel.Value = front;
            }

            public bool RightClick(float x, float y, Keys modifiers = Keys.None)
            {
                Scene.Down(x, y, MouseButtons.Right, modifiers);
                return Scene.Up(x, y, MouseButtons.Right, modifiers);
            }

            public void Dispose()
            {
                Scene.Dispose();
                Back.Dispose();
                Front.Dispose();
                Requests.Dispose();
            }
        }

        [TestMethod]
        public void RightClick_OnItem_RequestsOnce_OnRelease_AndIsProcessed()
        {
            using var m = new Menu();

            Assert.IsFalse(m.Scene.Down(60, 60, MouseButtons.Right));
            Assert.AreEqual(0, m.Requests.Values.Count);

            Assert.IsTrue(m.Scene.Up(60, 60, MouseButtons.Right));
            Assert.AreEqual(1, m.Requests.Values.Count);
            Assert.AreEqual(new ContextMenuRequest(new Vector2(60, 60), new Vector2(60, 60), 1f), m.Requests.Value);
        }

        [TestMethod]
        public void Position_IsInTheProviderNodeSpace()
        {
            using var scene = new BehaviorScene();
            using var requests = new Recorder<ContextMenuRequest>(default);
            var provider = new ContextMenuProvider(null!);
            provider.SetOnContextMenu(requests.Channel);
            scene.Attach(scene.Front, provider);

            scene.Down(35, 35, MouseButtons.Right);
            scene.Up(35, 35, MouseButtons.Right);

            Assert.AreEqual(new Vector2(35, 35), requests.Value.PositionInWindow);
            Assert.AreEqual(new Vector2(5, 5), requests.Value.Position);
        }

        [TestMethod]
        public void SameSpotTwice_RequestsTwice()
        {
            using var m = new Menu();

            m.RightClick(60, 60);
            m.RightClick(60, 60);

            Assert.AreEqual(2, m.Requests.Values.Count);
        }

        [TestMethod]
        public void RightClick_OnUnselectedItem_ReplacesTheSelection_BeforeTheRequest()
        {
            using var m = new Menu();
            m.Select(back: false, front: true);
            var seen = new List<(bool Back, bool Front)>();
            using var subscription = m.Requests.Channel.Subscribe(_ => seen.Add((m.Back.Value, m.Front.Value)));

            m.Scene.Down(15, 15, MouseButtons.Right);
            Assert.IsFalse(m.Back.Value, "Nothing changes at the press.");
            Assert.IsTrue(m.Front.Value);

            m.Scene.Up(15, 15, MouseButtons.Right);

            Assert.IsTrue(m.Back.Value);
            Assert.IsFalse(m.Front.Value);
            CollectionAssert.AreEqual(new[] { (true, false) }, seen);
        }

        [TestMethod]
        public void RightClick_OnSelectedItem_KeepsTheSelection()
        {
            using var m = new Menu();
            m.Select(back: true, front: true);

            m.RightClick(15, 15);

            Assert.IsTrue(m.Back.Value);
            Assert.IsTrue(m.Front.Value);
            Assert.AreEqual(1, m.Requests.Values.Count);
        }

        [TestMethod]
        [DataRow(Keys.Control)]
        [DataRow(Keys.Shift)]
        public void ModifiedRightClick_Replaces_InsteadOfAddingOrToggling(Keys modifiers)
        {
            using var m = new Menu();
            m.Select(back: false, front: true);

            m.RightClick(15, 15, modifiers);

            Assert.IsTrue(m.Back.Value);
            Assert.IsFalse(m.Front.Value);
        }

        [TestMethod]
        public void RightClick_OnTheBackground_KeepsTheSelection()
        {
            using var m = new Menu();
            m.Select(back: true, front: true);

            m.RightClick(90, 10);

            Assert.IsTrue(m.Back.Value);
            Assert.IsTrue(m.Front.Value);
            Assert.AreEqual(1, m.Requests.Values.Count);
        }

        [TestMethod]
        public void SelectFirstOff_LeavesTheSelection()
        {
            using var m = new Menu();
            m.Provider.SetSelectFirst(false);
            m.Select(back: false, front: true);

            m.RightClick(15, 15);
            m.RightClick(90, 10);

            Assert.IsFalse(m.Back.Value);
            Assert.IsTrue(m.Front.Value);
            Assert.AreEqual(2, m.Requests.Values.Count);
        }

        [TestMethod]
        public void WithoutSelectionProvider_StillRequests()
        {
            using var m = new Menu(selection: false);

            m.RightClick(15, 15);

            Assert.IsFalse(m.Back.Value);
            Assert.AreEqual(1, m.Requests.Values.Count);
        }

        [TestMethod]
        public void ItemOfANestedSelectionProvider_IsLeftAlone()
        {
            using var m = new Menu();
            using var child = new Recorder<bool>(false);
            var childItem = new SelectableBehavior(null!);
            childItem.SetIsSelected(child.Channel);
            m.Scene.Attach(m.Scene.Front, m.FrontItem, new SelectionProvider(null!));
            m.Scene.Attach(m.Scene.Child, childItem);
            m.Select(back: true, front: false);

            m.RightClick(35, 35);

            Assert.IsTrue(m.Back.Value);
            Assert.IsFalse(m.Front.Value);
            Assert.IsFalse(child.Value);
            Assert.AreEqual(1, m.Requests.Values.Count);
        }

        [TestMethod]
        public void RightDrag_PastTheThreshold_RequestsNothing()
        {
            using var m = new Menu();

            m.Scene.Down(60, 60, MouseButtons.Right);
            m.Scene.Move(80, 80);
            m.Scene.Up(80, 80, MouseButtons.Right);

            Assert.AreEqual(0, m.Requests.Values.Count);
        }

        [TestMethod]
        [DataRow(90f, 10f)]
        [DataRow(15f, 15f)]
        public void WithCanvasProvider_RightDragPans_AndKeepsTheSelection(float x, float y)
        {
            using var m = new Menu();
            using var view = new Recorder<Matrix>(Matrix.Identity);
            var canvas = new CanvasProvider(null!);
            canvas.SetView(view.Channel);
            m.Scene.Attach(m.Scene.Root, m.Selection, m.Provider, canvas);
            m.Select(back: false, front: true);

            m.Scene.Down(x, y, MouseButtons.Right);
            m.Scene.Move(x + 5, y + 10);
            m.Scene.Up(x + 5, y + 10, MouseButtons.Right);

            Assert.AreEqual(Matrix.Translation(5, 10, 0), view.Value);
            Assert.AreEqual(0, m.Requests.Values.Count);
            Assert.IsFalse(m.Back.Value);
            Assert.IsTrue(m.Front.Value);
        }

        [TestMethod]
        public void LeftClick_RequestsNothing_UnlessItIsTheButton()
        {
            using var m = new Menu();

            m.Scene.Down(90, 10);
            m.Scene.Up(90, 10);
            Assert.AreEqual(0, m.Requests.Values.Count);

            m.Provider.SetButtons(MouseButtons.Left);
            m.Scene.Down(90, 10);
            m.Scene.Up(90, 10);
            Assert.AreEqual(1, m.Requests.Values.Count);
        }

        [TestMethod]
        public void NestedProviders_OnlyTheInnerOneRequests()
        {
            using var m = new Menu();
            using var inner = new Recorder<ContextMenuRequest>(default);
            var innerProvider = new ContextMenuProvider(null!);
            innerProvider.SetOnContextMenu(inner.Channel);
            m.Scene.Attach(m.Scene.Front, m.FrontItem, innerProvider);

            m.RightClick(60, 60);

            Assert.AreEqual(1, inner.Values.Count);
            Assert.AreEqual(0, m.Requests.Values.Count);
        }

        [TestMethod]
        public void Disabled_RequestsNothing_AndDisablingCancelsAPress()
        {
            using var m = new Menu();

            m.Scene.Down(60, 60, MouseButtons.Right);
            m.Provider.SetEnabled(false);
            m.Provider.SetEnabled(true);
            m.Scene.Up(60, 60, MouseButtons.Right);
            Assert.AreEqual(0, m.Requests.Values.Count);

            m.Provider.SetEnabled(false);
            m.RightClick(60, 60);
            Assert.AreEqual(0, m.Requests.Values.Count);
        }

        // Task 20: OnSelectionReplace.

        [TestMethod]
        [DataRow(Keys.None)]
        [DataRow(Keys.Shift)]
        [DataRow(Keys.Control)]
        public void RightClick_OnUnselectedItem_PublishesTheReplace_AfterTheSelection_BeforeTheRequest(Keys modifiers)
        {
            using var m = new Menu();
            using var replaces = SelectionTests.RecordReplaces(m.Selection);
            m.Select(back: false, front: true);
            var order = new List<string>();
            using var onReplace = replaces.Channel.Subscribe(_ => order.Add($"Replace {m.Back.Value} {m.Front.Value}"));
            using var onRequest = m.Requests.Channel.Subscribe(_ => order.Add("Request"));
            order.Clear();

            m.RightClick(15, 15, modifiers);

            SelectionTests.AssertPublished(replaces, new[] { m.Back.Channel });
            CollectionAssert.AreEqual(new[] { "Replace True False", "Request" }, order);
        }

        [TestMethod]
        public void RightClick_OnASelectedItem_OrTheBackground_DoesNotPublish()
        {
            using var m = new Menu();
            using var replaces = SelectionTests.RecordReplaces(m.Selection);
            m.Select(back: true, front: true);

            m.RightClick(15, 15);
            m.RightClick(90, 10);

            Assert.IsTrue(m.Back.Value);
            Assert.IsTrue(m.Front.Value);
            Assert.AreEqual(2, m.Requests.Values.Count);
            SelectionTests.AssertPublished(replaces);
        }
    }
}
