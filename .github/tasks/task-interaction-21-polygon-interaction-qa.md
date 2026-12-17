# Task interaction-21: Polygon interaction Q&A

2026-12-17. All six recommendations in [Polygon interaction](task-interaction-21-polygon-interaction.md#questions) are accepted. The task is approved for implementation; the checks below are acceptance criteria, not test results.

## Decisions

| # | Decision |
|---|---|
| Q1 | Hit-only `PolylineHitTest`. Outer keeps its layout for selection bounds and marquee. |
| Q2 | A configured `Modifiers` filter takes a matching press without a separate pin or pointer claim. Ancestors do not receive the press; same-node behaviors still do. Unset preserves existing behavior. |
| Q3 | Match Ctrl, Shift and Alt exactly at press. Explicit `Keys.None` matches only an unmodified press. |
| Q4 | Report the press position in node-local space using the press-time transform. |
| Q5 | Cancel pending presses locally in `Clickable` on Escape without consuming the key. Record the wider unclaimed-press divergence separately as planned. |
| Q6 | Ctrl+drag on an editing-enabled edge does nothing. Plain drag still moves the selection; Alt+drag on a handle still lets its `Draggable` win without a click. |

## Clarifications and acceptance checks

- **R1 - mutable input.** Compare current point values with the published snapshot. Mutate one point in the same list and update again: the new output must hit the new geometry and the previous output must retain the old geometry. An unchanged update must reuse the output.
- **R2 - position delivery.** Position-dependent consumers subscribe directly to `OnClickPosition`, not `OnClick` plus a cached position. After a valid click, simulate an unmappable press: `OnClick` still fires on click, but no position is published or replayed.
- **R2 - enabling mid-gesture.** With editing disabled, Ctrl+press on an unselected edge toggles selection normally. Enable editing before release. Neither click output fires for that gesture; the next matching click works.
- **R2 - Ctrl+drag.** Move beyond the click threshold on Edge, return and release. No click, position, selection change, movement or marquee. `IsPressed` clears and the next plain click works.
- **R2 - modifier changes.** Cover both directions in the press-sampling test: releasing Ctrl before pointer-up still clicks; adding Ctrl after a plain press does not trigger the Ctrl-filtered click.
- **R2 - handle lifetime.** Remove a pressed handle and replace it at the same collection index before release. Neither handle clicks. For an active drag, the original receives cancellation, not completion; the replacement receives no part of the old gesture. A fresh gesture works.
