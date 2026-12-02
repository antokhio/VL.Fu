using Stride.Core.Mathematics;
using VL.Core;
using VL.Fu.Behaviors;
using VL.Fu.Core.Interaction;
using VL.Fu.Core.Styles;
using VL.Lib.IO;
using VL.Lib.Reactive;

namespace VL.Fu.Tests.Behaviors
{
    /// <summary>
    /// The geometry of the two selection tests that <c>.github\instructions\fu-selection-instructions.md</c> describes: the point
    /// hit test of a press and the area test of a marquee. Keep the two in sync.
    /// </summary>
    /// <remarks>
    /// The provider is on Root and Front (30–70) is its only item; Back (10–50) carries nothing, so a press on it is background.
    /// </remarks>
    [TestClass]
    public sealed class SelectionGeometryTests
    {
        private sealed class Geometry : IDisposable
        {
            public Geometry()
            {
                Provider.SetSelectionBounds(Bounds.Channel);
                Provider.SetMarqueeRect(Marquee.Channel);
                FrontItem.SetIsSelected(Front.Channel);
                Scene.Attach(Scene.Root, Provider);
                Scene.Attach(Scene.Front, FrontItem);
            }

            public BehaviorScene Scene { get; } = new();
            public SelectionProvider Provider { get; } = new(null!);
            public SelectableBehavior FrontItem { get; } = new(null!);
            public Recorder<bool> Front { get; } = new(false);
            public Recorder<Optional<RectangleF>> Bounds { get; } = new(default);
            public Recorder<Optional<RectangleF>> Marquee { get; } = new(default);

            public void Click(float x, float y)
            {
                Scene.Down(x, y);
                Scene.Up(x, y);
            }

            public void Drag(float fromX, float fromY, float toX, float toY)
            {
                Scene.Down(fromX, fromY);
                Scene.Move((fromX + toX) / 2, (fromY + toY) / 2);
                Scene.Move(toX, toY);
                Scene.Up(toX, toY);
            }

            public void Dispose()
            {
                Scene.Dispose();
                Front.Dispose();
                Bounds.Dispose();
                Marquee.Dispose();
            }
        }

        /// <summary>
        /// The marquee has to contain the whole box; an edge on the marquee's edge counts as inside.
        /// </summary>
        [TestMethod]
        [DataRow(30f, true)]
        [DataRow(30.5f, false)]
        public void Marquee_SelectsAnItemOnlyWhenItContainsTheWholeBox_EdgesIncluded(float corner, bool selected)
        {
            using var g = new Geometry();

            g.Drag(75, 75, corner, corner);

            Assert.AreEqual(selected, g.Front.Value);
        }

        [TestMethod]
        public void AnItemWithoutPointerEvents_IsNotHit_ButAMarqueeSelectsIt()
        {
            using var g = new Geometry();
            g.Scene.Front.SetPointerEvents(PointerEvents.None);
            g.Front.Channel.Value = true;

            g.Click(60, 60);
            Assert.IsFalse(g.Front.Value, "The click went through Front to the background, which clears.");

            g.Drag(75, 75, 25, 25);
            Assert.IsTrue(g.Front.Value);
        }

        [TestMethod]
        public void AnItemClippedOutOfView_IsNotHit_ButAMarqueeAroundItSelectsIt()
        {
            using var g = new Geometry();
            g.Scene.Clip(g.Scene.Front, border: 0);
            var clipped = g.Scene.AddChild(g.Scene.Front, 45, 0, 10, 10);
            using var isSelected = new Recorder<bool>(false);
            var item = new SelectableBehavior(null!);
            item.SetIsSelected(isSelected.Channel);
            g.Scene.Attach(clipped, item);

            g.Click(80, 35);
            Assert.IsFalse(isSelected.Value, "The press outside Front's clip is background.");

            g.Drag(90, 25, 72, 45);
            Assert.IsTrue(isSelected.Value);
        }

        [TestMethod]
        public void AChildOverflowingAnItem_IsHitForTheItem_ButIsNotPartOfItsBox()
        {
            using var g = new Geometry();
            g.Scene.AddChild(g.Scene.Front, 30, 30, 20, 20);

            g.Click(78, 78);
            Assert.IsTrue(g.Front.Value, "The press on the overflowing child bubbles to Front.");

            g.Scene.Frame();
            Assert.AreEqual(new RectangleF(30, 30, 40, 40), g.Bounds.Value.Value);

            g.Front.Channel.Value = false;
            g.Drag(25, 25, 72, 72);
            Assert.IsTrue(g.Front.Value, "The marquee contains Front's box, though not its child.");
        }

        /// <summary>
        /// A rotated item is hit exactly as drawn, but measured as the axis-aligned box around it.
        /// </summary>
        [TestMethod]
        public void ARotatedItem_IsHitAsDrawn_ButMeasuredAsTheBoxAroundIt()
        {
            using var g = new Geometry();
            g.Scene.Front.SetTransformation(Matrix.RotationZ(MathUtil.PiOverFour));
            g.Front.Channel.Value = true;

            g.Scene.Frame();
            var side = 40 * MathF.Sqrt(2);
            var bounds = g.Bounds.Value.Value;
            Assert.AreEqual(30 - side / 2, bounds.X, 1e-3f);
            Assert.AreEqual(30, bounds.Y, 1e-3f);
            Assert.AreEqual(side, bounds.Width, 1e-3f);
            Assert.AreEqual(side, bounds.Height, 1e-3f);

            g.Click(5, 35);
            Assert.IsFalse(g.Front.Value, "(5, 35) is inside the bounds but outside the turned box, so it is background.");
        }

        // Task 17: what a patched item includes.

        [TestMethod]
        [DataRow(true, DisplayName = "Movable")]
        [DataRow(false, DisplayName = "Not movable")]
        public void IncludeBounds_MovableTrue_StartsGroupDrag_WhileMovableFalse_KeepsMarqueeFallbackAndFiresNoBracket(bool movable)
        {
            using var g = new Geometry();
            using var log = new ChannelLog();
            using var back = new Recorder<bool>(true);
            g.Provider.SetOnManipulationStart(log.Bang("start"));
            g.Scene.Attach(
                g.Scene.Back,
                PatchedItem(
                    back.Channel,
                    n =>
                    {
                        if (n.TryGetItemBounds(out var b))
                            n.IncludeBounds(b, movable);
                    }
                )
            );
            g.Scene.Frame();
            Assert.AreEqual(new RectangleF(10, 10, 40, 40), g.Bounds.Value.Value);

            g.Drag(20, 20, 45, 15);

            Assert.AreEqual(!movable, g.Marquee.Values.Any(v => v.HasValue), "A drag inside the bounds draws a marquee.");
            Assert.AreEqual(movable, log.Entries.Contains("start"), "A drag inside the bounds moves the group.");
        }

        [TestMethod]
        [DataRow(float.NaN, 10f, DisplayName = "NaN")]
        [DataRow(float.PositiveInfinity, 10f, DisplayName = "Infinity")]
        [DataRow(0f, -1f, DisplayName = "Negative width")]
        public void IncludeBounds_InvalidRect_IsIgnored_AndDoesNotMarkMovable(float x, float width)
        {
            using var g = new Geometry();
            using var back = new Recorder<bool>(true);
            var alsoValid = false;
            g.Scene.Attach(
                g.Scene.Back,
                PatchedItem(
                    back.Channel,
                    n =>
                    {
                        n.IncludeBounds(new RectangleF(x, 10, width, 10), movable: true);
                        if (alsoValid && n.TryGetItemBounds(out var b))
                            n.IncludeBounds(b, movable: false);
                    }
                )
            );

            g.Scene.Frame();
            Assert.IsFalse(g.Bounds.Value.HasValue, "Only invalid bounds: none.");

            alsoValid = true;
            g.Scene.Frame();
            Assert.AreEqual(new RectangleF(10, 10, 40, 40), g.Bounds.Value.Value, "Only the valid bounds count.");

            g.Drag(20, 20, 45, 15);
            Assert.IsTrue(g.Marquee.Values.Any(v => v.HasValue), "The invalid bounds said movable, which doesn't count either.");
        }

        [TestMethod]
        public void IncludeBounds_InvalidRect_WarnsOncePerProvider_UntilAPassWithoutInvalidBounds()
        {
            using var g = new Geometry();
            using var back = new Recorder<bool>(true);
            var invalid = true;
            g.Front.Channel.Value = true;
            g.Scene.Attach(
                g.Scene.Back,
                PatchedItem(
                    back.Channel,
                    n =>
                    {
                        if (invalid)
                            n.IncludeBounds(new RectangleF(float.NaN, 0, 1, 1));
                    }
                )
            );

            g.Scene.Frame();
            g.Scene.Frame();
            g.Scene.Frame();
            Assert.AreEqual(1, g.Provider.InvalidBoundsWarnings, "Front includes valid bounds in the same passes, which don't re-arm it.");
            Assert.AreEqual(new RectangleF(30, 30, 40, 40), g.Bounds.Value.Value);

            invalid = false;
            g.Scene.Frame();
            Assert.AreEqual(1, g.Provider.InvalidBoundsWarnings);

            invalid = true;
            g.Scene.Frame();
            g.Scene.Frame();
            Assert.AreEqual(2, g.Provider.InvalidBoundsWarnings, "A pass without invalid bounds re-armed it.");
        }

        /// <summary>
        /// A marker on a 0 × 0 node at (20, 20), turned by 90° about its top-left corner, includes its local (0, 0)–(10, 5):
        /// (15, 20)–(20, 30) in the provider's space. Framing the content's (20, 20) moves everything by (30, 30).
        /// </summary>
        [TestMethod]
        public void TryGetItemBounds_CustomLocalRect_MapsFromZeroSizedRotatedNode_AndFollowsPendingCanvasView()
        {
            using var scene = new BehaviorScene();
            using var view = new Recorder<Matrix>(Matrix.Identity);
            using var bounds = new Recorder<Optional<RectangleF>>(default);
            using var selected = new Recorder<bool>(true);
            var canvas = new CanvasProvider(null!);
            var provider = new SelectionProvider(null!);
            canvas.SetView(view.Channel);
            provider.SetSelectionBounds(bounds.Channel);
            var content = scene.AddChild(scene.Root, 0, 0, 100, 100);
            var marker = scene.AddChild(content, 20, 20, 0, 0);
            marker.SetTransformation(Matrix.RotationZ(MathUtil.PiOverTwo));
            scene.Attach(scene.Root, canvas, provider);
            scene.Attach(
                marker,
                PatchedItem(
                    selected.Channel,
                    n =>
                    {
                        if (n.TryGetItemBounds(new RectangleF(0, 0, 10, 5), out var b))
                            n.IncludeBounds(b, movable: false);
                    }
                )
            );

            scene.Frame();
            AssertClose(new RectangleF(15, 20, 5, 10), bounds.Value.Value, "Measured.");

            canvas.Frame(new Vector2(20, 20), 1f);
            scene.Frame();
            AssertClose(new RectangleF(45, 50, 5, 10), bounds.Value.Value, "Before the patch applies the view.");
            var written = bounds.Values.Count;

            content.SetTransformation(view.Value);
            scene.Frame();
            AssertClose(new RectangleF(45, 50, 5, 10), bounds.Value.Value, "After the patch applied it.");
            Assert.AreEqual(written, bounds.Values.Count, "The bounds don't jump when the view is shown.");
        }

        /// <summary>
        /// Back (10–50) with an area grown by 5: the box and a local rectangle are still mapped as they were, while the area is
        /// 5–55 (task 18b D2).
        /// </summary>
        [TestMethod]
        public void TryGetItemBounds_IgnoresTheAreaTest_TryGetItemAreaUsesIt()
        {
            using var g = new Geometry();
            using var back = new Recorder<bool>(true);
            RectangleF? box = null, local = null, area = null;
            g.Scene.Back.SetAreaTest(new RectShape(Inflate: 5));
            g.Scene.Attach(
                g.Scene.Back,
                PatchedItem(
                    back.Channel,
                    n =>
                    {
                        box = n.TryGetItemBounds(out var b) ? b : null;
                        local = n.TryGetItemBounds(new RectangleF(0, 0, 10, 10), out var l) ? l : null;
                        area = n.TryGetItemArea(out var a) ? a : null;
                    }
                )
            );

            g.Scene.Frame();

            Assert.AreEqual(new RectangleF(10, 10, 40, 40), box);
            Assert.AreEqual(new RectangleF(10, 10, 10, 10), local);
            Assert.AreEqual(new RectangleF(5, 5, 50, 50), area);
        }

        /// <summary>
        /// A patched item: offers <paramref name="isSelected"/> and, while it is selected, lets <paramref name="include"/>
        /// include bounds.
        /// </summary>
        private static Probe PatchedItem(IChannel<bool> isSelected, Action<SelectionNotification> include) =>
            new(
                (_, n) =>
                {
                    if (n is SelectionNotification { Action: SelectionAction.CollectItems } items)
                        items.Offer(isSelected);
                    else if (n is SelectionNotification { Action: SelectionAction.CollectBounds } query && isSelected.Value)
                        include(query);
                    return false;
                }
            );

        private static void AssertClose(RectangleF expected, RectangleF actual, string message)
        {
            Assert.AreEqual(expected.X, actual.X, 1e-3f, message);
            Assert.AreEqual(expected.Y, actual.Y, 1e-3f, message);
            Assert.AreEqual(expected.Width, actual.Width, 1e-3f, message);
            Assert.AreEqual(expected.Height, actual.Height, 1e-3f, message);
        }
    }
}
