using Kit = DemaConsulting.PdfKit;

namespace DemaConsulting.CanvasNet.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>The most inline images whose decoded data one render keeps for reuse.</summary>
    private const int MaxInlineImageCacheEntries = 64;

    /// <summary>The most decoded bytes the inline images kept for reuse hold together (32 MiB).</summary>
    private const long MaxInlineImageCacheBytes = 32L * 1024 * 1024;

    /// <summary>
    ///     The bridged inline images this render has decoded, by the identity of their parsed operation: a Form, pattern
    ///     cell or Type 3 glyph procedure that draws an inline image many times is parsed once, so its image is decoded
    ///     once. Bounded by <see cref="MaxInlineImageCacheEntries"/> and <see cref="MaxInlineImageCacheBytes"/>
    ///     (an image that does not fit is decoded at each draw), and dropped when the render ends.
    /// </summary>
    private readonly Dictionary<object, PdfObject> _inlineImageCache = new(ReferenceEqualityComparer.Instance);

    /// <summary>The decoded bytes held by <see cref="_inlineImageCache"/>.</summary>
    private long _inlineImageCacheBytes;

    /// <summary>Gets the number of inline images PdfKit has decoded for rendering (cache misses); for tests.</summary>
    internal int InlineImageDecodeCount { get; private set; }

    /// <summary>
    ///     Bridges an inline image (<c>BI</c> ... <c>ID</c> ... <c>EI</c>) into the pipeline's object model, in the
    ///     shape an image XObject has: a stream whose entries are the image dictionary PdfKit lists (abbreviated keys and
    ///     names already expanded) and whose data is what PdfKit leaves after removing every filter but the image
    ///     codecs (see <see cref="ApplyImageDecodeResult"/>). Both painters then feed the same pixel decoders, so every
    ///     color space, bit depth, filter and <c>/Decode</c> an XObject supports works for an inline image.
    /// </summary>
    /// <param name="e">The image event of the inline image.</param>
    /// <returns>The bridged image stream.</returns>
    /// <remarks>
    ///     An inline image cannot have a soft mask (ISO 32000-1 8.9.7), so an <c>/SMask</c> entry is dropped. The caller
    ///     makes the resources of the drawing content current while it decodes the stream, because the color space of an
    ///     inline image may name an entry of them. Every draw charges the image's declared pixels to the render's image
    ///     work before anything is decoded, and a decode charges the bytes it produces (see <see cref="MaxImageWork"/>),
    ///     so repeating an image cannot multiply work without bound; the decoded data is reused while the render lasts
    ///     (see <see cref="_inlineImageCache"/>).
    /// </remarks>
    /// <exception cref="InvalidDataException">The data cannot be decoded (a PdfKit failure that is not a spent limit).</exception>
    /// <exception cref="PdfRenderLimitException">The render's image work is spent.</exception>
    private PdfObject BridgeInlineImage(in Kit.PdfImageEvent e)
    {
        ChargeDeclaredImageWork(e.Dictionary);
        if (e.Operation is { } operation && _inlineImageCache.TryGetValue(operation, out var cached))
        {
            return cached;
        }

        var bridged = PdfObject.FromStream(ToCnEntries(e.Dictionary));
        bridged.Entries.Remove("SMask");
        try
        {
            var decoded = e.GetImage().Decode();
            InlineImageDecodeCount++;

            // The decoded bytes exist now: charge them at once, whether or not the image is then accepted. PdfKit
            // offers no way to bound an inline image's decode by the budget that is left, but it bounds the output of each
            // filter itself (64 MiB), so one decode is bounded and a spent budget stops the render at the next one.
            _kitBudget!.ChargeImageWork(decoded.Data.Length);
            if (decoded.RemainingFilters.Any(filter => filter.Value == "JPXDecode"))
            {
                throw new InvalidDataException("An inline image must not use the JPXDecode filter.");
            }

            ApplyImageDecodeResult(bridged, decoded);
        }
        catch (Kit.PdfException ex)
        {
            throw MapKitRenderException(ex);
        }

        if (e.Operation is { } key
            && _inlineImageCache.Count < MaxInlineImageCacheEntries
            && _inlineImageCacheBytes + (bridged.KitData?.Length ?? 0) <= MaxInlineImageCacheBytes)
        {
            _inlineImageCache[key] = bridged;
            _inlineImageCacheBytes += bridged.KitData?.Length ?? 0;
        }

        return bridged;
    }
}
