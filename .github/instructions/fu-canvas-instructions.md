---
applyTo: "VL.Fu/src/Core/Transform/**/*.cs,VL.Fu/src/Behaviors/CanvasProvider*.cs,VL.Fu/src/Styles/AnchorNodes.cs,VL.Fu/src/Styles/TransformNodes.cs,VL.Fu.Tests/Behaviors/Canvas*.cs"
---

# The Fu canvas pipeline

How a Fu node is placed, transformed, drawn and hit, and how to wire a pan/zoom canvas with selectable items on it.
It is written for patches using Fu, such as LidarKit, and every number in it is asserted by
`VL.Fu.Tests\Behaviors\CanvasPipelineTests.cs`. Keep the two in sync.

## 0. Which Fu you are on

This describes Fu after N12 (`task-interaction-12-transform-origin.md`), which changed the transform origin. N12 is a breaking change:

| | Before N12 | From N12 |
|---|---|---|
| Nodes | `SetTransformOrigin` only | `SetTransformOrigin` and `SetTransformOrigin (Ratio)` |
| `SetTransformOrigin` takes | −1..1 of the box, (0, 0) is the center | layout units from the top-left corner |
| Default origin | the center | the top-left corner, (0, 0) |
| `SetTransformOrigin (-1, -1)` means | the top-left corner, which is the new default | one layout unit up and left of the top-left corner |

To check your build, look for the `SetTransformOrigin (Ratio)` node in the node browser. If it exists, everything below applies.

## 1. Anchor and transform origin

They are independent, and they do different things:

- **The anchor** is the point of the box that lands on the layout position. It moves the box without the transformation, and siblings keep their places.
- **The transform origin** is the pivot, the point the Transformation pin rotates and scales about. It moves nothing while the Transformation is identity or a pure translation.

| Value | `SetAnchor` (units) | `SetAnchor (Ratio)` | `SetTransformOrigin` (units) | `SetTransformOrigin (Ratio)` |
|---|---|---|---|---|
| default | top-left corner | top-left corner | top-left corner | top-left corner |
| (0, 0) | top-left: the box's corner is on the position | top-left | pivot on the top-left corner | pivot on the top-left corner |
| (0.5, 0.5) | half a layout unit into the box | **the center is on the position** | half a layout unit into the box | **pivot on the center** |
| (−1, −1) | the point one unit up-left of the corner is on the position, so the box moves 1 unit down-right | the point one box-size up-left of the corner is on the position, so the box moves a whole size down-right | **pivot one unit up-left of the corner, outside the box** | pivot one box-size up-left of the corner |

Here "units" means the layout units of the node's parent: DIPs for a root in a window, and whatever the patch lays out in under a canvas.
The unit and ratio variants replace each other; the last one in the style chain wins.

Sources:
- `VL.Fu\src\Styles\AnchorNodes.cs:113-170`
- `VL.Fu\src\Styles\TransformNodes.cs:33-87`
- `VL.Fu\src\Core\Transform\Transformable.cs:75-86` (`PivotInNode`) and `:241-245` (anchor)

## 2. The transform composition

Each node maps its own space into its parent's space with `LocalTransformation` (`Transformable.cs:247-258`). Written in Skia column order, where the rightmost factor applies first:

```
LocalTransformation = T(B + P) · M · T(−P)

B = RootOrigin + LayoutPosition − Anchor      the box's top-left corner in the parent (BoxInParent, Transformable.cs:124-138)
P = OriginOffset + OriginRatio × LayoutSize   the pivot in the node's own space (PivotInNode, Transformable.cs:79-86)
M = the Transformation pin, or the SetTransform style
```

So a local point p lands at `B + P + M(p − P)` in the parent.

- `LayoutPosition` is where Yoga placed the box in the parent. `RootOrigin` is non-zero only on a root, where it is the top-left of the area it was laid out into.
- The pivot term disappears when **P = 0**, which is the default origin, or when M is a pure translation. Then the node maps as `T(B) · M`.
- With the default anchor and origin and a box at position (0, 0), **`LocalTransformation` is exactly M**: local (0, 0) goes through M with no offset.
- With anchor ratio 0.5, origin ratio 0.5 and position (0, 0), `LocalTransformation = M · T(−center)`: the box's center goes to M(0, 0), which is M's translation, and M rotates and scales about the center.
- The window position of a point is the product of every `LocalTransformation` from the root down to its node. Render and hit testing both use this chain (`Renderable.cs:116-125`, `Interactive.cs:207-245`).
- M is a Stride matrix, so in a patch `A * B` applies A first, then B. A pose is `RotationZ(θ) * Translation(x, y)`, and `RotationZ(90°)` maps (x, y) to (−y, x).
- Use the Transformation pin or the `SetTransform` style on a node, not both. The style commits only when its value changes, so a value written to the pin holds until the style changes (`Transformable.cs:154-161`).

## 3. Spaces: what is where

| What | Space | Value |
|---|---|---|
| `Node.Layout` | the node's own space | `(0, 0, width, height)`: always the top-left corner, whatever the anchor and transformation (`Layoutable.cs:61`) |
| What a node's layer draws | the node's own space | (0, 0) is the box's top-left corner and (width, height) its bottom-right. The canvas already has `LocalTransformation` concatenated, and children render in the same space (`Renderable.cs:116-125`). |
| `Renderable.Bounds` | the parent's space, or the caller's for a root | the axis-aligned box around `Layout` mapped by `LocalTransformation`. It doesn't include any ancestor, so the canvas view is not in an item's bounds. It is null before the first layout, and a value set with `SetBounds` is returned as it is (`Renderable.cs:50`, `:186-200`). |
| The hit box | the node's own space | `Layout`, with the right and bottom edges excluded, or the node's `HitTest` shape when the `SetHitTest` style gives one; the shape gets `Layout` and the pointer in this space. The pointer goes through the inverse of the whole chain, so the hit box rotates and scales exactly as drawn. A node whose box is 0×0 is never hit itself unless its shape says so, but its children can be. Children are asked front to back, and only inside the clip when the node clips. Nodes that aren't laid out, have display none, have `PointerEvents None` or are scaled to zero are skipped (`Interactive.cs:170-245`). |
| Selection bounds | the `SelectionProvider` node's space, or the content's space while a new view isn't shown yet | `Layout` of **the node carrying `Selectable`**, mapped there as an axis-aligned box (`SelectionNotification.cs:160-180`) |
| Notifications a behavior receives | window pixels, with the node's own space one step away | `FuNotificationSender` carries the node and its window-to-node matrix, built from the same chain (`Interactive.cs:355-395`) |

How a press is hit-tested, how a marquee tests its items, and how each can be changed are covered in
[fu-selection-instructions.md](fu-selection-instructions.md).

## 4. Known-good canvas wiring

Viewport → World → Outer item → Inner content. In this wiring, 1 canvas unit = 100 DIP, and everything is laid out in **DIPs**.

| Node | Style | Transformation | Behaviors | Its space |
|---|---|---|---|---|
| **Viewport** | fills the window (`SetSize`, or `SetBounds` on the root) + `SetOverflow Hidden` + `SetJustifyContent Center` + `SetAlignItems Center` | identity | `CanvasProvider` with `SetView` = the View channel; `SelectionProvider` | DIPs; (0, 0) is the viewport's top-left corner |
| **World**, the Viewport's first child | `SetSize (0, 0)` | **exactly the View value** | none | world DIPs; (0, 0) is the viewport's center |
| **Outer**, one per item | `SetPositionType Absolute` + `SetSize (16, 16)` + `SetAnchor (Ratio) (0.5, 0.5)` + `SetTransformOrigin (Ratio) (0.5, 0.5)` + `SetJustifyContent Center` + `SetAlignItems Center` | `Pose`, or `Scaling(1/zoom) * Pose` to keep the marker's size on screen | `Selectable`, `Movable`, `Transformable`, and so on | the box: (0, 0)–(16, 16), with the sensor at (8, 8) |
| **Inner**, the Outer's only child | `SetPositionType Absolute` + `SetSize (0, 0)`; no position, anchor or origin | identity, or `Scaling(zoom)` when Outer is counter-scaled | none | **the sensor frame: (0, 0) is the sensor, axes follow the pose, DIPs** |

Why each setting is there:

- **World's Transformation must be the View and nothing else.** `CanvasProvider` zooms about the cursor and checks `SetPanLimit` assuming its first child maps as `T(pivot) · View · T(−pivot)` (`CanvasProvider.cs:698-742`). A units scale composed into World breaks both.
  - To work in canvas units instead of DIPs, either multiply poses by 100 before they reach Fu, or add a separate 0×0 node under World whose Transformation is `Scaling(100)` and lay the items out in units below it. Then the 16 DIP sizes in this table become 0.16. Yoga doesn't round, since `YogaConfig.PointScaleFactor` is 0 by default, so fractional sizes are fine.
- **The Viewport centers World:** a 0×0 child centered by `JustifyContent` and `AlignItems` lands on the viewport's center, so world (0, 0) is at the center.
- **The Outer box is centered on the pose:** with anchor 0.5 and position (0, 0), its center sits on World (0, 0), and the Transformation then moves it to the pose.
  - The ratio origin of 0.5 makes the pose rotate, and the counter-scale shrink, about the center rather than the corner.
  - Fu has no ratio position, so the anchor is what centers the box.
- **The Outer box is the clickable and selectable box,** since the hit box and the selection bounds are both its `Layout`. Put `Selectable` on Outer, not on a 0×0 node. To click a larger or hollow area without growing the bounds, give Outer a `SetHitTest` shape, such as `RectShape` with an `Inflate`; the marquee and `SelectionBounds` stay on `Layout` (fu-selection-instructions §1). To marquee and bound a different area, such as a marker drawn around a 0×0 pose node, give that node a `SetAreaTest` shape, such as `RectShape` with an `Area` (fu-selection-instructions §2 Area tests).
- **Inner cancels the box offset:** Outer's `JustifyContent` and `AlignItems` Center put the absolute 0×0 Inner, which has no insets, at the box's center (8, 8), without knowing the box's size.
  - Inner's Transformation undoes only the counter-scale, so **Inner → World is exactly `Pose`** at every zoom.
- **Draw scans in Inner's layer around (0, 0), in DIPs.** For scans in metres, scale by 100 at the start of the layer's own transformation. Child FuNodes of Inner live in the same sensor frame.
  - Inner is 0×0 and never hit itself, so clicks on the scans only reach the Outer box. To make the scans clickable, give a child node a real size.
- **Don't add a `SetTransformOrigin` in units.** From N12 its (−1, −1) is a pivot outside the box, not the top-left corner (§0, §6).

## 5. Repro with expected coordinates

The setup is the wiring of §4: Viewport 800 × 600 at the window origin, so world (0, 0) is window (400, 300); marker 0.16 × 0.16 units = 16 × 16 DIP; 1 unit = 100 DIP.
- "Cross" is a cross drawn in World's layer at world (0, 0).
- "Inner (0, 0)" and "Inner (10, 0)" are points drawn in Inner's layer.
- `Outer.Bounds` is in World's space.
- All coordinates below are window pixels unless noted.

| # | View | Outer Transformation | Cross | Outer (0, 0) / (16, 16) | `Outer.Bounds` (World) | Inner (0, 0) | Inner (10, 0) | Hits |
|---|---|---|---|---|---|---|---|---|
| 1 | identity | identity | (400, 300) | (392, 292) / (408, 308) | (−8, −8, 16, 16) | (400, 300) | (410, 300) | (392, 292) and (407.9, 307.9) are Outer; (408, 300) is the Viewport |
| 2 | identity | `Translation(100, 0)`, +1 unit X | (400, 300) | (492, 292) / (508, 308) | (92, −8, 16, 16) | (500, 300) | (510, 300) | (500, 300) is Outer; (400, 300) is the Viewport |
| 3 | identity | `RotationZ(90°) * Translation(100, 0)` | (400, 300) | (508, 292) | (92, −8, 16, 16) | (500, 300) | (500, 310) | (500, 300) is Outer |
| 4 | `Scaling(2)`, zoom 2 | `Translation(100, 0)` | (400, 300); world (100, 0) → (600, 300) | (584, 284) / (616, 316) | (92, −8, 16, 16) | (600, 300) | (620, 300) | (586, 286) is Outer |
| 5 | `Scaling(2)` | `Scaling(0.5) * Translation(100, 0)`, counter-scaled; Inner `Scaling(2)` | (400, 300) | (592, 292) / (608, 308): still 16 px | (96, −4, 8, 8) | (600, 300) | (620, 300) | (593, 293) is Outer; (586, 286) is the Viewport |

- In row 3, the box rotates about its center. Its (0, 0) corner, at (−8, −8) from the sensor, turns to (+8, −8).
- In row 5, the marker keeps its pixel size, while Inner's frame and so the scans still zoom with the view.

To compare pivots, use the rotated pose of row 3 and change only Outer's origin:

| Outer's origin | Inner (0, 0), window | Inner (0, 0), world | Error |
|---|---|---|---|
| `SetTransformOrigin (Ratio) (0.5, 0.5)` | (500, 300) | (100, 0) | none: the marker is on the pose |
| none, the default top-left | (484, 300) | (84, 0) | −16: the box turned about its corner |
| `SetTransformOrigin (-1, -1)`, units | (482, 300) | (82, 0) | −18: the box turned about a point outside it |

With an identity or pure-translation pose, all three rows agree. That is why a pivot mistake shows only once the item rotates or scales.

## 6. Reading a wrong offset

Local (0, 0) of a node lands at `B + P − M_linear·P + M_translation` in its parent, where `M_linear` is M without its translation. Compared with the pivot-free case, an origin P adds `(I − M_linear)·P`. For `SetTransformOrigin (-1, -1)` in units, that is:

| M's linear part | Extra offset of local (0, 0), in the parent's units |
|---|---|
| identity, or a translation only | none |
| `Scaling(s)` | `(1 − s)·(−1, −1)`. For a counter-scale s = 0.01 this is about (−1, −1), which is ×100 = **−99 DIP up-left** once a parent scales by 100 |
| `RotationZ(90°)` | `(−2, 0)` |

Two other things move a marker that is otherwise correct:

| Change | Effect |
|---|---|
| Removing `SetAnchor (Ratio) (0.5, 0.5)` | moves the box **down-right** by half its size (+8, +8 DIP here), never up-left |
| A units scale inside World | breaks the cursor-centered zoom and the pan limit, not the static placement |

So an item that sits far up-left after "drop the anchor, add `SetTransformOrigin (-1, -1)`" is most likely the units origin under a scale: Fu from N12 read (−1, −1) as a pivot outside the box, where the old Fu read it as the top-left corner.

## 7. What a patch like LidarKit should change

| Area | Change |
|---|---|
| Style settings | Remove `SetTransformOrigin (-1, -1)`. On the Outer item, use `SetAnchor (Ratio) (0.5, 0.5)` + `SetTransformOrigin (Ratio) (0.5, 0.5)` + `SetJustifyContent Center` + `SetAlignItems Center` + an absolute position type. On Inner, use only an absolute position type and `SetSize (0, 0)`. |
| Frame matrices | World = View only. Outer = `Pose`, or `Scaling(1/zoom) * Pose` for a marker with a fixed pixel size. Inner = identity, or `Scaling(zoom)` to undo the counter-scale. Poses in DIPs (unit × 100), or a separate units node below World. |
| Layer coordinates | Draw the marker in Outer's layer within (0, 0)–(16, 16), centered at (8, 8). Draw scans and any children in Inner's layer around (0, 0), in DIPs (metres × 100). |
| Selection | `Selectable` on Outer, whose 16 × 16 box is both the hit box and the selection bounds. A `SetHitTest` shape on Outer changes only what a click reaches; a `SetAreaTest` shape changes only what the marquee and the bounds measure. |

Verify a change with row 3 of §5, a rotated pose, since an identity pose hides pivot mistakes.

## 8. Draw and hit order

Fu has no z-index ([proposal-zindex.md](../proposals/proposal-zindex.md#appendix-review-2026-12-10)). The order of `Children` decides both:

- **Drawing:** a node draws its own `Layer` first, then clips when its overflow isn't visible, then draws its children first to last, so the last child is on top (`Renderable.cs:113-157`). The clip cuts the children, not the node's own layer.
- **Clicks and hover:** children are asked last to first, and the first one hit wins. The node itself is tested only after all its children missed (`Interactive.cs:207-245`).
- **Broadcasts and selection queries:** children last to first as well (`Interactive.cs:426-464`). "Front-most" in the selection rules means this order.

So a patch orders by connecting or sorting its children:

| Want | Do |
|---|---|
| A background behind every child | Draw it in the parent's `Layer`; it is never hit, and clicks fall through to the parent. Or make it the first child when it must be a node. |
| A background behind `World` in the viewport | The viewport's `Layer`. `World` must stay the first child (§4). |
| A HUD above the canvas | A later sibling of `World`, with `PointerEvents None` unless it takes clicks. |
| The selected or dragged item on top | Sort the children spread by "is selected", last on top. Absolute items don't move; a running drag isn't cancelled, since claims follow the parent chain (`PointerClaims.cs:337`). In a flex layout a reorder moves the item, which is where z-index would be needed. |
| A plain layer, such as a point cloud, between two child nodes | Wrap it in an absolute FuNode with `SetSize (0, 0)` and `PointerEvents None`, and draw it in that node's `Layer`. A 0×0 node still draws. |
| Something above everything, outside its parent's clip | Not possible yet; that is the overlay ([task-render-06-overlay.md](../tasks/task-render-06-overlay.md)). |
