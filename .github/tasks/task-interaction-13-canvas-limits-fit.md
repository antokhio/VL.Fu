# Task interaction-13: Canvas limits and fit

Source: canvas patch evaluation (session notes, "Limits and fitting") and the lidar world-units setup.

## Goal

A canvas whose content is in world units (100 DIP = 1 m, (0, 0) at the middle of an artboard, scans far larger than the artboard)
works with the existing nodes, and the limits read as what they limit. After this task:
- the zoom limits are named `ZoomMin` and `ZoomMax`;
- an optional `PanLimit` keeps the view inside an area of the content.

Fitting is optional and deferred: the world-units setup starts at scale 1, so it doesn't need it.

## World-units setup

Covered by existing features, confirmed in a patch:

| Node | Setup |
|---|---|
| Viewport | Fills the window, `Overflow Hidden`, `JustifyContent` and `AlignItems` `Center`. Carries `CanvasProvider`, and `SelectionProvider` and `ContextMenuProvider` if wanted. |
| World | The viewport's first child, 0 × 0, so it sits at the viewport's centre. Its transformation is `View`. |
| Artboard | A child of World, `PositionType Absolute`, at minus half its size, so it is centred on world (0, 0). |
| Items | Children of World, `PositionType Absolute`, at metres × 100. |

- World (0, 0) is the viewport's centre at every zoom.
- The pivot of a 0 × 0 node is the same whatever its origin, so this doesn't wait for [task-interaction-12](task-interaction-12-transform-origin.md).
- Children overflowing World are still hit-tested.
- `SetZoom(0.01, 10)` lets the view go out to the whole scan.

## Design

### 1. Zoom limits

`SetZoom(float zoomMin = 0.1f, float zoomMax = 10f, float wheelStep = 1.2f)` with `ZoomMin`, `ZoomMax` and `WheelStep` properties. Unchanged otherwise:
absolute scales, and a view outside them can only move back.

### 2. Pan limit

```csharp
[Fragment(Order = PinOrder.Behavior)]
public void SetPanLimit(Optional<RectangleF> panLimit = default)
```

- The area is in the content's own space (World's, so in world DIPs: ±30000 is ±300 m).
- The whole visible area stays inside it: a pan, a pinch or the wheel stops where an edge of the area meets the same edge of the canvas
  node's visible area (its padding box when it clips, otherwise its box).
- On an axis where the area shows smaller than the visible area, it is centred and doesn't pan.
- Only gestures are limited. A `View` the patch writes is kept; a gesture from there tolerates what it already shows past the area,
  so it doesn't jump and can only move back, like the zoom limits.
- No value: unlimited. An area that isn't finite or has a negative size is reported and ignored.

The content maps into the canvas as `T(pivotInCanvas) · View · T(−pivotInContent)`. The limit is mapped through it, and each axis gives the
range of shifts that keeps the visible area covered (a single shift that centres it when it is smaller). The view's translation moves by
the smallest shift in that range, widened by the shift the gesture's start view would need.

## Decisions

| # | Decision |
|---|---|
| D1 | Zoom limits stay absolute. Relative-to-fit limits are dropped: with world units the scale already means something. |
| D2 | The pan limit is a hard edge on the visible area, not on the centre point (chosen by the user). |
| D3 | Only gestures enforce the pan limit (chosen by the user). |

## Tests

`VL.Fu.Tests\Behaviors\CanvasPanLimitTests.cs`: a pan stops at either edge; a pan inside is unchanged; a smaller area stays centred;
zooming out past the area centres it; zooming in keeps the cursor point; a view outside doesn't jump and moves back; no limit pans freely;
invalid areas are ignored. `CanvasProviderTests.InvalidZoom_IsIgnored` covers the rename.

## As built

- As designed. The frame (the content's pivots and the canvas's visible area) is frozen when a pan or a pinch is granted, like the pivot,
  and read at the notch for the wheel.
- The limit is mapped as a bounding box, so a patch-written `View` that rotates is limited by its bounds.

## Deferred

- Fit: a trigger that frames the content, or an area of it, with a margin. Previous design: scale
  `s = min((W − 2m) / a.Width, (H − 2m) / a.Height)`, then centre the area; it needs the frame pass of
  [task-interaction-14](task-interaction-14-selection-timing.md) to read the layout. Only when a patch needs it.
- An animated fit.
