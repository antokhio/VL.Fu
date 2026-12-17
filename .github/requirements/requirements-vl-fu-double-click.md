# VL.Fu requirement: double-click with local position

Status: **Requested for evaluation**, 2026-12-17. Origin: LidarKit polygon editing,
following [polygon interaction](../tasks/task-interaction-21-polygon-interaction.md).

## Why

In the LidarKit gamma patch, Ctrl+click appears to be intercepted before the edge
receives it. Shift+click appears indistinguishable from a plain click. The cause is
not established. We want editing to work without keyboard modifiers.

For a sole-selected polygon, replace the two modifier gestures in the host:

- Double-click an edge to insert one vertex at the projected click position.
- Double-click a vertex handle to remove that vertex.

Single clicks do not edit. Keep plain selection, polygon movement, vertex dragging
and Escape cancellation. The inspector's Remove button stays. LidarKit owns editing
eligibility, projection, minimum count (three), document changes and undo. No
polygon-specific API or removal of existing modifier support in Fu.

## R1. Recognize a completed double-click

Evaluate the smallest reusable extension to `Clickable` or an equivalent behaviour.
The patch needs a double-click pulse for a handle and a local position event for
an edge (for example `OnDoubleClick` and `OnDoubleClickPosition`). Either output
must work alone. No patch-side timer, click counter or position latch.

- Two completed left clicks on the same live target, close enough in time and
  screen distance, produce one double-click on the second release, never on the
  second press. Use the second press's node-local position and press-time transform.
  Publish the position before the pulse; never reuse an earlier position if mapping
  fails. Consecutive valid pairs at identical coordinates must each fire.
- Do not pair different buttons, pointers or targets. Consume a successful pair:
  three rapid clicks produce only one double-click. Reset on an intervening click
  elsewhere, drag, cancellation, Escape, disable, removal or replacement. A new
  node at the same index must not inherit the first click.
- Preserve existing single-click timing and behaviour for current patches. Document
  how single and double outputs coexist. A double-click-only binding must not
  take the first press away from ancestor selection or movement.

See [interaction summary B4](../summaries/summary-interaction.md): VL's injected
mouse count can arrive on the second **down**, before a drag can be ruled out.
Evaluate Fu's pointer timestamps and existing click recognition. Specify the
interval, distance in DIP and boundary rules. Mouse is required; touch is not a
prerequisite. Verify that gamma delivers both press/release pairs to Fu.

## V1. Verify in the interaction-21 hierarchy

Use the existing polygon editing test scene with a translated, rotated rig at
zoom 1 and 2.5. Outer owns selection and movement; Inner has a zero-size closed
polyline target and later, overlapping draggable handle siblings.

- With editing enabled, double-click an edge, including the closing segment.
  Exactly one local position reaches the host. Selection stays on the polygon.
  A handle over an edge wins: one removal pulse, no edge event.
- A single click never edits. Plain edge drag still moves the polygon. Click then
  press-drag on an edge or handle moves the intended target without inserting or
  removing, even when the pointer returns to its start before release.
- With editing disabled, normal selection and group movement still work. A press
  that selects the polygon and enables editing mid-gesture must not seed a pair.
- Check timeout, excessive distance, alternating handles, Escape between clicks,
  replacement after the first click and synchronous removal on the second release.
  No stale action may reach the edge or a replacement handle.

## Requested handoff

Propose a Fu interaction task with the API, routing decisions, tests and gamma
pin mapping. Flag any conflict with existing selection or drag behaviour before
implementation. Leave LidarKit code and `.vl` patches to the host.
