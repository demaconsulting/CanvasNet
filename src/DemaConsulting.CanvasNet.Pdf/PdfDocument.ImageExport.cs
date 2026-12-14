using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using Kit = DemaConsulting.PdfKit;
using KitObjects = DemaConsulting.PdfKit.Objects;

namespace DemaConsulting.CanvasNet.Pdf;

/// <summary>
///     The decode-for-export side of the image pipeline: the same sample decoding, color conversion and soft-mask
///     machinery the renderer paints images with (<c>PdfDocument.Images.cs</c>), driven by <see cref="PdfImageDecoder"/>
///     on a host instance (see <see cref="CreateImageHost"/>) to produce one image as an RGBA surface, with stencil
///     masks, explicit masks and <c>/Matte</c> handled and every lossy step reported.
/// </summary>
public sealed partial class PdfDocument
{
    /// <summary>
    ///     The settings and the report of one image decode for export: the limits to honor, whether masks apply, and the
    ///     conversions the pipeline reports back. Created per decode; never shared.
    /// </summary>
    /// <param name="maxPixels">The largest pixel count a decoded image or mask may have.</param>
    /// <param name="applyMasks">Whether soft masks, explicit masks, color-key masks and JPX opacity channels become alpha.</param>
    /// <param name="cancellation">The token observed between the stages of the decode.</param>
    /// <param name="checkpoint">An action invoked just before each cancellation check (a test seam), or <see langword="null"/>.</param>
    internal sealed class ImageExportContext(
        long maxPixels, bool applyMasks, CancellationToken cancellation, Action? checkpoint = null)
    {
        private readonly List<PdfImageConversion> _conversions = [];

        /// <summary>Gets the largest pixel count a decoded image or mask may have.</summary>
        internal long MaxPixels { get; } = maxPixels;

        /// <summary>Gets a value indicating whether masks become alpha.</summary>
        internal bool ApplyMasks { get; } = applyMasks;

        /// <summary>Gets the token observed between the stages of the decode.</summary>
        internal CancellationToken Cancellation { get; } = cancellation;

        /// <summary>Gets the conversions reported so far, in the order they were reported, each code once.</summary>
        internal IReadOnlyList<PdfImageConversion> Conversions => _conversions;

        /// <summary>Gets the color space of the image proper (not of a mask), once the pipeline has resolved it.</summary>
        internal PdfColorSpace? ColorSpace { get; private set; }

        /// <summary>Creates the context for decoding a mask of the image: same limits and token, no masks, own report.</summary>
        internal ImageExportContext ForMask() => new(MaxPixels, applyMasks: false, Cancellation, checkpoint);

        /// <summary>Throws <see cref="OperationCanceledException"/> when cancellation has been requested.</summary>
        internal void ThrowIfCancelled()
        {
            checkpoint?.Invoke();
            Cancellation.ThrowIfCancellationRequested();
        }

        /// <summary>Reports a conversion unless one with the same code is already reported.</summary>
        /// <param name="code">The stable code.</param>
        /// <param name="text">The plain-language description.</param>
        internal void Add(string code, string text)
        {
            if (!_conversions.Exists(c => c.Code == code))
            {
                _conversions.Add(new PdfImageConversion(code, text));
            }
        }

        /// <summary>
        ///     Throws when an image of this size exceeds the limits, before anything of that size is allocated.
        /// </summary>
        /// <param name="width">The width in pixels.</param>
        /// <param name="height">The height in pixels.</param>
        /// <exception cref="PdfImageTooLargeException">The image is wider or taller than a surface can be, or has more pixels than <see cref="MaxPixels"/>.</exception>
        internal void CheckSize(long width, long height)
        {
            if (width > Surface.MaxDimension || height > Surface.MaxDimension || width * height > MaxPixels)
            {
                throw new PdfImageTooLargeException(
                    $"The image is {width} x {height} pixels; the limit is {MaxPixels} pixels and {Surface.MaxDimension} pixels on a side.");
            }
        }

        /// <summary>
        ///     Records the color space the image proper is converted from and the conversion it implies, if any.
        /// </summary>
        /// <param name="colorSpace">The resolved color space.</param>
        internal void ObserveColorSpace(PdfColorSpace colorSpace)
        {
            ColorSpace ??= colorSpace;
            for (var space = colorSpace; space is not null; space = space.Kind == PdfColorSpace.Family.Indexed ? space.IndexedBase : null)
            {
                switch (space.Kind)
                {
                    case PdfColorSpace.Family.DeviceCMYK:
                        Add("cmyk-to-rgb", "CMYK converted to RGB");
                        break;
                    case PdfColorSpace.Family.CalGray or PdfColorSpace.Family.CalRGB or PdfColorSpace.Family.Lab:
                        Add("cie-to-srgb", "CIE-based color converted to sRGB");
                        break;
                    case PdfColorSpace.Family.Separation or PdfColorSpace.Family.DeviceN:
                        Add("tint-transform-to-rgb", "Separation or DeviceN color converted to RGB through its tint transform");
                        break;
                }
            }
        }

        /// <summary>Records that samples of <paramref name="bitsPerComponent"/> bits are reduced to the 8 bits of a surface, when they are wider.</summary>
        /// <param name="bitsPerComponent">The bit depth of the image's samples.</param>
        internal void ObserveBitDepth(int bitsPerComponent)
        {
            if (bitsPerComponent > 8)
            {
                Add("bit-depth-reduced", $"{bitsPerComponent}-bit samples reduced to 8 bits");
            }
        }
    }

    /// <summary>
    ///     Signals that an image is larger than the limits of <see cref="PdfImageDecodeOptions"/> and the surface size
    ///     allow; <see cref="PdfImageDecoder"/> reports it as <see cref="PdfImageDecodeStatus.TooLarge"/>.
    /// </summary>
    internal sealed class PdfImageTooLargeException(string message) : InvalidOperationException(message);

    /// <summary>
    ///     Bridges an image PdfKit lists into the pipeline's object model: the image dictionary (an XObject's or an
    ///     inline image's expanded one) as a stream whose data is what PdfKit left after removing every filter but the
    ///     image codecs. Named color spaces then resolve against <paramref name="resources"/>.
    /// </summary>
    /// <param name="dictionary">The image dictionary.</param>
    /// <param name="decoded">The image data decoded up to its first image compression filter.</param>
    /// <param name="resources">The resources of the content the image came from, or <see langword="null"/> when it has none.</param>
    /// <returns>The bridged image stream.</returns>
    internal PdfObject BridgeImage(
        KitObjects.PdfDictionary dictionary, KitObjects.PdfStreamDecodeResult decoded, KitObjects.PdfDictionary? resources)
    {
        _resources = resources is null ? null : ToCn(resources);
        var bridged = PdfObject.FromStream(ToCnEntries(dictionary));
        ApplyImageDecodeResult(bridged, decoded);
        return bridged;
    }

    /// <summary>
    ///     Decodes a bridged image into an RGBA surface the way it would look when drawn at its own size: samples
    ///     decoded and converted to sRGB, then masks applied as alpha. Everything this loses or approximates is added to
    ///     <paramref name="export"/>.
    /// </summary>
    /// <param name="image">The bridged image stream (see <see cref="BridgeImage"/>).</param>
    /// <param name="export">The limits, token and report of this decode.</param>
    /// <returns>
    ///     The image. A stencil mask (<c>/ImageMask true</c>) is black where it paints and fully transparent elsewhere;
    ///     any other image is opaque unless a mask applies. The caller owns the surface.
    /// </returns>
    /// <exception cref="PdfImageTooLargeException">The image or one of its masks is larger than the limits allow.</exception>
    /// <exception cref="InvalidDataException">The image cannot be read.</exception>
    /// <exception cref="UnsupportedImageFeatureException">The image uses a feature the pipeline does not support.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    internal Surface DecodeImageForExport(PdfObject image, ImageExportContext export)
    {
        export.ThrowIfCancelled();
        CheckDeclaredSize(image, export);
        if (GetBoolEntry(image, "ImageMask", false))
        {
            var stencil = DecodeStencilSurface(image, export);
            export.Add("stencil-drawn-black", "Stencil mask drawn in black on a transparent background");
            return stencil;
        }

        var decoded = DecodeImageSamples(image, export);
        var surface = decoded.Surface;
        try
        {
            export.CheckSize(surface.Width, surface.Height);
            export.ThrowIfCancelled();
            if (export.ApplyMasks)
            {
                ApplyExportMasks(surface, image, export);
            }

            return surface;
        }
        catch
        {
            surface.Dispose();
            throw;
        }
    }

    /// <summary>Checks the declared <c>/Width</c> and <c>/Height</c> against the limits when both are usable.</summary>
    private void CheckDeclaredSize(PdfObject image, ImageExportContext export)
    {
        var width = RequireIntEntry(image, "Width");
        var height = RequireIntEntry(image, "Height");
        if (width > 0 && height > 0)
        {
            export.CheckSize(width, height);
        }
    }

    /// <summary>
    ///     Decodes a stencil mask (an <c>/ImageMask true</c> image, or an explicit <c>/Mask</c> stream) to an RGBA
    ///     surface: black and opaque where the mask paints, fully transparent elsewhere. A sample paints when it is
    ///     <c>0</c> under the default <c>/Decode [0 1]</c>, and <c>1</c> under <c>[1 0]</c>.
    /// </summary>
    private Surface DecodeStencilSurface(PdfObject stencil, ImageExportContext export)
    {
        // A stencil is a 1-bit gray image: the pipeline's gray path (with /Decode, and CCITT or Flate data) applies as is
        var entries = new Dictionary<string, PdfObject>(stencil.Entries)
        {
            ["ColorSpace"] = PdfObject.FromName("DeviceGray"),
            ["BitsPerComponent"] = PdfObject.FromNumber(1),
        };
        entries.Remove("SMask");
        entries.Remove("Mask");
        var gray = PdfObject.FromStream(entries);
        gray.KitStream = stencil.KitStream;
        gray.KitData = stencil.KitData;

        var surface = DecodeImageSamples(gray, export).Surface;
        try
        {
            export.CheckSize(surface.Width, surface.Height);
            for (var y = 0; y < surface.Height; y++)
            {
                for (var x = 0; x < surface.Width; x++)
                {
                    surface[x, y] = surface[x, y].R == 0 ? new Rgba32(0, 0, 0, 255) : new Rgba32(0, 0, 0, 0);
                }
            }

            return surface;
        }
        catch
        {
            surface.Dispose();
            throw;
        }
    }

    /// <summary>
    ///     Applies the image's <c>/SMask</c> (with <c>/Matte</c>) or, when it has none, its explicit <c>/Mask</c> stream
    ///     as alpha. A mask that cannot be read is left out and reported as a conversion; a mask beyond the limits fails
    ///     the decode. The color-key mask and the JPX opacity channel are applied by the sample pipeline itself.
    /// </summary>
    private void ApplyExportMasks(Surface surface, PdfObject image, ImageExportContext export)
    {
        var softMaskEntry = image.Get("SMask");
        var explicitMask = softMaskEntry is null ? image.Get("Mask") : null;
        if (softMaskEntry is null && explicitMask is null)
        {
            return;
        }

        try
        {
            if (softMaskEntry is not null)
            {
                ApplyExportSoftMask(surface, softMaskEntry, export);
            }
            else
            {
                switch (Resolve(explicitMask!))
                {
                    case { Kind: PdfKind.Stream } stencil:
                        ApplyExportStencilMask(surface, stencil, export);
                        break;
                    case { Kind: PdfKind.Array }:
                        // A usable color key was applied by the sample pipeline; a malformed one was not, and says so
                        if (export.ColorSpace is { Kind: not PdfColorSpace.Family.Pattern } space
                            && ResolveColorKeyMask(image, ComponentCount(space)) is null)
                        {
                            throw new InvalidDataException("The /Mask color-key array is malformed.");
                        }

                        break;
                    default:
                        throw new InvalidDataException("/Mask must be a stencil mask stream or a color-key array.");
                }
            }
        }
        catch (Exception ex) when (IsReaderFailure(ex))
        {
            var what = softMaskEntry is not null ? "soft mask" : "mask";
            export.Add(softMaskEntry is not null ? "soft-mask-ignored" : "mask-ignored", $"The {what} could not be read and was ignored: {OneLine(ex.Message)}");
        }
    }

    /// <summary>Applies a soft-mask image as alpha, scaling it to the image's grid and un-premultiplying <c>/Matte</c>.</summary>
    private void ApplyExportSoftMask(Surface surface, PdfObject softMaskEntry, ImageExportContext export)
    {
        var softMask = Resolve(softMaskEntry);
        if (softMask.Kind != PdfKind.Stream || GetNameValue(softMask, "Subtype") != "Image")
        {
            throw new InvalidDataException("Image XObject /SMask must be an image XObject stream.");
        }

        var maskExport = export.ForMask();
        CheckDeclaredSize(softMask, maskExport);
        var mask = DecodeImageSamples(softMask, maskExport);
        using var maskSurface = mask.Surface;
        if (!mask.IsGray)
        {
            throw new InvalidDataException("Image XObject /SMask must be a single-component DeviceGray image.");
        }

        export.CheckSize(maskSurface.Width, maskSurface.Height);
        export.ThrowIfCancelled();
        if (maskSurface.Width != surface.Width || maskSurface.Height != surface.Height)
        {
            export.Add("mask-scaled", "The mask was scaled to the pixel grid of the image");
        }

        ApplySoftMask(surface, maskSurface);
        var matte = ReadMatte(softMask);
        if (matte is not null && export.ColorSpace is { } space
            && space.Kind is not (PdfColorSpace.Family.Indexed or PdfColorSpace.Family.Pattern)
            && ComponentCount(space) == matte.Length)
        {
            UnpremultiplyMatte(surface, ColorFromComponents(space, matte));
            export.Add("matte-removed", "The soft mask's matte color was removed from the image colors");
        }
    }

    /// <summary>Applies an explicit <c>/Mask</c> stencil stream as alpha, scaling it (nearest neighbor) to the image's grid.</summary>
    private void ApplyExportStencilMask(Surface surface, PdfObject stencil, ImageExportContext export)
    {
        var maskExport = export.ForMask();
        CheckDeclaredSize(stencil, maskExport);
        using var mask = DecodeStencilSurface(stencil, maskExport);
        export.ThrowIfCancelled();
        if (mask.Width != surface.Width || mask.Height != surface.Height)
        {
            export.Add("mask-scaled", "The mask was scaled to the pixel grid of the image");
        }

        for (var y = 0; y < surface.Height; y++)
        {
            var maskY = mask.Height == surface.Height ? y : (int)(((y * 2L) + 1) * mask.Height / (2L * surface.Height));
            for (var x = 0; x < surface.Width; x++)
            {
                var maskX = mask.Width == surface.Width ? x : (int)(((x * 2L) + 1) * mask.Width / (2L * surface.Width));
                var pixel = surface[x, y];
                surface[x, y] = new Rgba32(pixel.R, pixel.G, pixel.B, (byte)(((pixel.A * mask[maskX, maskY].A) + 127) / 255));
            }
        }
    }

    /// <summary>Reads a soft mask's <c>/Matte</c> array, or <see langword="null"/> when it is absent or not numbers.</summary>
    private double[]? ReadMatte(PdfObject softMask)
    {
        if (softMask.Get("Matte") is not { } entry || Resolve(entry) is not { Kind: PdfKind.Array } array)
        {
            return null;
        }

        var values = new double[array.Items.Count];
        for (var i = 0; i < values.Length; i++)
        {
            var item = Resolve(array.Items[i]);
            if (item.Kind != PdfKind.Number || !double.IsFinite(item.Number))
            {
                return null;
            }

            values[i] = item.Number;
        }

        return values.Length == 0 ? null : values;
    }

    /// <summary>
    ///     Undoes the premultiplication of a soft-masked image with its matte color (ISO 32000-1 11.6.5.3):
    ///     <c>c = m + (c' - m) / alpha</c> per channel, where <c>m</c> is the matte converted to RGB. Pixels that are
    ///     fully transparent or fully opaque are unchanged.
    /// </summary>
    private static void UnpremultiplyMatte(Surface surface, Rgba32 matte)
    {
        for (var y = 0; y < surface.Height; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                var pixel = surface[x, y];
                if (pixel.A is 0 or 255)
                {
                    continue;
                }

                surface[x, y] = new Rgba32(
                    RestoreChannel(pixel.R, matte.R, pixel.A),
                    RestoreChannel(pixel.G, matte.G, pixel.A),
                    RestoreChannel(pixel.B, matte.B, pixel.A),
                    pixel.A);
            }
        }
    }

    /// <summary>Computes one channel of <see cref="UnpremultiplyMatte"/>.</summary>
    private static byte RestoreChannel(byte value, byte matte, byte alpha) =>
        (byte)Math.Clamp((int)Math.Round(matte + ((value - matte) * 255.0 / alpha)), 0, 255);

    /// <summary>Collapses a message to one line so a caller can print it as is.</summary>
    internal static string OneLine(string message) =>
        string.Join(' ', message.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)).Trim();

    /// <summary>
    ///     Determines the pixels of a decoded gray or RGB JPEG whose components all lie within the inclusive
    ///     <paramref name="ranges"/> of a <c>/Mask</c> color-key array, comparing the samples as they were decoded (before
    ///     <c>/Decode</c> and color conversion).
    /// </summary>
    /// <param name="samples">The interleaved one-byte samples.</param>
    /// <param name="componentCount">The number of components per pixel.</param>
    /// <param name="ranges">The <c>2 x componentCount</c> inclusive <c>[min, max]</c> pairs.</param>
    /// <returns>For each pixel, whether it is masked out.</returns>
    private static bool[] KeyedPixels(byte[] samples, int componentCount, int[] ranges)
    {
        var keyed = new bool[samples.Length / componentCount];
        for (var i = 0; i < keyed.Length; i++)
        {
            var masked = true;
            for (var c = 0; c < componentCount && masked; c++)
            {
                var value = samples[(i * componentCount) + c];
                masked = value >= ranges[2 * c] && value <= ranges[(2 * c) + 1];
            }

            keyed[i] = masked;
        }

        return keyed;
    }

    /// <summary>
    ///     Finishes a decoded gray or RGB JPEG for export: applies the <c>/Mask</c> color key, the <c>/Decode</c> array and,
    ///     when the image's color space is not the device space of the JPEG, the color-space conversion (CIE-based,
    ///     Separation, DeviceN, Indexed), which the renderer's own JPEG path skips.
    /// </summary>
    /// <param name="surface">The decoded JPEG; consumed and disposed when a conversion replaces it.</param>
    /// <param name="stream">The image stream.</param>
    /// <param name="channels">The JPEG's component count, <c>1</c> or <c>3</c>.</param>
    /// <param name="decodeRanges">The resolved <c>/Decode</c> ranges, or <see langword="null"/>.</param>
    /// <param name="export">The settings and report of this decode.</param>
    /// <returns>The finished surface.</returns>
    private Surface FinishDctForExport(
        Surface surface, PdfObject stream, int channels, double[]? decodeRanges, ImageExportContext export)
    {
        var samples = SurfaceToSamples(surface, channels);
        var colorKey = stream.Get("SMask") is null && export.ApplyMasks ? ResolveColorKeyMask(stream, channels) : null;
        var keyed = colorKey is null ? null : KeyedPixels(samples, channels, colorKey);
        if (decodeRanges is not null)
        {
            ApplyDecodeArray(samples, channels, decodeRanges, indexed: false);
        }

        var deviceSpace = channels == 1 ? PdfColorSpace.DeviceGray : PdfColorSpace.DeviceRGB;
        var colorSpaceEntry = stream.Get("ColorSpace");
        var colorSpace = colorSpaceEntry is null ? deviceSpace : ResolveColorSpaceValue(Resolve(colorSpaceEntry));
        var matches = colorSpace.Kind != PdfColorSpace.Family.Pattern && ComponentCount(colorSpace) == channels;
        if (!matches)
        {
            export.Add("jpeg-colorspace-ignored", "The JPEG's own components were used because they do not match /ColorSpace");
            colorSpace = deviceSpace;
        }

        var result = surface;
        if (colorSpace.Kind is PdfColorSpace.Family.DeviceGray or PdfColorSpace.Family.DeviceRGB)
        {
            SamplesToSurface(surface, samples, channels);
        }
        else
        {
            RejectExplicitLabDecode(stream, colorSpace);
            result = ConvertSamplesToSurface(colorSpace, samples, surface.Width, surface.Height, channels);
            surface.Dispose();
        }

        export.ObserveColorSpace(colorSpace);
        if (keyed is not null)
        {
            try
            {
                for (var i = 0; i < keyed.Length; i++)
                {
                    if (keyed[i])
                    {
                        var x = i % result.Width;
                        var y = i / result.Width;
                        var pixel = result[x, y];
                        result[x, y] = new Rgba32(pixel.R, pixel.G, pixel.B, 0);
                    }
                }
            }
            catch
            {
                result.Dispose();
                throw;
            }
        }

        return result;
    }

    /// <summary>
    ///     Reports a <c>/Mask</c> color-key array this export cannot apply (to <c>JPXDecode</c> and <c>CCITTFaxDecode</c>
    ///     data) as a conversion, so the missing transparency is never silent.
    /// </summary>
    private void NoteUnappliedColorKey(PdfObject stream, PdfColorSpace colorSpace, ImageExportContext export)
    {
        if (export.ApplyMasks && stream.Get("SMask") is null && colorSpace.Kind != PdfColorSpace.Family.Pattern
            && ResolveColorKeyMask(stream, ComponentCount(colorSpace)) is not null)
        {
            export.Add("color-key-mask-ignored", "The color-key mask is not applied to this kind of image data");
        }
    }

    /// <summary>
    ///     Maps a PdfKit stream-decoding failure raised outside of bridging to the exception types the pipeline uses,
    ///     so the public decoder treats every reader failure alike.
    /// </summary>
    /// <param name="exception">The PdfKit exception.</param>
    /// <returns>The mapped exception.</returns>
    internal static Exception MapKitImageException(Kit.PdfException exception) => MapKitRenderException(exception);
}
