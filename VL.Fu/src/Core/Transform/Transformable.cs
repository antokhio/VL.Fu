using Microsoft.Extensions.Logging;
using SkiaSharp;
using Stride.Core.Mathematics;
using VL.Core;
using VL.Core.Import;
using VL.Fu.Core.Constants;
using VL.Fu.Core.Extensions;
using VL.Fu.Core.Layout;
using VL.Fu.Core.Styles;
using VL.Fu.Core.Tree;
using VL.Model;
using YogaSharp;

namespace VL.Fu.Core.Transform
{
    public interface ITransformable : ILayoutable
    {
        /// <summary>
        /// Moves, rotates or scales this node around <see cref="TransformOrigin"/>, its center by default, without affecting the layout,
        /// so siblings keep their places. Only X, Y and perspective are used; Z is ignored.
        /// The origin follows the layout, so a node that changes size keeps turning around the same relative point.
        /// </summary>
        Matrix Transformation { get; }
        void SetTransformation(Matrix transformation);

        /// <summary>
        /// The point <see cref="Transformation"/> rotates and scales around, relative to the node's box:
        /// (0, 0) is its center, (-1, -1) its top-left and (1, 1) its bottom-right corner.
        /// </summary>
        /// <remarks>
        /// Values beyond -1 and 1 put the origin outside the box. A value that isn't finite is ignored with a warning.
        /// </remarks>
        Vector2 TransformOrigin { get; }
        void SetTransformOrigin(Vector2 origin);
    }

    /// <summary>
    /// Places the box Yoga computed: the anchor moves it so that the anchor point lands on the layout position,
    /// and <see cref="Transformation"/> moves, rotates or scales it around <see cref="TransformOrigin"/>.
    /// Neither affects the layout, so siblings keep their places.
    /// </summary>
    /// <remarks>
    /// Each value is staged by its style record during a styling pass and committed once at its end, only when it changed,
    /// so a transformation set directly is kept until the style changes it.
    /// The result is <see cref="LocalTransformation"/>, which the layers above draw and hit test with.
    /// </remarks>
    [ProcessNode(FragmentSelection = FragmentSelection.Explicit)]
    public abstract class Transformable<TSelf> : Layoutable<TSelf>, ITransformable
        where TSelf : class, ITraversable<TSelf>, ILayoutable
    {
        private Matrix _transformation = Matrix.Identity;
        private Matrix _styledTransformation = Matrix.Identity;
        private Matrix _committedTransformation = Matrix.Identity;

        private Vector2 _transformOrigin;
        private Vector2 _styledTransformOrigin;
        private Vector2 _committedTransformOrigin;

        // The anchor is the point of the box that lands on the layout position, from its top-left corner:
        // points in layout units, or percent of the node's size. It is set by style only.
        private YGValue _anchorX = YGValue.Point(0);
        private YGValue _anchorY = YGValue.Point(0);
        private YGValue _styledAnchorX = YGValue.Point(0);
        private YGValue _styledAnchorY = YGValue.Point(0);

        private SKMatrix _localTransformation = SKMatrix.Identity;

        protected Transformable([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
            : base(nodeContext) { }

        public Matrix Transformation => _transformation;

        [Fragment(Order = PinOrder.Transform)]
        public void SetTransformation(Matrix transformation)
        {
            _transformation = transformation;
            UpdateLocalTransformation();
        }

        public Vector2 TransformOrigin => _transformOrigin;

        [Fragment(Order = PinOrder.Transform)]
        public void SetTransformOrigin([Pin(Visibility = PinVisibility.Optional)] Vector2 origin)
        {
            if (!float.IsFinite(origin.X) || !float.IsFinite(origin.Y))
            {
                Log(
                    LogLevel.Warning,
                    $"TransformOrigin must be finite, got {origin}. It is ignored."
                );
                return;
            }

            if (origin == _transformOrigin)
                return;

            _transformOrigin = origin;
            UpdateLocalTransformation();
        }

        /// <summary>
        /// Maps this node's own space, with (0, 0) at its top-left corner, into its parent's space:
        /// first <see cref="Transformation"/> around <see cref="TransformOrigin"/> in the node's box, then the move to its place in the parent,
        /// which puts the anchor point of the box on the layout position.
        /// A root also moves to the top-left of the area it was laid out into, so it maps into its caller's space.
        /// Kept up to date whenever any of them changes, so reading it is free.
        /// </summary>
        protected SKMatrix LocalTransformation => _localTransformation;

        /// <summary>
        /// The node's box in its parent's space (the caller's for a root) without <see cref="Transformation"/>:
        /// the layout moved so that the anchor lands on the layout position.
        /// </summary>
        internal RectangleF BoxInParent
        {
            get
            {
                var layout = LayoutInParent;
                var origin = RootOrigin;
                var anchor = AnchorInNode();
                return new RectangleF(
                    origin.X + layout.X - anchor.X,
                    origin.Y + layout.Y - anchor.Y,
                    layout.Width,
                    layout.Height
                );
            }
        }

        /// <summary>
        /// The point <see cref="Transformation"/> turns and scales around, in the parent's space (the caller's for a root),
        /// without the transformation: <see cref="LocalTransformation"/> is a move to it, then <see cref="Transformation"/>,
        /// then the move back by <see cref="TransformOrigin"/>'s point in the node's box.
        /// </summary>
        internal Vector2 TransformPivotInParent
        {
            get
            {
                var box = BoxInParent;
                return new Vector2(box.X, box.Y) + PivotInNode();
            }
        }

        /// <summary>
        /// Sets the transformation the running styling pass commits to <see cref="Transformation"/>.
        /// Each pass starts at identity, and the commit writes only when the styled value changed,
        /// so a directly set transformation is kept until the style changes it.
        /// </summary>
        internal void StageTransformation(Matrix transformation) =>
            _styledTransformation = transformation;

        /// <summary>
        /// Sets the origin the running styling pass commits to <see cref="TransformOrigin"/>.
        /// Each pass starts at the center, and like the transformation the commit writes only when the styled value changed.
        /// </summary>
        internal void StageTransformOrigin(Vector2 origin) => _styledTransformOrigin = origin;

        /// <summary>
        /// Sets the horizontal anchor the running styling pass commits: a point in layout units or a percent of the node's width,
        /// from its left edge. Each pass starts at the left edge.
        /// </summary>
        internal void StageAnchorX(YGValue x) => _styledAnchorX = x;

        /// <summary>
        /// Sets the vertical anchor the running styling pass commits: a point in layout units or a percent of the node's height,
        /// from its top edge. Each pass starts at the top edge.
        /// </summary>
        internal void StageAnchorY(YGValue y) => _styledAnchorY = y;

        /// <summary>
        /// Starts the styled transformation from identity, its origin from the center and the anchor from the top-left corner.
        /// </summary>
        protected override void BeginStyle()
        {
            base.BeginStyle();
            _styledTransformation = Matrix.Identity;
            _styledTransformOrigin = Vector2.Zero;
            _styledAnchorX = YGValue.Point(0);
            _styledAnchorY = YGValue.Point(0);
        }

        /// <summary>
        /// Commits the styled anchor, transformation origin and transformation if they changed since the last pass.
        /// </summary>
        protected override void EndStyle()
        {
            if (!IsSameLength(_styledAnchorX, _anchorX) || !IsSameLength(_styledAnchorY, _anchorY))
            {
                _anchorX = _styledAnchorX;
                _anchorY = _styledAnchorY;
                UpdateLocalTransformation();
            }

            if (_styledTransformOrigin != _committedTransformOrigin)
            {
                _committedTransformOrigin = _styledTransformOrigin;
                SetTransformOrigin(_committedTransformOrigin);
            }

            if (_styledTransformation != _committedTransformation)
            {
                _committedTransformation = _styledTransformation;
                SetTransformation(_committedTransformation);
            }

            base.EndStyle();
        }

        /// <summary>
        /// Rebuilds <see cref="LocalTransformation"/>, since the box it places moved or changed size.
        /// </summary>
        protected override void OnPlacementChanged()
        {
            base.OnPlacementChanged();
            UpdateLocalTransformation();
        }

        /// <summary>
        /// Called after <see cref="LocalTransformation"/> was rebuilt: when <see cref="Transformation"/>, its origin or the anchor changed,
        /// when the node's size or place changed, and once when the node is laid out for the first time.
        /// The place to update anything derived from it, so it is not recomputed every frame.
        /// </summary>
        protected virtual void OnLocalTransformationChanged() { }

        private Vector2 AnchorInNode()
        {
            var layout = LayoutInParent;
            return new Vector2(Resolve(_anchorX, layout.Width), Resolve(_anchorY, layout.Height));
        }

        private Vector2 PivotInNode()
        {
            var layout = LayoutInParent;
            return new Vector2(
                (_transformOrigin.X + 1) / 2 * layout.Width,
                (_transformOrigin.Y + 1) / 2 * layout.Height
            );
        }

        private void UpdateLocalTransformation()
        {
            var pivot = PivotInNode();
            var pivotInParent = TransformPivotInParent;

            _localTransformation = SKMatrix
                .CreateTranslation(pivotInParent.X, pivotInParent.Y)
                .PreConcat(_transformation.ToSKMatrix())
                .PreConcat(SKMatrix.CreateTranslation(-pivot.X, -pivot.Y));

            OnLocalTransformationChanged();
        }

        /// <summary>
        /// The length in layout units: a point as it is, a percent of <paramref name="size"/>.
        /// </summary>
        private static float Resolve(YGValue length, float size) =>
            length.Unit == YGUnit.Percent
                ? length.Value / YogaValues.PercentPerRatio * size
                : length.Value;

        private static bool IsSameLength(YGValue a, YGValue b) =>
            a.Unit == b.Unit && a.Value.Equals(b.Value);
    }
}
