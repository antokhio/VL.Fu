# Proposal: Sibling `ZIndex` for Draw and Hit Order

> Code samples are guidance for the shape of the implementation, not code to copy.

Status: **deferred**: no current use. See [Appendix: Review](#appendix-review-2026-12-10) before reading the body, which is kept as written.
Addresses [z-index-issue.md](../issues/z-index-issue.md).
Builds on [proposal-render-composition.md](./proposal-render-composition.md) §5 (Z1) and [summary-render-composition.md](../summaries/summary-render-composition.md) §4.1.
Reconsiders [task-render-05-zindex.md](../tasks/task-render-05-zindex.md) against the shipped `Layoutable -> Transformable -> Renderable -> Interactive` chain.

---

## 1. Context & Motivation

Today `Renderable<TSelf>.OrderedChildren` (`VL.Fu\src\Core\Rendering\Renderable.cs:90`) returns `Children` in structural tree order:

* **Drawing** (`Renderable.Render`, `Renderable.cs:113-157`) renders the node's own `Layer`, applies `ClipArea` when `Overflow != Visible`, and walks `OrderedChildren` forward (`0 .. Count - 1`).
* **Point hit-testing & hover** (`Interactive.TryBuildHitPath`, `Interactive.cs:207-245`) walks `OrderedChildren` backward (`Count - 1 .. 0`) before testing the node's own `HitTest` / `Layout`.
* **Broadcasts & subtree queries** (`Interactive.ForwardToChildren`, `Interactive.cs:430-462`) walk `OrderedChildren` backward (`Count - 1 .. 0`), covering non-positional input, `SelectionNotification` (`CollectItems`, `CollectBounds`), and `GroupManipulationNotification`.

Meanwhile, the earlier [task-render-05-zindex.md](../tasks/task-render-05-zindex.md) draft predates both `Transformable<TSelf>` and `Interactive<TSelf>`:

* It listed a dependency on [task-render-04-children-layer.md](../tasks/task-render-04-children-layer.md), which is unnecessary because `OrderedChildren` already exists as a standalone accessor.
* It proposed staging `ZIndex` on `Interactive` before `OrderedChildren` lived on `Renderable<TSelf>`.

### Patch & Canvas Use Cases

In data-driven patches and spatial canvas hosts such as LidarKit, structural child order frequently disagrees with desired painter's order and pointer priority:

1. **Mixed child roles under one container:**
   An item's inner container (`Inner` in [fu-canvas-instructions.md](../instructions/fu-canvas-instructions.md) §4) can simultaneously host background reference layers or point clouds (`ZIndex < 0`), bound sensors and filters (`ZIndex = 0`), and interactive constraints or handles (`ZIndex > 0`). Without `ZIndex`, patches must split templates into extra wrapper groups or reorder domain collections purely for paint/hit order.
2. **Background / HUD siblings alongside `World` under a `Viewport`:**
   `CanvasProvider`, `ScrollableBehavior`, and `SelectionProvider` all identify the panned/zoomed content node as structural `Children[0]` (`World`). With `ZIndex` affecting only `OrderedChildren`, `World` stays at `Children[0]` while a sibling at `Children[1]` with `SetZIndex(-1)` draws behind `World` and a HUD sibling at `Children[2]` with `SetZIndex(10)` draws above it.
3. **Dynamic elevation without mutating `Children`:**
   Raising a selected or dragged item/handle above overlapping siblings via `SetZIndex` avoids rebuilding `Children` spreads on selection changes, leaves Yoga flex layout untouched, and preserves active pointer claims mid-gesture.

---

## 2. Stacking Model & CSS Alignment

### 2.1 Isolated Stacking Context per `FuNode` (CSS Flexbox §5.4 + `isolation: isolate`)

In W3C CSS:

* **Flex items always honor `z-index`** even when `position: static` (CSS Flexible Box Layout §5.4). Because every `FuNode` is a Yoga flex item (or `PositionType.Absolute`), `SetZIndex` applies to every `FuNode` regardless of `PositionType`.
* **Inside a CSS Stacking Context** (`isolation: isolate`, or any element with a `transform`, `opacity < 1`, `filter`, `clip-path`, or `mask` — W3C CSS 2.2 Appendix E), painting proceeds strictly back-to-front:
  1. The stacking-context element's **own background and borders**.
  2. Child stacking contexts with **negative `z-index` (`< 0`)**, most negative first.
  3. Normal in-flow content and **`z-index: 0` children**, in tree order.
  4. Child stacking contexts with **positive `z-index` (`> 0`)**, lowest positive first.

*(On the Web, `z-index: -1` only slips behind a parent's background when that parent is **not** a stacking context, causing the child to escape to an ancestor context and vanish behind opaque parent/ancestor backgrounds — the trap CSS `isolation: isolate` was introduced to prevent.)*

Because every `FuNode` pushes its own `LocalTransformation` and optional `ClipArea` (and future group effects), **every `FuNode` forms an isolated stacking context**:

| Pass | Order within one `FuNode` |
|---|---|
| **`Render` (back to front)** | 1. `node.Layer` (unclipped by `Overflow`)<br>2. `ClipArea` (`Overflow != Visible`)<br>3. `OrderedChildren` sorted stably by `(ZIndex, treeIndex)` ascending: `ZIndex < 0` → `ZIndex == 0` → `ZIndex > 0` |
| **`TryBuildHitPath` & `Forward` (front to back)** | 1. `OrderedChildren` walked in reverse (`ZIndex > 0` → `ZIndex == 0` → `ZIndex < 0`), gated by `ClipArea`<br>2. `node.HitTest` / `Layout` (for point hit-testing), `node.Layer`, and `node.Behaviors` (for notification delivery) |

### 2.2 Why Splitting Around `Parent.Layer` Is Rejected

An alternative where `Parent.Layer` sits at `0` (`ZIndex < 0` children drawn behind `Parent.Layer`, `ZIndex >= 0` above) was evaluated and rejected:

1. **Hit-box blocking:** In `TryBuildHitPath`, testing `Parent` at `0` ahead of `ZIndex < 0` children means any sized parent (`Contains(Layout, local) == true`) swallows pointer presses and hover before `ZIndex < 0` children are ever reached, unless the parent configures `EmptyShape` (or hit order diverges from draw order).
2. **Opaque container backgrounds:** A decorative or grid child (`ZIndex = -1`) placed inside a panel whose `Layer` draws an opaque background fill would disappear behind the panel's fill instead of sitting between the background and `0`-z siblings.
3. **Clipping & composition pollution:** `Overflow.Hidden` clips children but *not* `Parent.Layer`. Drawing negative children before `Parent.Layer` would require `Save` + clip + draw(`< 0`) + `Restore`, unclipped `Parent.Layer`, and a second clip + draw(`>= 0`), and would prevent `ChildrenLayer` ([task-render-04](../tasks/task-render-04-children-layer.md)) from wrapping all children as a single `ILayer`.

### 2.3 Orthogonal Scope: Portals / Overlays

`ZIndex` orders **siblings within their parent** only: a child never draws below its parent's `Layer` or above its parent's siblings, and never escapes an ancestor's `ClipArea`. Dropdowns, popups, and tooltips that must escape ancestor clips and sibling stacking remain a separate root-level portal/overlay mechanism ([task-render-06-overlay.md](../tasks/task-render-06-overlay.md)), which composes cleanly on top of this model.

---

## 3. Facade & Style Surface

Following `PointerEvents` (`Interactive.cs`, `PointerEventsStyle.cs`, `PointerEventsNodes.cs`), `ZIndex` is exposed in VL patches **through the `SetZIndex` style node only**, with a C# property and setter on `IRenderable`:

* **Why no `[Fragment]` pin on `FuNode`:** In VL, an enabled `[Fragment]` setter on `FuNode` executes every frame, whereas `Stylable.EndStyle` commits only when the styled value changes. Keeping `ZIndex` style-only in patches avoids a second competing source on `FuNode` and keeps `FuNode`'s pin set minimal. Dynamic elevation in a patch (`Switch(isSelected, 0, 10) -> SetZIndex`) only rebuilds the style when `isSelected` changes.

### 3.1 `IRenderable` (`VL.Fu.Core.Rendering`)

```csharp
public interface IRenderable : ITransformable, IRendering
{
    // ...

    /// <summary>
    /// The draw and hit-test priority of this node among its siblings. 0 by default.
    /// Higher values draw later (on top) and receive pointer hit tests first; equal values keep tree order.
    /// </summary>
    /// <remarks>
    /// Affects only sibling order in <see cref="Render"/> and interaction, never Yoga layout order.
    /// Negative values sort behind 0-z siblings while staying above the parent's own <see cref="Layer"/>.
    /// Patches set it with the SetZIndex style.
    /// </remarks>
    int ZIndex { get; }
    void SetZIndex(int zIndex);
}
```

### 3.2 Style Record (`VL.Fu\src\Core\Styles\ZIndexStyle.cs`, `VL.Fu.Core.Styles`)

```csharp
public sealed record ZIndexStyle(IReadOnlyList<IStyle> Inputs, int ZIndex) : Style<IFuNode>(Inputs)
{
    public override void Build(IFuNode node) =>
        ((Renderable<IFuNode>)node).StageZIndex(ZIndex);
}
```

### 3.3 Style Process Node (`VL.Fu\src\Styles\ZIndexNodes.cs`, `VL.Fu.Styles`)

```csharp
[ProcessNode(Name = "SetZIndex")]
public sealed class SetZIndexNode : StyleNode
{
    private Optional<int> _zIndex;

    public SetZIndexNode([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext)
        : base(nodeContext) => RebuildStyle();

    public void SetZIndex(Optional<int> zIndex = default)
    {
        if (SetValue(ref _zIndex, zIndex))
            RebuildStyle();
    }

    protected override IStyle? BuildStyle(IReadOnlyList<IStyle> inputs) =>
        _zIndex.HasValue ? new ZIndexStyle(inputs, _zIndex.Value) : null;
}
```

* Every `int` (`int.MinValue .. int.MaxValue`) is valid; no range or NaN validation is required.
* An empty `Optional<int>` returns `null`, passing `inputs` through so an earlier `SetZIndex` in the chain or the default (`0`) holds.
* Later instructions in the style tree win.

---

## 4. Core Implementation, Caching & Invalidation

All state lives in `Renderable<TSelf>` (`VL.Fu\src\Core\Rendering\Renderable.cs`); `Interactive<TSelf>` requires **no code changes**.

### 4.1 Staging & Commit on the Child

```csharp
private int _zIndex;
private int _styledZIndex;
private int _committedZIndex;
```

* `StageZIndex(int zIndex)` sets `_styledZIndex = zIndex`.
* `BeginStyle()` calls `base.BeginStyle()` and resets `_styledZIndex = 0`.
* `EndStyle()` commits when `_styledZIndex != _committedZIndex` (`_committedZIndex = _styledZIndex; SetZIndex(_committedZIndex);`) before `base.EndStyle()`, so a value set directly from C# via `SetZIndex` survives unrelated style passes until the styled `ZIndex` changes.
* `SetZIndex(int zIndex)`:
  ```csharp
  public void SetZIndex(int zIndex)
  {
      if (_zIndex == zIndex)
          return;

      _zIndex = zIndex;
      if (Parent is Renderable<TSelf> parent)
          parent.InvalidateOrderedChildren();
  }
  ```

### 4.2 Parent Cache & Upstream-Styling Invalidation

```csharp
private TSelf[]? _orderedChildren;
private bool _orderedChildrenDirty;
```

`_orderedChildrenDirty` is set to `true` (and `_orderedChildren` cleared to `null`) in **both** places:

1. **`InvalidateOrderedChildren()`** — when an already-attached child's `ZIndex` changes.
2. **`OnChildrenChanged(oldChildren, newChildren)`** — when children are added, removed, or reordered.
   * **Why `OnChildrenChanged` must always mark dirty:** In VL patches, child `FuNode`s execute `Update()` (including `SetStyle`) **upstream before** the parent executes `SetChildren`. A newly attached child can therefore already have `_zIndex != 0` while its `Parent` was still `null`. Marking dirty in `OnChildrenChanged` catches pre-styled children as well as tie-order changes when `Children` is reordered.

### 4.3 Zero-Allocation Fast Path & Stable Sort

```csharp
protected IReadOnlyList<TSelf> OrderedChildren
{
    get
    {
        var children = Children;
        if (children.Count <= 1)
            return children;

        if (!_orderedChildrenDirty)
            return _orderedChildren ?? children;

        return RebuildOrderedChildren(children);
    }
}
```

`RebuildOrderedChildren(IReadOnlyList<TSelf> children)`:

1. Clears `_orderedChildrenDirty = false`.
2. Scans `children` once to check whether any child has `ZIndex != 0`.
3. **Fast path (all children `ZIndex == 0`):** sets `_orderedChildren = null` and returns `children` directly — **zero allocations** when `ZIndex` is unused or after all children return to `0`.
4. **Sorted path (at least one child `ZIndex != 0`):**
   * Allocates a fresh `var sorted = new TSelf[count]` snapshot so any in-progress notification walk iterating an earlier `OrderedChildren` reference is unaffected if `Children` or `ZIndex` mutates re-entrantly.
   * Stably sorts `sorted` by `(child.ZIndex, treeIndex)` ascending using packed 64-bit keys:
     ```csharp
     long key = ((long)zIndex << 32) | (uint)i;
     ```
     Signed `long` comparison orders `(zIndex, i)` lexicographically across the entire `int` range (`int.MinValue .. int.MaxValue`) for any non-negative `i`, because `| (uint)i` adds a strictly increasing unsigned low word in two's-complement arithmetic.
   * Uses `stackalloc long[64]` for `count <= 64` and `ArrayPool<long>.Shared` for larger sibling lists, sorted via `MemoryExtensions.Sort(keys, sorted.AsSpan())` — **zero heap scratch allocations** in steady state and on rebuilds up to 64 children.
   * Stores `_orderedChildren = sorted` and returns `sorted`.

---

## 5. Subsystem Impact Matrix

| Subsystem | Call site | Reads | Effect of `ZIndex` |
|---|---|---|---|
| **Painting** | `Renderable.Render` (`Renderable.cs:129`) | `OrderedChildren` (`0 .. n-1`) | Higher `ZIndex` draws on top; ties keep tree order; `< 0` draws behind `0`-z siblings and above `Parent.Layer`. |
| **Point hit-testing & Hover** | `Interactive.TryBuildHitPath` (`Interactive.cs:223`), `HoverTracker` | `OrderedChildren` (`n-1 .. 0`) | Higher `ZIndex` wins overlapping clicks and hover; `< 0` loses to `0`-z siblings and still beats `Parent.HitTest` / `Layout`. |
| **Broadcasts & Queries** | `Interactive.ForwardToChildren` (`Interactive.cs:446`) | `OrderedChildren` (`n-1 .. 0`) | Non-positional input, `SelectionNotification` (`CollectItems`, `CollectBounds`), and future [selection cycling](../issues/selection-cycling-issue.md) visit front-to-back in `ZIndex` order. |
| **Yoga Flex Layout** | `Layoutable.OnChildrenChanged` (`Layoutable.cs:256`) | `Children` | **Unchanged.** Flex row/column placement ignores `ZIndex`. |
| **Viewport Content (`World`)** | `CanvasProvider` (`:700, :710`), `ScrollableBehavior` (`:295`), `SelectionProvider` (`:849`) | `Children[0]` | **Unchanged.** Structural `Children[0]` stays `World` even if sibling backgrounds (`ZIndex < 0`) or HUDs (`ZIndex > 0`) are added after it. |
| **Active Pointer Claims** | `PointerClaims.Sweep` / `ValidPrefix` | `Parent` chain | **Unchanged.** Elevating a node's `ZIndex` on press/select does not break or cancel an active drag/pinch claim. |
| **Frame Pass & Tree Walk** | `Interactive.CollectFrames` (`:458`), `TraversableExtensions.Descendants` | `Children` | **Unchanged.** Structural walk. |

---

## 6. Test Plan (`VL.Fu.Tests`)

1. **`Styles\StyleNodeTests.cs`:**
   * Add `SetZIndexNode` to `Output_FromConstruction_IsBuilt` (`null`).
   * `SetZIndex_WritesValue`, `SetZIndex_NoValue_PassesInputThrough`, `SetZIndex_SameValue_KeepsOutputReference`, `SetZIndex_LaterWins`, and `SetZIndex_ExtremeIntValues_AreSupported` (`int.MinValue`, `int.MaxValue`).
2. **`Core\Rendering\RenderableTests.cs`:**
   * `ZIndex_DefaultsToZero`, `SetZIndex_StoresValue`, `Style_CommitsZIndex`, `Style_Removed_ReturnsToZero`, `Style_Unchanged_KeepsDirectZIndex`.
   * `OrderedChildren_AllZero_ReturnsChildrenWithoutAllocation` (also after setting non-zero and resetting to `0`).
   * `Render_HigherZIndex_DrawsOnTopOfLaterSibling`.
   * `Render_EqualZIndex_PreservesTreeOrder` (including `> 64` siblings to cover the `ArrayPool` path and sort stability).
   * `Render_NegativeZIndex_DrawsBehindZeroSiblings_AndAboveParentLayer` (covering `int.MinValue`, `-1`, `0`, `1`, `int.MaxValue`).
   * `Render_ChildStyledBeforeAttach_UsesZIndexImmediately` (upstream VL evaluation order).
   * `Render_ReorderingChildren_UpdatesCachedZIndexOrder`.
   * `ZIndex_DoesNotChangeYogaFlexLayout` (flex row positions stay identical when `ZIndex` flips).
3. **`Core\Interaction\DeliveryTests.cs` & `DispatcherTests.cs`:**
   * `HitPath_HigherZIndex_WinsOverLaterSibling` and `Hover_FollowsZIndexOrder`.
   * `HitPath_NegativeZIndex_LosesToZeroSibling_AndBeatsParentBox`.
   * `Broadcast_AndQuery_WalkInReverseZIndexOrder`.
   * `ChangingZIndex_DuringGrantedDrag_KeepsPointerClaimAlive`.
4. **`Behaviors\CanvasPipelineTests.cs` (or `CanvasProviderTests.cs`):**
   * `Viewport_BackgroundSiblingWithNegativeZIndex_DrawsBehindWorld_WithoutBreakingWorldContentPivot`.

---

## 7. Documentation Updates (on Implementation)

* Update [task-render-05-zindex.md](../tasks/task-render-05-zindex.md) (drop task 04 dependency, align with `Renderable<TSelf>`) and [tasks-render-composition.md](../tasks/tasks-render-composition.md).
* Record `ZIndexStyle` and `SetZIndex` in §10 of [proposal-style-instructions.md](./proposal-style-instructions.md) and in [summary-core-inheritance.md](../summaries/summary-core-inheritance.md).
* Note `SetZIndex` sibling ordering in [fu-canvas-instructions.md](../instructions/fu-canvas-instructions.md) (mixed `Inner` children and keeping `World` at `Children[0]`) and [fu-selection-instructions.md](../instructions/fu-selection-instructions.md) (point hit priority follows `OrderedChildren`).

---

## Appendix: Review (2026-12-10)

Checked against the Fu source after N20. The model is sound, but no current patch needs it, so the feature is deferred.

### Why it is deferred

Children order is already the draw order, and the hit and forward walks read the same list. A patch controls that order through
the order of its children pins or by sorting the children spread. Each use case in §1 works without `ZIndex`:

| §1 use case | Without `ZIndex` |
|---|---|
| 1. Mixed roles under one container | Connect the children in the order they should draw. A background goes first, or into the parent's own `Layer`, which always draws below every child. |
| 2. Background or HUD next to `World` | `World` stays `Children[0]`. A background that only draws goes into the viewport's `Layer`; a HUD is a later sibling. |
| 3. Raising the selected or dragged item | Sort the children spread, for example by "is selected". Hit and hover follow, since they read the same list. Absolute children don't move. A running claim follows the parent chain (`PointerClaims.ValidPrefix`, `PointerClaims.cs:337`), so a reorder doesn't cancel it. |

`ZIndex` only adds something where draw order must differ from **flex layout** order. Revisit the proposal when one of these comes up:

- flex-laid-out siblings must overlap out of layout order, such as a card in a row that grows on hover;
- an interactive FuNode must sit behind the viewport's content while staying its sibling, so it can't be the viewport's `Layer`.

The pattern without the feature is in [fu-canvas-instructions.md](../instructions/fu-canvas-instructions.md) §8.

### Decisions, if it comes back

- **Q1, surface:** the `SetZIndex` style setter only, like `SetPointerEvents`. No `FuNode` pin.
- **Q2, plain layers:** only FuNode children are ordered. A plain layer between siblings needs an absolute FuNode wrapper with `PointerEvents None`.
- **Q3, sort scratch:** one plain `long[]` of keys per rebuild. Drop `stackalloc` and `ArrayPool` and the over-64-siblings test path; a rebuild runs only on a children or z change and already allocates the sorted array. The all-zero path stays allocation-free.

### Corrections to the body

Verified against the source:

- The cited source lines hold: `OrderedChildren` (`Renderable.cs:90`) is read only by `Render` (`:129`), `TryBuildHitPath` (`Interactive.cs:223`) and `ForwardToChildren` (`Interactive.cs:446`). The viewport content is `children[0]` in `CanvasProvider.cs:700/710`, `ScrollableBehavior.cs:295` and `SelectionProvider.cs:849`. The style is committed inside `SetStyle` (`Stylable.cs:47`), so §4.2's dirty mark in `OnChildrenChanged` is required.
- §2.1: flex items honor `z-index` per CSS Flexbox **§4.3** "Flex Item Z-Ordering", not §5.4, which is the `order` property. CSS 2.2 Appendix E defines only the painting order; the triggers of a stacking context (transform, opacity, filter, mask, `isolation`) come from CSS Transforms, Compositing and Masking.
- §1 use case 1: point clouds and background images are plain layers, which `ZIndex` doesn't order (Q2).
- §5 misses selection: `SelectionResolver.CurrentKind` (`SelectionResolver.cs:207`) and the tie in `ShallowestKind` (`:221`) take the front-most item in traversal order, so they would follow z. N17's offer slots, N20's keep-set order, `Covered` and `Outermost` don't depend on sibling order.
- §5: `HoverTracker` doesn't read `OrderedChildren`; hover follows the hit path. `CollectFrames` is at `Interactive.cs:472`, `ForwardToChildren` at `:426`.
- §3: a `[Fragment]` setter returns early on an unchanged value, so running every frame isn't the cost. The reason for style only is precedence: a connected pin writes every frame and overrides the style (`proposal-style-instructions.md:243`).
- §6: `OrderedChildren` is `protected`, so the allocation test needs an internal accessor (`InternalsVisibleTo` is set). The tie-order test must use a non-zero z, since an all-zero list never sorts. Add a mixed-kind marquee test for the selection point above.
- §7: also update [style-instructions.md](../instructions/style-instructions.md), the guide for style records and nodes.

### Beyond sibling order

Ordering across the hierarchy, such as a popup above everything or an item escaping its parent's clip, can't be done by sorting
siblings. It needs a pass that collects draws with their matrix and clip, then renders them sorted. That belongs to the overlay
([task-render-06-overlay.md](../tasks/task-render-06-overlay.md)), which doesn't depend on sibling z.
