using System.Numerics;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Geometry;
using Path = DemaConsulting.CanvasNet.Geometry.Path;

namespace DemaConsulting.CanvasNet.Svg.ModelRenderer;

internal static partial class SvgRenderSupport
{
    // ================================================================================================
    // <pattern> paint-server resolution and application (Phase 3 of the SVG roadmap)
    // ================================================================================================
    //
    // A <pattern> paint is deliberately NOT modeled as a Gradient subtype: Gradient's own
    // constructor is private protected, closing the hierarchy to exactly LinearGradient/
    // RadialGradient (see Drawing/Gradient.cs), because GradientEvaluator/ScanlineRasterizer's own
    // Fill(Surface, Path, Gradient, ...) entry point pattern-matches exhaustively on those two
    // subtypes alone. Extending that closed hierarchy for pattern would also require threading
    // Context/recursion state (id index, fonts, budgets, element depth) into the Drawing
    // namespace, which today has zero dependency on Codecs.Svg concepts. This codebase is also a
    // pure C# rasterizer with no native tiled/bitmap-shader primitive of any kind (confirmed: no
    // SkiaSharp reference anywhere in src/), so there is no existing precedent to reuse for
    // sampling a raster buffer with wrap-around addressing either. A <pattern> paint is therefore
    // implemented as its own, entirely manual, renderer-layer per-pixel tile-sampling loop, confined
    // to this file - analogous to how <clipPath>/<mask> (Phase 2, SvgRenderSupport.ClippingAndMasking.cs)
    // implement their own effects as manual per-pixel Surface operations rather than extending the
    // Drawing namespace.
    //
    // Explicitly out of scope, documented here as a single reference point (each rationale is
    // deliberately narrow so a future contributor can safely lift any one restriction in isolation):
    //
    //   - href-based template inheritance (mirroring the gradient <c>href</c> chain-walk in
    //     SvgRenderSupport.Gradients.cs) resolves only the pattern's own CONTENT (its children to render
    //     into the tile) through the chain - x/y/width/height/patternUnits/patternContentUnits/
    //     patternTransform/viewBox/preserveAspectRatio are always read directly from the
    //     originally-referenced <pattern> element, never inherited through the href chain. This
    //     mirrors BuildGradient's own identically-documented "geometry/unit attributes are never
    //     inherited, only stops/content are" simplification.
    //   - No tile-buffer cache: a rendered tile buffer's own pixel size (and, when
    //     patternContentUnits="objectBoundingBox", its own content mapping) depends on the
    //     REFERENCING shape's own bounding box, so a naive per-pattern-element cache would be
    //     incorrect when the same <pattern> is referenced by differently-sized shapes - every
    //     pattern fill/stroke re-renders its own tile from scratch. Bounded by FilterWorkBudget
    //     regardless (see MaxPatternTileDimension/RenderPatternFill's remarks below), so this
    //     cannot become an unbounded-resource issue, only a documented perf simplification.
    //   - A pattern-reference cycle (a pattern's own content contains a shape whose own fill/stroke
    //     references that same pattern, directly or indirectly) is caught purely by the
    //     pre-existing MaxElementDepth recursion guard in RenderNode, since tile content renders
    //     through the ordinary recursive RenderNode walk with elementDepth + 1 - exactly the
    //     same reliance ApplyMask's own remarks document for a mask-reference cycle. No separate
    //     pattern-specific cycle/depth guard is implemented.
    //   - Tile sampling is nearest-neighbor when the rendered tile buffer is drawn at about one
    //     device pixel per buffer pixel (within 5 percent, the usual device-scale case, which stays
    //     exact); a magnified tile (for example a rotated/skewed or scaled patternTransform) is
    //     sampled bilinearly with wrap-around, and a minified tile is first area-averaged to its
    //     device size by the shared SurfaceResampler engine so thin features are not dropped.

    /// <summary>
    ///     The maximum pixel-space dimension (either axis) a single rendered pattern tile buffer
    ///     may have, before <c>RenderPatternFill</c> tolerantly falls back to painting
    ///     nothing rather than allocating an oversized buffer.
    /// </summary>
    /// <remarks>
    ///     Set identically to <see cref="Surface.MaxDimension"/> - the same ceiling
    ///     <see cref="ConvertLocalRegionToPixelBounds"/> already enforces for every filter/mask
    ///     region pixel-size computation - reused here (rather than invented as an independent
    ///     value) because a pattern tile buffer is the exact same kind of resource (a
    ///     width-by-height pixel <see cref="Surface"/> allocation) those computations already
    ///     bound. This named constant exists purely for this file's own documentation and test
    ///     traceability: the ceiling is actually enforced by <see cref="ComputeTilePixelSize"/>'s
    ///     own reuse of <see cref="ConvertLocalRegionToPixelBounds"/>, which already returns
    ///     <see langword="null"/> once either axis would exceed <see cref="Surface.MaxDimension"/>.
    /// </remarks>
    private const int MaxPatternTileDimension = Surface.MaxDimension;

    /// <summary>
    ///     Computes one pattern tile's own rendered-buffer pixel size - the AABB, under the
    ///     composed grid transform, of the tile rectangle <c>(x, y, width, height)</c> - reusing
    ///     <see cref="ConvertLocalRegionToPixelBounds"/>'s shared finiteness/
    ///     <see cref="Surface.MaxDimension"/> validation (see <see cref="MaxPatternTileDimension"/>).
    /// </summary>
    /// <param name="tileX">The tile rectangle's own <c>x</c>, in grid space (see <c>RenderPatternFill</c>'s remarks).</param>
    /// <param name="tileY">The tile rectangle's own <c>y</c>, in grid space.</param>
    /// <param name="tileWidth">The tile rectangle's own <c>width</c>, in grid space. Must already be validated finite and positive.</param>
    /// <param name="tileHeight">The tile rectangle's own <c>height</c>, in grid space. Must already be validated finite and positive.</param>
    /// <param name="gridTransform">The composed <c>patternTransform * bboxMap * elementTransform</c> grid-space-to-pixel-space transform.</param>
    /// <returns>
    ///     The tile buffer's own <c>(Width, Height)</c> pixel size, or <see langword="null"/> if it
    ///     resolves to a non-finite, non-positive, or <see cref="Surface.MaxDimension"/>-exceeding
    ///     size on either axis.
    /// </returns>
    /// <remarks>
    ///     Under a rotated/skewed <paramref name="gridTransform"/>, this AABB is a conservative
    ///     over-approximation of the tile's own true on-screen parallelogram footprint - a
    ///     deliberate simplification (a slightly larger, but never smaller, tile buffer than
    ///     strictly necessary) rather than inventing new oriented-bounding-box sizing logic solely
    ///     for this one call site.
    /// </remarks>
    internal static (int Width, int Height)? ComputeTilePixelSize(
        float tileX, float tileY, float tileWidth, float tileHeight, Matrix3x2 gridTransform)
    {
        var tileRegion = ConvertLocalRegionToPixelBounds(new Rect(tileX, tileY, tileWidth, tileHeight), gridTransform);
        if (tileRegion == null)
        {
            return null;
        }

        // Defense-in-depth restatement of this method's own remarks: ConvertLocalRegionToPixelBounds
        // already enforces this exact ceiling on both axes internally, so these assertions can
        // never actually fail - they exist purely to keep MaxPatternTileDimension a live,
        // enforced invariant rather than a stray unreferenced constant.
        System.Diagnostics.Debug.Assert(
            tileRegion.Value.Width <= MaxPatternTileDimension, "Tile pixel width must not exceed MaxPatternTileDimension.");
        System.Diagnostics.Debug.Assert(
            tileRegion.Value.Height <= MaxPatternTileDimension, "Tile pixel height must not exceed MaxPatternTileDimension.");

        return (tileRegion.Value.Width, tileRegion.Value.Height);
    }

    /// <summary>
    ///     Computes the content transform of a pattern tile from plain values: the core used by
    ///     the model renderer.
    /// </summary>
    /// <param name="viewBox">The pattern's <c>viewBox</c>, or <see langword="null"/>.</param>
    /// <param name="preserveAspectRatio">The pattern's <c>preserveAspectRatio</c>; read only with a <paramref name="viewBox"/>.</param>
    /// <param name="contentUnitsIsObjectBoundingBox">Whether <c>patternContentUnits</c> is <c>objectBoundingBox</c>.</param>
    /// <param name="referenceBounds">The referencing shape's own local-space outline bounds.</param>
    /// <param name="placementTransform">The <c>patternUnits</c>-derived bounding-box map, or the identity.</param>
    /// <param name="tile">The tile rectangle in grid space.</param>
    /// <param name="tilePixelWidth">The tile buffer's pixel width.</param>
    /// <param name="tilePixelHeight">The tile buffer's pixel height.</param>
    /// <param name="state">The referencing shape's state, supplying the fallback content viewport.</param>
    /// <returns>The transform and the content viewport, or <see langword="null"/> when it is degenerate.</returns>
    internal static ContentRenderSetup? TryComputePatternContentTransform(
        (Vector2 Origin, Vector2 Size)? viewBox,
        PreserveAspectRatio preserveAspectRatio,
        bool contentUnitsIsObjectBoundingBox,
        Rect referenceBounds,
        Matrix3x2 placementTransform,
        TileRect tile,
        int tilePixelWidth,
        int tilePixelHeight,
        RenderState state)
    {
        if (viewBox.HasValue)
        {
            var fit = ComputePreserveAspectRatioFit(
                viewBox.Value.Origin, viewBox.Value.Size, tilePixelWidth, tilePixelHeight, preserveAspectRatio);
            return IsFiniteTransform(fit)
                ? new ContentRenderSetup(fit, viewBox.Value.Size.X, viewBox.Value.Size.Y)
                : null;
        }

        // The content has its origin at the tile's own origin (x, y) (SVG 2, Paint Servers 14.3.2), so only the scales of the
        // content units and of the tile units matter here, not where the bounding box or the tile lie
        var placementScale = placementTransform with { M31 = 0f, M32 = 0f };
        if (!Matrix3x2.Invert(placementScale, out var inversePlacementScale))
        {
            return null;
        }

        var contentUnitTransform = contentUnitsIsObjectBoundingBox
            ? ComputeObjectBoundingBoxMap(referenceBounds) with { M31 = 0f, M32 = 0f }
            : Matrix3x2.Identity;

        var tileToBuffer = Matrix3x2.CreateScale(tilePixelWidth / tile.Width, tilePixelHeight / tile.Height);

        var contentRenderTransform = contentUnitTransform * inversePlacementScale * tileToBuffer;
        return IsFiniteTransform(contentRenderTransform)
            ? new ContentRenderSetup(contentRenderTransform, state.ViewportWidth, state.ViewportHeight)
            : null;
    }

    /// <summary>A pattern tile rectangle, in grid space.</summary>
    /// <param name="X">The tile's own <c>x</c>.</param>
    /// <param name="Y">The tile's own <c>y</c>.</param>
    /// <param name="Width">The tile's own <c>width</c>.</param>
    /// <param name="Height">The tile's own <c>height</c>.</param>
    internal readonly record struct TileRect(float X, float Y, float Width, float Height);

    /// <summary>A pattern's resolved content transform and the viewport size the tile content resolves percentages against.</summary>
    /// <param name="Transform">The transform mapping content coordinates into the tile buffer's pixel space.</param>
    /// <param name="ViewportWidth">The content viewport width.</param>
    /// <param name="ViewportHeight">The content viewport height.</param>
    internal readonly record struct ContentRenderSetup(Matrix3x2 Transform, float ViewportWidth, float ViewportHeight);

    /// <summary>
    ///     Samples <paramref name="tileBuffer"/> into a fresh region-sized buffer, one pixel at a
    ///     time: each destination pixel is inverse-mapped through <paramref name="inverseGridTransform"/>
    ///     back into grid space, wrapped (modulo) by the tile's own <see cref="TileRect.Width"/>/
    ///     <see cref="TileRect.Height"/>, rescaled into <paramref name="tileBuffer"/>'s own pixel
    ///     coordinates, and sampled (nearest-neighbor at about 1:1, bilinear when magnified, from an
    ///     area-averaged copy when minified) - then that sample's own alpha is multiplied by
    ///     <paramref name="coverage"/>'s own alpha at the same destination pixel (a fractional,
    ///     antialiased generalization of <see cref="ApplyCoverageClip"/>'s binary coverage-multiply).
    /// </summary>
    /// <param name="tileBuffer">The already fully rendered single-tile content buffer.</param>
    /// <param name="coverage">The region-sized antialiased fill/stroke coverage buffer (see <c>RenderPatternFill</c>); its size is the painted region's own pixel size.</param>
    /// <param name="pixelX">The painted region's own pixel-space X origin.</param>
    /// <param name="pixelY">The painted region's own pixel-space Y origin.</param>
    /// <param name="tile">The tile rectangle (<c>x</c>, <c>y</c>, <c>width</c>, <c>height</c>), in grid space. Width and height are already validated positive.</param>
    /// <param name="inverseGridTransform">The inverse of the composed grid-space-to-pixel-space transform.</param>
    /// <returns>A new region-sized buffer, ready for <see cref="CompositeFilterResultOntoCanvas"/>.</returns>
    internal static Surface SampleTileIntoRegion(
        Surface tileBuffer,
        Surface coverage,
        int pixelX,
        int pixelY,
        TileRect tile,
        Matrix3x2 inverseGridTransform)
    {
        var result = new Surface(coverage.Width, coverage.Height);

        // Classify the device scale of one tile-buffer pixel (see this file's sampling remarks)
        var magnified = false;
        Surface? minified = null;
        if (Matrix3x2.Invert(inverseGridTransform, out var gridToPixel))
        {
            var deviceX = Math.Sqrt(((double)gridToPixel.M11 * gridToPixel.M11) + ((double)gridToPixel.M12 * gridToPixel.M12)) * tile.Width / tileBuffer.Width;
            var deviceY = Math.Sqrt(((double)gridToPixel.M21 * gridToPixel.M21) + ((double)gridToPixel.M22 * gridToPixel.M22)) * tile.Height / tileBuffer.Height;
            if (SurfaceResampler.ClassifyTileScale(deviceX, deviceY, tileBuffer.Width, tileBuffer.Height, out magnified, out var reducedWidth, out var reducedHeight))
            {
                minified = tileBuffer.Resize(reducedWidth, reducedHeight, ResamplingMode.Area);
            }
        }

        var source = minified ?? tileBuffer;
        using (minified)
        {
            FillTileRegion(result, source, coverage, magnified, new Vector2(pixelX, pixelY), tile, inverseGridTransform);
        }

        return result;
    }

    /// <summary>The per-pixel loop of <see cref="SampleTileIntoRegion"/>, sampling <paramref name="tileBuffer"/> into <paramref name="result"/>.</summary>
    private static void FillTileRegion(
        Surface result,
        Surface tileBuffer,
        Surface coverage,
        bool magnified,
        Vector2 pixelOrigin,
        TileRect tile,
        Matrix3x2 inverseGridTransform)
    {
        var pixelWidth = result.Width;
        var pixelHeight = result.Height;
        var tilePixelWidth = tileBuffer.Width;
        var tilePixelHeight = tileBuffer.Height;
        var tileX = tile.X;
        var tileY = tile.Y;
        var tileWidth = tile.Width;
        var tileHeight = tile.Height;
        var pixelX = pixelOrigin.X;
        var pixelY = pixelOrigin.Y;

        for (var row = 0; row < pixelHeight; row++)
        {
            var coverageRow = coverage.GetRowSpan(row);
            var resultRow = result.GetRowSpan(row);

            for (var col = 0; col < pixelWidth; col++)
            {
                var coverageAlpha = coverageRow[col].A;
                if (coverageAlpha == 0)
                {
                    // No fill/stroke coverage at this pixel at all - leave it fully transparent,
                    // exactly like ApplyCoverageClip's identical zero-coverage skip
                    continue;
                }

                // Sample at the destination pixel's own center, matching this codec's existing
                // pixel-center sampling convention elsewhere (for example gradient evaluation)
                var canvasPoint = new Vector2(pixelX + col + 0.5f, pixelY + row + 0.5f);
                var gridPoint = Vector2.Transform(canvasPoint, inverseGridTransform);
                if (!float.IsFinite(gridPoint.X) || !float.IsFinite(gridPoint.Y))
                {
                    continue;
                }

                var wrappedX = WrapCoordinate(gridPoint.X - tileX, tileWidth);
                var wrappedY = WrapCoordinate(gridPoint.Y - tileY, tileHeight);

                // The fraction of the tile a wrapped grid-space coordinate falls at is identical
                // whether measured in grid space or in the tile buffer's own pixel space - both
                // are related by a single uniform translate-then-scale (see
                // TryComputeContentRenderTransform's remarks) - so no further transform is needed
                // beyond this direct fraction rescale
                Rgba32 sample;
                if (magnified)
                {
                    sample = SurfaceResampler.SampleBilinearWrapped(tileBuffer, (double)wrappedX / tileWidth * tilePixelWidth, (double)wrappedY / tileHeight * tilePixelHeight);
                }
                else
                {
                    var bufferX = Math.Clamp((int)(wrappedX / tileWidth * tilePixelWidth), 0, tilePixelWidth - 1);
                    var bufferY = Math.Clamp((int)(wrappedY / tileHeight * tilePixelHeight), 0, tilePixelHeight - 1);
                    sample = tileBuffer.GetRowSpan(bufferY)[bufferX];
                }

                var combinedAlpha = (byte)Math.Clamp(MathF.Round(sample.A * (coverageAlpha / 255f)), 0, 255);
                resultRow[col] = new Rgba32(sample.R, sample.G, sample.B, combinedAlpha);
            }
        }
    }

    /// <summary>
    ///     Wraps <paramref name="value"/> into <c>[0, period)</c>, the modulo-wrap core of
    ///     <see cref="SampleTileIntoRegion"/>'s per-pixel tile-repetition sampling.
    /// </summary>
    /// <param name="value">The value to wrap - can be any finite value, including negative.</param>
    /// <param name="period">The wrap period. Must be finite and strictly positive.</param>
    /// <returns>
    ///     The equivalent value in <c>[0, period)</c>. C#'s <c>%</c> operator keeps the sign of its
    ///     left operand (unlike a true mathematical modulo), so a negative <paramref name="value"/>
    ///     is re-added by <paramref name="period"/> once to land back in range.
    /// </returns>
    private static float WrapCoordinate(float value, float period)
    {
        var wrapped = value % period;
        return wrapped < 0f ? wrapped + period : wrapped;
    }
}
