# Handling `VL.Skia` Tooltips & Multi-Consumer Rendering in a YogaSharp `ILayer` UI Framework

> **Temporary Design Note** — Delete this file (`VL.Skia.TooltipConsiderations.tmp.md`) once no longer needed.

---

## 1. Executive Summary

1. **Can you intercept VVVV tooltip rendering in `VL.Skia`?**
   **Yes.** `CallerInfo` has a built-in boolean property **`caller.IsTooltip`** (`VL.Core.Skia\CallerInfo.cs:25`), set via `CallerInfo.AsTooltip` inside VVVV HDE's `LayerWidget (Stateful)`. This is the exact mechanism `VL.ImGui.Skia` (`ToSkiaLayer.cs:163`) uses to prevent tooltip hovers from corrupting ImGui layout.
2. **Is `caller.IsTooltip` alone enough for a layoutable `ILayer` UI library?**
   **Almost, but not completely.** Several secondary consumers in VVVV render `ILayer` with **`caller.IsTooltip == false`** and unusual `CallerInfo` arguments:
   - **VVVV Inspector (`Ctrl+I`) & Public Channel Browser** embed `ILayer` via `ImGui.Widgets.LayerWidget` (`SkiaWidget.cs`), where `IsTooltip == false`, `Surface` belongs to the Inspector window, and `ViewportBounds` is a small panel rect.
   - **`PictureRecorder`** (`ToSKPicture` / vector export) passes `ViewportBounds = (0, 0, 2e9, 2e9)`, `Surface = null`, `GRContext = null`, `IsTooltip = false`.
   - **`HDE.TooltipWidgets.LayerWidget` (stateless record)** renders via `OffScreenRenderer` without calling `AsTooltip`.
   - **Hovering a mid-tree wire** (e.g., a child `Button` or `Row` node rather than the UI root) invokes `childLayer.Bounds` and `childLayer.Render(caller)` **directly**, bypassing your root container.
3. **Can you distinguish _which_ renderer or parent layer is actually rendering?**
   **Yes:**
   - Across windows/offscreen targets: **`caller.Surface`** (distinct `SKSurface` instance per `SkiaRenderer` / `OffScreenRenderer`) and **`caller.Canvas`**.
   - Between your UI root and external/standalone callers (tooltips, Inspector, `PictureRecorder`): stamp a context object into **`caller.WithRenderPaintHack(...)`** (`CallerInfo.RenderInfoHack`) at your UI root node. Every child `ILayer` can then check whether `Render` came through its owning UI root pass or was invoked directly from outside.

---

## 2. Exact VVVV HDE Tooltip Pipeline for `ILayer`

When you hover any `ILayer` pin, wire, IOBox, or collection/channel containing an `ILayer` in VVVV Gamma (`packs\VL.HDE\HDE.WidgetsAndViewers.vl`):

1. **Viewer lookup**: HDE resolves `IValueViewer<ILayer>` to **`LayerViewer`** (`HDE.WidgetsAndViewers.vl:13803`), which wraps **`LayerWidget (Stateful)`** (`HDE.WidgetsAndViewers.vl:31018`) with default `Size = (1.6, 1.2)` (160 × 120 px).
2. **`Bounds` probe (`ILayer.Bounds`)**:
   - `LayerViewer` reads `layer.Bounds` (`RectangleF?`) and calls `GetValueOrDefault()`.
   - It computes an auto-fit camera matrix:
     `Invert(ToQuadTransformation(FixAspectRatio(Scale(bounds, 1.05), FitOut))) * Scale(2, 2)`
   - It wraps `layer` in `Graphics.Skia.Transform` (with that matrix) and `InViewport(Rectangle(0, 0, 1.6, 1.2), CommonSpace.Normalized)`.
3. **`TweakCallerInfo(AsTooltip)`**:
   - `LayerWidget (Stateful)` (`HDE.WidgetsAndViewers.vl:31279-31297`) wraps the result in `TweakCallerInfo`, calling **`CallerInfo.AsTooltip`** (`this with { IsTooltip = true }`).
   - Because `CallerInfo` is an immutable C# `record class` and upstream `InViewport` / `WithTransformation` / `PushTransformation` clone via `with { ... }`, **`IsTooltip = true` is preserved** all the way upstream to your `ILayer.Render(CallerInfo)`.
4. **Synchronous offscreen render during `Update`**:
   - `LayerWidget (Stateful)` feeds that wrapped layer into **`Renderer (OffScreen)`** (`OffScreenRenderer.cs:81-122`) at **`width = 160, height = 120`** (`CommonSpace.PixelTopLeft`), followed by `ToRasterImage`.
   - `OffScreenRenderer.Update(...)` calls `Layer.Render(...)` **synchronously during HDE's `Update` pass** onto its own `160 × 120` GPU `SKSurface`.

### What Your `ILayer.Render(CallerInfo caller)` Actually Receives on Hover

| `CallerInfo` Property       | Main `SkiaRenderer` Window                                                | VVVV Pin/Wire Tooltip (`LayerViewer`)                         | VVVV Inspector (`ImGui.LayerWidget`) | `PictureRecorder` (`ToSKPicture`)     |
| :-------------------------- | :------------------------------------------------------------------------ | :------------------------------------------------------------ | :----------------------------------- | :------------------------------------ |
| **When called**             | WinForms `WM_PAINT` (`OnPaint`)                                           | Synchronously inside HDE `Update`                             | Inspector `WM_PAINT`                 | Synchronously inside `Update`         |
| **`caller.IsTooltip`**      | `false`                                                                   | **`true`**                                                    | **`false`**                          | `false`                               |
| **`caller.ViewportBounds`** | Window client pixels, e.g. `(0, 0, 1920, 1080)`                           | **`(0, 0, 160, 120)`**                                        | Small panel rect inside Inspector    | **`(0, 0, 2e9, 2e9)`**                |
| **`caller.Scaling`**        | Monitor DPI scale (e.g. `1.0`–`2.5`)                                      | **`1.0f`** (hardcoded in `OffScreenRenderer`)                 | Inspector monitor DPI scale          | **`1.0f`**                            |
| **`caller.Transformation`** | Renderer common space (e.g. `PixelTopLeft` / `DIPTopLeft` / `Normalized`) | `Normalized(160×120)` × **auto-fit `Invert(ToQuad(Bounds))`** | Inspector panel space transform      | `Identity` (plus upstream transforms) |
| **`caller.Surface`**        | Window `SKSurface` A                                                      | Offscreen `160×120` `SKSurface` B                             | Inspector window `SKSurface` C       | **`null`**                            |
| **`caller.GRContext`**      | Shared thread `GRContext`                                                 | Shared thread `GRContext`                                     | Shared thread `GRContext`            | **`null`**                            |
| **`ILayer.Notify(...)`**    | Called on WinForms mouse/key events                                       | **Never called** (`Mouse = null`)                             | Called if widget focused             | Never called                          |

---

## 3. Why Layoutable `ILayer` + YogaSharp Suffers "Race Conditions" & Broken Layout

Even when running on the single WinForms/STA UI thread, mutating YogaSharp state inside `ILayer.Render(CallerInfo)` (or caching `CallerInfo` unconditionally in `Render`) breaks for five distinct reasons:

### 3.1 Execution Phase Interleaving ("Race Condition")

- **`SkiaRenderer`** (`VL.Skia\src\SkiaRenderer.cs:197, 252`) does **not** render during VL `Update()`. Its `Update()` only calls WinForms `Invalidate()`, deferring `Input?.Render(callerInfo)` until the OS dispatches **`WM_PAINT`**.
- **`LayerViewer` (`OffScreenRenderer`)** renders **synchronously inside HDE's `Update` tick**.
- **`SkiaRenderer.OnNotification`** (`SkiaRenderer.cs:275`) dispatches mouse/keyboard notifications immediately on WinForms input messages using `renderer.CallerInfo`.
- Consequently, within a single frame (or multiple times per `WM_PAINT` if `SkiaRenderer` is VSync-bound, occluded, or minimized), calls interleave unpredictably on the **same `ILayer` & `YogaNode` instances**:
  ```text
  Patch Update()
    -> HDE Update(): LayerViewer reads Bounds, calls Render(160x120, IsTooltip=true, autoFitMatrix)
    -> WinForms MouseMove: SkiaRenderer calls Notify(MouseMove, 1920x1080)  <-- hit-tests against corrupted 160x120 Yoga layout!
    -> WinForms WM_PAINT: SkiaRenderer calls Render(1920x1080, IsTooltip=false)
  ```
- Additionally, if a user wraps the layer in **`DeferredLayer`** (`VL.Skia\src\DeferredLayer.cs`) or **`SkiaTexture` (DedicatedRenderer)**, `Render` genuinely executes on another thread while `YogaNode` (native C++ `YGNodeRef`) is completely non-thread-safe.

### 3.2 `ViewportBounds` Thrashing (`160×120` and `2e9×2e9`)

If your layoutable layer derives root width/height from `caller.ViewportBounds` (either inside `Render` or by saving `_lastCallerInfo = caller` for the next `Update`, as `VL.ImGui.Skia` does):

- Hovering a wire feeds `160 × 120` (and `Scaling = 1f`) into `YGNodeCalculateLayout`, collapsing flex rows, wrapping text, clamping scroll offsets, and invalidating Yoga caches.
- `WM_PAINT` immediately recalculates for `1920 × 1080`, causing per-frame layout ping-pong, visual jitter, and broken stateful widgets (scrollbars, text cursors, hover states).
- If connected to `PictureRecorder`, `2e9 × 2e9` (`2,000,000,000` px) causes `FlexGrow` / `Stretch` / `Center` containers to position elements millions of pixels off-screen.

### 3.3 The `ILayer.Bounds == null / Empty` Singular Matrix Trap (`NaN` in Yoga)

Look at `LayerViewer` (`HDE.WidgetsAndViewers.vl:13869-13919`):

1. It calls `layer.Bounds.GetValueOrDefault()`.
2. If your `ILayer.Bounds` returns `null` or `RectangleF.Empty` `(0, 0, 0, 0)` (for instance, before the first layout pass), `ToQuadTransformation` produces a zero-scale matrix.
3. `LayerViewer` calls **`Matrix.Invert`** on it, producing **`Infinity` / `NaN`** in `caller.Transformation`!
4. If your `ILayer.Render` inverts `caller.Transformation` or maps `ViewportBounds` through it to compute available local DIP/world size, **`NaN` is fed directly into YogaSharp**, where `NaN` means `YGUndefined` (unconstrained) or poisons style dimensions.
5. Even when `Bounds` is valid and non-zero, `caller.Transformation` has `LayerViewer`'s zoom-to-fit scale baked in—so deriving layout size from `caller.Transformation` creates a feedback loop with `Bounds` (note: `LayerViewer` even has dampers/aspect-ratio fitting on `Bounds`).

### 3.4 Hovering Mid-Tree Wires (Child `ILayer` Nodes)

In VL, every UI widget/container node outputs an `ILayer` wire. Users frequently hover an **intermediate wire** (e.g., a `Row`, `Card`, or `Button` deep inside the tree):

1. `LayerViewer` calls `childLayer.Render(tooltipCaller)` **directly**, bypassing your root layout node.
2. In Yoga, calling `CalculateLayout()` on a `YogaNode` that still has `Parent != null` (or temporarily mutating its `Width`/`Height` styles to match the tooltip) corrupts the parent tree's dirty flags and layout results.
3. Furthermore, if `childLayer` draws at its root-accumulated coordinates `(absX, absY)` while `childLayer.Bounds` reports `(0, 0, width, height)` (or vice versa), `LayerViewer`'s auto-fit camera points at the wrong rectangle and the tooltip appears blank or offset.

---

## 4. Reference Precedent in `VL.StandardLibs`: How `VL.ImGui.Skia` Solves It

In `VL.ImGui.Skia\src\ToSkiaLayer.cs` (lines 66–169):

- Layout (`ImGui.NewFrame()` -> widgets -> `ImGui.Render()`) runs **only in `Update(...)`**, using `_lastCallerInfo.ViewportBounds` captured from the primary renderer.
- `Render(CallerInfo caller)` **never** recalculates layout; it only replays the already-built `_drawDataPtr`.
- At the top of `Render(CallerInfo caller)` (lines 163–168):
  ```csharp
  if (caller.IsTooltip)
  {
      if (_readyToBeDrawn && _lastCallerInfo != null)
          Render(caller, _drawDataPtr);
      return;
  }
  _lastCallerInfo = caller;
  ```
  Because ImGui only exposes `ILayer` at the `ToSkiaLayer` root (individual ImGui widgets output `Context`, not `ILayer`), `if (caller.IsTooltip)` is sufficient for `VL.ImGui.Skia`.

Because **your** framework uses layoutable `ILayer` nodes (where widgets/containers themselves implement `ILayer`), you need `caller.IsTooltip` **plus** root-context tagging so mid-tree `ILayer` nodes and Inspector previews are also safe.

---

## 5. How to Distinguish Which Renderer / Layer Is Rendering

### 5.1 Identifying Tooltip vs Primary vs Secondary Renderers

You can classify every `Render(CallerInfo caller)` call into one of three modes:

1. **Tooltip Preview (`caller.IsTooltip == true`)**
   - Triggered by hovering any `ILayer` pin/wire/IOBox (`LayerViewer`).
   - **Must be 100% read-only** with respect to YogaSharp nodes, hover/focus state, and cached viewport sizes.

2. **Authorized Layout Host Pass (via `CallerInfo.RenderInfoHack` token)**
   - `CallerInfo` (`VL.Core.Skia\CallerInfo.cs:24, 87`) provides:
     ```csharp
     public Func<object, object> RenderInfoHack { get; init; }
     public CallerInfo WithRenderPaintHack(Func<object, object> renderPaintHack)
         => this with { RenderInfoHack = renderPaintHack };
     ```
   - Because all standard `VL.Skia` nodes (`Group`, `Transform`, `WithinCommonSpace`, `InViewport`, `TweakCallerInfo`) clone `CallerInfo` via C# record `with { ... }`, **`RenderInfoHack` automatically propagates upstream** through mixed `VL.Skia` + UI layer trees!
   - Your root UI host node (`UIRoot` / `UILayoutHost`) can attach a lightweight token:

     ```csharp
     internal sealed class UIRenderPassToken
     {
         public required UIRoot OwnerRoot { get; init; }
         public required IntPtr SurfaceHandle { get; init; }
     }

     internal static class UICallerInfo
     {
         private static readonly object Key = new();

         public static CallerInfo Attach(CallerInfo caller, UIRenderPassToken token)
         {
             var prev = caller.RenderInfoHack;
             return caller.WithRenderPaintHack(k => ReferenceEquals(k, Key) ? token : prev?.Invoke(k));
         }

         public static bool TryGetToken(CallerInfo caller, out UIRenderPassToken? token)
         {
             if (!caller.IsTooltip && caller.RenderInfoHack?.Invoke(Key) is UIRenderPassToken t)
             {
                 token = t;
                 return true;
             }
             token = null;
             return false;
         }
     }
     ```

   - Now **every layoutable `ILayer`** in your library can immediately tell in `Render(CallerInfo caller)`:
     - `UICallerInfo.TryGetToken(caller, out var token)` is **`true`** -> We are rendering inside `token.OwnerRoot`'s real render pass!
     - `UICallerInfo.TryGetToken(caller, out _)` is **`false`** (whether `caller.IsTooltip` is `true`, or it's VVVV Inspector's `ImGui.LayerWidget`, or `PictureRecorder`, or a user hovering a child `ILayer` wire directly) -> **Standalone / Preview Render Mode!**

3. **Distinguishing Multiple Windows Attached to the Same Root (`caller.Surface`)**
   - If a user connects the output of `UIRoot` to **two** `SkiaRenderer` windows of different sizes (or one `SkiaRenderer` + one `OffScreenRenderer`), both have `IsTooltip == false`.
   - Lock onto a primary `SKSurface` at `UIRoot` (e.g., first non-tooltip `caller.Surface` seen per frame, or track `WeakReference<SKSurface>` / `caller.Surface?.Handle`):
     - Primary surface updates `_primaryViewportBounds` / `_primaryScaling`.
     - Any secondary surface in the same frame renders the already-computed layout read-only without re-running `YGNodeCalculateLayout`.
   - Guard against `PictureRecorder` bounds (`caller.Surface == null && (caller.ViewportBounds.Width > 1e6f || caller.ViewportBounds.Height > 1e6f)`): never adopt `2e9 × 2e9` as your UI viewport size; fall back to explicit root size or `(1920, 1080)` / `YGUndefined`.

---

## 6. Recommended Architecture for YogaSharp + `VL.Skia`

### Principle 1: Never Run `YGNodeCalculateLayout` Inside Tooltip / Secondary `Render` Calls

Separate your frame lifecycle into two strict phases:

1. **Layout Phase (in `UIRoot.Update` — Recommended — or once per frame for the primary renderer only)**:
   - Patch nodes update `YogaNode` styles & children during VL `Update()`.
   - `UIRoot.Update(...)` reads the **last known primary renderer `ViewportBounds` & `Scaling`** (or explicit `Size` pin if provided) and runs `YogaNode.CalculateLayout(width, height)` **once per VL frame** on the VL main thread.
   - Cache each element's computed layout rect (`LayoutRect`: `X, Y, Width, Height` in local/root DIP or pixel units) into plain managed structs on each `ILayer` node.
   - **Why `Update` beats `Render` for Yoga**:
     - Eliminates `WM_PAINT` vs `Update` vs `Notify` ordering races completely.
     - Hit-testing in `Notify(INotification, CallerInfo)` always sees a consistent, settled layout from the most recent `Update`.
     - Even if `SkiaRenderer` is minimized or `LayerViewer` / `DeferredLayer` calls `Render` 5 times in one frame, Yoga runs **at most once per frame**.

2. **Render Phase (`ILayer.Render(CallerInfo caller)`) — Pure Read-Only Drawing**:
   - `Render` reads only the **already-cached managed `LayoutRect`s**; it **never** mutates `YogaNode` properties and **never** calls `CalculateLayout`.

### Principle 2: Report Accurate Non-Zero `ILayer.Bounds` on Every Layoutable `ILayer`

Because `LayerViewer` frames the tooltip using `Invert(ToQuadTransformation(layer.Bounds.GetValueOrDefault()))`:

- **Always implement `ILayer.Bounds`** on your layoutable `ILayer` classes using the cached Yoga `LayoutRect` (in the exact coordinate space that `Render` draws into!).
- **Coordinate alignment for child `ILayer`s**:
  - Suppose each container translates `SKCanvas` by `(child.LayoutX, child.LayoutY)` before calling `child.Render(...)` so every widget draws in its own local `(0, 0, Width, Height)` space:
    - Then `child.Bounds` is simply `new RectangleF(0, 0, LayoutWidth, LayoutHeight)`.
    - When hovered standalone in a tooltip (where the parent container didn't run), `child.Render` draws at `(0, 0, LayoutWidth, LayoutHeight)`, which **matches `child.Bounds`**, so `LayerViewer` centers and zooms the child widget perfectly!
  - Conversely, if widgets draw in **root-space** `(AbsX, AbsY, LayoutWidth, LayoutHeight)`, then `child.Bounds` must return `new RectangleF(AbsX, AbsY, LayoutWidth, LayoutHeight)` so `LayerViewer`'s camera aims at `(AbsX, AbsY)`!
- **Never return `0 × 0` when layout exists, and guard unmeasured nodes**:
  - Before the first layout pass (or for an unmounted node dangling in a patch with no `UIRoot` downstream), `LayoutWidth` / `LayoutHeight` will be `0`.
  - Remember: `null` or `RectangleF(0, 0, 0, 0)` causes `LayerViewer`'s `Matrix.Invert` to generate `NaN` / `Infinity` in `caller.Transformation`!
  - Check `!float.IsFinite(caller.Transformation.ScaleX) || !float.IsFinite(caller.Transformation.ScaleY)` at the start of `Render` and early-out (or reset matrix) if degenerate.
  - For unmounted nodes (never visited by a `UIRoot`), see **Principle 3** below.

### Principle 3: Handling Dangling / Unmounted `ILayer` Nodes Hovered in a Patch

What if a user drops a `Button` or `Row` node into a patch **before** connecting it to a `UIRoot` / `SkiaRenderer`, and hovers its output pin?

- In that case, no `UIRoot` has ever calculated layout for it (`HasValidLayout == false`).
- Safe options when `!UICallerInfo.TryGetToken(caller, out _) && !HasValidLayout`:
  1. **Option A (Simplest & Zero Risk)**: If `YogaNode.Parent == null` (it truly has no parent / root), it _is_ an isolated root subtree—you can safely run a one-off `YogaNode.CalculateLayout(YGUndefined, YGUndefined)` using intrinsic sizing (`YGUndefined` so it sizes to content rather than `160×120`!) during `Update` (or lazy-init before `Bounds` is read). **Never** do this if `YogaNode.Parent != null`!
  2. **Option B**: Return `Bounds = new RectangleF(0, 0, 1, 1)` (or `null` while skipping `Render` when `!HasValidLayout`) so `LayerViewer` simply shows an empty tooltip until connected to a `UIRoot`.

### Principle 4: Putting It Together — Minimal C# Skeleton

```csharp
public abstract class LayoutableLayerBase : ILayer
{
    // Cached read-only snapshot written ONLY during the authoritative Layout pass
    protected RectangleF CachedBounds; // e.g. (0, 0, width, height) in local draw space
    protected bool HasValidLayout;

    // LayerViewer uses this to compute its auto-fit camera matrix!
    // Returning null when unmeasured is fine ONLY if Render guards against degenerate matrices,
    // or return CachedBounds once valid.
    public RectangleF? Bounds => HasValidLayout && CachedBounds.Width > 0 && CachedBounds.Height > 0
        ? CachedBounds
        : null;

    public void Render(CallerInfo caller)
    {
        // 1. Guard against degenerate matrix from LayerViewer when Bounds was null/0x0
        if (!IsFiniteMatrix(caller.Transformation))
            return;

        // 2. Determine whether this is an authoritative UIRoot render vs Tooltip / Inspector / Standalone
        bool isRootPass = UICallerInfo.TryGetToken(caller, out var passToken);

        if (caller.IsTooltip || !isRootPass)
        {
            // STANDALONE / TOOLTIP PATH:
            // - DO NOT save caller or caller.ViewportBounds!
            // - DO NOT mutate YogaNode styles or call CalculateLayout if part of a parent tree!
            if (!HasValidLayout)
            {
                // Optional: only if this node is completely detached (YogaNode.Parent == null),
                // you may compute intrinsic (Undefined x Undefined) layout; otherwise bail out.
                if (!TryEnsureDetachedIntrinsicLayout())
                    return;
            }

            RenderReadOnlySnapshot(caller, isStandalonePreview: true);
            return;
        }

        // AUTHORITATIVE UI ROOT PATH:
        RenderReadOnlySnapshot(caller, isStandalonePreview: false);
    }

    public bool Notify(INotification notification, CallerInfo caller)
    {
        if (caller.IsTooltip || !HasValidLayout)
            return false;

        // Hit-test strictly against CachedBounds, never tooltip state
        return OnNotify(notification, caller);
    }

    private static bool IsFiniteMatrix(in SKMatrix m) =>
        float.IsFinite(m.ScaleX) && float.IsFinite(m.ScaleY) &&
        float.IsFinite(m.TransX) && float.IsFinite(m.TransY) &&
        (m.ScaleX != 0f || m.SkewX != 0f) &&
        (m.ScaleY != 0f || m.SkewY != 0f);

    protected abstract bool TryEnsureDetachedIntrinsicLayout();
    protected abstract void RenderReadOnlySnapshot(CallerInfo caller, bool isStandalonePreview);
    protected virtual bool OnNotify(INotification notification, CallerInfo caller) => false;
}
```

And in your **`UIRoot` / `ToSkiaLayer`** host class:

```csharp
public sealed class UIRootLayer : ILayer
{
    private CallerInfo? _primaryCallerInfo;
    private SKSurface? _primarySurface;
    private RectangleF _rootBounds;
    private bool _hasLayout;

    // Called once per VL frame during Patch Update
    public UIRootLayer Update(LayoutableLayerBase? content, Vector2? explicitSizeDIP = null)
    {
        if (content is null)
        {
            _hasLayout = false;
            return this;
        }

        // Determine layout constraints from explicit size or last primary non-tooltip renderer
        float width, height;
        if (explicitSizeDIP.HasValue)
        {
            width = explicitSizeDIP.Value.X;
            height = explicitSizeDIP.Value.Y;
        }
        else if (_primaryCallerInfo is { } ci)
        {
            float scale = ci.Scaling > 0 ? ci.Scaling : 1f;
            width = ci.ViewportBounds.Width / scale;
            height = ci.ViewportBounds.Height / scale;
        }
        else
        {
            // Before first WM_PAINT, fall back to sensible default or intrinsic sizing
            width = 1920f;
            height = 1080f;
        }

        // Run YogaSharp ONCE here in Update, then copy results to CachedBounds across the tree
        content.CalculateRootYogaLayout(width, height);
        _rootBounds = content.Bounds ?? new RectangleF(0, 0, width, height);
        _hasLayout = true;
        return this;
    }

    public RectangleF? Bounds => _hasLayout ? _rootBounds : null;

    public void Render(CallerInfo caller)
    {
        // 1. Intercept tooltips immediately (just like VL.ImGui.Skia's ToSkiaLayer)
        if (caller.IsTooltip)
        {
            if (_hasLayout && IsFiniteMatrix(caller.Transformation))
                DrawTree(caller, isTooltipOrSecondary: true);
            return;
        }

        // 2. Ignore unbounded PictureRecorder (2e9 x 2e9) when capturing viewport size
        bool isPictureRecorder = caller.Surface is null &&
            (caller.ViewportBounds.Width > 1e6f || caller.ViewportBounds.Height > 1e6f);

        // 3. Track primary renderer surface so secondary previews (e.g. Inspector LayerWidget)
        //    don't hijack the primary window's ViewportBounds
        if (!isPictureRecorder)
        {
            if (_primarySurface is null || ReferenceEquals(caller.Surface, _primarySurface) || _primarySurface.Handle == IntPtr.Zero)
            {
                _primarySurface = caller.Surface;
                _primaryCallerInfo = caller;
            }
        }

        if (_hasLayout)
        {
            var taggedCaller = UICallerInfo.Attach(caller, new UIRenderPassToken
            {
                OwnerRoot = this,
                SurfaceHandle = caller.Surface?.Handle ?? IntPtr.Zero
            });
            DrawTree(taggedCaller, isTooltipOrSecondary: !ReferenceEquals(caller.Surface, _primarySurface));
        }
    }

    // ...
}
```

---

## 7. Optional Enhancement: Custom HDE Tooltip (`IValueViewer<T>`) for UI Layers

If your nodes expose a custom subtype interface (e.g. `IUILayer : ILayer` or `UIElement : ILayer`) rather than raw `ILayer` on their output pins:

- VVVV HDE dispatches tooltips to the most specific registered `IValueViewer<T>` (see `VL.CoreLib\help\API\Inspect\HowTo Patch a Tooltip.vl` and `VL.Stride.HDE\VL.Stride.HDE.vl`).
- You can ship an optional `YourUILib.HDE.vl` (loaded automatically by HDE when registered in package conventions or referenced) calling `HDE.Viewers.RegisterViewer` for `IValueViewer<IUILayer>`.
- **Benefits over default `LayerViewer`**:
  1. You control the exact offscreen preview coordinate space (`PixelTopLeft` / `DIPTopLeft` instead of `Normalized` + `Damper` + `ToQuadTransformation` inversion).
  2. You can render **YogaSharp debug overlays** in the tooltip (computed `Width × Height`, `FlexDirection`, margin/border/padding boxes like Chrome DevTools) alongside the rendered widget thumbnail.
  3. Even if pins remain typed as `ILayer` for seamless `VL.Skia` interop (`Group`, `Transform`, etc.), HDE's `AdaptiveViewer` inspects the **runtime value type**, so registering `IValueViewer<YourConcreteLayerBase>` still intercepts tooltips for any wire carrying an instance of your layer class!

---

## 8. Quick Checklist for Your Implementation

- [ ] Check **`caller.IsTooltip`** in `Render(CallerInfo)` and `Notify(INotification, CallerInfo)`; never update cached `CallerInfo` / `ViewportBounds` or run `YGNodeCalculateLayout` when `caller.IsTooltip == true`.
- [ ] Run YogaSharp layout in **`Update`** (at `UIRoot`), caching computed bounds into plain managed fields read by `Render` and `Notify`.
- [ ] Stamp `CallerInfo` at `UIRoot` via **`caller.WithRenderPaintHack(...)`** so child `ILayer`s detect when they are rendered standalone (mid-tree pin tooltip, Inspector `ImGui.Widgets.LayerWidget`, `PictureRecorder`).
- [ ] Never call `YogaNode.CalculateLayout(...)` on a node with `YogaNode.Parent != null`.
- [ ] Guard against **`PictureRecorder`**'s `2e9 × 2e9` `ViewportBounds` (`caller.Surface == null`) and **`LayerViewer`**'s singular `caller.Transformation` (`!float.IsFinite(...)` or zero scale when `ILayer.Bounds` was `null`/`Empty`).
- [ ] Ensure `ILayer.Bounds` matches the exact coordinate space in which `Render` draws the element so `LayerViewer` frames both root and child `ILayer` tooltips accurately.
