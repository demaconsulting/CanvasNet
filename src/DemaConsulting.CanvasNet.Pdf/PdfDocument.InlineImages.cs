using Kit = DemaConsulting.PdfKit;

namespace DemaConsulting.CanvasNet.Pdf;

public sealed partial class PdfDocument
{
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
    ///     inline image may name an entry of them.
    /// </remarks>
    /// <exception cref="InvalidDataException">The data cannot be decoded (a PdfKit failure that is not a spent limit).</exception>
    private PdfObject BridgeInlineImage(in Kit.PdfImageEvent e)
    {
        var bridged = PdfObject.FromStream(ToCnEntries(e.Dictionary));
        bridged.Entries.Remove("SMask");
        try
        {
            var decoded = e.GetImage().Decode();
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

        return bridged;
    }
}
