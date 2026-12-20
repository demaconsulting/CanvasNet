using System.Numerics;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Geometry;
using DemaConsulting.CanvasNet.ImageSources;

namespace DemaConsulting.CanvasNet.Svg.ModelRenderer;

internal static partial class SvgRenderSupport
{

    /// <summary>
    ///     The fixed work units charged for every call of the host's
    ///     <see cref="SvgLoadOptions.ImageResolver"/>, on top of the requested pixel area. With the
    ///     50,000,000-unit cumulative filter budget this allows fewer than 500 calls per document,
    ///     which bounds a <c>use</c> fan-out of external images.
    /// </summary>
    internal const long ResolverCallOverheadUnits = 100_000L;

    /// <summary>
    ///     Computes the device-pixel size the host resolver is asked for: the placement rectangle in its
    ///     own user space (<paramref name="width"/> x <paramref name="height"/>, so the request keeps the
    ///     placement's aspect) scaled by the largest stretch of the element's accumulated transform,
    ///     rounded up to whole pixels.
    /// </summary>
    /// <param name="width">The placement width in local units.</param>
    /// <param name="height">The placement height in local units.</param>
    /// <param name="transform">The accumulated local-to-pixel transform; finite.</param>
    /// <returns>
    ///     The width and height, each from 1 to <see cref="Surface.MaxDimension"/>. When the larger side
    ///     would exceed <see cref="Surface.MaxDimension"/>, both are scaled down together so the aspect
    ///     is kept.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///     As in SVG, the picture is laid out in its own viewport (<c>x</c>, <c>y</c>, <c>width</c>,
    ///     <c>height</c>, <c>preserveAspectRatio</c>) in user space, and the full transform then maps
    ///     that viewport to the device. A vector source therefore has to be asked for a box with the
    ///     placement's own aspect: asking for the transformed edge lengths instead gives a box of the
    ///     wrong shape under a skew or a non-uniform scale (for example 200 x 50 for a 100 x 50
    ///     placement under <c>scale(2,1)</c>), into which the source letterboxes its content before
    ///     the painter letterboxes it again into the placement, so it comes out smaller and squashed.
    ///     </para>
    ///     <para>
    ///     The resolution scale is the largest singular value of the linear part of the transform
    ///     (<c>sqrt((S + sqrt(S^2 - 4 det^2)) / 2)</c>, with <c>S</c> the sum of the squares of its four
    ///     entries and <c>det</c> its determinant), so the most stretched direction stays sharp. For
    ///     the identity, a uniform scale and a rotation it equals the transformed edge length, so those
    ///     requests are unchanged. Under a skew or a non-uniform scale the requested area grows (by
    ///     about 1.8 times for <c>skewX(30)</c>), and is charged as usual.
    ///     </para>
    ///     <para>
    ///     Shared by painting and by the position-binding dry run, so a bound picture is requested at
    ///     exactly the size the painter would have requested.
    ///     </para>
    /// </remarks>
    internal static (int Width, int Height) ComputeImageDevicePixels(float width, float height, Matrix3x2 transform)
    {
        // The largest singular value of the 2x2 linear part: the longest a unit vector can become
        double a = transform.M11;
        double b = transform.M12;
        double c = transform.M21;
        double d = transform.M22;
        var sumOfSquares = (a * a) + (b * b) + (c * c) + (d * d);
        var determinant = (a * d) - (b * c);
        var discriminant = Math.Max(0d, (sumOfSquares * sumOfSquares) - (4d * determinant * determinant));
        var scale = Math.Sqrt((sumOfSquares + Math.Sqrt(discriminant)) / 2d);

        // The user-space placement at that uniform scale; when the larger side does not fit a
        // surface, shrink both sides together so the requested box keeps the placement's aspect
        var deviceWidth = width * scale;
        var deviceHeight = height * scale;
        var largest = Math.Max(deviceWidth, deviceHeight);
        if (largest > Surface.MaxDimension)
        {
            var shrink = Surface.MaxDimension / largest;
            deviceWidth *= shrink;
            deviceHeight *= shrink;
        }

        return (ToDevicePixels(deviceWidth), ToDevicePixels(deviceHeight));
    }

    /// <summary>
    ///     Charges the part of a resolved surface that exceeds the requested size, discarding the surface when the shared
    ///     budget declines: the plain-value core shared with the model renderer.
    /// </summary>
    /// <param name="surface">The resolved surface, or <see langword="null"/>.</param>
    /// <param name="pixelWidth">The requested width in device pixels.</param>
    /// <param name="pixelHeight">The requested height in device pixels.</param>
    /// <param name="budget">The shared effects budget.</param>
    /// <param name="disposeOnDecline">Whether a surface the budget declines is disposed; <see langword="false"/> when the caller keeps it.</param>
    /// <returns>The surface, or <see langword="null"/> when it was null or was declined for the budget.</returns>
    internal static Surface? ChargeResolvedExcess(Surface? surface, int pixelWidth, int pixelHeight, FilterWorkBudget budget, bool disposeOnDecline = true)
    {
        if (surface == null)
        {
            return null;
        }

        var excess = ((long)surface.Width * surface.Height) - ((long)pixelWidth * pixelHeight);
        if (excess > 0 && !budget.TryCharge(excess))
        {
            if (disposeOnDecline)
            {
                surface.Dispose();
            }

            return null;
        }

        return surface;
    }

    /// <summary>
    ///     Rounds a device-space length up to whole pixels and clamps it to the valid surface range.
    /// </summary>
    /// <param name="length">The device-space length.</param>
    /// <returns>A value from 1 to <see cref="Surface.MaxDimension"/>.</returns>
    /// <remarks>
    ///     A small tolerance is subtracted before rounding up so a length that is a whole number of
    ///     pixels up to floating-point noise (for example 200.00001 from a viewBox scale) does not
    ///     gain an extra pixel.
    /// </remarks>
    private static int ToDevicePixels(double length)
    {
        if (double.IsNaN(length))
        {
            return 1;
        }

        return (int)Math.Clamp(Math.Ceiling(length - 1e-3), 1d, Surface.MaxDimension);
    }

    /// <summary>
    ///     Calls the host's image resolver for one request and validates its result: the plain-value core shared with the
    ///     model renderer.
    /// </summary>
    /// <param name="resolver">The host's resolver.</param>
    /// <param name="budget">The shared effects budget, charged for a result larger than requested.</param>
    /// <param name="href">The trimmed <c>href</c> to resolve.</param>
    /// <param name="pixelWidth">The placement width in device pixels.</param>
    /// <param name="pixelHeight">The placement height in device pixels.</param>
    /// <returns>The surface (owned by the caller), or <see langword="null"/> for a tolerant no-op.</returns>
    internal static Surface? InvokeImageResolver(IImageResolver resolver, FilterWorkBudget budget, string href, int pixelWidth, int pixelHeight)
    {
        Surface? surface;
        try
        {
            surface = resolver.Resolve(href, pixelWidth, pixelHeight);
        }
        catch (FormatException ex)
        {
            throw new InvalidOperationException("The SVG image resolver threw a FormatException.", ex);
        }

        return ChargeResolvedExcess(surface, pixelWidth, pixelHeight, budget);
    }

    /// <summary>
    ///     Decodes a base64 raster payload with the supplied sibling raster codec decoder.
    /// </summary>
    /// <remarks>
    ///     Any failure (malformed base64, malformed/truncated/oversized raster bytes, or a
    ///     well-formed-but-unsupported raster feature such as a JPEG 2000 feature the decoder lacks - see
    ///     UnsupportedImageFeatureException's own remarks on why that type is not an
    ///     <see cref="InvalidDataException"/> and would otherwise slip past this filter) is a
    ///     tolerant per-element no-op, matching this codec's existing dangling-reference tolerance
    ///     policy, never propagating past this one element. <see cref="IOException"/> is caught
    ///     alongside the sealed UnsupportedImageFeatureException so any other sibling raster
    ///     codec's own recognized-but-unsupported-feature exception (should one ever be
    ///     introduced) is skipped just as tolerantly, without requiring this filter to be
    ///     revisited.
    /// </remarks>
    /// <param name="decodeRaster">The raster decoder.</param>
    /// <param name="base64Payload">The raw base64 payload.</param>
    /// <returns>The decoded surface, or <see langword="null"/> on any decode failure.</returns>
    internal static Surface? TryDecodeImageSurface(Func<Stream, Surface> decodeRaster, string base64Payload)
    {
        try
        {
            var bytes = Convert.FromBase64String(base64Payload);
            using var payloadStream = new MemoryStream(bytes);
            return decodeRaster(payloadStream);
        }
        catch (Exception ex) when (ex is FormatException or InvalidDataException or ArgumentOutOfRangeException
            or IOException)
        {
            return null;
        }
    }

    /// <summary>
    ///     Parses <paramref name="href"/> as a base64-encoded <c>data:</c> URI
    ///     (<c>data:[media-type];base64,&lt;data&gt;</c>) - the only <c>href</c> form
    ///     <c>RenderImageWithEffects</c> ever decodes. A hand-rolled parser, matching this
    ///     codec's own "no third-party XML/SVG package" policy (see <c>SvgCodec.cs</c>'s class
    ///     doc), since a data URI has no existing BCL parsing facility this codec already depends
    ///     on.
    /// </summary>
    /// <param name="href">The raw <c>href</c>/<c>xlink:href</c> attribute value.</param>
    /// <param name="mimeType">
    ///     The parsed MIME type token, trimmed and lower-invariant (for example <c>image/png</c>),
    ///     or <see cref="string.Empty"/> if this method returns <see langword="false"/>.
    /// </param>
    /// <param name="base64Payload">
    ///     The raw, not-yet-decoded/validated base64 payload substring, or
    ///     <see cref="string.Empty"/> if this method returns <see langword="false"/>.
    /// </param>
    /// <returns>
    ///     <see langword="true"/> if <paramref name="href"/> begins with the <c>data:</c> scheme
    ///     (matched case-insensitively, for tolerance - RFC 2397's scheme is technically
    ///     case-sensitive, but URI schemes are conventionally parsed case-insensitively in
    ///     practice), contains a comma separating the header from the payload, and its header
    ///     contains a <c>base64</c> token; otherwise <see langword="false"/> - covering every
    ///     non-<c>data:</c> href (a file path/URL, tolerantly rendering nothing without any
    ///     filesystem/network access - see this class's remarks) and every percent-encoded/
    ///     plain-text data URI (out of scope, see this class's remarks). This method does not
    ///     itself validate whether <paramref name="mimeType"/> is a supported raster format - that
    ///     is <see cref="ResolveRasterDecoder"/>'s own, separate responsibility.
    /// </returns>
    internal static bool TryParseDataUri(string href, out string mimeType, out string base64Payload)
    {
        mimeType = string.Empty;
        base64Payload = string.Empty;

        // Only the "data:" scheme is ever recognized - every other scheme (or no scheme at all,
        // i.e. a bare relative file path) falls through to false here, and this method never
        // constructs a File.Exists/WebRequest/Stream for any of them, which is what makes the
        // external-href-as-no-op security decision (see this class's remarks) hold in the
        // implementation, not just in documentation
        if (!href.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var afterScheme = href[5..];
        var commaIndex = afterScheme.IndexOf(',');
        if (commaIndex < 0)
        {
            return false;
        }

        var header = afterScheme[..commaIndex];
        var payload = afterScheme[(commaIndex + 1)..];

        // Only the ";base64" encoding is supported - a percent-encoded/plain-text data URI is out
        // of scope (rare for raster images, and its percent-decoding semantics are not otherwise
        // needed anywhere else in this codec)
        var headerParts = header.Split(';');
        if (!headerParts.Any(part => string.Equals(part, "base64", StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        mimeType = headerParts[0].Trim().ToLowerInvariant();
        base64Payload = payload;
        return true;
    }

    /// <summary>
    ///     Maps a <c>data:</c> URI's parsed MIME type token to a raster decoder - pure dispatch
    ///     through the core <see cref="ImageFormats.FromMediaType(string?)"/> /
    ///     <see cref="ImageDecoder.Load(Stream, ImageFormat)"/> facade; no decode logic is written
    ///     anywhere in this file (see this class's remarks).
    /// </summary>
    /// <param name="mimeType">The lower-invariant MIME type token parsed by <see cref="TryParseDataUri"/>.</param>
    /// <returns>
    ///     A decoder over <see cref="PngCodec"/>, <see cref="JpegCodec"/>, <see cref="BmpCodec"/>,
    ///     <see cref="TiffCodec"/>, or <see cref="GifCodec"/> for the matching recognized MIME type;
    ///     otherwise <see langword="null"/> for any unrecognized MIME type - including
    ///     <c>image/svg+xml</c> (a nested SVG document) and JPEG 2000 (which the core facade
    ///     recognizes but this codec deliberately does not embed), so their exclusion is this
    ///     codec's own deliberate scope decision, not an oversight (see this class's remarks on
    ///     nested-SVG-in-image scoping).
    /// </returns>
    internal static Func<Stream, Surface>? ResolveRasterDecoder(string mimeType)
    {
        var format = ImageFormats.FromMediaType(mimeType);
        return format is null or ImageFormat.Jpeg2000
            ? null
            : stream => ImageDecoder.Load(stream, format.Value);
    }

    /// <summary>
    ///     Samples <paramref name="decodedSurface"/> into a fresh region-sized buffer, one pixel at
    ///     a time: each destination pixel is inverse-mapped through
    ///     <paramref name="pixelToImage"/> back into the decoded raster's own intrinsic pixel
    ///     space and sampled smoothly (nearest-neighbor only for <c>image-rendering: pixelated</c>
    ///     and its synonyms), or left fully transparent when the inverse-mapped
    ///     point falls outside <c>[0, decodedSurface.Width) x [0, decodedSurface.Height)</c> - the
    ///     letterboxed/pillarboxed (or sliced-away) area a non-<c>none</c>/non-exactly-matching
    ///     <c>preserveAspectRatio</c> fit can leave within the placement rect.
    /// </summary>
    /// <param name="decodedSurface">The already fully decoded raster image.</param>
    /// <param name="region">The painted region's own pixel-space origin and size.</param>
    /// <param name="imageToPixel">The composed image-content-space-to-pixel-space transform.</param>
    /// <param name="pixelToImage">The inverse of <paramref name="imageToPixel"/>.</param>
    /// <param name="nearest"><see langword="true"/> to sample nearest-neighbor (<c>image-rendering: pixelated</c>) instead of smoothing.</param>
    /// <returns>A new region-sized buffer, ready for <see cref="CompositeFilterResultOntoCanvas"/> (after any clip/mask/filter is applied).</returns>
    /// <remarks>
    ///     Deliberately distinct from <c>SampleTileIntoRegion</c> (<c>SvgRenderSupport.Patterns.cs</c>): a
    ///     single <c>&lt;image&gt;</c> is drawn once, never tiled, so there is no
    ///     <c>WrapCoordinate</c> modulo step here - an inverse-mapped point outside the decoded
    ///     raster's own bounds is simply left transparent rather than wrapped. There is also no
    ///     separate <c>coverage</c> buffer to multiply against: unlike a pattern-filled shape's own
    ///     arbitrary outline, the region here already <em>is</em> the placement rect converted to
    ///     pixel space, so every destination pixel is either "inside the fitted image" (sampled) or
    ///     "outside it" (left transparent) - there is no third, partially-covered case to blend.
    /// </remarks>
    internal static Surface SampleImageIntoRegion(
        Surface decodedSurface,
        PixelRect region,
        Matrix3x2 imageToPixel,
        Matrix3x2 pixelToImage,
        bool nearest)
    {
        var result = new Surface(region.Width, region.Height);
        var imageToRegion = imageToPixel * Matrix3x2.CreateTranslation(-region.X, -region.Y);

        // Axis-aligned placement: resample once to the exact device rectangle and copy it in
        if (TryCopyResampledWindow(decodedSurface, imageToRegion, nearest, result))
        {
            return result;
        }

        // Rotated or skewed: inverse-map each pixel; smooth mode samples a prefiltered source bilinearly
        SampleInverseMapped(decodedSurface, region, imageToRegion, pixelToImage, nearest, result);
        return result;
    }

    /// <summary>
    ///     Resamples <paramref name="decodedSurface"/> once to the exact device rectangle of an
    ///     axis-aligned placement and copies the result into <paramref name="result"/>.
    /// </summary>
    /// <param name="decodedSurface">The already fully decoded raster image.</param>
    /// <param name="imageToRegion">The image-content-space-to-region-space transform.</param>
    /// <param name="nearest"><see langword="true"/> to sample nearest-neighbor instead of smoothing.</param>
    /// <param name="result">The region-sized destination buffer.</param>
    /// <returns><see langword="true"/> if the placement was axis-aligned and handled; otherwise <see langword="false"/>.</returns>
    private static bool TryCopyResampledWindow(Surface decodedSurface, Matrix3x2 imageToRegion, bool nearest, Surface result)
    {
        if (!SurfaceResampler.TryResampleToDevice(
                decodedSurface, imageToRegion, result.Width, result.Height,
                nearest ? ResamplingMode.Nearest : ResamplingMode.Auto, out var window, out var origin))
        {
            return false;
        }

        using (window)
        {
            if (window is not null)
            {
                result.CopyFrom(window, origin.X, origin.Y);
            }
        }

        return true;
    }

    /// <summary>
    ///     Inverse-maps every destination pixel of <paramref name="result"/> into
    ///     <paramref name="decodedSurface"/> (smooth mode samples a prefiltered source bilinearly).
    /// </summary>
    /// <param name="decodedSurface">The already fully decoded raster image.</param>
    /// <param name="region">The painted region's own pixel-space origin and size.</param>
    /// <param name="imageToRegion">The image-content-space-to-region-space transform.</param>
    /// <param name="pixelToImage">The inverse of the image-to-pixel transform.</param>
    /// <param name="nearest"><see langword="true"/> to sample nearest-neighbor instead of smoothing.</param>
    /// <param name="result">The region-sized destination buffer.</param>
    private static void SampleInverseMapped(
        Surface decodedSurface,
        PixelRect region,
        Matrix3x2 imageToRegion,
        Matrix3x2 pixelToImage,
        bool nearest,
        Surface result)
    {
        var smooth = decodedSurface;
        var factorX = 1;
        var factorY = 1;
        if (!nearest)
        {
            smooth = SurfaceResampler.Prefilter(decodedSurface, imageToRegion, out _, out factorX, out factorY);
        }

        using (ReferenceEquals(smooth, decodedSurface) ? null : smooth)
        {
            for (var row = 0; row < region.Height; row++)
            {
                var resultRow = result.GetRowSpan(row);

                for (var col = 0; col < region.Width; col++)
                {
                    // Sample at the destination pixel's own center, matching this codec's existing
                    // pixel-center sampling convention elsewhere (for example SampleTileIntoRegion)
                    var canvasPoint = new Vector2(region.X + col + 0.5f, region.Y + row + 0.5f);
                    var imagePoint = Vector2.Transform(canvasPoint, pixelToImage);
                    if (TrySampleImagePoint(decodedSurface, smooth, factorX, factorY, imagePoint, nearest, out var pixel))
                    {
                        resultRow[col] = pixel;
                    }
                }
            }
        }
    }

    /// <summary>
    ///     Samples one inverse-mapped point of a decoded raster, leaving it unsampled (transparent)
    ///     when the point is non-finite or outside the decoded raster's own intrinsic bounds.
    /// </summary>
    /// <param name="decodedSurface">The already fully decoded raster image.</param>
    /// <param name="smooth">The (possibly prefiltered) source used for smooth sampling.</param>
    /// <param name="factorX">The prefilter's horizontal reduction factor.</param>
    /// <param name="factorY">The prefilter's vertical reduction factor.</param>
    /// <param name="imagePoint">The inverse-mapped point in image-content space.</param>
    /// <param name="nearest"><see langword="true"/> to sample nearest-neighbor instead of smoothing.</param>
    /// <param name="pixel">The sampled pixel, or the default (transparent) value when unsampled.</param>
    /// <returns><see langword="true"/> if the point was sampled; otherwise <see langword="false"/>.</returns>
    private static bool TrySampleImagePoint(
        Surface decodedSurface,
        Surface smooth,
        int factorX,
        int factorY,
        Vector2 imagePoint,
        bool nearest,
        out Rgba32 pixel)
    {
        pixel = default;
        var decodedWidth = decodedSurface.Width;
        var decodedHeight = decodedSurface.Height;
        if (!float.IsFinite(imagePoint.X) || !float.IsFinite(imagePoint.Y))
        {
            return false;
        }

        // Outside the decoded raster's own intrinsic bounds entirely - left fully transparent
        // instead of wrapped, unlike SampleTileIntoRegion's tiling wrap
        if (imagePoint.X < 0f || imagePoint.X >= decodedWidth || imagePoint.Y < 0f || imagePoint.Y >= decodedHeight)
        {
            return false;
        }

        if (nearest)
        {
            var sourceX = Math.Clamp((int)imagePoint.X, 0, decodedWidth - 1);
            var sourceY = Math.Clamp((int)imagePoint.Y, 0, decodedHeight - 1);
            pixel = decodedSurface.GetRowSpan(sourceY)[sourceX];
        }
        else
        {
            pixel = SurfaceResampler.SampleBilinearReduced(smooth, imagePoint.X, imagePoint.Y, factorX, factorY, decodedWidth, decodedHeight);
        }

        return true;
    }
}
