using System.Numerics;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Geometry;
using DemaConsulting.CanvasNet.Svg.Model;
using static DemaConsulting.CanvasNet.Svg.ModelRenderer.SvgRenderSupport;

namespace DemaConsulting.CanvasNet.Svg.ModelRenderer;

// The image element of the model renderer. The codec decodes exactly one href form itself, a base64 data URI of a raster format, and offers every other reference
// (not a fragment) to the host's opt-in image resolver; it never reads the file system or the network. A data URI of an SVG
// document is not decoded. The decoding, the resolver call with its budget, and the resampling are helpers of
// SvgRenderSupport.
internal static partial class SvgModelRenderer
{
    /// <summary>The kind of load an <c>image</c> reference asks for.</summary>
    private enum ImageSource
    {
        /// <summary>Nothing is drawn: an absent, empty, or fragment reference, or an external one with no resolver.</summary>
        None,

        /// <summary>A <c>data:</c> URI, decoded here.</summary>
        Data,

        /// <summary>Any other reference, loaded by the host's resolver.</summary>
        External
    }

    /// <summary>
    ///     A deferred load of the picture of an <c>image</c> with the work units to charge before it runs.
    /// </summary>
    /// <param name="WorkUnits">The units charged, in addition to the effects pipeline, before <paramref name="Loader"/> runs.</param>
    /// <param name="Loader">Loads the picture; returns <see langword="null"/> for a tolerant no-op.</param>
    private readonly record struct ImageLoad(long WorkUnits, Func<Surface?> Loader);

    /// <summary>
    ///     Renders an <c>image</c>: resolves its placement and its picture, fits the picture into the placement per
    ///     <c>preserveAspectRatio</c>, and composites it through the same <c>clip-path</c> and <c>mask</c> pipeline as every
    ///     other element.
    /// </summary>
    /// <param name="image">The image.</param>
    /// <param name="state">The image's computed state.</param>
    /// <param name="transform">The accumulated transform into pixel space.</param>
    /// <param name="context">The render context.</param>
    /// <param name="scope">The recursion depths and the budgets.</param>
    /// <exception cref="InvalidDataException">Thrown when a length of the image is not valid.</exception>
    /// <remarks>
    ///     Nothing is drawn, and nothing is thrown, for a placement that is not positive and finite (an absent
    ///     <c>width</c> or <c>height</c> is 0), a transform that is not finite and invertible, a region that is not a valid
    ///     pixel box, a declined effects budget, a reference that is not a decodable raster data URI and is not resolved by the
    ///     host, or a picture that fails to decode. The <c>image</c> has no effects pipeline fast path: it always needs a
    ///     buffer of the size of its region to place the picture.
    /// </remarks>
    private static void RenderImage(SvgImage image, ModelState state, Matrix3x2 transform, Context context, Scope scope)
    {
        // Decide whether the image is painted at all before the reference is even looked at
        if (PlanImagePaint(image, state, transform, context, scope.MarkerDepth > 0) is not { } plan)
        {
            return;
        }

        // A hidden image keeps its place but paints nothing, and its picture is never loaded
        if (!state.Visible)
        {
            return;
        }

        var (x, y, width, height, effects, filterApplies, primitiveCount, placement, region) = plan;

        // Only a base64 data URI is decoded here, and only a reference that is neither a data URI nor a fragment is ever
        // offered to the host's resolver. The reference is the URL as the URL Standard parses it (see SvgHref), so a data
        // URI with white space in front of "data:" is classified and decoded like one without
        var href = image.Href?.Raw;
        var source = ClassifyImageSource(href, context);
        if (source == ImageSource.None)
        {
            return;
        }

        var imageLoad = source == ImageSource.Data
            ? CreateDataImageLoad(image.Href!.Value.Raw)
            : CreateResolverImageLoad(image, href!, x, y, width, height, transform, context);
        if (imageLoad == null)
        {
            return;
        }
        var (pixelX, pixelY, pixelWidth, pixelHeight) = region;

        // Charge the effects region and the load before the base64 decode or the host callback is attempted
        var workUnits = ComputeEffectsPipelineWorkUnits(
                filterApplies,
                primitiveCount,
                effects.Filter != null && FilterUsesSourceAlpha(effects.Filter),
                effects.ClipPath is not null,
                effects.Mask is not null,
                pixelWidth,
                pixelHeight)
            + imageLoad.Value.WorkUnits;
        if (!context.FilterBudget.TryCharge(workUnits))
        {
            return;
        }

        // The loaded surface is owned here and released once its pixels were sampled, or the placement was unusable. The one
        // exception is a surface that the position bindings keep for their render (the picture of a bound image): the render
        // owns it, so the image path does not dispose it
        var loaded = imageLoad.Value.Loader();
        using var decoded = loaded is not null && context.Replay?.Owns(loaded) == true ? null : loaded;
        if (loaded == null)
        {
            return;
        }

        if (context.Replay is { Replaying: true })
        {
            context.DrawnImages.Add(image);
        }

        // Fit the intrinsic size into the placement rectangle, then place it at its own origin under the element transform
        var fitTransform = ComputePreserveAspectRatioFit(
            Vector2.Zero, new Vector2(loaded.Width, loaded.Height), width, height, ToCodecAspectRatio(image.AspectRatio));
        var imageToPixel = fitTransform * Matrix3x2.CreateTranslation(x, y) * transform;
        if (!IsFiniteTransform(imageToPixel) || !Matrix3x2.Invert(imageToPixel, out var pixelToImage))
        {
            return;
        }

        context.FilterBudget.RecordSurfaceAllocated(pixelWidth, pixelHeight);
        var content = SampleImageIntoRegion(
            loaded, new PixelRect(pixelX, pixelY, pixelWidth, pixelHeight), imageToPixel, pixelToImage, state.PixelatedImages);
        ApplyEffectsAndComposite(effects, filterApplies, new EffectsTarget(content, placement, pixelX, pixelY, transform), state, context, scope);
    }

    /// <summary>The placement and the effects of an <c>image</c> that is painted.</summary>
    /// <param name="X">The placement x in local units.</param>
    /// <param name="Y">The placement y in local units.</param>
    /// <param name="Width">The placement width; positive and finite.</param>
    /// <param name="Height">The placement height; positive and finite.</param>
    /// <param name="Effects">The resolved effects.</param>
    /// <param name="FilterApplies">Whether the filter survives its own primitive-count and region-area guard.</param>
    /// <param name="PrimitiveCount">The work units of the filter's primitives, 0 without a filter.</param>
    /// <param name="Placement">The placement rectangle, the object bounding box of the effects.</param>
    /// <param name="Region">The pixel-space region of the effects.</param>
    private readonly record struct ImagePlan(
        float X,
        float Y,
        float Width,
        float Height,
        EffectsSet Effects,
        bool FilterApplies,
        int PrimitiveCount,
        Rect Placement,
        (int X, int Y, int Width, int Height) Region);

    /// <summary>Decides whether an <c>image</c> is painted at all, and where, before its reference is looked at.</summary>
    /// <param name="image">The image.</param>
    /// <param name="state">The image's computed state.</param>
    /// <param name="transform">The accumulated transform into pixel space.</param>
    /// <param name="context">The render context.</param>
    /// <param name="suppressEffects">Whether the image is part of marker content, whose effects are never resolved.</param>
    /// <returns>The plan, or <see langword="null"/> when nothing is drawn.</returns>
    /// <exception cref="InvalidDataException">Thrown when a length of the image is not valid.</exception>
    private static ImagePlan? PlanImagePaint(SvgImage image, ModelState state, Matrix3x2 transform, Context context, bool suppressEffects)
    {
        var basis = state.Basis;
        var x = ResolveStrict(image.X, "x", basis, PercentageAxis.Horizontal);
        var y = ResolveStrict(image.Y, "y", basis, PercentageAxis.Vertical);
        var width = ResolveOptional(image.Width, "width", basis, PercentageAxis.Horizontal) ?? 0f;
        var height = ResolveOptional(image.Height, "height", basis, PercentageAxis.Vertical) ?? 0f;
        if (!float.IsFinite(width) || !float.IsFinite(height) || width <= 0f || height <= 0f || !IsFiniteTransform(transform))
        {
            return null;
        }

        // The placement stands in for both the object bounding box and the painted bounds: an image has no stroke
        var placement = new Rect(x, y, width, height);
        var effects = ResolveEffects(image, context, suppressEffects);
        if (ResolveEffectsRegionPixelBounds(effects, placement, placement, transform, state) is not { } region)
        {
            return null;
        }

        // A filter that has no primitive, or does not fit the work budget, never applies
        var primitiveCount = effects.Filter == null ? 0 : CountFilterPrimitiveWorkUnits(effects.Filter);
        var filterApplies = effects.Filter != null && primitiveCount != 0 &&
            IsFilterPrimitiveWorkWithinBudget(primitiveCount, region.Width, region.Height);
        return new ImagePlan(x, y, width, height, effects, filterApplies, primitiveCount, placement, region);
    }

    /// <summary>
    ///     Classifies a reference: a <c>data:</c> URI goes to the decoder, an absent, empty, or same-document reference is
    ///     never loaded, and every other reference is external and is loaded only when the host supplied a resolver.
    /// </summary>
    /// <param name="href">The trimmed reference, or <see langword="null"/> when absent.</param>
    /// <param name="context">The render context, which carries the resolver.</param>
    /// <returns>The kind of load.</returns>
    private static ImageSource ClassifyImageSource(string? href, Context context)
    {
        if (string.IsNullOrEmpty(href) || href[0] == '#')
        {
            return ImageSource.None;
        }

        if (href.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            return ImageSource.Data;
        }

        return context.ImageResolver == null ? ImageSource.None : ImageSource.External;
    }

    /// <summary>Builds the deferred load of a <c>data:</c> URI raster.</summary>
    /// <param name="href">The reference.</param>
    /// <returns>The load, or <see langword="null"/> when the URI is malformed or its format is not a supported raster.</returns>
    private static ImageLoad? CreateDataImageLoad(string href)
    {
        if (!TryParseDataUri(href, out var mimeType, out var base64Payload) || ResolveRasterDecoder(mimeType) is not { } decodeRaster)
        {
            return null;
        }

        return new ImageLoad(base64Payload.Length, () => TryDecodeImageSurface(decodeRaster, base64Payload));
    }

    /// <summary>Builds the deferred load of an external reference through the host's resolver.</summary>
    /// <param name="image">The image.</param>
    /// <param name="href">The trimmed reference.</param>
    /// <param name="x">The placement x in local units.</param>
    /// <param name="y">The placement y in local units.</param>
    /// <param name="width">The placement width in local units.</param>
    /// <param name="height">The placement height in local units.</param>
    /// <param name="transform">The accumulated local-to-pixel transform; finite.</param>
    /// <param name="context">The render context, which carries the resolver and the budget.</param>
    /// <returns>The load, or <see langword="null"/> when the final walk of a render with position bindings reaches a request the dry run did not admit.</returns>
    /// <remarks>
    ///     A render with position bindings walks the document twice (see <c>ResolvePositionBindings</c>): the dry run asks the
    ///     host and records every request it admits, the final walk replays them where paint order reaches the images. A
    ///     request the dry run did not admit (its charge was declined there) stays declined, and is not even charged, so the
    ///     bound coordinates, which can change what an earlier element costs, cannot change which images are admitted.
    /// </remarks>
    private static ImageLoad? CreateResolverImageLoad(
        SvgImage image,
        string href,
        float x,
        float y,
        float width,
        float height,
        Matrix3x2 transform,
        Context context)
    {
        // The device size of the placement is the user-space placement at the largest stretch of the transform
        var (pixelWidth, pixelHeight) = ComputeImageDevicePixels(width, height, transform);
        var requestedPixels = (long)pixelWidth * pixelHeight;
        var resolver = context.ImageResolver!;
        var budget = context.FilterBudget;
        var workUnits = requestedPixels + ResolverCallOverheadUnits;
        if (context.Replay is not { } replay)
        {
            return new ImageLoad(workUnits, () => InvokeImageResolver(resolver, budget, href, pixelWidth, pixelHeight));
        }

        if (replay.Replaying)
        {
            if (replay.Has(image, pixelWidth, pixelHeight))
            {
                return new ImageLoad(workUnits, () => ReplayResolvedImage(image, pixelWidth, pixelHeight, replay, budget));
            }

            budget.RecordRejection();
            return null;
        }

        return new ImageLoad(
            workUnits,
            () => RecordResolvedImage(image, href, new BoundPlacement(x, y, width, height), pixelWidth, pixelHeight, resolver, replay, context));
    }
}
