---
applyTo: "VL.Fu/src/Behaviors/Selection*.cs,VL.Fu/src/Behaviors/SelectableBehavior.cs,VL.Fu/src/Styles/PointerEventsNodes.cs,VL.Fu/src/Styles/HitTestNodes.cs,VL.Fu/src/Styles/AreaTestNodes.cs,VL.Fu/src/Shapes/*.cs,VL.Fu/src/Core/Interaction/HitShapes.cs,VL.Fu/src/Core/Interaction/IHitTest.cs,VL.Fu/src/Core/Interaction/IAreaTest.cs,VL.Fu.Tests/Behaviors/Selection*.cs,VL.Fu.Tests/Behaviors/MarqueeHierarchyTests.cs,VL.Fu.Tests/Behaviors/HitTestSelectionTests.cs,VL.Fu.Tests/Behaviors/AreaTestSelectionTests.cs"
---

# Fu selection: hit testing and marquee testing

Which item a press hits and which items a marquee selects. These are two different tests, with different geometry,
different spaces and different rules, so an item can be clickable but not marquee-able, or the other way around.
Written for patches using Fu, such as LidarKit. Placement, spaces and canvas wiring are in
[fu-canvas-instructions.md](fu-canvas-instructions.md); this guide builds on its §3.

Every number here is asserted by `VL.Fu.Tests\Behaviors\SelectionGeometryTests.cs`, the hit shapes by
`HitTestSelectionTests.cs` and `Core\Interaction\HitShapeTests.cs`, and the area tests by `AreaTestSelectionTests.cs`. The visiting order and the rules for
nested items are covered by `SelectionTests.cs`, `MarqueeHierarchyTests.cs` and `DeliveryTests.cs`. Keep them in sync.

## 0. The three tests at a glance

| | Point hit test (a press) | Marquee area test | Press inside `SelectionBounds` |
|---|---|---|---|
| Decides | which node a press lands on; its item, or the background | which items a marquee selects | whether a background drag moves the group or draws a marquee |
| Geometry | the node's `HitTest` shape, or its `Layout` (0, 0, w, h) without one, exactly as drawn: rotated and scaled through the whole chain | the item's `AreaTest` bounds, or its `Layout` without one, mapped to the provider node's space as an **axis-aligned box**; never the hit shape | the union of the selected items' axis-aligned areas or boxes; never the hit shapes |
| Space | the node's own space, after the pointer goes through the inverse of the chain | the `SelectionProvider` node's space | the `SelectionProvider` node's space |
| Edges | the box: left and top inside, **right and bottom outside**; a shape decides its own | the box has to be **fully contained**, touching edges count as inside | **all edges inside** |
| Children | tested first, front to back; the first hit wins, nothing falls through | each item answers for itself; an overflowing child isn't part of its parent's box | every selected item adds its box |
| Clip (`SetOverflow` Hidden) | children are hit only inside the clip | **ignored**: a clipped-away item can be marqueed | ignored |
| `PointerEvents None` | the node and its subtree are skipped | **ignored**: the item can be marqueed | ignored |
| Not laid out, display none | skipped | skipped | skipped |
| Scaled to zero | skipped | the item gets no box and is never covered | no box |
| An empty `AreaTest` | unchanged: the `HitTest` or the box | the item gets no box and is never covered, but stays an item | no box |
| A disabled `Selectable` | the press bubbles on to ancestors | doesn't answer, but doesn't hide its children | doesn't answer |

## 1. The point hit test

A pointer press in window pixels becomes a hit path, from the root to the deepest node hit (`Interactive.TryBuildHitPath`,
`Interactive.cs:207-245`):

1. A node that isn't laid out, has display none or `PointerEvents None` is skipped with its whole subtree. So is a node whose
   chain can't be inverted, for example scaled to zero.
2. The pointer is mapped into the node's own space through the inverse of everything above it, including the caller's
   transformation and every Transformation pin. The hit box therefore rotates and scales exactly as drawn.
3. Children are asked **front to back**: the last of `OrderedChildren` first. If the node clips (overflow not Visible), only
   inside its clip area, the padding box inside the border (`Layoutable.cs:92`).
4. The first child that is hit ends the search, and its path is returned with this node on it. Siblings behind it are not asked,
   even if the child's own behaviors ignore the press.
5. Otherwise the node itself is hit when its `HitTest` says so (`Interactive.cs:239`). Without one, that is when the point is in
   `Layout` with the right and bottom edges excluded (`Interactive.cs:514`). A 0×0 node without a shape is never hit itself,
   but its children can be. A miss removes the node from the path, so the siblings behind it are asked next: a shape with a
   hole lets the pointer through to them, and the node's children are still hit, since they were asked first.

So a child that overflows its parent is hit there, and the parent is on the path (`DeliveryTests.Press_OnOverflowingChild_HitsItAndBubblesToParent`).
A press on the clipped part of a child misses it (`Press_OnClippedPartOfChild_Misses`). A press on the right or bottom edge misses
(`Press_OnRightOrBottomEdge_Misses`).

### Hit shapes

`IHitTest.HitTest(layout, localPoint)` gets `Layout` and the pointer in the node's own space, so a shape turns, scales and
pans with the node; its sizes are in the node's units. Set it with the `SetHitTest` style; Fu ships three shapes under
`Fu.Shapes`, which are `IShape`s, so the same shape can also feed `SetAreaTest` (§2 Area tests), plus `PolylineHitTest`,
which is a hit test only, and a patched class can implement `IHitTest` itself:

| Shape | Hits | Pins |
|---|---|---|
| `EmptyShape` | nothing: the node is never hit itself, its children still are | none |
| `RectShape` | `Area`, or the box without one, grown by `Inflate` on every side, half-open. A negative `Inflate` shrinks it. Without values it equals the box, so it undoes an earlier shape | `Area` (optional), `Inflate` = 0 |
| `OutlineShape` | a band `Thickness` wide along the **inside** of `Area` or the box, like a Yoga border. The hole lets the pointer through. Thicker than half the box is solid; 0 hits nothing | `Area` (optional), `Thickness` = 1 |
| `PolylineHitTest` | the segments of `Points`, within `Tolerance`, ignoring the box, so it works on a 0 × 0 node. `Closed` adds the last-to-first segment but never fills the interior; a single point hits around it; no points hit nothing. Not an `IShape`: the marquee and `SelectionBounds` keep the box | `Points`, `Closed` = false, `Tolerance` = 1 |

To match a Skia stroke of width t centered on the box, give `OutlineShape` the box grown by t / 2 as `Area` and t as
`Thickness`; built-in Center and Outside alignment is
[outline-alignment-issue.md](../issues/outline-alignment-issue.md). For a border that stays the same number of DIPs on screen,
divide by the DIPs per node unit, which the patch knows from its canvas `View`: at 1 unit = 100 DIP, `thicknessDip / (100 × zoom)`.

The shape decides only what a press and hover reach. The marquee and `SelectionBounds` measure the node's `AreaTest`, or
`Layout` without one, so a hole doesn't make the frame unmarqueeable, and an inflated hit area doesn't grow the bounds
(`HitTestSelectionTests.RectShape_Inflate_ClickOutsideLayoutHits_ButMarqueeAndSelectionBoundsStayOnLayout`). A press in the hole
of a selected frame is a press inside `SelectionBounds` (§3): it moves the selection when it can move and draws a marquee
otherwise; a click there clears.

### Bubbling

The press is then delivered along the path from the deepest node outwards (`Interactive.Forward`, `Interactive.cs:355-419`).
Each node runs, in order: its children's part of the path, its layer, and then its behaviors in pin order.

- A **layer** that returns true for input ends the delivery: the node's behaviors and all its ancestors miss it.
- A **behavior** that returns true still lets the other behaviors on the same node run, but the ancestors miss it.
- Both get a `FuNotificationSender`: the node, and the matrix from window pixels into the node's own space.

`SelectableBehavior` returns false for the press, so it bubbles on to the provider and to outer items. It returns true for the
click, so a click stops at the first item.

### Editing inside an item

A shape that is one selectable, movable item and still has editable parts, such as a polygon with its vertices, needs no
selection API of its own ([task-interaction-21](../tasks/task-interaction-21-polygon-interaction.md),
`PolygonEditingTests`):

```text
Outer: the shape's box                 Selectable + Movable, SetHitTest(EmptyShape), no SetAreaTest
  Inner: 0 × 0, at −box.TopLeft        so its space is the canvas's
    Edge: 0 × 0 at (0, 0)              HitTest pin = PolylineHitTest, Clickable with Modifiers = Ctrl
    Handle × n: small, centered        Draggable + Clickable with Modifiers = Alt, later siblings than Edge
```

- Outer's `EmptyShape` makes the empty part of an unselected box let the press through; Edge and the handles are still hit.
  A selected shape's box is inside `SelectionBounds`, so a drag there moves the selection (§3).
- Without `SetAreaTest`, the marquee and `SelectionBounds` use Outer's box.
- A plain press on Edge bubbles to Outer, which selects and drags as for any item. A Ctrl press matches Edge's filter, so the
  `Clickable` takes it: Outer neither toggles nor moves, and the click writes `OnClickPosition` in Edge's space, which is the
  canvas's. Disable the `Clickable` to make Ctrl a selection gesture again.
- A handle is a later sibling, so it wins over Edge where they overlap, and it is hit past the box when no ancestor clips.
  Its `Draggable` wins over Outer's `Movable` because it is deeper; its `Offset` stays in the press-time space while the host
  re-fits the box.
- Feed a contour that changes while it is edited through the node's `HitTest` pin, not the `SetHitTest` style: the pin is a
  plain write every frame, while a new style value restyles the node. The `PolylineHitTest` node keeps its output while the
  points are equal, also when the same list was edited in place.
- `Tolerance` is in the node's units. For a constant DIP band, divide by the DIPs per unit and the zoom:
  `toleranceDip / (100 × zoom)` at 1 unit = 100 DIP.

## 2. The marquee area test

### When a marquee starts

- The provider is in `Multi` mode, `SetMarquee` is true, and the button is in its `Marquee Buttons` (default Left).
- The press is on the background, or on an item where nothing drags with that button, or inside `SelectionBounds` when no
  selected item follows a group move (§3).
- The pointer moves past the drag threshold, 4 DIP by default (`DragGestureRecognizer.cs:75`).

### The rectangle

`MarqueeRect` runs from the press point to the current point, **in the `SelectionProvider` node's space**. Both points are
mapped by the window-to-node matrix frozen at the press (`SelectionProvider.CurrentMarquee`, `SelectionProvider.cs:986`), so a
canvas that pans during the drag doesn't skew it. It is cleared on release or cancel.

### Item geometry

On each move the provider asks its items again (`UpdateMarquee`, `SelectionProvider.cs:905`). Every item that answers offers
itself through `SelectionNotification.Offer` (`SelectionNotification.cs:279`), which takes its box from `TryGetItemArea`
(`:216`). Without an `AreaTest` on the item node, that is `TryGetItemBounds` (`:176`):

- the item node's `Layout` (0, 0, w, h), mapped from item space to window to provider space with the current matrices;
- as the axis-aligned box around that, so a rotated item is measured by the box around it;
- its own box only: children that overflow it are not included;
- no box while the item or the provider space is scaled to zero, and an item without a box is never covered.

### Area tests

`SetAreaTest` replaces the box with the node's own geometry, for the marquee and `SelectionBounds` alike: one strategy per
node, never per offer. `IAreaTest.GetBounds(layout, localToTarget)` gets `Layout` and the matrix from the node's space into the
provider's, and returns the tight axis-aligned bounds of the geometry, or nothing. The `Fu.Shapes` shapes are area tests too:

| Shape | Area |
|---|---|
| `EmptyShape` | none |
| `RectShape` | the same rectangle as its hit test, `Area` or the box grown by `Inflate`; none once a side reaches 0 |
| `OutlineShape` | the whole of `Area` or the box: a marquee contains the band exactly when it contains the rectangle. None with a zero `Thickness` |

- **An area replaces the box**: on a 0 × 0 pose node, `RectShape` with an `Area` around the drawn marker makes the marker
  marquee-able and bounds it (`AreaTestSelectionTests.AreaTest_OnAZeroSizedNode_IsMarqueedAndBoundedByItsArea`).
- **No area drops the box, not the item**: a marquee never selects it and it adds no `SelectionBounds`, while a click on its
  hit test still selects it and a background click still clears it.
- **Only the selection uses it**: the hit test is unchanged, and an area doesn't make an item movable (§3).
- **Invalid bounds**, not finite or with a negative size, are dropped like an empty area. The provider warns once per path,
  marquee items and `SelectionBounds` each, until a whole pass of that path has none, so the bounds pass every frame doesn't
  re-arm a warning the marquee keeps raising.
- For a hit slop the selection shouldn't see, connect a `RectShape` with `Inflate` to `SetHitTest` only.

### Containment and the rules

1. **Covered**: the item's box lies fully inside the marquee, touching edges included (`SelectionNotification.Contains`,
   `SelectionNotification.cs:315`; `SelectionResolver.Covered`, `SelectionResolver.cs:137`). There is no intersect mode.
2. **Outermost**: of the covered items, only those with no covered item above them (`Outermost`, `:150`). Item parents are
   linked by walking up the node tree to the nearest node that offered (`Link`, `:50`). Items of one node are peers (§5), and
   a node above counts as covered when any of its eligible items is.
3. **Kind**: with a current kind, the outermost covered items of that kind. If none is covered, a plain marquee falls back to
   the kind of the shallowest covered item, but with Shift or Ctrl it changes nothing. Without a current kind, the kind of the
   shallowest covered item decides. Items without a kind match anything (`Marqueed`, `:188`).
4. **Modifiers**: no modifier selects exactly the marqueed items and deselects the others; Shift adds them; Ctrl flips them.
   The marquee is applied against the selection before it started, so items it leaves while dragging are restored.

For a full containment test, the axis-aligned box of a rotated rectangle is exact: the rectangle is inside the marquee exactly
when its box is. The same holds for any shape measured by its tight bounds, which is why an `IAreaTest` returns bounds and
not a test.

## 3. SelectionBounds and a press inside them

`SelectionBounds` is the union of the selected items' areas or boxes, from the same `TryGetItemArea` as above, in the provider
node's space. While a canvas has a new view that isn't drawn yet, it is collected in the content's space and the union is mapped
by that view, so the bounds don't lag the content (`RefreshBounds`, `SelectionProvider.cs:730`). That keeps them tight for pan
and zoom, the views canvas gestures make; under a view the patch rotated they can be wider for that one frame
([pending-view-bounds-issue.md](../issues/pending-view-bounds-issue.md)).

A press on the background inside these bounds (Stride's `RectangleF.Contains`, all edges inside; `IsInside`,
`SelectionProvider.cs:641`):

- moves the group when a selected item follows a group move, which means an enabled `Movable` or `Transformable` is on its node,
  or a patched item included bounds with `IncludeBounds(rect, movable: true)`, the default;
- otherwise draws a marquee, as on the background outside.

An `AreaTest` changes only the bounds, so it never makes a selection movable on its own
(`AreaTestSelectionTests.AreaTest_DoesNotMakeASelectionMovable`).

The bounds are axis-aligned, so the corners of a rotated item's box count as inside even though they aren't hit
(`SelectionGeometryTests.ARotatedItem_IsHitAsDrawn_ButMeasuredAsTheBoxAroundIt`).

## 4. Coordinate spaces

| Value | Space |
|---|---|
| A press, as the behaviors receive it | window pixels; `FuNotificationSender.WindowToNodeMatrix` maps them to the receiving node |
| The hit box, or the hit shape | the hit node's own space: `Layout`, and the point the shape gets |
| An area test's input | the item node's own space: `Layout`, and a matrix from it into the space below |
| An item's area or box for the marquee (`CollectItems`) | the `SelectionProvider` node's space, always |
| An item's area or box for the bounds (`CollectBounds`) | the `SelectionProvider` node's space, or the content's while a new canvas view is pending; the provider maps the union back by the view |
| `MarqueeRect` | the `SelectionProvider` node's space, frozen at the press |
| `SelectionBounds` | the `SelectionProvider` node's space |

Put the `SelectionProvider` on the node whose space the overlay draws in. On a canvas that is usually the viewport, the node
*outside* the pan/zoom, so `MarqueeRect` and `SelectionBounds` are in viewport space and can be drawn without the view; see
fu-canvas-instructions §4.

## 5. How nested selectables are visited

### A press

The press bubbles from the deepest node hit outwards (§1), and each `SelectableBehavior` on the path sees it
(`SelectableBehavior.OnPressed`, `SelectableBehavior.cs:178`):

1. Each item finds its provider by walking up from its node's parent (`SelectionProvider.TryFind`, `SelectionProvider.cs:463`).
   A node that is both an item and a provider is an item of the provider **above** it.
2. The first item of a provider on the path takes the press (`HasItemPress`). Outer items of the **same** provider ignore that
   press and its click, so only the innermost one selects.
3. An outer item of a **different**, outer provider acts in its own scope. If an inner item already took the press, the drag
   belongs to that inner item, so the outer item selects at the press instead of waiting for the click (`TakePress`, `:263`).
4. The first item's click returns true, so outer items never see the click.

An unselected item selects at the press when something on its node drags, so the drag moves it. Otherwise it selects at the
click, and a drag from it draws a marquee. A selected item waits for the click.

### A query

The marquee and the bounds don't use the hit path. The provider sends a `SelectionNotification` to its node's whole subtree,
its own node included (`NotificationDispatcher.Query`, `NotificationDispatcher.cs:187`). It reaches every node, front-most child
first, children before their parent:

- nodes that aren't laid out or have display none are skipped with their subtree;
- clipped nodes and nodes with `PointerEvents None` are **not** skipped;
- an item answers only when the provider is its nearest one (`SelectionNotification.Concerns`, `SelectionNotification.cs:167`),
  so a nested provider's items stay out of the outer marquee (`SelectionTests.OuterClear_DoesNotTouchTheItemsOfANestedProvider`);
- a disabled `Selectable` doesn't answer, and its children still do (`MarqueeHierarchyTests.ADisabledParent_DoesntHideItsChild`).

So a background click, which clears through the same query, leaves a hidden item's channel `true`. A host that also
selects items elsewhere, such as in an outliner, clears them from `SelectionProvider.OnSelectionClear`, an optional event pin.
It fires once for every background click the provider accepts as a Clear, after the reached items are deselected and
`SelectionBounds` is refreshed, also when nothing changed. A marquee never fires it, not even one around nothing that
deselects every item, and nor do item clicks or a disabled provider
(`SelectionTests.BackgroundClick_OnAHiddenSelection_PulsesEveryTime_AndLeavesItsChannel`).

A Replace leaves a hidden item's channel `true` in the same way. `SelectionProvider.OnSelectionReplace`, an optional event
pin, receives the channels a Replace kept for every Replace the provider resolves. Those are the channels of the pressed,
clicked or right-clicked item that match the Replace's kind, in the order the item offered them. The pin is written after the
writes and `SelectionBounds`, also when nothing changed, and not when the item offered no channel. A host keeps those channels
and deselects the rest. A Replace comes from:

- a press on an unselected item, at the press, or at the click when a drag from the item draws a marquee;
- a click on a selected item without Shift or Ctrl;
- any press in Single mode;
- a `ContextMenuProvider` selecting an unselected item, before its request.

Esc during the drag that follows doesn't take the event back. Add, Toggle, Clear and the marquee don't write it
(`SelectionTests.ItemClick_PublishesTheVisibleTarget_NotAHiddenPeer`).

### Several offers from one node

A node can offer more than once, for example a `Selectable` and a patched behavior on the same node:

- **Same channel** (by reference): one item. It keeps the first offer's place, and the later offer's kind wins. The channel is
  written at most once per change and per marquee step.
- **Different channels**: separate items, each decided by the rules, and **peers**: none is the parent of another. A click on
  the node targets all of them. Add and Toggle check each item's kind on its own. A plain click keeps one kind: the first of
  the node's items, in this order, that has a kind sets it, and only the items that match it select; kindless items always do.
  A marquee decides, and a cancel restores, each channel from its own state at the start.
- The same channel offered from **different nodes** stays two items.

(`MarqueeHierarchyTests.Offer_*`, `SelectionResolverTests.Replace_OnANodeWithSeveralItems_SelectsThoseOfTheFirstKind`.)

## 6. Overriding each test

| To change | Use | Where |
|---|---|---|
| Which nodes a press can hit | `SetPointerEvents` style node, `Pointer Events` = None (Auto is the default). The node and its subtree let the press through. | `Styles\PointerEventsNodes.cs:22` |
| Where a press can hit children | `SetOverflow` Hidden on the parent: children are hit only inside its padding box | `Layoutable.cs:92` |
| The hit box itself | the `SetHitTest` style node, `Hit Test` = a shape from `Fu.Shapes` (`EmptyShape`, `RectShape`, `OutlineShape`, `PolylineHitTest`) or a patched class implementing `IHitTest`; for a test that changes every frame, the node's `HitTest` pin (§1 Editing inside an item). Empty means not set here, so the box holds. The test is compared by reference, so keep one instance while it doesn't change. Otherwise the node's layout size and position, and its Transformation pin or `SetTransform` style | `Styles\HitTestNodes.cs:27`, §1 Hit shapes |
| Stop a press before it reaches outer nodes | a Layer region that returns true for the notification. It blocks this node's behaviors and all ancestors; it does not pass the press to siblings behind. | `Interactive.cs:355-419` |
| Whether a press selects | `Selectable.Enabled`; `SelectionProvider.Enabled` | `SelectableBehavior.cs:106`, `SelectionProvider.cs:331` |
| Whether a drag draws a marquee | `SelectionProvider`: `Mode` (Multi), `Marquee`, `Marquee Buttons` (optional pin) | `SelectionProvider.cs:275`, `:306` |
| Keep an item out of the marquee | `Selectable.Enabled` false, or display none | `SelectableBehavior.cs:106` |
| Which items a marquee may mix | `Selectable.Kind` | `SelectableBehavior.cs:98` |
| An item's box for the marquee and `SelectionBounds` | the `SetAreaTest` style node, `Area Test` = a shape from `Fu.Shapes` or a patched class implementing `IAreaTest`; or the optional `Area Test` pin on the node. Empty means not set here, so the box holds. Compared by reference like `SetHitTest`. One strategy per node, for both | `Styles\AreaTestNodes.cs:28`, §2 Area tests |
| An item's box for `SelectionBounds` only | a patched `IBehavior` that, for `SelectionNotification` with Action `CollectBounds` and `Concerns(node)`, maps a rect in its node's space with `TryGetItemBounds(localRect, out var rect)` and calls `IncludeBounds(rect, movable)`. The mapping goes through the node's whole chain, so it works on a 0 × 0 or rotated node and while a canvas view is pending. `movable` (default true) says whether the item follows a group move; pass false so a drag inside the bounds still draws a marquee. To include the node's area instead, use `TryGetItemArea(out var rect)`; `TryGetItemBounds` always maps the box or the given rect. Bounds that aren't finite or have a negative size are dropped, and the provider warns once until a whole collection has none. | `SelectionNotification.cs:192`, `:216`, `:266` |
| An item that isn't a `Selectable` | a patched `IBehavior` that, for Action `CollectItems`, calls `Offer(isSelected, kind)`, which measures it by `TryGetItemArea`; see §5 for several offers on one node | `SelectionNotification.cs:279`, `MarqueeHierarchyTests.APatchedItemThatOffers_*` |
| Containment versus intersection | none; see [proposal-hit-and-area-testing.md](../proposals/proposal-hit-and-area-testing.md) | |

`SelectionNotification`, `Offer`, `IncludeBounds`, `TryGetItemBounds`, `TryGetItemArea` and `Concerns` are public and imported into VL under
`Fu`, so a patched behavior can use them.

## 7. Gaps

A hit area other than the box is the `SetHitTest` style (§1 Hit shapes,
[task-interaction-18a](../tasks/task-interaction-18a-hit-test.md)), and an item's own area for the marquee and the bounds is
the `SetAreaTest` style (§2 Area tests, [task-interaction-18b](../tasks/task-interaction-18b-area-test.md)). Still open:

- an intersecting marquee: contain only, by tight bounds; an intersect test would come as its own interface
  ([proposal-hit-and-area-testing.md](../proposals/proposal-hit-and-area-testing.md));
- tight bounds while a rotated view is pending, and a fixed sibling outside the canvas content
  ([pending-view-bounds-issue.md](../issues/pending-view-bounds-issue.md));
- filled polygon shapes for hit and area tests, and stroke alignment
  ([outline-alignment-issue.md](../issues/outline-alignment-issue.md)); a polyline hit test exists (§1 Hit shapes);
- Escape before the release of a press without a claim, such as a click on a selected item or the background
  ([escape-unclaimed-press-issue.md](../issues/escape-unclaimed-press-issue.md)).

Keeping a non-hittable item out of the marquee needs no new API: disable its `Selectable` or hide it (§6).

## Sources

- `VL.Fu\src\Core\Interaction\Interactive.cs:207-245` (hit path), `:239` (hit test or box), `:355-419` (forwarding), `:514` (point in box)
- `VL.Fu\src\Core\Interaction\IHitTest.cs`, `IAreaTest.cs`, `HitShapes.cs` (shapes, `IShape`), `PolylineHitTest.cs`; `VL.Fu\src\Styles\HitTestNodes.cs:27` (`SetHitTest`), `AreaTestNodes.cs:28` (`SetAreaTest`); `VL.Fu\src\Shapes\HitShapeNodes.cs` (shape nodes)
- `VL.Fu\src\Core\Layout\Layoutable.cs:61` (`Layout`), `:92` (`ClipArea`)
- `VL.Fu\src\Core\Interaction\NotificationDispatcher.cs:187` (subtree query)
- `VL.Fu\src\Core\Interaction\Recognizers\DragGestureRecognizer.cs:75` (threshold)
- `VL.Fu\src\Styles\PointerEventsNodes.cs:22`
- `VL.Fu\src\Behaviors\SelectableBehavior.cs:178` (press), `:207` (click), `:242` (queries, `:253` area), `:263` (`TakePress`), `:283` (`CanDrag`), `:304` (`FollowsGroup`)
- `VL.Fu\src\Behaviors\SelectionProvider.cs:157-345` (pins), `:248` (`SetOnSelectionClear`), `:264` (`SetOnSelectionReplace`), `:369-378` (a request, the Clear pulse and the Replace keep set), `:405` (background click), `:463` (`TryFind`), `:597` (`ReplaceNow`), `:641` (`IsInside`), `:687` (`PublishReplace`), `:707` (`CollectItems`), `:730` (`RefreshBounds`), `:760` (`CollectBounds`), `:793` (invalid-bounds warning, per path), `:905` (`UpdateMarquee`); `ContextMenuProvider.cs:186` (`ReplaceNow` on right click)
- `VL.Fu\src\Behaviors\SelectionNotification.cs:167` (`Concerns`), `:176` and `:192` (`TryGetItemBounds`), `:216` (`TryGetItemArea`), `:266` (`IncludeBounds`), `:279` (`Offer`), `:315` (`Contains`)
- `VL.Fu\src\Behaviors\SelectionResolver.cs:50` (`Link`), `:73` (`Resolve`), `:137` (`Covered`), `:150` (`Outermost`), `:188` (`Marqueed`), `:271` (`TargetKind`), `:286` (`Kept`)
- Tests: `SelectionGeometryTests`, `SelectionTests`, `MarqueeHierarchyTests`, `ContextMenuTests`, `DeliveryTests`, `HitTestSelectionTests`, `AreaTestSelectionTests`, `PolygonEditingTests`
