# Escape doesn't cancel an unclaimed press

## Summary

v2 §5.4 row 4 says an Escape nobody processed sends `PointerCancel` along the path of every pressed pointer, claimed or not. The dispatcher only ends claims: `PointerClaims.AfterPass` calls `CancelClaims` for an unprocessed `KeyDownNotification` Escape (`PointerClaims.cs:238`, `:432`), and a press that took no claim keeps going.

[task-interaction-21](../tasks/task-interaction-21-polygon-interaction.md) (Q5) fixed this locally in `Clickable` only: it cancels its pending press on Escape and returns false, so the claims still end (`ClickableBehavior.cs:214`). Every other behavior that acts on a release without a claim still acts after Escape.

## Use case

A user presses on a selected item, changes their mind and presses Esc before releasing:

- `Selectable` still replaces the selection at the click, because the press on an already selected item waits for the release;
- a press on the background still clears at the release (`SelectionProvider`, background Clear and `OnSelectionClear`);
- `ContextMenuProvider` still opens its menu at the release.

The user expects Esc to abandon the gesture, as it does for a drag or a marquee.

## Proposal

Make the plumbing follow v2 §5.4 row 4: an unprocessed Escape sends `PointerCancelNotification` along the recorded press path of every pressed pointer, whether a claim exists or not, and keeps the pointers pressed. Then remove the local Escape handling from `Clickable`, whose `OnCancelled` already ends a press.

## To do

- [ ] Decide whether the cancel for an unclaimed press uses the existing press path that `AfterPass` records on Down.
- [ ] Send the cancel along that path, after the claims are cancelled, once per pointer.
- [ ] Remove the Escape case from `ClickableBehavior.Notify`, keeping its tests green.
- [ ] Tests: Esc between press and release for `Selectable` on a selected item, the provider's background Clear, and `ContextMenuProvider`; each acts on nothing, and the next gesture works.

## References

* `VL.Fu\src\Core\Interaction\PointerClaims.cs:238` (Escape), `:432` (`CancelClaims`)
* `VL.Fu\src\Behaviors\ClickableBehavior.cs:214` (the local fix)
* `ClaimsTests.UnprocessedEsc_CancelsTheClaims_AndKeepsThePointersPressed`
* `ClickableTests.Escape_DuringAPress_ClearsIsPressed_AndTheReleaseDoesNotClick_NextClickWorks`
* `.github\tasks\task-interaction-21-polygon-interaction.md` (Evaluation R2, Q5)
