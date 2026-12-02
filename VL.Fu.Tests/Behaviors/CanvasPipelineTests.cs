using SkiaSharp;
using Stride.Core.Mathematics;
using VL.Fu.Core.Interaction;
using VL.Fu.Core.Region;
using VL.Fu.Core.Styles;
using VL.Fu.Core.Styling;
using VL.Fu.Styles;
using VL.Lib.Collections;
using YogaSharp;

namespace VL.Fu.Tests.Behaviors
{
    /// <summary>
    /// The coordinates documented in <c>.github\instructions\fu-canvas-instructions.md</c>: Viewport → World → Outer → Inner,
    /// styled exactly as the instructions say, with 1 world unit = 100 DIP and a 0.16 × 0.16 unit marker (16 DIP).
    /// </summary>
    /// <remarks>
    /// The viewport is 800 × 600 at the window origin, so World (0, 0) is at window (400, 300).
    /// </remarks>
    [TestClass]
    public sealed class CanvasPipelineTests
    {
        private const float Tolerance = 1e-3f;
        private const float Marker = 16f;

        private static readonly Matrix Quarter = Matrix.RotationZ(MathUtil.PiOverTwo);

        private sealed class Node : RegionProvider
        {
            public Node()
                : base(null!) { }

            public SKMatrix Local => LocalTransformation;
        }

        private sealed class Scene : IDisposable
        {
            public Node Viewport { get; } = new();
            public Node World { get; } = new();
            public Node Outer { get; } = new();
            public Node Inner { get; } = new();

            public Scene(Matrix view, Matrix pose, Matrix inner, IStyle? outerOrigin)
            {
                Viewport.SetChildren(Spread.Create<IFuNode>(World));
                World.SetChildren(Spread.Create<IFuNode>(Outer));
                Outer.SetChildren(Spread.Create<IFuNode>(Inner));

                Viewport.SetStyle(Combine(Size(800, 600), Hidden(), Centered(), Centering()));
                World.SetStyle(Size(0, 0));
                Outer.SetStyle(Combine(Absolute(), Size(Marker, Marker), AnchorRatio(0.5f), outerOrigin, Centered(), Centering()));
                Inner.SetStyle(Combine(Absolute(), Size(0, 0)));

                World.SetTransformation(view);
                Outer.SetTransformation(pose);
                Inner.SetTransformation(inner);

                Viewport.CalculateLayout();
            }

            public static Vector2 ToWindow(Node node, Vector2 point)
            {
                var mapped = new SKPoint(point.X, point.Y);
                for (var current = node; current is not null; current = current.Parent as Node)
                    mapped = current.Local.MapPoint(mapped);

                return new Vector2(mapped.X, mapped.Y);
            }

            public IInteractive? HitAt(float x, float y)
            {
                var path = new List<IInteractive>();
                return Viewport.TryBuildHitPath(new Vector2(x, y), SKMatrix.Identity, path) ? path[^1] : null;
            }

            public void Dispose()
            {
                Inner.Dispose();
                Outer.Dispose();
                World.Dispose();
                Viewport.Dispose();
            }
        }

        [TestMethod]
        public void Identity_MarkerIsCenteredOnTheWorldOrigin()
        {
            using var scene = new Scene(Matrix.Identity, Matrix.Identity, Matrix.Identity, OriginRatio(0.5f));

            AssertClose(new Vector2(400, 300), Scene.ToWindow(scene.World, Vector2.Zero));
            AssertClose(new Vector2(392, 292), Scene.ToWindow(scene.Outer, Vector2.Zero));
            AssertClose(new Vector2(408, 308), Scene.ToWindow(scene.Outer, new Vector2(Marker, Marker)));
            AssertClose(new Vector2(400, 300), Scene.ToWindow(scene.Inner, Vector2.Zero));
            AssertClose(new Vector2(410, 300), Scene.ToWindow(scene.Inner, new Vector2(10, 0)));
            AssertClose(new RectangleF(-8, -8, 16, 16), scene.Outer.Bounds!.Value);

            Assert.AreSame(scene.Outer, scene.HitAt(392, 292));
            Assert.AreSame(scene.Outer, scene.HitAt(407.9f, 307.9f));
            Assert.AreSame(scene.Viewport, scene.HitAt(408, 300), "The right edge belongs to the neighbour.");
        }

        [TestMethod]
        public void TranslatedByOneUnit_MovesMarkerBoxAndInnerFrameTogether()
        {
            using var scene = new Scene(Matrix.Identity, Matrix.Translation(100, 0, 0), Matrix.Identity, OriginRatio(0.5f));

            AssertClose(new Vector2(492, 292), Scene.ToWindow(scene.Outer, Vector2.Zero));
            AssertClose(new Vector2(508, 308), Scene.ToWindow(scene.Outer, new Vector2(Marker, Marker)));
            AssertClose(new Vector2(500, 300), Scene.ToWindow(scene.Inner, Vector2.Zero));
            AssertClose(new Vector2(510, 300), Scene.ToWindow(scene.Inner, new Vector2(10, 0)));
            AssertClose(new RectangleF(92, -8, 16, 16), scene.Outer.Bounds!.Value);
            Assert.AreSame(scene.Outer, scene.HitAt(500, 300));
            Assert.AreSame(scene.Viewport, scene.HitAt(400, 300));
        }

        [TestMethod]
        public void Rotated_WithACenterOrigin_TurnsAboutTheSensor()
        {
            using var scene = new Scene(Matrix.Identity, Quarter * Matrix.Translation(100, 0, 0), Matrix.Identity, OriginRatio(0.5f));

            AssertClose(new Vector2(500, 300), Scene.ToWindow(scene.Inner, Vector2.Zero));
            AssertClose(new Vector2(500, 310), Scene.ToWindow(scene.Inner, new Vector2(10, 0)));
            AssertClose(new Vector2(508, 292), Scene.ToWindow(scene.Outer, Vector2.Zero));
            AssertClose(new RectangleF(92, -8, 16, 16), scene.Outer.Bounds!.Value);
            Assert.AreSame(scene.Outer, scene.HitAt(500, 300));
        }

        [TestMethod]
        public void Rotated_WithTheDefaultOrigin_TurnsAboutTheBoxCorner()
        {
            using var scene = new Scene(Matrix.Identity, Quarter * Matrix.Translation(100, 0, 0), Matrix.Identity, null);

            AssertClose(new Vector2(484, 300), Scene.ToWindow(scene.Inner, Vector2.Zero));
            AssertClose(new Vector2(484, 310), Scene.ToWindow(scene.Inner, new Vector2(10, 0)));
            AssertClose(new Vector2(492, 292), Scene.ToWindow(scene.Outer, Vector2.Zero));
        }

        [TestMethod]
        public void Rotated_WithAUnitsOriginOfMinusOne_IsOffByTwoUnits()
        {
            using var scene = new Scene(Matrix.Identity, Quarter * Matrix.Translation(100, 0, 0), Matrix.Identity, OriginUnits(-1));

            AssertClose(new Vector2(482, 300), Scene.ToWindow(scene.Inner, Vector2.Zero));
        }

        [TestMethod]
        public void Zoom2_ScalesMarkerBoxAndInnerFrame()
        {
            using var scene = new Scene(Matrix.Scaling(2, 2, 1), Matrix.Translation(100, 0, 0), Matrix.Identity, OriginRatio(0.5f));

            AssertClose(new Vector2(400, 300), Scene.ToWindow(scene.World, Vector2.Zero));
            AssertClose(new Vector2(600, 300), Scene.ToWindow(scene.World, new Vector2(100, 0)));
            AssertClose(new Vector2(584, 284), Scene.ToWindow(scene.Outer, Vector2.Zero));
            AssertClose(new Vector2(616, 316), Scene.ToWindow(scene.Outer, new Vector2(Marker, Marker)));
            AssertClose(new Vector2(600, 300), Scene.ToWindow(scene.Inner, Vector2.Zero));
            AssertClose(new Vector2(620, 300), Scene.ToWindow(scene.Inner, new Vector2(10, 0)));
            AssertClose(new RectangleF(92, -8, 16, 16), scene.Outer.Bounds!.Value);
            Assert.AreSame(scene.Outer, scene.HitAt(586, 286));
        }

        [TestMethod]
        public void Zoom2_CounterScaledMarker_KeepsItsPixelSize_AndTheInnerFrameDoesNot()
        {
            using var scene = new Scene(
                Matrix.Scaling(2, 2, 1),
                Matrix.Scaling(0.5f, 0.5f, 1) * Matrix.Translation(100, 0, 0),
                Matrix.Scaling(2, 2, 1),
                OriginRatio(0.5f)
            );

            AssertClose(new Vector2(592, 292), Scene.ToWindow(scene.Outer, Vector2.Zero));
            AssertClose(new Vector2(608, 308), Scene.ToWindow(scene.Outer, new Vector2(Marker, Marker)));
            AssertClose(new Vector2(600, 300), Scene.ToWindow(scene.Inner, Vector2.Zero));
            AssertClose(new Vector2(620, 300), Scene.ToWindow(scene.Inner, new Vector2(10, 0)));
            AssertClose(new RectangleF(96, -4, 8, 8), scene.Outer.Bounds!.Value);
            Assert.AreSame(scene.Outer, scene.HitAt(593, 293));
            Assert.AreSame(scene.Viewport, scene.HitAt(586, 286));
        }

        private static IStyle? Size(float width, float height)
        {
            var node = new SetSizeNode(null!);
            node.SetSize(new Vector2(width, height));
            return node.Output;
        }

        private static IStyle? Hidden()
        {
            var node = new SetOverflowNode(null!);
            node.SetOverflow(YGOverflow.Hidden);
            return node.Output;
        }

        private static IStyle? Absolute()
        {
            var node = new SetPositionTypeNode(null!);
            node.SetPositionType(YGPositionType.Absolute);
            return node.Output;
        }

        private static IStyle? Centered()
        {
            var node = new SetJustifyContentNode(null!);
            node.SetJustifyContent(YGJustify.Center);
            return node.Output;
        }

        private static IStyle? Centering()
        {
            var node = new SetAlignItemsNode(null!);
            node.SetAlignItems(YGAlign.Center);
            return node.Output;
        }

        private static IStyle? AnchorRatio(float ratio)
        {
            var node = new SetAnchorRatioNode(null!);
            node.SetAnchorRatio(new Vector2(ratio, ratio));
            return node.Output;
        }

        private static IStyle? OriginRatio(float ratio)
        {
            var node = new SetTransformOriginRatioNode(null!);
            node.SetTransformOriginRatio(new Vector2(ratio, ratio));
            return node.Output;
        }

        private static IStyle? OriginUnits(float units)
        {
            var node = new SetTransformOriginNode(null!);
            node.SetTransformOrigin(new Vector2(units, units));
            return node.Output;
        }

        private static IStyle? Combine(params IStyle?[] styles)
        {
            var node = new CombineNode(null!);
            node.SetInput(Spread.Create(styles.Where(s => s is not null).ToArray())!);
            return node.Output;
        }

        private static void AssertClose(Vector2 expected, Vector2 actual)
        {
            Assert.AreEqual(expected.X, actual.X, Tolerance, $"X of {actual}, expected {expected}");
            Assert.AreEqual(expected.Y, actual.Y, Tolerance, $"Y of {actual}, expected {expected}");
        }

        private static void AssertClose(RectangleF expected, RectangleF actual)
        {
            AssertClose(new Vector2(expected.X, expected.Y), new Vector2(actual.X, actual.Y));
            AssertClose(new Vector2(expected.Width, expected.Height), new Vector2(actual.Width, actual.Height));
        }
    }
}
