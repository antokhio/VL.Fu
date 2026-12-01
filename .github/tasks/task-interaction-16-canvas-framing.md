# Task interaction-16: Canvas framing

Source: "focus item" and "zoom extents" for the world-units canvas ([task-interaction-13](task-interaction-13-canvas-limits-fit.md)).
Depends on: the frame pass of [task-interaction-14](task-interaction-14-selection-timing.md) §1.

## Goal

The patch can move the canvas's view to show something, with plain method calls rather than pins or bangs. After this task:
- `Frame(rect, padding)` fits an area of the content into the canvas, centred, with padding on every side;
- `Frame(center, zoom)` centres a point of the content at a given zoom;
- `FrameRegion(rects, padding)` fits several areas at once, e.g. the selected items or all items for zoom extents.

## Today

- `View` is a channel the patch can write. But to compute a framing view the patch needs the content's pivot and the canvas's visible
  area, which only the provider knows (the private `ContentFrame` of the pan limit).
- A method called from the patch runs on the mainloop with no notification, so the provider has no node or layout to read at that moment.

## Design

### 1. API

Every public entry is an extension in `Behaviors\CanvasProviderExtensions.cs` (public static, so vvvv shows them as nodes):

```csharp
/// <summary>
/// Fits <paramref name="rect"/>, an area of the content in its own space, into the canvas's visible area
/// less <paramref name="padding"/> on every side, and centres it. Applied on the next frame.
/// </summary>
public static void Frame(this CanvasProvider canvas, RectangleF rect, float padding = 0f)

/// <summary>
/// Centres <paramref name="center"/>, a point of the content in its own space, in the canvas's visible area
/// and scales the view to <paramref name="zoom"/>. Applied on the next frame.
/// </summary>
public static void Frame(this CanvasProvider canvas, Vector2 center, float zoom)

/// <summary>
/// Fits the union of <paramref name="rects"/>, areas of the content in its own space, like <c>Frame(rect, padding)</c>.
/// </summary>
public static void FrameRegion(this CanvasProvider canvas, IReadOnlyList<RectangleF> rects, float padding = 0f)
```

- The extensions validate and call one internal method on the class, `RequestFrame(FrameRequest)`, which stores the request.
  `FrameRequest` is an internal readonly record struct holding the target (a rect with a padding, or a point with a zoom).
- Later flavours (`Frame(item, padding)`, framing the selection) are more extensions over the same call.
- Units: `rect` and `center` are in the content's space (world DIPs). `padding` is in the canvas node's units (DIPs on screen), so it
  stays the same whatever the zoom. `zoom` is the scale of `View`, the same as `ZoomMin`/`ZoomMax`.

### 2. Timing

- A call stores one pending request; a later call before it is applied replaces it.
- The call cancels a running pan or pinch, as `SetView` does, so the framing never fights a gesture. Applying the request cancels
  a gesture that started between the call and the frame too.
- It works whether the canvas is enabled or not: `Enabled` only turns off user input, and a request made while disabled is applied
  like any other.
- `CanvasProvider : IFrameReceiver`. `WantsFrame` is true while a request is pending. On `FrameNotification` it reads the frame
  (`FrameOf`, current layout), computes the view, writes `View`, and clears the request. The view shows on the frame after the call.
- A request waits while the canvas isn't displayed or has no content.

### 3. The view

With the visible area `V` (centre `k`), the content's pivot `P` in its own space and `Q` in the canvas's space:

```
s = min((V.Width − 2·padding) / rect.Width, (V.Height − 2·padding) / rect.Height)   // Frame(rect)
s = zoom                                                                            // Frame(center)
s = clamp(s, ZoomMin, ZoomMax)
View = Scaling(s) · Translation(k − Q − s·(c − P))                                   // c = rect centre or center
```

- An axis where `rect` has zero extent is left out. With both zero the current scale is kept and the point is centred.
- On an axis where the visible area is no larger than twice the padding, the padding is dropped and the whole extent is used
  (user: fit what we can rather than warn).
- Then `PanLimit` applies strictly: the framing is the provider's own move, so there is no tolerance for where the view was.
- The result only scales and translates; a rotation the patch wrote is dropped.

### 4. Invalid input

Reported with `LogWarning` and ignored, so nodes never throw:
- at the call: a rect or point that isn't finite, a negative size, a padding that isn't finite or is negative, a zoom that isn't positive and finite;
- in `FrameRegion`: entries that aren't valid are skipped with one warning; nothing valid left (or an empty list) is ignored.

## Decisions

| # | Decision |
|---|---|
| D1 | Methods, not pins or bangs (user). |
| D2 | Applied through the frame pass of task 14 (user, option A). |
| D3 | Framing obeys `ZoomMin`/`ZoomMax` and `PanLimit`; a clamped zoom still centres the target. |
| D4 | No animation; the view jumps. |
| D5 | Every public entry is an extension method; vvvv shows them as nodes (user). |
| D6 | Framing works whether the canvas is enabled or not, and the call cancels a running gesture (user). |

## Tests

`VL.Fu.Tests\Behaviors\CanvasFramingTests.cs` (using `BehaviorScene.Frame()` from task 14):
- nothing is written before the frame; one write after it; a second call before the frame replaces the first;
- `Frame(rect)` scales to fit and centres, by the narrower axis; padding shrinks the fit; a zero-width rect fits by height; a point rect keeps the scale;
- `Frame(center, zoom)` centres the point at that scale;
- zoom clamped to the limits still centres; `PanLimit` corrects the result;
- a call during a pan cancels it first; a pan started after the call is cancelled when the request applies;
- a request made while disabled is applied; a canvas without content keeps the request until it has one;
- `FrameRegion` frames the union; invalid entries are skipped; an empty list is ignored;
- invalid arguments are ignored.

## Docs

- `CanvasProvider` remarks: framing.
- `.github\summaries\summary-interaction-v2.md` §8.

## As built

Built on the frame pass of task 14 §1, implemented in the same change (see its As built).

- `CanvasProvider.FrameRequest` is a nested internal record struct `(Area, Padding, Zoom)`, with `Fit(rect, padding)` and `At(center, zoom)`; `Zoom` NaN means fit. `IsPositive` and `IsValidArea` became internal for the extensions.
- `Notify` handles `FrameNotification` right after `SettleOwed` and before the enabled check.
- Cancelling a gesture at apply uses `CancelGesture`, the owed release of the setters: a `FrameNotification` belongs to no pointer, so the claim is let go with the next notification of that pointer. A pan that was running writes its start view and then the framed one.
- `PanLimit` is applied through `LimitPan` with no reference (`Matrix?`), which tolerates nothing.
- A padding that leaves no room on an axis is dropped on that axis (`Room`), so the area is fitted edge to edge there rather than
  not at all. A canvas of zero size scales to `ZoomMin`. A request made while the canvas has no `View` channel is dropped silently at apply.
- A zero-size rect keeps the current zoom, or 1 when the view doesn't scale, then the zoom limits apply.
- `CanvasFramingTests` (29 with data rows) cover the spec's list, plus a dropped rotation, a hidden canvas waiting, and a padding without room, dropped on both axes or on one.
- Fix: framing to exactly the `PanLimit` threw in `Math.Clamp`. `AxisRange` compared the widths, then built the range with other subtractions, so a limit that just fits could round to an inverted range. It now builds the range and centres when it is inverted. `Frame_ToThePanLimit_ThenPanAndWheel_StayInsideIt` covers it.

## Deferred

- `Frame(FuNode item, padding)`: needs the item's box mapped into the content's space.
- Framing the selection of the `SelectionProvider` on the same node.
- Bring into view: an item asks the nearest scroll view or canvas to show it.
- An animated framing.
