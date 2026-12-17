using System.Reactive;
using SkiaSharp;
using Stride.Core.Mathematics;
using VL.Fu.Behaviors;
using VL.Fu.Core.Interaction;
using VL.Fu.Tests.Core.Interaction.Recognizers;
using VL.Lib.Collections;
using VL.Lib.IO;
using VL.Lib.IO.Notifications;

namespace VL.Fu.Tests.Behaviors
{
    /// <summary>
    /// <see cref="ClickableBehavior"/>: clicks, the pressed state, and what happens to both when another gesture takes the pointer (O2).
    /// </summary>
    [TestClass]
    public sealed class ClickableTests
    {
        private sealed class Outputs : IDisposable
        {
            public Recorder<Unit> OnClick { get; } = new(Unit.Default);
            public Recorder<bool> IsPressed { get; } = new(false);
            public Recorder<Vector2> Position { get; } = new(Vector2.Zero);

            public ClickableBehavior Connect(ClickableBehavior clickable)
            {
                clickable.SetOnClick(OnClick.Channel);
                clickable.SetIsPressed(IsPressed.Channel);
                clickable.SetOnClickPosition(Position.Channel);
                return clickable;
            }

            public void Dispose()
            {
                OnClick.Dispose();
                IsPressed.Dispose();
                Position.Dispose();
            }
        }

        /// <summary>
        /// A behavior for Front that records which pointer notifications reach it, to see whether Child's press passed on.
        /// </summary>
        private static Probe Watch(BehaviorScene scene)
        {
            var probe = new Probe((_, _) => false);
            scene.Attach(scene.Front, probe);
            return probe;
        }

        private static int Count<T>(Probe probe) => probe.Received.OfType<T>().Count();

        [TestMethod]
        public void Click_PressesAtOnce_AndFiresOnceOnTheProcessedUp()
        {
            using var scene = new BehaviorScene();
            using var outputs = new Outputs();
            scene.Attach(scene.Child, outputs.Connect(new ClickableBehavior(null!)));

            scene.Down(35, 35);
            CollectionAssert.AreEqual(new[] { true }, outputs.IsPressed.Values);
            Assert.AreEqual(0, outputs.OnClick.Values.Count);

            Assert.IsTrue(scene.Up(36, 36));
            CollectionAssert.AreEqual(new[] { true, false }, outputs.IsPressed.Values);
            Assert.AreEqual(1, outputs.OnClick.Values.Count);
        }

        [TestMethod]
        public void Slip_KeepsThePressUntilTheUp_AndDoesNotClick()
        {
            using var scene = new BehaviorScene();
            using var outputs = new Outputs();
            scene.Attach(scene.Child, outputs.Connect(new ClickableBehavior(null!)));

            scene.Down(35, 35);
            scene.Move(55, 35);
            CollectionAssert.AreEqual(new[] { true }, outputs.IsPressed.Values);

            Assert.IsFalse(scene.Up(35, 35));
            CollectionAssert.AreEqual(new[] { true, false }, outputs.IsPressed.Values);
            Assert.AreEqual(0, outputs.OnClick.Values.Count);
        }

        [TestMethod]
        public void OtherButton_DoesNotPress()
        {
            using var scene = new BehaviorScene();
            using var outputs = new Outputs();
            scene.Attach(scene.Child, outputs.Connect(new ClickableBehavior(null!)));

            scene.Down(35, 35, MouseButtons.Right);
            scene.Up(35, 35, MouseButtons.Right);

            Assert.AreEqual(0, outputs.IsPressed.Values.Count);
            Assert.AreEqual(0, outputs.OnClick.Values.Count);
        }

        [TestMethod]
        public void Disabling_DuringAPress_ReleasesIt_AndTheUpDoesNotClick()
        {
            using var scene = new BehaviorScene();
            using var outputs = new Outputs();
            var clickable = outputs.Connect(new ClickableBehavior(null!));
            scene.Attach(scene.Child, clickable);
            scene.Down(35, 35);

            clickable.SetEnabled(false);
            clickable.SetEnabled(true);
            scene.Up(35, 35);

            CollectionAssert.AreEqual(new[] { true, false }, outputs.IsPressed.Values);
            Assert.AreEqual(0, outputs.OnClick.Values.Count);
        }

        [TestMethod]
        public void InvalidThreshold_IsIgnored()
        {
            var clickable = new ClickableBehavior(null!);

            clickable.SetThreshold(float.NaN);
            clickable.SetThreshold(-1f);

            Assert.AreEqual(6f, clickable.Threshold);
        }

        [TestMethod]
        public void NestedClickables_OnlyTheInnerOneClicks_AndTheOuterOneIsReleased()
        {
            using var scene = new BehaviorScene();
            using var inner = new Outputs();
            using var outer = new Outputs();
            scene.Attach(scene.Child, inner.Connect(new ClickableBehavior(null!)));
            scene.Attach(scene.Front, outer.Connect(new ClickableBehavior(null!)));

            scene.Down(35, 35);
            scene.Up(35, 35);

            Assert.AreEqual(1, inner.OnClick.Values.Count);
            Assert.AreEqual(0, outer.OnClick.Values.Count);
            CollectionAssert.AreEqual(new[] { true, false }, outer.IsPressed.Values);
        }

        [TestMethod]
        public void DragOfTheSameNode_SuppressesTheClick_ButKeepsThePressUntilTheUp()
        {
            using var scene = new BehaviorScene();
            using var outputs = new Outputs();
            var clickable = outputs.Connect(new ClickableBehavior(null!));
            clickable.SetThreshold(50f);
            scene.Attach(scene.Child, clickable, new DraggableBehavior(null!));

            scene.Down(35, 35);
            scene.Move(45, 35);
            Assert.IsNotNull(scene.Claims.ClaimOf(VL.Fu.Core.Interaction.PointerIds.Mouse));
            CollectionAssert.AreEqual(new[] { true }, outputs.IsPressed.Values);

            scene.Up(35, 35);
            CollectionAssert.AreEqual(new[] { true, false }, outputs.IsPressed.Values);
            Assert.AreEqual(0, outputs.OnClick.Values.Count);
        }

        [TestMethod]
        public void DragOfAnAncestor_ReleasesThePressAtOnce()
        {
            using var scene = new BehaviorScene();
            using var outputs = new Outputs();
            var clickable = outputs.Connect(new ClickableBehavior(null!));
            clickable.SetThreshold(50f);
            scene.Attach(scene.Child, clickable);
            scene.Attach(scene.Front, new DraggableBehavior(null!));

            scene.Down(35, 35);
            scene.Move(45, 35);
            CollectionAssert.AreEqual(new[] { true, false }, outputs.IsPressed.Values);

            scene.Up(35, 35);
            CollectionAssert.AreEqual(new[] { true, false }, outputs.IsPressed.Values);
            Assert.AreEqual(0, outputs.OnClick.Values.Count);
        }

        [TestMethod]
        public void Modifiers_Unset_ClicksWithAnyModifiers_AndDoesNotTakeThePress()
        {
            using var scene = new BehaviorScene();
            using var outputs = new Outputs();
            scene.Attach(scene.Child, outputs.Connect(new ClickableBehavior(null!)));
            var front = Watch(scene);

            Assert.IsFalse(scene.Down(35, 35, modifiers: Keys.Control | Keys.Alt));
            scene.Up(35, 35, modifiers: Keys.Control | Keys.Alt);

            Assert.AreEqual(1, outputs.OnClick.Values.Count);
            Assert.AreEqual(1, Count<MouseDownNotification>(front), "The press passed on to Front.");
        }

        [TestMethod]
        [DataRow(Keys.Control, Keys.Control, true, DisplayName = "Ctrl on Ctrl")]
        [DataRow(Keys.Control, Keys.Control | Keys.Shift, false, DisplayName = "Ctrl+Shift on Ctrl")]
        [DataRow(Keys.Control, Keys.None, false, DisplayName = "Plain on Ctrl")]
        [DataRow(Keys.Alt, Keys.Alt, true, DisplayName = "Alt on Alt")]
        [DataRow(Keys.None, Keys.None, true, DisplayName = "Plain on None")]
        [DataRow(Keys.None, Keys.Shift, false, DisplayName = "Shift on None")]
        public void Modifiers_Set_ExactMatchClicks_SupersetAndPlainDoNot(Keys set, Keys held, bool clicks)
        {
            using var scene = new BehaviorScene();
            using var outputs = new Outputs();
            var clickable = outputs.Connect(new ClickableBehavior(null!));
            clickable.SetModifiers(set);
            scene.Attach(scene.Child, clickable);
            var front = Watch(scene);

            Assert.AreEqual(clicks, scene.Down(35, 35, modifiers: held), "A matching press is taken.");
            scene.Up(35, 35, modifiers: held);

            Assert.AreEqual(clicks ? 1 : 0, outputs.OnClick.Values.Count);
            Assert.AreEqual(clicks ? 0 : 1, Count<MouseDownNotification>(front), "Front got the press.");
        }

        [TestMethod]
        public void Modifiers_SampledAtThePress_ReleaseModifiersIgnored()
        {
            using var scene = new BehaviorScene();
            using var outputs = new Outputs();
            var clickable = outputs.Connect(new ClickableBehavior(null!));
            clickable.SetModifiers(Keys.Control);
            scene.Attach(scene.Child, clickable);

            scene.Down(35, 35, modifiers: Keys.Control);
            scene.Up(35, 35);
            Assert.AreEqual(1, outputs.OnClick.Values.Count, "Ctrl let go before the release still clicks.");

            scene.Down(35, 35);
            scene.Up(35, 35, modifiers: Keys.Control);
            Assert.AreEqual(1, outputs.OnClick.Values.Count, "Ctrl held only at the release doesn't click.");
        }

        [TestMethod]
        public void UnmatchedPress_NoIsPressed_NoClick_ReturnsFalseOnPressAndRelease()
        {
            using var scene = new BehaviorScene();
            using var outputs = new Outputs();
            var clickable = outputs.Connect(new ClickableBehavior(null!));
            clickable.SetModifiers(Keys.Control);
            scene.Attach(scene.Child, clickable);
            var front = Watch(scene);

            Assert.IsFalse(scene.Down(35, 35));
            Assert.IsFalse(scene.Up(35, 35));

            Assert.AreEqual(0, outputs.IsPressed.Values.Count);
            Assert.AreEqual(0, outputs.OnClick.Values.Count);
            Assert.AreEqual(1, Count<MouseDownNotification>(front));
            Assert.AreEqual(1, Count<MouseUpNotification>(front));
        }

        /// <summary>
        /// Child is at (30, 30) in the window, so a press at (35, 36) is (5, 6) in it; the release a pixel away doesn't move it.
        /// </summary>
        [TestMethod]
        public void Click_WritesThePressPositionInNodeSpace_BeforeOnClick()
        {
            using var scene = new BehaviorScene();
            using var log = new ChannelLog();
            var clickable = new ClickableBehavior(null!);
            clickable.SetOnClickPosition(log.Watch("Position", Vector2.Zero, ChannelLog.Format));
            clickable.SetOnClick(log.Bang("Click"));
            scene.Attach(scene.Child, clickable);

            scene.Down(35, 36);
            scene.Up(36, 37);

            CollectionAssert.AreEqual(new[] { "Position 5,6", "Click" }, log.Entries);
        }

        [TestMethod]
        public void RepeatedClicksAtOneSpot_WriteThePositionEachTime()
        {
            using var scene = new BehaviorScene();
            using var outputs = new Outputs();
            scene.Attach(scene.Child, outputs.Connect(new ClickableBehavior(null!)));

            for (var i = 0; i < 2; i++)
            {
                scene.Down(35, 36);
                scene.Up(35, 36);
            }

            CollectionAssert.AreEqual(new[] { new Vector2(5, 6), new Vector2(5, 6) }, outputs.Position.Values);
        }

        /// <summary>
        /// A press on a node scaled to zero has no position in it. Its click fires alone, and the position of the click before
        /// isn't written again.
        /// </summary>
        [TestMethod]
        public void UnmappablePress_ClicksWithoutAPosition_AndDoesNotReplayThePreviousOne()
        {
            using var node = new TestNode();
            using var outputs = new Outputs();
            var clickable = outputs.Connect(new ClickableBehavior(null!));

            Click(clickable, node, SKMatrix.CreateTranslation(10, 10));
            Click(clickable, node, SKMatrix.CreateScale(0, 0));

            Assert.AreEqual(2, outputs.OnClick.Values.Count);
            CollectionAssert.AreEqual(new[] { new Vector2(5, 5) }, outputs.Position.Values);
        }

        [TestMethod]
        public void Escape_DuringAPress_ClearsIsPressed_AndTheReleaseDoesNotClick_NextClickWorks()
        {
            using var scene = new BehaviorScene();
            using var outputs = new Outputs();
            scene.Attach(scene.Child, outputs.Connect(new ClickableBehavior(null!)));

            scene.Down(35, 35);
            Assert.IsFalse(scene.Escape(), "Escape stays unprocessed.");
            CollectionAssert.AreEqual(new[] { true, false }, outputs.IsPressed.Values);
            scene.Up(35, 35);
            Assert.AreEqual(0, outputs.OnClick.Values.Count);

            scene.Down(35, 35);
            scene.Up(35, 35);
            Assert.AreEqual(1, outputs.OnClick.Values.Count);
        }

        /// <summary>
        /// A drag of the same node holds the pointer, so the clickable leaves the press to that claim:
        /// Escape reaches the claims, and the claim's cancel ends the press.
        /// </summary>
        [TestMethod]
        public void Escape_IsNotProcessed_SoAClaimElsewhereIsStillCancelled()
        {
            using var scene = new BehaviorScene();
            using var outputs = new Outputs();
            var clickable = outputs.Connect(new ClickableBehavior(null!));
            clickable.SetThreshold(50f);
            scene.Attach(scene.Child, clickable, new DraggableBehavior(null!));
            scene.Down(35, 35);
            scene.Move(45, 35);
            Assert.IsNotNull(scene.Claims.ClaimOf(PointerIds.Mouse));

            Assert.IsFalse(scene.Escape());

            Assert.IsNull(scene.Claims.ClaimOf(PointerIds.Mouse));
            CollectionAssert.AreEqual(new[] { true, false }, outputs.IsPressed.Values);
            scene.Up(35, 35);
            CollectionAssert.AreEqual(new[] { true, false }, outputs.IsPressed.Values);
            Assert.AreEqual(0, outputs.OnClick.Values.Count);
        }

        [TestMethod]
        public void NodeRemovedDuringAPress_NoClick_NextClickWorks()
        {
            using var scene = new BehaviorScene();
            using var outputs = new Outputs();
            scene.Attach(scene.Child, outputs.Connect(new ClickableBehavior(null!)));

            scene.Down(35, 35);
            scene.Front.SetChildren(Spread<BehaviorScene.Node>.Empty);
            scene.Frame();
            scene.Up(35, 35);
            CollectionAssert.AreEqual(new[] { true, false }, outputs.IsPressed.Values);
            Assert.AreEqual(0, outputs.OnClick.Values.Count);

            scene.Front.SetChildren(Spread.Create(new[] { scene.Child }));
            scene.Frame();
            scene.Down(35, 35);
            scene.Up(35, 35);
            Assert.AreEqual(1, outputs.OnClick.Values.Count);
        }

        [TestMethod]
        public void BehaviorRemovedDuringAPress_NoClick()
        {
            using var scene = new BehaviorScene();
            using var outputs = new Outputs();
            var clickable = outputs.Connect(new ClickableBehavior(null!));
            scene.Attach(scene.Child, clickable);

            scene.Down(35, 35);
            scene.Attach(scene.Child);
            scene.Frame();
            scene.Attach(scene.Child, clickable);
            scene.Up(35, 35);

            CollectionAssert.AreEqual(new[] { true, false }, outputs.IsPressed.Values);
            Assert.AreEqual(0, outputs.OnClick.Values.Count);
        }

        [TestMethod]
        public void SwappingOnClickPositionDuringAPress_CancelsIt()
        {
            using var scene = new BehaviorScene();
            using var outputs = new Outputs();
            using var other = new Recorder<Vector2>(Vector2.Zero);
            var clickable = outputs.Connect(new ClickableBehavior(null!));
            scene.Attach(scene.Child, clickable);

            scene.Down(35, 35);
            clickable.SetOnClickPosition(other.Channel);
            scene.Up(35, 35);

            CollectionAssert.AreEqual(new[] { true, false }, outputs.IsPressed.Values);
            Assert.AreEqual(0, outputs.OnClick.Values.Count);
            Assert.AreEqual(0, other.Values.Count);
        }

        /// <summary>
        /// A press and a release at (15, 15) in the window, sent straight to the clickable as if the node forwarded them
        /// through the given matrix.
        /// </summary>
        private static void Click(ClickableBehavior clickable, TestNode node, SKMatrix nodeToWindow)
        {
            var area = new Vector2(100, 100);
            var position = new Vector2(15, 15);
            var down = new MouseDownNotification(position, area, MouseButtons.Left, Keys.None, null!);
            var up = new MouseUpNotification(position, area, MouseButtons.Left, Keys.None, null!);
            clickable.Notify(down.WithSender(new FuNotificationSender(node, nodeToWindow, SKMatrix.Identity, 1f, down, 0)), default);
            clickable.Notify(up.WithSender(new FuNotificationSender(node, nodeToWindow, SKMatrix.Identity, 1f, up, 0)), default);
        }
    }
}
