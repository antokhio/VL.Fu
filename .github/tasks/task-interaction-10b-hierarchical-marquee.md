# Task interaction-10b: Hierarchical marquee

Source: [requirements-vl-fu-canvas.md](../requirements/requirements-vl-fu-canvas.md) R2; decisions in [requirements-vl-fu-canvas-evaluation.md](../requirements/requirements-vl-fu-canvas-evaluation.md) Q4–Q6, Q9. Depends on: [task-interaction-07](task-interaction-07-selection.md), whose selection flow it changes. Followed by [task-interaction-10c](task-interaction-10c-selection-kind.md), which adds kinds to the rules built here.

## Goal

A marquee selects the outermost items it fully covers and skips their descendants; it reaches a descendant only when no covered `Selectable` ancestor hides it. After this task:
- the `SelectionProvider` decides every selection change (click, Shift, Ctrl, background click and marquee) from one list of its items, instead of each item deciding for itself (Q4 A);
- a marquee keeps only the outermost covered items, in Replace, Shift and Ctrl alike (Q5);
- a Shift or Ctrl marquee changes only what it adds or toggles; it deselects nothing (Q6);
- the provider writes every `false` before any `true` in one change (Q9 A), which R3 needs and 10c builds on.

```
Provider                       marquee over the whole polygon   → Polygon
└── Polygon      Selectable    marquee over two of its vertices → those two vertices
    ├── Vertex   Selectable
    ├── Vertex   Selectable
    └── Vertex   Selectable
```

## Design

### 1. Types and files

| Change | File |
|---|---|
| `SelectionAction.CollectItems`: a query that the items answer with `Offer` | `Behaviors\SelectionNotification.cs` |
| `SelectionNotification.Offer(IChannel<bool>? isSelected)`, with an internal accumulator shared by every copy, like the bounds one | `Behaviors\SelectionNotification.cs` |
| `SelectionItem`: internal record of one offer (node, channel, selected at the query, bounds, order) | `Behaviors\SelectionResolver.cs` (new) |
| `SelectionResolver`: internal static, pure; turns a request and the items into the writes | `Behaviors\SelectionResolver.cs` (new) |
| Resolves its own requests: queries, resolves, writes, then refreshes the bounds | `Behaviors\SelectionProvider.cs` |
| Answers `CollectItems` with `Offer`; no longer applies the other actions | `Behaviors\Selectable.cs` |

### 2. Flow

Requests are sent as today, so the timing doesn't change: `Selectable` dispatches Replace, Add or Toggle into the provider's subtree, and the provider dispatches Clear and Marquee. A press on an unselected item still selects it before a drag is granted.

When the provider receives one of its own requests (every action but the two queries):
1. It sends `CollectItems` as a query into its subtree, with its window-to-node matrix, like `CollectBounds`.
2. Each enabled item it concerns calls `Offer` with its `IsSelected` channel. The notification records the item's node from the sender, its bounds (`TryGetItemBounds`), its selected state, and the order of the offer.
3. `SelectionResolver.Resolve(request, items)` returns which channels get `false` and which get `true`.
4. The provider writes all the `false` ones, then all the `true` ones, with `EnsureValue`, in the order of the offers. It then refreshes `SelectionBounds`, as it does today after its own change.

The request still reaches every item. Items ignore it, but a patch may watch it.

### 3. Order and hierarchy

- The query is delivered front-most first, with children before their parents, as hit testing goes. The order of the offers is therefore the front-most order that 10c uses for ties.
- An item's **selectable ancestors** are the offered items on the path from its node up to the provider's node. A disabled `Selectable`, a node without one and an item of a nested provider don't offer, so they hide nothing.
- An item of a set is **outermost** when none of its selectable ancestors is in that set.

### 4. Rules

`C` is the set of covered items: offered items whose bounds the marquee area fully contains (`SelectionNotification.Contains`, unchanged). `O` is the set of the outermost items of `C`.

| Request | Writes `false` | Writes `true` |
|---|---|---|
| Clear | every selected item | none |
| Replace (target) | every selected item but the target | the target |
| Add (target) | none | the target |
| Toggle (target) | the target, if selected | the target, if not |
| Marquee, Replace | every selected item not in `O` | `O` |
| Marquee, Shift | none | `O` |
| Marquee, Ctrl | the items of `O` that are selected | the items of `O` that aren't |

- For a flat scene these are today's rules; only the order of the writes changes.
- A target that didn't offer (disabled, or under a nested provider) is left alone, as today.
- Only changes are written: an item that keeps its state gets no write.

### 5. Patched items

Today a patched item takes part by applying `Action` to its own state (v2 §7.1). After this task, it takes part by answering `CollectItems`: check `Concerns` with its node and call `Offer` with its channel. Applying an action itself would now write a second time, and out of order. The remarks of `SelectionNotification` and summary §7.1 change accordingly. The principle of §7 holds: the provider still reaches its items through notifications, not walks.

## Decisions

| # | Decision |
|---|---|
| D1 | The provider decides every selection change, not only the marquee, so there is one set of rules and one write order (Q4 A, Q9 A). |
| D2 | The provider writes the items' channels itself, in a query-then-write step inside the pass of its own request, rather than sending the decision back as further passes (see O1). |
| D3 | Ancestors count only through offered items: a disabled or missing `Selectable` doesn't hide its descendants. |
| D4 | `CollectBounds` stays as it is. Folding it into `CollectItems` is deferred. |
| D5 | The rules live in a pure `SelectionResolver`, so they are tested without a scene, and 10c extends them in one place. |

## Open choice

**O1. Who writes the decided state.**
- **A (recommended).** The provider writes the offered channels: one query, then the writes in a fixed order, in the same pass. Patched items offer a channel instead of applying actions; that is the breaking part.
- **B.** The provider sends the decision back: a deselect pass, then a select pass, each carrying the decided nodes, and each item writes its own channel. Patched items keep writing themselves, but they have to learn the two new passes anyway, and the order between items within a pass is the tree order again.

## Tests

`VL.Fu.Tests\Behaviors\SelectionResolverTests.cs`: the rules table, on hand-built items, without a scene:
- each row of §4, including the cases that leave items alone;
- outermost: a covered parent hides its covered child; a child under an uncovered parent is reached; a grandchild under a covered grandparent and an uncovered parent is hidden;
- Shift keeps an already selected covered descendant (Q6); Ctrl toggles a covered parent and leaves its children alone.

`VL.Fu.Tests\Behaviors\MarqueeHierarchyTests.cs`, in a scene (Front with Child, plus `AddChild` for deeper nesting):
- a marquee over the whole of Front selects Front, not Child, in Replace, Shift and Ctrl;
- a marquee over Child only selects Child;
- a disabled `Selectable` on Front doesn't hide Child;
- the items of a nested provider ignore the outer marquee;
- a patched item (a `Probe` that offers a channel) is selected by a click and by a marquee;
- with `ChannelLog`: a click that moves the selection from Back to Front writes `Back False` before `Front True`; a Replace marquee writes all its `false` before its `true`.

The existing `SelectionTests` and `GroupManipulationTests` pass unchanged.

## Docs

- Remarks of `SelectionProvider`, `Selectable` and `SelectionNotification`: the provider decides, the outermost rule, and how a patched item offers.
- `.github\summaries\summary-interaction-v2.md` §7.1: the selection row now reads "query, resolve, write".
- `.github\instructions\behavior-instructions.md` §5: `SelectionNotification` as a template for a request the provider resolves.

## As built

- O1 went with A: the provider writes the offered channels.
- `SelectionItem` is an internal record of the offer, with the node as `object` and a settable `Parent`: the index of the nearest offered item above it. `SelectionResolver.Link` sets it by walking up the nodes, so `Resolve`, `Covered` and `Outermost` work on indices only and the tests build items by hand.
- `SelectionWrites` holds the two index lists; the provider writes `Deselect`, then `Select`.
- `Offer` checks `Concerns` itself, so an item of another provider that offers anyway is ignored. `Selectable` still checks first, as it needs it for `CollectBounds` too.
- Requests are resolved only inside a pass that isn't a query, like `RefreshBounds`.
- Tests: `SelectionResolverTests` (17) and `MarqueeHierarchyTests` (9). The patched item is tested with a marquee and a background click rather than a click on it: sending a click request is `Selectable`'s internal job, and a patched item can't send one. The existing `SelectionTests` and `GroupManipulationTests` pass unchanged; 564 tests pass.

## Deferred

- One query for bounds and items (D4).
- A marquee by intersection rather than containment: not asked for.

## Risk

- Patched items that apply actions themselves keep "working" but write twice and out of order. None exist in the library or the tests; the help patches are checked by hand.
- Every change now costs one more query through the provider's subtree. Changes are rare (clicks and marquee releases), so it doesn't matter next to the bounds query that runs on every pointer input.
