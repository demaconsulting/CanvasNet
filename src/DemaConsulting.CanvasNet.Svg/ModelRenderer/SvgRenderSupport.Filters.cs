using System.Globalization;
using System.Numerics;
using System.Xml;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.CanvasNet.Geometry;
using Path = DemaConsulting.CanvasNet.Geometry.Path;

namespace DemaConsulting.CanvasNet.Svg.ModelRenderer;

internal static partial class SvgRenderSupport
{
    // ================================================================================================
    // Filter rendering
    // ================================================================================================

    /// <summary>
    ///     Identifies the four <c>feComposite</c> Porter-Duff operators (other than the default
    ///     <c>over</c>, which reuses <see cref="Surface.CompositeOver(Surface)"/> directly) that
    ///     require the dedicated per-pixel blend helper <see cref="CompositeFeOperator"/>.
    /// </summary>
    private enum FeCompositeOperator
    {
        /// <summary>Keeps the foreground only where the background has coverage.</summary>
        In,

        /// <summary>Keeps the foreground only where the background has no coverage.</summary>
        Out,

        /// <summary>Keeps the foreground over the background, but only where the background has coverage.</summary>
        Atop,

        /// <summary>Keeps each input only where the other does not have coverage.</summary>
        Xor
    }

    /// <summary>
    ///     Converts an already-computed local-space region into an integer pixel-space bounding
    ///     box, rounded outward - the shared pixel-space conversion/validation core factored out
    ///     of <c>ComputeFilterRegionPixelBounds</c> so
    ///     <c>ComputeMaskRegionPixelBounds</c> and a plain <c>clip-path</c>-only application
    ///     (which has no region-box concept of its own, and so passes its raw painted bounds
    ///     directly) can reuse the exact same finiteness/<see cref="MaxCoordinateMagnitude"/>/
    ///     <see cref="Surface.MaxDimension"/> checks without duplicating them.
    /// </summary>
    /// <param name="localRegion">The already-computed local-space region.</param>
    /// <param name="transform">The accumulated transform from local space into pixel space.</param>
    /// <returns>
    ///     The pixel-space region as <c>(X, Y, Width, Height)</c>, or <see langword="null"/> if
    ///     <paramref name="localRegion"/>'s pixel-space transform is non-finite, non-positive, or
    ///     exceeds <see cref="MaxCoordinateMagnitude"/>, or its rounded pixel size exceeds
    ///     <see cref="Surface.MaxDimension"/> on either axis.
    /// </returns>
    internal static (int X, int Y, int Width, int Height)? ConvertLocalRegionToPixelBounds(Rect localRegion, Matrix3x2 transform)
    {
        var pixelRegion = localRegion.Transform(transform);
        if (!float.IsFinite(pixelRegion.X) || !float.IsFinite(pixelRegion.Y) ||
            !float.IsFinite(pixelRegion.Width) || !float.IsFinite(pixelRegion.Height) ||
            pixelRegion.Width <= 0f || pixelRegion.Height <= 0f ||
            MathF.Abs(pixelRegion.X) > MaxCoordinateMagnitude || MathF.Abs(pixelRegion.Y) > MaxCoordinateMagnitude ||
            pixelRegion.Width > MaxCoordinateMagnitude || pixelRegion.Height > MaxCoordinateMagnitude)
        {
            return null;
        }

        var minX = (int)MathF.Floor(pixelRegion.X);
        var minY = (int)MathF.Floor(pixelRegion.Y);
        var maxX = (int)MathF.Ceiling(pixelRegion.X + pixelRegion.Width);
        var maxY = (int)MathF.Ceiling(pixelRegion.Y + pixelRegion.Height);

        var width = maxX - minX;
        var height = maxY - minY;
        if (width <= 0 || height <= 0 || width > Surface.MaxDimension || height > Surface.MaxDimension)
        {
            return null;
        }

        return (minX, minY, width, height);
    }

    /// <summary>
    ///     Inflates <paramref name="bounds"/> by half of an effective <c>stroke-width</c> on every side when a stroke is
    ///     painted: the plain-value core used by the model renderer.
    /// </summary>
    /// <param name="bounds">The local-space fill/centerline bounds to inflate.</param>
    /// <param name="hasStroke">Whether the <c>stroke</c> is anything other than <c>none</c>.</param>
    /// <param name="strokeWidth">The local <c>stroke-width</c>.</param>
    /// <returns>
    ///     <paramref name="bounds"/> unchanged when it is empty, there is no stroke, or the width is not finite and positive;
    ///     otherwise <paramref name="bounds"/> inflated by half the width on each side.
    /// </returns>
    internal static Rect ExpandBoundsForStrokeValues(Rect bounds, bool hasStroke, float strokeWidth)
    {
        if (bounds.IsEmpty || !hasStroke)
        {
            return bounds;
        }

        if (!float.IsFinite(strokeWidth) || strokeWidth <= 0f)
        {
            return bounds;
        }

        var halfStrokeWidth = strokeWidth / 2f;
        return new Rect(
            bounds.X - halfStrokeWidth,
            bounds.Y - halfStrokeWidth,
            bounds.Width + (2f * halfStrokeWidth),
            bounds.Height + (2f * halfStrokeWidth));
    }

    /// <summary>
    ///     Determines whether evaluating <paramref name="primitiveCount"/> <c>fe*</c> primitives
    ///     against a <paramref name="width"/>x<paramref name="height"/> filter region stays within
    ///     this class's two filter work bounds (see <see cref="MaxFilterPrimitivesPerFilter"/>/
    ///     <see cref="MaxFilterPrimitiveWorkUnits"/>) - checked once, upfront, before any primitive
    ///     is actually evaluated (a cheap child-element count plus one multiply/compare), so a
    ///     pathological chain is rejected near-instantly rather than after partially evaluating it.
    /// </summary>
    /// <param name="primitiveCount">
    ///     The <c>filter</c> element's own primitive-equivalent work-unit count - see
    ///     <c>CountFilterPrimitiveWorkUnits</c>.
    /// </param>
    /// <param name="width">The filter region's pixel width.</param>
    /// <param name="height">The filter region's pixel height.</param>
    /// <returns><see langword="true"/> if the chain may be evaluated; otherwise <see langword="false"/>.</returns>
    internal static bool IsFilterPrimitiveWorkWithinBudget(int primitiveCount, int width, int height) =>
        primitiveCount <= MaxFilterPrimitivesPerFilter &&
        (long)primitiveCount * width * height <= MaxFilterPrimitiveWorkUnits;

    /// <summary>
    ///     Computes the total <see cref="FilterWorkBudget"/> charge for one effects-pipeline
    ///     application (a single shape in <c>RenderShapeEffectsPipeline</c>, or a whole
    ///     group in <c>RenderGroupWithEffects</c>), shared by both so the two call sites
    ///     cannot drift apart. A region-area-sized offscreen <see cref="Surface"/> is allocated for
    ///     every one of the (up to three) effects that actually applies to this element - the
    ///     pipeline's own opaque "content"/<c>SourceGraphic</c> buffer always, plus
    ///     <c>ApplyClipPath</c>'s own <c>coverage</c> buffer when a <c>clip-path</c>
    ///     applies, plus <c>ApplyMask</c>'s own <c>maskSource</c> buffer when a
    ///     <c>mask</c> applies - so charging for only one of these (the pre-Phase-2 formula, which
    ///     predates clip-path/mask ever being combined with each other or with a filter) let a
    ///     combined clip+mask, or clip/mask+filter, element allocate up to 3x the memory actually
    ///     charged against the shared cumulative budget. The filter's own primitive-count
    ///     multiplier applies only to the "content" buffer's own portion of the charge (mirroring
    ///     <see cref="IsFilterPrimitiveWorkWithinBudget"/>'s identical per-filter formula) - the
    ///     additional clip-path/mask buffers are always a flat one region-area unit each,
    ///     regardless of whether a filter is also present, since neither buffer's own cost scales
    ///     with the filter's primitive count.
    /// </summary>
    /// <param name="filterApplies">
    ///     Whether a <c>filter</c> survives its own per-filter <see cref="IsFilterPrimitiveWorkWithinBudget"/>
    ///     guard and will therefore be evaluated against the "content" buffer.
    /// </param>
    /// <param name="primitiveCount">
    ///     The filter's own primitive-equivalent work-unit count from
    ///     <c>CountFilterPrimitiveWorkUnits</c>; ignored when <paramref name="filterApplies"/>
    ///     is <see langword="false"/>.
    /// </param>
    /// <param name="sourceAlphaUsed">
    ///     Whether any primitive references <c>SourceAlpha</c>, which allocates one more shared
    ///     region-area-sized buffer; ignored when <paramref name="filterApplies"/> is <see langword="false"/>.
    /// </param>
    /// <param name="clipPathApplies">
    ///     Whether a <c>clip-path</c> element is present and will therefore cause
    ///     <c>ApplyClipPath</c> to allocate its own additional region-area-sized <c>coverage</c>
    ///     buffer.
    /// </param>
    /// <param name="maskApplies">
    ///     Whether a <c>mask</c> element is present and will therefore cause <c>ApplyMask</c>
    ///     to allocate its own additional region-area-sized <c>maskSource</c> buffer.
    /// </param>
    /// <param name="pixelWidth">The effects region's pixel width.</param>
    /// <param name="pixelHeight">The effects region's pixel height.</param>
    /// <returns>
    ///     The total work-unit charge to pass to <see cref="FilterWorkBudget.TryCharge"/>, covering
    ///     every offscreen buffer this application will actually allocate.
    /// </returns>
    internal static long ComputeEffectsPipelineWorkUnits(
        bool filterApplies,
        int primitiveCount,
        bool sourceAlphaUsed,
        bool clipPathApplies,
        bool maskApplies,
        int pixelWidth,
        int pixelHeight)
    {
        var regionArea = (long)pixelWidth * pixelHeight;

        // The "content"/SourceGraphic buffer's own portion - scaled by the filter's own primitive
        // count when a filter applies, exactly as this codec charged before Phase 2 introduced
        // combinable clip-path/mask
        // The content buffer itself is one further region-area unit on top of the primitive units
        // (primitive outputs and subregion clip copies), plus one for the lazily built SourceAlpha
        // buffer when a primitive references it. These fixed units are deliberately NOT part of
        // primitiveCount, so they never count toward MaxFilterPrimitivesPerFilter.
        var contentSurfaces = filterApplies ? (long)primitiveCount + 1 : 1;
        if (filterApplies && sourceAlphaUsed)
        {
            contentSurfaces++;
        }

        var contentWorkUnits = contentSurfaces * regionArea;

        // One additional flat region-area unit for each of clip-path/mask's own separate
        // offscreen buffer, since neither buffer's cost scales with the filter's primitive count
        var additionalBufferCount = (clipPathApplies ? 1 : 0) + (maskApplies ? 1 : 0);

        return contentWorkUnits + (regionArea * additionalBufferCount);
    }

    /// <summary>
    ///     Records a filter-primitive output rectangle in filter-buffer-local pixel coordinates.
    /// </summary>
    /// <param name="X">The local X origin.</param>
    /// <param name="Y">The local Y origin.</param>
    /// <param name="Width">The local width.</param>
    /// <param name="Height">The local height.</param>
    internal readonly record struct PixelRect(int X, int Y, int Width, int Height)
    {
        /// <summary>Gets a value indicating whether this rectangle has no positive area.</summary>
        public bool IsEmpty => Width <= 0 || Height <= 0;
    }

    /// <summary>
    ///     Converts a float-valued channel back into a clamped byte using this codec's standard
    ///     round-half-away-from-zero convention.
    /// </summary>
    /// <param name="value">The channel value to convert.</param>
    /// <returns>The clamped byte result.</returns>
    private static byte ToByte(float value) =>
        (byte)Math.Clamp(MathF.Round(value, MidpointRounding.AwayFromZero), 0f, 255f);

    /// <summary>
    ///     Resolves a primitive's declared <c>x</c>/<c>y</c>/<c>width</c>/<c>height</c> into its subregion in
    ///     filter-buffer-local pixel coordinates, clamped to the filter region.
    /// </summary>
    /// <param name="chain">The mutable evaluation state of the enclosing filter.</param>
    /// <param name="defaultSubregion">The primitive's default subregion (see <c>ResolveDefaultPrimitiveSubregion</c>).</param>
    /// <param name="read">
    ///     Reads the declared <c>x</c>, <c>y</c>, <c>width</c>, or <c>height</c> in primitive units, given the attribute
    ///     name and the value to use when it is absent or unusable.
    /// </param>
    /// <returns>The clamped, filter-buffer-local primitive rectangle.</returns>
    /// <remarks>
    ///     The values are in the filter's <c>primitiveUnits</c> (Filter Effects 1): user lengths under the default
    ///     <c>userSpaceOnUse</c> (a percentage of the current viewport, units converted), fractions or
    ///     percentages of the object bounding box under <c>objectBoundingBox</c>. An omitted or unparseable
    ///     attribute takes that value of the default subregion, mapped back into primitive units. The rectangle
    ///     is mapped through <see cref="FilterChain.PrimitiveToPixel"/> and its pixel bounds are taken, rounded
    ///     outward (a value within 1e-3 of a whole pixel snaps to it, so the round trip of a default edge does
    ///     not grow the rectangle); under a rotation this is the bounding box, as the filter region itself is.
    ///     A zero or negative width or height gives an empty subregion: the primitive's result is transparent.
    /// </remarks>
    internal static PixelRect ResolvePrimitiveSubregionPixelBounds(
        FilterChain chain,
        PixelRect defaultSubregion,
        Func<string, float, float> read)
    {
        var primitiveToBuffer = chain.PrimitiveToPixel * Matrix3x2.CreateTranslation(-chain.RegionPixelX, -chain.RegionPixelY);
        if (!Matrix3x2.Invert(primitiveToBuffer, out var bufferToPrimitive))
        {
            return defaultSubregion;
        }

        var defaultOrigin = Vector2.Transform(new Vector2(defaultSubregion.X, defaultSubregion.Y), bufferToPrimitive);
        var fallback = defaultSubregion.IsEmpty
            ? new Rect(defaultOrigin.X, defaultOrigin.Y, 0f, 0f)
            : new Rect(defaultSubregion.X, defaultSubregion.Y, defaultSubregion.Width, defaultSubregion.Height).Transform(bufferToPrimitive);
        var x = read("x", fallback.X);
        var y = read("y", fallback.Y);
        var width = read("width", fallback.Width);
        var height = read("height", fallback.Height);
        if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(width) || !float.IsFinite(height) ||
            width <= 0f || height <= 0f)
        {
            return new PixelRect(0, 0, 0, 0);
        }

        const float Snap = 1e-3f;
        var pixel = new Rect(x, y, width, height).Transform(primitiveToBuffer);
        if (!float.IsFinite(pixel.X) || !float.IsFinite(pixel.Y) || !float.IsFinite(pixel.Right) || !float.IsFinite(pixel.Bottom))
        {
            return new PixelRect(0, 0, 0, 0);
        }

        var regionWidth = chain.FullRegion.Width;
        var regionHeight = chain.FullRegion.Height;
        var minX = (int)Math.Clamp(MathF.Floor(pixel.X + Snap), 0f, regionWidth);
        var minY = (int)Math.Clamp(MathF.Floor(pixel.Y + Snap), 0f, regionHeight);
        var maxX = (int)Math.Clamp(MathF.Ceiling(pixel.Right - Snap), 0f, regionWidth);
        var maxY = (int)Math.Clamp(MathF.Ceiling(pixel.Bottom - Snap), 0f, regionHeight);

        return new PixelRect(minX, minY, Math.Max(0, maxX - minX), Math.Max(0, maxY - minY));
    }

    /// <summary>
    ///     Clears, in place, every pixel of <paramref name="output"/> outside <paramref name="subregion"/>: the
    ///     subregion clip of a primitive's own new output buffer, which needs no copy.
    /// </summary>
    /// <param name="output">The primitive's own new output buffer.</param>
    /// <param name="subregion">The primitive's resolved, filter-buffer-local subregion.</param>
    internal static void ClearOutsideSubregion(Surface output, PixelRect subregion)
    {
        var right = subregion.IsEmpty ? 0 : subregion.X + subregion.Width;
        for (var row = 0; row < output.Height; row++)
        {
            var span = output.GetRowSpan(row);
            if (subregion.IsEmpty || row < subregion.Y || row >= subregion.Y + subregion.Height)
            {
                span.Clear();
                continue;
            }

            span[..subregion.X].Clear();
            span[right..].Clear();
        }
    }

    /// <summary>
    ///     Clips one primitive output to <paramref name="subregion"/>, clearing every pixel
    ///     outside that rectangle.
    /// </summary>
    /// <param name="source">The already-evaluated primitive output.</param>
    /// <param name="subregion">The primitive's resolved, filter-buffer-local subregion.</param>
    /// <returns>A new, clipped surface.</returns>
    internal static Surface ClipPrimitiveOutputToSubregion(Surface source, PixelRect subregion)
    {
        var clipped = new Surface(source.Width, source.Height);
        if (subregion.IsEmpty)
        {
            return clipped;
        }

        for (var row = 0; row < subregion.Height; row++)
        {
            var sourceRow = source.GetRowSpan(subregion.Y + row).Slice(subregion.X, subregion.Width);
            var destinationRow = clipped.GetRowSpan(subregion.Y + row).Slice(subregion.X, subregion.Width);
            sourceRow.CopyTo(destinationRow);
        }

        return clipped;
    }

    /// <summary>
    ///     Computes the union of two primitive subregions.
    /// </summary>
    /// <param name="first">The first subregion.</param>
    /// <param name="second">The second subregion.</param>
    /// <returns>The bounding union, or the non-empty operand when only one has area.</returns>
    internal static PixelRect UnionPrimitiveSubregions(PixelRect first, PixelRect second)
    {
        if (first.IsEmpty)
        {
            return second;
        }

        if (second.IsEmpty)
        {
            return first;
        }

        var minX = Math.Min(first.X, second.X);
        var minY = Math.Min(first.Y, second.Y);
        var maxX = Math.Max(first.X + first.Width, second.X + second.Width);
        var maxY = Math.Max(first.Y + first.Height, second.Y + second.Height);
        return new PixelRect(minX, minY, maxX - minX, maxY - minY);
    }

    /// <summary>
    ///     Finishes one primitive: charges the surfaces it allocated, clips its output to its subregion, records its
    ///     named result, and makes it the chain's previous result. The plain-value core used by the model renderer.
    /// </summary>
    /// <param name="chain">The mutable evaluation state of the enclosing filter.</param>
    /// <param name="input">The primitive's resolved input.</param>
    /// <param name="output">The primitive's raw output; the input itself for a pass-through.</param>
    /// <param name="primitiveHasSubregion">Whether the primitive declares an explicit subregion.</param>
    /// <param name="primitiveSubregion">The primitive's subregion in filter-buffer pixels.</param>
    /// <param name="resultName">The primitive's <c>result</c> name, or <see langword="null"/>.</param>
    internal static void FinishPrimitive(
        FilterChain chain,
        Surface input,
        Surface output,
        bool primitiveHasSubregion,
        PixelRect primitiveSubregion,
        string? resultName)
    {
        var sourceGraphic = chain.SourceGraphic;

        // Every primitive that produces a new buffer allocates one region-sized surface;
        // a pass-through (the unrecognized-primitive default) allocates nothing.
        var isNewBuffer = !ReferenceEquals(output, input);
        if (isNewBuffer)
        {
            chain.Budget.RecordSurfaceAllocated(sourceGraphic.Width, sourceGraphic.Height);
        }

        if (primitiveHasSubregion)
        {
            chain.Budget.RecordSurfaceAllocated(sourceGraphic.Width, sourceGraphic.Height);
            output = ClipPrimitiveOutputToSubregion(output, primitiveSubregion);
        }
        else if (isNewBuffer && primitiveSubregion != chain.FullRegion)
        {
            ClearOutsideSubregion(output, primitiveSubregion);
        }

        if (!string.IsNullOrEmpty(resultName))
        {
            chain.Results[resultName] = output;
            chain.ResultSubregions[resultName] = primitiveSubregion;
        }

        chain.PreviousResult = output;
        chain.PreviousSubregion = primitiveSubregion;
    }

    /// <summary>
    ///     Mutable evaluation state of one filter chain: the source graphic, the referencing
    ///     element's geometry and render environment, the named results produced so far, and the
    ///     lazily built <c>SourceAlpha</c> input.
    /// </summary>
    internal class FilterChain
    {
        private Surface? _sourceAlpha;

        /// <summary>
        ///     Initializes a new instance of the <see cref="FilterChain"/> class.
        /// </summary>
        /// <param name="primitiveUnitsObjectBoundingBox">Whether the filter's <c>primitiveUnits</c> is <c>objectBoundingBox</c>.</param>
        /// <param name="content">The already-rendered <c>SourceGraphic</c> buffer, sized to the filter region.</param>
        /// <param name="referenceBounds">The referencing element's local-space object bounding box.</param>
        /// <param name="pixelX">The filter region's absolute pixel-space X origin.</param>
        /// <param name="pixelY">The filter region's absolute pixel-space Y origin.</param>
        /// <param name="transform">The referencing element's own accumulated transform into pixel space.</param>
        /// <param name="state">The referencing element's own cascaded render state.</param>
        /// <param name="budget">The shared cumulative filter work budget.</param>
        /// <remarks>
        ///     Under <c>primitiveUnits="objectBoundingBox"</c> the primitive lengths and subregions are fractions of
        ///     the referencing element's object bounding box (<c>EffectsTarget.ReferenceBounds</c>), so
        ///     <see cref="PrimitiveToPixel"/> prepends the bounding-box map to <see cref="Transform"/> and the two axes
        ///     scale separately (<see cref="ScaleX"/>, <see cref="ScaleY"/>). Under the default
        ///     <c>userSpaceOnUse</c> the primitive space is user space, and both axes keep the uniform
        ///     <see cref="Scale"/> as before.
        /// </remarks>
        public FilterChain(
            bool primitiveUnitsObjectBoundingBox,
            Surface content,
            Rect referenceBounds,
            int pixelX,
            int pixelY,
            Matrix3x2 transform,
            RenderState state,
            FilterWorkBudget budget)
        {
            SourceGraphic = content;
            Transform = transform;
            RegionPixelX = pixelX;
            RegionPixelY = pixelY;
            State = state;
            Budget = budget;
            Scale = EstimateUniformScale(transform);
            PrimitiveUnitsObjectBoundingBox = primitiveUnitsObjectBoundingBox;
            if (PrimitiveUnitsObjectBoundingBox)
            {
                PrimitiveToPixel = ComputeObjectBoundingBoxMap(referenceBounds) * transform;
                ScaleX = new Vector2(PrimitiveToPixel.M11, PrimitiveToPixel.M12).Length();
                ScaleY = new Vector2(PrimitiveToPixel.M21, PrimitiveToPixel.M22).Length();
                LengthScale = MathF.Sqrt(((ScaleX * ScaleX) + (ScaleY * ScaleY)) / 2f);
            }
            else
            {
                PrimitiveToPixel = transform;
                ScaleX = Scale;
                ScaleY = Scale;
                LengthScale = Scale;
            }

            FullRegion = new PixelRect(0, 0, content.Width, content.Height);
            PreviousSubregion = FullRegion;
        }

        /// <summary>Gets the already-rendered <c>SourceGraphic</c> buffer, sized to the filter region.</summary>
        public Surface SourceGraphic { get; }

        /// <summary>Gets the referencing element's own accumulated transform.</summary>
        public Matrix3x2 Transform { get; }

        /// <summary>Gets a value indicating whether the filter's <c>primitiveUnits</c> is <c>objectBoundingBox</c>.</summary>
        public bool PrimitiveUnitsObjectBoundingBox { get; }

        /// <summary>Gets the transform from primitive units (user space, or the bounding-box unit square) into pixel space.</summary>
        public Matrix3x2 PrimitiveToPixel { get; }

        /// <summary>Gets the pixel length of one horizontal primitive unit.</summary>
        public float ScaleX { get; }

        /// <summary>Gets the pixel length of one vertical primitive unit.</summary>
        public float ScaleY { get; }

        /// <summary>
        ///     Gets the pixel length of one primitive unit that has no axis (a light's <c>z</c>): the uniform scale, or
        ///     under <c>objectBoundingBox</c> the normalized diagonal <c>sqrt((ScaleX^2 + ScaleY^2) / 2)</c>.
        /// </summary>
        public float LengthScale { get; }

        /// <summary>Gets the filter region's absolute pixel-space X origin.</summary>
        public int RegionPixelX { get; }

        /// <summary>Gets the filter region's absolute pixel-space Y origin.</summary>
        public int RegionPixelY { get; }

        /// <summary>Gets the referencing element's own cascaded render state.</summary>
        public RenderState State { get; }

        /// <summary>Gets the shared cumulative filter work budget.</summary>
        public FilterWorkBudget Budget { get; }

        /// <summary>
        ///     Gets the uniform scale estimate of <see cref="Transform"/>: the pixel length of one user unit, used for
        ///     the values that stay in user space (<c>surfaceScale</c>, <c>baseFrequency</c>) and, under
        ///     <c>userSpaceOnUse</c>, for every primitive length.
        /// </summary>
        public float Scale { get; }

        /// <summary>Gets the full-region subregion.</summary>
        public PixelRect FullRegion { get; }

        /// <summary>Gets the named primitive results produced so far.</summary>
        public Dictionary<string, Surface> Results { get; } = [with(StringComparer.Ordinal)];

        /// <summary>Gets the subregions of the named primitive results.</summary>
        public Dictionary<string, PixelRect> ResultSubregions { get; } = [with(StringComparer.Ordinal)];

        /// <summary>Gets or sets the immediately preceding primitive's output, if any.</summary>
        public Surface? PreviousResult { get; set; }

        /// <summary>Gets or sets the immediately preceding primitive's output subregion.</summary>
        public PixelRect PreviousSubregion { get; set; }

        /// <summary>
        ///     Resolves an <c>in</c>/<c>in2</c> name using the fixed precedence: the preceding
        ///     primitive (blank name), <c>SourceGraphic</c>, <c>SourceAlpha</c>, an earlier named
        ///     <c>result</c>, and finally tolerant fallback to <c>SourceGraphic</c>.
        /// </summary>
        /// <param name="name">The input name, possibly <see langword="null"/>/empty.</param>
        /// <param name="subregion">The resolved input's subregion.</param>
        /// <returns>The resolved input buffer.</returns>
        public Surface ResolveInput(string? name, out PixelRect subregion)
        {
            subregion = SubregionOf(name);
            if (string.IsNullOrEmpty(name))
            {
                return PreviousResult ?? SourceGraphic;
            }

            if (string.Equals(name, "SourceGraphic", StringComparison.Ordinal))
            {
                return SourceGraphic;
            }

            if (string.Equals(name, "SourceAlpha", StringComparison.Ordinal))
            {
                return _sourceAlpha ??= BuildTrackedSourceAlpha();
            }

            return Results.TryGetValue(name, out var namedResult) ? namedResult : SourceGraphic;
        }

        /// <summary>
        ///     Gets the subregion of the input an <c>in</c>/<c>in2</c> name resolves to, without resolving the input
        ///     itself: the preceding primitive's subregion (blank name), the full filter region for a standard input
        ///     (<c>SourceGraphic</c>, <c>SourceAlpha</c>) or an unknown name, else the named result's subregion.
        /// </summary>
        /// <param name="name">The input name, possibly <see langword="null"/>/empty.</param>
        /// <returns>The subregion, in filter-buffer-local pixels.</returns>
        public PixelRect SubregionOf(string? name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return PreviousResult == null ? FullRegion : PreviousSubregion;
            }

            return ResultSubregions.TryGetValue(name, out var namedSubregion) &&
                   !string.Equals(name, "SourceGraphic", StringComparison.Ordinal) &&
                   !string.Equals(name, "SourceAlpha", StringComparison.Ordinal)
                ? namedSubregion
                : FullRegion;
        }

        private Surface BuildTrackedSourceAlpha()
        {
            Budget.RecordSurfaceAllocated(SourceGraphic.Width, SourceGraphic.Height);
            return BuildSourceAlpha(SourceGraphic);
        }
    }
    /// <summary>Builds a same-size copy of <paramref name="source"/> with every pixel's color forced to black, alpha unchanged.</summary>
    /// <param name="source">The buffer to derive the alpha-only copy from.</param>
    /// <returns>The lazily-built <c>SourceAlpha</c> implicit filter input.</returns>
    internal static Surface BuildSourceAlpha(Surface source)
    {
        var output = new Surface(source.Width, source.Height);
        for (var y = 0; y < source.Height; y++)
        {
            var sourceRow = source.GetRowSpan(y);
            var outputRow = output.GetRowSpan(y);
            for (var x = 0; x < source.Width; x++)
            {
                outputRow[x] = new Rgba32(0, 0, 0, sourceRow[x].A);
            }
        }

        return output;
    }

    /// <summary>Fills a new buffer with one color, the plain-value core of <c>feFlood</c>.</summary>
    /// <param name="color">The flood color.</param>
    /// <param name="opacity">The flood opacity; it is clamped to 0 to 1.</param>
    /// <param name="width">The buffer width.</param>
    /// <param name="height">The buffer height.</param>
    /// <returns>The new buffer.</returns>
    internal static Surface ApplyFeFloodValues(Rgba32 color, float opacity, int width, int height)
    {
        opacity = Math.Clamp(opacity, 0f, 1f);

        var surface = new Surface(width, height);
        surface.Clear(ApplyAlpha(color, opacity));
        return surface;
    }

    /// <summary>Blurs a buffer with the box-blur approximation, the plain-value core of <c>feGaussianBlur</c>.</summary>
    /// <param name="rawX">The horizontal standard deviation in primitive units.</param>
    /// <param name="rawY">The vertical standard deviation in primitive units.</param>
    /// <param name="input">The input buffer.</param>
    /// <param name="scaleX">The pixel length of one horizontal primitive unit.</param>
    /// <param name="scaleY">The pixel length of one vertical primitive unit.</param>
    /// <returns>The blurred copy.</returns>
    internal static Surface ApplyFeGaussianBlurValues(float rawX, float rawY, Surface input, float scaleX, float scaleY)
    {
        var radiusX = ComputeBoxBlurRadius(rawX * scaleX);
        var radiusY = ComputeBoxBlurRadius(rawY * scaleY);

        var working = input.Crop(0, 0, input.Width, input.Height);
        if (radiusX <= 0 && radiusY <= 0)
        {
            return working;
        }

        working.PremultiplyAlpha();
        for (var pass = 0; pass < 3; pass++)
        {
            if (radiusX > 0)
            {
                BoxBlurHorizontal(working, radiusX);
            }

            if (radiusY > 0)
            {
                BoxBlurVertical(working, radiusY);
            }
        }

        working.UnpremultiplyAlpha();
        return working;
    }

    /// <summary>
    ///     Converts a pixel-space <c>stdDeviation</c> into the box-blur radius of the three-pass approximation.
    /// </summary>
    /// <param name="stdDeviation">The pixel-space standard deviation.</param>
    /// <returns>The box radius, 0 for a non-finite, zero or negative value.</returns>
    private static int ComputeBoxBlurRadius(float stdDeviation)
    {
        if (!float.IsFinite(stdDeviation))
        {
            stdDeviation = 0f;
        }

        stdDeviation = Math.Clamp(stdDeviation, 0f, MaxFilterBlurStdDeviationPixels);
        return stdDeviation > 0f
            ? (int)MathF.Floor((stdDeviation * 3f * MathF.Sqrt(2f * MathF.PI) / 4f) + 0.5f)
            : 0;
    }

    /// <summary>
    ///     Applies one horizontal box-blur pass, in place, to every row of <paramref name="surface"/>,
    ///     using a running-sum sliding window (cost proportional to width/height, independent of
    ///     <paramref name="radius"/>) with zero-padding beyond the surface's own edges.
    /// </summary>
    /// <param name="surface">The already-premultiplied-alpha buffer to blur in place.</param>
    /// <param name="radius">The box-blur radius (window size is <c>2 * radius + 1</c>).</param>
    private static void BoxBlurHorizontal(Surface surface, int radius)
    {
        var width = surface.Width;
        var windowSize = (2 * radius) + 1;
        var outR = new byte[width];
        var outG = new byte[width];
        var outB = new byte[width];
        var outA = new byte[width];

        for (var y = 0; y < surface.Height; y++)
        {
            var row = surface.GetRowSpan(y);

            long sumR = 0, sumG = 0, sumB = 0, sumA = 0;
            for (var k = 0; k <= radius && k < width; k++)
            {
                var p = row[k];
                sumR += p.R;
                sumG += p.G;
                sumB += p.B;
                sumA += p.A;
            }

            for (var x = 0; x < width; x++)
            {
                outR[x] = (byte)(sumR / windowSize);
                outG[x] = (byte)(sumG / windowSize);
                outB[x] = (byte)(sumB / windowSize);
                outA[x] = (byte)(sumA / windowSize);

                var addIndex = x + radius + 1;
                if (addIndex < width)
                {
                    var p = row[addIndex];
                    sumR += p.R;
                    sumG += p.G;
                    sumB += p.B;
                    sumA += p.A;
                }

                var removeIndex = x - radius;
                if (removeIndex >= 0)
                {
                    var p = row[removeIndex];
                    sumR -= p.R;
                    sumG -= p.G;
                    sumB -= p.B;
                    sumA -= p.A;
                }
            }

            for (var x = 0; x < width; x++)
            {
                row[x] = new Rgba32(outR[x], outG[x], outB[x], outA[x]);
            }
        }
    }

    /// <summary>
    ///     Applies one vertical box-blur pass, in place, to every column of <paramref name="surface"/> -
    ///     the column-wise counterpart of <see cref="BoxBlurHorizontal"/>, using the identical
    ///     running-sum sliding-window/zero-padding algorithm, via the surface's own pixel indexer
    ///     (no column-span accessor exists on <see cref="Surface"/>).
    /// </summary>
    /// <param name="surface">The already-premultiplied-alpha buffer to blur in place.</param>
    /// <param name="radius">The box-blur radius (window size is <c>2 * radius + 1</c>).</param>
    private static void BoxBlurVertical(Surface surface, int radius)
    {
        var height = surface.Height;
        var windowSize = (2 * radius) + 1;
        var outR = new byte[height];
        var outG = new byte[height];
        var outB = new byte[height];
        var outA = new byte[height];

        for (var x = 0; x < surface.Width; x++)
        {
            long sumR = 0, sumG = 0, sumB = 0, sumA = 0;
            for (var k = 0; k <= radius && k < height; k++)
            {
                var p = surface[x, k];
                sumR += p.R;
                sumG += p.G;
                sumB += p.B;
                sumA += p.A;
            }

            for (var y = 0; y < height; y++)
            {
                outR[y] = (byte)(sumR / windowSize);
                outG[y] = (byte)(sumG / windowSize);
                outB[y] = (byte)(sumB / windowSize);
                outA[y] = (byte)(sumA / windowSize);

                var addIndex = y + radius + 1;
                if (addIndex < height)
                {
                    var p = surface[x, addIndex];
                    sumR += p.R;
                    sumG += p.G;
                    sumB += p.B;
                    sumA += p.A;
                }

                var removeIndex = y - radius;
                if (removeIndex >= 0)
                {
                    var p = surface[x, removeIndex];
                    sumR -= p.R;
                    sumG -= p.G;
                    sumB -= p.B;
                    sumA -= p.A;
                }
            }

            for (var y = 0; y < height; y++)
            {
                surface[x, y] = new Rgba32(outR[y], outG[y], outB[y], outA[y]);
            }
        }
    }

    /// <summary>Shifts a buffer by whole pixels, the plain-value core of <c>feOffset</c>.</summary>
    /// <param name="dx">The horizontal offset in primitive units.</param>
    /// <param name="dy">The vertical offset in primitive units.</param>
    /// <param name="input">The input buffer.</param>
    /// <param name="scaleX">The pixel length of one horizontal primitive unit.</param>
    /// <param name="scaleY">The pixel length of one vertical primitive unit.</param>
    /// <returns>The shifted buffer.</returns>
    internal static Surface ApplyFeOffsetValues(float dx, float dy, Surface input, float scaleX, float scaleY)
    {
        var pixelDx = (int)MathF.Round(dx * scaleX, MidpointRounding.AwayFromZero);
        var pixelDy = (int)MathF.Round(dy * scaleY, MidpointRounding.AwayFromZero);

        var width = input.Width;
        var height = input.Height;
        var output = new Surface(width, height);

        for (var destY = 0; destY < height; destY++)
        {
            var sourceY = destY - pixelDy;
            if (sourceY < 0 || sourceY >= height)
            {
                continue;
            }

            var destStart = Math.Max(0, pixelDx);
            var destEnd = Math.Min(width, width + pixelDx);
            if (destEnd <= destStart)
            {
                continue;
            }

            var sourceRow = input.GetRowSpan(sourceY);
            var destRow = output.GetRowSpan(destY);
            var length = destEnd - destStart;
            sourceRow.Slice(destStart - pixelDx, length).CopyTo(destRow.Slice(destStart, length));
        }

        return output;
    }

    /// <summary>Composites two buffers, the plain-value core of <c>feComposite</c>.</summary>
    /// <param name="op">The lower-case operator, or <see langword="null"/>/empty for <c>over</c>.</param>
    /// <param name="k1">The arithmetic <c>k1</c>.</param>
    /// <param name="k2">The arithmetic <c>k2</c>.</param>
    /// <param name="k3">The arithmetic <c>k3</c>.</param>
    /// <param name="k4">The arithmetic <c>k4</c>.</param>
    /// <param name="input">The <c>in</c> buffer.</param>
    /// <param name="input2">The <c>in2</c> buffer.</param>
    /// <returns>A new, independent output buffer.</returns>
    internal static Surface ApplyFeCompositeValues(string? op, float k1, float k2, float k3, float k4, Surface input, Surface input2)
    {
        switch (op)
        {
            case null:
            case "":
            case "over":
                var result = input2.Crop(0, 0, input2.Width, input2.Height);
                result.CompositeOver(input);
                return result;

            case "in":
                return CompositeFeOperator(input, input2, FeCompositeOperator.In);

            case "out":
                return CompositeFeOperator(input, input2, FeCompositeOperator.Out);

            case "atop":
                return CompositeFeOperator(input, input2, FeCompositeOperator.Atop);

            case "xor":
                return CompositeFeOperator(input, input2, FeCompositeOperator.Xor);

            case "arithmetic":
                return ApplyFeCompositeArithmetic(k1, k2, k3, k4, input, input2);

            default:
                // A genuinely unrecognized operator value is a tolerant no-op passthrough of the
                // "in" input, ignoring in2/k1..k4
                return input.Crop(0, 0, input.Width, input.Height);
        }
    }

    /// <summary>
    ///     Evaluates a <c>feComposite operator="arithmetic"</c> primitive:
    ///     <c>result = k1&#215;i1&#215;i2 + k2&#215;i1 + k3&#215;i2 + k4</c>, applied identically to
    ///     each of R/G/B/A, clamped to <c>[0, 1]</c>.
    /// </summary>
    /// <param name="k1">The arithmetic <c>k1</c>.</param>
    /// <param name="k2">The arithmetic <c>k2</c>.</param>
    /// <param name="k3">The arithmetic <c>k3</c>.</param>
    /// <param name="k4">The arithmetic <c>k4</c>.</param>
    /// <param name="input">The already-resolved <c>in</c> input buffer ("i1" above).</param>
    /// <param name="input2">The already-resolved <c>in2</c> input buffer ("i2" above).</param>
    /// <returns>A new, independent output buffer.</returns>
    /// <remarks>
    ///     Unlike <see cref="CompositeFeOperator"/>'s other four operators, the SVG/Filter Effects
    ///     specification defines <c>arithmetic</c> directly on <b>premultiplied</b> channel values
    ///     (including alpha, using the identical formula with <c>i1</c>/<c>i2</c> replaced by each
    ///     input's own alpha) - so each input is converted to premultiplied form inline (mirroring
    ///     <see cref="CompositeFeOperator"/>'s own inline premultiply pattern, not
    ///     <see cref="Surface.PremultiplyAlpha"/>), the formula is evaluated once per channel plus
    ///     once for alpha, every one of the four results is clamped to <c>[0, 1]</c>, and the
    ///     premultiplied color is divided back down by the clamped output alpha (or set to <c>0</c>
    ///     when that alpha is <c>0</c>) to derive the straight color this codec stores.
    /// </remarks>
    private static Surface ApplyFeCompositeArithmetic(float k1, float k2, float k3, float k4, Surface input, Surface input2)
    {
        var width = input.Width;
        var height = input.Height;
        var output = new Surface(width, height);

        for (var y = 0; y < height; y++)
        {
            var row1 = input.GetRowSpan(y);
            var row2 = input2.GetRowSpan(y);
            var outputRow = output.GetRowSpan(y);

            for (var x = 0; x < width; x++)
            {
                var p1 = row1[x];
                var p2 = row2[x];

                var a1 = p1.A / 255f;
                var a2 = p2.A / 255f;

                var outA = Math.Clamp((k1 * a1 * a2) + (k2 * a1) + (k3 * a2) + k4, 0f, 1f);

                byte outR, outG, outB;
                if (outA <= 0f)
                {
                    outR = outG = outB = 0;
                }
                else
                {
                    var pr1 = (p1.R / 255f) * a1;
                    var pg1 = (p1.G / 255f) * a1;
                    var pb1 = (p1.B / 255f) * a1;
                    var pr2 = (p2.R / 255f) * a2;
                    var pg2 = (p2.G / 255f) * a2;
                    var pb2 = (p2.B / 255f) * a2;

                    var outPr = Math.Clamp((k1 * pr1 * pr2) + (k2 * pr1) + (k3 * pr2) + k4, 0f, 1f);
                    var outPg = Math.Clamp((k1 * pg1 * pg2) + (k2 * pg1) + (k3 * pg2) + k4, 0f, 1f);
                    var outPb = Math.Clamp((k1 * pb1 * pb2) + (k2 * pb1) + (k3 * pb2) + k4, 0f, 1f);

                    outR = ToByte((outPr / outA) * 255f);
                    outG = ToByte((outPg / outA) * 255f);
                    outB = ToByte((outPb / outA) * 255f);
                }

                outputRow[x] = new Rgba32(outR, outG, outB, ToByte(outA * 255f));
            }
        }

        return output;
    }

    /// <summary>
    ///     Composites two same-size buffers using one of the four Porter-Duff operators with no
    ///     existing <see cref="Surface"/> equivalent (<c>in</c>/<c>out</c>/<c>atop</c>/<c>xor</c> -
    ///     <c>over</c> instead reuses <see cref="Surface.CompositeOver(Surface)"/> directly). This
    ///     is the one place in this class's filter support genuinely new per-pixel blending math is
    ///     unavoidable, kept small and isolated, working on straight (unassociated) alpha read via
    ///     <see cref="Surface.GetRowSpan"/>.
    /// </summary>
    /// <param name="foreground">The <c>in</c> input buffer ("A" in the Porter-Duff formulas below).</param>
    /// <param name="background">The <c>in2</c> input buffer ("B" in the Porter-Duff formulas below).</param>
    /// <param name="op">Which of the four operators to apply.</param>
    /// <returns>A new, independent output buffer, the same size as both inputs.</returns>
    /// <remarks>
    ///     For each pixel, using premultiplied per-channel products
    ///     (<c>Ca * Aa</c>/<c>Cb * Ab</c>) and per-operator weights <c>(Fa, Fb)</c> -
    ///     <c>in</c>: <c>(Ab, 0)</c>; <c>out</c>: <c>(1 - Ab, 0)</c>; <c>atop</c>: <c>(Ab, 1 - Aa)</c>;
    ///     <c>xor</c>: <c>(1 - Ab, 1 - Aa)</c> - the standard Porter-Duff formulas apply:
    ///     <c>outAlpha = Fa * Aa + Fb * Ab</c>, and each output channel is
    ///     <c>(Fa * Ca * Aa + Fb * Cb * Ab) / outAlpha</c> (or <c>0</c> if <c>outAlpha</c> is zero).
    /// </remarks>
    private static Surface CompositeFeOperator(Surface foreground, Surface background, FeCompositeOperator op)
    {
        var width = foreground.Width;
        var height = foreground.Height;
        var output = new Surface(width, height);

        for (var y = 0; y < height; y++)
        {
            var fgRow = foreground.GetRowSpan(y);
            var bgRow = background.GetRowSpan(y);
            var outRow = output.GetRowSpan(y);

            for (var x = 0; x < width; x++)
            {
                var fg = fgRow[x];
                var bg = bgRow[x];

                var fgA = fg.A / 255f;
                var bgA = bg.A / 255f;

                var (weightFg, weightBg) = op switch
                {
                    FeCompositeOperator.In => (bgA, 0f),
                    FeCompositeOperator.Out => (1f - bgA, 0f),
                    FeCompositeOperator.Atop => (bgA, 1f - fgA),
                    _ => (1f - bgA, 1f - fgA) // Xor
                };

                var outA = (weightFg * fgA) + (weightBg * bgA);
                byte outR, outG, outB;
                if (outA <= 0f)
                {
                    outR = outG = outB = 0;
                }
                else
                {
                    var premultR = (weightFg * fg.R * fgA) + (weightBg * bg.R * bgA);
                    var premultG = (weightFg * fg.G * fgA) + (weightBg * bg.G * bgA);
                    var premultB = (weightFg * fg.B * fgA) + (weightBg * bg.B * bgA);
                    outR = (byte)Math.Clamp(MathF.Round(premultR / outA, MidpointRounding.AwayFromZero), 0f, 255f);
                    outG = (byte)Math.Clamp(MathF.Round(premultG / outA, MidpointRounding.AwayFromZero), 0f, 255f);
                    outB = (byte)Math.Clamp(MathF.Round(premultB / outA, MidpointRounding.AwayFromZero), 0f, 255f);
                }

                outRow[x] = new Rgba32(outR, outG, outB, (byte)Math.Clamp(MathF.Round(outA * 255f, MidpointRounding.AwayFromZero), 0f, 255f));
            }
        }

        return output;
    }

    /// <summary>Layers the named inputs bottom to top, the plain-value core of <c>feMerge</c>.</summary>
    /// <param name="inputNames">The <c>in</c> name of every merge node, in document order.</param>
    /// <param name="width">The buffer width.</param>
    /// <param name="height">The buffer height.</param>
    /// <param name="resolveInput">Resolves an input name to its buffer.</param>
    /// <returns>The merged buffer.</returns>
    internal static Surface ApplyFeMergeValues(IEnumerable<string?> inputNames, int width, int height, Func<string?, Surface> resolveInput)
    {
        var accumulator = new Surface(width, height);
        foreach (var name in inputNames)
        {
            var nodeInput = resolveInput(name);
            accumulator.CompositeOver(nodeInput);
        }

        return accumulator;
    }

    /// <summary>
    ///     Composites <paramref name="result"/> - the filter chain's final output buffer - onto
    ///     <paramref name="canvas"/> at pixel position <c>(</c><paramref name="pixelX"/><c>,</c>
    ///     <paramref name="pixelY"/><c>)</c>, one row at a time via
    ///     <see cref="Surface.CompositeOverSpan(int, int, ReadOnlySpan{float}, ReadOnlySpan{Rgba32})"/>,
    ///     clipped to <paramref name="canvas"/>'s own bounds.
    /// </summary>
    /// <param name="result">The filter chain's final output buffer.</param>
    /// <param name="pixelX">The filter region's pixel-space X origin, which can be negative or beyond <paramref name="canvas"/>'s own width.</param>
    /// <param name="pixelY">The filter region's pixel-space Y origin, which can be negative or beyond <paramref name="canvas"/>'s own height.</param>
    /// <param name="canvas">The real surface every other element also renders onto.</param>
    /// <param name="opacity">
    ///     The referencing element's own cascaded <see cref="RenderState.Opacity"/>, applied here as
    ///     a uniform per-pixel coverage multiplier - the same mechanism <c>ResolvePaint</c>
    ///     already relies on for ordinary fill/stroke opacity - so it affects the filtered result as
    ///     a whole exactly once, rather than the pre-filter <c>SourceGraphic</c> (see
    ///     <c>RenderShapeEffectsPipeline</c>'s remarks).
    /// </param>
    internal static void CompositeFilterResultOntoCanvas(Surface result, int pixelX, int pixelY, Surface canvas, float opacity)
    {
        var coverage = new float[result.Width];
        Array.Fill(coverage, opacity);

        for (var row = 0; row < result.Height; row++)
        {
            var canvasY = pixelY + row;
            if (canvasY < 0 || canvasY >= canvas.Height)
            {
                continue;
            }

            var startCol = Math.Max(0, -pixelX);
            var endCol = Math.Min(result.Width, canvas.Width - pixelX);
            if (endCol <= startCol)
            {
                continue;
            }

            var length = endCol - startCol;
            var rowSpan = result.GetRowSpan(row);
            canvas.CompositeOverSpan(canvasY, pixelX + startCol, coverage.AsSpan(0, length), rowSpan.Slice(startCol, length));
        }
    }
}
