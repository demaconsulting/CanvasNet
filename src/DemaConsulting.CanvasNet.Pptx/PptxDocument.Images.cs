using System.Globalization;
using System.Numerics;
using System.Xml;
using System.Xml.Linq;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Svg;
using Path = DemaConsulting.CanvasNet.Geometry.Path;

namespace DemaConsulting.CanvasNet.Pptx;

/// <summary>
///     Implements the <see cref="PptxDocument"/> picture-shape resolvers and painting primitive
///     (Phase 1e): decoding a <c>&lt;p:pic&gt;</c>'s <c>&lt;p:blipFill&gt;</c> into a core
///     <see cref="Surface"/> (<see cref="ResolvePictureSurface"/>), resolving its optional
///     <c>&lt;a:srcRect&gt;</c> crop (<see cref="ResolveSrcRect"/>), and compositing the decoded
///     image onto a destination <see cref="Surface"/> (<see cref="PaintPicture"/>).
///     <see cref="ResolvePictureSurface"/> is reused, unchanged, by
///     <c>PptxDocument.Paint.cs</c>'s <see cref="ResolveFill"/> to decode an ordinary shape's own
///     <em>background</em> picture fill (<c>&lt;p:spPr&gt;/&lt;a:blipFill&gt;</c>) too - see this
///     file's own <see cref="ResolveImageFillTransform"/>, which resolves that fill-context
///     <c>&lt;a:blipFill&gt;</c>'s own <c>&lt;a:stretch&gt;</c>/<c>&lt;a:tile&gt;</c> region
///     mapping into a <see cref="PptxImageFill"/>.
/// </summary>
public sealed partial class PptxDocument
{
    /// <summary>
    ///     The <c>uri</c> attribute value identifying the Microsoft SVG blip extension
    ///     (<c>&lt;a:ext uri="{96DAC541-7B7A-43D3-8B79-37D633B846F1}"&gt;&lt;asvg:svgBlip
    ///     .../&gt;&lt;/a:ext&gt;</c>) - see <see cref="ResolveSvgBlipEmbedId"/>.
    /// </summary>
    private const string SvgBlipExtensionUri = "{96DAC541-7B7A-43D3-8B79-37D633B846F1}";

    /// <summary>
    ///     The XML namespace used by the Microsoft SVG blip extension's <c>&lt;asvg:svgBlip&gt;</c>
    ///     element - see <see cref="SvgBlipExtensionUri"/>/<see cref="ResolveSvgBlipEmbedId"/>.
    /// </summary>
    private static readonly XNamespace SvgBlipNamespace =
        "http://schemas.microsoft.com/office/drawing/2016/SVG/main";

    /// <summary>
    ///     Resolves a <c>&lt;p:pic&gt;</c> shape's <c>&lt;p:blipFill&gt;</c> element into a
    ///     fully decoded <see cref="Surface"/>. For an ordinary raster <c>&lt;a:blip
    ///     r:embed="..."/&gt;</c>, this resolves that relationship to the owning media part,
    ///     resolves that part's content type, and dispatches to the matching sibling raster
    ///     codec's own <c>Load(Stream)</c> entry point. For a Microsoft "SVG-only" blip (no raster
    ///     <c>r:embed</c>/<c>r:link</c> at all, only a <c>&lt;a:extLst&gt;/&lt;a:ext uri="{96DAC541-
    ///     7B7A-43D3-8B79-37D633B846F1}"&gt;&lt;asvg:svgBlip r:embed="..."/&gt;</c> extension - a
    ///     common "Insert Icon"-style picture with no raster fallback), this instead resolves the
    ///     <c>&lt;asvg:svgBlip&gt;</c> element's own <c>r:embed</c> relationship to the referenced
    ///     <c>.svg</c> media part and rasterizes it via the sibling
    ///     <see cref="DemaConsulting.CanvasNet.Svg"/> package's <see cref="SvgCodec"/>, at the
    ///     SVG's own intrinsic size (see <see cref="SvgCodec.GetInfo(Stream)"/>), clamped to
    ///     <c>[1, <see cref="Surface.MaxDimension"/>]</c> on each axis.
    /// </summary>
    /// <param name="ownerPartPath">
    ///     The part path of the slide (or other part) that owns <paramref name="blipFillElement"/> -
    ///     needed to resolve the <c>r:embed</c> relationship, which is scoped to its source part's
    ///     own <c>.rels</c> file (see <see cref="ResolveRelationship"/>).
    /// </param>
    /// <param name="blipFillElement">The shape's <c>&lt;p:blipFill&gt;</c> element.</param>
    /// <returns>The fully decoded image, as a core <see cref="Surface"/>.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="ownerPartPath"/> or <paramref name="blipFillElement"/> is null.
    /// </exception>
    /// <exception cref="InvalidDataException">
    ///     Thrown when <paramref name="blipFillElement"/> has no <c>&lt;a:blip&gt;</c> child, when
    ///     that child has neither an <c>r:embed</c> nor an <c>r:link</c> attribute and no usable
    ///     <c>&lt;asvg:svgBlip&gt;</c> extension (an <c>&lt;a:extLst&gt;/&lt;a:ext uri="{96DAC541-
    ///     7B7A-43D3-8B79-37D633B846F1}"&gt;&lt;asvg:svgBlip&gt;</c> with no <c>r:embed</c> attribute
    ///     of its own is likewise malformed, with nothing left to fall back to), or when the
    ///     resolved media part/relationship is otherwise malformed (propagated unchanged from
    ///     <see cref="ResolveRelationship"/>/<see cref="ResolvePart"/>/<see cref="GetPartBytes"/>).
    /// </exception>
    /// <exception cref="PptxUnsupportedFeatureException">
    ///     Thrown (feature token <c>"pptx-image-link"</c>) when <c>&lt;a:blip&gt;</c> declares only
    ///     an <c>r:link</c> (a linked, non-embedded image - requires external/network resolution,
    ///     out of scope this phase), or (feature token <c>"pptx-image-format"</c>) when the
    ///     resolved media part's content type is not one of the five raster formats this package's
    ///     codecs decode (for example an unknown vector format), or (feature token
    ///     <c>"pptx-image-metafile"</c>) when it is an EMF/WMF vector metafile - which
    ///     <c>Render</c> tolerates for a slide's own picture shape by skipping that one picture
    ///     (see <see cref="PptxRenderOptions.StrictUnsupportedPictures"/>).
    /// </exception>
    /// <remarks>
    ///     A codec decode failure (corrupt image bytes) is <em>not</em> wrapped here - it
    ///     propagates as whatever exception the matching codec's own <c>Load(Stream)</c> throws
    ///     (typically <see cref="InvalidDataException"/> or
    ///     <see cref="Codecs.UnsupportedImageFeatureException"/> for a raster image, or
    ///     <see cref="InvalidDataException"/> from <see cref="SvgCodec.GetInfo(Stream)"/>/
    ///     <see cref="SvgCodec.Load(Stream, int, int, System.Collections.Generic.IReadOnlyDictionary{string, DemaConsulting.CanvasNet.Fonts.TrueTypeFont}?)"/>
    ///     for a malformed referenced SVG), consistent with how this package never wraps a sibling
    ///     package's own, already-well-defined exception types.
    /// </remarks>
    internal Surface ResolvePictureSurface(string ownerPartPath, XElement blipFillElement)
    {
        ArgumentNullException.ThrowIfNull(ownerPartPath);
        ArgumentNullException.ThrowIfNull(blipFillElement);

        var blip = blipFillElement.Element(DrawingNamespace + "blip") ??
            throw new InvalidDataException("A <p:blipFill> element has no <a:blip> child.");

        var embedId = (string?)blip.Attribute(RelationshipRefNamespace + "embed");
        if (embedId is null)
        {
            if (blip.Attribute(RelationshipRefNamespace + "link") is not null)
            {
                throw new PptxUnsupportedFeatureException(
                    "pptx-image-link",
                    "A linked (not embedded) <a:blip r:link=\"...\"> image is not supported.");
            }

            var svgEmbedId = ResolveSvgBlipEmbedId(blip);
            if (svgEmbedId is not null)
            {
                return ResolveSvgOnlyPictureSurface(ownerPartPath, svgEmbedId);
            }

            throw new InvalidDataException("An <a:blip> element has neither an 'r:embed' nor an 'r:link' attribute.");
        }

        var mediaPartPath = ResolveRelationship(ownerPartPath, embedId);
        var contentType = ResolvePart(mediaPartPath);
        var decoder = ResolveRasterDecoder(contentType);
        if (decoder is null)
        {
            // EMF/WMF vector metafiles get their own feature token so Render can tolerate exactly
            // this (very common) picture kind - skipping just that picture - without also
            // swallowing every other unsupported-format failure.
            throw IsMetafileContentType(contentType)
                ? new PptxUnsupportedFeatureException(
                    MetafileFeatureToken,
                    $"Image content type '{contentType}' (EMF/WMF vector metafile) is not supported.")
                : new PptxUnsupportedFeatureException(
                    "pptx-image-format",
                    $"Image content type '{contentType}' is not a supported raster format.");
        }

        var bytes = GetPartBytes(mediaPartPath);
        using var stream = new MemoryStream(bytes);
        return decoder(stream);
    }

    /// <summary>
    ///     Resolves a Microsoft "SVG-only" <c>&lt;a:blip&gt;</c>'s referenced <c>.svg</c> media
    ///     part (via the <c>&lt;asvg:svgBlip&gt;</c> extension element's own <c>r:embed</c>
    ///     relationship) and rasterizes it via <see cref="SvgCodec"/>, at the SVG's own intrinsic
    ///     size (<see cref="SvgCodec.GetInfo(Stream)"/>), clamped to
    ///     <c>[1, <see cref="Surface.MaxDimension"/>]</c> on each axis.
    /// </summary>
    /// <param name="ownerPartPath">See <see cref="ResolvePictureSurface"/>.</param>
    /// <param name="svgEmbedId">
    ///     The <c>&lt;asvg:svgBlip&gt;</c> extension element's own <c>r:embed</c> attribute value.
    /// </param>
    /// <returns>The rasterized SVG, as a core <see cref="Surface"/>.</returns>
    /// <exception cref="InvalidDataException">
    ///     Propagated unchanged from <see cref="ResolveRelationship"/>/<see cref="GetPartBytes"/>
    ///     when the relationship/media part is malformed, or from <see cref="SvgCodec.GetInfo(Stream)"/>/
    ///     <see cref="SvgCodec.Load(Stream, int, int, System.Collections.Generic.IReadOnlyDictionary{string, DemaConsulting.CanvasNet.Fonts.TrueTypeFont}?)"/>
    ///     when the referenced SVG document is malformed.
    /// </exception>
    private Surface ResolveSvgOnlyPictureSurface(string ownerPartPath, string svgEmbedId)
    {
        var bytes = GetSvgPartBytes(ownerPartPath, svgEmbedId);

        int width;
        int height;
        using (var infoStream = new MemoryStream(bytes))
        {
            var info = SvgCodec.GetInfo(infoStream);
            width = Math.Clamp(info.Width, 1, Surface.MaxDimension);
            height = Math.Clamp(info.Height, 1, Surface.MaxDimension);
        }

        using var loadStream = new MemoryStream(bytes);
        return SvgCodec.Load(loadStream, width, height);
    }

    /// <summary>
    ///     The <see cref="PptxUnsupportedFeatureException.Feature"/> token of the note recorded
    ///     when an <c>asvg:svgBlip</c> SVG picture is drawn from its raster fallback instead.
    /// </summary>
    internal const string SvgFallbackFeatureToken = "pptx-svg-picture-fallback";

    /// <summary>
    ///     The largest pixel count (width x height) an SVG picture is rendered at: a picture
    ///     whose device footprint (after dividing out its <c>srcRect</c> crop) would need more is
    ///     rendered proportionally smaller and resampled, so a hostile crop (for example a
    ///     <c>srcRect</c> keeping a 0.001% sliver) cannot demand an enormous surface.
    /// </summary>
    private const double MaxSvgPicturePixels = 16_777_216d;

    /// <summary>
    ///     The media type an SVG picture's part must have (the part's content type, not its
    ///     extension).
    /// </summary>
    private const string SvgMediaType = "image/svg+xml";

    /// <summary>
    ///     The default render-wide budget, in pixels (width x height, charged before each SVG
    ///     picture is rendered), shared by every SVG picture one
    ///     <see cref="Render(int, int, int, PptxRenderOptions?)"/> call draws: eight times
    ///     <see cref="MaxSvgPicturePixels"/>. A slide with many (or repeated) SVG pictures therefore
    ///     cannot do unbounded rendering work.
    /// </summary>
    internal const long DefaultSvgPictureBudgetPixels = 134_217_728L;

    /// <summary>
    ///     The render-wide SVG picture work budget of one render call (see
    ///     <see cref="DefaultSvgPictureBudgetPixels"/>), threaded through the render call chain.
    /// </summary>
    /// <param name="Limit">The budget, in pixels.</param>
    /// <param name="OnCharged">
    ///     An optional test seam invoked with the pixels of each successful charge.
    /// </param>
    private sealed class SvgPictureBudget(long Limit, Action<long>? OnCharged = null)
    {
        /// <summary>Gets the budget, in pixels.</summary>
        public long Limit { get; } = Limit;

        /// <summary>Gets the pixels charged so far.</summary>
        public long Charged { get; private set; }

        /// <summary>
        ///     Charges <paramref name="pixels"/> against the budget when they fit.
        /// </summary>
        /// <param name="pixels">The pixels the next SVG render needs.</param>
        /// <returns><see langword="true"/> when charged; <see langword="false"/> (nothing charged) when the budget would be exceeded.</returns>
        public bool TryCharge(long pixels)
        {
            if (pixels > Limit - Charged)
            {
                return false;
            }

            Charged += pixels;
            OnCharged?.Invoke(pixels);
            return true;
        }
    }

    /// <summary>
    ///     Resolves an SVG picture part's bytes: the relationship's target must be a part whose
    ///     content type is <c>image/svg+xml</c>.
    /// </summary>
    /// <param name="ownerPartPath">See <see cref="ResolvePictureSurface"/>.</param>
    /// <param name="svgEmbedId">The <c>asvg:svgBlip</c> element's <c>r:embed</c> relationship id.</param>
    /// <returns>The part's bytes.</returns>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the relationship or part is missing, or the part's content type is not
    ///     <c>image/svg+xml</c> (it is then not read as an SVG at all).
    /// </exception>
    private byte[] GetSvgPartBytes(string ownerPartPath, string svgEmbedId)
    {
        var mediaPartPath = ResolveRelationship(ownerPartPath, svgEmbedId);
        var contentType = ResolvePart(mediaPartPath);
        if (NormalizeMediaType(contentType) != SvgMediaType)
        {
            throw new InvalidDataException(
                $"The SVG picture part '{mediaPartPath}' has content type '{contentType}', not '{SvgMediaType}'.");
        }

        return GetPartBytes(mediaPartPath);
    }

    /// <summary>
    ///     Resolves the image a <c>&lt;p:pic&gt;</c> paints. A picture whose <c>&lt;a:blip&gt;</c>
    ///     has an <c>asvg:svgBlip</c> SVG is drawn from that SVG rendered at the picture's device
    ///     resolution (see <see cref="RenderSvgPicture"/>); the raster <c>r:embed</c> fallback is
    ///     used when <paramref name="preferSvgPictures"/> is <see langword="false"/> or the SVG
    ///     cannot be drawn.
    /// </summary>
    /// <param name="ownerPartPath">See <see cref="ResolvePictureSurface"/>.</param>
    /// <param name="blipFillElement">The picture's <c>&lt;p:blipFill&gt;</c> element.</param>
    /// <param name="srcRect">The picture's resolved <c>srcRect</c> crop, or <see langword="null"/>.</param>
    /// <param name="frame">The picture's resolved frame.</param>
    /// <param name="localToSurface">The transform from the frame's local space to surface pixels.</param>
    /// <param name="preferSvgPictures">See <see cref="PptxRenderOptions.PreferSvgPictures"/>.</param>
    /// <param name="onSvgFallbackNote">Receives the fallback note, or <see langword="null"/> to record none.</param>
    /// <param name="renderImages">The calling render's picture-tracking list.</param>
    /// <param name="svgBudget">The render-wide SVG picture budget.</param>
    /// <param name="transient">
    ///     <see langword="true"/> when the returned surface is a freshly rendered SVG that the
    ///     caller must dispose as soon as it is painted; <see langword="false"/> when it is owned
    ///     by <paramref name="renderImages"/>.
    /// </param>
    /// <returns>The image to paint.</returns>
    /// <exception cref="InvalidDataException">
    ///     Thrown for a malformed raster picture, or for a picture with an SVG but no raster
    ///     fallback whose SVG is malformed or over a limit (there is nothing to fall back to).
    /// </exception>
    private Surface ResolvePictureImage(
        string ownerPartPath,
        XElement blipFillElement,
        PptxSrcRect? srcRect,
        PptxShapeFrame frame,
        Matrix3x2 localToSurface,
        bool preferSvgPictures,
        Action<PptxUnsupportedFeatureException>? onSvgFallbackNote,
        List<Surface> renderImages,
        SvgPictureBudget svgBudget,
        out bool transient)
    {
        transient = false;
        var blip = blipFillElement.Element(DrawingNamespace + "blip");
        var svgEmbedId = blip is null ? null : ResolveSvgBlipEmbedId(blip);
        if (blip is not null && svgEmbedId is not null)
        {
            var hasRaster = blip.Attribute(RelationshipRefNamespace + "embed") is not null ||
                blip.Attribute(RelationshipRefNamespace + "link") is not null;
            if (!hasRaster)
            {
                // Nothing to fall back to: a failure propagates exactly as it always has.
                transient = true;
                return RenderSvgPicture(ownerPartPath, svgEmbedId, srcRect, frame, localToSurface, unsupported: null, svgBudget);
            }

            if (preferSvgPictures)
            {
                var unsupported = new List<SvgUnsupportedFeature>();
                string? failure = null;
                try
                {
                    var svgSurface = RenderSvgPicture(ownerPartPath, svgEmbedId, srcRect, frame, localToSurface, unsupported, svgBudget);
                    if (unsupported.Count == 0)
                    {
                        transient = true;
                        return svgSurface;
                    }

                    svgSurface.Dispose();
                    failure = $"the SVG uses unsupported features ({string.Join("; ", unsupported.Select(u => $"{u.Code}: {u.Message}"))})";
                }
                catch (InvalidDataException ex)
                {
                    failure = $"the SVG could not be rendered ({ex.Message})";
                }

                onSvgFallbackNote?.Invoke(new PptxUnsupportedFeatureException(
                    SvgFallbackFeatureToken,
                    $"An SVG picture was drawn from its raster fallback image because {failure}."));
            }
        }

        return ResolveAndTrackPictureSurface(ownerPartPath, blipFillElement, renderImages);
    }

    /// <summary>
    ///     Renders the SVG part an <c>asvg:svgBlip</c> extension references at the picture's
    ///     device resolution, so the SVG is crisp at any slide scale.
    /// </summary>
    /// <remarks>
    ///     The SVG is rendered to a surface whose pixel size maps 1:1 onto the picture's
    ///     on-surface footprint (<see cref="ComputeSvgPictureSize"/>), so
    ///     <see cref="PaintPicture"/> - with the same <c>srcRect</c> crop, frame transform
    ///     (rotation, flip), clip geometry and opacity as a raster picture - composites it without
    ///     resampling for an unrotated picture. The SVG renderer is given no image resolver, so an
    ///     SVG inside a package can never read a file or the network (its <c>data:</c> URI images
    ///     draw); its own resource limits (document size, nesting depth, work budget) apply, and
    ///     the pixels are charged against the render-wide <paramref name="svgBudget"/> before
    ///     rendering.
    /// </remarks>
    /// <param name="ownerPartPath">See <see cref="ResolvePictureSurface"/>.</param>
    /// <param name="svgEmbedId">The <c>asvg:svgBlip</c> element's <c>r:embed</c> relationship id.</param>
    /// <param name="srcRect">The picture's resolved <c>srcRect</c> crop, or <see langword="null"/>.</param>
    /// <param name="frame">The picture's resolved frame.</param>
    /// <param name="localToSurface">The transform from the frame's local space to surface pixels.</param>
    /// <param name="unsupported">Receives the SVG renderer's unsupported-feature reports, or <see langword="null"/>.</param>
    /// <param name="svgBudget">The render-wide SVG picture budget.</param>
    /// <returns>The rendered SVG surface (owned by the caller).</returns>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the relationship, part or SVG document is malformed or over a limit, the part
    ///     is not <c>image/svg+xml</c>, or the render-wide budget is exhausted.
    /// </exception>
    private Surface RenderSvgPicture(
        string ownerPartPath,
        string svgEmbedId,
        PptxSrcRect? srcRect,
        PptxShapeFrame frame,
        Matrix3x2 localToSurface,
        List<SvgUnsupportedFeature>? unsupported,
        SvgPictureBudget svgBudget)
    {
        var bytes = GetSvgPartBytes(ownerPartPath, svgEmbedId);

        ImageInfo info;
        using (var infoStream = new MemoryStream(bytes))
        {
            info = SvgCodec.GetInfo(infoStream);
        }

        var (width, height) = ComputeSvgPictureSize(srcRect, frame, localToSurface, ResolveSvgAspectRatio(bytes, info));
        if (!svgBudget.TryCharge((long)width * height))
        {
            throw new InvalidDataException(
                $"The render-wide SVG picture budget of {svgBudget.Limit} pixels is exhausted ({svgBudget.Charged} charged, {(long)width * height} needed).");
        }

        var options = new SvgLoadOptions
        {
            UnsupportedFeatureHandler = unsupported is null ? null : unsupported.Add
        };
        using var loadStream = new MemoryStream(bytes);
        return SvgCodec.Load(loadStream, width, height, fonts: null, options);
    }

    /// <summary>
    ///     Reads the SVG root's exact <c>viewBox</c> aspect ratio (width / height), which
    ///     <see cref="SvgCodec.GetInfo(Stream)"/> only reports rounded to whole pixels.
    /// </summary>
    /// <param name="bytes">The SVG document.</param>
    /// <param name="info">The document's rounded intrinsic size, used when there is no usable <c>viewBox</c>.</param>
    /// <returns>The aspect ratio.</returns>
    private static double ResolveSvgAspectRatio(byte[] bytes, ImageInfo info)
    {
        var fallback = info.Width / (double)info.Height;
        try
        {
            using var stream = new MemoryStream(bytes);
            using var reader = XmlReader.Create(
                stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            if (reader.MoveToContent() != XmlNodeType.Element)
            {
                return fallback;
            }

            var parts = (reader.GetAttribute("viewBox") ?? string.Empty)
                .Split([' ', ',', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
            return parts.Length == 4 &&
                double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var viewBoxWidth) &&
                double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var viewBoxHeight) &&
                viewBoxWidth > 0 && viewBoxHeight > 0 && double.IsFinite(viewBoxWidth / viewBoxHeight)
                ? viewBoxWidth / viewBoxHeight
                : fallback;
        }
        catch (XmlException)
        {
            return fallback;
        }
    }

    /// <summary>
    ///     Computes the pixel size to render an SVG picture's whole image at, so the part of it
    ///     that remains after the <c>srcRect</c> crop covers the picture's device footprint.
    /// </summary>
    /// <remarks>
    ///     The raster path stretches the (cropped) image over the frame. The SVG renderer instead
    ///     fits the SVG inside its surface keeping the aspect ratio (it letterboxes), so the
    ///     surface always has exactly the SVG's own aspect ratio - covering the footprint in the
    ///     dimension that needs more - and <see cref="PaintPicture"/> then stretches the cropped
    ///     window over the frame exactly as it does a PNG. A frame and crop that already have the
    ///     SVG's aspect ratio (the usual case) get exactly the device footprint, so nothing is
    ///     resampled. The size is reduced proportionally to fit <see cref="Surface.MaxDimension"/>
    ///     and <see cref="MaxSvgPicturePixels"/>; the limits are enforced on the rounded integer
    ///     size (when rounding would exceed the pixel cap, both sides are floored instead), so
    ///     width x height never exceeds the cap.
    /// </remarks>
    internal static (int Width, int Height) ComputeSvgPictureSize(
        PptxSrcRect? srcRect, PptxShapeFrame frame, Matrix3x2 localToSurface, double aspect)
    {
        var unitToSurface = Matrix3x2.CreateScale(frame.WidthEmu, frame.HeightEmu) * localToSurface;
        var corner00 = Vector2.Transform(new Vector2(0, 0), unitToSurface);
        var corner10 = Vector2.Transform(new Vector2(1, 0), unitToSurface);
        var corner01 = Vector2.Transform(new Vector2(0, 1), unitToSurface);

        var cropWidth = Math.Max(1e-6, 1.0 - (srcRect?.Left ?? 0f) - (srcRect?.Right ?? 0f));
        var cropHeight = Math.Max(1e-6, 1.0 - (srcRect?.Top ?? 0f) - (srcRect?.Bottom ?? 0f));
        double fullWidth = Vector2.Distance(corner00, corner10) / cropWidth;
        double fullHeight = Vector2.Distance(corner00, corner01) / cropHeight;
        fullWidth = double.IsFinite(fullWidth) ? Math.Max(fullWidth, 1) : 1;
        fullHeight = double.IsFinite(fullHeight) ? Math.Max(fullHeight, 1) : 1;

        // Cover the footprint with the SVG's own aspect ratio, in whichever dimension needs more.
        fullWidth = Math.Max(fullWidth, fullHeight * aspect);
        fullHeight = fullWidth / aspect;

        var scale = Math.Min(1.0, Surface.MaxDimension / Math.Max(fullWidth, fullHeight));
        scale = Math.Min(scale, Math.Sqrt(MaxSvgPicturePixels / (fullWidth * fullHeight)));
        var width = Math.Clamp((int)Math.Round(fullWidth * scale), 1, Surface.MaxDimension);
        var height = Math.Clamp((int)Math.Round(fullHeight * scale), 1, Surface.MaxDimension);
        if ((double)width * height > MaxSvgPicturePixels)
        {
            // Rounding both sides up can overshoot the cap; the floored scaled size cannot.
            width = Math.Clamp((int)Math.Floor(fullWidth * scale), 1, Surface.MaxDimension);
            height = Math.Clamp((int)Math.Floor(fullHeight * scale), 1, Surface.MaxDimension);
        }

        return (width, height);
    }

    /// <summary>
    ///     Resolves a <c>&lt;p:blipFill&gt;</c>'s picture-wide opacity from its
    ///     <c>&lt;a:blip&gt;/&lt;a:alphaModFix amt="..."/&gt;</c> effect (1/1000 of a percent;
    ///     <c>100000</c>, fully opaque, when absent).
    /// </summary>
    /// <param name="blipFillElement">The picture's <c>&lt;p:blipFill&gt;</c> element.</param>
    /// <returns>The opacity in <c>[0,1]</c>; an unparsable <c>amt</c> is ignored (<c>1</c>).</returns>
    /// <remarks>
    ///     Applied to raster and SVG pictures alike. The other <c>&lt;a:blip&gt;</c> color effects
    ///     (<c>duotone</c>, <c>biLevel</c>, <c>lum</c>, <c>clrChange</c>) are not
    ///     applied to either kind.
    /// </remarks>
    internal static float ResolvePictureOpacity(XElement blipFillElement)
    {
        var amt = (string?)blipFillElement.Element(DrawingNamespace + "blip")?.Element(DrawingNamespace + "alphaModFix")?.Attribute("amt");
        return amt is not null &&
            float.TryParse(amt, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) &&
            float.IsFinite(parsed)
            ? Math.Clamp(parsed / 100000f, 0f, 1f)
            : 1f;
    }

    /// <summary>
    ///     Resolves a picture surface exactly like <see cref="ResolvePictureSurface"/>, then
    ///     records the decoded <see cref="Surface"/> in <see cref="_ownedImageSurfaces"/> so it is
    ///     disposed by <see cref="Dispose"/>.
    /// </summary>
    /// <remarks>
    ///     Used only by the table-cell <c>&lt;a:blipFill&gt;</c> resolution path threaded through
    ///     <c>ParseShapeTree</c>/<c>ParseTable</c> at <c>GetMaster</c>/<c>GetLayout</c>/
    ///     <c>GetSlide</c> parse time - the one picture-fill path whose resolved
    ///     <see cref="Surface"/> is cached inside a master/layout/slide's own cached shape tree
    ///     and therefore reused across every subsequent <see cref="Render(int, int, int, PptxRenderOptions?)"/>
    ///     call, rather than being created fresh (and disposable) within a single call - see
    ///     <c>Render(int, int, int, PptxRenderOptions?)</c>'s own render-time picture resolution,
    ///     which instead tracks each resolved image in a call-local list threaded through that one
    ///     call (see <c>ResolveAndTrackPictureSurface</c>).
    /// </remarks>
    /// <param name="ownerPartPath">See <see cref="ResolvePictureSurface"/>.</param>
    /// <param name="blipFillElement">See <see cref="ResolvePictureSurface"/>.</param>
    /// <returns>See <see cref="ResolvePictureSurface"/>.</returns>
    private Surface ResolveAndOwnPictureSurface(string ownerPartPath, XElement blipFillElement)
    {
        var surface = ResolvePictureSurface(ownerPartPath, blipFillElement);
        _ownedImageSurfaces.Add(surface);
        return surface;
    }

    /// <summary>
    ///     Maps a media part's resolved OPC content type to a raster decoder - pure dispatch
    ///     through the core <see cref="ImageFormats.FromMediaType(string?)"/> /
    ///     <see cref="ImageDecoder.Load(Stream, ImageFormat)"/> facade, matching
    ///     <c>DemaConsulting.CanvasNet.Svg</c>'s <c>SvgRenderSupport.Image.cs</c> <c>ResolveRasterDecoder</c>
    ///     (same five codecs, same recognized content-type strings).
    /// </summary>
    /// <param name="contentType">The media part's resolved OPC content type.</param>
    /// <returns>
    ///     A decoder over <see cref="PngCodec"/>, <see cref="JpegCodec"/>, <see cref="BmpCodec"/>,
    ///     <see cref="TiffCodec"/>, or <see cref="GifCodec"/> for the matching recognized content
    ///     type; otherwise <see langword="null"/> for any unrecognized content type (for example
    ///     <c>"image/x-emf"</c> or <c>"image/x-wmf"</c>, or JPEG 2000, which the core facade
    ///     recognizes but a presentation picture deliberately does not embed). This dispatcher's
    ///     <c>Func&lt;Stream, Surface&gt;</c> shape intentionally excludes <c>"image/svg+xml"</c>: an
    ///     SVG-only picture is handled by a distinct branch in <see cref="ResolvePictureSurface"/>
    ///     (<see cref="ResolveSvgOnlyPictureSurface"/>) before this dispatcher is ever consulted,
    ///     since <see cref="SvgCodec.Load(Stream, int, int, System.Collections.Generic.IReadOnlyDictionary{string, DemaConsulting.CanvasNet.Fonts.TrueTypeFont}?)"/>
    ///     requires explicit raster target dimensions this dispatcher's signature cannot carry.
    /// </returns>
    private static Func<Stream, Surface>? ResolveRasterDecoder(string contentType)
    {
        var format = ImageFormats.FromMediaType(contentType);
        return format is null or ImageFormat.Jpeg2000
            ? null
            : stream => ImageDecoder.Load(stream, format.Value);
    }

    /// <summary>
    ///     The <see cref="PptxUnsupportedFeatureException.Feature"/> token thrown for an EMF/WMF
    ///     vector metafile picture, which <c>Render</c> skips (rather than failing the slide)
    ///     unless <see cref="PptxRenderOptions.StrictUnsupportedPictures"/> is set.
    /// </summary>
    internal const string MetafileFeatureToken = "pptx-image-metafile";

    /// <summary>
    ///     Determines whether an OPC content type names an EMF or WMF vector metafile.
    /// </summary>
    /// <param name="contentType">The media part's resolved OPC content type.</param>
    /// <returns><see langword="true"/> for an EMF/WMF content type; otherwise <see langword="false"/>.</returns>
    private static bool IsMetafileContentType(string contentType) => NormalizeMediaType(contentType) is
        "image/x-emf" or "image/emf" or "image/x-wmf" or "image/wmf";

    /// <summary>
    ///     Normalizes an OPC content type for comparison: media type tokens are case-insensitive
    ///     and may carry whitespace or <c>;</c> parameters, so parameters are dropped and the
    ///     remainder is trimmed and lowercased.
    /// </summary>
    /// <param name="contentType">The media part's resolved OPC content type.</param>
    /// <returns>The normalized media type.</returns>
    private static string NormalizeMediaType(string contentType)
    {
        var semicolon = contentType.IndexOf(';');
        var mediaType = semicolon >= 0 ? contentType[..semicolon] : contentType;
        return mediaType.Trim().ToLowerInvariant();
    }

    /// <summary>
    ///     Detects the Microsoft "SVG-only" <c>&lt;a:blip&gt;</c> fallback pattern - an
    ///     <c>&lt;a:extLst&gt;</c> child containing an <c>&lt;a:ext uri="{96DAC541-7B7A-43D3-8B79-
    ///     37D633B846F1}"&gt;</c> wrapping an <c>&lt;asvg:svgBlip&gt;</c> extension element, a
    ///     well-formed, valid OOXML picture ("Insert Icon"-style SVG with no raster fallback) - and,
    ///     when found, extracts that <c>&lt;asvg:svgBlip&gt;</c> element's own <c>r:embed</c>
    ///     attribute value (the relationship id of the referenced <c>.svg</c> media part).
    /// </summary>
    /// <param name="blip">The <c>&lt;a:blip&gt;</c> element to inspect.</param>
    /// <returns>
    ///     The <c>&lt;asvg:svgBlip&gt;</c> element's own <c>r:embed</c> attribute value when
    ///     <paramref name="blip"/> has an <c>&lt;a:extLst&gt;</c> child with an <c>&lt;a:ext&gt;</c>
    ///     whose <c>uri</c> attribute matches <see cref="SvgBlipExtensionUri"/> and that element's
    ///     <c>&lt;asvg:svgBlip&gt;</c> child itself declares an <c>r:embed</c> attribute; otherwise
    ///     <see langword="null"/> (either no such extension is present at all, or it is present but
    ///     malformed - missing its own <c>r:embed</c> - leaving nothing left to fall back to).
    /// </returns>
    private static string? ResolveSvgBlipEmbedId(XElement blip)
    {
        var extLst = blip.Element(DrawingNamespace + "extLst");
        if (extLst is null)
        {
            return null;
        }

        foreach (var ext in extLst.Elements(DrawingNamespace + "ext"))
        {
            if ((string?)ext.Attribute("uri") != SvgBlipExtensionUri)
            {
                continue;
            }

            var svgBlip = ext.Element(SvgBlipNamespace + "svgBlip");
            return (string?)svgBlip?.Attribute(RelationshipRefNamespace + "embed");
        }

        return null;
    }

    /// <summary>
    ///     Resolves a <c>&lt;p:blipFill&gt;</c>'s optional <c>&lt;a:srcRect&gt;</c> crop element
    ///     into a <see cref="PptxSrcRect"/>.
    /// </summary>
    /// <param name="blipFillElement">The shape's <c>&lt;p:blipFill&gt;</c> element.</param>
    /// <returns>
    ///     The resolved <see cref="PptxSrcRect"/>, or <see langword="null"/> when
    ///     <paramref name="blipFillElement"/> declares no <c>&lt;a:srcRect&gt;</c> (meaning "no
    ///     crop" - the whole source image is sampled).
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="blipFillElement"/> is null.</exception>
    /// <exception cref="InvalidDataException">
    ///     Thrown when a present <c>&lt;a:srcRect&gt;</c>'s <c>l</c>/<c>t</c>/<c>r</c>/<c>b</c>
    ///     attribute is present but not a valid, finite number.
    /// </exception>
    internal static PptxSrcRect? ResolveSrcRect(XElement blipFillElement)
    {
        ArgumentNullException.ThrowIfNull(blipFillElement);

        var srcRect = blipFillElement.Element(DrawingNamespace + "srcRect");
        if (srcRect is null)
        {
            return null;
        }

        return new PptxSrcRect(
            ParseSrcRectEdge(srcRect, "l"),
            ParseSrcRectEdge(srcRect, "t"),
            ParseSrcRectEdge(srcRect, "r"),
            ParseSrcRectEdge(srcRect, "b"));
    }

    /// <summary>
    ///     Parses a single <c>&lt;a:srcRect&gt;</c> edge attribute (<c>l</c>/<c>t</c>/<c>r</c>/
    ///     <c>b</c>), each OOXML's own 1/100000-of-a-percent unit, into a <c>[0,1]</c>-scaled
    ///     fraction, defaulting to <c>0</c> (no crop on that edge) when the attribute itself is
    ///     absent (per the OOXML schema default).
    /// </summary>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the attribute is present but not a valid, finite number.
    /// </exception>
    private static float ParseSrcRectEdge(XElement srcRectElement, string attributeName)
    {
        var value = (string?)srcRectElement.Attribute(attributeName);
        if (value is null)
        {
            return 0f;
        }

        if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
        {
            throw new InvalidDataException(
                $"An <a:srcRect> element has a non-numeric '{attributeName}' attribute value '{value}'.");
        }

        if (!float.IsFinite(parsed))
        {
            throw new InvalidDataException(
                $"An <a:srcRect> element has a non-finite '{attributeName}' attribute value '{value}'.");
        }

        return parsed / 100000f;
    }

    /// <summary>
    ///     The OOXML/DrawingML EMU-per-pixel constant for a raster image sampled at its own native
    ///     96-DPI pixel size (914400 EMU per inch / 96 pixels per inch) - the scale an
    ///     <c>&lt;a:tile&gt;</c>'s <c>100000</c> (100%) <c>sx</c>/<c>sy</c> maps a decoded image's
    ///     pixel dimensions to in the owning shape's own local EMU space.
    /// </summary>
    private const float EmuPerPixelAt96Dpi = 9525f;

    /// <summary>
    ///     Resolves a fill-context <c>&lt;a:blipFill&gt;</c>'s own <c>&lt;a:stretch&gt;</c>
    ///     (optionally cropped by a nested <c>&lt;a:fillRect&gt;</c>) or <c>&lt;a:tile&gt;</c>
    ///     region mapping into a <see cref="Matrix3x2"/> that maps <paramref name="image"/>'s own
    ///     pixel-space coordinates into the owning shape's local EMU coordinate space - the
    ///     <see cref="PptxImageFill.ImageToLocalTransform"/> value <see cref="ResolveFill"/>
    ///     stores on the <see cref="PptxImageFill"/> it returns.
    /// </summary>
    /// <param name="blipFillElement">The shape fill's own <c>&lt;a:blipFill&gt;</c> element.</param>
    /// <param name="image">The already-decoded raster image (see <see cref="ResolvePictureSurface"/>).</param>
    /// <param name="widthEmu">The owning shape's own declared width, in EMU.</param>
    /// <param name="heightEmu">The owning shape's own declared height, in EMU.</param>
    /// <returns>
    ///     The resolved image-pixel-space-to-local-EMU-space transform - see this method's own
    ///     remarks for the <c>&lt;a:tile&gt;</c>/<c>&lt;a:stretch&gt;</c> derivations.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         <strong><c>&lt;a:tile&gt;</c></strong> (consulted first when present - this is the
    ///         load-bearing case for this package's own <c>pythonpptx-dml-fill.pptx</c> fixture):
    ///         its <c>tx</c>/<c>ty</c> attributes are EMU offsets and its <c>sx</c>/<c>sy</c>
    ///         attributes are 1/100000-of-a-percent scale factors (each defaulting to
    ///         <c>100000</c>, 100%, per the OOXML schema default) applied to <paramref name="image"/>'s
    ///         own native 96-DPI pixel size (<see cref="EmuPerPixelAt96Dpi"/>). This package's own
    ///         <c>&lt;a:flip&gt;</c>/<c>&lt;a:algn&gt;</c> refinements are not resolved (a
    ///         documented scope reduction - see the design document) - every tile repeats from the
    ///         shape's own local origin, unflipped.
    ///     </para>
    ///     <para>
    ///         <strong><c>&lt;a:stretch&gt;</c></strong> (consulted when no <c>&lt;a:tile&gt;</c>
    ///         is present - including when neither element is present at all, the OOXML schema
    ///         default for an otherwise-unqualified <c>&lt;a:blipFill&gt;</c>, treated identically
    ///         to an empty <c>&lt;a:stretch/&gt;</c>): its optional nested <c>&lt;a:fillRect
    ///         l="..." t="..." r="..." b="..."/&gt;</c> crops the image, each edge a
    ///         1/100000-of-a-percent fraction of the image's own width/height (parsed with
    ///         <see cref="ParseSrcRectEdge"/>'s identical convention, defaulting each absent edge
    ///         to <c>0</c>); the remaining cropped span is then linearly stretched to exactly fill
    ///         <paramref name="widthEmu"/> x <paramref name="heightEmu"/>. A degenerate crop (the
    ///         left+right, or top+bottom, edges summing to <c>100%</c> or more) falls back to an
    ///         uncropped full stretch on that axis, rather than producing a non-finite or
    ///         divide-by-zero transform.
    ///     </para>
    /// </remarks>
    internal static Matrix3x2 ResolveImageFillTransform(XElement blipFillElement, Surface image, float widthEmu, float heightEmu)
    {
        var tile = blipFillElement.Element(DrawingNamespace + "tile");
        if (tile is not null)
        {
            var tx = ParseOptionalFloatAttribute(tile, "tx") ?? 0f;
            var ty = ParseOptionalFloatAttribute(tile, "ty") ?? 0f;
            var sx = ParseTilePercentAttribute(tile, "sx");
            var sy = ParseTilePercentAttribute(tile, "sy");

            var scaleX = sx * EmuPerPixelAt96Dpi;
            var scaleY = sy * EmuPerPixelAt96Dpi;
            return new Matrix3x2(scaleX, 0f, 0f, scaleY, tx, ty);
        }

        var fillRect = blipFillElement.Element(DrawingNamespace + "stretch")?.Element(DrawingNamespace + "fillRect");
        var left = fillRect is null ? 0f : ParseSrcRectEdge(fillRect, "l");
        var top = fillRect is null ? 0f : ParseSrcRectEdge(fillRect, "t");
        var right = fillRect is null ? 0f : ParseSrcRectEdge(fillRect, "r");
        var bottom = fillRect is null ? 0f : ParseSrcRectEdge(fillRect, "b");

        var hSpan = 1f - left - right;
        if (!float.IsFinite(hSpan) || hSpan <= 0f)
        {
            left = 0f;
            hSpan = 1f;
        }

        var vSpan = 1f - top - bottom;
        if (!float.IsFinite(vSpan) || vSpan <= 0f)
        {
            top = 0f;
            vSpan = 1f;
        }

        var stretchScaleX = widthEmu / (hSpan * image.Width);
        var stretchScaleY = heightEmu / (vSpan * image.Height);
        var translateX = -left * widthEmu / hSpan;
        var translateY = -top * heightEmu / vSpan;
        return new Matrix3x2(stretchScaleX, 0f, 0f, stretchScaleY, translateX, translateY);
    }

    /// <summary>
    ///     Parses an <c>&lt;a:tile&gt;</c> element's optional <c>sx</c>/<c>sy</c> 1/100000-of-a-
    ///     percent scale attribute into a <c>[0,+inf)</c>-scaled fraction, defensively falling back
    ///     to <c>1f</c> (100%) when the attribute is absent, non-numeric, non-finite, or
    ///     non-positive - a malformed or degenerate tile scale must not silently produce a
    ///     zero-sized or non-finite <see cref="Drawing.TilePaint"/> step.
    /// </summary>
    private static float ParseTilePercentAttribute(XElement tileElement, string attributeName)
    {
        var value = (string?)tileElement.Attribute(attributeName);
        if (value is null)
        {
            return 1f;
        }

        if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) ||
            !float.IsFinite(parsed) || parsed <= 0f)
        {
            return 1f;
        }

        return parsed / 100000f;
    }

    /// <summary>
    ///     Parses an <c>&lt;a:tile&gt;</c> element's optional <c>tx</c>/<c>ty</c> EMU-offset
    ///     attribute, returning <see langword="null"/> when absent.
    /// </summary>
    /// <exception cref="InvalidDataException">
    ///     Thrown when the attribute is present but not a valid, finite number.
    /// </exception>
    private static float? ParseOptionalFloatAttribute(XElement element, string attributeName)
    {
        var value = (string?)element.Attribute(attributeName);
        if (value is null)
        {
            return null;
        }

        if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
        {
            throw new InvalidDataException(
                $"An <a:tile> element has a non-numeric '{attributeName}' attribute value '{value}'.");
        }

        if (!float.IsFinite(parsed))
        {
            throw new InvalidDataException(
                $"An <a:tile> element has a non-finite '{attributeName}' attribute value '{value}'.");
        }

        return parsed;
    }

    /// <summary>
    ///     Resolves a <c>&lt;p:pic&gt;</c> picture shape's own <c>&lt;p:spPr&gt;</c> clip geometry -
    ///     its <c>&lt;a:prstGeom&gt;</c> or <c>&lt;a:custGeom&gt;</c> child - into a
    ///     <see cref="Path"/> sized to the picture's own local <c>(0,0)</c>-<c>(widthEmu,
    ///     heightEmu)</c> coordinate space, reusing the exact same preset/custom-geometry dispatch
    ///     <see cref="ResolveShapeGeometry"/> already uses for an ordinary auto-shape
    ///     (<see cref="PptxPresetGeometry.Build"/>/<see cref="ResolveCustomGeometry"/>) - this is a
    ///     thin, picture-specific wrapper around that identical dispatch, not a second implementation.
    /// </summary>
    /// <param name="spPrElement">The picture's own <c>&lt;p:spPr&gt;</c> element.</param>
    /// <param name="widthEmu">The picture's own declared width, in EMU (<see cref="PptxShapeFrame.WidthEmu"/>).</param>
    /// <param name="heightEmu">The picture's own declared height, in EMU (<see cref="PptxShapeFrame.HeightEmu"/>).</param>
    /// <returns>
    ///     <see langword="null"/> (meaning "no clip - paint the full bounding-box rectangle",
    ///     preserving this package's original, pre-fix behavior) when <paramref name="spPrElement"/>
    ///     declares neither <c>&lt;a:prstGeom&gt;</c> nor <c>&lt;a:custGeom&gt;</c> at all, or when
    ///     it declares <c>&lt;a:prstGeom prst="rect"&gt;</c> (an explicit full-rectangle preset
    ///     resolves to the same full bounding-box rectangle a "no clip" paint already produces, so
    ///     clipping to it would be a pure no-op); otherwise the resolved, shape-local
    ///     <see cref="Path"/> to clip the picture's painted image to.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="spPrElement"/> is null.</exception>
    /// <exception cref="InvalidDataException">
    ///     Thrown when a present <c>&lt;a:prstGeom&gt;</c> element has no <c>prst</c> attribute -
    ///     mirrors <see cref="ResolveShapeGeometry"/>'s identical check for an auto-shape.
    /// </exception>
    /// <exception cref="PptxUnsupportedFeatureException">
    ///     Thrown when <c>&lt;a:prstGeom&gt;</c> names a preset this phase does not support - see
    ///     <see cref="PptxPresetGeometry.Build"/>. Propagated unchanged, exactly as it already
    ///     propagates for an auto-shape with the same unsupported preset name.
    /// </exception>
    /// <remarks>
    ///     Unlike <see cref="ResolveShapeGeometry"/> (which always resolves some geometry or
    ///     throws for a shape with neither <c>&lt;a:prstGeom&gt;</c> nor <c>&lt;a:custGeom&gt;</c>
    ///     at all), this method tolerates "no geometry at all" by returning <see langword="null"/>:
    ///     a <c>&lt;p:pic&gt;</c>'s <c>&lt;p:spPr&gt;</c> declaring neither element is a
    ///     schema-valid, historically-unclipped picture, not a malformed document - an auto-shape
    ///     with no resolvable geometry is instead already skipped entirely upstream in
    ///     <c>RenderShape</c>, a different (shape-tree-level, not geometry-resolver-level) point
    ///     of tolerance. <c>&lt;a:custGeom&gt;</c> on a picture is clipped via the same reused
    ///     <see cref="ResolveCustomGeometry"/> resolver (not scoped out), since it costs no
    ///     additional implementation beyond this one dispatch branch.
    /// </remarks>
    internal static Path? ResolvePictureClipPath(XElement spPrElement, float widthEmu, float heightEmu)
    {
        ArgumentNullException.ThrowIfNull(spPrElement);

        var prstGeom = spPrElement.Element(DrawingNamespace + "prstGeom");
        if (prstGeom is not null)
        {
            var prst = (string?)prstGeom.Attribute("prst") ??
                throw new InvalidDataException("An <a:prstGeom> element has no 'prst' attribute.");
            return prst == "rect" ? null : PptxPresetGeometry.Build(prst, widthEmu, heightEmu);
        }

        var custGeom = spPrElement.Element(DrawingNamespace + "custGeom");
        return custGeom is not null ? ResolveCustomGeometry(custGeom, widthEmu, heightEmu) : null;
    }

    /// <summary>
    ///     Resolves a <c>&lt;p:pic&gt;</c> picture shape's own <c>&lt;p:spPr&gt;</c> geometry - its
    ///     <c>&lt;a:prstGeom&gt;</c> or <c>&lt;a:custGeom&gt;</c> child - into a <see cref="Path"/>
    ///     ALWAYS representing a concrete, closed boundary suitable for stroke-outlining the
    ///     picture's own <c>&lt;a:ln&gt;</c> (see <c>RenderPicture</c>) - unlike
    ///     <see cref="ResolvePictureClipPath"/>, which deliberately collapses "no geometry at all"
    ///     and "explicit <c>&lt;a:prstGeom prst="rect"&gt;</c>" to <see langword="null"/> ("no clip
    ///     needed", a pure optimization for its own image-content-clipping use case, where a full
    ///     bounding-box rectangle clip is a no-op). A stroke outline has no equivalent "no-op"
    ///     shortcut: an implicit/explicit full-rectangle picture with an <c>&lt;a:ln&gt;</c> must
    ///     still stroke an actual rectangle boundary, exactly as an ordinary <c>&lt;p:sp&gt;</c>
    ///     auto-shape with an implicit/explicit <c>rect</c> preset already does via
    ///     <see cref="ResolveShapeGeometry"/> - so this method always returns a real path, reusing
    ///     the identical preset/custom-geometry dispatch (<see cref="PptxPresetGeometry.Build"/>/
    ///     <see cref="ResolveCustomGeometry"/>) <see cref="ResolvePictureClipPath"/> itself already
    ///     reuses, rather than reimplementing it.
    /// </summary>
    /// <param name="spPrElement">The picture's own <c>&lt;p:spPr&gt;</c> element.</param>
    /// <param name="widthEmu">The picture's own declared width, in EMU (<see cref="PptxShapeFrame.WidthEmu"/>).</param>
    /// <param name="heightEmu">The picture's own declared height, in EMU (<see cref="PptxShapeFrame.HeightEmu"/>).</param>
    /// <returns>
    ///     The resolved, shape-local <see cref="Path"/> to stroke: the resolved preset/custom
    ///     geometry when <paramref name="spPrElement"/> declares either, or the implicit full
    ///     bounding-box rectangle (<c>PptxPresetGeometry.Build("rect", widthEmu, heightEmu)</c>)
    ///     when it declares neither - never <see langword="null"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="spPrElement"/> is null.</exception>
    /// <exception cref="InvalidDataException">
    ///     Thrown when a present <c>&lt;a:prstGeom&gt;</c> element has no <c>prst</c> attribute -
    ///     mirrors <see cref="ResolvePictureClipPath"/>'s/<see cref="ResolveShapeGeometry"/>'s
    ///     identical check for an auto-shape.
    /// </exception>
    /// <exception cref="PptxUnsupportedFeatureException">
    ///     Thrown when <c>&lt;a:prstGeom&gt;</c> names a preset this phase does not support - see
    ///     <see cref="PptxPresetGeometry.Build"/>. Propagated unchanged, exactly as it already
    ///     propagates for an auto-shape or for <see cref="ResolvePictureClipPath"/> with the same
    ///     unsupported preset name.
    /// </exception>
    internal static Path ResolvePictureGeometryPath(XElement spPrElement, float widthEmu, float heightEmu)
    {
        ArgumentNullException.ThrowIfNull(spPrElement);

        var prstGeom = spPrElement.Element(DrawingNamespace + "prstGeom");
        if (prstGeom is not null)
        {
            var prst = (string?)prstGeom.Attribute("prst") ??
                throw new InvalidDataException("An <a:prstGeom> element has no 'prst' attribute.");
            return PptxPresetGeometry.Build(prst, widthEmu, heightEmu);
        }

        var custGeom = spPrElement.Element(DrawingNamespace + "custGeom");
        if (custGeom is not null)
        {
            return ResolveCustomGeometry(custGeom, widthEmu, heightEmu);
        }

        // Neither geometry child is present: an implicit full-rectangle boundary - the same
        // bounding-box footprint an unclipped picture already paints its image content into -
        // so an <a:ln> on a geometry-less picture still strokes a complete, closed rectangle
        // rather than being silently dropped.
        return PptxPresetGeometry.Build("rect", widthEmu, heightEmu);
    }

    /// <summary>
    ///     Builds the per-pixel clip-coverage mask for a picture, or returns <see langword="null"/> when
    ///     the picture has no clip path.
    /// </summary>
    private static Surface? BuildClipMask(Path? clipPath, Surface surface, Matrix3x2 shapeToSurfaceTransform)
    {
        if (clipPath is null)
        {
            return null;
        }

        var clipMask = new Surface(surface.Width, surface.Height);
        PathFiller.Fill(clipMask, clipPath.Transform(shapeToSurfaceTransform), new Rgba32(255, 255, 255, 255));
        return clipMask;
    }

    /// <summary>
    ///     Composites a decoded picture <paramref name="image"/> onto <paramref name="surface"/>,
    ///     mapping its (optionally <paramref name="srcRect"/>-cropped) unit square through a
    ///     <c>CreateScale(widthEmu, heightEmu) * shapeToSurfaceTransform</c> transform and
    ///     smoothly resampling the source for every destination pixel in the transformed
    ///     footprint's device-space bounding box: an axis-aligned picture is resampled once
    ///     (<see cref="ResamplingMode.Auto"/>: area averaging when shrunk, Catmull-Rom bicubic when
    ///     enlarged) to the exact device rectangle it covers, while a rotated or skewed picture
    ///     inverse-maps each destination pixel and samples a prefiltered source bilinearly -
    ///     mirroring
    ///     <c>DemaConsulting.CanvasNet.Pdf</c>'s <c>PdfDocument.Images.cs</c>'s own
    ///     <c>CompositeImageOntoSurface</c> approach, with one
    ///     deliberate difference: <strong>no <c>(1 - v)</c> row flip</strong> is applied, because
    ///     (unlike PDF's own y-up image-space convention) this package's shape-local/surface space
    ///     is already y-down (see <c>PaintTextLayout</c>'s own documented y-down convention) -
    ///     image row <c>0</c> is already the image's own top row in this same y-down sense, so no
    ///     flip is needed to land it at the shape's own top edge. Each sampled source pixel is
    ///     alpha-blended "over" the existing destination pixel via
    ///     <see cref="Rgba32.CompositeOver"/> (standard Porter-Duff "over" compositing), exactly
    ///     matching <c>CompositeImageOntoSurface</c>'s own per-pixel blending - not overwritten
    ///     outright - so a source pixel with a non-opaque (including fully transparent) alpha
    ///     channel lets the existing destination content show through correctly instead of being
    ///     replaced by whatever RGB value happens to be stored alongside that transparent alpha.
    /// </summary>
    /// <param name="surface">The destination surface to paint onto.</param>
    /// <param name="image">The already fully decoded source image (see <see cref="ResolvePictureSurface"/>).</param>
    /// <param name="srcRect">
    ///     The resolved <c>&lt;a:srcRect&gt;</c> crop (see <see cref="ResolveSrcRect"/>), or
    ///     <see langword="null"/> for "no crop" (the whole source image is sampled).
    /// </param>
    /// <param name="shapeToSurfaceTransform">
    ///     The transform mapping the owning shape's own local <c>(0,0)</c>-<c>(widthEmu,
    ///     heightEmu)</c> coordinate space into surface pixel space (the shape's own
    ///     <see cref="PptxShapeFrame.Transform"/>, or a further group-composed transform).
    /// </param>
    /// <param name="widthEmu">The owning shape's own declared width, in EMU (<see cref="PptxShapeFrame.WidthEmu"/>).</param>
    /// <param name="heightEmu">The owning shape's own declared height, in EMU (<see cref="PptxShapeFrame.HeightEmu"/>).</param>
    /// <param name="clipPath">
    ///     The picture's own resolved, shape-local clip geometry (see
    ///     <see cref="ResolvePictureClipPath"/>), or <see langword="null"/> (the default) to paint
    ///     the full bounding-box rectangle unclipped - this package's original behavior. When
    ///     non-null, <paramref name="clipPath"/> is transformed by <paramref name="shapeToSurfaceTransform"/>
    ///     (the same transform <see cref="ResolvePictureClipPath"/>'s caller already uses to place
    ///     the picture itself) and filled as an opaque white mask onto a fresh, same-size,
    ///     transparent <see cref="Surface"/> via <see cref="PathFiller.Fill(Surface, Path, Rgba32, FillRule, float)"/>
    ///     (reusing the exact same anti-aliased path-fill rasterizer every shape/table fill in
    ///     this codebase already uses, rather than inventing a new clip primitive); each sampled
    ///     source pixel's own alpha channel is then scaled by that mask pixel's alpha (<c>0</c>
    ///     outside the clip geometry, <c>255</c> fully inside it, an anti-aliased in-between value
    ///     exactly on its edge) before compositing via <see cref="Rgba32.CompositeOver"/>.
    /// </param>
    /// <param name="opacity">
    ///     The picture-wide opacity in <c>[0,1]</c> (an <c>&lt;a:alphaModFix amt="..."/&gt;</c>
    ///     fixed alpha - see <see cref="ResolvePictureOpacity"/>) multiplied into every composited
    ///     pixel's alpha; <c>1</c> (the default) paints the image unchanged.
    /// </param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="surface"/> or <paramref name="image"/> is null.</exception>
    /// <remarks>
    ///     A non-invertible (degenerate, zero-area) composed transform silently paints nothing,
    ///     rather than throwing - mirroring <c>CompositeImageOntoSurface</c>'s own documented
    ///     degenerate-transform behavior.
    /// </remarks>
    internal static void PaintPicture(
        Surface surface,
        Surface image,
        PptxSrcRect? srcRect,
        Matrix3x2 shapeToSurfaceTransform,
        float widthEmu,
        float heightEmu,
        Path? clipPath = null,
        float opacity = 1f)
    {
        ArgumentNullException.ThrowIfNull(surface);
        ArgumentNullException.ThrowIfNull(image);

        if (opacity <= 0f)
        {
            return;
        }

        var unitToSurface = Matrix3x2.CreateScale(widthEmu, heightEmu) * shapeToSurfaceTransform;
        if (!Matrix3x2.Invert(unitToSurface, out var surfaceToUnit))
        {
            return;
        }

        var corner00 = Vector2.Transform(new Vector2(0, 0), unitToSurface);
        var corner10 = Vector2.Transform(new Vector2(1, 0), unitToSurface);
        var corner01 = Vector2.Transform(new Vector2(0, 1), unitToSurface);
        var corner11 = Vector2.Transform(new Vector2(1, 1), unitToSurface);

        var minX = MathF.Min(MathF.Min(corner00.X, corner10.X), MathF.Min(corner01.X, corner11.X));
        var maxX = MathF.Max(MathF.Max(corner00.X, corner10.X), MathF.Max(corner01.X, corner11.X));
        var minY = MathF.Min(MathF.Min(corner00.Y, corner10.Y), MathF.Min(corner01.Y, corner11.Y));
        var maxY = MathF.Max(MathF.Max(corner00.Y, corner10.Y), MathF.Max(corner01.Y, corner11.Y));

        var startX = Math.Max(0, (int)MathF.Floor(minX));
        var endX = Math.Min(surface.Width - 1, (int)MathF.Ceiling(maxX));
        var startY = Math.Max(0, (int)MathF.Floor(minY));
        var endY = Math.Min(surface.Height - 1, (int)MathF.Ceiling(maxY));

        // Build the clip-coverage mask (see this method's own <paramref name="clipPath"/> remarks)
        // once, up front, rather than per-pixel.
        using var clipMask = BuildClipMask(clipPath, surface, shapeToSurfaceTransform);

        // Axis-aligned pictures (the overwhelmingly common case) are resampled once to the exact
        // device-pixel rectangle they cover and composited 1:1; the srcRect crop becomes part of
        // the pixel-to-device mapping.
        var crop = ComputeCropWindow(srcRect, image);
        var cropped = crop.WindowWidth == image.Width && crop.WindowHeight == image.Height
            ? null
            : image.Crop(crop.WindowX0, crop.WindowY0, crop.WindowWidth, crop.WindowHeight);
        var source = cropped ?? image;
        using var croppedOwner = cropped;

        // Maps a source-window pixel to the unit square: add the window origin, subtract the crop origin, divide by the crop size
        var pixelToUnit = new Matrix3x2(
            (float)(1.0 / crop.CropWidthPx), 0f,
            0f, (float)(1.0 / crop.CropHeightPx),
            (float)((crop.WindowX0 - crop.CropLeftPx) / crop.CropWidthPx), (float)((crop.WindowY0 - crop.CropTopPx) / crop.CropHeightPx));
        var pixelToSurface = pixelToUnit * unitToSurface;
        // A crop reaching beyond the image (negative srcRect edges) must replicate the edge pixels
        // across the overhang, which the edge-clamped inverse-mapped path below does and the
        // window-only resample would not (it would leave the overhang transparent).
        var cropOverhangs = crop.CropLeftPx < 0 || crop.CropTopPx < 0
            || crop.CropLeftPx + crop.CropWidthPx > image.Width + 1e-6
            || crop.CropTopPx + crop.CropHeightPx > image.Height + 1e-6;
        if (!cropOverhangs
            && SurfaceResampler.TryResampleToDevice(source, pixelToSurface, surface.Width, surface.Height, ResamplingMode.Auto, out var window, out var origin))
        {
            using (window)
            {
                if (window is not null)
                {
                    CompositeWindow(surface, window, origin.X, origin.Y, clipMask, surfaceToUnit, opacity);
                }
            }

            return;
        }

        // Rotated or skewed pictures: inverse-map each destination pixel and sample the
        // source window (prefiltered when shrinking) bilinearly.
        PaintInverseMapped(surface, source, pixelToSurface, surfaceToUnit, clipMask, crop, (startX, endX, startY, endY), opacity);
    }

    /// <summary>The srcRect crop and the whole-pixel source window containing it, in source-image pixels.</summary>
    /// <param name="CropLeftPx">The crop's left edge.</param>
    /// <param name="CropTopPx">The crop's top edge.</param>
    /// <param name="CropWidthPx">The crop's width.</param>
    /// <param name="CropHeightPx">The crop's height.</param>
    /// <param name="WindowX0">The window's left pixel.</param>
    /// <param name="WindowY0">The window's top pixel.</param>
    /// <param name="WindowWidth">The window's width.</param>
    /// <param name="WindowHeight">The window's height.</param>
    private readonly record struct CropWindow(
        double CropLeftPx,
        double CropTopPx,
        double CropWidthPx,
        double CropHeightPx,
        int WindowX0,
        int WindowY0,
        int WindowWidth,
        int WindowHeight);

    /// <summary>
    ///     Resolves the srcRect crop in source-image pixels, together with the smallest
    ///     whole-pixel window containing it.
    /// </summary>
    /// <param name="srcRect">The picture's source crop, or <see langword="null"/> for none.</param>
    /// <param name="image">The decoded source image.</param>
    /// <returns>The crop and its containing window.</returns>
    private static CropWindow ComputeCropWindow(PptxSrcRect? srcRect, Surface image)
    {
        var left = srcRect?.Left ?? 0f;
        var top = srcRect?.Top ?? 0f;
        var right = srcRect?.Right ?? 0f;
        var bottom = srcRect?.Bottom ?? 0f;

        // The fraction math is done in double: float rounding (e.g. 0.6f) can push an exact
        // integer pixel boundary a hair past the integer and pull in a whole excluded column.
        var cropWidth = Math.Max(1e-6, 1.0 - left - right);
        var cropHeight = Math.Max(1e-6, 1.0 - top - bottom);

        // The srcRect crop must be isolated from the rest of the image. Otherwise the bicubic or
        // area kernel reads adjacent pixels outside the crop and they bleed into its edge.
        // So first cut the smallest whole-pixel window containing the crop, and the resampler
        // folds taps beyond that window into the window's own edge pixels.
        var cropLeftPx = (double)left * image.Width;
        var cropTopPx = (double)top * image.Height;
        var cropWidthPx = cropWidth * image.Width;
        var cropHeightPx = cropHeight * image.Height;

        // Values within 1e-4 px of an integer are snapped to it so a boundary that is integral
        // up to float parse error never includes a source column/row that is entirely outside.
        static double Snap(double v)
        {
            var nearest = Math.Round(v);
            return Math.Abs(v - nearest) < 1e-4 ? nearest : v;
        }

        var windowX0 = Math.Clamp((int)Math.Floor(Snap(cropLeftPx)), 0, image.Width - 1);
        var windowY0 = Math.Clamp((int)Math.Floor(Snap(cropTopPx)), 0, image.Height - 1);
        var windowX1 = Math.Clamp((int)Math.Ceiling(Snap(cropLeftPx + cropWidthPx)) - 1, windowX0, image.Width - 1);
        var windowY1 = Math.Clamp((int)Math.Ceiling(Snap(cropTopPx + cropHeightPx)) - 1, windowY0, image.Height - 1);
        return new CropWindow(
            cropLeftPx, cropTopPx, cropWidthPx, cropHeightPx,
            windowX0, windowY0, windowX1 - windowX0 + 1, windowY1 - windowY0 + 1);
    }

    /// <summary>
    ///     Paints a rotated or skewed picture by inverse-mapping each destination pixel in
    ///     <paramref name="bounds"/> and sampling the source window (prefiltered when shrinking)
    ///     bilinearly.
    /// </summary>
    /// <param name="surface">The destination surface.</param>
    /// <param name="source">The source window surface.</param>
    /// <param name="pixelToSurface">Maps a source-window pixel to the destination surface.</param>
    /// <param name="surfaceToUnit">Maps a destination pixel to the picture's unit square.</param>
    /// <param name="clipMask">The optional clip-coverage mask.</param>
    /// <param name="crop">The srcRect crop and its source window.</param>
    /// <param name="bounds">The inclusive destination pixel bounds to visit.</param>
    /// <param name="opacity">The picture-wide opacity in <c>[0,1]</c>.</param>
    private static void PaintInverseMapped(
        Surface surface,
        Surface source,
        Matrix3x2 pixelToSurface,
        Matrix3x2 surfaceToUnit,
        Surface? clipMask,
        CropWindow crop,
        (int StartX, int EndX, int StartY, int EndY) bounds,
        float opacity)
    {
        var prefiltered = SurfaceResampler.Prefilter(source, pixelToSurface, out _, out var factorX, out var factorY);
        using (ReferenceEquals(prefiltered, source) ? null : prefiltered)
        {
            for (var y = bounds.StartY; y <= bounds.EndY; y++)
            {
                for (var x = bounds.StartX; x <= bounds.EndX; x++)
                {
                    var devicePoint = new Vector2(x + 0.5f, y + 0.5f);
                    var unitPoint = Vector2.Transform(devicePoint, surfaceToUnit);
                    var u = unitPoint.X;
                    var v = unitPoint.Y;
                    if (u < 0 || u >= 1 || v < 0 || v >= 1)
                    {
                        continue;
                    }

                    var maskAlpha = ApplyOpacity(clipMask is null ? (byte)255 : clipMask[x, y].A, opacity);
                    if (maskAlpha == 0)
                    {
                        continue;
                    }

                    // Remap the unit-square sample point through the srcRect crop; no (1 - v) flip
                    var imageX = (float)(crop.CropLeftPx - crop.WindowX0 + (u * crop.CropWidthPx));
                    var imageY = (float)(crop.CropTopPx - crop.WindowY0 + (v * crop.CropHeightPx));
                    var sourcePixel = SurfaceResampler.SampleBilinearReduced(prefiltered, imageX, imageY, factorX, factorY, source.Width, source.Height);
                    surface[x, y] = Rgba32.CompositeOver(surface[x, y], ScaleAlpha(sourcePixel, maskAlpha));
                }
            }
        }
    }

    /// <summary>
    ///     Composites a device-aligned resampled picture window onto <paramref name="surface"/>
    ///     one pixel at a time (Porter-Duff "over"), scaling alpha by the optional clip mask.
    ///     Pixels whose centers fall outside the picture's unit-square footprint (the window may
    ///     include whole border source pixels beyond a fractional crop) are skipped.
    /// </summary>
    private static void CompositeWindow(
        Surface surface, Surface window, int originX, int originY, Surface? clipMask, Matrix3x2 surfaceToUnit, float opacity)
    {
        for (var y = 0; y < window.Height; y++)
        {
            for (var x = 0; x < window.Width; x++)
            {
                var dx = originX + x;
                var dy = originY + y;
                var unitPoint = Vector2.Transform(new Vector2(dx + 0.5f, dy + 0.5f), surfaceToUnit);
                if (unitPoint.X < 0 || unitPoint.X >= 1 || unitPoint.Y < 0 || unitPoint.Y >= 1)
                {
                    continue;
                }

                var maskAlpha = ApplyOpacity(clipMask is null ? (byte)255 : clipMask[dx, dy].A, opacity);
                if (maskAlpha == 0)
                {
                    continue;
                }

                surface[dx, dy] = Rgba32.CompositeOver(surface[dx, dy], ScaleAlpha(window[x, y], maskAlpha));
            }
        }
    }

    /// <summary>Scales a clip-mask alpha by the picture-wide <paramref name="opacity"/>.</summary>
    private static byte ApplyOpacity(byte maskAlpha, float opacity) =>
        opacity >= 1f ? maskAlpha : (byte)Math.Clamp(MathF.Round(maskAlpha * opacity), 0, 255);

    /// <summary>Scales a pixel's alpha by <paramref name="maskAlpha"/> / 255.</summary>
    private static Rgba32 ScaleAlpha(Rgba32 pixel, byte maskAlpha) =>
        maskAlpha == 255
            ? pixel
            : new Rgba32(pixel.R, pixel.G, pixel.B, (byte)Math.Clamp(MathF.Round(pixel.A * (maskAlpha / 255f)), 0, 255));
}
