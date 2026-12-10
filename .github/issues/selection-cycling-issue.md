# Selection cycling through overlapping items

## Summary

Point hit-testing (`Interactive.TryBuildHitPath`, `Interactive.cs:207-245`) returns a single path to the front-most hit node (`return true;` at `:232`) and never inspects siblings behind it. On a click, `SelectableBehavior` selects (or collapses a multi-selection onto) that front-most item.

When two or more selectable items overlap at the same spot, everything underneath the front-most item is unreachable by pointer click unless the user moves the top item away or selects the buried item from an external view such as an outliner.

## Use case

On a 2D spatial canvas (such as LidarKit):

- Multiple point constraints or newly seeded observation handles can start at the exact same coordinate, e.g. `(0, 0)`.
- A small target (a point marker or unassigned sensor at `(0, 0)`) can sit inside or directly underneath another item's hit area or handle.
- Even with `ZIndex` ([z-index-issue.md](z-index-issue.md)), two peers of the same role at the same position (`Constraint 1` and `Constraint 2` both at `(0, 0)`) leave the lower peer permanently shadowed against clicks.

## Current state and the post-cycle drag trap

1. **Single-winner hit path (`Interactive.TryBuildHitPath`).** Walks `OrderedChildren` backward (`i = children.Count - 1 .. 0`) and returns on the first hit child. Siblings behind a hit node are never visited — even if the front node has no `SelectableBehavior` (and forgot `PointerEvents.None`) or is already the sole selected item.
2. **Selected click repeats Replace on the top item (`SelectableBehavior.cs`).** When an already-selected item is pressed, `SelectableBehavior` waits for the click (so a drag moves the selection instead of collapsing it on press) and then resolves `Replace` onto itself again.
3. **Post-cycle drag trap (`MovableBehavior` / `SelectableBehavior` on the next press).** Cycling selection on click alone is only half the interaction:
   - Suppose `[A, B]` overlap at `(0, 0)` (with `A` in front of `B`, both `Selectable` + `Movable`).
   - Click 1 selects `A`. Click 2 cycles selection to `B` (underneath `A`).
   - Now the user presses and drags at `(0, 0)` expecting to **move the selected `B`**.
   - With today's single-path `TryBuildHitPath`, the press lands on `A` (unselected, `Movable`): `A` immediately selects itself on press and `Movable` drags `A` instead of `B`!
   - Any cycling design must ensure that once a buried item `B` is selected, pressing and dragging inside `B`'s hit area at that spot drags `B` (either via `SelectionBounds` / selected-item hit priority on press-drag, or by routing the press to the selected candidate under the pointer before unselected items above it).

## Options

### 1. Trigger gesture on `SelectionProvider`

- **Option 1A — Repeated plain click (opt-in or default on `SelectionProvider`):**
  - Click on `[A, B, C]` when nothing in the stack is solely selected (or when multiple items are selected, collapsing first): selects front-most `A`.
  - Click on `[A, B, C]` when one item in the stack is already the **sole** selection (e.g. `A`, within click threshold — never on drag): advances `Replace` to the next item behind it (`B`, then `C`, wrapping to `A`).
- **Option 1B — Modifier click (e.g. `Alt+Click` or configurable `Cycle Modifiers` on `SelectionProvider`):**
  - Plain click always targets the front-most item (or keeps current `B` if drag precedence is active); `Alt+Click` steps through overlapping candidates `[A -> B -> C -> A]`.
- **Option 1C — Both (`SetSelectionCycling` policy pin on `SelectionProvider`: `None`, `Click`, `AltClick`).**

### 2. Candidate collection

- Keep `TryBuildHitPath` unchanged as the zero-allocation fast path for hover and normal pointer delivery.
- Add a multi-hit query (`BuildHitPaths` / `CollectHitItems`) used by `SelectionProvider` at click/press resolution that walks the subtree front-to-back at `position` (honoring `HasLayout`, `IsDisplayed`, `PointerEvents.None`, `ClipArea`, inverse transforms, and `IHitTest`), yielding all enabled `Selectable` items belonging to this `SelectionProvider` in front-to-back order (deduplicated by channel).
- Decide how nested items (`parent` behind `child` at the same point) participate:
  - **Peers/leaves first, or full hit stack?** If a `ScreenRig` border overlaps a `Constraint` at `(0, 0)`, cycling `[Constraint 2 -> Constraint 1 -> ScreenRig -> Constraint 2]` lets the user reach a buried parent border too; or `Kind` / hierarchy rules can scope it.

### 3. Notifications and host sync

- Every cycle step resolves as a normal `Replace` in `SelectionProvider`, updating `SelectionBounds` and firing `OnSelectionReplace` with the newly chosen item's channel(s) so external views (such as an outliner/inspector) stay synchronized.

## To do

- [ ] Decide the trigger policy (`None` / repeated plain `Click` / modifier `Alt+Click`) and default on `SelectionProvider`.
- [ ] Decide whether nested ancestor `Selectable`s under the point join the cycle list after inner items or stay excluded behind inner hits.
- [ ] Solve the **post-cycle drag trap**: pressing and dragging at an overlap where a buried item `B` is currently selected must drag `B` rather than letting unselected `A` above it steal the press.
- [ ] Implement front-to-back multi-hit candidate collection honoring `PointerEvents`, `ClipArea`, transforms, and `IHitTest`.
- [ ] Ensure `OnSelectionReplace` and `SelectionBounds` fire on each cycle step.
- [ ] Tests:
  - three overlapping items `[A, B, C]` at `(0, 0)`: successive clicks select `C -> B -> A -> C` (front-to-back wrap);
  - multi-selection `{B, C}` clicked once collapses to front-most `C`, and the next click cycles to `B`;
  - pressing and dragging after cycling to buried movable item `B` moves `B`, not `C` on top of it;
  - items with `PointerEvents.None`, `Selectable.Enabled = false`, clipped regions, or missed `OutlineShape` interiors are skipped in the cycle stack;
  - `OnSelectionReplace` publishes the cycled target on every step.

## References

* `VL.Fu\src\Core\Interaction\Interactive.cs` (`TryBuildHitPath` at `:207-245`)
* `VL.Fu\src\Behaviors\SelectableBehavior.cs`
* `VL.Fu\src\Behaviors\SelectionProvider.cs`
* `VL.Fu\src\Behaviors\MovableBehavior.cs`
* `.github\instructions\fu-selection-instructions.md` (§1, §3, §5)
* `.github\tasks\task-interaction-14-selection-timing.md`
* `.github\tasks\task-interaction-20-selection-replace-event.md`
