# Task interaction-21: Polygon interaction

Source: [requirements-vl-fu-polygon-interaction.md](../requirements/requirements-vl-fu-polygon-interaction.md) (LidarKit polygon mask editing, 2026-12-17).
Depends on: [task-interaction-18a](task-interaction-18a-hit-test.md) (`IHitTest`, `EmptyShape`), [task-interaction-18b](task-interaction-18b-area-test.md) (area unchanged without `SetAreaTest`), [task-interaction-20](task-interaction-20-selection-replace-event.md).
Status: **implemented.** See [Q&A and additional acceptance checks](task-interaction-21-polygon-interaction-qa.md) and As built.

## Goal

A patch can edit a polygon that is one selectable, movable item, using generic Fu parts only. Fu knows nothing about polygons, vertices or editing commands.

- **V1:** prove that the host hierarchy works with today's API, and pin it with tests.
- **R1:** a `PolylineHitTest` that hits the segments of a line strip or closed contour within a local tolerance.
- **R2:** `Clickable` learns three things:
  - a modifier filter, where a matching press belongs to the node;
  - the click's local position;
  - a cancel on Escape.

  Together they let Ctrl+click on an edge and Alt+click on a handle stay apart from selection and dragging.

`SelectionProvider`, `Selectable`, `Movable` and `Draggable` don't change.

## Evaluation

This section is the companion evaluation the requirements asked for. For each requirement it separates what already works through public extension points from what needs new Fu work.

### V1. Hierarchy: works today

The hierarchy from the requirement:

```text
Viewport: SelectionProvider
  Rig                                    translated, rotated, zoomed
    Outer: polygon box                   Selectable + Movable, SetHitTest(EmptyShape), no SetAreaTest
      Inner: 0 × 0, at −box.TopLeft      rig-local canvas coordinates
        Outline drawing                  Layer only, not a node
        Edge: 0 × 0 at (0, 0)            SetHitTest(PolylineHitTest), Clickable(Ctrl)
        Handle × n: small, centered      Draggable + Clickable(Alt), later siblings than Edge
```

| Requirement | Today | Evidence |
|---|---|---|
| Outer rejects direct box hits, children still hit | `EmptyShape` hits nothing; children are asked first and still hit | `HitShapes.cs` `EmptyShape`; `TryBuildHitPath` asks children before the node (`Interactive.cs:223-241`) |
| Outer keeps layout for marquee and `SelectionBounds` | Without `SetAreaTest` both use `Layout` | N18b D-rules; `SelectableBehavior.Apply` → `TryGetItemArea` (`SelectableBehavior.cs:242-255`) |
| A plain press on Edge selects and drags Outer | The press bubbles from Edge to Outer. Outer's `Selectable` selects at the press, and its `Movable` drags with the bracket signals. A `Clickable` never claims, so Edge doesn't take the drag | `Forward` gives a node's behaviors an input its children didn't process (`Interactive.cs:374-413`); `OnPressed` (`SelectableBehavior.cs:178-205`); `ClickableBehavior.cs:24` |
| An unselected polygon's empty box passes through | Outer's `EmptyShape` misses and Inner and Edge are 0 × 0, so the press reaches what is behind | as above |
| Selected: a background drag inside the bounds moves the selection, including corners off the contour | Provider group drag: no item press, movable bounds, inside them | `SelectionProvider.cs:414` |
| A vertex drag moves only the handle | Handle's `Draggable` and Outer's `Movable` both ask for a Drag claim; the deeper node wins. No group transaction starts | [behavior-instructions.md §3](../instructions/behavior-instructions.md) |
| Escape cancels a vertex drag | `Draggable` restores zero offset, then false, then the cancel | `GestureBracketTests.Draggable_Escape_WritesZero_ThenFalse_ThenTheCancel` |
| Changing the box while a vertex moves leaves the press-time delta | `Offset` is measured in the parent's space as it was at the press | `DraggableBehavior.cs:28` |
| A handle past the box, with no ancestor clipping it | An ancestor stays on the path when a child overflowing it is hit | `TryBuildHitPath` remarks (`Interactive.cs:199-205`) |

**Gap:** tests only. No V1 test exercises this combination under a rotated and zoomed parent.

### R1. Polyline hit test: new Fu node

`IHitTest` is public, so a patch can implement the polyline test as a VL class today. Fu should still ship it, for three reasons:

- it is generic;
- the math with zero-length segments has edge cases;
- the node needs the reference-stable output that `RectShape` and `OutlineShape` already have.

**Gap:** `PolylineHitTest` record and node (§1).

**Updating points every frame:** a new `IHitTest` reference through the `SetHitTest` style changes the style, and `Stylable.SetStyle` restyles the whole node (`Stylable.cs:47-58`). For a polyline that changes during an edit, connect it to the node's own `HitTest` pin (`Interactive.cs:116-118`, `PinOrder.HitTest`). That pin is a plain field write with no restyle, and the node's output keeps its reference while the values are unchanged.

### R2. Modifier-aware click with position: extend `Clickable`

`Clickable` today (`ClickableBehavior.cs:148-196`):

- it reports no position;
- it accepts any modifiers;
- it returns false at the press, so an ancestor's `Selectable` acts on the press;
- it reports the click as processed on release.

Two consequences:

- **Selected polygon, Ctrl+click on Edge:** Outer's `Selectable` sees nothing at the press. Edge's processed click stops the release from reaching it (`Interactive.cs:374-375`), so the result is already correct. It still lacks the position and the filter: without a filter, a plain click on Edge is also swallowed, so a click there no longer collapses a multi-selection.
- **Unselected polygon, Ctrl+click on Edge:** Outer toggles at the press (`PressAction`, `SelectableBehavior.cs:272-276`), before any release.

**Escape:** v2 §5.4 row 4 says Esc sends `PointerCancel` along the path of every pressed pointer, claimed or not. The code ends only claims (`PointerClaims.cs:238`, `CancelClaims` `:432-441`, tested by `ClaimsTests.UnprocessedEsc_CancelsTheClaims_AndKeepsThePointersPressed`). A `Clickable` press nobody claimed therefore still clicks after Esc.

A VL-patched `IBehavior` could read `FuNotificationSender.WindowToNode`, which is public. It would have to rebuild click recognition, the threshold and the cancel handling, though, so this is Fu work.

**Removal and a winning drag** already cancel a `Clickable` press:

- a removed behavior gets a direct cancel (§5.4 row 6);
- a node cut off the pressed path gets a cancel from `Sweep`;
- when a drag wins, its claim's cancel reaches the press (`OnCancelled`, `ClickableBehavior.cs:200`).

These need tests only.

## Design

### 1. `PolylineHitTest`

Record in `VL.Fu\src\Core\Interaction\PolylineHitTest.cs` (`VL.Fu.Core.Interaction`):

```csharp
public sealed record PolylineHitTest(IReadOnlyList<Vector2> Points, bool Closed, float Tolerance) : IHitTest
```

- `HitTest(layout, p)` ignores `layout`, so it works on a 0 × 0 node. It hits when the distance from `p` to some segment is ≤ `Tolerance`, measured Euclidean in node-local units. The test compares squared distances, so it needs no square root.
- The segments are `Points[i] → Points[i + 1]`. With `Closed` and at least two points, the segment `Points[^1] → Points[0]` is added.
- A zero-length segment, from a repeated point, measures the distance to that point. So a single point hits within `Tolerance` of it.
- An empty list hits nothing. `Closed` never fills the interior.
- `Tolerance` is in the node's units. The host converts a constant DIP tolerance: `toleranceDip / (nodeUnitsToDip × zoom)`, for example `dip / (100 × zoom)` for a rig laid out in meters at 100 DIP per meter. Under non-uniform scale the band is anisotropic on screen. This is documented, not corrected.
- It is a hit test only, not an `IShape` (Q1). Marquee and `SelectionBounds` stay on the item's `Layout`.
- The cost is O(n) per hit query, and hover queries on every move. That is fine for hand-edited contours. Nothing is cached (requirement: no cached hover hit).

Process node `PolylineHitTest` in `VL.Fu\src\Shapes\HitShapeNodes.cs` (`Fu.Shapes`), deriving `NodeBase` like `OutlineShapeNode`:

```csharp
public IHitTest? Output { get; }
public void SetPolylineHitTest(IReadOnlyList<Vector2>? points = null, bool closed = false, float tolerance = 1)
```

- **Reference stability:** the output keeps its reference while `points` match the last captured sequence and `closed` and `tolerance` are unchanged. Compare against the `Spread<Vector2>` snapshot even when the input list reference is unchanged, so in-place edits produce a new output without changing a published shape.
- **Null points** mean empty, which is valid and hits nothing.
- **Invalid input is ignored with a warning, and the output is null**, so `SetHitTest` and the `HitTest` pin leave the test to earlier setters, as with the other shape nodes:
  - a non-finite point coordinate: `Points must be finite, got {p} at {i}. It is ignored.`;
  - a non-finite or negative tolerance, using `ShapeValues.IsNonNegative`.
- The checks run on every call, so the warning stays on the node while the value is invalid.

### 2. `Clickable`: modifiers, position, Escape

| Pin | Order | Behavior |
|---|---|---|
| `SetModifiers(Optional<Keys> modifiers = default)` | `PinOrder.Behavior` | Unset: today's behavior, any modifiers. Set: see D1–D3. Changing it during a press cancels the press |
| `SetOnClickPosition(IChannel<Vector2>? onClickPosition)` | `PinOrder.Behavior` | See D4. Changing it during a press cancels the press, like the other channel setters |

- **D1. Modifier match.** The press is sampled at the press; release modifiers are ignored. It matches when `sample.Modifiers & (Control | Shift | Alt)` equals the set value exactly (Q3), so `Ctrl` doesn't match `Ctrl+Shift`. Setting `Keys.None` matches a press without any of the three.
- **D2. A matching press belongs to the node (Q2).** `Notify` returns true at the press. `Forward` then stops, and Outer's `Selectable` and `Movable` and the provider never see the press. That means no selection at the press, no drag, no marquee and no background click. The other behaviors on the same node still see it (`Interactive.cs:409-411`), so a handle's `Draggable` can still drag on Alt.
  - Its release clicks as today and is processed.
  - A matching press that turns into a drag clicks nothing and moves nothing, unless a behavior on the same node drags (Q6).
  - Without modifiers set, the press is never taken, as today.
- **D3. A press that doesn't match is invisible:** no `IsPressed`, no click, false on both press and release. The ancestors behave exactly as if the `Clickable` weren't there. So a plain click on Edge collapses a multi-selection onto Outer, and a plain drag moves it.
- **D4. Position.** On a click, `OnClickPosition` is written with `force: true` (repeated clicks at one spot each fire), then `OnClick` fires.
  - The value is the press position in the `Clickable` node's own space, the space of its `Layout` and its hit test, mapped with the press-time matrix (Q4).
  - For Edge at (0, 0) under Inner, that is rig-local canvas coordinates.
  - A press whose position can't be mapped (`TryGetPositionInNode` false) clicks without writing a position.
- **D5. Escape (Q5).** A `KeyDownNotification` with `Keys.Escape` cancels a pending press: `IsPressed` turns false and the release won't click.
  - It returns false, so the claims are still cancelled by an Esc nobody processed.
  - It applies to every `Clickable`, filtered or not.
  - Under `_holdUntilUp`, the claim's own cancel handles it as today.

The class summary and remarks are rewritten for D1–D5. The remark "A click never claims the pointer" stays true.

### 3. No change

`SelectionProvider`, `SelectableBehavior`, `MovableBehavior`, `DraggableBehavior`, `Interactive`, `PointerClaims`.

## Questions

| # | Question | Recommendation |
|---|---|---|
| Q1 | Should `PolylineHitTest` be hit-only, or an `IShape` with area = bounds of the points grown by `Tolerance`? | Hit-only. The requirement needs only the point test, Outer keeps `Layout` for selection, and the stroked-area contract was deferred in the N18 review |
| Q2 | Should a set `Modifiers` imply that the node takes the press (D2), or should that be a separate `SetTakesPress` pin? | Implied. A filtered click exists to stand apart from the ancestor's gesture; a filter that still lets the ancestor toggle at the press is useless for R2 |
| Q3 | Match the modifiers exactly or as a subset? | Exactly, on Ctrl/Shift/Alt. Ctrl+Shift on an edge then stays a normal selection gesture |
| Q4 | Position at the press or the release? | At the press. That is the point that passed the hit test, within `Tolerance` of the edge; the release may be up to the threshold (6 DIP) away |
| Q5 | Fix Esc locally in `Clickable` (D5), or in the plumbing so an unprocessed Esc cancels every pressed path as v2 §5.4 row 4 says? | Local now. The plumbing fix also changes the `Selectable` click on a selected item, the provider's background Clear and `ContextMenuProvider`, which is a separate N-task. Record the divergence in an issue |
| Q6 | Is it acceptable that Ctrl+drag starting on Edge does nothing? | Yes. Ctrl is the edit gesture there; dragging the polygon is a plain drag |

## Tests

A change is done when the solution builds and `VL.Fu.Tests` passes. Each requirement bullet maps to at least one test. `[R…]` marks that mapping for QA.

### `Core\Interaction\HitShapeTests.cs`: `PolylineHitTest` math

- `Polyline_HitsWithinTolerance_InclusiveAtTheBoundary_MissesJustOutside` [R1]
- `Polyline_Open_DoesNotHitTheClosingSegment_Closed_Does` [R1]
- `Polyline_Closed_DoesNotHitTheInterior` [R1]
- `Polyline_RepeatedPoints_MeasureToThePoint` [R1]
- `Polyline_SinglePoint_HitsAroundIt_EmptyHitsNothing` [R1]
- `Polyline_IgnoresLayout_HitsOnAZeroSizeBox` [R1]

### `Shapes\HitShapeNodeTests.cs`: the node

- `PolylineNode_KeepsItsOutput_ForAnEqualSequenceInANewList` [R1 docs]
- `PolylineNode_NewOutput_WhenAPointClosedOrToleranceChanges` [R1]
- `PolylineNode_NonFinitePointOrNegativeTolerance_WarnsAndOutputsNull` [R1]
- `PolylineNode_NullPoints_IsEmpty_NotInvalid` [R1]

### `Behaviors\ClickableTests.cs`: the click on its own

- `Modifiers_Unset_ClicksWithAnyModifiers_AndDoesNotTakeThePress`: the regression for existing patches.
- `Modifiers_Set_ExactMatchClicks_SupersetAndPlainDoNot` [R2]
- `Modifiers_SampledAtThePress_ReleaseModifiersIgnored` [R2]
- `UnmatchedPress_NoIsPressed_NoClick_ReturnsFalseOnPressAndRelease` [R2]
- `Click_WritesThePressPositionInNodeSpace_BeforeOnClick` [R2]
- `RepeatedClicksAtOneSpot_WriteThePositionEachTime` [R2]
- `Escape_DuringAPress_ClearsIsPressed_AndTheReleaseDoesNotClick_NextClickWorks` [R2]
- `Escape_IsNotProcessed_SoAClaimElsewhereIsStillCancelled` [R2]
- `NodeRemovedDuringAPress_NoClick_NextClickWorks` [R2]
- `BehaviorRemovedDuringAPress_NoClick` [R2]
- `SwappingOnClickPositionDuringAPress_CancelsIt` [R2]

### `Behaviors\PolygonEditingTests.cs`: new file, the V1 hierarchy

The tests use the hierarchy from the Evaluation in `BehaviorScene`. The Rig is translated and rotated by 30°, with `[DataRow]` zoom 1 and 2.5. The polyline tolerance is converted from 6 DIP by the zoom.

- `PlainPressOnEdge_SelectsOuter_AndDragMovesIt_WithTheBracketSignals` [V1]
- `PlainPressOnEdge_DoesNotClaim_TheEdgeNeverHoldsThePointer` [V1]
- `UnselectedPolygon_PressInTheEmptyBox_PassesThroughToTheBackground` [V1]
- `SelectedPolygon_DragInACornerOffTheContour_MovesTheSelection` [V1]
- `MarqueeAroundOuterLayout_SelectsIt_SelectionBoundsIsOuterLayout` [V1]
- `VertexDrag_MovesOnlyTheHandle_OuterAndGroupUntouched` [V1]
- `VertexDrag_Escape_ReturnsTheOffsetToZero_ThenTheCancel` [V1]
- `VertexDrag_BoxChangesMidDrag_OffsetStaysInThePressTimeSpace` [V1]
- `HandlePastTheBox_IsHit_WithoutAClippingAncestor` [V1]
- `Editing_CtrlClickOnEdge_SelectedPolygon_NoToggleAtPressOrRelease_NoReplacePublished_PositionWritten` [R2]
- `Editing_CtrlClickOnEdge_UnselectedPolygon_NotSelectedAtThePress` [R2]
- `EditingDisabled_CtrlClickOnEdge_UnselectedPolygon_TogglesAtThePress` [R2]
- `Editing_PlainClickOnEdge_MultiSelection_CollapsesToOuter` [R2 unmatched]
- `Editing_AltClickOnHandle_WritesThePosition_DoesNotDrag` [R2]
- `Editing_AltDragOnHandle_DragsTheHandle_NoClick` [R2 drag wins]
- `HandleOverEdge_HandleWins` [R2]

`EditingDisabled` means the host disabled the `Clickable`s (`SetEnabled(false)`).

## Docs

- `.github/instructions/behavior-instructions.md`: the `Clickable` rules (D1–D5) and press ownership by a filtered click.
- `.github/instructions/fu-selection-instructions.md`: a short section "Editing inside an item", covering the V1 pattern:
  - `EmptyShape` on the item;
  - a 0 × 0 contour child;
  - handles as later siblings;
  - the per-frame `HitTest` pin.
- `IHitTest` summary and `HitShapeNodes.cs`: mention `PolylineHitTest`.
- [requirements-vl-fu-polygon-interaction.md](../requirements/requirements-vl-fu-polygon-interaction.md): a status line pointing here.
- `.github/issues/escape-unclaimed-press-issue.md`: new, for the v2 §5.4 row 4 divergence (Q5).

## Gamma smoke check (manual, no `.vl` edits by the agent)

1. Build a rig with a few polygons from the hierarchy above. Feed the Edge from `PolylineHitTest` through the node's `HitTest` pin, with `Closed` on and the tolerance converted from DIP by the zoom.
2. Hover the contour, a corner off the contour, and the hole of an unselected polygon. Only the contour hovers Outer, and the hole reaches what is behind.
3. Plain-drag the edge: the polygon selects and moves, and undo records one move.
4. With it selected, drag a corner off the contour: the selection moves.
5. Drag a vertex while the box re-fits: the handle follows the pointer without jumping. Press Esc mid-drag: it snaps back.
6. Ctrl+click the edge: a vertex is inserted at the click, and the selection doesn't toggle. Disable editing and Ctrl+click an unselected polygon: it toggles into the selection.
7. Alt+click a vertex: the host removes it. Alt+drag it: it moves, and nothing is removed.
8. Zoom in and out: the edge tolerance stays the same on screen.

## Out of scope

- Polygon area, contour-based marquee, interior fill hit.
- Vertex selection or marquee.
- Segment index in the click payload.
- DIP conversion inside Fu.
- The plumbing Esc fix (Q5 follow-up).
- Selection cycling.

## As built

The code follows the Design. Where the build differs from the plan or pinned something the plan left open:

- **Test scene.** `BehaviorScene.ReplaceChild(parent, index, box)` is new: it puts a fresh node at one index and keeps the other children, which the handle-lifetime checks need.
- **Extra tests.**
  - `HitShapeNodeTests.PolylineNode_PointEditedInTheSameList_GivesANewOutput_ThePreviousOneKeepsItsPoints` pins the Spread snapshot: a list edited in place gives a new output, and the old record keeps its points.
  - `PolygonEditingTests` carries the four QA checks: `EditingEnabledMidGesture_ThatGestureDoesNotClick_TheNextOneDoes`, `CtrlDragOnEdge_DoesNothing_ThePressClears_AndTheNextPlainClickWorks`, and the handle lifetime split into `HandleReplacedDuringAPress_NeitherClicks_ANewGestureDoes` and `HandleReplacedDuringADrag_TheOriginalIsCancelled_TheReplacementGetsNothing_ANewDragWorks`.
  - Each `PolygonEditingTests` case runs at zoom 1 and 2.5.
- **Findings pinned by the tests, no code change.**
  - Dragging a single selected polygon is a group move: under an enabled provider a selected item always starts `GroupTransaction`. The bracket is the provider's `IsManipulating`, `OnManipulationStart` and `OnManipulationEnd`; Outer's own `IsMoving` and `OnMove*` don't fire.
  - A plain press on an unselected polygon publishes N20's Replace at the press, after `Selected` and before `Manipulating`.
  - Under a drag claim on the same node, an Escape ends the `Clickable` press at once, before the claim is cancelled.
  - A handle replaced at the same index cancels the original `Draggable` at the next `Frame()` (Offset 0, `IsDragging` false, then `OnDragCancel`); the replacement gets nothing until a new press.
- **Docs.** Q5's divergence is recorded in [escape-unclaimed-press-issue.md](../issues/escape-unclaimed-press-issue.md). The editing pattern is "Editing inside an item" in the selection guide.
- **Result.** The solution builds and `VL.Fu.Tests` passes: 946 tests, none failed.
