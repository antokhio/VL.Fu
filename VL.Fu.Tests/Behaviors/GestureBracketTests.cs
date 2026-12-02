using Stride.Core.Mathematics;
using VL.Fu.Behaviors;
using VL.Lib.Reactive;

namespace VL.Fu.Tests.Behaviors
{
    /// <summary>
    /// Gesture brackets (N10a): when the running bool and the start, end and cancel bangs are written, relative to the values,
    /// and which node brackets a gesture: the behavior for a gesture alone, the <see cref="SelectionProvider"/> for a group.
    /// </summary>
    /// <remarks>
    /// Every channel writes into one <see cref="ChannelLog"/>, so the tests check the order across channels.
    /// Back is at (10, 10) and Front at (30, 30), both 40 × 40; (15, 15) presses Back, (65, 65) presses Front.
    /// </remarks>
    [TestClass]
    public sealed class GestureBracketTests
    {
        // Draggable

        [TestMethod]
        public void Draggable_OpensBeforeTheFirstOffset_AndClosesAfterTheLast()
        {
            using var scene = new BehaviorScene();
            using var log = new ChannelLog();
            scene.Attach(scene.Back, Draggable(log));

            scene.Down(15, 15);
            scene.Move(25, 20);
            scene.Move(35, 25);
            scene.Up(35, 25);

            CollectionAssert.AreEqual(
                new[] { "IsDragging True", "OnDragStart", "Offset 10,5", "Offset 20,10", "IsDragging False", "OnDragEnd" },
                log.Entries
            );
        }

        [TestMethod]
        public void Draggable_Escape_WritesZero_ThenFalse_ThenTheCancel()
        {
            using var scene = new BehaviorScene();
            using var log = new ChannelLog();
            scene.Attach(scene.Back, Draggable(log));
            scene.Down(15, 15);
            scene.Move(25, 20);
            log.Entries.Clear();

            scene.Escape();

            CollectionAssert.AreEqual(new[] { "Offset 0,0", "IsDragging False", "OnDragCancel" }, log.Entries);
        }

        [TestMethod]
        public void Draggable_SwappingAChannel_CancelsOnTheChannelsItOpenedOn()
        {
            using var scene = new BehaviorScene();
            using var log = new ChannelLog();
            var draggable = Draggable(log);
            scene.Attach(scene.Back, draggable);
            scene.Down(15, 15);
            scene.Move(25, 20);
            log.Entries.Clear();

            draggable.SetIsDragging(log.Watch("NewIsDragging", false));

            CollectionAssert.AreEqual(new[] { "Offset 0,0", "IsDragging False", "OnDragCancel" }, log.Entries);
        }

        // Movable alone

        [TestMethod]
        public void MovableAlone_OpensBeforeTheFirstPosition_AndClosesAfterTheLast()
        {
            using var scene = new BehaviorScene();
            using var log = new ChannelLog();
            scene.Attach(scene.Back, Movable(log, "Back"));

            scene.Down(15, 15);
            scene.Move(25, 20);
            scene.Up(35, 25);

            CollectionAssert.AreEqual(
                new[] { "IsMoving True", "OnMoveStart", "Back 20,15", "Back 30,20", "IsMoving False", "OnMoveEnd" },
                log.Entries
            );
        }

        [TestMethod]
        public void MovableAlone_Escape_RestoresTheValue_ThenFalse_ThenTheCancel()
        {
            using var scene = new BehaviorScene();
            using var log = new ChannelLog();
            scene.Attach(scene.Back, Movable(log, "Back"));
            scene.Down(15, 15);
            scene.Move(25, 20);
            log.Entries.Clear();

            scene.Escape();

            CollectionAssert.AreEqual(new[] { "Back 10,10", "IsMoving False", "OnMoveCancel" }, log.Entries);
        }

        [TestMethod]
        public void MovableAlone_Disabling_RestoresTheValue_ThenFalse_ThenTheCancel()
        {
            using var scene = new BehaviorScene();
            using var log = new ChannelLog();
            var movable = Movable(log, "Back");
            scene.Attach(scene.Back, movable);
            scene.Down(15, 15);
            scene.Move(25, 20);
            log.Entries.Clear();

            movable.SetEnabled(false);

            CollectionAssert.AreEqual(new[] { "Back 10,10", "IsMoving False", "OnMoveCancel" }, log.Entries);
        }

        [TestMethod]
        public void MovableAlone_UnderTheThreshold_FiresNothing()
        {
            using var scene = new BehaviorScene();
            using var log = new ChannelLog();
            scene.Attach(scene.Back, Movable(log, "Back"));

            scene.Down(15, 15);
            scene.Move(16, 15);
            scene.Up(16, 15);

            Assert.AreEqual(0, log.Entries.Count);
        }

        // Transformable alone

        [TestMethod]
        public void TransformableAlone_Drag_OpensBeforeTheFirstValue_AndClosesAfterTheLast()
        {
            using var scene = new BehaviorScene();
            using var log = new ChannelLog();
            scene.Attach(scene.Front, Transformable(log, m => $"{m.TranslationVector.X:0.##},{m.TranslationVector.Y:0.##}"));

            scene.Down(60, 60);
            scene.Move(70, 65);
            scene.Up(80, 70);

            CollectionAssert.AreEqual(
                new[]
                {
                    "IsTransforming True", "OnTransformStart", "Transformation 10,5", "Transformation 20,10",
                    "IsTransforming False", "OnTransformEnd",
                },
                log.Entries
            );
        }

        [TestMethod]
        public void TransformableAlone_PinchDisabled_RestoresTheValue_ThenFalse_ThenTheCancel()
        {
            using var scene = new BehaviorScene();
            using var log = new ChannelLog();
            var transformable = Transformable(log, m => m == Matrix.Identity ? "identity" : "moved");
            scene.Attach(scene.Front, transformable);
            scene.TouchDown(7, 45, 45);
            scene.TouchDown(8, 65, 65);
            scene.TouchMove(8, 75, 75);
            CollectionAssert.AreEqual(
                new[] { "IsTransforming True", "OnTransformStart", "Transformation moved" },
                log.Entries
            );
            log.Entries.Clear();

            transformable.SetEnabled(false);

            CollectionAssert.AreEqual(
                new[] { "Transformation identity", "IsTransforming False", "OnTransformCancel" },
                log.Entries
            );
        }

        [TestMethod]
        public void TransformableAlone_ADragThatTurnsIntoAPinch_EndsAndStartsAgain()
        {
            using var scene = new BehaviorScene();
            using var log = new ChannelLog();
            scene.Attach(scene.Front, Transformable(log, _ => "*"));

            scene.TouchDown(7, 45, 45);
            scene.TouchMove(7, 55, 45);
            scene.TouchDown(8, 65, 65);
            scene.TouchMove(8, 75, 75);

            CollectionAssert.AreEqual(
                new[]
                {
                    "IsTransforming True", "OnTransformStart", "Transformation *",
                    "IsTransforming False", "OnTransformEnd",
                    "IsTransforming True", "OnTransformStart", "Transformation *",
                },
                log.Entries
            );
        }

        // Groups

        [TestMethod]
        public void GroupDrivenByAnItem_OpensBeforeAnyMemberWrites_AndClosesAfterTheirLastWrite()
        {
            using var g = new Group();
            g.Select(back: true, front: true);

            g.Scene.Down(15, 15);
            g.Scene.Move(25, 15);
            g.Scene.Up(35, 15);

            CollectionAssert.AreEqual(
                new[]
                {
                    "IsManipulating True", "OnManipulationStart", "Front 40,30", "Back 20,10", "Front 50,30", "Back 30,10",
                    "IsManipulating False", "OnManipulationEnd",
                },
                g.Log.Entries
            );
        }

        [TestMethod]
        public void GroupDrivenByTheProvider_OpensBeforeAnyMemberWrites_AndClosesAfterTheirLastWrite()
        {
            using var g = new Group();
            g.Select(back: true, front: true);

            g.Scene.Down(60, 20);
            g.Scene.Move(70, 30);
            g.Scene.Up(80, 40);

            CollectionAssert.AreEqual(
                new[]
                {
                    "IsManipulating True", "OnManipulationStart", "Front 40,40", "Back 20,20", "Front 50,50", "Back 30,30",
                    "IsManipulating False", "OnManipulationEnd",
                },
                g.Log.Entries
            );
        }

        [TestMethod]
        public void GroupEscape_RestoresEveryMember_ThenFalse_ThenTheCancel()
        {
            using var g = new Group();
            g.Select(back: true, front: true);
            g.Scene.Down(15, 15);
            g.Scene.Move(25, 15);
            g.Log.Entries.Clear();

            g.Scene.Escape();

            CollectionAssert.AreEqual(
                new[] { "Front 30,30", "Back 10,10", "IsManipulating False", "OnManipulationCancel" },
                g.Log.Entries
            );
        }

        [TestMethod]
        public void DisablingTheProvider_ClosesTheBracket_WithTheCancelAtTheNextInput()
        {
            using var g = new Group();
            g.Select(back: true, front: true);
            g.Scene.Down(15, 15);
            g.Scene.Move(25, 15);
            g.Log.Entries.Clear();

            g.Provider.SetEnabled(false);
            Assert.AreEqual(0, g.Log.Entries.Count);

            g.Scene.Move(35, 15);

            CollectionAssert.AreEqual(
                new[] { "Front 30,30", "Back 10,10", "IsManipulating False", "OnManipulationCancel" },
                g.Log.Entries
            );
        }

        [TestMethod]
        public void AGroupOfOne_IsBracketedByTheProvider_NotByTheItem()
        {
            using var g = new Group();

            // The press selects Back, so the drag moves the selection: Back alone.
            g.Scene.Down(15, 15);
            g.Scene.Move(25, 15);
            g.Scene.Up(25, 15);

            CollectionAssert.AreEqual(
                new[] { "IsManipulating True", "OnManipulationStart", "Back 20,10", "IsManipulating False", "OnManipulationEnd" },
                g.Log.Entries
            );
        }

        [TestMethod]
        public void AnItemThatIsntSelectable_IsBracketedByItself_UnderAProvider()
        {
            using var scene = new BehaviorScene();
            using var log = new ChannelLog();
            var provider = new SelectionProvider(null!);
            Bracket(provider, log);
            scene.Attach(scene.Root, provider);
            scene.Attach(scene.Back, Movable(log, "Back"));

            scene.Down(15, 15);
            scene.Move(25, 15);
            scene.Up(25, 15);

            CollectionAssert.AreEqual(
                new[] { "IsMoving True", "OnMoveStart", "Back 20,10", "IsMoving False", "OnMoveEnd" },
                log.Entries
            );
        }

        [TestMethod]
        public void ASecondGroupGesture_ThatIsRefused_FiresNothing()
        {
            using var g = new Group();
            g.Select(back: true, front: true);
            g.Scene.TouchDown(7, 15, 15);
            g.Scene.TouchMove(7, 25, 15);

            g.Scene.TouchDown(8, 65, 65);
            g.Scene.TouchMove(8, 65, 75);
            g.Scene.TouchUp(8, 65, 75);
            g.Scene.TouchUp(7, 25, 15);

            Assert.AreEqual(1, g.Log.Entries.Count(e => e == "OnManipulationStart"));
            Assert.AreEqual(1, g.Log.Entries.Count(e => e == "OnManipulationEnd"));
            Assert.IsFalse(g.Log.Entries.Any(e => e.StartsWith("IsMoving") || e.StartsWith("OnMove")));
        }

        [TestMethod]
        public void AMarquee_FiresNoBracket()
        {
            using var g = new Group();

            g.Scene.Down(90, 90);
            g.Scene.Move(80, 80);
            g.Scene.Move(5, 5);
            g.Scene.Up(5, 5);

            Assert.IsTrue(g.BackSelected.Value);
            Assert.AreEqual(0, g.Log.Entries.Count);
        }

        [TestMethod]
        public void SwappingAProviderChannel_DuringAGroupMove_ClosesOnTheChannelItOpenedOn()
        {
            using var g = new Group();
            g.Select(back: true, front: true);
            g.Scene.Down(15, 15);
            g.Scene.Move(25, 15);

            g.Provider.SetIsManipulating(g.Log.Watch("NewIsManipulating", false));
            g.Scene.Up(25, 15);

            CollectionAssert.AreEqual(new[] { "IsManipulating False", "OnManipulationEnd" }, g.Log.Entries.TakeLast(2).ToArray());
            Assert.IsFalse(g.Log.Entries.Any(e => e.StartsWith("NewIsManipulating")));
        }

        /// <summary>
        /// The provider on Root, Back and Front its items with a <see cref="MovableBehavior"/> each, starting at their layout positions.
        /// The log has the provider's bracket, the positions and the items' own brackets; selection isn't logged.
        /// </summary>
        private sealed class Group : IDisposable
        {
            public Group()
            {
                Bracket(Provider, Log);
                BackItem.SetIsSelected(BackSelected.Channel);
                FrontItem.SetIsSelected(FrontSelected.Channel);
                Scene.Attach(Scene.Root, Provider);
                Scene.Attach(Scene.Back, BackItem, Movable(Log, "Back", new Vector2(10, 10)));
                Scene.Attach(Scene.Front, FrontItem, Movable(Log, "Front", new Vector2(30, 30)));
            }

            public BehaviorScene Scene { get; } = new();
            public ChannelLog Log { get; } = new();
            public SelectionProvider Provider { get; } = new(null!);
            public SelectableBehavior BackItem { get; } = new(null!);
            public SelectableBehavior FrontItem { get; } = new(null!);
            public Recorder<bool> BackSelected { get; } = new(false);
            public Recorder<bool> FrontSelected { get; } = new(false);

            public void Select(bool back, bool front)
            {
                BackSelected.Channel.Value = back;
                FrontSelected.Channel.Value = front;
            }

            public void Dispose()
            {
                Scene.Dispose();
                Log.Dispose();
                BackSelected.Dispose();
                FrontSelected.Dispose();
            }
        }

        private static DraggableBehavior Draggable(ChannelLog log)
        {
            var draggable = new DraggableBehavior(null!);
            draggable.SetOffset(log.Watch("Offset", Vector2.Zero, ChannelLog.Format));
            draggable.SetIsDragging(log.Watch("IsDragging", false));
            draggable.SetOnDragStart(log.Bang("OnDragStart"));
            draggable.SetOnDragEnd(log.Bang("OnDragEnd"));
            draggable.SetOnDragCancel(log.Bang("OnDragCancel"));
            return draggable;
        }

        private static MovableBehavior Movable(ChannelLog log, string name, Vector2? start = null)
        {
            var movable = new MovableBehavior(null!);
            movable.SetPosition(log.Watch(name, start ?? new Vector2(10, 10), ChannelLog.Format));
            movable.SetIsMoving(log.Watch("IsMoving", false));
            movable.SetOnMoveStart(log.Bang("OnMoveStart"));
            movable.SetOnMoveEnd(log.Bang("OnMoveEnd"));
            movable.SetOnMoveCancel(log.Bang("OnMoveCancel"));
            return movable;
        }

        private static TransformableBehavior Transformable(ChannelLog log, Func<Matrix, string> format)
        {
            var transformable = new TransformableBehavior(null!);
            transformable.SetTransformation(log.Watch("Transformation", Matrix.Identity, format));
            transformable.SetIsTransforming(log.Watch("IsTransforming", false));
            transformable.SetOnTransformStart(log.Bang("OnTransformStart"));
            transformable.SetOnTransformEnd(log.Bang("OnTransformEnd"));
            transformable.SetOnTransformCancel(log.Bang("OnTransformCancel"));
            return transformable;
        }

        private static void Bracket(SelectionProvider provider, ChannelLog log)
        {
            provider.SetIsManipulating(log.Watch("IsManipulating", false));
            provider.SetOnManipulationStart(log.Bang("OnManipulationStart"));
            provider.SetOnManipulationEnd(log.Bang("OnManipulationEnd"));
            provider.SetOnManipulationCancel(log.Bang("OnManipulationCancel"));
        }
    }
}
