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
    }
}
