# OutlineShape: Center and Outside alignment

## Summary

[task-interaction-18a](../tasks/task-interaction-18a-hit-test.md) ships `OutlineShape` as an inside-only outline: the band runs from the box edge `Thickness` inwards, like a Yoga border. There is no `StrokeAlignment` enum or pin.

A common patch draws its frame with a Skia stroke on the box, which Skia centers on the path: half the stroke lies outside the box. An inside-only outline then misses that outer half, so a press on a visible part of the stroke falls through.

## Use case

A selectable frame drawn by `Rectangle (Stroke)` of width `t` on its `Layout`:

- drawn band: from `t / 2` outside the box to `t / 2` inside it;
- inside-only hit band: from the box edge to `t` inside it.

To match today, the patch passes `Area` = the box grown by `t / 2` and `Thickness` = `t`. It works, but every patch with a centered stroke repeats that arithmetic, and it has to recompute `Area` whenever the box size changes.

## Proposal

Add `public enum StrokeAlignment { Inside, Center, Outside }` and an `Alignment` value on `OutlineShape`, default `Inside` so nothing changes for existing patches:

| Alignment | `outer` | `inner` |
|---|---|---|
| `Inside` | `box` | `outer` shrunk by `Thickness` |
| `Center` | `box` grown by `Thickness / 2` | `outer` shrunk by `Thickness` |
| `Outside` | `box` grown by `Thickness` | `outer` shrunk by `Thickness` |

Hit inside `outer` and not inside `inner`; when `inner` is empty, all of `outer` hits; zero thickness hits nothing, as today.

## To do

- [ ] Decide whether a stroke alignment belongs on the shape or on a shared stroke-footprint contract, which stroked polygons need as well (proposal §9, task 18a D5).
- [ ] Add `StrokeAlignment` and the `alignment` pin on the `OutlineShape` node; an unknown value is ignored with a warning.
- [ ] Tests: each alignment at its edges, and a centered outline matching a Skia stroke.

## References

* `VL.Fu\src\Core\Interaction\HitShapes.cs` (`OutlineShape`)
* `VL.Fu\src\Shapes\HitShapeNodes.cs`
* `.github\tasks\task-interaction-18a-hit-test.md` (D5, D8)
* `.github\proposals\proposal-hit-and-area-testing.md` §9
