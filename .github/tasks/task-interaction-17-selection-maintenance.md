# Task interaction-17: Selection maintenance (fixes, helpers, docs)

Source: review of [fu-selection-instructions.md](../instructions/fu-selection-instructions.md) §2, §4, §6, §7 against `SelectionNotification` and `SelectionProvider`.
Depends on: [task-interaction-10c](task-interaction-10c-selection-kind.md), [task-interaction-14](task-interaction-14-selection-timing.md).
Stripped out from [proposal-hit-and-area-testing.md](../proposals/proposal-hit-and-area-testing.md) so the proposal stays focused on providable `IHitTest` and `IAreaTest`.

## Goal

Clean up minor bugs, missing patched-behavior helpers, untested paths and documentation drift in the current selection pipeline without changing default selection rules:
- invalid bounds passed to `IncludeBounds` are dropped without flipping `CollectedMovable` to true, and are reported by at most one warning per provider;
- a non-movable patched item can contribute to `SelectionBounds` without suppressing the marquee fallback inside `SelectionBounds` or firing an empty manipulation bracket;
- a patched item can map any item-local `RectangleF` into the exact space `SelectionNotification` expects, including on `0 × 0` rotated nodes and while a `CanvasProvider` view is pending;
- two offers from one node with the same channel become one item, written at most once per change and per marquee update; offers from one node with different channels stay separate items, each decided by the existing rules;
- `fu-selection-instructions.md` matches the shipped code.

## Today

1. **`BoundsAccumulator.Include` (`SelectionNotification.cs:258-280`).** `_movable |= movable` runs *before* the finiteness check, and negative widths/heights are not rejected. Passing `NaN` bounds drops the rectangle yet still marks the selection as movable. Nothing is reported.
2. **`IncludeBounds` forces `movable: true` (`SelectionNotification.cs:194`; the `bool movable` overload at `:199` is `internal`).** Any patched item calling the public `IncludeBounds(RectangleF)` marks the selection movable, so a background drag inside `SelectionBounds` becomes a group move (`SelectionProvider.cs:363`). `GroupTransaction.Begin` (`GroupTransaction.cs:100-104`) opens the bracket before any member joins, so `OnManipulationStart` / `OnManipulationEnd` fire with nothing moving, instead of a marquee being drawn. No test in `VL.Fu.Tests` calls `IncludeBounds`.
3. **No item-to-target rect mapper.** `_windowToProvider` is `private` (`SelectionNotification.cs:74`), `FuNotificationSender.WindowToNodeMatrix` is `internal` (`FuNotificationSender.cs:78`), and `TryGetItemBounds(out bounds)` (`SelectionNotification.cs:170-184`) maps only `sender.Node.Layout`. Working back from that axis-aligned box loses rotation, and a `0 × 0` node yields a point. So on a `0 × 0` node, under rotation, or during `RefreshBounds`'s pending-view content-space pass (`SelectionProvider.cs:644-669`), a patched behavior cannot map a custom local `RectangleF` into the notification's target space as `fu-selection-instructions.md` §6 suggests.
4. **Two offers from one node (`Offer`, `SelectionNotification.cs:207-220`).** Every call appends a `SelectionItem`, so two behaviors on one node give two items for the same `Node`.
   - *Same channel, different kinds* — reproduced: Front selected, `Selectable` offers its channel with kind "a", a patched behavior offers the same channel with kind "b". In a marquee over Front the "a" item is marqueed and the "b" item isn't, so the same channel gets a select from one and a deselect from the other: during the drag it was written False, True, False and ended deselected.
   - *Different channels* — `Resolve` decides each item on its own, which is right, but two lookups are keyed by node only. `SelectionResolver.Link` (`SelectionResolver.cs:49-70`, `TryAdd` at `:53`) links a child only to its parent node's first item, so `Outermost` (`:147`) ignores the parent's other items. The live-marquee baseline (`_baselineIndex`, `SelectionProvider.cs:117`, `:789`) records only the first item of a node, so the second channel is decided from the first channel's start state, and `RestoreBaseline` (`:837`) restores only the first channel on cancel.
5. **Instruction discrepancies (`fu-selection-instructions.md`).**
   - §4 groups marquee and `SelectionBounds` into *"the `SelectionProvider` node's space (the content's while a new canvas view is pending)"*, whereas `CollectItems` (`SelectionProvider.cs:624-630`) always uses the provider node's space and only `CollectBounds` (`RefreshBounds`, `:644-669`) uses content space while a view is pending.
   - §2 rule 3 omits that when `currentKind` is non-null and no covered item matches it, `Shift` and `Ctrl` marquees select nothing rather than falling back to `ShallowestKind` (`SelectionResolver.cs:183`).
   - §6's `SelectionBounds` row tells patches to map "with `TryGetItemBounds` as a reference", which can't map a custom rect (issue 3).
   - §5 doesn't say how two offers from one node count.
   - §7 G1–G3 is superseded by [proposal-hit-and-area-testing.md](../proposals/proposal-hit-and-area-testing.md).

## Design

### 1. `SelectionNotification` fixes and helpers

| Change | File |
|---|---|
| Validate finiteness and `Width >= 0 && Height >= 0` in `BoundsAccumulator.Include` *before* setting `_movable |= movable`. Invalid input changes neither `_movable` nor `_value`; it only sets an `Invalid` flag, exposed as `internal bool CollectedInvalid` | `Behaviors\SelectionNotification.cs` |
| After each `CollectBounds` query the provider reads `CollectedInvalid` and warns through its own `LogWarning`, throttled per provider (D2) | `Behaviors\SelectionProvider.cs` |
| Promote `internal void IncludeBounds(RectangleF bounds, bool movable)` to `public void IncludeBounds(RectangleF bounds, bool movable = true)` and drop the redundant single-arg overload | `Behaviors\SelectionNotification.cs` |
| Add `public bool TryGetItemBounds(RectangleF localBounds, out RectangleF bounds)` (validates `localBounds` finite and non-negative; maps through `itemToWindow · _windowToProvider`; `TryGetItemBounds(out bounds)` delegates with `sender.Node.Layout`) | `Behaviors\SelectionNotification.cs` |
| In `Offer`, if `_items` already holds an item with `ReferenceEquals(existing.Node, node)` **and** `ReferenceEquals(existing.IsSelected, isSelected)`, replace that item in its slot with the later kind; otherwise append (D3) | `Behaviors\SelectionNotification.cs` |
| `Link` gives every item of a node the same `Parent`: the first item of the nearest ancestor node that offered. Items of one node are peers: none is the parent of another. `Outermost` counts an ancestor as in the set when **any** item of that node is | `Behaviors\SelectionResolver.cs` |
| `Replace` keeps the one-kind rule across the target's items: the first target item in traversal order that has a kind sets the replacement kind, and only target items that match it select (D5) | `Behaviors\SelectionResolver.cs` |
| Key the live-marquee baseline (`_baselineIndex`) by node and channel, so each channel is decided from, and restored to, its own start state | `Behaviors\SelectionProvider.cs` |

### 2. Documentation updates

In `.github\instructions\fu-selection-instructions.md`:
- **§2 (rule 3, Kind):** note that with `Shift` or `Ctrl` and a non-null `currentKind`, a marquee that covers no item of `currentKind` changes nothing.
- **§4:** split the item-box row or clarify that only `CollectBounds` switches to content space while a new canvas view is pending; `CollectItems` is always in the `SelectionProvider` node's space.
- **§5 (A query):** two offers from one node with the same channel count as one item, and the later kind wins; offers with different channels are separate items, each decided by the rules, and a click on the node targets all of them.
- **§6:** update the `CollectBounds` override row to use `TryGetItemBounds(localRect, out var rect)` and `IncludeBounds(rect, movable)`, and say that invalid bounds are dropped with one warning on the provider.
- **Sources:** refresh the line numbers the code changes move.
- **§7:** replace the inline G1–G3 sketches with a short pointer to [proposal-hit-and-area-testing.md](../proposals/proposal-hit-and-area-testing.md).

## Decisions

| # | Decision |
|---|---|
| D1 | `IncludeBounds(RectangleF bounds, bool movable = true)` defaults `movable` to `true` for source compatibility with §6 and `summary-interaction-v2.md` §7.1, while letting non-movable patched items opt out with `movable: false`. |
| D2 | Invalid `IncludeBounds` input (`NaN`, `Infinity`, negative width or height) is dropped and never mutates `_movable` or `_value`. The accumulator only records it; the provider logs one warning through its `LogWarning` and stays quiet until a complete `CollectBounds` pass without any invalid input re-arms it. A valid `IncludeBounds` in the same pass as an invalid one doesn't re-arm it. Bounds are collected every frame, so a warning per call would flood. `TryGetItemBounds(localBounds, ...)` returns `false` for invalid input and doesn't log: the caller decides. |
| D3 | Two offers from one node with the same channel (by reference, `null` included) are one item: it keeps the first offer's slot in traversal order, and the later offer's kind wins. Bounds and selected state are the same for both. Since the channel has one item, the provider writes it at most once per change and per marquee update. Offers from one node with different channels stay separate items, each decided by the existing rules: none is forced to select and none is dropped. A click on the node targets every item of it; `Add` / `Toggle` check each item's kind on its own, as today, and `Replace` follows D5. |
| D4 | Out of scope: the same channel offered from different nodes stays two items, as today. |
| D5 | A plain `Replace` click considers every item of the target node but still honors the one-kind rule: the first target item in traversal order that has a kind sets the replacement kind, and only target items that match it select. Kindless items match any kind, as everywhere, so they always select and never set the kind. With no kinded target item, every target item selects. |
| D6 | Items of one node are peers, not ancestors of each other. A descendant counts as covered by its ancestor node when any eligible item of that node is: an item in the set `Outermost` is given, so after the kind filter of `Marqueed`. The live-marquee baseline is per node and channel, so each channel is decided from, and a cancel restores, its own starting state. |

## Tests

`VL.Fu.Tests\Behaviors\SelectionGeometryTests.cs`, `MarqueeHierarchyTests.cs` and `SelectionResolverTests.cs`:
- `IncludeBounds_MovableTrue_StartsGroupDrag_WhileMovableFalse_KeepsMarqueeFallbackAndFiresNoBracket`: a patched behavior on a selected non-movable node calls `IncludeBounds(rect, movable: false)`; dragging inside `SelectionBounds` draws a marquee and never fires `OnManipulationStart`. With `movable: true`, dragging starts a group move.
- `IncludeBounds_InvalidRect_IsIgnored_AndDoesNotMarkMovable`: `NaN`, `PositiveInfinity` and negative sizes leave `SelectionBounds` empty and `CollectedMovable` false; a drag inside where the bounds would be draws a marquee.
- `IncludeBounds_InvalidRect_WarnsOncePerProvider_UntilAPassWithoutInvalidBounds`: several frames of invalid bounds warn once, also when another item includes valid bounds in the same pass; after a frame with only valid bounds, invalid bounds warn once more.
- `TryGetItemBounds_CustomLocalRect_MapsFromZeroSizedRotatedNode_AndFollowsPendingCanvasView`: on a `0 × 0` rotated node and immediately after `CanvasProvider.Frame(...)` before `ApplyView()`, `TryGetItemBounds(localRect, out var b)` + `IncludeBounds(b, false)` produces the exact provider-space `SelectionBounds` with no jump on the next frame.
- `Offer_SameChannelTwiceOnOneNode_IsOneItem_LaterKindWins_WithoutATransientDeselect` (`MarqueeHierarchyTests`, the repro from Today 4): `Selectable` on Front with kind "a", then a patched behavior offering Front's channel with kind "b". Data rows for Front selected and unselected at the start. A marquee over Front, with its live moves, writes Front's channel nothing when it started selected and exactly one `Front True` when it didn't; never a `False`. A probe after both behaviors reads the `CollectItems` query: one item for Front, in Front's slot, with kind "b".
- `Offer_DifferentChannelsOnOneNode_SameKind_StayTwoItems_BothReachableBySelectionAndClear` (`MarqueeHierarchyTests`): `Selectable` on Front with its channel, and a patched behavior offering a second channel on Front, both kindless. A click on Front selects both, and a click on the background clears both. A marquee over Front selects both, and a marquee cancelled mid-drag with Escape restores each channel to its own start state (one selected, one not).
- `Offer_DifferentChannelsOnOneNode_MixedKinds_AClickSelectsOnlyTheFirstKind` (`MarqueeHierarchyTests`): the same with kinds "a" (`Selectable`) and "b" (patched). A click on Front selects only the "a" channel; a click on the background clears it.
- `Replace_OnANodeWithSeveralItems_SelectsThoseOfTheFirstKind` (`SelectionResolverTests`): one node with items kindless, "a", "b", "a": `Replace` selects the kindless one and both "a" items.
- `Outermost_CountsEveryItemOfTheParentNode` (`SelectionResolverTests`): Front offers two items, kinds "a" and "b", and Child below it kind "b". With all covered and current kind "b", Front's "b" item is outermost and Child is not. `Link_ItemsOfOneNode_ArePeers`: two items of one node get no parent from each other, and their child links to the node's first item.

## As built

As designed, with these differences:

- **`Link` was already right.** It walks up from the item node's *parent* to the first item of the nearest node that offered, so items of one node were peers already. Only its summary changed. `Outermost` maps each item to its node's first item and checks whether *any* item of that node is in the set, so it also holds for hand-built items whose `Parent` points at a node's other item.
- **`Offer` merge** scans back only over the trailing items of the same node: `Forward` runs a node's children, then its layer and behaviors, so the node's offers are contiguous at the end of the list.
- **`TryGetItemBounds(out bounds)`** delegates with `(0, 0, Layout.Width, Layout.Height)`, which equals `Layout`: `Layout` is already in the node's own space, and the position in the parent is the internal `LayoutInParent`.
- **`Replace` (D5)** is `TargetKind` in `SelectionResolver`: the kind of the first target item that has one, or null.
- **Baseline** is keyed by `(Node, Channel)` through a private `ItemKeyComparer` (reference equality on both). `RestoreBaseline` was unchanged: it already walks every entry.
- **Warning (D2)** is `WarnAboutInvalidBounds` in `SelectionProvider`, called after every `CollectBounds` query, which runs only in a complete, non-query pass. `NodeBase.Log` does nothing without a `NodeContext`, as in tests, so an internal `InvalidBoundsWarnings` count makes the throttle observable.
- **`IncludeBounds(movable: true)`** still opens the group bracket when no member joins (Today 2, `GroupTransaction.Begin`). That is expected for a patch that says it moves; `movable: false` avoids it, which is the fix this task needed.
- **Docs:** §2 rules 2 and 3, §3, §4, a new §5 "Several offers from one node", §6, §7 and Sources in `fu-selection-instructions.md`; the `IncludeBounds` row in `summary-interaction-v2.md` §7.1.
- **Tests:** 15, all as listed, plus `Replace_OnANodeWithSeveralKindlessItems_SelectsAll`. The same-channel test drags through (28, 28) so every live step covers Front. With the `Offer` merge, `Outermost` or the per-channel baseline reverted, the same-channel, different-channel and `Outermost` tests fail.
