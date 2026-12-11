# Task interaction-10c: Selection kind

Source: [requirements-vl-fu-canvas.md](../requirements/requirements-vl-fu-canvas.md) R3; decisions in [requirements-vl-fu-canvas-evaluation.md](../requirements/requirements-vl-fu-canvas-evaluation.md) Q7–Q10, F2–F4. Depends on: [task-interaction-10b](task-interaction-10b-hierarchical-marquee.md), whose `SelectionResolver` and write order it uses. Owns the combined marquee order (Q11).

## Goal

A selection holds items of one kind; the first kind wins. After this task:
- `Selectable` has an optional `Kind` (Q7 A); null matches every kind, so a scene without kinds behaves as today (Q8);
- a click replaces the selection with the clicked item, whatever its kind;
- Shift or Ctrl on an item of another kind adds nothing;
- a marquee follows the combined order of Q10 and F3: the current kind first, otherwise the outermost items and the kind of the shallowest of them;
- an observer never sees two kinds selected at once, because every `false` is written before any `true` (10b).

## Design

### 1. Types and files

| Change | File |
|---|---|
| `Kind` (`object?`) with `SetKind`, offered with the channel | `Behaviors\Selectable.cs` |
| `Offer(IChannel<bool>? isSelected, object? kind = null)` | `Behaviors\SelectionNotification.cs` |
| `SelectionItem.Kind`; the kind rules | `Behaviors\SelectionResolver.cs` |

### 2. Pin

```csharp
public object? Kind => _kind;

/// <summary>
/// What kind of item this is, compared with Equals. A selection holds one kind: Shift and Ctrl don't add an item of
/// another kind, and a marquee keeps one kind. Null, the default, matches every kind.
/// </summary>
[Fragment(Order = PinOrder.Behavior)]
public void SetKind(object? kind = null)
```

- Kinds are compared with `Equals`. LidarKit passes a `System.Type`; an enum or a string works too.
- Changing the kind of a selected item doesn't touch the selection; the next change applies the rules (F4).

### 3. Kind terms

- Two kinds **match** when either is null or they are `Equals`.
- The **current kind** `K` is the kind of the selected items at the query: the kind of the front-most selected item whose kind isn't null. `K` is none when nothing is selected or every selected item has no kind.
- An item's **depth** is the number of its selectable ancestors (10b §3): every offered item on its path to the provider, covered or not.

### 4. Clicks

| Request | Rule |
|---|---|
| Clear | as 10b |
| Replace (target) | as 10b: the target's kind replaces the selection |
| Add (target) | as 10b if the target's kind matches `K` (or `K` is none); otherwise nothing |
| Toggle (target) | deselecting is always allowed; selecting as Add |
| Single mode | every press is a Replace, so kinds never refuse it |

### 5. Marquee: the combined order

1. `C` is the set of covered items (10b §4).
2. If `K` isn't none and some items of `C` match `K`: `R` is the outermost of those items (F2). Other kinds hide nothing here, so a marquee over a whole polygon keeps selecting its vertices while vertices are selected.
3. Otherwise:
   1. `O` is the outermost of `C`.
   2. Sort `O` by depth, then front-most first. The chosen kind is the kind of the first item in that order whose kind isn't null.
   3. `R` is the items of `O` that match the chosen kind (F3 A). Without a chosen kind (every item of `O` has none), `R` is `O`.
4. Apply `R` by mode:
   - Replace: `R` is the new selection; every other selected item gets `false`.
   - Shift: the items of `R` get `true`.
   - Ctrl: the items of `R` toggle.
   - With Shift or Ctrl, when `K` isn't none and step 2 found nothing, `R` is empty: a marquee of another kind adds nothing (Q10 step 4).

Example (F3): nothing selected; the marquee covers all of rig A and sensor S of rig B, but not rig B. `O` is rig A (depth 0) and S (depth 1), so the kind is Rig and only rig A is selected.

## Decisions

| # | Decision |
|---|---|
| D1 | `Kind` is an `object?` compared with `Equals`; null matches every kind (Q7 A, Q8). |
| D2 | In step 2, an item without a kind counts as of the current kind, as null matches every kind. |
| D3 | The marquee's kind in step 3 is the first non-null kind by depth, then front-most (F3), so a stray front-most item without a kind doesn't decide. |
| D4 | The rules extend `SelectionResolver` (10b D5); the provider's flow doesn't change. |
| D5 | Kind changes aren't watched (F4). |

## Open choices

**O1. Shift or Ctrl press on an unselected item of another kind, then a drag.** The add is refused, so the item isn't selected. Then the drag:
- **A (recommended).** Moves the item alone, with its own bracket, like any item that isn't selected. No new rule, and the host gets one undo step as usual.
- **B.** Moves nothing: the refused press blocks the item's `Movable` and `Transformable` until the pointer is released. This needs a new link from the provider's decision to the item's behaviors.

**O2. Mixed kinds the patch selected.** The patch writes `IsSelected` itself and can select two kinds.
- **A (recommended).** `K` is the kind of the front-most selected item with a kind (§3), and the selection is cleaned up by the next Replace. Shift and Ctrl add only that kind.
- **B.** Mixed kinds count as no kind, so Shift and Ctrl add anything until the next Replace.

## Tests

`VL.Fu.Tests\Behaviors\SelectionResolverTests.cs`, extended:
- clicks: Add and Toggle of another kind do nothing; Toggle deselects across kinds; Replace switches kinds; null matches both ways;
- marquee step 2: vertices selected, a marquee over the whole polygon selects its covered vertices, outermost among them only (F2);
- step 3: the F3 example; a depth tie goes to the front-most; a null-kind shallowest item defers to the next kinded one; all null keeps every outermost item;
- step 4: Shift and Ctrl with another kind add nothing; with no current kind they use step 3;
- current kind: nothing selected, only null kinds, mixed kinds as O2 decides.

`VL.Fu.Tests\Behaviors\SelectionKindTests.cs`, in a scene:
- Shift-click on an item of another kind leaves the selection as it was; Replace-click switches;
- the vertex and polygon case of step 2, and the rig and sensor case of step 3, with nested nodes;
- with `ChannelLog` subscribed like LidarKit's service: switching from kind A to kind B by a click and by a marquee writes every `False` before the first `True`;
- O1 as decided;
- a scene without kinds selects as today (the existing `SelectionTests` pass unchanged).

## Docs

- `Selectable` summary and remarks: `Kind`, and what Shift and Ctrl do with another kind.
- `SelectionProvider` remarks: the combined marquee order.
- `.github\summaries\summary-interaction-v2.md` §7.1: a row for kinds.

## As built

- O1 and O2 went with A. O1 needed no code: a refused add leaves the item unselected, so its `Movable` moves it alone.
- `SelectionItem` gained `Kind`. `SelectionResolver` gained `CurrentKind`, `Matches`, `ShallowestKind` and `Marqueed`, which is §5 steps 1–3 plus the Shift and Ctrl rule of step 4; `ResolveMarquee` then applies the mode as in 10b.
- An Add or Toggle is allowed when the target is selected or matches the current kind, so Toggle always deselects.
- Depth counts every offered ancestor, covered or not, through `SelectionItem.Parent`.
- `SetKind` only stores the kind (F4); nothing is re-checked.
- Tests: `SelectionResolverTests` gained 25 cases and `SelectionKindTests` has 7. A scene without kinds is covered by the unchanged `SelectionTests` and `MarqueeHierarchyTests`; 596 tests pass.

## Deferred

- The rotate grip (requirements D1) moves the current selection, whatever its kind, so kinds don't constrain it.
- Re-checking the selection when a kind changes (F4).

## Risk

- A host that selects through the channels can still mix kinds (O2); the rules only govern user interaction.
