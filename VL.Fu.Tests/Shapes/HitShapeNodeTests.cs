using Stride.Core.Mathematics;
using VL.Core;
using VL.Fu.Core.Interaction;
using VL.Fu.Shapes;

namespace VL.Fu.Tests.Shapes
{
    [TestClass]
    public sealed class HitShapeNodeTests
    {
        [TestMethod]
        public void Outputs_FromConstruction_AreTheDefaultShapes()
        {
            Assert.IsInstanceOfType<EmptyShape>(new EmptyShapeNode(null!).Output);
            Assert.AreEqual(new RectShape(), new RectShapeNode(null!).Output);
            Assert.AreEqual(new OutlineShape(Thickness: 1), new OutlineShapeNode(null!).Output);
        }

        [TestMethod]
        public void RectShape_UnchangedPins_KeepTheOutput_AChangedPinReplacesIt()
        {
            var node = new RectShapeNode(null!);
            node.SetRectShape(new RectangleF(0, 0, 10, 10), 2);
            var output = node.Output;

            node.SetRectShape(new RectangleF(0, 0, 10, 10), 2);
            Assert.AreSame(output, node.Output);

            node.SetRectShape(new RectangleF(0, 0, 10, 10), 3);
            Assert.AreEqual(new RectShape(new RectangleF(0, 0, 10, 10), 3), node.Output);
        }

        [TestMethod]
        public void OutlineShape_UnchangedPins_KeepTheOutput_AChangedPinReplacesIt()
        {
            var node = new OutlineShapeNode(null!);
            node.SetOutlineShape(default, 4);
            var output = node.Output;

            node.SetOutlineShape(default, 4);
            Assert.AreSame(output, node.Output);

            node.SetOutlineShape(new RectangleF(-2, -2, 14, 14), 4);
            Assert.AreEqual(new OutlineShape(new RectangleF(-2, -2, 14, 14), 4), node.Output);
        }

        [TestMethod]
        [DataRow(float.NaN, 10f, 0f, DisplayName = "Area NaN")]
        [DataRow(0f, float.PositiveInfinity, 0f, DisplayName = "Area infinite")]
        [DataRow(0f, -1f, 0f, DisplayName = "Area negative size")]
        [DataRow(0f, 10f, float.NaN, DisplayName = "Inflate NaN")]
        [DataRow(0f, 10f, float.NegativeInfinity, DisplayName = "Inflate infinite")]
        public void RectShape_InvalidPin_GivesNoOutput_UntilItIsValid(float x, float width, float inflate)
        {
            var node = new RectShapeNode(null!);

            node.SetRectShape(new RectangleF(x, 0, width, 10), inflate);
            Assert.IsNull(node.Output);

            node.SetRectShape(new RectangleF(0, 0, 10, 10), 0);
            Assert.AreEqual(new RectShape(new RectangleF(0, 0, 10, 10), 0), node.Output);
        }

        [TestMethod]
        [DataRow(float.NaN, 10f, 1f, DisplayName = "Area NaN")]
        [DataRow(0f, -1f, 1f, DisplayName = "Area negative size")]
        [DataRow(0f, 10f, float.NaN, DisplayName = "Thickness NaN")]
        [DataRow(0f, 10f, float.PositiveInfinity, DisplayName = "Thickness infinite")]
        [DataRow(0f, 10f, -1f, DisplayName = "Thickness negative")]
        public void OutlineShape_InvalidPin_GivesNoOutput_UntilItIsValid(float x, float width, float thickness)
        {
            var node = new OutlineShapeNode(null!);

            node.SetOutlineShape(new RectangleF(x, 0, width, 10), thickness);
            Assert.IsNull(node.Output);

            node.SetOutlineShape(default, 2);
            Assert.AreEqual(new OutlineShape(Thickness: 2), node.Output);
        }

        [TestMethod]
        public void OutlineShape_ZeroThickness_IsValid()
        {
            var node = new OutlineShapeNode(null!);

            node.SetOutlineShape(default, 0);

            Assert.AreEqual(new OutlineShape(Thickness: 0), node.Output);
        }

        private static readonly Vector2[] Segment = { new(0, 0), new(10, 0) };

        [TestMethod]
        public void PolylineNode_KeepsItsOutput_ForAnEqualSequenceInANewList()
        {
            var node = new PolylineHitTestNode(null!);
            node.SetPolylineHitTest(Segment, false, 2);
            var output = node.Output;

            node.SetPolylineHitTest(Segment.ToList(), false, 2);

            Assert.AreSame(output, node.Output);
        }

        [TestMethod]
        public void PolylineNode_NewOutput_WhenAPointClosedOrToleranceChanges()
        {
            var node = new PolylineHitTestNode(null!);
            node.SetPolylineHitTest(Segment, false, 2);
            var first = node.Output;

            node.SetPolylineHitTest(Segment, true, 2);
            var closed = node.Output;
            node.SetPolylineHitTest(Segment, true, 3);
            var wider = node.Output;

            Assert.AreNotSame(first, closed);
            Assert.AreNotSame(closed, wider);
            Assert.IsFalse(wider!.HitTest(default, new Vector2(5, 3.5f)));
            Assert.IsTrue(wider.HitTest(default, new Vector2(5, 3)));
        }

        /// <summary>
        /// The host edits one point of the list it passed and calls again: the node compares with its own copy,
        /// so it gives a new output, and the output it gave before keeps the old points.
        /// </summary>
        [TestMethod]
        public void PolylineNode_PointEditedInTheSameList_GivesANewOutput_ThePreviousOneKeepsItsPoints()
        {
            var node = new PolylineHitTestNode(null!);
            var points = new List<Vector2> { new(0, 0), new(10, 0) };
            node.SetPolylineHitTest(points, false, 1);
            var before = node.Output!;

            points[1] = new Vector2(0, 10);
            node.SetPolylineHitTest(points, false, 1);
            var after = node.Output!;

            Assert.AreNotSame(before, after);
            Assert.IsTrue(before.HitTest(default, new Vector2(8, 0)));
            Assert.IsFalse(before.HitTest(default, new Vector2(0, 8)));
            Assert.IsTrue(after.HitTest(default, new Vector2(0, 8)));
            Assert.IsFalse(after.HitTest(default, new Vector2(8, 0)));

            node.SetPolylineHitTest(points, false, 1);
            Assert.AreSame(after, node.Output, "An unchanged call keeps the output.");
        }

        [TestMethod]
        [DataRow(float.NaN, 0f, 1f, DisplayName = "Point NaN")]
        [DataRow(0f, float.PositiveInfinity, 1f, DisplayName = "Point infinite")]
        [DataRow(0f, 0f, -1f, DisplayName = "Tolerance negative")]
        [DataRow(0f, 0f, float.NaN, DisplayName = "Tolerance NaN")]
        public void PolylineNode_NonFinitePointOrNegativeTolerance_WarnsAndOutputsNull(float x, float y, float tolerance)
        {
            var node = new PolylineHitTestNode(null!);

            node.SetPolylineHitTest(new[] { new Vector2(0, 0), new Vector2(x, y) }, false, tolerance);
            Assert.IsNull(node.Output);

            node.SetPolylineHitTest(Segment, false, 1);
            Assert.IsNotNull(node.Output);
        }

        [TestMethod]
        public void PolylineNode_NullPoints_IsEmpty_NotInvalid()
        {
            var node = new PolylineHitTestNode(null!);

            node.SetPolylineHitTest(null, true, 5);

            Assert.IsNotNull(node.Output);
            Assert.IsFalse(node.Output.HitTest(default, Vector2.Zero));
        }
    }
}
