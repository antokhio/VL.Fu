# Task interaction-12: Top-left transform origin

Source: canvas patch evaluation (session notes, "TransformOrigin" finding). Pairs with `SetAnchor`, which already uses the convention this task moves to. A deferred fit in [task-interaction-13](task-interaction-13-canvas-limits-fit.md) would build on it.

## Goal

A node transforms about its top-left corner unless asked otherwise, and the origin is set the same way as the anchor. After this task:
- the default `TransformOrigin` is the node's top-left corner, so `SetTransform` reads like a plain matrix in the node's own space;
- the origin is an offset in layout units plus a ratio of the node's size, both from the top-left corner, like `AnchorStyle`;
- `SetTransformOrigin` takes units and `SetTransformOrigin (Ratio)` takes a ratio, where `(0.5, 0.5)` is the centre;
- the −1..1 convention and the advice to "give the content the origin (−1, −1)" are gone.

## Today

- `ILayoutable.TransformOrigin` is a `Vector2` in −1..1 with (0, 0) the centre; the default is the centre.
- `PivotInNode() = (origin + 1) / 2 × size`, so the pivot moves with the size. A canvas content that grows moves its pivot, and `CanvasProvider` compensates through `GestureMath.ComposeAboutPivot(view, PivotOfContent, delta)`. `Transformable` and the group transaction do the same through `TransformPivotInParent`.
- The `SetTransform` docs say it "rotates and scales it around its center".

## Design

### 1. Representation

| Member | Today | After |
|---|---|---|
| Fields | `_transformOrigin` (−1..1) | `_originOffset`, `_originRatio` (`Vector2` each, default zero) |
| `ILayoutable.TransformOrigin` | `Vector2` −1..1 | removed (see O1) |
| `ILayoutable.SetTransformOrigin(Vector2)` | −1..1, direct | removed (see O1) |
| `PivotInNode()` | `(o + 1) / 2 × size` | `_originOffset + _originRatio × size` |
| `TransformOriginStyle` | `(Inputs, Vector2 Origin)` | `(Inputs, Vector2 Offset, Vector2 Ratio)`, both finite, like `AnchorStyle` |
| `StageTransformOrigin` | `(Vector2)` | `(Vector2 offset, Vector2 ratio)`; `BeginStyle` stages zero for both |

`TransformPivotInParent` and `LocalTransformation` keep their formulas; only `PivotInNode` changes. The pivot is in node space, so it composes with the anchor as today: `BoxInParent.XY + PivotInNode()`.

### 2. Nodes

In `VL.Fu\src\Styles\TransformNodes.cs`:

| Node | Pin | Record |
|---|---|---|
| `SetTransformOrigin` | `Optional<Vector2> origin` in layout units (DIPs for a root in a window, world units under a canvas) | `TransformOriginStyle(inputs, origin, 0)` |
| `SetTransformOrigin (Ratio)` | `Optional<Vector2> ratio`, (0, 0) top-left, (0.5, 0.5) centre, (1, 1) bottom-right | `TransformOriginStyle(inputs, 0, ratio)` |

As with the anchor, each node sets one part and the later setter wins.

### 3. Consumers

| Consumer | Change |
|---|---|
| `CanvasProvider` | Keeps `ComposeAboutPivot`, since a patch may still set an origin. With the default the content's pivot is its top-left corner, which doesn't move when the content grows. The remark about fixed size or (−1, −1) goes. |
| `Transformable`, `GroupTransaction`, `Movable` | No code change: they read `TransformPivotInParent`. Their tests that assume a centre pivot change. |
| `Scrollable` | No change: it translates only. |
| `SelectionNotification`, hit testing, `Bounds` | No change: they map through `LocalTransformation`. |

### 4. Migration for patches

- A patch that relied on the centre default and rotates or scales with `SetTransform` now turns about the top-left corner. It adds `SetTransformOrigin (Ratio)` with (0.5, 0.5).
- A patch that used (−1, −1) drops the node.
- A patch that used another −1..1 value maps it as `ratio = (v + 1) / 2`.
- This changes behaviour without a compile error, so it gets a line in the release notes (see Docs).

## Decisions

| # | Decision |
|---|---|
| D1 | The default origin is the top-left corner, as the user decided. |
| D2 | The origin shares the anchor's representation: offset in layout units plus ratio of size. |
| D3 | Ratio is 0..1 from the top-left corner, not −1..1 from the centre, matching `SetAnchor (Ratio)` and the size ratios. |
| D4 | O1: A. The origin is style-only; no getter or pin on `ITransformable`. |
| D5 | O2: A. `SetTransform` turns about the transform origin, the top-left corner by default, and says so. |

## Open choices

All decided: O1 A (D4), O2 A (D5).

**O1. The direct `SetTransformOrigin` on `ILayoutable`.** Today it is a public method that the style commits through, but it isn't a `[Fragment]` pin.
- **A (chosen).** Remove it from `ILayoutable`, together with the `TransformOrigin` getter. The origin is style-only, like the anchor, so there is one way to set it. Expose `internal Vector2 PivotInNode` for tests.
- **B.** Keep a direct pair `SetTransformOrigin(Vector2 offset, Vector2 ratio)` and `TransformOrigin` as a getter for both, for C# callers.

**O2. `SetTransform`'s pivot.** With D1, `SetTransform` with a rotation turns a node about its top-left corner.
- **A (chosen).** Accept it, and document it on `SetTransform`: "about the transform origin, the top-left corner by default".
- **B.** Add a `SetTransform (Centered)` variant that also sets the ratio origin to (0.5, 0.5). Saves a node in a common case, at the cost of two nodes writing the origin.

## Tests

- `StylableTests`:
  - the origin record commits offset and ratio;
  - a removed origin returns to the top-left corner;
  - a non-finite value is skipped with a warning.
  - These replace the three −1..1 tests at about lines 286–315.
- `StyleNodeTests`:
  - both nodes appear in `Output_FromConstruction_IsBuilt`;
  - units land, ratio lands, the later setter wins, non-finite input is ignored.
  - These replace the tests at about lines 503–540.
- `RenderableTests`:
  - a rotation with the default origin maps `Layout` about the top-left corner;
  - a ratio origin (0.5, 0.5) about the centre;
  - a ratio origin follows a size change.
  - These rework the tests at about lines 212–257.
- `CanvasProviderTests`, `CanvasHostingTests`, `TransformableTests`, `MovableTests`, `GroupManipulationTests`, `ScrollableTests`: update setups that set (−1, −1) or assume the centre. A canvas test: the content grows between two wheel steps and the point under the cursor stays put without any origin set.

## Docs

- `ILayoutable.Transformation`: the pivot sentence.
- `SetTransform`, both origin nodes, and `TransformOriginStyle` summaries.
- `CanvasProvider` remarks: drop the (−1, −1) advice.
- `proposal-layoutable.md` (line 55), `summary-core-inheritance.md` (`Layoutable` bullet), and §10 of `proposal-style-instructions.md`.
- A "Breaking" line in the help or release notes for the default change.

## As built

- The members live on `ITransformable` / `Transformable<TSelf>` (split from `Layoutable` after this spec was written), not `ILayoutable`.
- **Breaking:** the public `TransformOrigin` getter and the `SetTransformOrigin` pin on every Fu node are gone (O1 A), and the default pivot is the top-left corner. A patch that used the pin moves to the style nodes; see §4 for the mapping. There is no release-notes file in the repository, so this is the note.
- `Transformable` keeps a direct commit, `internal SetTransformOrigin(Vector2 offset, Vector2 ratio)`, which `EndStyle` calls when the styled origin changed (the same styled/committed pattern as the transformation). Tests use it on nodes that aren't `IFuNode`s (`BehaviorScene`, `RenderableTests`), where a style can't reach. It warns on a non-finite value.
- `PivotInNode` is an internal property.
- `SetTransformOrigin (Ratio)` is `SetTransformOriginRatioNode.SetTransformOriginRatio`, named like `SetAnchorRatioNode`.
- `TransformOriginStyle.Build` throws for a non-finite offset or ratio, like the other records; the pass warns and skips it.
- Tests:
  - `StylableTests`: offset plus ratio of size, removal returns to top-left, non-finite skipped with a warning.
  - `StyleNodeTests`: both nodes in `Output_FromConstruction_IsBuilt`; units, ratio, the later setter wins, no value passes through, non-finite holds the earlier setter.
  - `RenderableTests`: rotation and scaling about the top-left by default, a ratio origin set before layout uses the laid-out size, a units origin, bottom-right ratio, translation ignores the origin, a ratio origin follows a size change, non-finite ignored with a warning.
  - `CanvasProviderTests` and `TransformableTests`: the "whatever the origin" rows are ratio (0, 0) and (0.5, 0.5); `Shown` takes a ratio. New: the content grows between two wheel steps and the cursor point stays with the default origin.
  - Tests that relied on the centre default (`MovableTests`, `ScrollableTests`, `CanvasProviderTests` pan, `CanvasHostingTests` counter-scale, `DeliveryTests` scaled and rotated hits, `RenderableClippingTests` rotated clip) set the ratio (0.5, 0.5) explicitly; `CanvasFramingTests.Frame_WaitsForContent` expects the top-left-pivot view `Scaling(2) · Translation(−5, −5)`.
- Not done: the help patches (`.vl`) need a look in vvvv for nodes that used the pin or relied on the centre.

## Risk

- Silent behaviour change in existing patches (§4). The user's patches are the main consumers; the help patches need a look in vvvv after the change.
