using Stride.Core.Mathematics;
using VL.Core;
using VL.Fu.Behaviors;
using VL.Fu.Core.Interaction;
using VL.Lib.IO;
using VL.Skia;

namespace VL.Fu.Tests.Behaviors
{
    /// <summary>
    /// When <see cref="SelectionProvider"/> writes its bounds and selection (task 14): measured with the frame, moved with a
    /// group in the same delivery, moved with a canvas's view before the patch applies it, and a marquee that selects while it is drawn.
    /// </summary>
    /// <remarks>
    /// Unless a test says otherwise, the provider is on Root, and Back (10–50) and Front (30–70) are its items, each with a
    /// <see cref="MovableBehavior"/>. A test applies written positions to the nodes itself, as a patch does on its next mainloop.
    /// </remarks>
    [TestClass]
    public sealed class SelectionTimingTests
    {
        private const float Tolerance = 1e-3f;

        private sealed class Selection : IDisposable
        {
            public Selection(IBehavior? back = null, IBehavior? front = null)
            {
                Provider.SetSelectionBounds(Bounds.Channel);
                Provider.SetMarqueeRect(Marquee.Channel);
                BackItem.SetIsSelected(Log.Watch("back", false));
                FrontItem.SetIsSelected(Log.Watch("front", false));
                BackMove.SetPosition(BackPosition.Channel);
                FrontMove.SetPosition(FrontPosition.Channel);

                Scene.Attach(Scene.Root, Provider);
                Scene.Attach(Scene.Back, BackItem, back ?? BackMove);
                Scene.Attach(Scene.Front, FrontItem, front ?? FrontMove);
            }

            public BehaviorScene Scene { get; } = new();
            public ChannelLog Log { get; } = new();
            public SelectionProvider Provider { get; } = new(null!);
            public SelectableBehavior BackItem { get; } = new(null!);
            public SelectableBehavior FrontItem { get; } = new(null!);
            public MovableBehavior BackMove { get; } = new(null!);
            public MovableBehavior FrontMove { get; } = new(null!);
            public Recorder<Vector2> BackPosition { get; } = new(new Vector2(10, 10));
            public Recorder<Vector2> FrontPosition { get; } = new(new Vector2(30, 30));
            public Recorder<Optional<RectangleF>> Bounds { get; } = new(default);
            public Recorder<Optional<RectangleF>> Marquee { get; } = new(default);

            public bool Back => BackItem.IsSelected!.Value;
            public bool Front => FrontItem.IsSelected!.Value;

            /// <summary>
            /// Sets the selection as the patch would, then runs a frame so the bounds show it, and forgets what was logged.
            /// </summary>
            public void Select(bool back, bool front)
            {
                BackItem.IsSelected!.Value = back;
                FrontItem.IsSelected!.Value = front;
                Scene.Frame();
                Log.Entries.Clear();
                Bounds.Values.Clear();
            }

            /// <summary>
            /// Applies the positions the movers wrote, then runs a frame.
            /// </summary>
            public void ApplyAndFrame()
            {
                Scene.MoveTo(Scene.Back, BackPosition.Value);
                Scene.MoveTo(Scene.Front, FrontPosition.Value);
                Scene.Frame();
            }

            public void Dispose()
            {
                Scene.Dispose();
                Log.Dispose();
                BackPosition.Dispose();
                FrontPosition.Dispose();
                Bounds.Dispose();
                Marquee.Dispose();
            }
        }

        // §2: settled bounds.

        [TestMethod]
        public void ASelectionThePatchMakes_ShowsInTheBounds_WithTheNextFrame()
        {
            using var s = new Selection();

            s.BackItem.IsSelected!.Value = true;
            Assert.IsFalse(s.Bounds.Value.HasValue, "Nothing is measured before the frame.");

            s.Scene.Frame();
            Assert.AreEqual(new RectangleF(10, 10, 40, 40), s.Bounds.Value.Value);
        }

        [TestMethod]
        public void TheFrame_WritesNothing_WhenTheBoundsDidNotChange()
        {
            using var s = new Selection();
            s.Select(back: true, front: false);

            s.Scene.Frame();
            s.Scene.Frame();

            Assert.AreEqual(0, s.Bounds.Values.Count);
        }

        [TestMethod]
        public void WantsFrame_OnlyWhileEnabled_AndWithABoundsChannel()
        {
            using var s = new Selection();
            var receiver = (IFrameReceiver)s.Provider;
            Assert.IsTrue(receiver.WantsFrame);

            s.Provider.SetEnabled(false);
            Assert.IsFalse(receiver.WantsFrame);

            s.Provider.SetEnabled(true);
            s.Provider.SetSelectionBounds(null);
            Assert.IsFalse(receiver.WantsFrame);
        }

        // §3: on-time bounds during a group move.

        [TestMethod]
        public void GroupDrag_WritesTheMovedBounds_WithEachStep_AndNeverTheStaleOnes()
        {
            using var s = new Selection();
            s.Select(back: true, front: true);

            // Several moves within one frame: the patch hasn't applied the positions in between.
            s.Scene.Down(15, 15);
            s.Scene.Move(25, 20);
            s.Scene.Move(35, 25);

            CollectionAssert.AreEqual(
                new[] { Some(20, 15, 60, 60), Some(30, 20, 60, 60) },
                s.Bounds.Values
            );
        }

        [TestMethod]
        public void GroupDrag_TheBoundsAfterRelease_AreWhereTheItemsAre_WithoutFurtherInput()
        {
            using var s = new Selection();
            s.Select(back: true, front: true);

            s.Scene.Down(15, 15);
            s.Scene.Move(25, 20);
            s.ApplyAndFrame();
            s.Scene.Move(35, 25);
            s.Scene.Up(35, 25);
            Assert.AreEqual(new RectangleF(30, 20, 60, 60), s.Bounds.Value.Value, "Written with the last step.");

            var written = s.Bounds.Values.Count;
            s.ApplyAndFrame();

            Assert.AreEqual(new RectangleF(30, 20, 60, 60), s.Bounds.Value.Value);
            Assert.AreEqual(written, s.Bounds.Values.Count, "The measured bounds agree with the predicted ones.");
        }

        [TestMethod]
        public void GroupDrag_DrivenByTheProvider_PredictsTheBoundsToo()
        {
            using var s = new Selection();
            s.Select(back: true, front: true);

            // (60, 20) is background inside the bounds.
            s.Scene.Down(60, 20);
            s.Scene.Move(70, 20);
            s.Scene.Move(80, 25);

            CollectionAssert.AreEqual(
                new[] { Some(20, 10, 60, 60), Some(30, 15, 60, 60) },
                s.Bounds.Values,
                "The provider's own moves don't write the measured, stale bounds in between."
            );
            Assert.AreEqual(new Vector2(30, 15), s.BackPosition.Value);
        }

        [TestMethod]
        public void CancelledGroupDrag_WritesBackTheBoundsAtTheStart()
        {
            using var s = new Selection();
            s.Select(back: true, front: true);
            s.Scene.Down(15, 15);
            s.Scene.Move(25, 20);
            Assert.AreEqual(new RectangleF(20, 15, 60, 60), s.Bounds.Value.Value);

            s.Scene.Escape();

            Assert.AreEqual(new Vector2(10, 10), s.BackPosition.Value);
            Assert.AreEqual(new RectangleF(10, 10, 60, 60), s.Bounds.Value.Value);
        }

        [TestMethod]
        public void PinchingTheGroup_PredictsTheScaledBounds_AsTheFrameMeasuresThem()
        {
            using var back = new Recorder<Matrix>(Matrix.Identity);
            using var front = new Recorder<Matrix>(Matrix.Identity);
            var backTransformable = new TransformableBehavior(null!);
            var frontTransformable = new TransformableBehavior(null!);
            backTransformable.SetTransformation(back.Channel);
            frontTransformable.SetTransformation(front.Channel);
            using var s = new Selection(backTransformable, frontTransformable);
            s.Select(back: true, front: true);

            // Scaled by 1.5 about (55, 55), which moves to (60, 60): (10, 10)–(70, 70) becomes (−7.5, −7.5)–(82.5, 82.5).
            s.Scene.TouchDown(7, 45, 45);
            s.Scene.TouchDown(8, 65, 65);
            s.Scene.TouchMove(8, 75, 75);
            var expected = new RectangleF(-7.5f, -7.5f, 90, 90);
            AssertClose(expected, s.Bounds.Value.Value);

            s.Scene.Back.SetTransformation(back.Value);
            s.Scene.Front.SetTransformation(front.Value);
            s.Scene.Frame();

            AssertClose(expected, s.Bounds.Value.Value);
        }

        [TestMethod]
        public void RotatingTheGroup_PredictsABoxAroundWhatTheFrameMeasures()
        {
            using var back = new Recorder<Matrix>(Matrix.Identity);
            using var front = new Recorder<Matrix>(Matrix.Identity);
            var backTransformable = new TransformableBehavior(null!);
            var frontTransformable = new TransformableBehavior(null!);
            backTransformable.SetTransformation(back.Channel);
            frontTransformable.SetTransformation(front.Channel);
            using var s = new Selection(backTransformable, frontTransformable);
            s.Select(back: true, front: true);

            s.Scene.TouchDown(7, 45, 45);
            s.Scene.TouchDown(8, 65, 65);
            s.Scene.TouchMove(8, 45, 65);
            var predicted = s.Bounds.Value.Value;

            s.Scene.Back.SetTransformation(back.Value);
            s.Scene.Front.SetTransformation(front.Value);
            s.Scene.Frame();
            var measured = s.Bounds.Value.Value;

            Assert.IsTrue(predicted.Width > measured.Width - Tolerance && predicted.Height > measured.Height - Tolerance);
            Assert.IsTrue(predicted.Left <= measured.Left + Tolerance && predicted.Top <= measured.Top + Tolerance);
            Assert.IsTrue(predicted.Right >= measured.Right - Tolerance && predicted.Bottom >= measured.Bottom - Tolerance);
        }

        // §4: the camera.

        private sealed class Canvas : IDisposable
        {
            public Canvas(bool selectionFirst = false)
            {
                CanvasProvider.SetView(View.Channel);
                Provider.SetSelectionBounds(Bounds.Channel);
                Provider.SetMarqueeRect(Marquee.Channel);
                Content = Scene.AddChild(Scene.Root, 0, 0, 100, 100);
                var items = Scene.AddChildren(Content, new RectangleF(10, 10, 10, 10), new RectangleF(40, 40, 10, 10));
                A = items[0];
                B = items[1];

                if (selectionFirst)
                    Scene.Attach(Scene.Root, Provider, CanvasProvider);
                else
                    Scene.Attach(Scene.Root, CanvasProvider, Provider);
                Scene.Attach(A, Item(ASelected), Mover(APosition));
                Scene.Attach(B, Item(BSelected), Mover(BPosition));
            }

            public BehaviorScene Scene { get; } = new();
            public CanvasProvider CanvasProvider { get; } = new(null!);
            public SelectionProvider Provider { get; } = new(null!);
            public BehaviorScene.Node Content { get; }
            public BehaviorScene.Node A { get; }
            public BehaviorScene.Node B { get; }
            public Recorder<Matrix> View { get; } = new(Matrix.Identity);
            public Recorder<bool> ASelected { get; } = new(true);
            public Recorder<bool> BSelected { get; } = new(true);
            public Recorder<Vector2> APosition { get; } = new(new Vector2(10, 10));
            public Recorder<Vector2> BPosition { get; } = new(new Vector2(40, 40));
            public Recorder<Optional<RectangleF>> Bounds { get; } = new(default);
            public Recorder<Optional<RectangleF>> Marquee { get; } = new(default);

            /// <summary>
            /// Frames <paramref name="center"/> of the content at zoom 1, then applies the view as the patch does and runs a frame.
            /// </summary>
            public void Look(Vector2 center)
            {
                CanvasProvider.Frame(center, 1f);
                Scene.Frame();
                ApplyView();
            }

            /// <summary>
            /// Applies the view as the patch does on its next mainloop, then runs a frame.
            /// </summary>
            public void ApplyView()
            {
                Content.SetTransformation(View.Value);
                Scene.Frame();
            }

            public void Dispose()
            {
                Scene.Dispose();
                foreach (var recorder in new IDisposable[] { View, ASelected, BSelected, APosition, BPosition, Bounds, Marquee })
                    recorder.Dispose();
            }
        }

        [TestMethod]
        [DataRow(false, DisplayName = "Canvas first")]
        [DataRow(true, DisplayName = "Selection first")]
        public void Framing_MovesTheBounds_InTheFrameTheViewIsWritten(bool selectionFirst)
        {
            using var c = new Canvas(selectionFirst);
            c.Scene.Frame();
            Assert.AreEqual(new RectangleF(10, 10, 40, 40), c.Bounds.Value.Value);

            // The content's (20, 20) goes to the center, (50, 50): everything moves by (30, 30).
            c.CanvasProvider.Frame(new Vector2(20, 20), 1f);
            c.Scene.Frame();
            AssertClose(new RectangleF(40, 40, 40, 40), c.Bounds.Value.Value, "Before the patch applies the view.");
            var written = c.Bounds.Values.Count;

            c.ApplyView();

            AssertClose(new RectangleF(40, 40, 40, 40), c.Bounds.Value.Value);
            Assert.AreEqual(written, c.Bounds.Values.Count, "The measured bounds agree with the mapped ones.");
        }

        [TestMethod]
        public void Wheel_MovesTheBounds_InTheSameDelivery()
        {
            using var c = new Canvas();
            c.Scene.Frame();

            // 1.2 about the cursor: (10, 10)–(50, 50) becomes (2, 2)–(50, 50).
            c.Scene.Wheel(50, 50, 1);
            AssertClose(new RectangleF(2, 2, 48, 48), c.Bounds.Value.Value);
            var written = c.Bounds.Values.Count;

            c.ApplyView();

            AssertClose(new RectangleF(2, 2, 48, 48), c.Bounds.Value.Value);
            Assert.AreEqual(written, c.Bounds.Values.Count);
        }

        [TestMethod]
        public void Pan_MovesTheBounds_WithEachStep_AndBackOnCancel()
        {
            using var c = new Canvas();
            c.Scene.Frame();

            c.Scene.Down(90, 90, MouseButtons.Right);
            c.Scene.Move(95, 95);
            c.Scene.Move(100, 90);
            AssertClose(new RectangleF(20, 10, 40, 40), c.Bounds.Value.Value);

            c.Scene.Move(100, 100);
            AssertClose(new RectangleF(20, 20, 40, 40), c.Bounds.Value.Value, "Several steps before the patch applies any.");

            c.Scene.Escape();
            AssertClose(new RectangleF(10, 10, 40, 40), c.Bounds.Value.Value);
        }

        [TestMethod]
        public void APatchThatDoesNotApplyTheView_GetsMeasuredBounds_AfterTwoFrames()
        {
            using var c = new Canvas();
            c.Scene.Frame();

            c.CanvasProvider.Frame(new Vector2(20, 20), 1f);
            c.Scene.Frame();
            AssertClose(new RectangleF(40, 40, 40, 40), c.Bounds.Value.Value);

            c.Scene.Frame();
            c.Scene.Frame();

            Assert.AreEqual(new RectangleF(10, 10, 40, 40), c.Bounds.Value.Value);
        }

        [TestMethod]
        public void APressInsideTheBounds_AfterTheCameraMoved_MovesTheGroup()
        {
            using var c = new Canvas();
            c.Look(new Vector2(20, 20));

            // (60, 60) is background inside the bounds (40, 40)–(80, 80), the content's (30, 30).
            c.Scene.Down(60, 60);
            c.Scene.Move(70, 70);
            c.Scene.Move(80, 80);
            c.Scene.Up(80, 80);

            Assert.AreEqual(0, c.Marquee.Values.Count);
            Assert.AreEqual(new Vector2(30, 30), c.APosition.Value);
            AssertClose(new RectangleF(60, 60, 40, 40), c.Bounds.Value.Value);
        }

        // §5: live marquee.

        [TestMethod]
        public void Marquee_SelectsWhileDrawn_AndDeselectsWhatItUncovers()
        {
            using var s = new Selection();

            s.Scene.Down(5, 5);
            s.Scene.Move(20, 20);
            Assert.IsFalse(s.Back);

            s.Scene.Move(55, 55);
            Assert.IsTrue(s.Back);
            Assert.IsFalse(s.Front);

            s.Scene.Move(75, 75);
            Assert.IsTrue(s.Back);
            Assert.IsTrue(s.Front);

            s.Scene.Move(55, 55);
            Assert.IsTrue(s.Back);
            Assert.IsFalse(s.Front);

            s.Scene.Up(55, 55);
            Assert.IsTrue(s.Back);
            Assert.IsFalse(s.Front);
            Assert.IsFalse(s.Marquee.Value.HasValue);
        }

        [TestMethod]
        public void Marquee_WritesEveryDeselectBeforeAnySelect_AndOnlyChanges()
        {
            using var s = new Selection();
            s.Select(back: false, front: true);

            s.Scene.Down(5, 5);
            s.Scene.Move(20, 20);
            s.Scene.Move(55, 55);
            s.Scene.Move(56, 56);
            s.Scene.Up(56, 56);

            // The first step deselects Front: the marquee from (5, 5) to (20, 20) covers nothing.
            CollectionAssert.AreEqual(new[] { "front False", "back True" }, s.Log.Entries);
        }

        [TestMethod]
        public void ShiftMarquee_AddsToTheSelectionItStartedFrom()
        {
            using var s = new Selection();
            s.Select(back: false, front: true);

            s.Scene.Down(5, 5, MouseButtons.Left, Keys.Shift);
            s.Scene.Move(20, 20, Keys.Shift);
            s.Scene.Move(55, 55, Keys.Shift);
            Assert.IsTrue(s.Back);
            Assert.IsTrue(s.Front);

            s.Scene.Move(20, 20, Keys.Shift);
            Assert.IsFalse(s.Back, "Uncovered, Back returns to its state at the start.");
            Assert.IsTrue(s.Front);
        }

        [TestMethod]
        public void CtrlMarquee_FlipsAgainstTheSelectionItStartedFrom()
        {
            using var s = new Selection();
            s.Select(back: true, front: false);

            s.Scene.Down(5, 5, MouseButtons.Left, Keys.Control);
            s.Scene.Move(20, 20, Keys.Control);
            s.Scene.Move(55, 55, Keys.Control);
            Assert.IsFalse(s.Back);

            s.Scene.Move(56, 56, Keys.Control);
            Assert.IsFalse(s.Back, "A covered item flips once, not with every move.");

            s.Scene.Move(20, 20, Keys.Control);
            Assert.IsTrue(s.Back);
        }

        [TestMethod]
        public void Escape_WritesBackTheSelectionTheMarqueeStartedFrom_DeselectsFirst()
        {
            using var s = new Selection();
            s.Select(back: false, front: true);
            s.Scene.Down(5, 5);
            s.Scene.Move(20, 20);
            s.Scene.Move(55, 55);
            s.Log.Entries.Clear();

            s.Scene.Escape();

            CollectionAssert.AreEqual(new[] { "back False", "front True" }, s.Log.Entries);
            Assert.IsFalse(s.Marquee.Value.HasValue);
            Assert.AreEqual(new RectangleF(30, 30, 40, 40), s.Bounds.Value.Value);
        }

        [TestMethod]
        public void DisablingDuringAMarquee_WritesBackTheSelectionItStartedFrom()
        {
            using var s = new Selection();
            s.Select(back: false, front: true);
            s.Scene.Down(5, 5);
            s.Scene.Move(20, 20);
            s.Scene.Move(55, 55);

            s.Provider.SetEnabled(false);

            Assert.IsFalse(s.Back);
            Assert.IsTrue(s.Front);
        }

        [TestMethod]
        public void Marquee_TheBoundsFollowTheLiveSelection()
        {
            using var s = new Selection();

            s.Scene.Down(5, 5);
            s.Scene.Move(20, 20);
            s.Scene.Move(55, 55);

            Assert.AreEqual(new RectangleF(10, 10, 40, 40), s.Bounds.Value.Value);
        }

        private static SelectableBehavior Item(Recorder<bool> selected)
        {
            var item = new SelectableBehavior(null!);
            item.SetIsSelected(selected.Channel);
            return item;
        }

        private static MovableBehavior Mover(Recorder<Vector2> position)
        {
            var movable = new MovableBehavior(null!);
            movable.SetPosition(position.Channel);
            return movable;
        }

        private static Optional<RectangleF> Some(float x, float y, float width, float height) =>
            new(new RectangleF(x, y, width, height));

        private static void AssertClose(RectangleF expected, RectangleF actual, string? because = null)
        {
            var message = $"{actual}, expected {expected}. {because}";
            Assert.AreEqual(expected.X, actual.X, Tolerance, message);
            Assert.AreEqual(expected.Y, actual.Y, Tolerance, message);
            Assert.AreEqual(expected.Width, actual.Width, Tolerance, message);
            Assert.AreEqual(expected.Height, actual.Height, Tolerance, message);
        }
    }
}
