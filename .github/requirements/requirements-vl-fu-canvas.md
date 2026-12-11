# VL.Fu requirements from the LidarKit canvas

Status: open. Origin: [LidarKit canvas plan](lidarkit-canvas-plan.md), step 14b.

LidarKit edits a 2D scene of rigs, sensors, screen points and mask shapes with VL.Fu: items are
`Selectable` and `Movable`, handles are `Draggable`, and every channel write goes through LidarKit's
document store and undo history. These are the needs that the canvas can't meet from the outside
today, as far as we could tell from reading the code. **Each may already be covered;** the first job
is to check.

---

## R1. Gesture brackets on `Movable` and `Transformable`

**Need.** LidarKit has to know when a move or transform starts, ends, and is cancelled, so one drag is
one undo step however long the pointer pauses, and a cancelled drag (Esc, a stronger claim, device
loss) leaves no step. Today history merges writes within 200 ms, so a pause splits a drag and a cancel
leaves steps that net to nothing.

**Seen.** `Draggable` has `IsDragging`, `OnDragStart` and `OnDragEnd`, and a cancel turns `IsDragging`
false without `OnDragEnd`. `Movable` and `Transformable` track `GroupPhase.Begin`/`End`/`Cancel`
internally but expose only their value channel.

**Acceptance.**
- A consumer can tell start, end and cancel apart, for an item moved alone and for every member of a
  group, including a group driven by `SelectionProvider` (a drag inside `SelectionBounds`).
- On end, the last value is written before the end signal; on cancel, the restored value is written
  before the cancel signal.
- Evaluate whether one bracket per group (on `SelectionProvider` or `GroupTransaction`) fits better
  than one per member: LidarKit wants one history scope per gesture, not one per item.

## R2. Hierarchical marquee

**Need.** Items nest: a rig contains sensors, screen points and mask shapes; an active polygon
contains selectable vertex handles. A marquee should select the outermost items it fully covers and
skip their descendants; it reaches a descendant only when its selectable ancestor is not fully
covered. Example: a marquee over part of a polygon selects the covered vertices; one over the whole
polygon selects the polygon.

**Seen.** `Selectable.Apply` handles `SelectionAction.Marquee` per item, by containment of its own
bounds, independent of its ancestors.

**Acceptance.** Under one `SelectionProvider`, with Replace, Shift and Ctrl, no selected item has a
selected `Selectable` ancestor as the result of one marquee.

## R3. One kind per selection, the first kind wins

**Need.** Sensors, rigs, screen points, mask shapes and vertices are different kinds; a selection
holds one kind (LidarKit edits a selection of one kind only).
- Click (Replace): the clicked item's kind replaces the selection.
- Shift or Ctrl add of another kind than the current selection: ignored.
- Marquee: if the current selection has a kind and some covered items are of it, only those (editing
  vertices keeps selecting vertices, even over a whole polygon); otherwise R2's outermost items, then
  the kind of the shallowest of them (fewest selectable ancestors), front-most on a tie. The others
  are not selected. Answered in the evaluation, Q10 and F3.

**Seen.** `Selectable` has no notion of kind. A `SelectionNotification` fans out and each item writes
its own `IsSelected` in tree order, so within one pass a new item can turn true before an old one
turns false. An observer that enforces kinds itself (LidarKit's selection service deselects other
kinds when one turns on) then depends on traversal order.

**Acceptance.**
- An optional kind key per `Selectable`; a null key keeps today's behavior.
- Within one selection pass, all false writes happen before any true write, so an observer never sees
  two kinds selected at once.

## Verify only

- **V1.** `Movable` under a parent whose `Transformation` rotates and translates (a sensor under a
  rotated rig) writes `Position` in that parent's frame and keeps the node under the pointer.
- **V2.** Marquee containment and `SelectionBounds` for nodes counter-scaled to a constant pixel size
  (summary §5.4) and for nodes under a rotated parent.

## Deferred, not to implement now

- **D1.** A rotate grip outside a corner of `SelectionBounds` that rotates the selection about its
  center with the mouse. Collected here so R1's brackets and R3's kinds don't rule it out.

---

## Agent prompt

```
Work in D:\VVVV\VL.Fu. Follow .github/copilot-instructions.md and
.github/instructions/behavior-instructions.md.

Read the requirements in D:\VVVV\___rmi\LidarKit\.github\planning\requirements-vl-fu-canvas.md
(R1 to R3, V1, V2; D1 is context only).

Step 1, evaluate. For each of R1, R2, R3, V1 and V2, decide from the code and the existing tests in
VL.Fu.Tests whether it is already met, partly met, or missing. Cite the code and the tests. A
requirement can be met by a mechanism other than the one it suggests (for example a notification a
patch can already observe); say so. For V1 and V2, write the tests if none exist and report the
result.

Step 2, spec. For what is partly met or missing, write .github/tasks/task-interaction-10-canvas-hosting.md
in the format of task-interaction-08, with the proposed public API (pins, channels, ordering rules,
cancel behavior), and add its row to tasks-interaction.md. Where two shapes are plausible (R1 per
member or per group; how R3's kind key is set), list both with a recommendation.

Stop after step 2 and report: the evaluation table, the spec, and the open choices. Don't change
library code before the spec is approved. Don't touch .vl files.
```
