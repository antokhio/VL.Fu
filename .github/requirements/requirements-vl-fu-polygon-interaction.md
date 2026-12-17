# VL.Fu requirements from LidarKit polygon editing

Status: **implemented**; see [task-interaction-21](../tasks/task-interaction-21-polygon-interaction.md) (Evaluation, Design, Questions, As built).
Origin: LidarKit
polygon mask editing, 2026-12-17. Follow the [canvas evaluation](requirements-vl-fu-canvas-evaluation.md)
pattern: check existing capabilities first, then propose the smallest reusable changes.

## Host decisions

- A polygon is one selectable, movable document item. Keep standard group movement:
  dragging empty space inside the selected bounds moves the selection, including
  corners outside the actual contour. Do not change `SelectionProvider`.
- Vertices are draggable handles shown only for the sole selected polygon. They
  are **not** selectable items. No vertex marquee or multi-vertex editing in v1.
  This differs from the illustrative vertex example in the earlier canvas R2.
- LidarKit owns vertex storage, insertion index and projection, minimum count,
  selection eligibility, document writes, undo and cancellation. Fu should not
  know about polygon editing commands or LidarKit types.

## V1. Verify the proposed hierarchy before adding API

```text
Viewport: SelectionProvider
  Rig
    Outer: polygon bounding box, Selectable + Movable
      Inner: zero size, inverse box offset, rig-local canvas coordinates
        Plain outline drawing (no pointer events on the drawing layer)
        Edge target: zero size, contour hit test, modified click
        Vertex handles: Draggable + modified click
```

Outer must reject direct box hits but keep its normal layout for selection
bounds and marquee. Verify a point-only miss test on Outer without suppressing
its children or removing its selection area. An empty area or disabling pointer
events on the subtree is not the intended behaviour.

**Acceptance.** With a translated, rotated parent and two zoom levels:

- A plain press on the edge child reaches Outer, selecting and dragging the
  polygon through the existing move and history signals. The edge does not
  claim an ordinary drag. An unselected polygon's empty box passes through.
- Once selected, a background drag within the bounds moves the selection.
  A vertex drag moves only the handle, never the parent or group. Escape cancels.
- Changing the box as a vertex moves does not change the press-time delta.
  Test a handle extending past the box, with no ancestor clipping it.

## R1. Local polyline hit testing

**Need.** A patch can target a line strip or closed contour without hitting
its entire layout rectangle. Evaluate a generic `PolylineHitTest` or existing
equivalent. No polygon-specific selection behaviour is requested.

**Acceptance.** Given ordered local points, a closed flag and a caller-supplied
local tolerance, hit the segments within that distance, including last-to-first
only when closed. Support zero-size nodes, repeated points and short/empty
lists without throwing. The host converts a constant DIP tolerance using zoom.
Document how to update points and tolerance without rebuilding unchanged styles.
No cached hover hit or segment payload is needed.

## R2. Modifier-aware click with local position

**Need.** The host must distinguish Ctrl + left click on an edge from selection
toggle, and Alt + left click on a handle from dragging. Evaluate existing nodes
or a generic click behaviour. The existing click pulse alone lacks a position.

**Acceptance.**

- Deliver one local position for a completed matching click, including repeated
  clicks at the same location. Specify modifier sampling and coordinate space.
- When editing is enabled, consume the matched child click before an ancestor
  toggles or replaces selection. Verify both press and release behaviour, not
  just the returned handled flag. Vertex handles win over overlapping edges.
- When editing is disabled, preserve ordinary selection, including Ctrl toggle
  on an unselected polygon. Unmatched clicks and ordinary drags still work.
- Never emit a click after a drag wins, Escape, pointer cancellation or target
  removal. Verify that the next gesture starts cleanly.

## Requested handoff

Provide a companion evaluation in this folder with existing wiring where
possible, test evidence, unresolved questions and proposed VL pins for any gaps.
Distinguish what works via public extension points from what needs a new Fu node.
If Fu work is justified, draft a task under `.github/tasks/` and link it in the
appropriate area table for review with LidarKit. Wait for approval before coding.
