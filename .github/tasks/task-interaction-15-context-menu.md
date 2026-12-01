# Task interaction-15: ContextMenuProvider

Source: session request. A behavior that tells the patch when to open a context menu, with what an Avalonia overlay needs to place it and what it was opened on.

Depends on: [task-interaction-07](task-interaction-07-selection.md) (selection), [10c](task-interaction-10c-selection-kind.md) (kind). Coexists with [task-interaction-09](task-interaction-09-canvas.md) (right-drag pan).

## Findings

### Nothing exists yet

- No behavior reacts to a right click. C4 reserves "right click without a drag" for a context menu; `CanvasProvider` pans with a right-button drag.
- `SelectableBehavior` uses a `ClickGestureRecognizer` with the default buttons (Left), so a right click on an item reaches the ancestors untouched.

### Delivery

- `Interactive.Forward` delivers deepest-first. A node whose layer or behaviors return `true` for input stops it from reaching the ancestors.
- So a provider on an ancestor (the canvas, the selection root) sees a right click on any descendant, unless something below consumes it. An item that has its own right-button `Clickable` opts out by consuming the click.
- Inside a delivery, `InteractionPass.Current.Route.Path` holds the hit path, root first. The deepest Fu node under the pointer is its last entry.

### Coordinates for Avalonia

- VL.Avalonia doesn't open native popups (`GammaTopLevelImpl.CreatePopup() => null`). Its "screen" is the client area: `PointToScreen` only multiplies by its scaling.
- Its `Notify` takes `NotificationWithPosition.Position`, which is window pixels, and subtracts its own render offset (`CompensateRenderOffset`).
- That is the same space as `PointerSample.PositionInWindow`. So the request carries window pixels as they are; Avalonia's top level does the rest. No OS screen lookup is needed.
- DIP is `PositionInWindow / Scaling`; the request carries the scaling so both are available.

### Gesture coexistence

- `ClickGestureRecognizer` fires `Clicked` on release only if the pointer didn't slip past the threshold.
- `CanvasProvider`'s right-button drag claims the pointer past its threshold, which cancels other recognizers on that pointer (`PointerCancelNotification`). So a right drag pans, and a right click without a drag opens the menu, on the same node or nested.

## Design

### 1. Node

```csharp
[ProcessNode(Name = "ContextMenuProvider (Behavior)", HasStateOutput = true, FragmentSelection = FragmentSelection.Explicit)]
public sealed class ContextMenuProvider : NodeBase, IBehavior
```

| Pin | Order | Visibility | Default |
|---|---|---|---|
| `SetOnContextMenu(IChannel<ContextMenuRequest>? onContextMenu)` | `Behavior` | visible | none |
| `SetButtons(MouseButtons buttons)` | `Behavior` | visible | `Right` |
| `SetSelectFirst(bool selectFirst)` | `Behavior` | optional | `true` |
| `SetEnabled(bool enabled)` | `Enabled` | visible | `true` |

- The constructor is `[Fragment]`.
- `MouseButtons.None` is ignored with a warning, as `SetMarquee` does.
- The request is written with `EnsureValue(request, force: true)`, so two clicks at the same spot both fire.

### 2. Trigger

- A `ClickGestureRecognizer` with `SetButtons(buttons)` and the threshold `ClickableBehavior` uses (6 DIP).
- **Press**: nothing changes yet.
- **Clicked** (release without slip): build the request (§4), write it, return `true` so ancestors (an outer provider) don't open a second menu.
- **Slipped**, cancel, or disabled: nothing is written.
- Nested providers: the innermost one wins, because it consumes the click.

### 3. Select first (Explorer style)

On the click, before the request, if `SelectFirst` is on and an enabled `SelectionProvider` sits on the same node (O3):
- Walk the route path from the deepest node up to the provider's node. The first node with an enabled `SelectableBehavior` is the **item**.
- An item of a nested selection provider (its `TryFind` isn't this node's provider) is left alone: nothing is written.
- If the item isn't selected (`SelectableBehavior.IsSelectedOn`), it becomes the only selected item at once, through `SelectionProvider.ReplaceNow(...)`.
- If it's already selected, the selection stays as it is, so the menu applies to the whole selection.
- Modifiers don't change this: a right click never toggles or adds.
- On the background (no item on the path), the selection stays as it is (O2).
- Without a `SelectionProvider` on the node, nothing is selected and nothing is reported: a context menu without selection is a valid setup.

### 4. Request

Positions only (O1). The patch reads the selection from its own selection service.

```csharp
public readonly record struct ContextMenuRequest(
    Vector2 PositionInWindow,   // pixels, what VL.Avalonia's Notify takes
    Vector2 Position,           // in the provider node's space
    float Scaling               // window pixels per DIP; DIP = PositionInWindow / Scaling
);
```

## Decisions

| # | Decision |
|---|---|
| D1 | Positions are window pixels plus scaling. No screen coordinates: VL.Avalonia's overlay lives in the same client area. |
| D2 | Select and request on the click (release), so a right-drag pan never touches the selection. |
| D3 | The provider doesn't open or draw anything; it only reports. Avalonia (or any patch) opens the menu. |
| D4 | Touch long press and the keyboard (Menu key, Shift+F10) are out of scope; they come with long press and focus. |

## Chosen

| # | Choice |
|---|---|
| O1 | The request carries positions only; the patch queries its selection service. |
| O2 | A right click on the background keeps the selection (revised after testing; was: clears it). |
| O3 | Select-first uses the `SelectionProvider` on the same node. |

## Tests

`VL.Fu.Tests\Behaviors\ContextMenuTests.cs`, using `BehaviorScene`:
- a right click on an item fires one request; the positions match the pointer in window pixels and in the provider's space; `Scaling` is the caller's;
- a right click on an unselected item replaces the selection with it, before the request is written;
- a right click on a selected item keeps a multi-selection;
- Ctrl or Shift right click doesn't toggle or add;
- a right click on the background keeps the selection; a right-drag pan keeps it too;
- an item of a nested selection provider is left alone;
- without a `SelectionProvider` on the node the request still fires;
- a right drag past the threshold fires nothing; with a `CanvasProvider` on the same node it pans instead;
- a left click fires nothing; `SetButtons(Left)` makes it fire;
- nested providers: only the inner one fires;
- an item with a right-button `Clickable` consumes the click: no request;
- `SetSelectFirst(false)` leaves the selection untouched;
- disabled: nothing; disabling mid-press cancels;
- the same click twice at the same spot fires twice (forced write).

## Docs

- `ContextMenuProvider` remarks: trigger, select-first, coordinates for Avalonia.
- `.github\instructions\behavior-instructions.md`: providers list.
- `.github\summaries\summary-interaction-v2.md`: C4 now points at this behavior.

## As built

- `VL.Fu\src\Behaviors\ContextMenuProvider.cs`, `ContextMenuRequest.cs` (a `readonly record struct`, so an unconnected channel's default is zeros, not null).
- `SelectionProvider.Send` takes a nullable target, for `Clear`.
- No `SetThreshold` pin: the recognizer's 6 DIP default, as in `ClickableBehavior`'s default.
- `Scaling` is `PointerSample.DipScaling`, so it is never zero or NaN.
- Without a `SelectionProvider` on the node nothing is logged; a menu without selection is valid.
- `summary-interaction-v2.md` had no C4 entry, so a §8.1 was added instead.
- Revised after testing in a patch: the press-time select cleared the selection on a background right click and on every right-drag pan. Now nothing changes at the press. At the click (release) an unselected item is selected synchronously through `SelectionProvider.ReplaceNow`, which resolves inside the running delivery, so the request is written after the selection. The background never changes the selection (O2 reversed).
- Tests: `VL.Fu.Tests\Behaviors\ContextMenuTests.cs`, 17 cases.

## Risk

- The selection is written at the click, so a host that logs selection changes sees it even when the menu is then dismissed. That matches Explorer.
