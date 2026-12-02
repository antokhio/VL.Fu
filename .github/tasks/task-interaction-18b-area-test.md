# Task interaction-18b: Providable area test (optional)

Source: [proposal-hit-and-area-testing.md](../proposals/proposal-hit-and-area-testing.md) §1 cases 2 and 4, §3 `IAreaTest`, §6.2, as decided in its §9 review.
Depends on: [task-interaction-17](task-interaction-17-selection-maintenance.md), [task-interaction-18a](task-interaction-18a-hit-test.md).

Optional: no patch needs it yet. Cut so the 18a shapes are designed with it in mind.

## Goal

A node can give one `IAreaTest` that both selection paths use: marquee coverage (`CollectItems`) and `SelectionBounds` (`CollectBounds`). A 0 × 0 or 16 × 16 pose node gets the geometric bounds of what it stands for without a larger layout box blocking clicks, and a rotated shape gets tight bounds rather than the box of a box.

## Today

1. `Offer` takes the item's box from `TryGetItemBounds(out bounds)` (`SelectionNotification.cs:250`), which maps `(0, 0, W, H)`; `SelectableBehavior` does the same for `CollectBounds` and calls `IncludeBounds(own, FollowsGroup(node))` (`SelectableBehavior.cs:253-254`).
2. `SelectionResolver.Covered` compares axis-aligned `RectangleF`s: an item is covered when the marquee contains its bounds (C3).
3. While a canvas view is pending, `RefreshBounds` (`SelectionProvider.cs:655-663`) collects the bounds in the content's space and maps their union by `contentToNode`. That stays tight for pan and zoom, the only views canvas gestures produce (`CanvasProvider.cs:393`). Under a view the patch rotated, it is the box of the union's box.

## Design

### 1. `IAreaTest` (`VL.Fu\src\Core\Interaction\IAreaTest.cs`)

```csharp
public interface IAreaTest
{
    Optional<RectangleF> GetBounds(RectangleF layout, Matrix localToTarget);
}
```

- Returns the tight axis-aligned bounds of the node's geometry after mapping it from the node's own space by `localToTarget`, or empty when the node has no area: it isn't marqueed and adds no `SelectionBounds`.
- **Contain only** (Q4): a rectangular marquee contains a shape exactly when it contains the shape's tight bounds, so `Covered` keeps comparing rectangles and `SelectionItem` doesn't change. No `AreaTestMode` and no `TestArea`.
- An intersect test, if a caller ever needs one, comes as a second interface that Fu checks for, because a member added to `IAreaTest` later would break every patched implementation.
- `Optional` rather than `bool` with an `out` parameter, to suit a patch and the facade rule; Stride `Matrix` (`MatrixExtensions.ToMatrix`) like the other facade matrices.

### 2. `Interactive<TSelf>` and style

The same shape as 18a §2 and §3:

- `IInteractive.AreaTest` and `SetAreaTest`, staged and committed like `HitTest`;
- the `AreaTestStyle` record;
- a `SetAreaTest` node with an `IAreaTest? areaTest = null` pin.

One strategy per node (D1).

### 3. Selection

| Change | File |
|---|---|
| New `public bool TryGetItemArea(out RectangleF bounds)`. With no `AreaTest`, it is `TryGetItemBounds(out bounds)`, today's path. Otherwise it returns `AreaTest.GetBounds(Layout, itemToProvider.ToMatrix())`; a result that is empty, not finite or of negative size returns false, and an invalid one also marks the collection invalid, so N17's throttled warning covers broken shapes | `Behaviors\SelectionNotification.cs` |
| `Offer` and `SelectableBehavior`'s `CollectBounds` use `TryGetItemArea`. `IncludeBounds(own, FollowsGroup(node))` is unchanged, so a custom area never makes a selection movable on its own | `Behaviors\SelectionNotification.cs`, `Behaviors\SelectableBehavior.cs` |
| Both `TryGetItemBounds` overloads keep their meaning: they map the layout box or a local rectangle, never the area test (D2) | none |
| `RefreshBounds` collects a pending view's bounds directly in the space the node will have once the view shows, with `windowToProvider = windowToNode · nodeToContent · contentToNode`, instead of mapping the union afterwards. Pan and zoom give the same numbers as today; a rotated view gives tight bounds (D3) | `Behaviors\SelectionProvider.cs` |

### 4. Shapes

The 18a records implement `IAreaTest` too, so one shape can feed both styles. Each maps its geometry's corners through `localToTarget` and returns their bounds:

| Record | `GetBounds` |
|---|---|
| `EmptyShape` | Empty: no marquee and no `SelectionBounds`. |
| `RectShape` | `box` grown by `Inflate`. For a hit slop that the selection shouldn't see, wire the shape to `SetHitTest` only. |
| `OutlineShape` | `outer`; the hole doesn't matter under contain. |

### 5. Documentation

- `fu-selection-instructions.md`:
  - §2 "Item geometry";
  - §3;
  - §4: one row per path;
  - §6: the `SetAreaTest` row, and when to use `TryGetItemArea` rather than `TryGetItemBounds`;
  - §7.
- `fu-canvas-instructions.md` §4: a pose node with a small layout can be selected by its geometry.
- `proposal-style-instructions.md` §10 and `summary-core-inheritance.md`: the new style.

## Decisions

| # | Decision |
|---|---|
| D1 | One area strategy per node, from `SetAreaTest` or the setter, used by both collection paths. No `Selectable` pin and no per-offer area (Q2): an override per offer could give the marquee one shape and the outline another, and would leave open which one wins when a node offers one channel twice (N17 D3). |
| D2 | `TryGetItemBounds` stays a layout/local-rectangle mapper. A patched item that wants the node's area calls `TryGetItemArea`. |
| D3 | Bounds are measured in the predicted space, so they stay tight under a rotated view. If that is out of scope, the alternative is to keep today's union mapping and document that bounds are tight for pan and zoom only. |
| D4 | Contain only, through tight bounds (Q4); intersect is deferred until a caller needs it, and comes as its own interface. |

## Tests

- **`Core\Interaction\HitShapeTests`**: `GetBounds` for each shape at identity, under a 90° rotation and with an `Area` on a 0 × 0 layout; `EmptyShape` is empty.
- **`Behaviors\SelectionGeometryTests`**:
  - `AreaTest_OnAZeroSizedPoseNode_IsMarqueedAndBoundedByItsArea`;
  - `AreaTest_Outline_ContainMarqueeAroundIt_Selects_InsideTheHole_SelectsTheChild`;
  - `AreaTest_Empty_IsNeverMarqueed_AndAddsNoBounds`;
  - `AreaTest_InvalidBounds_AreDropped_AndWarnOnce`;
  - `AreaTest_DoesNotMakeASelectionMovable`;
  - `TryGetItemBounds_IgnoresTheAreaTest`.
- **`Behaviors\SelectionTimingTests`**: `PendingRotatedView_BoundsStayTight` (D3); the existing pan and zoom tests are unchanged.
- **`InteractiveTests`** and **`StyleNodeTests`**: the same set as 18a for `AreaTest` and `SetAreaTest`.
