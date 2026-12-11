using Stride.Core.Mathematics;
using VL.Fu.Core.Base;

namespace VL.Fu.Behaviors
{
    /// <summary>
    /// Moves the view of a <see cref="CanvasProvider"/> to show part of its content: an area fitted into the canvas,
    /// or a point at a given zoom. Each call is applied on the next frame, when the canvas's layout is known,
    /// and a later call before that replaces it.
    /// </summary>
    /// <remarks>
    /// Areas and points are in the content's own space; the padding is in the canvas's units, so it stays the same at every zoom.
    /// The view obeys the zoom limits and the pan limit, and a call cancels a running pan or pinch. It works while the canvas is
    /// disabled too. Invalid arguments are reported, and the call is ignored.
    /// </remarks>
    public static class CanvasProviderExtensions
    {
        /// <summary>
        /// Fits <paramref name="rect"/>, an area of the content in its own space, into the canvas's visible area
        /// less <paramref name="padding"/> on every side, and centres it. Applied on the next frame.
        /// </summary>
        /// <remarks>
        /// An area without width fits by its height, and one without height by its width. A point keeps the current zoom
        /// and is centred. Where the canvas is no larger than twice the padding, the area fits without it on that axis.
        /// </remarks>
        public static void Frame(this CanvasProvider canvas, RectangleF rect, float padding = 0f)
        {
            if (canvas is null)
                return;

            if (!CanvasProvider.IsValidArea(rect) || !IsValidPadding(padding))
            {
                canvas.LogWarning(
                    $"Frame needs a finite area with a size of 0 or more and a finite padding of 0 or more, got {rect} and {padding}. It is ignored."
                );
                return;
            }

            canvas.RequestFrame(CanvasProvider.FrameRequest.Fit(rect, padding));
        }

        /// <summary>
        /// Centres <paramref name="center"/>, a point of the content in its own space, in the canvas's visible area
        /// and scales the view to <paramref name="zoom"/>, within the zoom limits. Applied on the next frame.
        /// </summary>
        public static void Frame(this CanvasProvider canvas, Vector2 center, float zoom)
        {
            if (canvas is null)
                return;

            if (!float.IsFinite(center.X) || !float.IsFinite(center.Y) || !CanvasProvider.IsPositive(zoom))
            {
                canvas.LogWarning($"Frame needs a finite center and a positive finite zoom, got {center} and {zoom}. It is ignored.");
                return;
            }

            canvas.RequestFrame(CanvasProvider.FrameRequest.At(center, zoom));
        }

        /// <summary>
        /// Fits the union of <paramref name="rects"/>, areas of the content in its own space, into the canvas's visible area
        /// less <paramref name="padding"/> on every side, and centres it, e.g. the selected items or all of them.
        /// Applied on the next frame.
        /// </summary>
        /// <remarks>
        /// Areas that aren't finite or have a negative size are skipped with a warning. Without any valid area nothing happens.
        /// </remarks>
        public static void FrameRegion(this CanvasProvider canvas, IReadOnlyList<RectangleF> rects, float padding = 0f)
        {
            if (canvas is null)
                return;

            if (!IsValidPadding(padding))
            {
                canvas.LogWarning($"Frame Region needs a finite padding of 0 or more, got {padding}. It is ignored.");
                return;
            }

            RectangleF? union = null;
            var skipped = 0;
            if (rects is not null)
            {
                for (var i = 0; i < rects.Count; i++)
                {
                    var rect = rects[i];
                    if (!CanvasProvider.IsValidArea(rect))
                    {
                        skipped++;
                        continue;
                    }

                    union = union is { } u ? RectangleF.Union(u, rect) : rect;
                }
            }

            if (skipped > 0)
                canvas.LogWarning($"Frame Region skipped {skipped} areas that aren't finite or have a negative size.");

            if (union is not { } region)
            {
                canvas.LogWarning("Frame Region got no valid area. It is ignored.");
                return;
            }

            canvas.RequestFrame(CanvasProvider.FrameRequest.Fit(region, padding));
        }

        private static bool IsValidPadding(float padding) => float.IsFinite(padding) && padding >= 0f;
    }
}
