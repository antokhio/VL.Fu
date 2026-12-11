# Task interaction-18b: Providable area test (optional)

Source: [proposal-hit-and-area-testing.md](../proposals/proposal-hit-and-area-testing.md) §1 cases 2 and 4, §3 `IAreaTest`, §6.2, as decided in its §9 review.
Depends on: [task-interaction-17](task-interaction-17-selection-maintenance.md), [task-interaction-18a](task-interaction-18a-hit-test.md).

Optional: no patch needs it yet. Cut so the 18a shapes are designed with it in mind. Approved with D3 deferred. Done; see As built.

## Goal

A node can give one `IAreaTest` that both selection paths use: marquee coverage (`CollectItems`) and `SelectionBounds` (`CollectBounds`). A 0 × 0 or 16 × 16 pose node gets the geometric bounds of what it stands for without a larger layout box blocking clicks, and a rotated shape gets tight bounds rather than the box of a box. Without an area test nothing changes.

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

- `layout` is the node's `Layout`, as for `IHitTest`. The result is the tight axis-aligned bounds of the node's geometry after mapping it from the node's own space by `localToTarget`.
- **Empty** means the node has no area: it adds no `SelectionBounds` and a marquee never covers it. It stays an item, though, so a click that its hit test lets through still selects it, and a background click still clears it (D5).
- **Contain only** (Q4): a rectangular marquee contains a shape exactly when it contains the shape's tight bounds, so `Covered` keeps comparing rectangles and `SelectionItem` doesn't change. No `AreaTestMode` and no `TestArea`. An intersect test, if a caller ever needs one, comes as a second interface that Fu checks for, because a member added to `IAreaTest` later would break every patched implementation.
- `Optional` rather than `bool` with an `out` parameter, to suit a patch and the facade rule; Stride `Matrix` (`MatrixExtensions.ToMatrix`) like the other facade matrices.
- Fu doesn't catch exceptions thrown from it, as for `IHitTest`.

### 2. `Interactive<TSelf>` and style

The same shape as 18a §2 and §3, compared by reference at the pin, in the record and at the commit (18a D9):

- `IInteractive.AreaTest` and `SetAreaTest`, staged and committed like `HitTest`; the setter is an optional `Area Test` pin on `FuNode` after `Hit Test`, at `PinOrder.AreaTest = 21`;
- the `AreaTestStyle` record, which throws on a null test so the pass skips it;
- a `SetAreaTest` node in `Styles\AreaTestNodes.cs` with an `IAreaTest? areaTest = null` pin; null means not set here.

One strategy per node (D1). No pin on `Selectable` or any other behavior.

### 3. Selection

| Change | File |
|---|---|
| New `public bool TryGetItemArea(out RectangleF bounds)`. With no `AreaTest`, it is `TryGetItemBounds(out bounds)`, today's path. Otherwise it returns `AreaTest.GetBounds(Layout, itemToProvider.ToMatrix())`; an empty result returns false, and one that isn't finite or has a negative size returns false and marks the collection invalid | `Behaviors\SelectionNotification.cs` |
| `Offer` and `SelectableBehavior`'s `CollectBounds` use `TryGetItemArea`. An item without an area is offered with no bounds, as a node scaled to zero is today. `IncludeBounds(own, FollowsGroup(node))` is unchanged, so a custom area never makes a selection movable on its own | `Behaviors\SelectionNotification.cs`, `Behaviors\SelectableBehavior.cs` |
| The items collection tracks invalid areas like the bounds accumulator. The provider throttles each path on its own (D6): warn once, re-arm only after a complete pass of *that* path without invalid bounds. A clean bounds pass during a marquee doesn't re-arm the marquee's warning | `Behaviors\SelectionNotification.cs`, `Behaviors\SelectionProvider.cs` |
| Both `TryGetItemBounds` overloads keep their meaning: they map the layout box or a local rectangle, never the area test (D2) | none |
| `RefreshBounds` is unchanged: a pending view's bounds are still collected in the content's space and their union mapped by `contentToNode` (D3) | none |

### 4. Shapes

The 18a records implement `IAreaTest` too, through a common `IShape : IHitTest, IAreaTest`, so one shape can feed both styles (D7). Each maps its geometry's corners through `localToTarget` and returns their bounds. A shape that hits nothing has no area:

| Record | `GetBounds` |
|---|---|
| `EmptyShape` | Empty. |
| `RectShape` | `box` grown by `Inflate`; empty once a side reaches 0. For a hit slop that the selection shouldn't see, wire the shape to `SetHitTest` only. |
| `OutlineShape` | `box`; the hole doesn't matter under contain. Empty with a zero `Thickness` or an empty `box`. |

Values that aren't finite pass through as bounds that aren't finite, so the provider warns about a broken shape built in code; the shape nodes already reject them.

The shape nodes output `IShape?` instead of `IHitTest?`.

### 5. Documentation

- `fu-selection-instructions.md`:
  - §0, §2 "Item geometry", §3;
  - §4: one row per path;
  - §6: the `SetAreaTest` row, and when to use `TryGetItemArea` rather than `TryGetItemBounds`;
  - §7, and that bounds aren't guaranteed tight while a rotated view is pending (D3).
- `fu-canvas-instructions.md` §4: a pose node with a small layout can be selected by its geometry.
- `style-instructions.md` naming list, `proposal-style-instructions.md` §10 and `summary-core-inheritance.md`: the new style, pin order and `IShape`.

## Decisions

| # | Decision |
|---|---|
| D1 | One area strategy per node, from `SetAreaTest` or the setter, used by both collection paths. No `Selectable` pin and no per-offer area (Q2): an override per offer could give the marquee one shape and the outline another, and would leave open which one wins when a node offers one channel twice (N17 D3). |
| D2 | `TryGetItemBounds` stays a layout/local-rectangle mapper. A patched item that wants the node's area calls `TryGetItemArea`. |
| D3 | **Deferred.** Pending-view timing is unchanged: bounds are tight for pan and zoom, the only views canvas gestures produce, but not guaranteed tight while a view the patch rotated is pending. The follow-up, [pending-view-bounds-issue.md](../issues/pending-view-bounds-issue.md), measures in the predicted space and tests a 45° view and a fixed sibling outside the canvas content. |
| D4 | Contain only, through tight bounds (Q4); intersect is deferred until a caller needs it, and comes as its own interface. |
| D5 | An empty area drops the item's bounds, not the item: it is offered with no bounds, so the marquee skips it, `SelectionBounds` leaves it out, and a click or a background click still selects or clears it. |
| D6 | Invalid bounds are dropped on both paths and warned about per provider and per path, so a clean bounds pass every frame can't re-arm a warning the marquee's item passes keep raising. |
| D7 | `IShape : IHitTest, IAreaTest` is the output type of the shape nodes, so one shape connects to both styles and a patch can still switch between shapes. A patched class implements either interface alone. |

## Tests

- **`Core\Interaction\HitShapeTests`**: `GetBounds` for each shape at identity, under a 90° rotation and with an `Area` on a 0 × 0 layout; `EmptyShape`, a zero-thickness outline and a rectangle shrunk to zero are empty; a NaN value gives bounds that aren't finite.
- **`Behaviors\AreaTestSelectionTests`** (new):
  - `AreaTest_ReplacesTheBox_ForMarqueeAndSelectionBounds`;
  - `AreaTest_OnAZeroSizedNode_IsMarqueedAndBoundedByItsArea`;
  - `AreaTest_GetsLayoutAndTheItemToProviderMatrix`;
  - `AreaTest_Empty_IsNeverMarqueed_AndAddsNoBounds_ButAClickSelectsAndABackgroundClickClears`, for `EmptyShape`, a zero-thickness outline and a rectangle shrunk to zero;
  - `AreaTest_DoesNotChangeTheHitTest`;
  - `AreaTest_DoesNotMakeASelectionMovable` (movable and not);
  - `AreaTest_InvalidBounds_OnASelectedItem_AreDropped_AndWarnOnce`;
  - `AreaTest_InvalidBounds_OnAnUnselectedItem_WarnOnceAcrossMarqueeUpdates`: clean bounds passes between the updates don't re-arm it; a clean item pass does.
- **`Behaviors\SelectionGeometryTests`**: `TryGetItemBounds_IgnoresTheAreaTest_TryGetItemAreaUsesIt`.
- **`InteractiveTests`** and **`StyleNodeTests`**: the same set as 18a for `AreaTest` and `SetAreaTest`.
- **`Shapes\HitShapeNodeTests`**: the outputs are `IShape`.

## As built

As designed, with these differences:

- **Bounds mapping:** the shapes share an internal `HitShapes.MapBounds(rect, matrix)`, which maps the four corners and takes
  `MathF.Min` and `Max`, not `SKMatrix.MapRect`, so a NaN reaches the provider's invalid-bounds check. A rectangle with a side of
  0 or less is empty before it is mapped.
- **Direct setter:** `SetAreaTest` is a `[Fragment(Order = PinOrder.AreaTest)]` on `Interactive<TSelf>`, an optional
  `Area Test` pin on `FuNode` right after `Hit Test`, at the new slot `PinOrder.AreaTest = 21`. It is a node pin like
  `Hit Test`, not a behavior pin.
- **Selection:** `SelectionNotification` holds the marquee items in a small accumulator with its own invalid flag, as the bounds
  already had; `TryGetItemArea` marks whichever is collecting. `TryGetItemBounds(RectangleF, out)` and `TryGetItemArea` share a
  private item-to-provider matrix, so `TryGetItemBounds` is unchanged.
- **Warnings:** `SelectionProvider.WarnAboutInvalidBounds(invalid, ref warned)` keeps one flag per path, with the same message.
  Tests read `InvalidBoundsWarnings` and the new internal `InvalidItemBoundsWarnings`.
- **A 0 × 0 node without an area** keeps the existing box path: its zero-size box can still be covered by a marquee around that
  point. Only a shape treats a zero-size rectangle as empty.
- **Tests:** 27 new, 845 in all. Differences from the list:
  - the test that one shape node feeds both styles is `StyleNodeTests.SetHitTestAndSetAreaTest_OneShapeNodeFeedsBoth`, and
    `InteractiveTests.Style_OneShapeForBothTests_RemovingTheAreaTestKeepsTheHitTest` was added;
  - `HitShapeNodeTests` is unchanged: the `IShape` output type is checked by the compiler, by the tests that pass a node's
    output to `SetAreaTest`;
  - checked by mutation: pointing the marquee path at the bounds path's warning flag makes
    `AreaTest_InvalidBounds_OnAnUnselectedItem_WarnOnceAcrossMarqueeUpdates` see 5 warnings instead of 1.
- **Docs:** as listed in Design §5, plus a §2 "Area tests" subsection in `fu-selection-instructions.md`, its spaces, overrides,
  gaps and Sources, where the line numbers are brought up to date; the Outer notes in `fu-canvas-instructions.md`, whose
  `Interactive.cs` ranges were stale; and the status of the proposal.