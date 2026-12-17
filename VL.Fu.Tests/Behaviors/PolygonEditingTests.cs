using Stride.Core.Mathematics;
using VL.Core;
using VL.Fu.Behaviors;
using VL.Fu.Core.Interaction;
using VL.Lib.IO;
using VL.Lib.IO.Notifications;
using VL.Lib.Reactive;

namespace VL.Fu.Tests.Behaviors
{
    /// <summary>
    /// A polygon edited inside one selectable, movable item, with generic Fu parts only (task 21, V1 and R2): the hierarchy from the
    /// LidarKit requirement, under a rig that is zoomed, rotated by 30° and moved.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The polygon is (4, 4), (20, 4), (4, 20), closed, in rig space. Outer is its box, (4, 4) 16 × 16, with an <see cref="EmptyShape"/>.
    /// Inner is 0 × 0 at −(4, 4) in Outer, so its space is the rig's. Edge is 0 × 0 in Inner with a <see cref="PolylineHitTest"/>
    /// of 6 DIP and a Ctrl <see cref="ClickableBehavior"/>. Handles are later siblings of Edge, 6 DIP squares on the vertices,
    /// each with a <see cref="DraggableBehavior"/> and an Alt <see cref="ClickableBehavior"/>.
    /// </para>
    /// <para>
    /// The provider is on Root. Behind covers Root under the rig and only watches, and Other at (85, 85) is a second item.
    /// (12, 4) is the middle of the top edge, and (19, 19) is in the box, 9.9 units from the contour.
    /// </para>
    /// </remarks>
    [TestClass]
    public sealed class PolygonEditingTests
    {
        private static readonly Vector2 EdgeMiddle = new(12, 4);
        private static readonly Vector2 EmptyCorner = new(19, 19);
        private static readonly Vector2 Delta = new(8, 6);

        private sealed class Rig : IDisposable
        {
            public static readonly Vector2[] Points = { new(4, 4), new(20, 4), new(4, 20) };

            public Rig(float zoom)
            {
                HandleHalfSize = 3 / zoom;

                var top = Scene.AddChildren(
                    Scene.Root,
                    new RectangleF(0, 0, 100, 100),
                    new RectangleF(85, 85, 10, 10),
                    new RectangleF(0, 0, 0, 0)
                );
                Behind = top[0];
                RigNode = top[2];
                RigNode.SetTransformation(
                    Matrix.Scaling(zoom) * Matrix.RotationZ(MathUtil.DegreesToRadians(30)) * Matrix.Translation(40, 10, 0)
                );
                Outer = Scene.AddChild(RigNode, 4, 4, 16, 16);
                Inner = Scene.AddChild(Outer, -4, -4, 0, 0);
                var nodes = Scene.AddChildren(Inner, new RectangleF(0, 0, 0, 0), HandleBox(0), HandleBox(1), HandleBox(2));
                Edge = nodes[0];

                Provider.SetSelectionBounds(Bounds);
                Provider.SetMarqueeRect(Log.Watch<Optional<RectangleF>>("Marquee", default, m => m.HasValue ? "set" : "none"));
                Provider.SetIsManipulating(Log.Watch("Manipulating", false));
                Provider.SetOnManipulationStart(Log.Bang("ManipulationStart"));
                Provider.SetOnManipulationEnd(Log.Bang("ManipulationEnd"));
                Provider.SetOnManipulationCancel(Log.Bang("ManipulationCancel"));
                Provider.SetOnSelectionReplace(
                    Log.Watch<IReadOnlyList<IChannel<bool>>>(
                        "Replace",
                        Array.Empty<IChannel<bool>>(),
                        kept => string.Join("+", kept.Select(c => ReferenceEquals(c, Selected) ? "Outer" : "?"))
                    )
                );
                Scene.Attach(Scene.Root, Provider);

                Scene.Attach(Behind, BehindProbe);

                var other = new SelectableBehavior(null!);
                other.SetIsSelected(OtherSelected);
                Scene.Attach(top[1], other);

                var item = new SelectableBehavior(null!);
                item.SetIsSelected(Selected);
                var move = new MovableBehavior(null!);
                move.SetPosition(Position);
                move.SetIsMoving(Log.Watch("Moving", false));
                move.SetOnMoveStart(Log.Bang("MoveStart"));
                move.SetOnMoveEnd(Log.Bang("MoveEnd"));
                Scene.Attach(Outer, item, move);
                Outer.SetHitTest(new EmptyShape());

                Edge.SetHitTest(new PolylineHitTest(Points, Closed: true, Tolerance: 6 / zoom));
                EdgeClick.SetModifiers(Keys.Control);
                EdgeClick.SetIsPressed(Log.Watch("EdgePressed", false));
                EdgeClick.SetOnClickPosition(Log.Watch("EdgePosition", Vector2.Zero, ChannelLog.Format));
                EdgeClick.SetOnClick(Log.Bang("EdgeClick"));
                Scene.Attach(Edge, EdgeClick);

                for (var i = 0; i < Points.Length; i++)
                    AttachHandle(nodes[i + 1], $"H{i}");
            }

            public BehaviorScene Scene { get; } = new();
            public ChannelLog Log { get; } = new();
            public SelectionProvider Provider { get; } = new(null!);
            public ClickableBehavior EdgeClick { get; } = new(null!);
            public Probe BehindProbe { get; } = new((_, _) => false);

            public BehaviorScene.Node Behind { get; }
            public BehaviorScene.Node RigNode { get; }
            public BehaviorScene.Node Outer { get; }
            public BehaviorScene.Node Inner { get; }
            public BehaviorScene.Node Edge { get; }

            public float HandleHalfSize { get; }

            public IChannel<bool> Selected => _selected ??= Log.Watch("Selected", false);
            public IChannel<bool> OtherSelected => _otherSelected ??= Log.Watch("OtherSelected", false);
            public IChannel<Vector2> Position => _position ??= Log.Watch("Position", new Vector2(4, 4), ChannelLog.Format);
            public IChannel<Optional<RectangleF>> Bounds => _bounds ??= Log.Watch<Optional<RectangleF>>("Bounds", default, _ => "");

            private IChannel<bool>? _selected;
            private IChannel<bool>? _otherSelected;
            private IChannel<Vector2>? _position;
            private IChannel<Optional<RectangleF>>? _bounds;

            /// <summary>
            /// The box of the handle on vertex <paramref name="vertex"/>, in Inner's space, which is the rig's.
            /// </summary>
            public RectangleF HandleBox(int vertex) =>
                new(
                    Points[vertex].X - HandleHalfSize,
                    Points[vertex].Y - HandleHalfSize,
                    2 * HandleHalfSize,
                    2 * HandleHalfSize
                );

            /// <summary>
            /// Gives <paramref name="node"/> a handle's behaviors, which log as "<paramref name="name"/>Offset",
            /// "<paramref name="name"/>Click" and so on.
            /// </summary>
            public void AttachHandle(BehaviorScene.Node node, string name)
            {
                var drag = new DraggableBehavior(null!);
                drag.SetOffset(Log.Watch($"{name}Offset", Vector2.Zero, ChannelLog.Format));
                drag.SetIsDragging(Log.Watch($"{name}Dragging", false));
                drag.SetOnDragStart(Log.Bang($"{name}DragStart"));
                drag.SetOnDragEnd(Log.Bang($"{name}DragEnd"));
                drag.SetOnDragCancel(Log.Bang($"{name}DragCancel"));
                var click = new ClickableBehavior(null!);
                click.SetModifiers(Keys.Alt);
                click.SetOnClickPosition(Log.Watch($"{name}Position", Vector2.Zero, ChannelLog.Format));
                click.SetOnClick(Log.Bang($"{name}Click"));
                Scene.Attach(node, drag, click);
            }

            public Vector2 ToWindow(Vector2 inRig) => BehaviorScene.ToWindow(RigNode, inRig);

            public void Down(Vector2 inRig, Keys modifiers = Keys.None) => DownAt(ToWindow(inRig), modifiers);

            public void Move(Vector2 inRig, Keys modifiers = Keys.None) => MoveAt(ToWindow(inRig), modifiers);

            public void Up(Vector2 inRig, Keys modifiers = Keys.None) => UpAt(ToWindow(inRig), modifiers);

            public void Click(Vector2 inRig, Keys modifiers = Keys.None)
            {
                Down(inRig, modifiers);
                Up(inRig, modifiers);
            }

            /// <summary>
            /// A press at <paramref name="from"/>, a move halfway, below the threshold at zoom 1, then to <paramref name="to"/>
            /// and the release there, all in rig space.
            /// </summary>
            public void Drag(Vector2 from, Vector2 to, Keys modifiers = Keys.None) =>
                DragAt(ToWindow(from), ToWindow(to), modifiers);

            public void DragAt(Vector2 from, Vector2 to, Keys modifiers = Keys.None)
            {
                DownAt(from, modifiers);
                MoveAt((from + to) / 2, modifiers);
                MoveAt(to, modifiers);
                UpAt(to, modifiers);
            }

            /// <summary>
            /// Every log entry from <paramref name="mark"/> on whose channel name is one of <paramref name="names"/>.
            /// </summary>
            public string[] Entries(int mark, params string[] names) =>
                Log.Entries.Skip(mark).Where(e => names.Contains(e.Split(' ')[0])).ToArray();

            /// <summary>
            /// The value of the last entry of channel <paramref name="name"/>, or null when it wasn't written.
            /// </summary>
            public string? Last(string name) =>
                Log.Entries.LastOrDefault(e => e.StartsWith(name + " "))?.Substring(name.Length + 1);

            public int Mark => Log.Entries.Count;

            public void Dispose()
            {
                Scene.Dispose();
                Log.Dispose();
            }

            private void DownAt(Vector2 w, Keys modifiers) => Scene.Down(w.X, w.Y, modifiers: modifiers);

            private void MoveAt(Vector2 w, Keys modifiers) => Scene.Move(w.X, w.Y, modifiers);

            private void UpAt(Vector2 w, Keys modifiers) => Scene.Up(w.X, w.Y, modifiers: modifiers);
        }

        private static readonly string[] SelectionAndMove =
        {
            "Selected",
            "OtherSelected",
            "Position",
            "Moving",
            "MoveStart",
            "MoveEnd",
            "Manipulating",
            "ManipulationStart",
            "ManipulationEnd",
            "ManipulationCancel",
            "Replace",
        };

        private static readonly string[] EdgeOutputs = { "EdgePressed", "EdgePosition", "EdgeClick" };

        private static string[] HandleOutputs(string name) =>
            new[] { "Offset", "Dragging", "DragStart", "DragEnd", "DragCancel", "Position", "Click" }
                .Select(o => name + o)
                .ToArray();

        // V1: the hierarchy works with today's API.

        /// <summary>
        /// The press bubbles from Edge to Outer, which is selected at the press by a Replace; the drag is a group move of the one
        /// selected item, so the provider brackets it and Outer's own move signals stay quiet.
        /// </summary>
        [TestMethod]
        [DataRow(1f)]
        [DataRow(2.5f)]
        public void PlainPressOnEdge_SelectsOuter_AndDragMovesIt_WithTheBracketSignals(float zoom)
        {
            using var r = new Rig(zoom);

            r.Drag(EdgeMiddle, EdgeMiddle + Delta);

            var entries = r.Entries(0, SelectionAndMove);
            CollectionAssert.AreEqual(
                new[] { "Selected True", "Replace Outer", "Manipulating True", "ManipulationStart", "Manipulating False", "ManipulationEnd" },
                entries.Where(e => !e.StartsWith("Position")).ToArray(),
                string.Join(" | ", entries)
            );
            var start = Array.IndexOf(entries, "ManipulationStart");
            var end = Array.IndexOf(entries, "Manipulating False");
            Assert.IsTrue(entries.Skip(start).Take(end - start).Any(e => e.StartsWith("Position")), "Positions within the bracket.");
            Assert.AreEqual("12,10", r.Last("Position"), "The delta in the rig's space.");
            Assert.AreEqual(0, r.Entries(0, EdgeOutputs).Length);
        }

        [TestMethod]
        [DataRow(1f)]
        [DataRow(2.5f)]
        public void PlainPressOnEdge_DoesNotClaim_TheEdgeNeverHoldsThePointer(float zoom)
        {
            using var r = new Rig(zoom);

            r.Down(EdgeMiddle);
            r.Move(EdgeMiddle + Delta / 2);
            r.Move(EdgeMiddle + Delta);

            var claim = r.Scene.Claims.ClaimOf(PointerIds.Mouse);
            Assert.IsNotNull(claim);
            Assert.AreSame(r.Outer, claim.Node);
            Assert.IsFalse(claim.HasMember(r.EdgeClick));
            r.Up(EdgeMiddle + Delta);
        }

        [TestMethod]
        [DataRow(1f)]
        [DataRow(2.5f)]
        public void UnselectedPolygon_PressInTheEmptyBox_PassesThroughToTheBackground(float zoom)
        {
            using var r = new Rig(zoom);

            r.Click(EmptyCorner);
            Assert.AreEqual(1, r.BehindProbe.Received.OfType<MouseDownNotification>().Count(), "Behind got the press.");

            r.Drag(EmptyCorner, EmptyCorner + Delta);
            Assert.IsTrue(r.Log.Entries.Contains("Marquee set"), "The provider drew a marquee from the background.");
            Assert.AreEqual(0, r.Entries(0, SelectionAndMove).Length);
        }

        [TestMethod]
        [DataRow(1f)]
        [DataRow(2.5f)]
        public void SelectedPolygon_DragInACornerOffTheContour_MovesTheSelection(float zoom)
        {
            using var r = new Rig(zoom);
            r.Selected.Value = true;
            r.Scene.Frame();
            var mark = r.Mark;

            r.Drag(EmptyCorner, EmptyCorner + Delta);

            Assert.AreEqual("12,10", r.Last("Position"));
            CollectionAssert.Contains(r.Entries(mark, SelectionAndMove), "ManipulationEnd");
            Assert.IsFalse(r.Log.Entries.Contains("Marquee set"));
            Assert.IsFalse(r.Log.Entries.Contains("Selected False"));
        }

        /// <summary>
        /// The marquee holds Outer's rotated box with a margin of 2, and the selection bounds are that box, not the contour.
        /// </summary>
        [TestMethod]
        [DataRow(1f)]
        [DataRow(2.5f)]
        public void MarqueeAroundOuterLayout_SelectsIt_SelectionBoundsIsOuterLayout(float zoom)
        {
            using var r = new Rig(zoom);
            var corners = new[] { new Vector2(0, 0), new Vector2(16, 0), new Vector2(0, 16), new Vector2(16, 16) }
                .Select(c => BehaviorScene.ToWindow(r.Outer, c))
                .ToArray();
            var min = new Vector2(corners.Min(c => c.X), corners.Min(c => c.Y));
            var max = new Vector2(corners.Max(c => c.X), corners.Max(c => c.Y));

            r.DragAt(min - new Vector2(2, 2), max + new Vector2(2, 2));
            r.Scene.Frame();

            Assert.AreEqual("True", r.Last("Selected"));
            Assert.AreEqual("False", r.Last("OtherSelected") ?? "False");
            var bounds = r.Bounds.Value.Value;
            Assert.AreEqual(min.X, bounds.Left, 1e-3f);
            Assert.AreEqual(min.Y, bounds.Top, 1e-3f);
            Assert.AreEqual(max.X, bounds.Right, 1e-3f);
            Assert.AreEqual(max.Y, bounds.Bottom, 1e-3f);
        }

        /// <summary>
        /// Outer's <see cref="MovableBehavior"/> asks for the pointer too, but the handle is deeper and wins, so no group move starts.
        /// </summary>
        [TestMethod]
        [DataRow(1f)]
        [DataRow(2.5f)]
        public void VertexDrag_MovesOnlyTheHandle_OuterAndGroupUntouched(float zoom)
        {
            using var r = new Rig(zoom);

            r.Drag(Rig.Points[1], Rig.Points[1] + Delta);

            Assert.AreEqual("8,6", r.Last("H1Offset"));
            CollectionAssert.Contains(r.Log.Entries, "H1DragEnd");
            Assert.IsNull(r.Last("Position"));
            Assert.AreEqual(0, r.Entries(0, "Manipulating", "Moving").Length);
            Assert.AreEqual(0, r.Entries(0, HandleOutputs("H0").Concat(HandleOutputs("H2")).ToArray()).Length);
        }

        [TestMethod]
        [DataRow(1f)]
        [DataRow(2.5f)]
        public void VertexDrag_Escape_ReturnsTheOffsetToZero_ThenTheCancel(float zoom)
        {
            using var r = new Rig(zoom);
            r.Down(Rig.Points[1]);
            r.Move(Rig.Points[1] + Delta / 2);
            r.Move(Rig.Points[1] + Delta);
            var mark = r.Mark;

            r.Scene.Escape();
            r.Up(Rig.Points[1] + Delta);

            CollectionAssert.AreEqual(
                new[] { "H1Offset 0,0", "H1Dragging False", "H1DragCancel" },
                r.Entries(mark, HandleOutputs("H1"))
            );
            Assert.IsNull(r.Last("Position"));
        }

        /// <summary>
        /// The host re-fits the box mid-drag: Outer moves to the rig's origin and takes Inner and the handle with it.
        /// The offset stays the pointer's delta in Inner's space as it was at the press.
        /// </summary>
        [TestMethod]
        [DataRow(1f)]
        [DataRow(2.5f)]
        public void VertexDrag_BoxChangesMidDrag_OffsetStaysInThePressTimeSpace(float zoom)
        {
            using var r = new Rig(zoom);
            r.Down(Rig.Points[1]);
            r.Move(Rig.Points[1] + Delta / 2);
            Assert.AreEqual("True", r.Last("H1Dragging"), "The drag started before the box changed.");

            r.Scene.MoveTo(r.Outer, Vector2.Zero);
            r.Move(Rig.Points[1] + Delta);
            r.Up(Rig.Points[1] + Delta);

            Assert.AreEqual("8,6", r.Last("H1Offset"));
            CollectionAssert.Contains(r.Log.Entries, "H1DragEnd");
        }

        /// <summary>
        /// The press is up and right of vertex (20, 4), outside Outer's box but on the handle.
        /// </summary>
        [TestMethod]
        [DataRow(1f)]
        [DataRow(2.5f)]
        public void HandlePastTheBox_IsHit_WithoutAClippingAncestor(float zoom)
        {
            using var r = new Rig(zoom);
            var outside = Rig.Points[1] + new Vector2(2, -2) / zoom;

            r.Drag(outside, outside + Delta);

            Assert.AreEqual("8,6", r.Last("H1Offset"));
            Assert.IsNull(r.Last("Position"));
        }

        // R2: editing gestures stay apart from selection and dragging.

        [TestMethod]
        [DataRow(1f)]
        [DataRow(2.5f)]
        public void Editing_CtrlClickOnEdge_SelectedPolygon_NoToggleAtPressOrRelease_NoReplacePublished_PositionWritten(float zoom)
        {
            using var r = new Rig(zoom);
            r.Selected.Value = true;
            r.Scene.Frame();
            var mark = r.Mark;

            r.Down(EdgeMiddle, Keys.Control);
            Assert.AreEqual(0, r.Entries(mark, SelectionAndMove).Length, "At the press.");
            r.Up(EdgeMiddle, Keys.Control);

            Assert.AreEqual(0, r.Entries(mark, SelectionAndMove).Length, "At the release.");
            CollectionAssert.AreEqual(
                new[] { "EdgePosition 12,4", "EdgeClick" },
                r.Entries(mark, "EdgePosition", "EdgeClick")
            );
        }

        [TestMethod]
        [DataRow(1f)]
        [DataRow(2.5f)]
        public void Editing_CtrlClickOnEdge_UnselectedPolygon_NotSelectedAtThePress(float zoom)
        {
            using var r = new Rig(zoom);

            r.Down(EdgeMiddle, Keys.Control);
            Assert.IsNull(r.Last("Selected"), "At the press.");
            r.Up(EdgeMiddle, Keys.Control);

            Assert.IsNull(r.Last("Selected"));
            Assert.AreEqual("12,4", r.Last("EdgePosition"));
            CollectionAssert.Contains(r.Log.Entries, "EdgeClick");
        }

        [TestMethod]
        [DataRow(1f)]
        [DataRow(2.5f)]
        public void EditingDisabled_CtrlClickOnEdge_UnselectedPolygon_TogglesAtThePress(float zoom)
        {
            using var r = new Rig(zoom);
            r.EdgeClick.SetEnabled(false);

            r.Down(EdgeMiddle, Keys.Control);
            Assert.AreEqual("True", r.Last("Selected"), "At the press.");
            r.Up(EdgeMiddle, Keys.Control);

            Assert.AreEqual("True", r.Last("Selected"));
            Assert.AreEqual(0, r.Entries(0, EdgeOutputs).Length);
        }

        /// <summary>
        /// A plain click doesn't match the Ctrl filter, so it is Outer's: a click on a selected item replaces the selection.
        /// </summary>
        [TestMethod]
        [DataRow(1f)]
        [DataRow(2.5f)]
        public void Editing_PlainClickOnEdge_MultiSelection_CollapsesToOuter(float zoom)
        {
            using var r = new Rig(zoom);
            r.Selected.Value = true;
            r.OtherSelected.Value = true;
            r.Scene.Frame();
            var mark = r.Mark;

            r.Click(EdgeMiddle);

            Assert.AreEqual("False", r.Last("OtherSelected"));
            Assert.IsFalse(r.Entries(mark, "Selected").Any(), "Outer stayed selected.");
            CollectionAssert.AreEqual(new[] { "Replace Outer" }, r.Entries(mark, "Replace"));
            Assert.AreEqual(0, r.Entries(mark, EdgeOutputs).Length);
        }

        /// <summary>
        /// The position is the press in the handle's own space: its centre, half a handle from its top-left corner.
        /// </summary>
        [TestMethod]
        [DataRow(1f)]
        [DataRow(2.5f)]
        public void Editing_AltClickOnHandle_WritesThePosition_DoesNotDrag(float zoom)
        {
            using var r = new Rig(zoom);

            r.Click(Rig.Points[1], Keys.Alt);

            var centre = ChannelLog.Format(new Vector2(r.HandleHalfSize, r.HandleHalfSize));
            CollectionAssert.AreEqual(new[] { $"H1Position {centre}", "H1Click" }, r.Entries(0, HandleOutputs("H1")));
            Assert.AreEqual(0, r.Entries(0, SelectionAndMove).Length);
        }

        [TestMethod]
        [DataRow(1f)]
        [DataRow(2.5f)]
        public void Editing_AltDragOnHandle_DragsTheHandle_NoClick(float zoom)
        {
            using var r = new Rig(zoom);

            r.Drag(Rig.Points[1], Rig.Points[1] + Delta, Keys.Alt);

            Assert.AreEqual("8,6", r.Last("H1Offset"));
            CollectionAssert.Contains(r.Log.Entries, "H1DragEnd");
            Assert.AreEqual(0, r.Entries(0, "H1Position", "H1Click").Length);
            Assert.AreEqual(0, r.Entries(0, SelectionAndMove).Length);
        }

        /// <summary>
        /// Vertex (4, 4) is on the contour and on handle 0. The handle is a later sibling, so it is hit, and Edge isn't on the path.
        /// </summary>
        [TestMethod]
        [DataRow(1f)]
        [DataRow(2.5f)]
        public void HandleOverEdge_HandleWins(float zoom)
        {
            using var r = new Rig(zoom);

            r.Click(Rig.Points[0], Keys.Control);
            r.Click(Rig.Points[0], Keys.Alt);

            Assert.AreEqual(0, r.Entries(0, EdgeOutputs).Length);
            CollectionAssert.Contains(r.Log.Entries, "H0Click");
        }

        // Acceptance checks from the Q&A.

        [TestMethod]
        [DataRow(1f)]
        [DataRow(2.5f)]
        public void EditingEnabledMidGesture_ThatGestureDoesNotClick_TheNextOneDoes(float zoom)
        {
            using var r = new Rig(zoom);
            r.EdgeClick.SetEnabled(false);

            r.Down(EdgeMiddle, Keys.Control);
            Assert.AreEqual("True", r.Last("Selected"), "The disabled edit let Outer toggle at the press.");
            r.EdgeClick.SetEnabled(true);
            r.Up(EdgeMiddle, Keys.Control);
            Assert.AreEqual(0, r.Entries(0, EdgeOutputs).Length, "The gesture that started disabled.");

            var mark = r.Mark;
            r.Click(EdgeMiddle, Keys.Control);

            CollectionAssert.AreEqual(new[] { "EdgePosition 12,4", "EdgeClick" }, r.Entries(mark, "EdgePosition", "EdgeClick"));
            Assert.AreEqual(0, r.Entries(mark, SelectionAndMove).Length);
        }

        /// <summary>
        /// Ctrl+drag on Edge passes the threshold, returns to the press and releases there: it was a slip, which does nothing (Q6).
        /// </summary>
        [TestMethod]
        [DataRow(1f)]
        [DataRow(2.5f)]
        public void CtrlDragOnEdge_DoesNothing_ThePressClears_AndTheNextPlainClickWorks(float zoom)
        {
            using var r = new Rig(zoom);

            r.Down(EdgeMiddle, Keys.Control);
            r.Move(EdgeMiddle + Delta, Keys.Control);
            r.Move(EdgeMiddle, Keys.Control);
            r.Up(EdgeMiddle, Keys.Control);

            CollectionAssert.AreEqual(new[] { "EdgePressed True", "EdgePressed False" }, r.Entries(0, EdgeOutputs));
            Assert.AreEqual(0, r.Entries(0, SelectionAndMove).Length);
            Assert.IsFalse(r.Log.Entries.Contains("Marquee set"));

            r.Click(EdgeMiddle);
            Assert.AreEqual("True", r.Last("Selected"));
        }

        /// <summary>
        /// The host rebuilds Inner's children during an Alt press on handle 1 and puts a new node, N, at its index.
        /// </summary>
        [TestMethod]
        [DataRow(1f)]
        [DataRow(2.5f)]
        public void HandleReplacedDuringAPress_NeitherClicks_ANewGestureDoes(float zoom)
        {
            using var r = new Rig(zoom);
            r.Down(Rig.Points[1], Keys.Alt);

            var replacement = r.Scene.ReplaceChild(r.Inner, 2, r.HandleBox(1));
            r.AttachHandle(replacement, "N");
            r.Scene.Frame();
            r.Up(Rig.Points[1], Keys.Alt);

            Assert.AreEqual(0, r.Entries(0, HandleOutputs("H1").Concat(HandleOutputs("N")).ToArray()).Length);

            r.Click(Rig.Points[1], Keys.Alt);
            CollectionAssert.Contains(r.Log.Entries, "NClick");
        }

        [TestMethod]
        [DataRow(1f)]
        [DataRow(2.5f)]
        public void HandleReplacedDuringADrag_TheOriginalIsCancelled_TheReplacementGetsNothing_ANewDragWorks(float zoom)
        {
            using var r = new Rig(zoom);
            r.Down(Rig.Points[1]);
            r.Move(Rig.Points[1] + Delta / 2);
            r.Move(Rig.Points[1] + Delta);
            Assert.AreEqual("True", r.Last("H1Dragging"));
            var mark = r.Mark;

            var replacement = r.Scene.ReplaceChild(r.Inner, 2, r.HandleBox(1));
            r.AttachHandle(replacement, "N");
            r.Scene.Frame();
            r.Up(Rig.Points[1] + Delta);

            CollectionAssert.AreEqual(
                new[] { "H1Offset 0,0", "H1Dragging False", "H1DragCancel" },
                r.Entries(mark, HandleOutputs("H1"))
            );
            Assert.AreEqual(0, r.Entries(mark, HandleOutputs("N")).Length);

            r.Drag(Rig.Points[1], Rig.Points[1] + Delta);
            Assert.AreEqual("8,6", r.Last("NOffset"));
            CollectionAssert.Contains(r.Log.Entries, "NDragEnd");
        }
    }
}
