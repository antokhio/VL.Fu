# Task interaction-10a: Gesture brackets

Source: [requirements-vl-fu-canvas.md](../requirements/requirements-vl-fu-canvas.md) R1; decisions in [requirements-vl-fu-canvas-evaluation.md](../requirements/requirements-vl-fu-canvas-evaluation.md) Q1–Q3, F1. Depends on: [task-interaction-08](task-interaction-08-move-transform.md), whose `GroupTransaction` it exposes.

## Goal

A patch can tell when a manipulation starts, ends and is cancelled, so a host can make one gesture one undo step. After this task:
- `Draggable`, `Movable`, `Transformable` and `SelectionProvider` each expose a **bracket**: a bool that is true while the gesture runs, a start bang, an end bang and a cancel bang, as channels the patch owns (the N6 shape);
- a group move brackets once, on its `SelectionProvider`; a move alone brackets on the item's behavior;
- every final or restored value is written before the bool falls and the end or cancel bang fires, in the same frame.

A host binds the provider's bracket and each item's and handle's bracket to the same history scope:

```
Canvas node      SelectionProvider  IsManipulating / OnManipulationStart / End / Cancel   ← group moves
├── Item         Selectable, Movable  IsMoving / OnMoveStart / End / Cancel              ← this item moved alone
│   └── Handle   Draggable            IsDragging / OnDragStart / End / Cancel
└── Item         Selectable, Transformable  IsTransforming / OnTransformStart / End / Cancel
```

## Design

### 1. Types and files

| Change | File |
|---|---|
| `OnDragCancel` channel; start order | `Behaviors\Draggable.cs` |
| `IsMoving`, `OnMoveStart`, `OnMoveEnd`, `OnMoveCancel` | `Behaviors\Movable.cs` |
| `IsTransforming`, `OnTransformStart`, `OnTransformEnd`, `OnTransformCancel` | `Behaviors\Transformable.cs` |
| `IsManipulating`, `OnManipulationStart`, `OnManipulationEnd`, `OnManipulationCancel` | `Behaviors\SelectionProvider.cs` |
| Opens the provider's bracket at `Begin`, closes it after the last phase is delivered | `Behaviors\GroupTransaction.cs` |
| `GestureBracket`: internal struct holding the four channels a bracket opened on, with `Open`, `End`, `Cancel` | `Behaviors\GestureBracket.cs` (new) |
| `AfterDelivery(Action)`: internal, runs an action once the passes queued so far are delivered | `Core\Interaction\NotificationExtensions.cs`, `Core\Interaction\NotificationDispatcher.cs` |

### 2. Pins

Same roles on every node, named after its gesture (F1). All are `IChannel<…>?` with a `public X => _x; public void SetX(...)` pair, `[Fragment(Order = PinOrder.Behavior)]`.

Every signal is a write to a channel the patch connects, made at the moment it happens, inside the notification that causes it: `EnsureValue(bool)` for the running bool, `EnsureValue(Unit.Default, force: true)` for the bangs. Nothing is an output the patch reads each frame, so a signal can't be missed between frames, and its order relative to the value writes is the order of the writes.

| Role | `Draggable` | `Movable` | `Transformable` | `SelectionProvider` |
|---|---|---|---|---|
| Running (`bool`) | `IsDragging` (exists) | `IsMoving` | `IsTransforming` | `IsManipulating` |
| Start (`Unit`) | `OnDragStart` (exists) | `OnMoveStart` | `OnTransformStart` | `OnManipulationStart` |
| End (`Unit`) | `OnDragEnd` (exists) | `OnMoveEnd` | `OnTransformEnd` | `OnManipulationEnd` |
| Cancel (`Unit`) | `OnDragCancel` | `OnMoveCancel` | `OnTransformCancel` | `OnManipulationCancel` |

- As today for `Draggable`, connecting another channel during a gesture cancels the gesture.
- A bracket closes on the channels it opened on, so a swap never leaves a `true` behind on the old channel.

### 3. Ordering contract

| Moment | Order |
|---|---|
| Start | the bool rises → the start bang fires → the first value is written |
| End | the last value is written → the bool falls → the end bang fires |
| Cancel | the restored value is written → the bool falls → the cancel bang fires |

- All in the same frame: the host's store is synchronous and only needs the order (Q2).
- A press released under the threshold, and a gesture refused because its group is moved already, fire nothing.
- Start bangs and end or cancel bangs are written with `force: true`, like `OnDragStart` today.
- **Change to `Draggable`:** today it writes `Offset` before `IsDragging` rises. The start order above swaps that, so a handle's first write lands inside the scope.

### 4. Who brackets

| Gesture | Bracket |
|---|---|
| `Draggable` drag | the `Draggable` |
| `Movable` or `Transformable` on an item that isn't selected, or has no enabled provider above it | that behavior |
| Any gesture on a selected item under an enabled provider (the group, even a group of one) | the provider only; the driving behavior's bracket doesn't fire, and neither do the members' |
| A drag inside the provider's `SelectionBounds` | the provider |
| A marquee | nothing; it changes the selection, not the items |

### 5. Alone: synchronous

`Movable` and `Transformable` write their values themselves, so the bracket fires where the value is written:
- **Start** in `OnGranted` (`OnDragGranted`, `OnPinchGranted`), before `Publish`.
- **End** in the `Ended` case, after the last `Publish`.
- **Cancel** in `Reset`, after `_positionAtPress` / `_matrixAtStart` is written. `Reset` runs for a cancel notification, Esc, a stronger claim, disabling, and swapping a channel, so all of them close the bracket.
- `Draggable` does the same; `Reset` gets the cancel bang after `IsDragging` falls.

### 6. Group: after delivery

In a group, members write their values while they handle the `GroupManipulationNotification`, which is queued in the outbox. The provider's bracket has to close after that pass.

- **Open.** `GroupTransaction.Begin` calls the provider, which opens its bracket at once: before the `Begin` and `Apply` passes are delivered, so before any member writes.
- **Close.** `GroupTransaction.Close` queues the `End` or `Cancel` phase, then `notification.AfterDelivery(...)`. The action runs once the phase's pass is delivered, so after every member has written, and closes the bracket. The provider's final `Apply` is queued before `End` already, so on End the members hold their last value.
- **Without a pass.** When `Close` has no acting pass (no notification to queue on), the bracket closes at once.
- **Provider disabled during the move.** The transaction is marked cancelled and cancelled with the next input of the driver's pointer (N8). The bracket stays open until then and closes with the cancel, even though the provider is disabled by then.
- **Stale transaction.** A transaction whose driver lost its pointer without closing it (`IsRunning` false) closes its bracket with cancel when the next one begins, so `IsManipulating` doesn't stay true.

### 7. `AfterDelivery`

```csharp
internal static void AfterDelivery(this INotification notification, Action action)
```

- Puts `action` in the dispatcher's outbox as an item of its own, behind what is queued so far. `Drain` runs it in order, as one pass that delivers nothing.
- It counts against `MaxQueuedPasses`.
- Without an acting pass it warns and does nothing. `GroupTransaction` checks for a pass first and closes at once without one.

## Decisions

| # | Decision |
|---|---|
| D1 | One bracket per gesture: the provider's for groups, the behavior's for moves alone (Q1 A). A group of one is still a group. |
| D2 | Four roles on every node, including a start bang, so the four nodes match (F1). |
| D3 | The group's bracket closes after the delivery of its last phase, through an internal `AfterDelivery` in the dispatcher rather than a new public `GroupPhase`. |
| D4 | `Draggable` keeps its cancel behavior (zero offset, `IsDragging` false, no `OnDragEnd`) and gets `OnDragCancel` (Q3). |
| D5 | A bracket closes on the channels it opened on. |
| D6 | `Draggable` writes its first offset after `IsDragging` rises and `OnDragStart` fires. |

## Open choice

**O1. `Transformable`: a drag that turns into a pinch.** A second touch during a drag ends the drag and starts a pinch (N8). For groups, that is two transactions today.
- **A (recommended).** Two brackets: the drag ends, the pinch starts. A cancelled pinch restores to where the drag left the node, so the host gets two steps, and the cancel of the second leaves the first intact. Nothing changes in N8.
- **B.** One bracket for both: `IsTransforming` stays true across the hand-over. A cancelled pinch then has to restore to before the drag, so the cancel matches the bracket. That changes N8: the pinch keeps the drag's start value, and for groups, one transaction spans both gestures.

## Tests

`VL.Fu.Tests\Behaviors\GestureBracketTests.cs`, with a recorder in `BehaviorScene` that logs every write of several channels into one ordered list.

- `Draggable`: start order (`IsDragging` true, `OnDragStart`, then `Offset`); end order; cancel by Esc, by a stronger claim, by disabling and by swapping a channel writes zero offset, false, then `OnDragCancel`, and never `OnDragEnd`.
- `Movable` alone: start, end and cancel order, as above with `Position`; a press under the threshold fires nothing.
- `Transformable` alone: drag and pinch, end and cancel order; the drag-to-pinch hand-over as O1 decides.
- Group driven by a selected `Movable`: the provider's bracket opens before any member writes and closes after every member's last write; the driver's and members' brackets don't fire.
- Group driven by the provider (drag inside `SelectionBounds`): same.
- Group cancelled by Esc: every member's restored value is written before `IsManipulating` falls and `OnManipulationCancel` fires.
- Provider disabled during an item-driven move: the bracket closes with cancel at the next input of the pointer, after the members restore.
- A group refused because one runs already fires nothing.
- A marquee fires no bracket.
- Swapping a bracket channel during a gesture cancels it and closes the bracket on the old channels.
- `AfterDelivery`: runs after the passes queued before it, and before those queued after it.

## Docs

- Class remarks of the four nodes: the bracket, the ordering contract, and who brackets a group.
- `.github\instructions\behavior-instructions.md`: the bracket shape and the ordering contract, as the rule for any future manipulating behavior.

## As built

- O1 went with A (two brackets on the drag-to-pinch hand-over), and F1 with the start bangs as named in §2.
- `GestureBracket` (`Behaviors\GestureBracket.cs`) is the shared internal helper: `Open` keeps the channels and the owner, while `End` and `Cancel` close on those, and do nothing when the bracket is closed.
- `AfterDelivery` returns `bool` rather than `void`: false when there is no acting pass (after a warning). `GroupTransaction.Close` closes the bracket at once on false, instead of checking for a pass first. The outbox item is a `QueuedNotification` with an `Action` and no notification, and it is queued through `NotificationDispatcher.EnqueueAction`.
- Swapping one of the **provider's** bracket channels doesn't cancel the group gesture, unlike §2: the provider doesn't own the members' values, so cancelling would restore them for a pin change. The open bracket still closes on the channels it opened on, when the gesture ends.
- `Transformable.EndGroup` is renamed to `EndGesture`. It ends the bracket and any group. The drag's `Ended`, the pinch's `Ended` and the hand-over in `EndDrag` all call it.
- `SelectionProvider.OpenBracket` cancels a still-open bracket before opening, which covers the stale transaction of §6.
- Tests: `GestureBracketTests` (19), `DispatcherTests` +2 for `AfterDelivery`, and `ChannelLog` in `BehaviorScene.cs`. The `Draggable` cancel by a stronger claim and by disabling isn't repeated there; `DraggableTests` covers the writes, and the bang comes from the same `Reset`. 538 tests pass.

## Deferred

- A bracket for the selection itself (a click or marquee as one undo step): not asked for; `SelectionNotification` passes are synchronous today.
- The rotate grip (requirements D1): it drives a group like the provider's drag does, so it will bracket on the provider.

## Risk

- If a receiver throws, the outbox is dropped, and with it a queued `AfterDelivery`: the group's bracket stays open until the next transaction begins and closes the stale one.
- A host that binds both the provider's and an item's bracket to one scope relies on D1: only one of them opens per gesture.
