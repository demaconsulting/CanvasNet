using Kit = DemaConsulting.PdfKit;
using KitObjects = DemaConsulting.PdfKit.Objects;

namespace DemaConsulting.CanvasNet.Pdf;

/// <summary>
///     The render-wide resource budget: PdfKit's limits (<see cref="Kit.PdfInterpreterOptions"/>) bound one
///     interpreter run, and a tiling cell or a soft-mask group is a run of its own, so this file makes them
///     bound the whole render. PdfKit reports no consumption, so each total is measured on this side from what the
///     device is handed or hands to a nested run (see <see cref="KitBudget"/>).
/// </summary>
public sealed partial class PdfDocument
{
    /// <summary>The largest decoded size of a CMap stream PdfKit reads (16 MiB), which bounds the measure of one.</summary>
    private const long MaxKitCMapBytes = 16L * 1024 * 1024;

    /// <summary>The largest decoded size of a <c>/CIDToGIDMap</c> stream PdfKit reads (1 MiB), which bounds the measure of one.</summary>
    private const long MaxKitCidToGidBytes = 1024L * 1024;

    /// <summary>The default limit of <see cref="MaxImageWork"/>: 2^28 pixels or bytes, a few dozen scanned pages' worth.</summary>
    private const long DefaultMaxImageWork = 1L << 28;

    /// <summary>
    ///     The limit of image work one render may do for inline images and stencil masks (pixels declared by each draw,
    ///     bytes decoded, pixels of each stencil's painted region); exceeding it fails the render like any other
    ///     exhausted resource limit. Image XObjects are bounded by the image count. Settable so tests can lower it.
    /// </summary>
    internal long MaxImageWork { get; set; } = DefaultMaxImageWork;

    /// <summary>Gets the image work the last render did (see <see cref="MaxImageWork"/>); for tests.</summary>
    internal long LastRenderImageWork { get; private set; }

    /// <summary>
    ///     Charges the pixels an inline image or stencil declares (<c>/Width</c> x <c>/Height</c> of its dictionary) to
    ///     the render's image work, before the image is decoded or allocated, each time it is drawn. A dictionary whose
    ///     size is missing or not a number (an indirect reference is resolved) charges nothing: the image is malformed and
    ///     skipped when it is decoded.
    /// </summary>
    /// <param name="dictionary">The image dictionary.</param>
    private void ChargeDeclaredImageWork(KitObjects.PdfDictionary dictionary)
    {
        // The entries may be indirect references; one that cannot be resolved is a malformed size, which charges nothing
        double width;
        double height;
        try
        {
            if (dictionary.Get<KitObjects.PdfNumber>("Width", _kit) is not { } w
                || dictionary.Get<KitObjects.PdfNumber>("Height", _kit) is not { } h)
            {
                return;
            }

            width = w.ToDouble();
            height = h.ToDouble();
        }
        catch (Kit.PdfException)
        {
            return;
        }

        var pixels = Math.Max(0.0, width) * Math.Max(0.0, height);
        _kitBudget!.ChargeImageWork(pixels >= long.MaxValue || double.IsNaN(pixels) ? long.MaxValue : (long)pixels);
    }

    /// <summary>The measured size of each content stream (and page) already measured, by reference identity; dropped on dispose.</summary>
    private readonly Dictionary<object, KitContentSize> _kitContentSizes = new(ReferenceEqualityComparer.Instance);

    /// <summary>The measured size of the streams of each font already measured, by reference identity; dropped on dispose.</summary>
    private readonly Dictionary<object, long> _kitFontSizes = new(ReferenceEqualityComparer.Instance);

    /// <summary>The resource budget of the render in progress, shared by the page run and every nested run.</summary>
    private KitBudget? _kitBudget;

    /// <summary>The size of a content stream as the interpreter's limits count it.</summary>
    /// <param name="Bytes">The decoded length (counted against <c>MaxContentBytes</c>).</param>
    /// <param name="Values">The parsed content in value units (counted against <c>MaxContentValues</c>).</param>
    private readonly record struct KitContentSize(long Bytes, long Values);

    /// <summary>
    ///     The totals of one render, shared by the page run and every nested run (tiling cells, soft-mask groups), so
    ///     that nesting cannot multiply PdfKit's per-run limits. Operations, glyphs, images, shadings and path segments
    ///     are counted from the device's events; the content bytes and values of a run are those of its page or Form
    ///     (measured by decoding and parsing it here, once per stream) and the font bytes those of the streams of each
    ///     font the render shows (counted once per font and render). A run is given only what is left, and the device
    ///     fails the render (<see cref="PdfRenderLimitException"/>, as for a single exhausted run) once any total
    ///     exceeds its limit.
    /// </summary>
    /// <param name="limits">The per-render limits.</param>
    /// <param name="maxImageWork">The per-render limit of image work (see <see cref="MaxImageWork"/>).</param>
    private sealed class KitBudget(Kit.PdfInterpreterOptions limits, long maxImageWork)
    {
        private readonly HashSet<object> _fonts = new(ReferenceEqualityComparer.Instance);
        private long _operations;
        private long _glyphs;
        private long _images;
        private long _shadings;
        private long _pathSegments;
        private long _contentBytes;
        private long _contentValues;
        private long _fontBytes;
        private long _imageWork;

        /// <summary>Gets the image work charged so far.</summary>
        internal long ImageWork => _imageWork;

        /// <summary>
        ///     Charges image work done for one inline image or stencil: the pixels it declares each time it is drawn, the
        ///     bytes PdfKit decodes for it, and the pixels of a stencil's painted region.
        /// </summary>
        /// <param name="amount">The work, in pixels or bytes.</param>
        internal void ChargeImageWork(long amount) => Charge(ref _imageWork, amount, maxImageWork, "image work units");

        /// <summary>Charges one executed operation.</summary>
        internal void ChargeOperation() => Charge(ref _operations, 1, limits.MaxOperations, "operations");

        /// <summary>Charges one shown glyph.</summary>
        internal void ChargeGlyph() => Charge(ref _glyphs, 1, limits.MaxGlyphs, "glyphs");

        /// <summary>Charges one painted image.</summary>
        internal void ChargeImage() => Charge(ref _images, 1, limits.MaxImages, "images");

        /// <summary>Charges one painted shading.</summary>
        internal void ChargeShading() => Charge(ref _shadings, 1, limits.MaxShadings, "shadings");

        /// <summary>Charges the segments of one painted or clipping path.</summary>
        /// <param name="count">The number of segments.</param>
        internal void ChargePathSegments(int count) =>
            Charge(ref _pathSegments, count, limits.MaxPathSegments, "path segments");

        /// <summary>Charges the content a run decodes and parses (its page, or a Form or glyph procedure it draws).</summary>
        /// <param name="size">The measured size of the content.</param>
        internal void ChargeContent(KitContentSize size)
        {
            Charge(ref _contentBytes, size.Bytes, limits.MaxContentBytes, "content bytes");
            Charge(ref _contentValues, size.Values, limits.MaxContentValues, "content values");
        }

        /// <summary>Charges the streams of a font the first time the render shows it.</summary>
        /// <param name="font">The font.</param>
        /// <param name="measure">Measures the decoded size of the font's streams.</param>
        internal void ChargeFont(Kit.PdfDocumentFont font, Func<Kit.PdfDocumentFont, long> measure)
        {
            if (_fonts.Add(font))
            {
                Charge(ref _fontBytes, measure(font), limits.MaxFontBytes, "font bytes");
            }
        }

        /// <summary>Gets the limits a run started now may use: the render's limits less what is already consumed.</summary>
        internal Kit.PdfInterpreterOptions Remaining() => limits with
        {
            MaxOperations = Math.Max(1, limits.MaxOperations - _operations),
            MaxGlyphs = Math.Max(1, limits.MaxGlyphs - _glyphs),
            MaxImages = Math.Max(1, limits.MaxImages - _images),
            MaxShadings = Math.Max(1, limits.MaxShadings - _shadings),
            MaxPathSegments = Math.Max(1, limits.MaxPathSegments - _pathSegments),
            MaxContentBytes = Math.Max(1, limits.MaxContentBytes - _contentBytes),
            MaxContentValues = Math.Max(1, limits.MaxContentValues - _contentValues),
            MaxFontBytes = Math.Max(1, limits.MaxFontBytes - _fontBytes),
        };

        private static void Charge(ref long used, long amount, long limit, string what)
        {
            used += amount;
            if (used > limit)
            {
                throw new PdfRenderLimitException(
                    $"[{Kit.PdfContentIssueKind.OperationLimitReached}] The render exceeded the limit of {limit} {what} across the page and its nested content.");
            }
        }
    }

    /// <summary>Charges a font's streams to the render budget the first time the render shows the font.</summary>
    /// <param name="font">The font of a glyph event.</param>
    private void KitChargeFont(Kit.PdfDocumentFont? font)
    {
        if (font is not null)
        {
            _kitBudget!.ChargeFont(font, MeasureKitFont);
        }
    }

    /// <summary>
    ///     Measures the content of a page: the decoded length of its content streams and their parsed size.
    /// </summary>
    /// <param name="page">The page.</param>
    private KitContentSize MeasureKitPage(Kit.PdfPage page) =>
        MeasureKitContent(page, () => page.GetContentData(RenderLimits.MaxContentBytes));

    /// <summary>
    ///     Measures a Form XObject or Type 3 glyph procedure: its decoded length and parsed size.
    /// </summary>
    /// <param name="stream">The content stream.</param>
    private KitContentSize MeasureKitStream(KitObjects.PdfStream stream) =>
        MeasureKitContent(stream, () => stream.GetDecodedData(_kit, RenderLimits.MaxContentBytes));

    /// <summary>
    ///     Measures content once per source: decodes it and counts its parsed values the way PdfKit's
    ///     <c>MaxContentValues</c> does. Content that cannot be decoded or parsed measures nothing: PdfKit skips it and
    ///     reports it (a spent decoded-size limit as an issue that fails the render), so no work is spent on it.
    /// </summary>
    /// <param name="source">The page or stream, the cache key.</param>
    /// <param name="decode">Decodes the content.</param>
    private KitContentSize MeasureKitContent(object source, Func<byte[]> decode)
    {
        if (_kitContentSizes.TryGetValue(source, out var cached))
        {
            return cached;
        }

        KitContentSize size;
        try
        {
            var data = decode();
            size = new KitContentSize(data.Length, ContentValueUnits(Kit.PdfContentParser.Parse(data)));
        }
        catch (Kit.PdfException)
        {
            size = default;
        }

        _kitContentSizes[source] = size;
        return size;
    }

    /// <summary>
    ///     Counts parsed content in the value units of PdfKit's <c>MaxContentValues</c>: two for every operation, one
    ///     for every number, boolean, null, array or dictionary, three plus one per eight bytes for a name, two plus
    ///     one per 32 bytes for a string, and one per 32 bytes of inline image data.
    /// </summary>
    /// <param name="operations">The parsed operations.</param>
    internal static long ContentValueUnits(IReadOnlyList<Kit.PdfContentOperation> operations)
    {
        long units = 0;
        foreach (var operation in operations)
        {
            units += 2;
            foreach (var operand in operation.Operands)
            {
                units += ValueUnits(operand);
            }

            if (operation.IsInlineImage)
            {
                units += operation.InlineImageData.Length / 32;
                units += operation.InlineImageParameters is { } parameters ? ValueUnits(parameters) : 0;
            }
        }

        return units;
    }

    /// <summary>Counts one parsed value (and the values inside an array or dictionary) in value units.</summary>
    private static long ValueUnits(KitObjects.PdfObject value)
    {
        long units;
        switch (value)
        {
            case KitObjects.PdfName name:
                return 3 + (name.Value.Length / 8);
            case KitObjects.PdfString text:
                return 2 + (text.Bytes.Length / 32);
            case KitObjects.PdfArray array:
                units = 1;
                foreach (var item in array)
                {
                    units += ValueUnits(item);
                }

                return units;
            case KitObjects.PdfDictionary dictionary:
                units = 1;
                foreach (var (key, entry) in dictionary)
                {
                    units += 3 + (key.Value.Length / 8) + ValueUnits(entry);
                }

                return units;
            default:
                return 1;
        }
    }

    /// <summary>
    ///     Measures the decoded size of the streams PdfKit decodes for a font (<c>MaxFontBytes</c>): the embedded
    ///     program, a <c>/ToUnicode</c> CMap, an embedded <c>/Encoding</c> CMap and a <c>/CIDToGIDMap</c>, also those of
    ///     the descendant font of a composite font. A stream that cannot be decoded measures nothing: PdfKit loads the
    ///     font without it.
    /// </summary>
    /// <param name="font">The font.</param>
    private long MeasureKitFont(Kit.PdfDocumentFont font)
    {
        if (_kitFontSizes.TryGetValue(font, out var cached))
        {
            return cached;
        }

        long size = 0;
        try
        {
            size += font.Program?.GetData(_kit).Length ?? 0;
        }
        catch (Kit.PdfException)
        {
            // Unreadable: PdfKit loads the font without the program
        }

        size += MeasureKitFontStreams(font.Dictionary);
        if (font.Dictionary.Get<KitObjects.PdfArray>("DescendantFonts", _kit)?.Get<KitObjects.PdfDictionary>(0, _kit) is { } descendant)
        {
            size += MeasureKitFontStreams(descendant);
        }

        _kitFontSizes[font] = size;
        return size;
    }

    /// <summary>Measures the CMap and glyph-map streams of one font dictionary.</summary>
    private long MeasureKitFontStreams(KitObjects.PdfDictionary dictionary) =>
        MeasureKitFontStream(dictionary, "ToUnicode", MaxKitCMapBytes)
        + MeasureKitFontStream(dictionary, "Encoding", MaxKitCMapBytes)
        + MeasureKitFontStream(dictionary, "CIDToGIDMap", MaxKitCidToGidBytes);

    /// <summary>Measures one stream entry of a font dictionary (nothing when it is absent, not a stream, or unreadable).</summary>
    private long MeasureKitFontStream(KitObjects.PdfDictionary dictionary, string key, long maxBytes)
    {
        if (dictionary.Get<KitObjects.PdfStream>(key, _kit) is not { } stream)
        {
            return 0;
        }

        try
        {
            return stream.GetDecodedData(_kit, maxBytes).Length;
        }
        catch (Kit.PdfException)
        {
            return 0;
        }
    }
}
