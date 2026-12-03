# Task interaction-19: Selection Clear event

Depends on: [task-interaction-07-selection.md](task-interaction-07-selection.md).

Status: done; see As built. Q1 decided: Replace marquees, empty ones included, stay out.

## Goal

Let a patch observe when `SelectionProvider` accepts a Clear, even if Fu did not change any selection channels. This lets a host
clear an outliner or inspector selection that Fu cannot see.

## Repro

In LidarKit, select a rig in the outliner, then hide it. The rig stays selected and inspectable, while the rig and its children
are no longer interactive on the canvas. Click empty canvas. Fu accepts the background click, but its selection query skips the
hidden subtree, so the outliner still shows the hidden rig as selected. Hiding and inspector editing already work as intended.

## Today

- A background click is the only source of a Clear. The provider dispatches a `SelectionNotification` with
  `SelectionAction.Clear` into its own subtree (`SelectionProvider.cs:354-358`). Its constructor is internal, so nothing else
  sends one.
- The dispatched Clear is queued until the click's delivery is done (`NotificationExtensions.Dispatch`). The provider then
  receives its own request, resolves it and refreshes `SelectionBounds` (`SelectionProvider.cs:325-330`). A disabled provider
  stops before that (`:316`).
- `Resolve` (`SelectionProvider.cs:610`) collects the items with a query. It writes every deselect, then every select. For a
  Clear, every collected item deselects, whatever the modifier keys (`SelectionResolver.cs:91`).
- The query reaches only displayed, laid-out nodes (`Interactive.cs:367`; fu-selection-instructions §5 "A query"). An item that is
  display none, or inside a subtree that is, is never asked. Its channel keeps `true`. A disabled `Selectable` doesn't answer
  either. A node with `PointerEvents None` still answers and is cleared.

## Design

- Add `OnSelectionClear` to `SelectionProvider`, a caller-owned `IChannel<Unit>?`. It is a secondary event like
  `OnManipulationStart`, following the
  [behavior event pin conventions](../instructions/behavior-instructions.md):
  `public IChannel<Unit>? OnSelectionClear => _onSelectionClear;` and
  `[Fragment(Order = PinOrder.BehaviorEvent)] public void SetOnSelectionClear([Pin(Visibility = PinVisibility.Optional)] IChannel<Unit>? onSelectionClear)`.
  The pin is hidden until the user shows it.
- When the provider handles its own `SelectionAction.Clear` and `Resolve` ran, it fires
  `_onSelectionClear?.EnsureValue(Unit.Default, force: true)`. It fires after the deselections are written and after
  `RefreshBounds`, so a host reacting to the pulse reads the visible items cleared and `SelectionBounds` updated. `Resolve`
  returns whether it ran, so a Clear that arrives while a query is being answered doesn't pulse.
- It fires once per accepted Clear, even when the query found no items or no flag changed. Repeated background clicks each fire.
- It reports the action, not the outcome. It never fires on:
  - pointer down;
  - a background drag;
  - a marquee update, release or cancel, even a Replace marquee that deselects everything;
  - Replace, Add or Toggle;
  - `SelectionBounds` or the selection becoming empty any other way;
  - a disabled provider.
- Each provider fires only for its own Clear (`ReferenceEquals(selection.Provider, this)`), so nested providers stay independent.
- Without a channel, behavior is unchanged. Fu doesn't query or deselect hidden nodes. Delivery, hit testing, marquee, bounds
  and manipulation are unchanged.

## Decisions

| # | Decision |
|---|---|
| D1 | The pulse comes after `RefreshBounds`, not straight after the deselections, so the host never sees a stale `SelectionBounds` in its handler. |
| D2 | A secondary, hidden event pin at `PinOrder.BehaviorEvent`, like `OnManipulation*`. It is not the provider's main output. |
| D3 | Only the background click's Clear. A Replace marquee over empty space deselects every visible item too, but it is a marquee, so it doesn't fire (Q1). |

## Questions

- **Q1. Decided: out.** A Replace marquee, even an empty one, doesn't fire `OnSelectionClear`, which reports an accepted
  background Clear, not an empty selection. If a marquee should clear hidden selections later, that is a separate task about
  a committed Replace, with Escape covered explicitly.

## Tests

In `VL.Fu.Tests\Behaviors\SelectionTests.cs`, through the existing `Selection` fixture, with a `Recorder<Unit>` on
`SetOnSelectionClear`:

- `BackgroundClick_PulsesOnSelectionClear_AfterTheSelectionAndBoundsAreCleared`: with Front selected, a background click fires
  once. The handler reads Front `false` and `SelectionBounds` with no value.
- `BackgroundClick_OnAHiddenSelection_PulsesEveryTime_AndLeavesItsChannel`: with only Front selected and Front display none,
  two background clicks fire twice. Front's channel stays `true`.
- `BackgroundClick_WithNothingSelected_Pulses`.
- `OnSelectionClear_DoesNotPulse_OnAnItemClick_ABackgroundDrag_OrAMarquee`: an item click; a background drag in Multi mode
  past the threshold that encloses nothing and deselects the selection; Esc during a marquee.
- `OnSelectionClear_DoesNotPulse_WhenTheProviderIsDisabled`.
- `OnSelectionClear_OfAnOuterProvider_DoesNotPulseANestedOne`: alongside `OuterClear_DoesNotTouchTheItemsOfANestedProvider`.
- Without a channel, the existing `BackgroundClick_Clears_AlsoInsideTheBounds` passes unchanged.

## Documentation

- [task-interaction-07-selection.md](task-interaction-07-selection.md) §6 "Pins": add `SetOnSelectionClear`, marked as added
  by N19.
- [fu-selection-instructions.md](../instructions/fu-selection-instructions.md) §5 "A query": the background click and hidden
  items, and how a host clears what Fu can't see with `OnSelectionClear`.
- Build the solution and run `VL.Fu.Tests`. No `.vl` edits.

**LidarKit follow-up (out of scope):** Bind the event to the app's selection Clear command. Verify that hiding the rig still
leaves it inspectable, but clicking empty canvas then clears the outliner and inspector. Leave Replace unchanged.

## As built

- `SelectionProvider.SetOnSelectionClear` (`SelectionProvider.cs:241`) is an optional event pin at `PinOrder.BehaviorEvent`,
  after `SetOnManipulationCancel`. A class-remarks paragraph describes the background click and the event.
- Both `Resolve` overloads now return `bool`: `false` for a query pass, `true` once the request is resolved. The
  `SelectionNotification` case (`:346-353`) resolves, calls `RefreshBounds`, and then pulses with `force: true` only when it
  resolved a Clear. The marquee's Replace caller ignores the result.
- Tests, in `SelectionTests`:
  - `BackgroundClick_PulsesOnSelectionClear_AfterTheSelectionAndBoundsAreCleared`
  - `BackgroundClick_OnAHiddenSelection_PulsesEveryTime_AndLeavesItsChannel`
  - `BackgroundClick_WithNothingSelected_Pulses`
  - `OnSelectionClear_DoesNotPulse_OnAnItemClick_ABackgroundDrag_OrAMarquee`, which also covers an empty marquee that
    deselects every item and an Esc-cancelled one
  - `OnSelectionClear_DoesNotPulse_WhenTheProviderIsDisabled`
  - `OnSelectionClear_OfAnOuterProvider_DoesNotPulseANestedOne`

  The unbound case stays covered by `BackgroundClick_Clears_AlsoInsideTheBounds`. Mutation check: moving the pulse before
  `RefreshBounds` fails the first test. 851 tests pass.
