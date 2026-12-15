### PathFiller

![Drawing Structure](DrawingView.svg)

The `PathFiller` class is one of four sibling software units in the `Drawing` subsystem
(alongside `PathStroker`, `GradientPaint`, and `TilePaint`). It provides a
single public entry point family, `Fill(Surface, Path, Rgba32, FillRule, float)`,
`Fill(Surface, Path, Gradient, FillRule, float)`, and
`Fill(Surface, Path, TilePaint, FillRule, float)`, that rasterizes a
closed `Geometry.Path` onto a `Canvas.Surface` with a solid color, a linear/radial gradient, or a
repeating tiled pattern, using an antialiased
signed-area/coverage-accumulation scanline algorithm. The supporting `FillRule` enum and the
internal `EdgeFlattener`/`ScanlineRasterizer` helpers are documented inline here, because none of
them has any independent behavior beyond supporting `PathFiller.Fill` - as is a fourth internal
helper, `ClipMask` (see *ClipMask (internal) and the internal clip-aware `Fill` overloads* below),
which represents a PDF content stream's active clipping path and is consumed, via new internal
clip-aware `Fill` overloads, solely by `DemaConsulting.CanvasNet.Pdf`.

#### Purpose

`PathFiller` turns vector path geometry into rendered pixels: it flattens every subpath's lines,
curves, and arcs into a closed polygon, then rasterizes those polygons with analytically computed
antialiased pixel coverage, compositing the result directly onto a `Surface` using its existing
Porter-Duff "over" blend pipeline. It supports both `FillRule.NonZero` and
`FillRule.EvenOdd` winding resolution (matching SVG/CSS `fill-rule` semantics), correctly
renders holes via nested, counter-wound subpaths, and treats
every subpath as implicitly closed regardless of whether the path explicitly called `Close`.
Alongside the original solid-color `Fill` overload, `PathFiller` also exposes a gradient-paint
`Fill(Surface, Path, Gradient, FillRule, float)` overload that shares every bit of this unit's
flattening, clip-bounds, and validation logic - see *GradientPaint Unit Design*
(`gradient-paint.md`) for the gradient-specific evaluation algorithm it delegates to - and a
tile-paint `Fill(Surface, Path, TilePaint, FillRule, float)` overload that shares the same
flattening, clip-bounds, and validation logic again - see *TilePaint Unit Design*
(`tile-paint.md`) for the tile-specific evaluation algorithm it delegates to. Font parsing
remains outside this unit: callers supply ordinary `Geometry.Path` instances whether they came
from handwritten geometry or from `Fonts.TrueTypeFont`.

#### Coordinate Convention

**This is the first unit in CanvasNet that produces actual rendered pixel output from path-space
coordinates, so its coordinate convention is stated explicitly and applies throughout this
document and the `PathFiller`/`EdgeFlattener`/`ScanlineRasterizer` source:** pixel `(x, y)` covers
the path-space unit cell `[x, x + 1) x [y, y + 1)`, with `y` increasing downward (matching
`Surface`'s row-major, top-to-bottom row order). A path coordinate of, for example, `(2.5, 1.5)`
falls exactly at the center of pixel `(2, 1)`. This convention is what makes the analytic coverage
math well-defined: "how much of pixel `(x, y)`'s unit cell lies inside the filled region" is a
precise geometric question once cell boundaries are pinned to integer path coordinates this way.

#### Data Model

| Type | Description |
| -------------------- | --------------------------------------------------------------------- |
| `FillRule` | Public enum: `NonZero`, `EvenOdd` - selects winding-count resolution. |
| `EdgeFlattener` | Internal static class: converts a `Path`'s subpaths into polygons. |
| `ScanlineRasterizer` | Internal static class: rasterizes polygons into row coverage. |
| `ClipMask` | Internal sealed class: immutable analytic-rectangle/dense clip mask. |
| `PathFiller` | Public static class: the single `Fill` entry point. |

`FillRule.NonZero` (the default) treats a pixel as filled whenever the accumulated signed winding
count at that pixel is non-zero, regardless of magnitude - this is the conventional default for
most vector-graphics fill operations, correctly handling nested same-wound shapes as solid and
nested counter-wound shapes as holes. `FillRule.EvenOdd` instead treats a pixel as filled whenever
the winding count is odd, ignoring winding direction entirely - crossing any edge toggles the
fill state, which is what makes a self-intersecting shape (for example a five-pointed star drawn
without lifting the pen, or two overlapping same-wound rectangles) render with alternating
filled/unfilled regions rather than a single solid union.

#### Key Methods

##### PathFiller.Fill(Surface surface, Path path, Rgba32 color, FillRule fillRule, float flattenTolerance)

Fills `path` with the solid `color` onto `surface`, using `fillRule` to resolve overlapping
windings and `flattenTolerance` to bound curve-flattening error (see `BezierFlattening`'s own
tolerance semantics; the default `0.25f` matches a typical single-pixel-scale flattening budget).
There is deliberately no transform parameter this phase - `path`'s coordinates are interpreted
directly in `surface`'s pixel space; a future phase may add transform support once the `Drawing`
subsystem grows a dedicated transform concept.

**Algorithm**:

1. Validate `surface` and `path` are non-null, `fillRule` is a defined `FillRule` value
   (`Enum.IsDefined<FillRule>(fillRule)`, matching `BmpCodec.Save`/`TiffCodec.Save`'s own
   enum-validation convention) - rejected here rather than being silently treated as `EvenOdd` by
   `ScanlineRasterizer.ResolveCoverage`'s winding-resolution `else` branch, which has an explicit
   case only for `NonZero` - and `flattenTolerance` is finite and strictly
   positive (`float.IsFinite(flattenTolerance) && flattenTolerance > 0`) - a non-finite tolerance
   (`NaN`/`+-Infinity`) is rejected here rather than being allowed to silently reach
   `EdgeFlattener`/`BezierFlattening`, where flatness comparisons involving a non-finite tolerance
   never succeed and curve subdivision would instead recurse to its maximum depth, wastefully
   allocating on the order of a million points before ultimately producing a meaningless result.
2. Call `EdgeFlattener.Flatten(path, flattenTolerance)` **first** to obtain one closed polygon per
   subpath. Curve/arc flattening is the expensive part of this method, so it is performed exactly
   once; there is deliberately no separate, earlier call to `Path.GetBounds(flattenTolerance)`
   (which would flatten every curve a second time purely to compute a bounding box).
3. Compute the path's bounds directly from the already-flattened polygons' own vertices (folding
   `Rect.Union` over each vertex, starting from `Rect.Empty`) and intersect that bounds with
   `surface`'s `[0, Width) x [0, Height)` pixel extent via `Rect.Intersect`. If the flattened
   bounds or the intersection is empty (`Rect.IsEmpty`), return immediately - a well-defined
   no-op. Because flattening has already occurred by this point, this no-op check no longer
   avoids the flattening cost itself, only the cost of the rasterize-and-composite step -
   flattening an out-of-bounds or degenerate path is cheap relative to full rasterization, so this
   remains an acceptable trade-off for avoiding the double-flatten.
4. Call `ScanlineRasterizer.Fill(surface, polygons, color, fillRule, clipBounds)` to rasterize and
   composite the already-flattened polygons, where `clipBounds` is the intersected `Rect` from
   step 3.

**Throws:**

- `ArgumentNullException` - when `surface` or `path` is `null`
- `ArgumentOutOfRangeException` - when `fillRule` is not a defined `FillRule` value, or when
  `flattenTolerance` is non-finite, or less than or equal to
  zero (matching `BezierFlattening`'s own tolerance-validation convention, extended to also reject
  `NaN`/`Infinity` explicitly rather than relying on comparison operators alone)

##### PathFiller.Fill(Surface surface, Path path, Gradient paint, FillRule fillRule, float flattenTolerance)

Fills `path` onto `surface` with a linear or radial `Gradient` (see *GradientPaint Unit Design*,
`gradient-paint.md`) instead of a solid color, evaluated once per pixel and scaled by that pixel's
antialiased fill coverage exactly like the solid-color overload. It shares every bit of
flattening, clip-bounds computation, and `fillRule`/`flattenTolerance` validation with the
solid-color overload via the private `TryFlattenForFill`/`ValidateFillArgs` helpers - the only
difference is that `ScanlineRasterizer.Fill`'s gradient-aware overload is invoked instead of its
solid-color overload, and it additionally rejects a `null` `paint` argument with
`ArgumentNullException`.

##### PathFiller.Fill(Surface surface, Path path, TilePaint paint, FillRule fillRule, float flattenTolerance)

Fills `path` onto `surface` with a repeating tiled pattern supplied by a `TilePaint` (see
*TilePaint Unit Design*, `tile-paint.md`) instead of a solid color or gradient, evaluated once per
pixel and scaled by that pixel's antialiased fill coverage exactly like the other two overloads.
It shares the same private `TryFlattenForFill`/`ValidateFillArgs` helpers as the solid-color and
gradient overloads for flattening, clip-bounds computation, and `fillRule`/`flattenTolerance`
validation - the only difference is that `ScanlineRasterizer.Fill`'s tile-paint-aware overload is
invoked instead, and it additionally rejects a `null` `paint` argument with
`ArgumentNullException`. `TilePaint` itself does not own the lifetime of the `Surface` it wraps;
this overload neither disposes nor otherwise mutates that `Surface` - it only samples it.

##### EdgeFlattener.Flatten(Path path, float tolerance) (internal)

Converts every one of `path`'s subpaths into a closed polygon (a `List<Vector2>`), returning one
polygon per subpath in the same order. For each subpath, walks its `Commands` starting from
`Start` (mirroring the current-point bookkeeping `Path.GetBounds` itself uses): `LineTo` appends
its end point directly; `QuadraticBezierTo`/`CubicBezierTo` flattens via
`BezierFlattening.FlattenQuadratic`/`FlattenCubic`; `ArcTo` first converts to cubic Bezier
segments via `SvgArcConverter.ToBeziers`, then flattens each resulting segment via
`BezierFlattening.FlattenCubic`; `Close` contributes no point of its own (closure is handled
below).

**Architectural decision: every subpath is always treated as implicitly closed for fill
purposes, regardless of `Subpath.IsClosed`.** A fill operation has no meaningful notion of an
"open" boundary - unlike a future stroke operation, which would need to distinguish an open path
(rendering flat/round/square end caps) from a closed one. After walking a subpath's commands, if
its last emitted point does not already coincide with `Start` (compared with **exact
floating-point equality**, not an epsilon tolerance), an explicit closing point equal to `Start`
is appended. If the last point already coincides with `Start` (for example, an explicitly closed
subpath whose final command's end point already equals `Start`), no duplicate closing point is
appended. Exact equality is correct (not merely convenient) here because both
`BezierFlattening.FlattenCubic`/`FlattenQuadratic` and `SvgArcConverter.ToBeziers` are
deliberately designed so the very last point written for any command is always the original,
caller-supplied `PathCommand.EndPoint` verbatim - `SvgArcConverter` explicitly forces its final
Bezier segment's end point to the caller-supplied `end` rather than a value obtained from
trigonometric evaluation, precisely so no residual floating-point drift can occur. Since the last
emitted point is therefore never a computed approximation, the only way it can differ from
`Start` is a genuine, intentional gap in the path data - not floating-point rounding - so an
epsilon comparison would risk silently dropping a real closing edge rather than guarding against
any actual rounding error.

**Degenerate subpaths** (a subpath whose walked points, after the implicit-close step, number
fewer than 3) are passed through as-is with no special-casing here - `ScanlineRasterizer`
independently treats any polygon with fewer than 2 usable edges as contributing zero coverage
(see below), so no upstream filtering is required.

##### ScanlineRasterizer.Fill(Surface surface, IReadOnlyList\<List\<Vector2\>\> polygons, ...) (internal)

Rasterizes `polygons` (already-flattened, already-closed polygons from `EdgeFlattener`) onto
`surface`, restricted to `clipBounds`, using the AGG/FreeType-style **analytic**
signed-area/coverage-accumulation scanline algorithm - not supersampling. This produces exact,
continuous fractional pixel coverage from the sub-pixel geometry of each edge, rather than an
approximation converging only as the sample count grows.

**Algorithm**:

1. **Edge table construction**: every directed edge (`a` -> `b`) of every polygon is examined.
   Edges classified as horizontal (`|a.Y - b.Y| <= NearZeroDisplacement`) contribute no vertical
   coverage and are skipped entirely. Every other edge is normalized into
   `Edge { TopY < BottomY, TopX (x at TopY), Slope (dx/dy), Direction (+1 if original a.Y < b.Y,
   else -1) }` and the edge table is sorted by `TopY`, giving each edge's own winding direction
   independent of which endpoint was listed first in the polygon.
2. **Sweep**: rows are swept top-to-bottom from `clipBounds.Top` to `clipBounds.Bottom`. An
   active-edge list is maintained: edges are added from the sorted edge table once the sweep
   reaches their `TopY`, and removed once the sweep passes their `BottomY` - bounding the total
   maintenance work to `O(edges + total edge-row crossings)` rather than `O(edges x rows)`.
3. **Per-row cell accumulation, not per-interval edge sorting**: every active edge's extent within
   the row is captured as a `RowEdge` (its `x` at the row's top and bottom, its vertical span
   within the row, and its winding `Direction`). Each `RowEdge` is then accumulated
   **independently** into two shared, dense per-column arrays for the row - `cover[x]` (the net
   signed vertical extent contributed by every edge slice passing through column `x`) and `area[x]`
   (the exact signed sub-cell area of column `x` lying to the right of every edge slice passing
   through it) - via `AccumulateRowEdge` (reusing the same `AccumulateSingleColumn`/
   `AccumulateSlantedSpan` per-edge geometry as a single-edge design would use), with **no sorting
   of edges by `x` and no pairing of edges into "inside gaps" whatsoever**. `AccumulateSingleColumn`
   (near-vertical edges) is `O(1)` per edge, but `AccumulateSlantedSpan` (slanted edges) walks
   every pixel column the edge's row-restricted segment crosses, costing `O(1 + columns crossed)`
   - up to `O(clippedWidth)` for a single edge that is nearly horizontal within the row and spans
   the whole visible width. So this phase costs `O(edges + total columns crossed by every edge's
   row-restricted segment)`, not a flat `O(edges)`: it approaches `O(edges)` only for edges that
   are steep relative to the row height, and degrades toward `O(edges * clippedWidth)` for many
   edges that are each nearly horizontal within one row. This mirrors AGG's own
   `rasterizer_cells_aa::line`/FreeType's `gray_render_line`, which pay the same per-crossed-pixel
   cost for the same reason: exact per-pixel coverage output fundamentally requires visiting every
   pixel a slanted edge's row-restricted segment actually crosses - there is no way to produce
   antialiased per-pixel coverage without that visit, so this cost is accepted rather than
   "fixed".
4. **Single left-to-right sweep and fill-rule resolution**: a running `accumulatedCover` total
   starts at zero. At each column `x`, `accumulatedCover` is first advanced by this column's own
   `cover[x]` (folding this column's own vertical edge crossings into the running winding total),
   and only then is the row's raw signed value resolved as `accumulatedCover + area[x]` (the
   updated running total, including this column, plus this column's own partial-edge geometry),
   converted to a `[0, 1]` coverage fraction by `ResolveCoverage` per `FillRule` (`NonZero`:
   `min(1, abs(total))`; `EvenOdd`: fold `total` into `[0, 2)` and reflect,
   `folded > 1 ? 2 - folded : folded`). The resulting
   per-pixel `float[]` coverage row for the row's clipped `[minX, maxX)` sub-range is composited
   directly via the internal, workspace-reusing
   `Surface.CompositeOverSpan(y, minX, coverage, color, workspace)` overload - a single
   `Surface.CompositeSpanWorkspace` is rented (`CompositeSpanWorkspace.Rent`) once, sized to the
   row width, before this method's row loop begins, and reused for every row's composite call, so
   `CompositeOverSpan`'s scratch buffers are acquired exactly once per `Fill` call rather than
   once per row (see *Surface Unit Design*, `../canvas/surface.md`, for the workspace type
   itself) - no full-row or full-surface coverage buffer is ever allocated; only the current
   row's `cover`/`area`/coverage arrays exist at any time.
   - **Touched-window trimming (profile-driven optimization)**: `CoverageSweep.MoveNext` does not
     yield the full clipped row. For each row, the single-pass path computes the smallest column
     range `[lo, hi]` any `RowEdge` can touch (falling back to the full range when an edge
     coordinate is non-finite or beyond `TouchedRangeLimit`), clears and sweeps only that range,
     fills the constant tail to the right of `hi` with `ResolveCoverage(accumulatedCover)` (no edge
     contributes there, so `area` is zero), and finally trims leading and trailing columns whose
     resolved coverage is exactly zero. `MoveNext` yields `(y, x, rowCoverage)` for that trimmed
     window and skips rows whose window is empty. Zero coverage means "pixel untouched" in
     `Surface.CompositeOverSpan`, so the trimmed and skipped columns/rows would not have changed
     any pixel; the result is pixel-identical to compositing the full row. The dense clip multiply
     (`ApplyClip`) operates on the same window and uses `TensorPrimitives.Multiply`, which is
     bit-identical to the scalar float multiply. After the clip multiply (and on the multi-breakpoint
     `EvenOdd` path, which starts from a full-row window) `ApplyClip` trims again, so zero coverage
     produced by the clip never reaches the compositor; the window length becomes 0 for an empty row.
   - **Why this handles crossing/self-intersecting edges correctly, not merely assumed absent**:
     a prior revision of this algorithm split each row into sub-intervals at every edge's own
     start/end `y`, sorted the edges spanning each sub-interval by `x` once, and relied on that
     order staying fixed for the sub-interval's whole vertical extent. That assumption fails
     whenever two edges actually cross each other's `x`-order strictly inside a sub-interval (not
     at a shared vertex or row boundary) - which happens for ordinary self-intersecting polygons
     such as a bowtie or star, which `EdgeFlattener` does not detect or split - producing gross
     over-filling (reproduced: ~100% fill where a dense-supersampling ground truth reference is
     ~67%, under both fill rules, for a simple two-edge bowtie crossing mid-row). Cell-based
     accumulation sidesteps this entirely: each edge only ever contributes to the specific
     column(s) it geometrically passes through, independently of every other edge, and the
     sweep's running total reconstructs the correct winding number at every `x` purely via
     summation - which is
     associative/commutative regardless of the order in which edges cross one another. No
     comparison between edges' `x`-positions is ever needed, so crossing and self-intersecting
     edges are handled correctly by construction, not merely assumed absent.
   - **Trade-off: coincident/duplicate edges within the same cell (exact for `EvenOdd` vertical edges,
     below).** Because each
     edge's contribution is accumulated independently rather than resolved against a per-cell
     winding decision first, two edges that occupy the same, or overlapping, sub-pixel position
     within one cell (for example, an identical polygon submitted twice, or two distinct
     overlapping shapes whose boundaries both land in the same pixel column) have their raw
     signed cover/area contributions sum linearly, which can exceed the single-shape value before
     `ResolveCoverage` folds the total back into `[0, 1]` - this is the same documented, accepted
     behavior of AGG/FreeType/`stb_truetype` for coincident/overlapping contours within one cell,
     and is a materially rarer case in practice than ordinary self-intersecting geometry, which is
     why this trade-off is accepted in exchange for fixing the crossing-edge bug above. For
     `NonZero` the clamp makes the result exact for coincident edges anyway; for `EvenOdd` the
     next bullet removes the trade-off for vertical edges.
   - **Fix: exact parity resolution of `EvenOdd` cells holding several vertical edges.** The fold
     of a cell's summed cover/area is only valid while the winding value inside the cell stays on
     one linear piece of the triangle wave. Several edges in one cell violate that: four
     coincident edges at a fractional `x` sum to a raw `0.784` where the true even-parity
     coverage is `0`, which painted a full-height column of ink along the shared left edge of
     stacked even-odd rectangles at every device size where that edge is not pixel-aligned (ink
     7-19 % above the exact area). Under `EvenOdd` only, `AccumulateEdge` records, for every
     single-column edge spanning the whole row (or sub-row interval), the cell and the in-cell `x`
     (`_cellEntries`, `_cellEdgeCount`), and marks cells touched by a slanted or partial-height
     edge as unsafe (`_cellUnsafe`). When a cell holds two or more recorded edges and is not
     unsafe, `TryResolveDirtyCell` takes the winding parity left of the cell
     (`round(accumulatedCover / height)`), toggles it at each edge's sorted in-cell `x`, and
     returns the odd-parity length - exact for coincident or nested non-crossing vertical edges.
     If the incoming winding is not within 0.01 of an integer the cell falls back to the fold.
     `NonZero` rows and `EvenOdd` cells without two or more vertical edges follow the original
     code path unchanged (the counter arrays are allocated and touched only for `EvenOdd`).
     Known limit: a cell that also holds a slanted or partial-height edge, with several other
     edges crossing within it, keeps the fold approximation.
   - **Fix: exact sub-row splitting for multiple `EvenOdd` toggles within one row.**
     `ResolveCoverage`'s `EvenOdd` fold collapses a single scalar - the row-height-weighted
     integral of winding number over the row - into a parity value via `magnitude % 2` (reflected
     above `1`). Folding and integrating only commute when at most one edge's `Y0`/`Y1` lands
     strictly inside the row for a given column; when two or more do (for example several nested
     shapes whose boundaries are all closer together than one device pixel - the "double border"
     regression: four nested rectangles whose y-boundaries all land in the same row), the single
     fold sees only the row's total accumulated winding, not how many times parity actually
     toggled across the row's height, and silently produces the wrong coverage (observed: a fully
     opaque fold where the true height-weighted parity average is a fraction such as ~0.33).
     `FillRule.NonZero` never needs this reasoning - its fold (`magnitude != 0`) is a single
     yes/no threshold on the same running total regardless of how many times winding crosses zero
     within the row, so it trivially commutes with integration - which is why this fix touches
     only the `EvenOdd` path and leaves `NonZero`'s code path completely untouched, bit-for-bit,
     with no performance change whatsoever for `NonZero` or for any `EvenOdd` row with fewer than
     two mid-row breakpoints (the overwhelming common case, handled by the original, unmodified
     single-pass accumulation method). Only when `EvenOdd` and two or more distinct `Y0`/`Y1`
     values land strictly inside the row does the rare slow path run: the row is split into
     sub-intervals at each breakpoint; every `RowEdge` is re-clipped to each sub-interval's
     `[top, bottom)` span by linearly re-interpolating its already-affine `x(y)` mapping at the
     sub-interval's boundaries - exact for slanted edges as well as axis-aligned ones, since
     restricting an affine function to a sub-interval of its domain and re-evaluating its
     endpoints is exact, not an approximation. By construction no breakpoint lands strictly inside
     any single sub-interval (breakpoints are exactly the sub-interval boundaries), so within any
     one sub-interval no edge newly starts or stops partway through for any column - restoring the
     single-toggle-per-row precondition the unmodified `ResolveCoverage` fold already relies on, so
     each sub-interval's coverage is resolved by that same unmodified fold, scaled to that
     sub-interval's own height, and the sub-intervals' coverages are combined by weighting each by
     `sub-interval height / row height` and summing - exactly the height-weighted parity average
     the single fold was supposed to approximate, now computed exactly because each term is
     independently resolved over a range where the fold is valid.

**Degenerate input**: an empty `polygons` list, or a polygon reduced (after edge-table
construction skips horizontal edges) to fewer than 2 usable non-horizontal edges, contributes no
coverage at any pixel and is a well-defined no-op - it is never treated as an error.

**Architectural decision: dense per-row `cover`/`area` buffers, not sparse AGG-style cells.** The
canonical AGG rasterizer accumulates coverage into a sparse per-scanline cell list, coalescing
adjacent cells later. This unit instead allocates one dense `float[]` pair per swept row, sized to
the clipped row width. For the typical, modest surface sizes and path complexity this library
targets, the simpler dense representation avoids the bookkeeping and allocation overhead of cell
coalescing, at the cost of `O(clippedWidth)` per-row work regardless of how few edges actually
cross that row - an acceptable trade-off given `clipBounds` already restricts the swept region to
the path's own bounds intersected with the surface, not the surface's full width.

**Complexity**: edge-table construction is `O(edges log edges)` (it sorts the edge table by
top-Y so the sweep can add edges via a single forward-only pointer); active-edge-list maintenance
is `O(edges + total edge-row crossings)`; per-row cell accumulation is `O(edges + total columns
crossed by every edge's row-restricted segment within that row)` (see the per-row cell
accumulation step above for why this is not a flat `O(edges)`, and degrades toward
`O(edges * clippedWidth)` only for the atypical case of many edges nearly horizontal within a
single row); and the dense per-row buffers themselves cost `O(rows * clippedWidth)` regardless of
edge count - i.e. every term is bounded by the clipped bounding box of the path, not the full
surface, and no edge is ever revisited for rows outside its own vertical extent. The rare
`EvenOdd` multi-toggle-per-row sub-row-splitting path (see above) raises that row's own cost from
`O(edges + clippedWidth)` to `O(edges + clippedWidth * breakpoints)` - re-accumulating cell
contributions once per sub-interval - strictly worse than the common case, but only for the rare
row where two or more edges' boundaries coincide within one device pixel, and still bounded by the
number of edges actually active in that one row, so it cannot degrade the algorithm's overall
complexity beyond a small, rare, local constant-factor multiplier confined to that row.

These complexity properties (in particular, avoiding an `O(edges^2)` or `O(edges * rows)`
blowup) are established by this design-level analysis and confirmed by code/design review of
the implementation against it, not by automated runtime performance tests - a deliberate design
decision, since wall-clock assertions are unreliable guards for algorithmic complexity on
heterogeneous CI hardware.

##### ClipMask (internal) and the internal clip-aware `Fill` overloads

`ClipMask` (`Drawing/ClipMask.cs`) is a fourth internal helper documented inline here, alongside
`EdgeFlattener`/`ScanlineRasterizer`, for the same reason: it has no independent behavior beyond
supporting clip-path enforcement, and is not a new public `Drawing` unit (unlike `TilePaint`) -
see that file's own remarks for why this "internal helper" treatment, not a "new public unit"
treatment, was chosen. It represents a PDF content stream's current clipping path
(`DemaConsulting.CanvasNet.Pdf`'s only consumer, an `InternalsVisibleTo` friend assembly) as an
immutable, per-pixel `[0, 1]` antialiased coverage buffer bound to a fixed `Width`/`Height` device
pixel extent - coverage, not a boolean inside/outside bit, so a clip boundary's own antialiasing
composes smoothly with whatever is painted through it.

- **`ClipMask.FromPath(Path path, FillRule fillRule, int width, int height, float flattenTolerance)`**
  validates its arguments via the same `PathFiller.ValidateFillArgs`/`GetPolygonBounds` helpers
  `PathFiller.Fill` itself uses (both widened from `private` to `internal` for exactly this
  reuse) and flattens `path` via `EdgeFlattener.Flatten`. If the flattened geometry is a single
  axis-aligned rectangle (one polygon of four vertices, optionally with a repeated closing vertex,
  whose edges alternate horizontal and vertical within a `1e-3` pixel tolerance, in either winding;
  the fill rule is irrelevant for it), the result is an *analytic rectangle* with no dense buffer:
  coverage is the product of per-axis fractional overlaps, which equals the rasterized area
  coverage of an axis-aligned rectangle. Anything else (rotated rectangles, curves, several
  subpaths) keeps the dense form: the polygons' bounds are intersected with the `width` x `height`
  extent and, when non-empty, the internal `ScanlineRasterizer.AccumulateCoverageMask(polygons,
  fillRule, clipBounds, mask, maskWidth, originX, originY)` entry point runs an independent, clip-less
  `CoverageSweep` and copies each resolved row's coverage into a `float[]` over the clip's own
  bounding box (`originX`/`originY` give the device pixel the mask's column/row `0` corresponds to).
  `ClipMask.FromPathDense` always builds the dense form (a reference for tests).
- **Representation.** Coverage at a pixel (as `GetCoverage` reports it, used for images) is
  `dense(x, y) * columnFactor(x) * rowFactor(y)`, where the factors are the analytic rectangle's
  exact per-axis overlap with the pixel and `dense` is an optional shared buffer. For fills the
  rectangle is instead applied geometrically (via `TryClipPolygonsToRect`, described below) and
  only `dense` is multiplied. A pure rectangle has no `dense`; a dense mask has a rectangle equal
  to its buffer bounds (all factors `1`); a dense mask restricted by a rectangle shares the buffer
  and applies the restriction lazily through the factors.
- **`ClipMask.FromPathOrNull` / `ClipMask.Combine`.** `FromPathOrNull` returns `null` ("no clip")
  when the clip is a rectangle covering the whole surface (within `1e-3` pixels), which is what
  Word and other document exporters emit around most operations. `Combine(current, next)` treats `null` as
  "no clip", intersects otherwise, and normalizes a full-surface result to `null`. An empty clip
  stays a non-null empty mask so that painting is suppressed.
- **`ClipMask.FromCoverage(coverage, regionX, regionY, regionWidth, regionHeight, width, height)`**
  (internal) wraps coverage a caller already computed per pixel over a whole-pixel region (the PDF
  renderer's stencil masks, resampled onto the device grid) as a dense mask whose rectangle is the
  region; it keeps the array without copying, returns an empty mask for an empty region, and throws
  `ArgumentException` for a region outside the extent or an array of the wrong length. It is
  pinned by the `ClipMask_FromCoverage_*` tests.
- **`ClipMask.Intersect(ClipMask other)`** returns a new `ClipMask` that is the geometric
  intersection of the two (both must share the same `Width`/`Height`), implementing "the new
  clipping path shall be the intersection of the current clipping path and the newly constructed
  path" (PDF 32000-1 §8.5.4). Rectangle with rectangle is a new rectangle (no dense buffer allocation, though
  where both edges fall within the same fractional pixel the result is the geometric overlap rather
  than the product of two coverages - an antialiasing-neutral sub-pixel difference; for example
  two rectangles sharing a pixel covered 0.5 and 0.7 intersect to 0.5, where the product of the
  dense coverages would give 0.35, an error of up to 0.25 per boundary pixel. This was
  investigated as a suspected regression against the all-dense product and confirmed as the more
  accurate result, not a bug; it is pinned by the `ClipMask_Intersect_*` tests); rectangle
  with dense shares the dense buffer and restricts it by the rectangle (no dense buffer allocation, no product
  pass); dense with dense allocates only over the overlap of the two bounds and multiplies per-row
  spans, folding in each operand's rectangle factors on the outermost columns and rows. Neither
  operand is ever mutated, which is what lets `PdfDocument.GraphicsState.Clone()` safely copy a
  `ClipMask` reference as-is for `q`/`Q` save/restore scoping. Dense buffers are plain arrays
  rather than pooled ones: they are shared across saved graphics states with no disposal point,
  so returning them to a pool could cause use-after-return.
- **`ClipMask.GetCoverage(int x, int y)`** returns `0f` for any out-of-bounds `(x, y)`, otherwise
  the coverage - so a clip mask can only ever restrict paint, never grant coverage beyond what
  it was built for.

To thread an active `ClipMask?` through rasterization without widening `PathFiller.Fill`'s public
contract, each of the 3 public `Fill` overloads (`Rgba32`/`Gradient`/`TilePaint` paint) was
converted into a one-line forwarder that calls a new, same-named **internal** overload (adding one
extra `ClipMask? clip` parameter, positioned right after the paint argument) with `clip: null` -
so the public API's signatures/behavior/docs are entirely unchanged, while the new internal
overloads carry the real clip-aware implementation and are the ones `PdfDocument` actually calls.
`ScanlineRasterizer.Fill`'s own 3 overloads (already fully internal) instead gained an optional
`ClipMask? clip = null` parameter directly, threaded into a new `CoverageSweep` constructor
parameter. When non-null, each overload first applies the clip's analytic rectangle
*geometrically*: `ClipMask.TryClipPolygonsToRect` clips every fill polygon to the rectangle
(Sutherland-Hodgman against the four axis-aligned half-planes, in `double` math with intersection
coordinates snapped exactly onto the boundary; polygons fully inside are passed through without
allocation, disjoint or degenerate ones are dropped, and clipped output is re-closed explicitly as
the edge table requires), and the sweep's bounds are narrowed to the clipped polygons' bounds.
Clipping a closed chain against a half-plane preserves the winding number of every point inside
it, so both `NonZero` and `EvenOdd` stay correct. The reason is ink fidelity: multiplying fill
coverage by rectangle-clip coverage squares the edge-pixel coverage `f` to `f^2` wherever a fill
edge coincides with a clip edge (the common case for CSS borders, double rules and footer rules,
where a clip band is cut exactly to the stroked/filled rule), which made 0.75-1.25 pt rules lose
10-60 % of their ink. Clipping geometrically yields exactly one coverage value for any relationship
between fill edge and clip edge (coincident, crossing or unrelated), because the rasterizer itself
conserves area. `CoverageSweep` then restricts its swept column/row range to the clip's
whole-pixel bounds (edges outside the range are still handled analytically by the accumulation
overflow logic) and, after each row's coverage is resolved, multiplies *only* the dense buffer's
row (if any) per column. A clip made only of axis-aligned rectangles (an even-odd ring or band,
overlapping non-zero rectangles; up to 256 rectangle subpaths) is additionally decomposed, by
a sweep over horizontal slabs (sorted open/close events per slab, then run merging), into at most
1024 *disjoint pieces* (`HasPieces`; up to 256 rectangle subpaths).
`TryClipPolygonsToRect` then clips the fill polygons to each piece overlapping the polygons' bounding box
(a cheap reject, so cost scales with the overlapping pieces) and concatenates the results
(pieces are disjoint, so the rasterizer's signed-area accumulation sums coverage exactly across
shared piece edges) and the dense buffer is *not* multiplied for fills (it still backs
`GetCoverage` for images). `Intersect` keeps pieces for rectangle x union (each piece restricted)
and union x union (pairwise overlap, falling back to the dense product above 1024 pieces); any
operand with curves or rotated edges drops them. This fixed a reported header rule (an even-odd
fill whose outer bar edge coincides with a `W*` rectangle-band clip) that lost up to 40 % of its
ink at some render sizes because the dense clip's edge coverage was multiplied into the fill's.
Known residual: a true dense (curved/rotated) clip still multiplies, which
is an independence approximation (as in Skia/AGG antialiased clip masks), so a fill edge coincident
with a non-rectangular clip edge keeps some edge attenuation. Axis-aligned images under a rectangle
or rectangle-union clip use `GetRectsWithinShape`: the clip is intersected geometrically with the
image's device rectangle and each pixel gets `coverage(image and clip) / coverage(image)`, so an
image edge coincident with a clip edge is counted once (`PdfDocument.Images.cs`). Known limits
(documented, not fixed): dense (curved/rotated) clips, clip products beyond 1024 pieces, and
rotated or skewed images under any clip keep the per-pixel product, with error confined to edge
pixels where both coverages are fractional (at most 0.25 of a pixel's coverage).

A related rasterizer fix: for `EvenOdd`, `CoverageSweep` now routes a row to the exact sub-row
splitting path whenever two or more edge boundaries fall strictly inside the row, *even when they
coincide at one y* (previously coincident boundaries were merged before counting). Several edges
starting at the same y in one column (for example nested rectangles all clipped to one common top
edge) change that column's winding by two or more at once, which the single scalar fold of the
row integral cannot resolve (it yielded 25 % coverage where 0 is correct). The cost is limited to
the affected rows.

#### Error Handling

All argument validation is performed by `PathFiller.Fill` itself, at the very start of the
method, before any bounds computation or rasterization begins (see above). `EdgeFlattener` and
`ScanlineRasterizer` are internal helpers that assume valid, already-validated input from
`PathFiller.Fill` and perform no further validation of their own; they are only ever reached after
`PathFiller.Fill`'s guards and the empty/out-of-bounds no-op check have already passed. `ClipMask`
performs its own argument validation (null path, non-defined `FillRule`, non-finite/non-positive
`flattenTolerance`/`width`/`height`) since `FromPath` is itself an entry point, not a callee that
can assume already-validated input the way `EdgeFlattener`/`ScanlineRasterizer` do.

#### Dependencies

`PathFiller` (and its internal `EdgeFlattener`/`ScanlineRasterizer`/`ClipMask` helpers) depend on
`System.Numerics.Vector2` (in-box BCL type), the `Geometry` subsystem's `Path`, `Subpath`,
`PathCommand`, `Rect`, `BezierFlattening`, and `SvgArcConverter` (via `EdgeFlattener`), and the
`Canvas` subsystem's `Surface`, `Rgba32`, and `Surface.CompositeOverSpan` (via
`ScanlineRasterizer`; see *Surface Unit Design*, `../canvas/surface.md`, for that method's own
documentation). The gradient-paint overload additionally depends on the `Gradient` public type and
the internal `GradientEvaluator` helper (see *GradientPaint Unit Design*, `gradient-paint.md`).
The tile-paint overload additionally depends on the `TilePaint` public type and the internal
`TilePaintEvaluator` helper (see *TilePaint Unit Design*, `tile-paint.md`). `ClipMask` and the
internal clip-aware `Fill` overloads are additionally depended on by
`DemaConsulting.CanvasNet.Pdf` (an `InternalsVisibleTo` friend assembly) - see
`docs/design/canvas-net-pdf/pdf-document.md`'s *Clipping-path operators* section. No
new runtime NuGet package is introduced.

#### Callers

`PathFiller.Fill`'s public overloads are a public API entry point, invoked externally by
consumers of the CanvasNet package; the internal clip-aware overloads are invoked solely by
`DemaConsulting.CanvasNet.Pdf`'s `PdfDocument`. Both are exercised end to end by this unit's own
tests (`PathFillerTests`, `EdgeFlattenerTests`, `ScanlineRasterizerTests`, `ClipMaskTests`) and by
system-integration tests that build a `Path` via `PathBuilder` and fill it onto a `Surface` (see
`CanvasNetTests.cs`). `PathFiller` has no dependency on any consumer, and no other unit in this
library depends on `PathFiller`.
