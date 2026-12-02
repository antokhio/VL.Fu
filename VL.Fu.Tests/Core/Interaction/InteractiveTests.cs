using Microsoft.Extensions.Logging;
using VL.Fu.Core.Interaction;
using VL.Fu.Core.Region;
using VL.Fu.Core.Styles;
using VL.Fu.Core.Styling;
using VL.Fu.Styles;
using VL.Lib.Collections;
using VL.Lib.IO.Notifications;
using VL.Skia;

namespace VL.Fu.Tests.Core.Interaction
{
    [TestClass]
    public sealed class InteractiveTests
    {
        private sealed class Node : RegionProvider
        {
            public Node()
                : base(null!) { }

            public List<string> Warnings { get; } = new();

            public override void Log(LogLevel level, string message, TimeSpan? lifetime = null)
            {
                if (level >= LogLevel.Warning)
                    Warnings.Add(message);
                base.Log(level, message, lifetime);
            }
        }

        private sealed class Behavior : IBehavior
        {
            public bool Notify(INotification notification, CallerInfo caller) => false;
        }

        private static IStyle? StyleOf(PointerEvents value)
        {
            var node = new SetPointerEventsNode(null!);
            node.SetPointerEvents(value);
            return node.Output;
        }

        [TestMethod]
        public void PointerEvents_DefaultsToAuto()
        {
            using var node = new Node();

            Assert.AreEqual(PointerEvents.Auto, node.PointerEvents);
        }

        [TestMethod]
        public void SetPointerEvents_StoresValue()
        {
            using var node = new Node();

            node.SetPointerEvents(PointerEvents.None);

            Assert.AreEqual(PointerEvents.None, node.PointerEvents);
            Assert.AreEqual(0, node.Warnings.Count);
        }

        [TestMethod]
        public void SetPointerEvents_UndefinedValue_IsIgnoredWithWarning()
        {
            using var node = new Node();
            node.SetPointerEvents(PointerEvents.None);

            node.SetPointerEvents((PointerEvents)42);

            Assert.AreEqual(PointerEvents.None, node.PointerEvents);
            Assert.AreEqual(1, node.Warnings.Count);
        }

        [TestMethod]
        public void Style_CommitsPointerEvents()
        {
            using var node = new Node();

            node.SetStyle(StyleOf(PointerEvents.None));

            Assert.AreEqual(PointerEvents.None, node.PointerEvents);
        }

        [TestMethod]
        public void Style_Removed_ReturnsToAuto()
        {
            using var node = new Node();
            node.SetStyle(StyleOf(PointerEvents.None));

            node.SetStyle(null);

            Assert.AreEqual(PointerEvents.Auto, node.PointerEvents);
        }

        [TestMethod]
        public void Style_Unchanged_KeepsDirectValue()
        {
            using var node = new Node();
            node.SetStyle(new PointerEventsStyle(Array.Empty<IStyle>(), PointerEvents.Auto));

            node.SetPointerEvents(PointerEvents.None);
            node.SetStyle(new PointerEventsStyle(Array.Empty<IStyle>(), PointerEvents.Auto));

            Assert.AreEqual(PointerEvents.None, node.PointerEvents);
        }

        private static IStyle HitTestStyleOf(IHitTest hitTest) => new HitTestStyle(Array.Empty<IStyle>(), hitTest);

        [TestMethod]
        public void HitTest_DefaultsToNull()
        {
            using var node = new Node();

            Assert.IsNull(node.HitTest);
        }

        [TestMethod]
        public void SetHitTest_StoresValue()
        {
            using var node = new Node();
            var shape = new EmptyShape();

            node.SetHitTest(shape);

            Assert.AreSame(shape, node.HitTest);
        }

        [TestMethod]
        public void Style_CommitsHitTest_KeepsADirectValueUntilItChanges_AndRemovedReturnsToNull()
        {
            using var node = new Node();
            var styled = new OutlineShape(Thickness: 4);
            var direct = new EmptyShape();
            var style = HitTestStyleOf(styled);

            node.SetStyle(style);
            Assert.AreSame(styled, node.HitTest);

            node.SetHitTest(direct);
            node.SetStyle(HitTestStyleOf(styled));
            Assert.AreSame(direct, node.HitTest, "The pass styled the same instance, so the direct value holds.");

            node.SetStyle(null);
            Assert.IsNull(node.HitTest);
        }

        [TestMethod]
        public void Style_ComparesHitTestByReference()
        {
            using var node = new Node();
            var first = new RectShape(Inflate: 2);
            var second = new RectShape(Inflate: 2);
            Assert.AreEqual(first, second, "Equal by value.");

            node.SetStyle(HitTestStyleOf(first));
            node.SetHitTest(null);
            node.SetStyle(HitTestStyleOf(second));

            Assert.AreSame(second, node.HitTest, "Another instance commits, though it is equal by value.");
            Assert.AreNotEqual(HitTestStyleOf(first), HitTestStyleOf(second));
            Assert.AreEqual(HitTestStyleOf(first), HitTestStyleOf(first));
        }

        [TestMethod]
        public void HitTestStyle_WithoutATest_IsSkipped_AndTheEarlierValueHolds()
        {
            using var node = new Node();
            var earlier = new EmptyShape();

            node.SetStyle(new HitTestStyle(new IStyle[] { HitTestStyleOf(earlier) }, null!));

            Assert.AreSame(earlier, node.HitTest);
            Assert.AreEqual(1, node.Warnings.Count);
        }

        private static IStyle AreaTestStyleOf(IAreaTest areaTest, params IStyle[] inputs) => new AreaTestStyle(inputs, areaTest);

        [TestMethod]
        public void AreaTest_DefaultsToNull()
        {
            using var node = new Node();

            Assert.IsNull(node.AreaTest);
        }

        [TestMethod]
        public void SetAreaTest_StoresValue()
        {
            using var node = new Node();
            var shape = new EmptyShape();

            node.SetAreaTest(shape);

            Assert.AreSame(shape, node.AreaTest);
        }

        [TestMethod]
        public void Style_CommitsAreaTest_KeepsADirectValueUntilItChanges_AndRemovedReturnsToNull()
        {
            using var node = new Node();
            var styled = new OutlineShape(Thickness: 4);
            var direct = new EmptyShape();

            node.SetStyle(AreaTestStyleOf(styled));
            Assert.AreSame(styled, node.AreaTest);

            node.SetAreaTest(direct);
            node.SetStyle(AreaTestStyleOf(styled));
            Assert.AreSame(direct, node.AreaTest, "The pass styled the same instance, so the direct value holds.");

            node.SetStyle(null);
            Assert.IsNull(node.AreaTest);
        }

        [TestMethod]
        public void Style_ComparesAreaTestByReference()
        {
            using var node = new Node();
            var first = new RectShape(Inflate: 2);
            var second = new RectShape(Inflate: 2);

            node.SetStyle(AreaTestStyleOf(first));
            node.SetAreaTest(null);
            node.SetStyle(AreaTestStyleOf(second));

            Assert.AreSame(second, node.AreaTest, "Another instance commits, though it is equal by value.");
            Assert.AreNotEqual(AreaTestStyleOf(first), AreaTestStyleOf(second));
            Assert.AreEqual(AreaTestStyleOf(first), AreaTestStyleOf(first));
        }

        [TestMethod]
        public void AreaTestStyle_WithoutATest_IsSkipped_AndTheEarlierValueHolds()
        {
            using var node = new Node();
            var earlier = new EmptyShape();

            node.SetStyle(new AreaTestStyle(new IStyle[] { AreaTestStyleOf(earlier) }, null!));

            Assert.AreSame(earlier, node.AreaTest);
            Assert.AreEqual(1, node.Warnings.Count);
        }

        [TestMethod]
        public void Style_OneShapeForBothTests_RemovingTheAreaTestKeepsTheHitTest()
        {
            using var node = new Node();
            var shape = new OutlineShape(Thickness: 4);

            node.SetStyle(AreaTestStyleOf(shape, HitTestStyleOf(shape)));
            Assert.AreSame(shape, node.HitTest);
            Assert.AreSame(shape, node.AreaTest);

            node.SetStyle(HitTestStyleOf(shape));
            Assert.AreSame(shape, node.HitTest);
            Assert.IsNull(node.AreaTest);
        }

        [TestMethod]
        public void Behaviors_DefaultToEmpty()
        {
            using var node = new Node();

            Assert.AreEqual(0, node.Behaviors.Count);
        }

        [TestMethod]
        public void SetBehaviors_StoresInPinOrder()
        {
            using var node = new Node();
            var a = new Behavior();
            var b = new Behavior();

            node.SetBehaviors(Spread.Create<IBehavior>(a, b));

            Assert.AreEqual(2, node.Behaviors.Count);
            Assert.AreSame(a, node.Behaviors[0]);
            Assert.AreSame(b, node.Behaviors[1]);
        }

        [TestMethod]
        public void SetBehaviors_Null_ClearsBehaviors()
        {
            using var node = new Node();
            node.SetBehaviors(Spread.Create<IBehavior>(new Behavior()));

            node.SetBehaviors((IReadOnlyList<IBehavior>?)null);

            Assert.AreEqual(0, node.Behaviors.Count);
            Assert.AreEqual(0, node.Warnings.Count);
        }

        [TestMethod]
        public void SetBehaviors_EmptyEntriesAndRepeats_AreDroppedWithOneWarning()
        {
            using var node = new Node();
            var a = new Behavior();
            var b = new Behavior();

            node.SetBehaviors(Spread.Create<IBehavior>(a, null!, a, b, null!));

            Assert.AreEqual(2, node.Behaviors.Count);
            Assert.AreSame(a, node.Behaviors[0]);
            Assert.AreSame(b, node.Behaviors[1]);
            Assert.AreEqual(1, node.Warnings.Count);
        }

        [TestMethod]
        public void SetBehaviors_EqualSequence_KeepsList()
        {
            using var node = new Node();
            var a = new Behavior();
            node.SetBehaviors(Spread.Create<IBehavior>(a));
            var before = node.Behaviors;

            node.SetBehaviors(Spread.Create<IBehavior>(a));

            Assert.AreSame(before, node.Behaviors);
        }

        [TestMethod]
        public void SetBehaviors_FuNode_IsIgnoredWithWarning()
        {
            using var node = new Node();
            using var other = new Node();
            var a = new Behavior();

            node.SetBehaviors(Spread.Create<IBehavior>(other, a));

            Assert.AreEqual(1, node.Behaviors.Count);
            Assert.AreSame(a, node.Behaviors[0]);
            Assert.AreEqual(1, node.Warnings.Count);
        }
    }
}
