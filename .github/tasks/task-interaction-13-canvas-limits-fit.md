# Task interaction-13: Canvas limits and fit

Source: canvas patch evaluation (session notes, "Limits and fitting"). Depends on: [task-interaction-12](task-interaction-12-transform-origin.md) (top-left pivot) and the frame pass of [task-interaction-14](task-interaction-14-selection-timing.md) §1.

## Goal

A canvas whose content is in world units works without hand-tuning. After this task:
- the zoom limits can be relative to the scale that fits the content, so they make sense whatever unit the content uses;
- a `Fit` trigger frames the content, or a given area of it, in the canvas with a margin.

## Today

- `SetZoom(min = 0.1, max = 10, wheelStep = 1.2)` limits the absolute scale of `View`.
- In the evaluated patch the content is 10 × 10 world units in a canvas about 370 DIPs wide, so the view's scale is about 37: above the maximum.
- A view outside the limits stays where it is and can only move back towards them (`ClampFactor` widens the limits to the current scale). So the wheel can zoom out but never in, and the patch has to raise `max` for each scene.
- There's no fit: the patch computes the initial `View` by hand.

## Design

### 1. Fit scale

The fit scale of an area (a rectangle in the content's space) is:

```
s = min((W − 2m) / a.Width, (H − 2m) / a.Height)
```

- `W × H` is the canvas node's `Layout` and `m` the margin, in the canvas node's units.
- An axis with zero extent is left out. Both zero, or a viewport that isn't positive after the margin, gives no fit scale.
- The fit view, with the content's pivot `P` (content space) and `Q = TransformPivotInParent` (canvas space), puts the area's centre `c` at the viewport's centre `k`:

```
View = Scaling(s) · Translation(k − Q − s·(c − P))
```

- With task 12's default origin, `P = 0` and `Q` is the content's top-left corner in the canvas.

### 2. Pins

```csharp
/// <summary>
/// Sets the smallest and the largest scale, and the factor one wheel notch zooms by. With RelativeToFit the limits multiply
/// the scale that fits the content into the canvas, so 0.5 to 20 means from half the fitted size to 20 times it,
/// whatever units the content uses.
/// </summary>
[Fragment(Order = PinOrder.Behavior)]
public void SetZoom(float min = 0.1f, float max = 10f, float wheelStep = 1.2f, ZoomLimits limits = ZoomLimits.Absolute)

/// <summary>
/// Frames the content when true: on the next frame the view scales the area to fit the canvas, less the margin on every
/// side, and centres it. Without an area the content's whole box is used. A running pan or pinch is cancelled first.
/// </summary>
[Fragment(Order = PinOrder.Behavior)]
public void SetFit(bool fit = false, Optional<RectangleF> area = default, float margin = 0f)
```

- `ZoomLimits { Absolute, RelativeToFit }`, in `Behaviors\ZoomLimits.cs`.
- `RelativeToFit` uses the fit scale of the content's whole box (not `area`), taken at the last frame. Without one (no content, empty box) it falls back to absolute, with a warning once.
- `fit` acts on every frame it is true, as a VL bang or a held toggle would. Held true, it keeps the content fitted as the canvas resizes (O1).
- A non-finite or negative margin, or an area that isn't finite, is reported, and the fit is skipped.

### 3. Frame use

- `CanvasProvider : IFrameReceiver` (task 14). `WantsFrame` is true while it is enabled and either a fit is pending or the limits are `RelativeToFit`.
- On `FrameNotification` it reads its node's `Layout` and the content's box and pivot, keeps the fit scale for `ClampFactor`, and applies a pending fit by writing `View`.
- The fit is written at render time and shows on the next frame. That's acceptable for a trigger.

### 4. Clamping

- `ClampFactor` reads the effective limits: `min × fitScale` and `max × fitScale` with `RelativeToFit`; as given with `Absolute`.
- The rule "a view outside the limits can only move back towards them" stays.
- The fit itself is not clamped: it defines the reference.

## Decisions

| # | Decision |
|---|---|
| D1 | `Absolute` stays the default, so existing patches keep their behaviour. |
| D2 | The fit centres the area and scales uniformly; it never rotates and never stretches. |
| D3 | The margin is in the canvas node's units (DIPs for a canvas laid out in a window), not in content units, so it stays the same on screen whatever the content's scale. |

## Open choices

**O1. Keeping fitted.**
- **A (recommended).** Held true, `fit` refits every frame, which also blocks pan and zoom; a bang fits once. The patch chooses with a toggle or a trigger.
- **B.** A separate `KeepFitted` flag that refits on resize until the user pans or zooms.

**O2. Pan limits.** Keep the content, or a part of it, inside the canvas while panning.
- **A (recommended).** Defer; note it in Deferred.
- **B.** `SetPanLimits(float minVisible)`: at least that fraction of the content's box stays inside the canvas.

## Tests

`VL.Fu.Tests\Behaviors\CanvasLimitsTests.cs` (using `BehaviorScene.Frame()` from task 14):
- `SetFit(true)` on a 10 × 10 content in a 370 × 370 canvas writes scale 37 and centres it; with margin 10 the scale is 35;
- an `area` fits that area and centres its centre;
- the fit works with an origin other than the default (ratio 0.5);
- a zero-width area fits by height; a viewport smaller than twice the margin skips the fit with a warning;
- a fit during a pan cancels the pan first;
- `RelativeToFit` 0.5..20: wheel zoom clamps at 18.5 and 740 for the 37 fit scale; `Absolute` behaves as today;
- held `fit` refits after a canvas resize (O1 A).

## Docs

- `CanvasProvider` summary and remarks: fit, relative limits, and a short note on world-unit content.
- `.github\summaries\summary-interaction-v2.md`: the canvas row.

## As built

(to fill in)

## Deferred

- Pan limits (O2), unless chosen.
- An animated fit.
