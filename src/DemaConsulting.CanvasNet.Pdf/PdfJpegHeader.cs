namespace DemaConsulting.CanvasNet.Pdf;

/// <summary>
///     The few facts about a JPEG (<c>DCTDecode</c>) stream that decide whether <see cref="PdfImageDecoder"/> may hand
///     its bytes through unchanged: the frame type, sample precision, pixel size and component count of the frame
///     header, and the color transform of an Adobe <c>APP14</c> marker.
/// </summary>
/// <param name="Marker">The frame marker code (<c>0xC0</c> for baseline, <c>0xC2</c> for progressive DCT, ...).</param>
/// <param name="Precision">The sample precision in bits.</param>
/// <param name="Width">The frame width in pixels.</param>
/// <param name="Height">The frame height in pixels.</param>
/// <param name="Components">The number of color components of the frame.</param>
/// <param name="AdobeTransform">
///     The color transform of the Adobe <c>APP14</c> marker (<c>0</c> none, <c>1</c> YCbCr, <c>2</c> YCCK), or
///     <see langword="null"/> when the stream has no Adobe marker.
/// </param>
internal sealed record PdfJpegHeader(int Marker, int Precision, int Width, int Height, int Components, int? AdobeTransform)
{
    /// <summary>
    ///     Gets a value indicating whether a start-of-scan marker follows the header segments, so that entropy-coded data
    ///     is present at all.
    /// </summary>
    internal bool HasScan { get; init; }

    /// <summary>
    ///     Determines whether JPEG data is complete enough to be handed on unchanged: its header segments are consistent
    ///     up to a start-of-scan marker, and it ends with an end-of-image marker (<c>FF D9</c>). Zero bytes after the
    ///     end-of-image marker are tolerated as padding (some writers pad the file to a block size); any other trailing
    ///     byte, a missing marker or data that stops inside a scan is not complete.
    /// </summary>
    /// <param name="data">The JPEG file bytes.</param>
    /// <returns><see langword="true"/> when the data has a readable frame, a scan and a closing end-of-image marker.</returns>
    internal static bool IsComplete(ReadOnlySpan<byte> data)
    {
        if (Read(data) is not { HasScan: true })
        {
            return false;
        }

        var end = data.Length;
        while (end > 0 && data[end - 1] == 0x00)
        {
            end--;
        }

        return end >= 2 && data[end - 2] == 0xFF && data[end - 1] == 0xD9;
    }
    /// <summary>
    ///     Gets a value indicating whether the frame is baseline or progressive Huffman DCT with 8-bit samples, the
    ///     encodings every JPEG reader (and the core <see cref="Codecs.JpegCodec"/>) handles.
    /// </summary>
    internal bool IsCommonEncoding => Marker is 0xC0 or 0xC2 && Precision == 8;

    /// <summary>
    ///     Gets a value indicating whether the Adobe marker, if any, carries a transform byte the core
    ///     <see cref="Codecs.JpegCodec"/> accepts (<c>0</c>, <c>1</c> or <c>2</c>; it rejects any other value, and does not
    ///     check the byte against the component count). A JPEG with an invalid marker is never passed through.
    /// </summary>
    internal bool HasValidAdobeTransform => AdobeTransform is null or (>= 0 and <= 2);

    /// <summary>
    ///     Gets a value indicating whether the frame has three components identified <c>R</c>, <c>G</c>, <c>B</c> (the
    ///     libjpeg heuristic for RGB written without an Adobe marker).
    /// </summary>
    internal bool HasRgbComponentIds { get; init; }

    /// <summary>
    ///     Gets the JPEG's own color transform, as a viewer of the JPEG file alone sees it: the Adobe marker's when present,
    ///     otherwise for three components RGB (<c>0</c>) when they are identified <c>R</c>, <c>G</c>, <c>B</c> and YCbCr
    ///     (<c>1</c>) when not, and none (<c>0</c>) for one or four components.
    /// </summary>
    internal int OwnColorTransform => AdobeTransform ?? (Components == 3 && !HasRgbComponentIds ? 1 : 0);

    /// <summary>
    ///     Reads the frame header and the Adobe marker of a JPEG stream without decoding any scan.
    /// </summary>
    /// <param name="data">The JPEG file bytes.</param>
    /// <returns>
    ///     The header, or <see langword="null"/> when the data does not start with a JPEG start-of-image marker, is
    ///     truncated before a complete frame header, or has no usable frame size.
    /// </returns>
    internal static PdfJpegHeader? Read(ReadOnlySpan<byte> data)
    {
        if (data.Length < 4 || data[0] != 0xFF || data[1] != 0xD8)
        {
            return null;
        }

        var position = 2;
        PdfJpegHeader? frame = null;
        int? adobe = null;
        var sawScan = false;
        while (position < data.Length)
        {
            // Markers are 0xFF followed by a code; any number of 0xFF fill bytes may precede the code
            if (data[position++] != 0xFF)
            {
                continue;
            }

            while (position < data.Length && data[position] == 0xFF)
            {
                position++;
            }

            if (position >= data.Length)
            {
                break;
            }

            var marker = data[position++];
            if (marker is 0x00 or 0x01 or (>= 0xD0 and <= 0xD8))
            {
                continue;
            }

            if (marker is 0xD9 or 0xDA)
            {
                // End of image, or the start of the entropy-coded scan: no header segment follows
                sawScan = marker == 0xDA;
                break;
            }

            if (position + 2 > data.Length)
            {
                return null;
            }

            var length = (data[position] << 8) | data[position + 1];
            if (length < 2 || position + length > data.Length)
            {
                return null;
            }

            var segment = data.Slice(position + 2, length - 2);
            position += length;
            if (marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
            {
                if (segment.Length < 6)
                {
                    return null;
                }

                frame ??= new PdfJpegHeader(
                    marker,
                    segment[0],
                    (segment[3] << 8) | segment[4],
                    (segment[1] << 8) | segment[2],
                    segment[5],
                    null)
                {
                    HasRgbComponentIds = segment[5] == 3 && segment.Length >= 15
                        && segment[6] == 'R' && segment[9] == 'G' && segment[12] == 'B',
                };
            }
            else if (marker == 0xEE && segment.Length >= 12 && segment[..5].SequenceEqual("Adobe"u8))
            {
                adobe ??= segment[11];
            }
        }

        return frame is null || frame.Width <= 0 || frame.Height <= 0 || frame.Components <= 0
            ? null
            : frame with { AdobeTransform = adobe, HasScan = sawScan };
    }
}
