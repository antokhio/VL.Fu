# Task interaction-18a: Providable hit test

Source: [proposal-hit-and-area-testing.md](../proposals/proposal-hit-and-area-testing.md) §1 cases 1 and 3, §3 `IHitTest`, §5 and §6.1, as decided in its §9 review.
Depends on: none ([task-interaction-02](task-interaction-02-delivery.md), the hit test, is done).

## Goal

A node can replace the test that decides whether a point hits *the node itself* with an `IHitTest`: from a patch through the `SetHitTest` style, from C# also through the direct setter. Children, the siblings behind, hover, press routing and selection keep working as today. Acceptance, a hollow frame:

- a press on the border hits the frame;
- a nested child inside the frame still wins;
- a sibling behind the hole is reachable, for presses and hover;
- a drag over empty background in the hole starts a marquee, unless the frame is a selected item that follows a group move (D3).

Small handles get a forgiving hit target. Marquee coverage and `SelectionBounds` don't change (D4).

## Today

1. **One test, one shape.** `Interactive<TSelf>.TryBuildHitPath` (`Interactive.cs:156-183`) asks the children front to back, inside `ClipArea` when the node clips, and then hits the node itself with `Contains(Layout, local)` (`:178`, half-open at `:410`). `Layout` is `(0, 0, Width, Height)` in the node's own space (`Layoutable.cs:61`), and `local` is the pointer mapped through the inverse of the whole chain.
2. **It is the only point test.** The press route (`NotificationDispatcher.cs:382`), hover (`:470`), `TakePress`, the context menu and `SelectionProvider`'s item press all follow that hit path. No behavior tests the box again, so changing this one line changes them all consistently.
3. **The workarounds fail** (proposal §1 case 1): `PointerEvents.None` skips the subtree (`Interactive.cs:158`); a Layer region returning true only swallows the notification after the walk ended; a 0 × 0 frame loses its border.
4. **Selection is already independent of the hit test:** a node with `PointerEvents.None` is still marqueed (`SelectionGeometryTests.AnItemWithoutPointerEvents_IsNotHit_ButAMarqueeSelectsIt`).

## Design

### 1. `IHitTest` (`VL.Fu\src\Core\Interaction\IHitTest.cs`, `VL.Fu.Core.Interaction`)

```csharp
public interface IHitTest
{
    bool HitTest(RectangleF layout, Vector2 localPoint);
}
```

- `layout` is the node's `Layout`, `(0, 0, Width, Height)`; `localPoint` is in the same space. A shape therefore rotates, scales and pans with the node and its ancestors at no extra cost.
- It is asked only for the node itself, after its children missed, and only when the node is hit-testable (laid out, displayed, not `PointerEvents.None`, not scaled to zero).
- It isn't limited to the node's box: a shape may hit outside it (hit slop). An ancestor that clips still limits its children to its clip area, as today.
- One member, no default interface methods, so a patch implements it on a class or record. Fu doesn't catch exceptions from it, just as it doesn't for a patched behavior's `Notify`.

### 2. `Interactive<TSelf>`

| Change | File |
|---|---|
| `IInteractive`: `IHitTest? HitTest { get; }`, `void SetHitTest(IHitTest? hitTest)`; null means the node's box | `Core\Interaction\Interactive.cs` |
| `_hitTest`, `_styledHitTest`, `_committedHitTest`, mirroring `PointerEvents`: `BeginStyle` resets the staged value to null, `EndStyle` commits it through `SetHitTest` only when it changed, so a value set directly holds until the style changes it. "Changed" compares by reference (D9). `internal void StageHitTest(IHitTest)` | `Core\Interaction\Interactive.cs` |
| `TryBuildHitPath`: `_hitTest is null ? Contains(Layout, local) : _hitTest.HitTest(Layout, new Vector2(local.X, local.Y))`. Unset costs one null check | `Core\Interaction\Interactive.cs` |

### 3. Style

| Part | Shape |
|---|---|
| Record `VL.Fu\src\Core\Styles\HitTestStyle.cs` | `sealed record HitTestStyle(IReadOnlyList<IStyle> Inputs, IHitTest HitTest) : Style<IFuNode>(Inputs)`; `Build` stages it on `Interactive<IFuNode>`. A null `HitTest`, possible only from code, throws `ArgumentNullException`, so the pass skips it. Its equality compares `HitTest` by reference (D9) |
| Node `VL.Fu\src\Styles\SetHitTestNode.cs` | `[ProcessNode(Name = "SetHitTest")] SetHitTestNode : StyleNode`, pin `IHitTest? hitTest = null`, compared by reference (D9). Null means not set here, so an earlier setter or the default, the node's box, holds (D7) |

### 4. Built-in shapes

Immutable `sealed record`s in `VL.Fu\src\Core\Interaction\HitShapes.cs` (`VL.Fu.Core.Interaction`) implementing `IHitTest`; [task-interaction-18b](task-interaction-18b-area-test.md) adds `IAreaTest` to them. `box` is `Area ?? layout`.

| Record | Values | `HitTest` |
|---|---|---|
| `EmptyShape` | none | Always false: the node is never hit itself; its children still are. |
| `RectShape` | `RectangleF? Area`, `float Inflate` | Half-open `box` grown by `Inflate` on every side. A negative `Inflate` shrinks it; nothing is hit once a side reaches 0. With no values it equals the default, so a later `SetHitTest(RectShape)` undoes an earlier shape. |
| `OutlineShape` | `RectangleF? Area`, `float Thickness` | Inside-only (D8): `inner` is `box` shrunk by `Thickness`. Hit inside `box` and not inside `inner`; when `inner` is empty, all of `box` hits. A zero `Thickness` hits nothing. |

The inside-only band matches a Yoga border. Center and Outside alignment, for a Skia stroke centered on the box, is [outline-alignment-issue.md](../issues/outline-alignment-issue.md).

Process nodes in `VL.Fu\src\Shapes\HitShapeNodes.cs`, `VL.Fu.Shapes` (VL: `Fu.Shapes`, O1): `EmptyShape`, `RectShape` and `OutlineShape`. They derive `NodeBase` and cache their output the way `StyleNode` does: a setter changes the output only when a value changed, so an unchanged shape keeps its reference and the style doesn't rebuild. Pins:

- `Optional<RectangleF> area = default`, empty meaning the node's box;
- `float inflate = 0`;
- `float thickness = 1`.

Invalid input is ignored with a warning in the style nodes' wording, and the output is null, so `SetHitTest` passes its inputs through. Invalid means:

- an area that isn't finite or has a negative size;
- an inflate that isn't finite;
- a thickness that isn't finite or is negative.

If the checks are cleaner shared, move `SetValue` and the validators from `StyleNode` into an internal helper without changing `StyleNode`'s members.

### 5. Documentation

- `fu-selection-instructions.md`:
  - §0 and §1: the node itself is hit by its `HitTest` shape, or its box;
  - §4: the "hit box" row;
  - §6: the "hit box itself" row now names `SetHitTest`;
  - §7: point the hit-test half at this task.
- `fu-canvas-instructions.md`:
  - §3: the hit box row;
  - §4: the Outer box can keep a small layout with a larger hit shape.
- `style-instructions.md` §2: a reference-type pin is `T? x = null` without `Optional`, null meaning not set here. `task-render-03` already decided this for `SetImageFilter`, but no node uses it yet.
- `proposal-style-instructions.md` §10 and `summary-core-inheritance.md`: the new style and nodes.

## Decisions

| # | Decision |
|---|---|
| D1 | The hit test is node-local (Q1 A). A shape's sizes are in the node's units. For a border that stays the same number of DIPs on screen, the patch divides by the DIPs per local unit, which it knows because it owns the canvas `View`. In LidarKit's meter-based rig at 1 unit = 100 DIP, that is `thicknessDip / (100 × zoom)`. A new thickness per zoom step only re-runs the style pass; the hit test isn't a Yoga style, so layout isn't dirtied. |
| D2 | `SetHitTest` style and the direct `SetHitTest` setter only; no pin on a behavior (Q2). The direct setter is for C#; patches use the style. |
| D3 | A drag inside `SelectionBounds` is unchanged (Q3): over the hole of a selected frame that follows a group move, it moves the group; otherwise it draws a marquee. A click on the hole clears the selection. |
| D4 | Marquee coverage and `SelectionBounds` still use `Layout`. A contain marquee inside the hole selects the child, not the frame, as today. |
| D5 | Only `EmptyShape`, `RectShape` and `OutlineShape`. Ellipse, diamond and polygon wait for a later task: filled polygons will use even-odd like LidarKit, and stroked polygons wait for a stroke-footprint contract shared by every test. |
| D6 | `OutlineShape`, not the proposal's `FrameShape`: Fu already has the canvas `Frame` and `FrameRegion` nodes and `FrameNotification` (O2). |
| D7 | Null on `SetHitTest` means not set here. To return to the box below an earlier shape, use `RectShape` with no values. |
| D8 | `OutlineShape` is inside-only (O3). Zero thickness means no hit. No `StrokeAlignment` enum or pin yet: [outline-alignment-issue.md](../issues/outline-alignment-issue.md). |
| D9 | A custom `IHitTest` is compared by reference, at the `SetHitTest` pin and when the style commits. A patched class doesn't promise value equality, and the built-in records are cached by their nodes, so an unchanged shape keeps its reference anyway. |
| D10 | The shape nodes are in `Fu.Shapes` (`VL.Fu\src\Shapes\`, O1): they aren't styles, and the same shapes feed `SetAreaTest` in 18b. |

## Resolved questions

| # | Question | Answer |
|---|---|---|
| O1 | Where the shape nodes go | `Fu.Shapes` (D10). |
| O2 | Name of the hollow shape | `OutlineShape` (D6). |
| O3 | `StrokeAlignment` now, or `Inside` only | Inside only (D8); Center and Outside are a follow-up issue. |

## Tests

`VL.Fu.Tests`:

- **`Core\Interaction\HitShapeTests.cs`** (new):
  - `EmptyShape` never hits.
  - `RectShape`: the edges are half-open; `Area` replaces the box; `Inflate` hits outside the box; a negative `Inflate` that empties the box hits nothing.
  - `OutlineShape`: border and hole at their edges; a thickness past half the box is solid; zero thickness hits nothing; an `Area` on a 0 × 0 layout.
- **`InteractiveTests`:**
  - `HitTest_DefaultsToNull`;
  - `SetHitTest_StoresValue`;
  - `Style_CommitsHitTest`: a direct value survives a pass that doesn't touch it, and removing the style returns null;
  - `Style_ComparesHitTestByReference`: two distinct custom tests that are equal by value both commit.
- **`DeliveryTests`:**
  - `HitTest_False_FallsThroughToNodeBehind` (`EmptyShape` on Front gives back, root);
  - `HitTest_False_ChildrenStillHit`;
  - `HitTest_GetsLayoutAndLocalPoint`: a recording `IHitTest` on a translated, rotated node gets `(0, 0, W, H)` and the local point;
  - `OutlineShape_Border_HitsTheFrame_Hole_ReachesTheSiblingBehind_ChildWins`;
  - `RectShape_Inflate_HitsOutsideTheBox`.
- **`DispatcherTests`:** `Hover_OverTheHole_HoversTheNodeBehind`.
- **`Behaviors\HitTestSelectionTests.cs`** (new), a hollow `Selectable` frame:
  - `Drag_InTheHole_StartsAMarquee` (reads `MarqueeRect`);
  - `Click_InTheHole_Clears`;
  - `Drag_InTheHoleOfASelectedMovableFrame_MovesTheGroup` (D3);
  - `Marquee_InTheHole_SelectsTheChildNotTheFrame` (D4);
  - `RectShape_Inflate_ClickOutsideLayoutHits_ButMarqueeAndSelectionBoundsStayOnLayout` (D4): an inflated hit rectangle accepts a click outside `Layout`, a marquee enclosing only `Layout` still selects the item, and `SelectionBounds` stays `Layout`.
- **`StyleNodeTests`:**
  - add `SetHitTest` to `Output_FromConstruction_IsBuilt`;
  - `SetHitTest_WritesValue`;
  - `SetHitTest_Null_PassesInputThrough`;
  - `SetHitTest_ComparesByReference`: the same instance keeps the output, a distinct instance that is equal by value replaces it;
  - a `HitTestStyle` built with null is skipped and the earlier value holds.
- **`Shapes\HitShapeNodeTests.cs`** (new):
  - unchanged pins keep the output reference;
  - each invalid input warns and gives null.

## As built

As designed, with these differences:

- **Files:** the style node is in `Styles\HitTestNodes.cs`, following the `XNodes.cs` naming in `style-instructions.md`, not `SetHitTestNode.cs`. `HitShapes.cs` also holds an internal `HitShapes` helper (`Grow`, which clamps a size at 0, and the half-open `Contains`).
- **Shape nodes:** `EmptyShape` has no setter and always outputs one shared instance; the setters are `SetRectShape(area, inflate)` and `SetOutlineShape(area, thickness)`. The outputs are typed `IHitTest?`, not the concrete records; 18b may widen them when the shapes also implement `IAreaTest`.
- **Validation** stays in the shape nodes, in an internal `ShapeValues` class in `HitShapeNodes.cs`; `StyleNode` is unchanged. The checks run on every call, so the warning stays while the input is invalid, and they stop at the first failure, so `NodeBase.Log` doesn't alternate two messages every frame. The output is rebuilt only when a raw pin changes.
- **Direct setter:** `SetHitTest` is a `[Fragment(Order = PinOrder.HitTest)]` on `Interactive<TSelf>`, an optional `Hit Test` pin on `FuNode` between `Transformation` (0) and `Behaviors` (25), at the new slot `PinOrder.HitTest = 20`. The docs name the style as the usual patch path; the pin is for a shape that belongs to one node.
- **Tests:** 63 new, 818 in all. Differences from the list:
  - the D3 case is one test with a movable and a non-movable row, `Drag_InTheHoleOfASelectedFrame_MovesTheGroupIfItCanMove_ElseStartsAMarquee`;
  - `HitTestSelectionTests.Border_IsTheItem` was added;
  - `HitTest_False_ChildrenStillHit` also checks that the child's press bubbles through the frame (`..._AndBubbleThroughTheNode`);
  - the null `HitTestStyle` test is `InteractiveTests.HitTestStyle_WithoutATest_IsSkipped_AndTheEarlierValueHolds`;
  - the shape-node warnings aren't asserted, since the nodes are sealed and have no `NodeContext` in tests; the tests check the null output instead.
- **Docs:** as listed in Design §5, plus a "Hit shapes" subsection in §1 of `fu-selection-instructions.md`, its `applyTo` and Sources, and the Outer rows in §4 and §7 of `fu-canvas-instructions.md`.
