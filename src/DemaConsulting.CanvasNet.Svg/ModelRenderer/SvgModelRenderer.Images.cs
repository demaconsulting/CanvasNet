using System.Numerics;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Geometry;
using DemaConsulting.CanvasNet.Svg.Model;
using static DemaConsulting.CanvasNet.Svg.SvgCodec;

namespace DemaConsulting.CanvasNet.Svg.ModelRenderer;

// The image element of the model renderer: the typed counterpart of RenderImageWithEffects of SvgCodec (issue #184, step 3).
// The codec decodes exactly one href form itself, a base64 data URI of a raster format, and offers every other reference
// (not a fragment) to the host's opt-in image resolver; it never reads the file system or the network. A data URI of an SVG
// document is not decoded. The decoding, the resolver call with its budget, and the resampling are the shared helpers of
// SvgCodec, so the two renderers charge, decode, and sample identically.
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
        var basis = state.Basis;
        var x = ResolveStrict(image.X, "x", basis, PercentageAxis.Horizontal);
        var y = ResolveStrict(image.Y, "y", basis, PercentageAxis.Vertical);
        var width = ResolveOptional(image.Width, "width", basis, PercentageAxis.Horizontal) ?? 0f;
        var height = ResolveOptional(image.Height, "height", basis, PercentageAxis.Vertical) ?? 0f;
        if (!float.IsFinite(width) || !float.IsFinite(height) || width <= 0f || height <= 0f || !IsFiniteTransform(transform))
        {
            return;
        }

        // The placement stands in for both the object bounding box and the painted bounds: an image has no stroke
        var placement = new Rect(x, y, width, height);
        var effects = ResolveEffects(image, context, scope.MarkerDepth > 0);
        if (ResolveEffectsRegionPixelBounds(effects, placement, placement, transform, state) is not { } region)
        {
            return;
        }

        // Only a base64 data URI is decoded here, and only a reference that is neither a data URI nor a fragment is ever
        // offered to the host's resolver. As in the element renderer the trimmed reference is classified, but a data URI is
        // decoded from the text as written, so one with white space in front of "data:" is not decoded
        var href = image.Href?.Raw;
        var source = ClassifyImageSource(href, context);
        if (source == ImageSource.None)
        {
            return;
        }

        var imageLoad = source == ImageSource.Data
            ? CreateDataImageLoad(image.Href!.Value.Source)
            : CreateResolverImageLoad(href!, width, height, transform, context);
        if (imageLoad == null)
        {
            return;
        }

        var (pixelX, pixelY, pixelWidth, pixelHeight) = region;

        // Charge the effects region and the load before the base64 decode or the host callback is attempted
        var workUnits = ComputeEffectsPipelineWorkUnits(false, 0, false, effects.ClipPath is not null, effects.Mask is not null, pixelWidth, pixelHeight)
            + imageLoad.Value.WorkUnits;
        if (!context.FilterBudget.TryCharge(workUnits))
        {
            return;
        }

        // The loaded surface is owned here and released once its pixels were sampled, or the placement was unusable
        using var decoded = imageLoad.Value.Loader();
        if (decoded == null)
        {
            return;
        }

        // Fit the intrinsic size into the placement rectangle, then place it at its own origin under the element transform
        var fitTransform = ComputePreserveAspectRatioFit(
            Vector2.Zero, new Vector2(decoded.Width, decoded.Height), width, height, ToCodecAspectRatio(image.AspectRatio));
        var imageToPixel = fitTransform * Matrix3x2.CreateTranslation(x, y) * transform;
        if (!IsFiniteTransform(imageToPixel) || !Matrix3x2.Invert(imageToPixel, out var pixelToImage))
        {
            return;
        }

        context.FilterBudget.RecordSurfaceAllocated(pixelWidth, pixelHeight);
        var content = SampleImageIntoRegion(
            decoded, new PixelRect(pixelX, pixelY, pixelWidth, pixelHeight), imageToPixel, pixelToImage, state.PixelatedImages);
        ApplyEffectsAndComposite(effects, new EffectsTarget(content, placement, pixelX, pixelY, transform), state, context, scope);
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
    /// <param name="href">The trimmed reference.</param>
    /// <param name="width">The placement width in local units.</param>
    /// <param name="height">The placement height in local units.</param>
    /// <param name="transform">The accumulated local-to-pixel transform; finite.</param>
    /// <param name="context">The render context, which carries the resolver and the budget.</param>
    /// <returns>The load.</returns>
    private static ImageLoad CreateResolverImageLoad(string href, float width, float height, Matrix3x2 transform, Context context)
    {
        // The device size of the placement is the user-space placement at the largest stretch of the transform
        var (pixelWidth, pixelHeight) = ComputeImageDevicePixels(width, height, transform);
        var requestedPixels = (long)pixelWidth * pixelHeight;
        var resolver = context.ImageResolver!;
        return new ImageLoad(
            requestedPixels + ResolverCallOverheadUnits,
            () => InvokeImageResolver(resolver, context.FilterBudget, href, pixelWidth, pixelHeight));
    }
}
