# VL.Fu Polygon Interaction Investigation Report

**Target audience:** LidarKit planning and implementation agents  
**Scope:** Architectural investigation of the current `VL.Fu` interaction pipeline (`VL.Fu` & `VL.Fu.Tests`), with no modifications to Fu.  
**Status:** Verified against current `VL.Fu` C# source and `VL.Fu.Tests` MSTest suite.

---

## Executive Summary

1. **Custom polygon hit testing and area testing are already supported externally** via `IHitTest` and `IAreaTest` (`SetHitTest` / `SetAreaTest` style nodes or direct `FuNode` pins). A custom `IHitTest` can test arbitrary polygon edges in the node's local space, accept hits outside `Layout` (even on a `0 × 0` node), and implement screen-constant edge tolerance if the consumer supplies the current scale/tolerance.
2. **However, `IHitTest.HitTest` only returns `bool`**, not a nearest segment index or projected point. Those must be computed in a custom `IBehavior` from `FuNotificationSender.MapFromPixels` when handling the gesture.
3. **Dedicated polygon interaction node inside `Inner` (Alternative B) vs `Outer` (Alternative A):**
   - Putting `Selectable`, `IHitTest`, `IAreaTest`, and `Movable` on `Outer` (Alternative A) keeps `Movable.Position` in `Outer`'s parent space (`Rig` / `World`), matching existing Rig items, **provided** `Outer`'s `HitTest`/`AreaTest` accounts for `Outer`'s box offset (or `Outer` is `0 × 0` with default `(0, 0)` anchor/origin).
   - Putting a dedicated `0 × 0` polygon interaction node inside `Inner` (Alternative B) places `HitTest` and `AreaTest` directly in `Inner`'s local geometry space `(0, 0)`, which is cleaner for polygon geometry and `Ctrl+click` edge math, **but** `Movable.Position` on a child of `Inner` is in `Inner` space rather than `Outer`'s parent space. Both options are viable; the recommended wiring below shows how to get the best of both.
4. **Nested vertex `Draggable` inside `Selectable`/`Movable` polygon works reliably:** Both `Draggable` (child) and `Movable` (parent) request `GestureKind.Drag` on the same move past threshold; `PointerClaims.Resolve` grants the **innermost** (deepest-first) request (`VertexHandle.Draggable`) and cancels `Polygon.Movable` and `Polygon.Selectable`'s pending click.
5. **Axis-aligned `SelectionBounds` drag hazard (verified):** If `Polygon` is selected and has `MovableBehavior`, pressing **outside** the polygon's contour but **inside** its axis-aligned `SelectionBounds` **will start group movement** via `SelectionProvider`. This can be avoided without modifying Fu either by using `DraggableBehavior` instead of `MovableBehavior` on the polygon, or by replacing `SelectableBehavior` with a custom selection behavior that passes `movable: false` to `SelectionNotification.IncludeBounds`.
6. **Modifier-click (`Ctrl+click` edge insert, `Alt+click` vertex remove):** `ClickableBehavior` does not expose `ModifierKeys` or local click position, and sibling behaviors on the same node all receive notifications even if one returns `true`. A small external `IBehavior` (e.g., on a child node or `Layer`, or with `ModifierKeys` filtering) returning `true` on `MouseUp` will consume the modified click and prevent `Polygon`'s `SelectableBehavior` from toggling selection on `Ctrl+click` or collapsing selection on `Alt+click`.

---

## 1. Custom Hit Testing

### 1.1 Exact Interfaces, Methods, and Types

- **`IHitTest`** (`VL.Fu/src/Core/Interaction/IHitTest.cs:14-23`):
  ```csharp
  public interface IHitTest
  {
      bool HitTest(RectangleF layout, Vector2 localPoint);
  }
  ```
- **`IAreaTest`** (`VL.Fu/src/Core/Interaction/IAreaTest.cs:14-28`):
  ```csharp
  public interface IAreaTest
  {
      Optional<RectangleF> GetBounds(RectangleF layout, Matrix localToTarget);
  }
  ```
- **`IShape`** (`VL.Fu/src/Core/Interaction/HitShapes.cs:14`):
  ```csharp
  public interface IShape : IHitTest, IAreaTest { }
  ```
  Built-in shapes: `EmptyShape`, `RectShape`, `OutlineShape` (`HitShapes.cs:20-73`).
- **Style records and nodes:**
  - `HitTestStyle(IReadOnlyList<IStyle> Inputs, IHitTest HitTest)` (`VL.Fu/src/Core/Styles/HitTestStyle.cs:16`)
  - `SetHitTestNode` (`[ProcessNode(Name = "SetHitTest")]`, `VL.Fu/src/Styles/HitTestNodes.cs:19`)
  - `AreaTestStyle(IReadOnlyList<IStyle> Inputs, IAreaTest AreaTest)` (`VL.Fu/src/Core/Styles/AreaTestStyle.cs`)
  - `SetAreaTestNode` (`[ProcessNode(Name = "SetAreaTest")]`, `VL.Fu/src/Styles/AreaTestNodes.cs:19`)
- **Direct node pins** on `Interactive<TSelf>` (`VL.Fu/src/Core/Interaction/Interactive.cs:111-120`):
  - `SetHitTest([Pin(Visibility = PinVisibility.Optional)] IHitTest? hitTest)`
  - `SetAreaTest([Pin(Visibility = PinVisibility.Optional)] IAreaTest? areaTest)`

### 1.2 Coordinate Space & Relationship to Layout and Transformations

In `Interactive<TSelf>.TryBuildHitPath(Vector2 position, SKMatrix parentToWindow, List<IInteractive> path)` (`Interactive.cs:207-245`):
1. Nodes that are `!HasLayout || !IsDisplayed || _pointerEvents == PointerEvents.None` are skipped with their entire subtree.
2. `nodeToWindow = parentToWindow.PreConcat(LocalTransformation)` is computed and inverted to `windowToNode`. Scaled-to-zero nodes (`!TryInvert`) are skipped.
3. `local = windowToNode.MapPoint(position.X, position.Y)` transforms the window-pixel pointer into **the node's own local space** (where `(0, 0)` is the node's layout top-left corner, rotated, scaled, and panned by all ancestors' `LocalTransformation`s including `Viewport`, `World`/`View`, `Outer`, and this node itself).
4. Children are tested **front-to-back** (`OrderedChildren` from `Count - 1` down to `0`), **only if** `ClipArea is not { } clip || Contains(clip, local)`. The first child hit wins and ends the search.
5. Otherwise, the node itself is tested (`Interactive.cs:238-241`):
   ```csharp
   if (
       _hitTest is null
           ? Contains(Layout, local)
           : _hitTest.HitTest(Layout, new Vector2(local.X, local.Y))
   )
       return true;
   ```
   where `Layout` is `(0, 0, Width, Height)` (`Layoutable.cs:61`).

### 1.3 Capabilities & Constraints for Polygon Edge Testing

- **Arbitrary polygon edges:** **Yes.** `IHitTest.HitTest(layout, localPoint)` can run any point-to-polyline/polygon distance test in local space.
- **Hits outside layout bounds:** **Yes.** `TryBuildHitPath` does not pre-filter `localPoint` against `Layout` when `_hitTest` is non-null. Even a `0 × 0` node is hit if its `IHitTest` returns `true` (verified by `IHitTest.cs` remarks and `HitTestSelectionTests.RectShape_Inflate_ClickOutsideLayoutHits_ButMarqueeAndSelectionBoundsStayOnLayout`). The only spatial clamp is an ancestor's `Overflow != Visible` (`ClipArea`).
- **Screen-constant edge tolerance:** **Possible, with external scale input.** `IHitTest.HitTest` does not receive `windowToNode`, `Scaling`, or `Zoom`. The consumer must convert the desired DIP tolerance into the node's local units (e.g., `toleranceDip / totalScaleInNode`, just as `OutlineShape` uses `thicknessDip / (100 * zoom)` per `.github/instructions/fu-selection-instructions.md` §1) and pass it to the `IHitTest` instance.
  - *Note on reference equality:* `SetHitTestNode` (`HitTestNodes.cs:29`), `HitTestStyle.Equals` (`HitTestStyle.cs:29`), and `Interactive.EndStyle` (`Interactive.cs:289`) all compare `IHitTest` by **`ReferenceEquals`**. Reconstructing a new `IHitTest` instance every frame will rebuild the style every frame; prefer updating a mutable tolerance/geometry field on a stable instance or only recreating when zoom/vertices actually change.
- **Returning extra data (nearest segment index / projected point):** **Not supported by `IHitTest`.** `HitTest` returns only `bool`, and `TryBuildHitPath` carries no hit payload. Any nearest-edge index or projected point must be computed by the receiving behavior using `FuNotificationSender.MapFromPixels(notification)` (`FuNotificationSender.cs:96`).
- **Purity vs mutable state:** Fu does not enforce purity, but `TryBuildHitPath` is invoked on every pointer move (hover tracking in `NotificationDispatcher.UpdateHover`), wheel, and press. Keeping `IHitTest` pure and computing edge index/projection in the behavior at the exact `Down`/`Click` event avoids stale-state bugs.

### 1.4 How an External Consumer Supplies It

Implement `IHitTest` (and `IAreaTest` / `IShape` for marquee and bounds) in C# or as a VL class, and connect it to `SetHitTest` (style node or `FuNode` optional pin) and `SetAreaTest`.

---

## 2. Shape Selection and Movement (Alternative A vs Alternative B)

### Alternative A: Custom `HitTest` (+ `AreaTest`) on `Outer`, plain drawing layer in `Inner`

- **Selection & Movement:** `SelectableBehavior` and `MovableBehavior` remain on `Outer`. `Movable.Position` is in `Outer`'s parent space (`Rig` item or `World`), matching all other Rig items and participating in `GroupTransaction` cleanly.
- **Coordinate Conversion:** `Outer`'s `IHitTest` receives `localPoint` in `Outer`'s space.
  - If `Outer` has a non-zero box `(w, h)` with `Anchor (Ratio) (0.5, 0.5)` and/or counter-scaling `Scaling(1/zoom)` (as in `.github/instructions/fu-canvas-instructions.md` §4), `Outer`'s `(0, 0)` is **not** `Inner`'s `(0, 0)` and `Outer`'s scale differs from `Inner`'s. The `IHitTest` / `IAreaTest` on `Outer` would have to apply the `Outer ↔ Inner` offset/scale.
  - If `Outer` is `0 × 0` with default `(0, 0)` anchor and `(0, 0)` origin (no counter-scale), `Outer`'s local space **is** `Inner`'s local space, and `SetHitTest` + `SetAreaTest` on `Outer` work directly in polygon coordinates.
- **Pointer Targeting:** `Inner` (`0 × 0`, no `HitTest`) is never hit itself. Vertex handles inside `Inner` are children of `Outer`, so they are tested **before** `Outer`'s `IHitTest` and win automatically when under the pointer.

### Alternative B: Dedicated polygon interaction node inside `Inner`

- **Coordinate Conversion:** The polygon node sits inside `Inner` (`SetPositionType Absolute`, `SetSize (0, 0)`), so its local space is **guaranteed** to be `Inner`'s geometry space `(0, 0)` regardless of how `Outer` is styled or counter-scaled.
- **Selection & Movement:**
  - If `SelectableBehavior` is moved from `Outer` to the dedicated polygon node inside `Inner`, `Outer` must **not** also have `SelectableBehavior` (otherwise they become nested selectables under the same `SelectionProvider`, where only the inner one selects).
  - If `MovableBehavior` is placed on the dedicated node inside `Inner`, `Movable.Position` is measured in **`Inner` space** (its parent), not `World` space. Moving `Outer` from a channel driven in `Inner` space requires transforming the delta by `Outer`'s rotation/scale, or keeping `MovableBehavior` on `Outer` while putting `IHitTest`/`IAreaTest` on `Outer` (or forwarding).
- **Pointer Targeting:** If vertex handles are siblings of the polygon node inside `Inner`, place vertex handles **after** the polygon node in `Inner.Children` so they are hit-tested first (`OrderedChildren` is traversed back-to-front, `Interactive.cs:224`).

### Assessment

- **If `Outer` can be `0 × 0` (no counter-scale on `Outer`)**: **Alternative A** is simpler and fits Fu's existing `Movable` + `Selectable` + `GroupTransaction` architecture best, because `Movable.Position` stays in `Outer`'s parent space and `Outer`'s local space equals `Inner`'s space.
- **If `Outer` has a separate bounding-frame size or counter-scale**: Either transform the `HitTest`/`AreaTest` point by `Outer ↔ Inner` on `Outer` (Alternative A), or put `Selectable` + `HitTest` + `AreaTest` + `EdgeClick` on a dedicated `0 × 0` node inside `Inner` (Alternative B) and handle polygon translation in `Inner` space (or via `Draggable` consumed by Core).

---

## 3. Nested Gesture Arbitration

Assume `VertexHandle` (child, with `DraggableBehavior`, no `SelectableBehavior`) is inside `Polygon` (parent, with `SelectableBehavior` and `MovableBehavior`), inside `Viewport` (`SelectionProvider`), and `Polygon` is currently selected.

### Exact Callback and Claim Sequence (Dragging a Vertex)

1. **`MouseDownNotification` on `VertexHandle`:**
   - `PointerClaims.Choose` -> `PointerRouteChoice.Hit` (`PointerClaims.cs:117`).
   - `Interactive.TryBuildHitPath` visits `Viewport → ... → Polygon → Inner → VertexHandle`. `VertexHandle` is hit first -> `Path = [Viewport, ..., Polygon, Inner, VertexHandle]`.
   - `Interactive.Forward` delivers deepest-first (`Interactive.cs:355-419`):
     - `VertexHandle.DraggableBehavior`: `DragPhase.Pressed` (freezes `WindowToParent` = window-to-`Inner`), returns `false`.
     - `Polygon.SelectableBehavior`: `OnPressed` (`SelectableBehavior.cs:178`) calls `provider.NoteItemPress(Mouse, marquee: false)`. Because `_selectedAtPress == true`, it does **not** change selection; it waits for click. Returns `false`.
     - `Polygon.MovableBehavior`: `DragPhase.Pressed`, records `_positionAtPress`, returns `false`.
     - `Viewport.SelectionProvider`: `TakeItemPress` sees `itemPress == true, marqueeFromItem == false` -> returns `false` (`SelectionProvider.cs:393-395`).
   - `PointerClaims.AfterPass` records `PressedPointer` with `Path`.

2. **`MouseMoveNotification` past threshold (default 4 DIP):**
   - `PointerClaims.Choose` -> `PointerRouteChoice.Recorded` along `Path`.
   - `Interactive.Forward` delivers deepest-first:
     - `VertexHandle.DraggableBehavior`: `DragPhase.Started` -> calls `notification.RequestPointerCapture(this, GestureKind.Drag)` (`DraggableBehavior.cs:223`), returns `false`.
     - `Polygon.SelectableBehavior`: still `Pressed` (click threshold is 6 DIP) or `Slipped` (>= 6 DIP), returns `false`.
     - `Polygon.MovableBehavior`: `DragPhase.Started` -> calls `notification.RequestPointerCapture(this, GestureKind.Drag)` (`MovableBehavior.cs:270`), returns `false`.
   - `PointerClaims.Resolve` (`PointerClaims.cs:402-460`) processes `GestureKind.Drag` requests in pass order (deepest-first):
     - `VertexHandle.DraggableBehavior` is first -> **granted** `PointerClaim(VertexHandle, Drag, [Mouse], Draggable)`.
     - `Polygon.MovableBehavior` is second -> **rejected** because `ClaimOf(Mouse)` already has `Kind == Drag >= Drag` (`PointerClaims.cs:447`).
   - Queued passes drain:
     - **Cancel pass:** `PointerCancelNotification(Mouse, claim)` is sent along `Path`:
       - `VertexHandle.Draggable`: `cancel.IsMember(this)` is `true` -> keeps going.
       - `Polygon.Selectable`: `cancel.IsMember(this)` is `false` -> `_click.Cancel()`. **Selection cannot change.**
       - `Polygon.Movable`: `cancel.IsMember(this)` is `false`, `_granted == false`, `SparesPending(Drag) == false` -> `Reset(owesRelease: false)` -> `_drag.Cancel()`. **Polygon/group movement cannot start.**
     - **Capture pass:** `PointerCaptureNotification(Mouse, claim, [VertexHandle.Draggable])` is sent to `VertexHandle` (`RouteKind.Target`):
       - `VertexHandle.Draggable.OnGranted` sets `_granted = true`, opens `GestureBracket` (`IsDragging = true`, `OnDragStart` fires), writes `Offset`.

3. **Subsequent `MouseMoveNotification`s:**
   - `PointerClaims.Choose` -> `PointerRouteChoice.Claim` (`VertexHandle` only). `Polygon` and `Viewport` do not receive these moves.
   - `VertexHandle.Draggable` writes `Offset` in `Inner` space (frozen at press) and returns `true`.

4. **Release (`MouseUpNotification`):**
   - Delivered only to `VertexHandle` (`PointerRouteChoice.Claim`).
   - `VertexHandle.Draggable`: `DragPhase.Ended`, writes final `Offset`, closes `GestureBracket` (`IsDragging = false`, `OnDragEnd` fires), returns `true`.
   - `PointerClaims.AfterPass` removes `PressedPointer`, sends `PointerCancelNotification` along `Path`, and ends `claim`.

5. **Escape (`KeyDownNotification { KeyCode: Keys.Escape }`):**
   - If unhandled by any behavior, `PointerClaims.AfterPass` (`PointerClaims.cs:245-246`) calls `CancelClaims`, ending `claim` and sending `PointerCancelNotification(Mouse, null)` along `Path`.
   - `VertexHandle.Draggable.OnCancelled` resets: writes `Vector2.Zero` to `Offset`, closes `GestureBracket` (`IsDragging = false`, `OnDragCancel` fires; `OnDragEnd` does **not** fire), and cancels `_drag`.

6. **Child removed during manipulation:**
   - On the next `Render` (`Interactive.OnRenderingAsRoot` -> `_dispatcher?.Sweep()`) or before the next external notification (`NotificationDispatcher.Run`), `PointerClaims.Sweep` (`PointerClaims.cs:294-339`) detects `VertexHandle` is no longer reachable from `root`, ends the claim, and sends `PointerCancelNotification` along the snapshot of `Path` (even though `VertexHandle` is detached). `VertexHandle.Draggable` writes `Vector2.Zero`, `IsDragging = false`, and fires `OnDragCancel` (verified by `ClaimsTests.ClaimNodeLeaving_EndsTheClaim_WithACancelAlongTheWholePath` and `DraggableTests.Removing_TheBehavior_DuringADrag_WritesTheIdleFacts`).

### Summary of Guarantees

- **Does the vertex reliably take priority over its parent?** Yes, deepest-first delivery + pass-order claim resolution guarantees the child wins `Drag` over the parent's `Movable`.
- **Can a vertex drag accidentally initiate polygon or group movement?** No.
- **Can selection change during vertex manipulation?** No; `Polygon.Selectable`'s click is cancelled when `VertexHandle` wins the claim. (Note: if the user *plain-clicks* a vertex handle without moving past 4 DIP, `MouseUp` bubbles to `Polygon.Selectable` and triggers `SelectionAction.Replace` on `Polygon`, which keeps `Polygon` selected.)

---

## 4. Selection Bounds and Marquee

### 4.1 Relationships

- **`HitTest` (`IHitTest`):** Used **only** by `Interactive.TryBuildHitPath` for point hit testing (press and hover). Never used by marquee or `SelectionBounds` (`.github/instructions/fu-selection-instructions.md` §0–1).
- **`AreaTest` (`IAreaTest`):** Used **only** by `SelectionNotification.TryGetItemArea` (`SelectionNotification.cs:216-237`) for **both** `SelectionAction.CollectItems` (marquee) and `SelectionAction.CollectBounds` (`SelectionBounds`). Never used for pointer hit testing, and does not by itself make an item movable (`AreaTestSelectionTests.AreaTest_DoesNotMakeASelectionMovable`).
- **`SelectionBounds`:** The union of all selected items' `TryGetItemArea` axis-aligned bounding boxes in `SelectionProvider` space (or content space mapped by pending view, `SelectionProvider.cs:730-758`).
- **`Marquee`:** Selects items whose `TryGetItemArea` axis-aligned bounding box is **fully contained** inside `MarqueeRect` (`SelectionNotification.Contains`, `SelectionNotification.cs:315`). There is no intersect mode.

### 4.2 Dragging Inside the Bounding Box Outside the Polygon Contour

**Verified finding:** **Yes, dragging inside the axis-aligned bounding box of a selected polygon WILL start group movement even when the pointer is outside the polygon's actual contour.**

Mechanism in `SelectionProvider.Notify` (`SelectionProvider.cs:393-427`):
1. Because the press is outside the polygon's `IHitTest` contour, `TryBuildHitPath` misses the polygon and lands on the background (`Viewport`).
2. `SelectableBehavior.OnPressed` never runs, so `itemPress` is `false`.
3. `SelectionProvider` computes `bounds = RefreshBounds(..., out var movable)`. `bounds` is the axis-aligned `SelectionBounds`, and `movable` is `true` because `Polygon` has an enabled `MovableBehavior` (`SelectableBehavior.FollowsGroup`, `SelectableBehavior.cs:304-313`).
4. `_groupDrag = !itemPress && movable && IsInside(in sample, bounds)` evaluates to `true` (`RectangleF.Contains` on the AABB, `SelectionProvider.cs:641`).
5. Past 4 DIP, `SelectionProvider` claims `Drag` and drives `GroupTransaction`, moving the polygon. (Verified by `HitTestSelectionTests.Drag_InTheHoleOfASelectedFrame_MovesTheGroupIfItCanMove_ElseStartsAMarquee` and `SelectionGeometryTests.ARotatedItem_IsHitAsDrawn_ButMeasuredAsTheBoxAroundIt`.)

### 4.3 Available Controls Without Modifying Fu

- `SelectionProvider.IsInside` only checks `RectangleF.Contains(bounds, position)`; there is no Fu hook to supply a custom `SelectionBounds` hit-test shape on `SelectionProvider`.
- **Option 1 (Use `DraggableBehavior` instead of `MovableBehavior` on the polygon):** `SelectableBehavior.FollowsGroup` (`SelectableBehavior.cs:304-313`) returns `true` **only** for `MovableBehavior` and `TransformableBehavior`, **not** `DraggableBehavior` (whereas `CanDrag` returns `true` for all three). Thus, with `DraggableBehavior`, dragging on the polygon contour drags the polygon, while dragging in the empty AABB corners outside the contour sees `movable == false` and starts a **marquee** instead. (Trade-off: `DraggableBehavior` does not join `SelectionProvider`'s `GroupTransaction`.)
- **Option 2 (Custom selection `IBehavior` instead of `SelectableBehavior`):** A patched/external behavior handling `SelectionNotification` can call `Offer` and `IncludeBounds(bounds, movable: false)` (documented in `.github/instructions/fu-selection-instructions.md` §6), which keeps `MovableBehavior` for contour drags while forcing AABB background drags to draw a marquee.

---

## 5. Modifier-Click Interactions

### 5.1 Capabilities of Existing Behaviors

- `ClickableBehavior` (`ClickableBehavior.cs`) only outputs `OnClick` (`IChannel<Unit>`) and `IsPressed` (`IChannel<bool>`). It does **not** filter by `ModifierKeys`, expose `ModifierKeys`, or output the click position.
- `PointerInput.TryRead` (`PointerInput.cs`) reads `notification.ModifierKeys` (`VL.Lib.IO.Keys`) into `PointerSample.Modifiers`, and `FuNotificationSender.MapFromPixels(notification)` maps any `INotificationWithPosition` into the node's local space.

### 5.2 Conflicts with `Selectable`, `Movable`, `Draggable`, and `SelectionProvider`

1. **Same-node behavior delivery does not short-circuit siblings:** In `Interactive.Forward` (`Interactive.cs:409-413`), all behaviors on a node run even if an earlier behavior on the same node returned `true`. Returning `true` only stops **ancestors** (and `Layer` returning `true` stops the node's behaviors and ancestors).
2. **`Ctrl + click` on an edge:**
   - `SelectableBehavior` uses `Keys.Control` for `SelectionAction.Toggle` (`SelectableBehavior.cs:226, 276`).
   - If the polygon is already selected and `SelectableBehavior` receives the `MouseUpNotification` for a `Ctrl + click`, it **will deselect the polygon**.
   - **Resolution:** Put the edge-click behavior on a **child node** of `Polygon` (e.g., on the dedicated polygon interaction node inside `Inner`, or a child of `Inner` with `PolygonHitTest`), and have it return `true` on `MouseUpNotification` when `Ctrl + click` is recognized. Because it returns `true` from a child node, `Interactive.Forward` stops bubbling `MouseUpNotification` before it reaches `Polygon.SelectableBehavior`, and `PointerClaims.AfterPass` sends `PointerCancelNotification` along the path (`ClaimsTests.ProcessedUp_SendsACancelAlongThePath_AnUnprocessedOneDoesNot`), cleanly resetting `Selectable` and `Movable` without changing selection!
3. **`Alt + click` on a vertex:**
   - `VertexHandle` is already a child of `Polygon`.
   - If `Alt + click` is not consumed by `VertexHandle`, `MouseUpNotification` bubbles to `Polygon.SelectableBehavior`, which treats it as a plain click (`SelectionAction.Replace`, collapsing multi-selection and firing `OnSelectionReplace`).
   - **Resolution:** Attach the modifier-click behavior to `VertexHandle` (which is a child of `Polygon`) and return `true` on `MouseUpNotification` when `Alt + click` is recognized. (Optionally, also ignore/suppress `DraggableBehavior` when `Alt` is held if you don't want `Alt + drag` to move the vertex.)

### 5.3 Verdict

An **external custom `IBehavior`** (e.g., `ModifierClickBehavior` using `ClickGestureRecognizer` logic + `PointerInput`/notification `ModifierKeys` + `FuNotificationSender.MapFromPixels`) is the cleanest approach and requires **zero changes to Fu**.

---

## 6. Dynamic Handles

### 6.1 What Fu Guarantees

- **Dynamic child collections (`FuNode.SetChildren` / `Traversable.SetChildren`):** Safe to pass a new `Spread<IFuNode>` every frame (`Traversable.cs:119-160`). `SameNodes` short-circuits by reference when unchanged. Removed children are detached (`Parent = null`) and added children are attached (`Parent = this`).
- **Node & behavior ownership:** `Traversable.Dispose` does not dispose children (`Traversable.cs:190`), and `Interactive` does not dispose behaviors (`Interactive.cs:68`). Lifetime is owned by the VL patch.
- **Reordering children:** `Traversable.SetChildrenCore` preserves parent links for surviving children, and `PointerClaims.ValidPrefix` (`PointerClaims.cs:345-355`) checks parent links (`ReferenceEquals(node.Parent, path[i - 1])`) rather than child indices. Reordering absolute-positioned children does **not** cancel an active drag or claim.
- **Updating geometry during an active drag:** `DragGestureRecognizer` freezes `_windowToParentAtPress` and `_startInParent` at `DragPhase.Pressed` (`DragGestureRecognizer.cs:111-125`). Updating the dragged handle's `Position`/`Transformation` every frame from `Offset` does not corrupt `Offset`.
- **Removing a currently pressed or dragged node/behavior:**
  - `Interactive.OnRenderingAsRoot` calls `Dispatcher.Sweep()`, and `NotificationDispatcher.Run` calls `SweepIntoOutbox()` before any new input.
  - `PointerClaims.Sweep` (`PointerClaims.cs:294-339`) detects detached/hidden/`PointerEvents.None` nodes, ends the claim, and delivers `PointerCancelNotification` along the **snapshot** of the old `Path` (ignoring tree attachment). `DraggableBehavior` writes `Vector2.Zero` to `Offset`, sets `IsDragging = false`, and fires `OnDragCancel`.
  - Removing a behavior from `SetBehaviors` triggers `Interactive.NoteRemovedBehaviors` (`Interactive.cs:544-570`) and delivers a direct `PointerCancelNotification` on the next sweep.

### 6.2 Application / VL Patch Responsibilities

1. **Stable node/behavior identity across frames:** In VL, a `ForEach` region keyed by index will shift `FuNode` and `DraggableBehavior` instances if a vertex is inserted or removed *before* an active index. Key vertex handles by stable vertex ID (or disallow structural edits / undo-redo while `IsDragging` is true).
2. **Cumulative `Offset` model:** `DraggableBehavior.Offset` is a cumulative delta from press and resets to `Vector2.Zero` on cancel. Core must snapshot the vertex's initial position on `OnDragStart`, preview `initialPos + Offset` while `IsDragging`, commit on `OnDragEnd`, and revert on `OnDragCancel`.
3. **Reference stability for `IHitTest` / `IAreaTest`:** Keep the `IHitTest`/`IAreaTest` object reference stable across frames when polygon geometry and zoom haven't changed.

---

## 7. Recommended Integration

### 7.1 Recommended Fu Node Hierarchy & Behaviors

Assuming `Polygon Outer` is a `0 × 0` `FuNode` (anchor `(0, 0)`, origin `(0, 0)`, `Transformation = Pose`) — or `Outer` has `Pose` and `PolygonInteractable` sits inside `Inner` (`0 × 0`, `Inner` space = polygon local geometry space):

```text
Viewport (Size = window, Overflow = Hidden, Justify = Center, Align = Center)
  ├─ CanvasProvider (View)
  ├─ SelectionProvider (Mode, Marquee, SelectionBounds, ...)
  └─ World (Size = 0x0, Transformation = View)
       └─ Rig item (Transformation = RigPose)
            └─ Polygon Outer (Absolute, Size = 0x0, Transformation = PolygonPose)
                 │  Behaviors: SelectableBehavior, MovableBehavior (or DraggableBehavior)
                 │  Styles: SetHitTest(PolygonHitTest), SetAreaTest(PolygonAreaTest)
                 └─ Inner (Absolute, Size = 0x0, Transformation = Identity)
                      ├─ Polygon Drawing Layer (Skia ILayer: fill, contour, hover/selected highlight)
                      ├─ EdgeClick Node (Absolute, Size = 0x0, SetHitTest(PolygonEdgeHitTest))
                      │    Behaviors: ModifierClickBehavior (Ctrl + Left Click -> OnEdgeCtrlClick + LocalPos)
                      └─ Vertex Handles [0..N-1] (only when Polygon is selected; Absolute, Size = 0x0 or handle size)
                           Styles: SetHitTest(Circle/RectShape), SetPosition(vertexPos)
                           Behaviors:
                             - DraggableBehavior (Offset, IsDragging, OnDragStart, OnDragEnd, OnDragCancel)
                             - ModifierClickBehavior (Alt + Left Click -> OnVertexAltClick)
```

*(Note: Place `EdgeClick Node` and `Vertex Handles` after `Polygon Drawing Layer` in `Inner.Children` so `Vertex Handles` are hit-tested first, then `EdgeClick Node` for `Ctrl+click`, falling through to `Polygon Outer` for normal selection/drag.)*

### 7.2 Coordinate Spaces at Each Boundary

| Boundary | Space |
|---|---|
| `Viewport` / `SelectionProvider` | Window/Viewport DIPs; `SelectionBounds` & `MarqueeRect` are in `Viewport` space |
| `World` | World DIPs (`View` applied) |
| `Polygon Outer` | Parent = `Rig` / `World`; `Movable.Position` is in `Rig` / `World` space. With `0 × 0` size and `(0, 0)` anchor/origin, `Outer`'s local space = `Inner` geometry space |
| `PolygonHitTest` / `PolygonAreaTest` | Local polygon geometry space `(0, 0)`; `IAreaTest.GetBounds` maps via `localToTarget` to `SelectionProvider` space |
| `VertexHandle.Draggable` | Parent = `Inner`; `Offset` is in `Inner` (polygon local) space |
| `EdgeClick.ModifierClickBehavior` | `FuNotificationSender.MapFromPixels` returns point in `EdgeClick` / `Inner` (polygon local) space |

### 7.3 What Fu Already Supports vs What LidarKit Implements Externally

- **Fu already supports:**
  - `IHitTest` / `SetHitTest` and `IAreaTest` / `SetAreaTest` for arbitrary polygon hit testing and tight AABB marquee/bounds.
  - Deepest-first hit testing (`OrderedChildren` back-to-front) and `GestureKind.Drag` arbitration (`VertexHandle.Draggable` over `Polygon.Movable`).
  - `GestureBracket` (`IsDragging`, `OnDragStart`, `OnDragEnd`, `OnDragCancel`) and `GroupTransaction` brackets for undo/redo.
  - Automatic `Escape` cancellation and `Sweep`-based `PointerCancelNotification` when dynamic vertex nodes are removed.
- **LidarKit implements externally (no Fu changes needed):**
  - `PolygonHitTest : IHitTest, IAreaTest` (point-in-polygon / edge-distance test with externally supplied `localTolerance = toleranceDip / totalScale`, plus tight AABB `GetBounds`).
  - `PolygonEdgeHitTest : IHitTest` (or `PolygonHitTest` with interior+edge vs edge-only mode for `EdgeClick Node`, or only active when `Ctrl` is held / always active for `Ctrl+click` and returning `false` otherwise).
  - `ModifierClickBehavior : IBehavior` (recognizes click with required `Keys` modifier, maps click position via `FuNotificationSender.MapFromPixels`, computes nearest edge/projection if needed, and returns `true` on `MouseUp` so `SelectableBehavior` on `Polygon` does not toggle/collapse selection).
- **Only potential Fu limitation (no change required unless desired):**
  - `SelectionProvider.IsInside` tests `SelectionBounds` as an axis-aligned `RectangleF`, so pressing in the empty AABB corner of a selected `Movable` polygon starts group movement. If this is undesirable, use `DraggableBehavior` on `Polygon` (no group move) or a custom selection behavior passing `movable: false` to `IncludeBounds`.
