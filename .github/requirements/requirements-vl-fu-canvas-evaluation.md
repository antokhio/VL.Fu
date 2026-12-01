# VL.Fu canvas requirements: evaluation and open questions

Status: **delivered**. R1–R3 are implemented and V1/V2 are tested; see [As delivered](#as-delivered) at the end.
Answers [requirements-vl-fu-canvas.md](requirements-vl-fu-canvas.md), step 1.

This is the VL.Fu side's evaluation of R1–R3, V1 and V2, the hosting side's (LidarKit) answers, and what was
built from them. The evaluation and the questions below are kept as they were asked.

---

## Evaluation

| # | Requirement | Status | Summary |
|---|---|---|---|
| R1 | Begin/end/cancel signals around a move | **Done** (was partly met) | Group moves already run Begin, Apply, End and Cancel internally, but nothing exposes them to a patch. A `Movable` or `Transformable` moving alone has no bracket at all. |
| R2 | A marquee selects only the outermost covered item | **Done** (was missing) | Each `Selectable` tests only its own box against the marquee. |
| R3 | One kind per selection | **Done** (was missing) | `Selectable` has no kind; writes happen in tree order, so a select can come before a deselect within one pass. |
| V1 | `Movable` under a rotated and moved parent | **Met** | Tested, see below. |
| V2 | Bounds and marquee under rotation and counter-scale | **Met** | Tested, see below. |
| D1 | Rotate grip | Deferred | Context only; the R1 and R3 proposals below don't rule it out. |

### R1. Gesture brackets: partly met

What exists:
- A group move is one `GroupTransaction` per `SelectionProvider` (`VL.Fu/src/Behaviors/GroupTransaction.cs:17`).
  It sends a `GroupManipulationNotification` with a `GroupPhase` of Begin, Apply, End or Cancel
  (`VL.Fu/src/Behaviors/GroupManipulationNotification.cs:14`, `:53`).
  - Begin is sent to displayed nodes only; Apply, End and Cancel go to every member
    (`GroupTransaction.cs:100`, `:111`, `:113`).
  - The notification is dispatched into the provider node's subtree (`GroupTransaction.cs:132`).
  - The driver sends a final Apply before End, so members hold their last value when End arrives.
  - On Cancel, members restore the value they had at Begin.
- This covers a group driven by `SelectionProvider` (a drag inside `SelectionBounds`,
  `VL.Fu/src/Behaviors/SelectionProvider.cs:445`) and a group driven by a selected `Movable`.

What is missing:
- None of it is visible to a patch. `GroupTransaction` is public, but it offers no start, end or cancel
  channel, and `GroupManipulationNotification` is only consumed inside the behaviors.
- A `Movable` or `Transformable` moving alone (not selected, or no provider) exposes only its value
  channel. Its cancel just restores the value from the press (`VL.Fu/src/Behaviors/Movable.cs:181`).
- Ordering: members write their values while handling End or Cancel. A public end or cancel signal
  must therefore fire after the members have handled it, not when the driver sends it.

### R2. Hierarchical marquee: missing

- `Selectable.Apply` handles `SelectionAction.Marquee` by testing its own bounds only
  (`VL.Fu/src/Behaviors/Selectable.cs:201`, `SelectionNotification.Contains` at
  `VL.Fu/src/Behaviors/SelectionNotification.cs:164`). Ancestors are not considered.
- A marquee that covers a polygon and its vertices therefore selects all of them.

### R3. One kind per selection: missing

- `Selectable` has no kind.
- A `SelectionNotification` fans out through the provider's subtree, and each item writes its own
  `IsSelected` in tree order. Within one pass, a new item can turn true before an old one turns false.
- "First in hit order" for the marquee needs an ordering of the covered items that doesn't exist today.

### V1 and V2: met

Tests in `VL.Fu.Tests/Behaviors/CanvasHostingTests.cs`, all passing:

| Test | Line | Checks |
|---|---|---|
| `V1_Movable_UnderARotatedAndMovedParent_KeepsTheNodeUnderThePointer` | 23 | Parent rotated 30° and translated. A node moving alone writes `Position` in the parent's frame, and the grip point stays under the pointer after every move. |
| `V1_GroupMember_UnderARotatedAndMovedParent_MovesLikeTheDriverOnScreen` | 49 | A selected member under the rotated parent moves by the same screen distance as the item being dragged. |
| `V2_UnderARotatedParent_BoundsAndMarqueeUseTheItemsAxisAlignedScreenBox` | 74 | Parent rotated 45°. Marquee containment and `SelectionBounds` use the item's axis-aligned box on screen. A marquee that cuts the box selects nothing; one that covers it selects. |
| `V2_CounterScaledItem_KeepsItsPixelSize_InBoundsAndMarquee` | 100 | Parent scaled 2×, item counter-scaled 0.5×. Bounds and marquee use the item's constant pixel size. |

Why it works:
- A `Movable` alone measures the drag in its parent's space, using the window-to-parent mapping frozen
  at the press.
- A group member converts the driver's offset into its own space, as it was when it joined.
- Marquee containment and `SelectionBounds` map each item's layout box, including the item's own
  transformation, into the provider's space and take its axis-aligned box.

Note: under rotation, the item's box is axis-aligned on screen, so it is larger than the rotated item.
A marquee has to cover that larger box to select the item. Tell us if LidarKit expects containment of
the item's rotated outline instead.

> Answer (LidarKit): the axis-aligned screen box is fine.

---

## Questions

### R1. Gesture brackets

**Q1. Where does the bracket live?**
LidarKit wants one history scope per gesture, not one per item.

- **A (recommended).** One bracket per gesture, in two places:
  - group moves: channels on `SelectionProvider`, for example `IsManipulating` (bool),
    `OnManipulationEnd` and `OnManipulationCancel` (bang);
  - moves alone: the same three channels on `Movable` and `Transformable`.

  A patch scopes history on the provider for groups and on the item for moves alone. A member of a
  group does not also fire its own bracket.
- **B.** Treat a move alone as a group of one under the nearest provider, so the provider is the only
  place to patch. Simpler for the host, but an item with no provider above it gets no bracket.
- **C.** Per-member brackets only, on `Movable` and `Transformable`. The host merges them into one
  scope itself. This is the opposite of what the requirement prefers.

> Answer: A. Every canvas item in LidarKit sits under one provider, but a move alone shouldn't
> become a group. LidarKit binds the provider's bracket and each item's bracket to the same
> history scope; `Draggable` handles feed it too.
> - Give the bracket the N6 shape, like `Draggable`: setters that take channels the patch owns.
> - Use the same three roles on `SelectionProvider`, `Movable` and `Transformable`: a bool that is
>   true while the gesture runs (its rise is the start), an end bang, and a cancel bang. Use names
>   parallel to `Draggable`'s.
> - A press released under the threshold fires nothing.

**Q2. Ordering.** We plan to guarantee that the end and cancel signals fire only after every member
has written its final or restored value. Is a same-frame guarantee enough, or does LidarKit need the
signal in a later frame?

> Answer: the same frame is enough. LidarKit writes to its store synchronously, so it only needs the
> order: every final or restored value is written, then the bool falls, then the end or cancel
> fires. Please document that order and test it.

**Q3. Should a cancel also count as an end for `Draggable`?** Today a `Draggable` cancel turns
`IsDragging` false without `OnDragEnd`. We plan to keep that and add `OnDragCancel` for symmetry.
Wanted?

> Answer: yes. Keep the current behavior and add `OnDragCancel`, with the Q2 ordering. Inferring a
> cancel from "`IsDragging` fell without an end" is fragile.

### R2. Hierarchical marquee

**Q4. Who decides which items are outermost?**

- **A (recommended).** The provider collects every covered item, keeps only the outermost under it,
  and sends the result. One place decides, and it combines cleanly with R3's kind rule.
- **B.** Each item checks whether a selectable ancestor under the same provider is also covered.
  Smaller change, but each item walks and measures its ancestors.

> Answer: A. The provider also applies R3. See the order under Q10.

**Q5. Same rule with Shift and Ctrl?** We read the acceptance criterion as applying to Replace,
Shift and Ctrl alike, so a covered parent also hides its children from a Ctrl toggle. Correct?

> Answer: yes, the same rule in every mode.

**Q6. Already-selected descendants.** With Shift (add), the marquee covers a polygon whose vertex is
already selected. Should the vertex be deselected so no selected item has a selected ancestor, or
does the rule apply only to what this marquee adds?

> Answer: only to what this marquee adds or toggles. Nothing already selected is deselected by a
> Shift marquee. In LidarKit the case doesn't arise: a vertex and its polygon are different kinds,
> and R3's current-kind rule runs first (Q10).

### R3. One kind per selection

**Q7. Type and setting of the kind key.**

- **A (recommended).** An `object` `Kind` pin on `Selectable`, compared with `Equals`. Null means no
  kind, today's behavior. LidarKit can pass an enum, a string or a type.
- **B.** A `string` pin. Easier to read in a patch, but less flexible.

> Answer: A. LidarKit passes its item's `Kind`, which is a `System.Type`.

**Q8. How null-kind items mix with kinded ones.** Proposal: a null-kind item matches every kind, and
a selection of only null-kind items accepts any kind. Alternatively, null is a kind of its own.

> Answer: as proposed. Null matches every kind, so a scene without kinds behaves as today.

**Q9. False-before-true ordering.**

- **A (recommended).** The provider computes the final selection (after R2 and R3), then sends
  deselects before selects in one pass.
- **B.** A two-pass notification: one deselect pass, then one select pass, each still decided by the
  items.

> Answer: A, for clicks as well as marquees.

**Q10. "First in hit order" for the marquee.**

- **A (recommended).** Front-most first: the reverse of drawing order, so the item drawn on top wins.
- **B.** First in tree order.

> Answer: A, front-most first, matching click hit-testing. This also fixes the order of the R2 and
> R3 rules, which differs from the requirement as first written:
> 1. Collect every covered item.
> 2. If the current selection has a kind and some covered items are of it, keep only those.
>    Editing vertices keeps selecting vertices, even when the marquee covers the whole polygon.
> 3. Otherwise keep the outermost (R2), then the kind of the front-most one.
> 4. Shift or Ctrl with a kind not in the current selection adds nothing.
>
> Clicking the background clears the selection, so the next marquee starts again at step 3.

### Housekeeping

**Q11. Task split.** The prompt asks for one spec, `task-interaction-10-canvas-hosting.md`. We
propose one spec per requirement instead: `task-interaction-10a-gesture-brackets.md`,
`task-interaction-10b-hierarchical-marquee.md` and `task-interaction-10c-selection-kind.md`, in that
order, since R3's marquee rule builds on R2. Fine?

> Answer: yes, three specs in that order. 10c owns the combined marquee order from Q10.

---

## Follow-up questions (round 2)

Our reading of the answers, so you can correct it:
- R1: a selected item dragged by the pointer drives the group, so only the provider's bracket fires,
  not the item's, even for a group of one. An item's own bracket fires only when it moves alone.
- R1 order, for `Movable`, `Transformable`, `SelectionProvider` and `Draggable` alike: every final or
  restored value is written, then the bool falls, then the end or cancel bang fires, in the same frame.
- Q10: a Replace marquee doesn't clear the selection at the press (today only a background click
  clears), so step 2 applies to Replace marquees too.

> Answer: all three are correct. LidarKit binds the provider's and the items' brackets to one
> history scope, so which one fires for a group of one doesn't matter to us, as long as exactly one
> does.

**F1. Names, and a start bang.** We propose:

| Node | Bool | End | Cancel |
|---|---|---|---|
| `Draggable` | `IsDragging` (exists) | `OnDragEnd` (exists) | `OnDragCancel` |
| `Movable` | `IsMoving` | `OnMoveEnd` | `OnMoveCancel` |
| `Transformable` | `IsTransforming` | `OnTransformEnd` | `OnTransformCancel` |
| `SelectionProvider` | `IsManipulating` | `OnManipulationEnd` | `OnManipulationCancel` |

`Draggable` also has `OnDragStart`. We recommend adding `OnMoveStart`, `OnTransformStart` and
`OnManipulationStart` too, so the four nodes match exactly. Leaving the pin unset costs nothing.

> Answer: the names as proposed, and yes to the start bangs. The start bang fires right after the
> bool rises.

**F2. Nesting within the current kind (Q10, step 2).** If covered items of the current kind nest
inside each other, we keep only the outermost of them as well, so R2's rule always holds. Agreed?

> Answer: agreed.

**F3. Descendants hidden by another kind (Q10, step 3).** Example: the selection is empty. The marquee
covers all of rig A and one sensor S of rig B, but not rig B itself. The outermost items are rig A and
S. If S is front-most, the kind is Sensor, so only S is selected; rig A's sensors stay unselected
because rig A hid them in step 3.
- **A (recommended).** As written: outermost first, then the kind filter. Simple and predictable.
- **B.** Once the kind is chosen, take every covered item of that kind, so rig A's sensors are selected
  too, as in step 2.

> Answer: A for the filter, but this changes how the kind is chosen in step 3. The example shows the
> problem: sensors are drawn above rigs, so with "front-most" any stray covered sensor beats a fully
> covered rig, the opposite of "select the object when the whole object is covered".
> - Choose the kind of the shallowest outermost item, the one with the fewest selectable ancestors
>   under the provider. Use front-most only to break a tie at the same depth.
> - Then apply A: keep the outermost items of that kind.
>
> In the example, rig A (depth 0) beats S (depth 1), so only rig A is selected. This replaces
> "front-most" in the Q10 answer for step 3; Q10 stays A for ties.

**F4. A selected item's kind changes.** If the `Kind` pin of a selected item changes, we don't
re-check the selection; the next selection pass applies the rules. Reply only if that's wrong.

> Answer: fine. LidarKit's kinds are entry types and never change on a living item.

---

## As delivered

For the hosting side. Everything below is on VL.Fu's branch `v6/interaction-v1`; the solution builds and all
596 tests in `VL.Fu.Tests` pass. No pins were renamed or removed, so a patch that doesn't connect the new pins
behaves as before, apart from the write order noted under R2.

| # | Commit | Spec | Tests |
|---|---|---|---|
| R1 | `82905e9` | [task-interaction-10a-gesture-brackets.md](../tasks/task-interaction-10a-gesture-brackets.md) | `GestureBracketTests`, `DispatcherTests` |
| R2 | `ce53ab7` | [task-interaction-10b-hierarchical-marquee.md](../tasks/task-interaction-10b-hierarchical-marquee.md) | `SelectionResolverTests`, `MarqueeHierarchyTests` |
| R3 | `489e8d7` | [task-interaction-10c-selection-kind.md](../tasks/task-interaction-10c-selection-kind.md) | `SelectionResolverTests`, `SelectionKindTests` |
| V1, V2 | `82905e9` | this file | `CanvasHostingTests` |

### R1. Gesture brackets

New input pins, all `IChannel<…>`; connect the ones you need:

| Role | `Draggable` | `Movable` | `Transformable` | `SelectionProvider` |
|---|---|---|---|---|
| Running (`bool`) | `IsDragging` | `IsMoving` | `IsTransforming` | `IsManipulating` |
| Start (`Unit`) | `OnDragStart` | `OnMoveStart` | `OnTransformStart` | `OnManipulationStart` |
| End (`Unit`) | `OnDragEnd` | `OnMoveEnd` | `OnTransformEnd` | `OnManipulationEnd` |
| Cancel (`Unit`) | `OnDragCancel` | `OnMoveCancel` | `OnTransformCancel` | `OnManipulationCancel` |

`IsDragging`, `OnDragStart` and `OnDragEnd` existed already; the other thirteen are new.

Every signal is a write to your channel, made inside the notification that causes it, in the same
frame, never a value polled each frame:

| Moment | Order |
|---|---|
| Start | the bool rises → the start bang fires → the first value is written |
| End | the last value is written → the bool falls → the end bang fires |
| Cancel | the restored value is written → the bool falls → the cancel bang fires |

Exactly one bracket fires per gesture:
- A `Movable` or `Transformable` moving alone (not selected, or no enabled provider above it): its own.
- Any gesture on a selected item under an enabled provider, even a group of one, and a drag inside
  `SelectionBounds`: the provider's only. The members' and the driver's brackets don't fire.
- A marquee and a click fire no bracket; they change the selection, not the items.
- A press released under the drag threshold fires nothing.

Things to know:
- A `Transformable` drag that turns into a pinch is two brackets: the drag ends, the pinch starts.
  Cancelling the pinch restores to where the drag left the node.
- `Draggable` now writes its first `Offset` after `IsDragging` rises and `OnDragStart` fires; before,
  it wrote the offset first. Its cancel is unchanged otherwise and now also fires `OnDragCancel`.
- A bracket closes on the channels it opened on, so swapping a channel mid-gesture never leaves a
  `true` on the old one. Swapping a channel on `Draggable`, `Movable` or `Transformable` cancels the
  gesture; swapping one of the provider's doesn't.

### R2. Hierarchical marquee

- A marquee selects the **outermost** items it fully covers: a covered item hides every item below it
  that is covered too, in Replace, Shift and Ctrl alike. A covered child of an uncovered parent is
  selected.
- "Below" means below in the node tree, counting only enabled `Selectable`s of the same provider. A
  disabled `Selectable`, or an item of a nested provider, hides nothing.
- Coverage uses the item's axis-aligned box on screen, as agreed under V2.
- **Write order changed.** The provider now decides every selection change and writes the channels
  itself: every `false` before any `true`. Before, items wrote in tree order, so a click moving the
  selection from A to B could write `B true` before `A false`. Now it is always `A false`, `B true`.
- A patched item (no `Selectable`) takes part by answering the provider's query: on a
  `SelectionNotification` whose `Action` is `CollectItems`, call `Offer(isSelected, kind)` with its
  channel. The provider writes that channel like any other item's.

### R3. One kind per selection

- New input pin on `Selectable`: `Kind` (`object`, default null). Kinds are compared with `Equals`,
  so a `System.Type`, an enum or a string all work. Null matches every kind, so a scene without kinds
  selects as before.
- The **current kind** is the kind of the front-most selected item that has one. If your patch writes
  `IsSelected` for two kinds at once, the front-most decides until the next plain click or marquee.
- Clicks: a plain click replaces the selection whatever its kind. Shift or Ctrl on an item of another
  kind selects nothing; Ctrl still deselects a selected item of any kind. A Shift- or Ctrl-drag on an
  item of another kind moves that item alone, with its own bracket.
- Marquee, in order (Q10, F2, F3):
  1. If some covered items match the current kind, the outermost of those. Items of other kinds hide
     nothing here, so a marquee over a whole polygon keeps selecting its vertices while vertices are
     selected.
  2. Otherwise, with Shift or Ctrl and a current kind, nothing.
  3. Otherwise, the outermost covered items, filtered to the kind of the shallowest of them (fewest
     selectable ancestors under the provider, front-most to break a tie). In the F3 example only rig A
     is selected.
  4. Replace makes the result the selection; Shift adds it; Ctrl flips it.
- Changing a `Kind` leaves the current selection alone (F4).
- With the R2 write order, an observer never sees two kinds selected at once.

### Not done

- **D1, the rotate grip**: deferred, as asked. R1 and R3 leave room for it: it would drive a group
  like the provider's drag does, so it would bracket on the provider, and kinds don't constrain it.
- **Re-checking the selection when a kind changes** (F4): not needed for LidarKit.
- **A bracket around a selection change** (a click or marquee as one undo step): not asked for.
