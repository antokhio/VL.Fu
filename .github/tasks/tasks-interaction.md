# Interaction: tasks

The design and the phase plan are in [summary-interaction-v2.md](../summaries/summary-interaction-v2.md); v1 ([summary-interaction.md](../summaries/summary-interaction.md)) is superseded. Each phase below becomes one `task-interaction-NN-*.md` file when it is cut. A phase is done when the solution builds and `VL.Fu.Tests` passes.

| # | Phase | Task file | Depends on | Status |
|---|---|---|---|---|
| N1 | Plumbing: `Interactive`, `OrderedChildren`, `PointerEvents` style, the `Behaviors` pin group | [task-interaction-01-plumbing.md](task-interaction-01-plumbing.md) | none | done |
| N2 | Delivery: `Forward`, `FuNotificationSender`, delivery classes, classification, broadcast/hit/target routes, hit test | [task-interaction-02-delivery.md](task-interaction-02-delivery.md) | N1 | done |
| N3 | Orchestration: `NotificationDispatcher`, `InteractionPass`, outbox, snapshot routes, `Dispatch`/`Query`, `HoverTracker`, touch promotion | [task-interaction-03-orchestration.md](task-interaction-03-orchestration.md) | N2 | done |
| N4 | Claims: `PointerClaims`, requests and resolution, `PointerCaptureNotification`, `PointerCancelNotification`, lifetime rules, the `SetBehaviors` diff | [task-interaction-04-claims.md](task-interaction-04-claims.md) | N3 | done |
| N5 | Recognizers, `PointerInput.TryRead` | [task-interaction-05-recognizers.md](task-interaction-05-recognizers.md) | N1 | done |
| N6 | Headless behaviors: `Hoverable`, `Clickable`, `Draggable`, `Pinchable` | [task-interaction-06-behaviors.md](task-interaction-06-behaviors.md) | N4, N5 | done |
| — | Milestone: headless widgets patched | | N6 | |
| N7 | Selection: `Selectable`, `SelectionProvider`, `SelectionNotification`, bounds query | [task-interaction-07-selection.md](task-interaction-07-selection.md) | N6 | done |
| N8 | `Movable`, `Transformable`, `GroupTransaction`, `GroupManipulationNotification` | [task-interaction-08-move-transform.md](task-interaction-08-move-transform.md) | N7 | done |
| N9 | `CanvasProvider` | [task-interaction-09-canvas.md](task-interaction-09-canvas.md) | N6 | done |
| N9b | `Scrollable`: wheel and drag scroll, writing `IChannel<Vector2>` applied to the content's transformation; range from the first child's layout | [task-interaction-09b-scroll.md](task-interaction-09b-scroll.md) | N9 | done |
| N10a | Gesture brackets: start, end and cancel channels on `Draggable`, `Movable`, `Transformable` and `SelectionProvider`; values before signals | [task-interaction-10a-gesture-brackets.md](task-interaction-10a-gesture-brackets.md) | N8 | done |
| N10b | Hierarchical marquee: the provider resolves every selection change and selects the outermost covered items; deselects before selects | [task-interaction-10b-hierarchical-marquee.md](task-interaction-10b-hierarchical-marquee.md) | N7 | done |
| N10c | Selection kind: `Selectable.Kind`, one kind per selection, the combined marquee order | [task-interaction-10c-selection-kind.md](task-interaction-10c-selection-kind.md) | N10b | done |
| N11 | Docs | | N10c | |
| N12 | Top-left transform origin: offset plus ratio like the anchor, `SetTransformOrigin` and `SetTransformOrigin (Ratio)`, no −1..1 | [task-interaction-12-transform-origin.md](task-interaction-12-transform-origin.md) | none | done |
| N13 | Canvas limits: `ZoomMin`/`ZoomMax`, an optional `PanLimit` area; the world-units setup; fit deferred | [task-interaction-13-canvas-limits-fit.md](task-interaction-13-canvas-limits-fit.md) | — | done |
| N14 | Selection timing: a frame pass after the patch applies, settled and on-time selection bounds, a live marquee | [task-interaction-14-selection-timing.md](task-interaction-14-selection-timing.md) | N10c | done |
| N15 | `ContextMenuProvider (Behavior)`: right click without a drag reports a `ContextMenuRequest` (window pixels, node space, scaling); the press selects first like Explorer, through the `SelectionProvider` on the same node | [task-interaction-15-context-menu.md](task-interaction-15-context-menu.md) | N10c | done |
| N16 | Canvas framing: `Frame(rect, padding)`, `Frame(center, zoom)` and `FrameRegion` extension nodes, applied on the next frame; a call cancels gestures | [task-interaction-16-canvas-framing.md](task-interaction-16-canvas-framing.md) | N14 §1 | done |
| N17 | Selection maintenance: `IncludeBounds(bounds, movable)` finiteness/movable fix, `TryGetItemBounds(localRect, ...)`, single-offer-per-node guard, selection guide sync | [task-interaction-17-selection-maintenance.md](task-interaction-17-selection-maintenance.md) | N10c, N14 | done |
| N18a | Providable hit test: `IHitTest`, `SetHitTest`, `EmptyShape`, `RectShape`, `OutlineShape`; hollow frames and hit slop, selection unchanged | [task-interaction-18a-hit-test.md](task-interaction-18a-hit-test.md) | none | done |
| N18b | Providable area test (optional): `IAreaTest.GetBounds`, `SetAreaTest`, one strategy per node for marquee and `SelectionBounds`, contain only | [task-interaction-18b-area-test.md](task-interaction-18b-area-test.md) | N17, N18a | done |
| N19 | Selection Clear event: optional `OnSelectionClear` pulse even when no visible selection changed | [task-interaction-19-selection-clear-event.md](task-interaction-19-selection-clear-event.md) | N7 | done |
| N20 | Item selection Replace event: optional `OnSelectionReplace` reports the channels an item click chose to keep | [task-interaction-20-selection-replace-event.md](task-interaction-20-selection-replace-event.md) | N19 | done |
| N21 | Polygon interaction (LidarKit): `PolylineHitTest`; `Clickable` modifier filter that takes a matching press, press position, Escape cancel; V1 editing hierarchy pinned by tests | [task-interaction-21-polygon-interaction.md](task-interaction-21-polygon-interaction.md) | N18a, N18b, N20 | done |


