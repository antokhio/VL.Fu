# Task interaction-20: Item selection Replace event

Depends on: [N19: Selection Clear event](task-interaction-19-selection-clear-event.md).

Status: done; see As built. Q1–Q3 decided.

## Goal

Let a host observe which selection channels a Replace from an item kept. In LidarKit, select a hidden Screen Rig in the
outliner, then click a visible Screen Rig: both stay selected. Fu can't see the hidden rig, but it knows which channels the
Replace kept. The host keeps those and deselects the rest.

## Today

- `SelectableBehavior` sends a `SelectionAction.Replace` about its node to its provider (`SelectionProvider.Send`,
  `SelectionProvider.cs:556-566`) in three places:
  - pressing an unselected item (S2) sends `PressAction` (`SelectableBehavior.cs:204`, `:272-276`): Replace in Multi mode without
    Shift or Ctrl, and **always in Single mode**, Shift and Ctrl included (`SelectionTests.SingleMode_ShiftPress_Replaces`);
  - clicking an unselected item whose drag draws a marquee sends `PressAction` with the press's keys (`:224-229`);
  - clicking a selected item sends Replace without Ctrl, Toggle with Ctrl, and nothing with Shift (`:231-235`). Alt or any other
    key still sends Replace.
- The provider resolves its own request, then refreshes `SelectionBounds` (`SelectionProvider.cs:346-353`). A disabled
  provider stops before that (`:337`). A nested item's request goes to its nearest provider (`TryFind`, `:438`).
- `Resolve` (`:634-648`) collects the items with a query that skips hidden subtrees (selection guide §5 "A query"). It writes
  the deselects, then the selects, and returns no list.
- For Replace, an item ends selected exactly when it is on the target node and matches the kind of the target's first offer
  that has one (`SelectionResolver.cs:82`, `:92`, `TargetKind` `:271`). `SelectionWrites` lists only changes, so a target that
  stays selected isn't in it.
- One node offering one channel twice is one item (`SelectionNotification.Offer`, `SelectionNotification.cs:290-297`, task 17
  D3), so the target's channels are already unique. An offer may have no channel (an unbound `Selectable`).
- `ContextMenuProvider` right-clicking an unselected item calls `SelectionProvider.ReplaceNow` (`ContextMenuProvider.cs:186`,
  `SelectionProvider.cs:572-576`). That resolves a Replace inside the running delivery, not through a `SelectionNotification`.
- No pin writes a list today. The facade takes `Spread<T>` (`FuNode.SetBehaviors`, `FuNode.cs:44`), and the core takes
  `IReadOnlyList<T>` (`Interactive.SetBehaviors`, `Interactive.cs:128`). The payload event that exists,
  `ContextMenuProvider.OnContextMenu`, is written with `force: true` (`ContextMenuProvider.cs:154`).

## Design

- Add `OnSelectionReplace` to `SelectionProvider`, a caller-owned `IChannel<IReadOnlyList<IChannel<bool>>>?` (Q2). The
  payload is built as a `Spread` internally. It is a secondary event pin, like `OnSelectionClear`, placed after it:
  `[Fragment(Order = PinOrder.BehaviorEvent)] public void SetOnSelectionReplace([Pin(Visibility = PinVisibility.Optional)] IChannel<IReadOnlyList<IChannel<bool>>>? onSelectionReplace)`.
- **Which requests publish (Q1):** every Replace the provider resolves with a target to keep, whatever the modifier keys:
  its own `SelectionNotification`, and `ReplaceNow` from a context menu (Q3). Add and Toggle don't publish. Neither do Clear,
  the marquee, or requests to another or a disabled provider.
- **Context menu (Q3):** only when `ContextMenuProvider` already calls `ReplaceNow`, that is, on right-clicking an unselected
  item. It is published after the selection and bounds update, before the menu request. Right-clicking a selected item or the
  background keeps the selection and publishes nothing.
- **Payload:** the keep set. These are the channels of the target's items that the Replace leaves selected, in the order the
  items offered them. Targets that were selected already are included, so it isn't just the select delta. Offers without a
  channel are skipped. No extra deduplication is needed (Today). No Fu node goes into the payload.
- **When:** once per resolved Replace, after the writes and `RefreshBounds`, with `force: true`. A handler reads the target
  selected and `SelectionBounds` updated (N19 D1). Nothing is published when `Resolve` didn't run (a query pass) or when the
  keep set is empty.
- **Timing follows the request.** Pressing an unselected item publishes at the press, before any drag. Esc during the move
  that follows cancels the move, not the selection, so nothing retracts the event. Clicking a selected item, or an item whose
  drag draws a marquee, publishes at the click. An item press that turns into a marquee sends no Replace, so it doesn't
  publish.
- **Implementation:** a resolver helper returns the kept indices for a Replace, with the same predicate `Resolve` uses. That
  way the payload and the writes can't disagree. The provider's `Resolve` passes out the collected items, or the kept channels,
  for the `SelectionNotification` case to publish.
- Without a binding, behavior is unchanged. Fu doesn't query or deselect hidden nodes.

## Decisions

| # | Decision |
|---|---|
| D1 | A Replace is keyed on the action, not on the keys. Single-mode Shift and Ctrl presses, and Alt clicks, replace in Fu, so the host replaces too (Q1). |
| D2 | The payload is the keep set, not the delta, so the host can apply it as is: keep these, deselect the rest. |
| D3 | It is published after `RefreshBounds`, as in N19 D1. |
| D4 | A Replace marquee stays out, empty or not (N19 Q1). A committed Replace marquee is its own task, with Escape covered explicitly. |

## Questions

- **Q1. Decided: the action, not the keys.** Publish when Fu actually resolves a Replace with a target to keep. Shift and Ctrl
  in Single mode can therefore publish; Add and Toggle in Multi mode don't. The press and click timing stays as it is.
- **Q2. Decided: `IReadOnlyList<IChannel<bool>>` at the pin.** Gamma binds that channel type directly. The payload is built
  as a `Spread` internally; no other channel type is exposed.
- **Q3. Decided: the context menu only where it calls `ReplaceNow`.** The keep set is published after the selection and
  bounds update, before the menu request. Right-clicking a selected item or the background keeps the selection and publishes
  nothing.

## Tests

In `VL.Fu.Tests\Behaviors\SelectionTests.cs`, through the `Selection` fixture, with a `Recorder<IReadOnlyList<IChannel<bool>>>` on
`SetOnSelectionReplace`:

- `ItemClick_PublishesTheVisibleTarget_NotAHiddenPeer`: Back and Front are selected, and Front is display none. Clicking Back
  publishes `[Back]` once. Front's channel stays `true`. The handler reads Back `true` and `SelectionBounds` equal to Back's
  box.
- `PressOnAnUnselectedItem_PublishesAtThePress_Once`: the down publishes `[Back]`, and the up publishes nothing.
- `ClickOnTheSelectedTarget_PublishesTheSameKeepSet_WithoutAVisibleChange`: two clicks on the selected Front publish `[Front]`
  twice.
- `Escape_AfterAPressThatSelected_DoesNotRetractIt`: Back has a `Movable`. Press, drag, then Esc: one event, and Back stays
  selected.
- `ShiftAndCtrl_TheMarquee_AndClear_DoNotPublish`, in Multi mode: Shift press, Ctrl press, Ctrl click on a selected item, a
  marquee, an Esc-cancelled marquee and a background click.
- `SingleMode_ShiftPress_Publishes` (Q1).
- `UnboundTarget_DoesNotPublish`: the target's `Selectable` has no channel.
- `DoesNotPublish_WhenTheProviderIsDisabled`, and `OuterProvider_DoesNotPublish_ForANestedItem`.
- In `ContextMenuTests`: right-clicking an unselected item publishes after the selection and before the request, with or
  without Shift or Ctrl. A selected item or the background publishes nothing.

In `MarqueeHierarchyTests`, next to the task 17 offer tests, with `Offering`:

- `Offer_DifferentChannelsOnOneNode_SameKind_AClickPublishesBoth_InOfferOrder`.
- `Offer_DifferentChannelsOnOneNode_MixedKinds_AClickPublishesOnlyTheFirstKind`: the second channel isn't in the payload.
- `Offer_SameChannelTwiceOnOneNode_AClickPublishesItOnce`.

Without a binding, the existing selection tests pass unchanged.

## Documentation

- [task-interaction-07-selection.md](task-interaction-07-selection.md) §6 "Pins": add `SetOnSelectionReplace`, marked as
  added by N20.
- [fu-selection-instructions.md](../instructions/fu-selection-instructions.md) §5 "A query": after the `OnSelectionClear`
  paragraph, describe the Replace keep set and how a host applies it. Update the Sources.
- [behavior-instructions.md](../instructions/behavior-instructions.md), event pins: an event with a payload, like
  `OnContextMenu` and `OnSelectionReplace`, writes it with `force: true`.
- Build the solution and run `VL.Fu.Tests`. No `.vl` edits.

**LidarKit follow-up (out of scope):** Bind the event to the shared selection, so that only the reported channels stay
selected. Fu's visibility policy doesn't change.

## As built

- `SelectionProvider.SetOnSelectionReplace` (`SelectionProvider.cs:264`), after `SetOnSelectionClear`. A class-remarks
  paragraph describes the event.
- `SelectionResolver.Kept` (`SelectionResolver.cs:286`) returns the indices a Replace keeps. It shares the private `Keeps`
  predicate with `Resolve`, so the payload and the writes use the same rule.
- Both `Resolve` overloads now return the collected items, or null for a query pass, instead of N19's `bool`. The request
  case (`:369-378`) and `ReplaceNow` (`:597`) call `PublishReplace` (`:687`) after `RefreshBounds`. `PublishReplace` builds a
  `Spread` of the kept channels that aren't null and writes it with `force: true` unless it is empty.
- Tests: 19 new, 870 in total.
  - `SelectionTests`, 12: `ItemClick_PublishesTheVisibleTarget_NotAHiddenPeer`,
    `PressOnAnUnselectedMovableItem_PublishesAtThePress_Once`, which also checks that it comes after the deselection and the
    bounds, `PressOnAnUnselectedItemThatCantMove_PublishesOnRelease`, `Escape_AfterAPressThatSelected_DoesNotRetractIt`,
    `ClickOnTheSelectedTarget_PublishesTheSameKeepSet_WithoutAVisibleChange`, `ShiftAndCtrl_TheMarquee_AndClear_DoNotPublish`,
    `SingleMode_AnyPress_Publishes` (None, Shift, Ctrl), `UnboundTarget_DoesNotPublish`,
    `OnSelectionReplace_DoesNotPublish_WhenTheProviderIsDisabled` and `NestedProviders_EachPublishesOnlyItsOwnItem`. That last
    one replaces the planned "outer doesn't publish": a click on Child replaces in both scopes, so the inner provider
    publishes Child and the outer one publishes Front.
  - `ContextMenuTests`, 4:
    `RightClick_OnUnselectedItem_PublishesTheReplace_AfterTheSelection_BeforeTheRequest` (None, Shift, Ctrl) and
    `RightClick_OnASelectedItem_OrTheBackground_DoesNotPublish`.
  - `MarqueeHierarchyTests`, 3: the three offer tests as planned.
- Mutation check: publishing before `RefreshBounds` fails the press test. It doesn't fail the hidden-peer test, whose bounds
  were already Back's before the click.
