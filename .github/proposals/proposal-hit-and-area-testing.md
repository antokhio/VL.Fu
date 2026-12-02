# Proposal: Providable `IHitTest` and `IAreaTest`

> Code samples are guidance for the shape of the implementation, not code to copy.

Status: **reviewed**, see §9. Cut into [task-interaction-18a](../tasks/task-interaction-18a-hit-test.md) (hit test, done) and [task-interaction-18b](../tasks/task-interaction-18b-area-test.md) (area test, done).
Builds on [proposal-interaction-architecture.md](./proposal-interaction-architecture.md) §6.3 ("Optional Pluggable `IHitTest` Strategy") and [summary-interaction-v2.md](../summaries/summary-interaction-v2.md) §2 & §7.1.
Supersedes §7 (G1–G3) of [fu-selection-instructions.md](../instructions/fu-selection-instructions.md). Minor fixes and documentation sync from that review are split out into [task-interaction-17-selection-maintenance.md](../tasks/task-interaction-17-selection-maintenance.md).

---

## 1. Context & Motivation

Today every Fu node has a single hard-coded geometry for both interaction tests: its Yoga `Layout` box `(0, 0, Width, Height)`.

* **Point hit test** (`Interactive<TSelf>.TryBuildHitPath`): tests `localPoint` against `[0, Width) × [0, Height)` in the node's own space.
* **Area test** (`SelectionNotification.TryGetItemBounds` → `SelectionResolver.Covered` and `RefreshBounds`): maps `(0, 0, Width, Height)` into the `SelectionProvider` node's space as an axis-aligned rectangle.

That works for solid rectangular widgets, and for small `16 × 16` markers whose scans live on a `0 × 0` child ([fu-canvas-instructions.md](../instructions/fu-canvas-instructions.md) §4). It breaks down in four real cases that arise in UI components and canvas tools like LidarKit:

1. **Frames (border-only hit test, hollow interior):**
   A visual frame — a group frame, ROI rectangle, rig boundary, or window bezel — is drawn as an outline around a hollow interior.
   * Today, giving the frame `Layout = (W, H)` makes its entire filled interior eat every pointer press: siblings behind the frame cannot be clicked, and clicking or dragging on empty background inside an unselected frame hits the frame instead of clearing the selection or starting a marquee.
   * `SetPointerEvents(None)` skips the node *and* its whole subtree, so the border and children stop working too.
   * Returning `true` from a `Layer` region only swallows the notification before behaviors/ancestors see it; `TryBuildHitPath` has already stopped walking siblings behind the node.
   * Making the frame `0 × 0` lets interior clicks pass through, but collapses both its border hit target and its marquee/`SelectionBounds` box to a point.
2. **Pose-anchored canvas items (`0 × 0` or `16 × 16`) with larger or asymmetric area bounds:**
   In the standard canvas wiring ([fu-canvas-instructions.md](../instructions/fu-canvas-instructions.md) §4), an `Outer` item node keeps a fixed `16 × 16` or `0 × 0` layout centered on its `Pose` so ratio `Anchor` and `TransformOrigin` never drift when children or vertices move. A rig spanning several sensors, or a mask shape spanning world coordinates, needs its marquee coverage and `SelectionBounds` to test its geometric bounds without resizing `Outer.Layout` into a click-blocking wall.
3. **Small handles with forgiving hit slop:**
   A `6 × 6` DIP polygon vertex or screen point wants a `16 × 16` DIP click/touch target (`IHitTest`) while keeping a tight `6 × 6` box for marquee selection and `SelectionBounds` (`IAreaTest`).
4. **Non-rectangular shapes (mask polygons, polylines, circles, diamonds):**
   * Clicking near a diagonal segment or inside an arbitrary polygon cannot be approximated by an axis-aligned `RectangleF` (`SetHitArea(Optional<RectangleF>)` would still hit the whole bounding box).
   * Under rotation, `SKMatrix.MapRect(Layout)` computes the AABB of the local AABB (bloating a rotated circle or triangle by up to $\sqrt{2}$), whereas transforming a polygon's vertices or an ellipse analytically yields the exact tight `SelectionBounds` and exact marquee coverage.

---

## 2. Requirements

| # | Requirement |
|---|---|
| R1 | **Providable in C# and VL.** `IHitTest` and `IAreaTest` are small public interfaces using Stride math (`RectangleF`, `Vector2`, `Matrix`, `Optional<RectangleF>`) so patches and external libraries (e.g. LidarKit) can implement custom strategies alongside Fu's built-ins. |
| R2 | **Clean fall-through & child priority.** When `IHitTest` returns `false`, nested children are still tested first (gated only by `ClipArea`), and if none hits, `TryBuildHitPath` pops the node and continues testing siblings behind it and the background. `HoverTracker` follows the same hit path automatically. |
| R3 | **Independent yet shareable.** A node can override only `IHitTest`, only `IAreaTest`, or **both from the same shape instance** (built-in geometric shapes implement both `IHitTest` and `IAreaTest`). |
| R4 | **Style-chain native, zero steady-state churn.** `SetHitTest` and `SetAreaTest` participate in `Stylable`'s `BeginStyle` / `Stage*` / `EndStyle` pipeline (`later wins`; `null` pin passes inputs through). Built-in shape nodes cache their immutable output like `StyleNode`, so steady-state frames do one reference check. |
| R5 | **First-class selection integration.** `SelectableBehavior` and `SelectionNotification` use the active `IAreaTest` for both marquee testing (`CollectItems`) and `SelectionBounds` (`CollectBounds`), preserving `FollowsGroup` so custom bounds never trigger phantom group moves. |
| R6 | **Clean layering.** `IHitTest`, `IAreaTest`, `AreaTestMode`, and built-in geometric strategies live in `VL.Fu.Core` (`Core` never references `VL.Fu.Behaviors`). |
| R7 | **Zero cost when unset.** When `HitTest` and `AreaTest` are `null`, `TryBuildHitPath` and `SelectionNotification` run today's exact `Contains(Layout, local)` and `SKMatrix.MapRect` paths with no allocations or `SKMatrix → Matrix` conversions. |

---

## 3. Core Interfaces & Spaces

Namespace: `VL.Fu.Core.Interaction` (imported into VL with the rest of Fu).

```csharp
namespace VL.Fu.Core.Interaction
{
    /// <summary>
    /// Decides whether a pointer position in a node's own space hits that node.
    /// </summary>
    public interface IHitTest
    {
        /// <summary>
        /// Returns true when <paramref name="localPoint"/>, in the node's own space where (0, 0) is its top-left corner,
        /// hits the node laid out with <paramref name="layout"/>.
        /// </summary>
        bool HitTest(RectangleF layout, Vector2 localPoint);
    }

    /// <summary>
    /// How an <see cref="IAreaTest"/> compares a node's geometry against a target rectangle.
    /// </summary>
    public enum AreaTestMode
    {
        /// <summary>
        /// The geometry must lie completely inside the target rectangle, touching edges included.
        /// </summary>
        Contain = 0,

        /// <summary>
        /// Any overlap between the geometry and the target rectangle counts, touching edges included.
        /// </summary>
        Intersect = 1,
    }

    /// <summary>
    /// Measures a node's geometry in a target coordinate space, for selection bounds and marquee testing.
    /// </summary>
    public interface IAreaTest
    {
        /// <summary>
        /// Returns the axis-aligned bounding box of the node's geometry after mapping from the node's own space
        /// through <paramref name="localToTarget"/>, or empty when the node contributes no area.
        /// </summary>
        Optional<RectangleF> GetBounds(RectangleF layout, Matrix localToTarget);

        /// <summary>
        /// Returns true when the node's geometry, mapped from the node's own space through <paramref name="localToTarget"/>,
        /// satisfies <paramref name="mode"/> against <paramref name="targetArea"/>.
        /// </summary>
        bool TestArea(RectangleF layout, Matrix localToTarget, RectangleF targetArea, AreaTestMode mode);
    }
}
```

*(Note: avoid C# default interface methods on `IAreaTest` so vvvv gamma's interface implementer exposes both members cleanly without Roslyn/VL binding quirks.)*

### Why these coordinate spaces?

* **`IHitTest` runs in node-local space:**
  `Interactive.TryBuildHitPath` (`Interactive.cs:161-164`) already inverts `nodeToWindow` to compute `local = windowToNode.MapPoint(position)`. Passing `(Layout, localPoint)` means any shape — border, diamond, circle, polygon — automatically rotates, scales, and pans with the node's `Transformation` and its ancestors' `View` at zero extra matrix cost.
* **`IAreaTest` receives `(layout, localToTarget)` rather than a pre-mapped `Layout` rect:**
  1. A `0 × 0` pose node has an empty `layout`, so pre-mapping `layout` loses rotation and scale; passing `localToTarget` (`itemToWindow · windowToTarget`) lets `IAreaTest` transform its own local box, border quads, or polygon vertices accurately.
  2. Under rotation, mapping polygon vertices or an ellipse by `localToTarget` produces the **tight** target-space AABB, whereas mapping a local AABB produces a bloated box-of-a-box.
  3. During `SelectionProvider.RefreshBounds` while a new `CanvasProvider` view is pending (`TryGetViewMapping`), `_windowToProvider` temporarily targets *content space* before `RefreshBounds` maps the union by `contentToNode`. Because `SelectionNotification` passes `itemToWindow · _windowToProvider` as `localToTarget`, an `IAreaTest` never needs to know whether the provider is currently measuring in node space or pending-view content space.

---

## 4. Walkthrough: A Hollow Frame

Consider a `200 × 150` `Frame` node with a `6` DIP border (`FrameShape(thickness: 6)` wired to both `SetHitTest` and `SetAreaTest`), overlapping a sibling `Back` behind it and containing a child `Button` at `(40, 40, 30, 20)`:

| User action | What happens |
|---|---|
| **Press on `Button` `(50, 50)`** | `TryBuildHitPath` tests `Frame`'s `OrderedChildren` *before* `Frame.HitTest`. `Button` hits; path is `[Root, Frame, Button]`. `Button` handles or bubbles through `Frame`. |
| **Press on `Frame` border `(3, 75)`** | Children miss. `FrameShape.HitTest` checks `localPoint ∈ [0, 200) × [0, 150)` and `localPoint ∉ [6, 194) × [6, 144)` → **`true`**. `Frame` is hit (selects or drags `Frame`). |
| **Press in hollow interior over `Back` `(20, 20)`** | Children miss. `FrameShape.HitTest` sees `(20, 20)` inside the inner hole `[6, 194) × [6, 144)` → **`false`**. `TryBuildHitPath` pops `Frame` and continues `OrderedChildren`, hitting **`Back`** behind `Frame`. |
| **Press/drag in hollow interior over empty background `(120, 100)`** | Children miss; `FrameShape.HitTest` returns **`false`**; siblings miss; `Root` (with `SelectionProvider`) is hit as background. A click clears selection; a drag draws a marquee from inside the hollow frame! *(See Q3 for when `Frame` itself is already selected and movable.)* |
| **`Contain` marquee around the whole `Frame` `(-10, -10)–(210, 160)`** | `FrameShape.TestArea(..., Contain)` checks all 4 outer corners inside `targetArea` → **`true`**. `Frame` selects (hiding covered children via `Outermost`). |
| **`Contain` marquee inside the hollow interior `(30, 30)–(90, 80)`** | Outer corners of `Frame` are outside `targetArea` → `Frame` is not covered; `Button` `(40, 40, 30, 20)` is covered and outermost → **`Button` selects**. |
| **`Intersect` marquee inside the hollow interior `(30, 30)–(90, 80)`** | `FrameShape.TestArea(..., Intersect)` tests `targetArea` against the **4 border quads** only, not the hollow interior → **`false`** for `Frame`, **`true`** for `Button`! Even under intersection, a marquee inside a hollow frame does not get swallowed by the frame. |
| **`Intersect` marquee crossing the left border `(-10, 50)–(15, 90)`** | Overlaps the left border strip → `FrameShape.TestArea(..., Intersect)` returns **`true`** → **`Frame` selects**. |

---

## 5. Built-In Geometry Providers

All built-in shapes live in `VL.Fu.Core.Interaction.Shapes` (or `VL.Fu.Core.Interaction`) as immutable `sealed record`s implementing **both** `IHitTest` and `IAreaTest`, exposed in VL via caching `[ProcessNode]` providers in `VL.Fu.Styles` (or `VL.Fu.Shapes`) so unchanged inputs return the exact same object reference every frame.

|VL Node | Record | Parameters | `IHitTest` | `IAreaTest` (`GetBounds` / `TestArea`) |
|---|---|---|---|---|
| **`EmptyShape`** *(or stateless singleton)* | `EmptyGeometry` | none | Always `false` (node never hits self; children still hit) | `GetBounds` → empty; `TestArea` → `false` |
| **`RectShape`** | `RectGeometry` | `Optional<RectangleF> Area = default`, `Vector4 Padding = zero` *(or `Inflate`)* | Half-open `[L, R) × [T, B)` on `(Area ?? layout)` inflated by `Padding` | `GetBounds`: mapped 4-corner AABB. `Contain`: AABB inside `targetArea`. `Intersect`: exact oriented-quad (SAT) vs `targetArea` |
| **`FrameShape`** *(+ LRTB variant)* | `FrameGeometry` | `Optional<RectangleF> Area = default`, border `Left/Top/Right/Bottom` (or uniform `Thickness`), `StrokeAlignment Alignment = Inside` (`Inside`, `Center`, `Outside`) | `ContainsHalfOpen(outer) && !ContainsHalfOpen(inner)` (solid `outer` when `inner.Width <= 0 \|\| inner.Height <= 0`) | `GetBounds`: mapped AABB of `outer`. `Contain`: `outer` inside `targetArea`. `Intersect`: `targetArea` intersects any of the 4 mapped border quads (hollow interior excluded) |
| **`EllipseShape`** | `EllipseGeometry` | `Optional<RectangleF> Area = default`, `Optional<float> StrokeThickness = default` | Inscribed ellipse in `Area ?? layout` (filled, or ring when `StrokeThickness` set) | `GetBounds`: exact analytical tight AABB of affine-transformed ellipse. `Contain`: tight AABB inside `targetArea`. `Intersect`: ellipse/ring vs `targetArea` |
| **`DiamondShape`** | `DiamondGeometry` | `Optional<RectangleF> Area = default`, `Optional<float> StrokeThickness = default` | Inscribed 4-vertex rhombus `\|dx\|/rx + \|dy\|/ry < 1` (or border band) | `GetBounds`: tight AABB of the 4 mapped mid-edge vertices. `Contain`: all 4 vertices inside. `Intersect`: 4-gon / 4-segment SAT vs `targetArea` |
| **`PolygonShape`** | `PolygonGeometry` | `Spread<Vector2> Points`, `Optional<float> StrokeThickness = default`, `bool Closed = true` | Filled: even-odd / winding point-in-polygon (when `Closed` and no `StrokeThickness`). Stroked / polyline: distance to any segment `< thickness / 2` | `GetBounds`: tight AABB of mapped `Points` (expanded by mapped stroke radius if stroked). `Contain`: all mapped points inside `targetArea`. `Intersect`: polygon or segment vs `targetArea` |

Why `RectShape()` (with empty `Area`) is useful too: in a style chain where an upstream component default set `SetHitTest(FrameShape)`, a downstream caller can pass `SetHitTest(RectShape())` to restore default layout-box hit testing ("later wins"), whereas `SetHitTest(null)` means "not set here, keep upstream".

---

## 6. Pipeline Integration

### 6.1 `Interactive<TSelf>` & Styles (`Core`)

Mirrors `PointerEvents` (`Interactive.cs:53-75, 189-212`, `PointerEventsStyle.cs`, `PointerEventsNodes.cs`):

1. **`IInteractive` & `Interactive<TSelf>`:**
   ```csharp
   IHitTest? HitTest { get; }
   void SetHitTest(IHitTest? hitTest);

   IAreaTest? AreaTest { get; }
   void SetAreaTest(IAreaTest? areaTest);
   ```
   With `_styledHitTest` / `_committedHitTest` and `_styledAreaTest` / `_committedAreaTest` reset to `null` in `BeginStyle()` and committed on change in `EndStyle()`, so direct `SetHitTest` / `SetAreaTest` calls survive style passes that don't touch them.
2. **`TryBuildHitPath` (`Interactive.cs:178`):**
   ```csharp
   var hit = _hitTest is not null
       ? _hitTest.HitTest(Layout, new Vector2(local.X, local.Y))
       : Contains(Layout, local);
   if (hit)
       return true;
   ```
   Nothing else in `TryBuildHitPath`, `Forward`, `HoverTracker`, or `PointerClaims` changes.
3. **Style records & nodes (`VL.Fu.Core.Styles` / `VL.Fu.Styles`):**
   * `HitTestStyle(IReadOnlyList<IStyle> Inputs, IHitTest HitTest) : Style<IFuNode>(Inputs)` → stages `HitTest` on `Interactive<IFuNode>` (throws `ArgumentNullException` if built in code with `null`).
   * `AreaTestStyle(IReadOnlyList<IStyle> Inputs, IAreaTest AreaTest) : Style<IFuNode>(Inputs)` → stages `AreaTest`.
   * `[ProcessNode(Name = "SetHitTest")] SetHitTestNode : StyleNode` — pin `IHitTest? hitTest = null` (`null` means not set here, matching `SetImageFilter` in `task-render-03-effect-styles.md`, so no `Optional<>` wrapper is needed on a reference type).
   * `[ProcessNode(Name = "SetAreaTest")] SetAreaTestNode : StyleNode` — pin `IAreaTest? areaTest = null`.
   * Optional convenience node `[ProcessNode(Name = "SetInteractionShape")]` (or `SetShape`? — see Q2) taking one object implementing both, or users simply fan one shape wire to `SetHitTest` and `SetAreaTest`.

### 6.2 `SelectionNotification`, `SelectableBehavior`, and `SelectionResolver` (`Behaviors`)

1. **Effective `IAreaTest` resolution on an item:**
   `explicitAreaTest (from Offer / Selectable)` ?? `sender.Node.AreaTest` ?? default `Layout` fast path.
2. **`CollectBounds` (`SelectionBounds`):**
   * In `SelectionNotification.TryGetItemBounds(out RectangleF bounds)` (or `TryGetItemAreaBounds(IAreaTest? overrideTest, out RectangleF bounds)`):
     * When effective `IAreaTest` is `null`: existing `SKMatrix.MapRect(SKRect.Create(layout.Width, layout.Height))` fast path.
     * When effective `IAreaTest` is non-null: calls `areaTest.GetBounds(layout, itemToProvider.ToMatrix())`, validating finiteness and `Width >= 0 && Height >= 0`.
   * `SelectableBehavior` continues calling internal `IncludeBounds(own, FollowsGroup(node))`, so custom `IAreaTest` bounds feed `SelectionBounds` **without** forcing `movable: true`.
3. **`CollectItems` & `SelectionResolver.Covered` (marquee):**
   * `SelectionNotification.Offer` gets an overload `Offer(IChannel<bool>? isSelected, object? kind, IAreaTest? areaTest)` (alongside the existing `Offer(isSelected, kind)` which uses `sender.Node.AreaTest`).
   * When effective `IAreaTest` is `null`: `SelectionItem` stores `RectangleF? Bounds` as today (zero `Matrix` conversion; all existing `SelectionResolverTests` stay unchanged).
   * When effective `IAreaTest` is non-null: `SelectionItem` carries `(AreaTest, Layout, LocalToProvider)` and `SelectionResolver.Covered(area, mode, items)` evaluates `item.AreaTest.TestArea(item.Layout, item.LocalToProvider, area, mode)`.

---

## 7. Open Questions to Confirm

1. **Q1. Zoom-invariant screen-DIP border tolerance on canvas frames (`IHitTest` signature):**
   * **Option A (recommended):** Keep `IHitTest.HitTest(RectangleF layout, Vector2 localPoint)` pure. `FrameShape` thickness is in node-local units (DIPs for UI frames; world units for canvas frames, where a patch wanting constant screen-pixel tolerance passes `thicknessDip / zoom` since the patch already owns `View`).
   * **Option B:** Pass `HitTestContext(RectangleF Layout, Vector2 LocalPoint, float PixelsPerLocalUnit)` (or `SKMatrix` / `Matrix`) so `FrameShape` and `PolygonShape` can offer a `ThicknessSpace = Local | ScreenDip` pin without wiring `zoom` in the patch. Slightly heavier interface for custom VL implementers, though `PixelsPerLocalUnit` is a single `float` derived cheaply from `nodeToWindow` (`1 / len` or `Scaling`).
2. **Q2. Attaching `IAreaTest` on `Selectable` in addition to `SetAreaTest` style:**
   * **Option A (recommended):** Primary home is `IInteractive` + `SetAreaTest` style (symmetric with `SetHitTest`), **plus** an optional `[Pin(Visibility = PinVisibility.Optional)] IAreaTest? areaTest = null` on `Selectable (Behavior)` (and `Offer(isSelected, kind, areaTest)`) that overrides `node.AreaTest` when a patch wants selection-specific geometry right on the behavior node.
   * **Option B:** `SetAreaTest` style + `Offer` only, keeping `Selectable (Behavior)` pin count minimal.
3. **Q3. Dragging on empty interior inside `SelectionBounds` when a movable hollow Frame is *already* selected:**
   * `FrameShape.GetBounds` returns the outer frame box so `SelectionBounds` visually frames the selected `Frame`. Today `SelectionProvider` (`SelectionProvider.cs:362, 588`) starts a group move on any background drag inside `SelectionBounds` when `movable` is `true` (unless an inner item took the press).
   * Clicking empty interior still clears the selection (`BackgroundClick_Clears_AlsoInsideTheBounds`), and pressing a child or sibling-behind item inside the hollow frame still hits that item (`itemPress == true`), so only dragging empty background inside an *already-selected movable* frame moves the group instead of starting a marquee. Keep that standard `SelectionBounds` rule (same as rotated items' empty corners in `SelectionGeometryTests`), or gate group-drag inside `SelectionBounds`? **Recommended:** keep the standard rule; it is predictable once the `SelectionBounds` gizmo is visible around the selected frame.
4. **Q4. `SelectionProvider` marquee mode (`Contain` vs `Intersect`):**
   * Keep `SelectionProvider` on `AreaTestMode.Contain` in the initial cut while `IAreaTest` already takes `AreaTestMode` from day one.
   * If opt-in `MarqueeMode.Intersect` is added to `SelectionProvider.SetMarquee` later: note that `FrameShape` already avoids swallowing interior marquees under `Intersect` (because its `TestArea` only intersects the 4 border quads!), whereas solid parent containers would still need containment-gated ancestor hiding in `SelectionResolver.Outermost`.

---

## 8. Proposed Task Split (After Review)

| Task | Scope | Depends on |
|---|---|---|
| **N17** | [task-interaction-17-selection-maintenance.md](../tasks/task-interaction-17-selection-maintenance.md): `IncludeBounds` / `TryGetItemBounds` / single-offer fixes & guide sync | N10c, N14 |
| **N18a** | `IHitTest`, `IAreaTest`, `AreaTestMode` on `Interactive<TSelf>`, `SetHitTest` & `SetAreaTest` styles, and core providers (`EmptyShape`, `RectShape`, `FrameShape`), with `InteractiveTests`, `DeliveryTests`, `StyleNodeTests` | none |
| **N18b** | Wire `IAreaTest` into `SelectionNotification`, `SelectableBehavior`, and `SelectionResolver`, with `SelectionGeometryTests`, `SelectionResolverTests`, and `SelectionTimingTests` (including hollow `FrameShape` + nested items + siblings behind + pending canvas view) | N17, N18a |
| **N18c** | Curved and polygonal providers (`EllipseShape`, `DiamondShape`, `PolygonShape` filled & stroked) for LidarKit mask shapes and markers | N18a |

---

## 9. Review

The review overrides §2–§8 where they differ.

| Topic | Decision |
|---|---|
| Q1 | A: the hit test stays node-local. A border of constant DIPs is the patch's division: `thicknessDip / (100 × zoom)` for LidarKit's meter rig at 1 unit = 100 DIP. |
| Q2 | Style only, for both tests. No `Selectable` pin and no `Offer(isSelected, kind, areaTest)`: a per-offer area could give the marquee one shape and the outline another, and leaves open which wins when a node offers one channel twice. |
| Q3 | Unchanged: an empty-interior drag moves an already-selected frame that follows a group move; otherwise it draws a marquee. A background click still clears. |
| Q4 | Contain only. A rectangular marquee contains a shape exactly when it contains the shape's tight bounds, so `IAreaTest` is just `GetBounds`, used by both collection paths. `AreaTestMode` and `TestArea` are deferred until a caller needs intersection, and then come as a second interface, since a new member would break patched implementations. |
| `TryGetItemBounds` | Keeps N17's meaning, a layout/local-rectangle mapper. The area test gets its own `TryGetItemArea`. |
| Tight bounds | §3's pending-view argument holds for pan and zoom only: mapping the union of content-space boxes inflates under a rotated view. Deferred from 18b: the pending-view timing is unchanged, and the bounds may be wider for one frame under a rotated view ([pending-view-bounds-issue.md](../issues/pending-view-bounds-issue.md)). |
| Stroked polygons | Deferred: §5 counts the stroke in bounds but tests only vertices or centerlines, so a marquee could select a stroke it doesn't fully contain. Filled polygons use even-odd, matching LidarKit, with no self-intersection warning. |
| `FrameShape` | Named `OutlineShape`, since Fu has canvas `Frame` and `FrameRegion` nodes and `FrameNotification`. |
| Layout | §3's `layout` is `(0, 0, Width, Height)`, the node's own space (`Layoutable.cs:61`), which is what `TryBuildHitPath` already tests. |

Split: **N18a** hit test (needed now, done), **N18b** area test (optional, done). Ellipse, diamond and polygon shapes aren't cut yet.
