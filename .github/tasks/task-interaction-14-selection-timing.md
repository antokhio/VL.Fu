# Task interaction-14: Selection timing

Source: canvas patch evaluation (session notes). Three issues the user reported:
1. the selection doesn't update the selected items in real time;
2. the selection bounds move after a drag finishes;
3. the selection bounds lag one frame behind the camera.

Depends on: [task-interaction-07](task-interaction-07-selection.md), [10b](task-interaction-10b-hierarchical-marquee.md). Provides the frame pass that the deferred fit of [task-interaction-13](task-interaction-13-canvas-limits-fit.md) would use.

## Findings

### Where the bounds come from

- `SelectionProvider.RefreshBounds` runs only inside `Notify`: at the top of every pointer input the provider receives, and after `Resolve`. It queries the items with `CollectBounds`. Each item maps its `Layout` through the `WindowToNode` of its `FuNotificationSender`, which `Interactive.Forward` builds from the node's current `LocalTransformation`.
- A node's `LocalTransformation` changes only when the patch applies a value: `SetTransformation` from a `Movable`, `Transformable` or `CanvasProvider` channel. The patch does that on the next mainloop, after the notification.
- So any bounds computed in `Notify` describe the tree as it was before this notification's writes.

### Why each issue happens

| # | Issue | Cause |
|---|---|---|
| 2 | Bounds move after a drag ends | During a group drag each move refreshes the bounds first and then applies the delta, so the bounds are always one move behind. On release, `Ended` applies the last delta and no later input refreshes the bounds, so they stay stale. The next mouse move refreshes them, and they jump to where the items are. |
| 3 | Bounds lag the camera | The `CanvasProvider` writes `View`, and the content's transformation changes on the next mainloop. The bounds are in the provider's node space; if the provider sits on the canvas node, outside the view, they depend on the view. They're refreshed by the next input, which computes them from the view the patch has applied by then: always one event behind, and stale after the last one. |
| 1 | Selection not updated in real time | Two causes, both real. (a) The marquee selects on release only (`DragPhase.Ended` dispatches `SelectionAction.Marquee`), by design in 07 and 10b. (b) The patch's own writes to `IsSelected` show in the bounds only with the next pointer input; that's documented in the `SelectionProvider` remarks. |

### Ordering limit

- A frame in vvvv runs the patch's mainloop first (channels are read and applied, layout is calculated), then renders.
- A value Fu writes into a channel at render time reaches the patch on the next mainloop. So refreshing after the apply settles the bounds but still shows them one frame late while things keep moving.
- Getting them on time needs either a value written in the same notification as the item writes (§3), or bounds in a space the camera doesn't change (§4).

## Design

### 1. Frame pass (shared infrastructure)

A behavior can ask for one delivery per frame, after the patch has applied its values. That delivery runs inside a pass, so it can query its subtree as in `Notify`.

| Change | File |
|---|---|
| `internal interface IFrameReceiver { bool WantsFrame { get; } }` | `Core\Interaction\IFrameReceiver.cs` |
| `internal sealed class FrameNotification : NotificationBase`, classified `Control` | `Core\Interaction\FrameNotification.cs`, `NotificationClassifier.cs` |
| After `Sweep`, `RunFrame()` walks the displayed tree and, for each behavior that is an `IFrameReceiver` with `WantsFrame`, delivers one `FrameNotification` along its path with `Direct` set to that behavior, using the snapshot route the claims already use (`Delivery.Along`) | `Core\Interaction\NotificationDispatcher.cs` |
| `OnRenderingAsRoot` calls `Sweep` and then `RunFrame` | `Core\Interaction\Interactive.cs` |

- The walk costs O(nodes) per frame, about as much as the render walk. It skips a tree without receivers quickly if `Interactive` counts its frame receivers when `SetBehaviors` runs (O2).
- A receiver gets the frame only while its node is displayed and attached, like input. Writes made from a frame delivery go through the outbox like any other.
- A tooltip render doesn't run the frame pass (the `IsTooltip` guard already skips `OnRenderingAsRoot`).

### 2. Settled bounds

- `SelectionProvider : IFrameReceiver`. `WantsFrame` is true while it is enabled and `SelectionBounds` is connected.
- On `FrameNotification` it calls `RefreshBounds`. `EnsureValue` writes only on change, so a still scene costs a query per frame and no writes.
- This fixes issue 2 (the bounds settle at the frame after release), issue 3 once motion stops, and issue 1(b). The remark "shows up with the next pointer input" goes.
- `RefreshBounds` stays at the top of `Notify` as well, because the press uses the bounds to decide between a group move and a marquee.

### 3. On-time bounds during a group move

- When the group drive starts, the provider keeps `_boundsAtStart`.
- Each `Apply` writes `SelectionBounds = map(GroupDelta(), _boundsAtStart)` in the same notification as the items' channels, so the patch reads both in the same mainloop.
- A translation maps exactly. A `Transformable` group delta with rotation maps to the axis-aligned box of the rotated rectangle, which is the box the settled refresh will compute.
- Movers that aren't the provider (an item's own `Movable` dragging the group) go through `GroupTransaction`. The transaction gets an internal callback to the provider with the same delta, so the same rule applies.
- The frame refresh replaces the predicted box with the measured one once the patch has applied the values; they agree unless the patch alters the values.

### 4. Bounds space (camera lag)

See O3, decided C (D5): the bounds stay in node space, and a `CanvasProvider` on the same node hands its new view to the provider when it writes it, so the bounds are mapped through it in the same delivery.

### 5. Live marquee (issue 1a)

See O1. Recommended:
- At the marquee's grant, collect the items once, as `Resolve` does, and keep the selection as it was (`_baseline`).
- On each move, resolve `SelectionAction.Marquee` against the baseline with the current area, then write only the items whose result differs from what they show now: every deselect before any select, as in 10b.
- On release nothing more is written.
- On cancel (Esc, a lost pointer, disabled), the baseline is written back, deselects first.
- Item bounds are taken once at the grant. A camera move during a marquee (wheel while dragging) refreshes them on the next move.

## Decisions

| # | Decision |
|---|---|
| D1 | The frame delivery is targeted and opt-in (`IFrameReceiver`), not a broadcast, so VL layers and other behaviors never see `FrameNotification`. |
| D2 | `RefreshBounds` keeps its place in `Notify`; the frame pass adds a refresh, it doesn't move it. |
| D3 | During a group move the bounds are predicted from the delta and written with the items (§3); the frame pass corrects them. |
| D4 | O1: A. The marquee selects live while dragging; a cancel restores the baseline. |
| D5 | O3: C. Built first as A (`SetBoundsSpace(Node \| Content)`), then replaced: with `Content` the bounds were drawn inside the content and the marquee outside it, and a visual inside the content scales with the zoom. Node space with the canvas's view handed over keeps both visuals on the canvas node, on time and at a constant size. |

## Open choices

All decided: O1 A (D4), O2 B (see As built), O3 C (D5).

**O1. Live marquee.**
- **A (recommended).** Select live while dragging (§5): the items show their state as the marquee covers them; cancel restores the baseline.
- **B.** Keep selection on release. Issue 1 then means only 1(b), which §2 fixes.

**O2. Finding frame receivers.**
- **A (recommended).** `Interactive` keeps a count of `IFrameReceiver` behaviors in its subtree, updated by `SetBehaviors` and on attach or detach. The walk only enters subtrees with a nonzero count.
- **B.** Walk every displayed node every frame. Simpler, O(nodes) always.

**O3. Bounds space.**
- **A.** `SetBoundsSpace(SelectionBoundsSpace space = Node)` with `Node` (today) or `Content` (the provider node's first child, as `CanvasProvider` defines it). With `Content` the camera doesn't change the bounds, so issue 3 goes away entirely; the visual goes inside the content.
- **B.** Keep node space and accept a one-frame lag during camera motion; it settles when the camera stops (§2).
- **C (chosen).** Have `CanvasProvider` tell the provider its view delta, so the provider predicts the bounds as in §3. That couples two behaviors.

## Tests

`VL.Fu.Tests\Behaviors\BehaviorScene.cs`:
- `Frame()`: applies the channels the scene's patch stand-in would apply (the items' `Movable` and `Transformable` channels and the canvas view to their nodes), calculates layout, then calls the root's `OnRenderingAsRoot` path (`Render` with a test canvas, or an internal `RunFrame` hook).

`VL.Fu.Tests\Core\Interaction\FramePassTests.cs`:
- a receiver with `WantsFrame` gets one `FrameNotification` per frame, in its node's space;
- one without, or on a hidden or detached node, gets none;
- VL layers and other behaviors on the same node get nothing;
- a tooltip render runs no frame pass;
- writes from the frame delivery reach the outbox in order;
- O2 if A: the count follows `SetBehaviors` and tree changes.

`VL.Fu.Tests\Behaviors\SelectionTimingTests.cs`:
- issue 2: a group drag ends, `Frame()`, and the bounds equal the items' box with no further input;
- during a group drag the bounds written with each move equal the box after `Frame()` (translation, and a rotation through `Transformable`);
- issue 3: the camera view changes and the bounds move in the same delivery, before the patch applies the view;
- issue 1(b): the patch writes `IsSelected`, `Frame()`, and the bounds include the item;
- issue 1(a) with O1 A: items covered mid-drag are selected; uncovering deselects; Shift and Ctrl work against the baseline; Esc restores it; the write order keeps deselects first;
- the existing `SelectionTests`, `MarqueeHierarchyTests`, `SelectionKindTests` and `GroupManipulationTests` pass, with changes only where O1 moves the selection from release to mid-drag.

## Docs

- `SelectionProvider` remarks: the timing paragraph (frame refresh, on-time bounds during group moves), and the marquee paragraph if O1 is A.
- `.github\summaries\summary-interaction-v2.md`: the frame pass, in the orchestration section next to `Sweep`.
- `.github\instructions\behavior-instructions.md`: how a behavior opts into frames.

## As built

§1, the frame pass, was built first for [task-interaction-16](task-interaction-16-canvas-framing.md); §2–5 followed with O1 A and O3 C.

- **O2: B.** `RunFrame` walks every displayed node each frame (`Interactive.CollectFrames`, reached through `INotificationRoot`); no receiver count. The render walks them anyway, and it is simpler. A count can be added later if it shows in a profile.
- `Renderable.OnRenderingAsRoot` now receives the render's `CallerInfo`, which the frame passes run with. `Interactive` creates the dispatcher there if no notification has yet, so a request made before any input is still applied.
- `FrameNotification` isn't in `NotificationClassifier`: it is internal, and only `RunFrame` delivers it, with an explicit control delivery.
- `RunFrame` collects all receivers first, then runs each frame as its own pass and drains the outbox after it. A receiver that starts wanting a frame during the pass gets it on the next frame.
- `BehaviorScene.Frame()` lays the scene out and calls the root's `OnRenderingAsRoot` through a test hook; it doesn't apply channels, which the tests that need it do themselves.
- `FramePassTests` (7): one frame per render, the node's space, `WantsFrame` false, a hidden ancestor, only the receiver, parents first, a dispatch from a frame delivered in that frame. The tooltip case is covered by the existing `Renderable` guard and its tests.

§2–5, in `SelectionProvider`:

- **§3 without a transaction callback.** The group phases are already dispatched into the provider's node, so `Notify` handles a `GroupManipulationNotification` of its own transaction before the enabled check: `Begin` keeps the bounds and the window mappings at the start, `Apply` writes the start bounds conjugated by `DeltaInWindow`, `Cancel` writes the start bounds back, `End` stops predicting. Every driver (the provider, an item's `Movable` or `Transformable`) is covered the same way. `GroupManipulationNotification` gained an internal `DeltaInWindow`.
- While a prediction runs, the refresh at the top of `Notify` measures but doesn't write, so several moves within one frame never write the stale, measured box in between. The frame refresh always writes and corrects the prediction.
- With rotation the prediction is the box of the rotated start box, which contains the measured one; the frame replaces it.
- **§4.** Every `CanvasProvider` view write goes through `WriteView`, which hands the content's new mapping, `T(PivotInNode) · View · T(−PivotInContent)`, to a `SelectionProvider` on the same node with the notification being delivered (`OnViewWritten`). The provider then asks for the bounds in the content's space, through the content's current `LocalTransformation` (added to `IInteractionNode` for this), maps them through the new view and writes them at once, whichever of the two behaviors comes first. It keeps doing so until the content's transformation changes, which means the patch applied the view; a patch that never applies it gets measured bounds after two of the provider's frames. During a group move the camera shows in the bounds with the next frame. A view written by a setter's cancel has no notification, so it shows with the next frame. `SelectionBounds` and `MarqueeRect` are both in node space.
- The pin order: `SetMarquee(bool enabled, MouseButtons buttons)` made a second `Enabled` pin, which VL placed with `SetEnabled`'s. It is now `SetMarquee(bool marquee, MouseButtons marqueeButtons)`, with the buttons an optional pin.
- **§5.** The items are collected on every move, not once at the grant, so their bounds follow a camera that moves mid-drag. The baseline is keyed by node and keeps the state first seen, so an item found later in the drag joins it. The modifiers come from the latest sample, so Shift or Ctrl can change mid-drag. The release writes nothing more and no longer dispatches `SelectionAction.Marquee` (it stays in the enum and in `Resolve`). The baseline is restored without a pass, so the setters that cancel (`SetEnabled(false)`, `SetMarquee(false)`, `SetMode(Single)`, `SetMarqueeRect`) restore it too.
- `SelectionTests`: the marquee test now asserts the selection mid-drag instead of on release. The other suites passed unchanged.
- `BehaviorScene.AddChildren` creates several children at once.
- `SelectionTimingTests` (22): §2 frame refresh and `WantsFrame`; §3 drag by an item and by the provider (the written sequence, no stale step), release, Esc, pinch scale, rotation; §4 framing in either behavior order, the wheel, a pan and its cancel, a patch that doesn't apply the view, a press after the camera moved; §5 live select and deselect, the write order, Shift, Ctrl, Esc, disable, and the bounds following the live selection.

## Risk

- A query per provider per frame. Large item counts are fine in practice (the render walks them too), but O2 A keeps idle trees cheap.
- The live marquee writes `IsSelected` many times per drag; hosts that log selection changes (LidarKit's service) see every step. A host that needs only the final result can use the provider's gesture brackets if the marquee gets them (it doesn't today, 10a).
