# Selection bounds under a pending rotated view

## Summary

[task-interaction-18b](../tasks/task-interaction-18b-area-test.md) D3 is deferred: it leaves `SelectionProvider.RefreshBounds` as it is.

While a canvas view is written but not yet shown, the provider collects the selected items' bounds in the content's space and maps their union by `contentToNode`. Two cases are wrong:

- **Rotated view.** For pan and zoom, the only views canvas gestures produce (`CanvasProvider.cs:393`), mapping the union gives tight bounds. Under a view the patch rotated, it gives the axis-aligned box of the rotated box of the union, which is wider than the bounds the next frame measures. For one frame `SelectionBounds` is too large, and a press there can start a group drag or a marquee that the measured bounds wouldn't allow.
- **Fixed sibling.** An item outside the canvas content doesn't move with the view. It is collected through the same content mapping, so it lands where it would be if it moved with the view.

## Proposal

Measure each item directly in the space the provider will have once the view shows: collect with `windowToProvider = windowToNode · nodeToContent · contentToNode` for items inside the content, and with `windowToNode` for items outside it. Each item then maps its own area (`TryGetItemArea`) and the union of tight boxes stays tight. Pan and zoom give the same numbers as today.

## To do

- [ ] Decide how an item knows whether it is inside the content: the provider passes both mappings and the notification picks one by the item's ancestry, or the content's own notification carries the predicted mapping.
- [ ] Change `RefreshBounds` and `PredictBounds` accordingly.
- [ ] Tests in `SelectionTimingTests`:
  - a 45° view written in the same delivery as a selection: the bounds equal the next frame's measured bounds, not the box of the rotated union;
  - a selected sibling outside the canvas content: its bounds don't move while the view is pending;
  - the existing pan and zoom tests are unchanged.

## References

* `VL.Fu\src\Behaviors\SelectionProvider.cs` (`RefreshBounds`, `TryGetViewMapping`, `PredictBounds`)
* `VL.Fu\src\Behaviors\SelectionNotification.cs` (`TryGetItemArea`)
* `.github\tasks\task-interaction-18b-area-test.md` (D3)
* `.github\tasks\task-interaction-14-selection-timing.md`
