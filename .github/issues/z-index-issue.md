# Sibling ZIndex for draw and hit order

Status: **deferred**: children order already covers the current cases. See [proposal-zindex.md](../proposals/proposal-zindex.md#appendix-review-2026-12-10) and [fu-canvas-instructions.md](../instructions/fu-canvas-instructions.md) §8.

## Summary

`Renderable<TSelf>.OrderedChildren` (`Renderable.cs:90`) still returns plain tree order (`=> Children`), with a remark pointing to [task-render-05-zindex.md](../tasks/task-render-05-zindex.md). Every node draws its own `Layer` first and then `OrderedChildren` forward (`Renderable.cs:127-129`), while point hit-testing (`Interactive.cs:223`) and tree broadcasts/queries (`Interactive.cs:446`) walk `OrderedChildren` backward.

Meanwhile, [task-render-05-zindex.md](../tasks/task-render-05-zindex.md) predates the shipped interaction layer:

- It lists a dependency on [task-render-04-children-layer.md](../tasks/task-render-04-children-layer.md), which is not needed to sort `OrderedChildren`.
- It proposes staging `ZIndex` on `Interactive` because `OrderedChildren` did not exist on `Renderable` yet and `Interactive.Notify` was still a stub. In the current codebase, `OrderedChildren` already lives on `Renderable<TSelf>` and is the single order read by rendering, hit-testing, and `SelectionNotification` queries alike.

## Use case

In canvas hosts such as LidarKit, structural or data-driven child lists often disagree with desired painter's order and click priority:

- **Mixed child roles under one container.** A rig's inner node hosts filters, bound sensors, constraints, plain `IDrawable` layers (such as point clouds or a background reference image), and interactive handle nodes (`IInteractable`). Without `ZIndex`, the host has to reorder viewmodel collections or split templates into extra wrapper groups just to keep a background layer behind children while keeping constraints and handles on top.
- **Dynamic elevation without mutating tree order.** Raising an active or selected item/handle above its siblings currently requires moving it in `Children`, which also perturbs Yoga layout order if used outside absolute canvas nodes and forces collection churn on selection changes.

## Proposal

Implement sibling-scoped `ZIndex` (`int`, default `0`) by updating [task-render-05-zindex.md](../tasks/task-render-05-zindex.md) to match the current `Layoutable -> Transformable -> Renderable -> Interactive` chain:

1. **Semantics.** Higher `ZIndex` draws later (visually on top) and is hit-tested first (`OrderedChildren` walked in reverse). Equal `ZIndex` values preserve tree order (stable sort by `(ZIndex, treeIndex)`).
2. **Scope.** Siblings only: a node always draws its own `Layer` before all of its `OrderedChildren`. Negative `ZIndex` values sort before `0`-z siblings, never below the parent's own `Layer`. Yoga's child list (`SetChildren`) stays in tree order so flex layout is unaffected.
3. **Surface.** Style record `ZIndexStyle(IReadOnlyList<IStyle> Inputs, int ZIndex) : Style<IFuNode>` and style node `SetZIndex` (`Optional<int>`, default `0`), plus an optional direct `ZIndex` pin if aligned with `HitTest` / `AreaTest`.
4. **Caching on `Renderable<TSelf>.OrderedChildren`.**
   - Fast path: when no child has a non-zero `ZIndex`, return `Children` directly with zero allocation.
   - Otherwise cache a sorted `TSelf[]`, invalidated on `OnChildrenChanged` and whenever a child's committed `ZIndex` changes.
   - Because `Render` (`Renderable.cs:129`), `TryBuildHitPath` (`Interactive.cs:223`), and `Query`/`Broadcast` (`Interactive.cs:446`) all go through `OrderedChildren`, rendering, pointer picking, and marquee offer precedence stay automatically in sync.

## To do

- [ ] Update [task-render-05-zindex.md](../tasks/task-render-05-zindex.md): drop the task 04 dependency and align staging with `Renderable<TSelf>.OrderedChildren`.
- [ ] Decide whether `ZIndex` is exposed via `SetZIndex` style only (like `SetPointerEvents`) or also as an optional node pin (like `SetHitTest` / `SetAreaTest`).
- [ ] Implement `ZIndex` staging, parent dirty invalidation, and the zero-allocation fast path in `OrderedChildren`.
- [ ] Tests:
  - higher `ZIndex` draws on top of a later sibling and wins `TryBuildHitPath` at an overlapping point;
  - equal `ZIndex` preserves tree order for both draw and hit-test;
  - negative `ZIndex` draws and hits behind `0`-z siblings while staying above the parent's own `Layer`;
  - Yoga flex layout is unchanged when `ZIndex` changes;
  - clearing `SetZIndex` restores tree order, and reordering `Children` re-sorts dirty cached arrays.

## References

* `VL.Fu\src\Core\Rendering\Renderable.cs` (`OrderedChildren` at `:90`, `Render` at `:113`)
* `VL.Fu\src\Core\Interaction\Interactive.cs` (`TryBuildHitPath` at `:207`, `OrderedChildren` at `:223` and `:446`)
* `.github\tasks\task-render-05-zindex.md`
* `.github\tasks\tasks-render-composition.md`
