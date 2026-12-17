namespace DemaConsulting.CanvasNet.Codecs;

internal sealed partial class Jbig2Decoder
{
    /// <summary>The number of data bytes of a region segment information field (T.88 section 7.4.1).</summary>
    private const int RegionInformationLength = 17;

    /// <summary>The largest context index of the generic region templates plus one (template 0 uses 16 bits).</summary>
    private const int GenericContextCount = 1 << 16;

    /// <summary>
    ///     The most 0xFF fill bytes the MQ decoder may consume past (or at the marker that ends) the coded data of a
    ///     region. The decoder's code register looks ahead at most three bytes (two for the register and the bits
    ///     counted in CT), so a correctly terminated region needs at most four; eight leaves a margin and still turns a
    ///     cut-short region, which would otherwise decode to noise, into a deterministic error.
    /// </summary>
    private const long MaxArithmeticFillBytes = 8;

    /// <summary>
    ///     The coding templates of the arithmetic generic region (T.88 section 6.2.5, figures 3 to 6), one per
    ///     <c>GBTEMPLATE</c> value.
    /// </summary>
    /// <remarks>
    ///     The context of a pixel is the bits of its template neighbors, and the bit positions follow the standard's
    ///     numbering (so that the typical-prediction context values of figures 8 to 11 apply): the pixels of the two
    ///     rows above and of the current row are kept as sliding windows, and the adaptive pixels (A1 to A4) enter the
    ///     context at their fixed bit positions wherever they are placed.
    /// </remarks>
    private static readonly GenericTemplate[] GenericTemplates =
    [
        new(W0Bits: 4, W1Bits: 5, W1Ahead: 2, W1Shift: 5, W2Bits: 3, W2Ahead: 1, W2Shift: 12, AdaptiveBits: [4, 10, 11, 15], TypicalContext: 0x9B25),
        new(W0Bits: 3, W1Bits: 5, W1Ahead: 2, W1Shift: 4, W2Bits: 4, W2Ahead: 2, W2Shift: 9, AdaptiveBits: [3], TypicalContext: 0x0795),
        new(W0Bits: 2, W1Bits: 4, W1Ahead: 1, W1Shift: 3, W2Bits: 3, W2Ahead: 1, W2Shift: 7, AdaptiveBits: [2], TypicalContext: 0x00E5),
        new(W0Bits: 4, W1Bits: 5, W1Ahead: 1, W1Shift: 5, W2Bits: 0, W2Ahead: 0, W2Shift: 0, AdaptiveBits: [4], TypicalContext: 0x0195),
    ];

    /// <summary>The arithmetic decoder with the generic region contexts, created when the first arithmetic region is decoded.</summary>
    private MqArithmeticDecoder? _arithmetic;

    /// <summary>
    ///     The layout of one generic region template.
    /// </summary>
    /// <param name="W0Bits">The pixels of the current row to the left of the pixel (bits 0 to W0Bits-1 of the context).</param>
    /// <param name="W1Bits">The pixels of the row above the window width.</param>
    /// <param name="W1Ahead">How many of them lie to the right of the pixel.</param>
    /// <param name="W1Shift">The bit position of the least significant window pixel in the context.</param>
    /// <param name="W2Bits">The pixels of the second row above, or 0 when the template has none.</param>
    /// <param name="W2Ahead">How many of them lie to the right of the pixel.</param>
    /// <param name="W2Shift">The bit position of the least significant window pixel in the context.</param>
    /// <param name="AdaptiveBits">The context bit position of each adaptive pixel.</param>
    /// <param name="TypicalContext">The context the typical-prediction bit (SLTP) is coded in.</param>
    private readonly record struct GenericTemplate(
        int W0Bits,
        int W1Bits,
        int W1Ahead,
        int W1Shift,
        int W2Bits,
        int W2Ahead,
        int W2Shift,
        int[] AdaptiveBits,
        int TypicalContext);

    /// <summary>
    ///     Decodes a generic region segment (types 36, 38 and 39; T.88 sections 7.4.6 and 6.2): combines an immediate
    ///     region onto the page, or keeps an intermediate region (type 36) for the refinement region that refers to it.
    /// </summary>
    /// <param name="data">The buffer.</param>
    /// <param name="start">The first byte of the segment data.</param>
    /// <param name="length">The data length (for an unknown-length segment, including the end marker and row count).</param>
    /// <param name="header">The segment header.</param>
    /// <exception cref="InvalidDataException">Thrown for malformed data or when a limit is exceeded.</exception>
    /// <exception cref="UnsupportedImageFeatureException">Thrown for the extended template and color extensions.</exception>
    private void DecodeGenericRegionSegment(byte[] data, int start, int length, SegmentHeader header)
    {
        const string what = "generic region";
        _ = _page ?? throw Malformed($"{what} segment {header.Number} comes before the page information.");

        // The region segment information field: size, position and the combination operator
        var info = ReadRegionInformation(data, start, length, header, what, RegionInformationLength + 1);
        var width = info.Width;
        var height = info.Height;
        var x = info.X;
        var y = info.Y;
        var combinationOperator = info.CombinationOperator;

        // The generic region flags: MMR, the template, typical prediction and the extended template
        var flags = data[start + RegionInformationLength];
        var mmr = (flags & 0x01) != 0;
        var template = (flags >> 1) & 0x03;
        var typicalPrediction = (flags & 0x08) != 0;
        if ((flags & 0xE0) != 0)
        {
            throw Malformed($"{what} segment {header.Number} sets a reserved flag bit.");
        }

        if ((flags & 0x10) != 0)
        {
            throw new UnsupportedImageFeatureException("jbig2-extended-template", "The JBIG2 extended generic region template is not supported.");
        }

        ChargeRegion(width, height, header.Number, what);
        // The adaptive template pixels (none for MMR): four pairs for template 0, one pair for the others
        var position = start + RegionInformationLength + 1;
        var adaptiveCount = 0;
        if (!mmr)
        {
            adaptiveCount = template == 0 ? 4 : 1;
        }

        var adaptive = ReadAdaptivePixels(data, position, start + length, adaptiveCount, header.Number);
        position += adaptiveCount * 2;

        // An unknown-length segment ends with a four-byte row count that replaces the declared height
        var end = start + length;
        var rows = height;
        if (header.DataLength == UnknownDataLength)
        {
            rows = ReadUInt32(data, end - 4);
            end -= 4;
            if (rows > height)
            {
                throw Malformed($"generic region segment {header.Number} has {rows} rows, more than the {height} its header declares.");
            }
        }

        if (rows == 0)
        {
            return;
        }

        var region = mmr
            ? DecodeMmrGenericRegion(data, position, end - position, (int)width, (int)rows)
            : DecodeArithmeticGenericRegion(data, position, end - position, (int)width, (int)rows, GenericTemplates[template], typicalPrediction, adaptive);

        // An intermediate region is kept for the refinement that refers to it; an immediate one goes onto the page
        if (header.Type == TypeIntermediateGenericRegion)
        {
            _intermediateRegions[header.Number] = region;
            return;
        }

        ComposeRegion(region, x, y, combinationOperator, header.Number, what);
    }

    /// <summary>The region segment information field (T.88 section 7.4.1) of an immediate or intermediate region.</summary>
    /// <param name="Width">The region width, 1 to the limit.</param>
    /// <param name="Height">The region height, 1 to the limit.</param>
    /// <param name="X">The column of the region's left edge on the page.</param>
    /// <param name="Y">The row of the region's top edge on the page.</param>
    /// <param name="CombinationOperator">The operator that combines the region onto the page.</param>
    private readonly record struct RegionInformation(uint Width, uint Height, long X, long Y, int CombinationOperator);

    /// <summary>
    ///     Reads the region segment information field and validates its flags; the caller charges the region's pixels
    ///     (<see cref="ChargeRegion"/>) after validating the flags of its own, before anything is allocated.
    /// </summary>
    /// <param name="data">The buffer.</param>
    /// <param name="start">The first byte of the segment data.</param>
    /// <param name="length">The data length.</param>
    /// <param name="header">The segment header.</param>
    /// <param name="what">What the segment is, for the messages.</param>
    /// <param name="minimumLength">The fewest data bytes the segment type needs.</param>
    /// <returns>The region information.</returns>
    /// <exception cref="InvalidDataException">Thrown when the data is too short, or the region is empty or over a limit.</exception>
    /// <exception cref="UnsupportedImageFeatureException">Thrown for the color extension.</exception>
    private RegionInformation ReadRegionInformation(byte[] data, int start, int length, SegmentHeader header, string what, int minimumLength)
    {
        if (length < minimumLength)
        {
            throw Malformed($"{what} segment {header.Number} has only {length} data bytes.");
        }

        var width = ReadUInt32(data, start);
        var height = ReadUInt32(data, start + 4);
        long x = ReadUInt32(data, start + 8);
        long y = ReadUInt32(data, start + 12);
        var regionFlags = data[start + 16];

        // Bits 4 to 7 are reserved (T.88 section 7.4.1.5) and the operators 5 to 7 do not exist: both are rejected before
        // anything is charged or allocated, whether or not the page lets the region use its own operator
        if ((regionFlags & 0xF0) != 0)
        {
            throw Malformed($"{what} segment {header.Number} sets a reserved region flag bit.");
        }

        if ((regionFlags & 0x07) > Jbig2Bitmap.OperatorReplace)
        {
            throw Malformed($"{what} segment {header.Number} uses the reserved combination operator {regionFlags & 0x07}.");
        }

        if ((regionFlags & 0x08) != 0)
        {
            throw new UnsupportedImageFeatureException("jbig2-color-extension", "JBIG2 regions with the color extension are not supported.");
        }

        // The region's own operator applies only when the page information allows it to override the page's default
        var combinationOperator = _operatorOverride ? regionFlags & 0x07 : _pageOperator;

        // The caller charges the region (ChargeRegion) once it has validated the flags that follow: nothing is allocated
        // or charged for a segment with a reserved value anywhere in its header fields
        return new RegionInformation(width, height, x, y, combinationOperator);
    }

    /// <summary>Combines a decoded region onto the page, growing a page of unknown height to hold it.</summary>
    /// <param name="region">The region bitmap.</param>
    /// <param name="x">The column of the region's left edge.</param>
    /// <param name="y">The row of the region's top edge.</param>
    /// <param name="combinationOperator">The combination operator.</param>
    /// <param name="number">The segment number, for the message.</param>
    /// <param name="what">What the segment is, for the message.</param>
    /// <exception cref="InvalidDataException">Thrown when the page would grow over the limits.</exception>
    private void ComposeRegion(Jbig2Bitmap region, long x, long y, int combinationOperator, uint number, string what)
    {
        var page = _page!;
        long rows = region.Height;

        // A page of unknown height grows to hold the region
        if (!_pageHeightKnown && y + rows > page.Height)
        {
            if (y + rows > _limits.MaxHeight)
            {
                throw Malformed($"{what} segment {number} reaches row {y + rows}, over the page height limit of {_limits.MaxHeight}.");
            }

            CheckBitmapSize(page.Width, y + rows, "page");
            page.GrowTo((int)(y + rows));
        }

        page.Compose(region, x, y, combinationOperator);
    }

    /// <summary>Checks a region's size against the limits and charges its pixels to the work counter, before anything is allocated.</summary>
    /// <param name="width">The declared width.</param>
    /// <param name="height">The declared height.</param>
    /// <param name="number">The segment number, for the message.</param>
    /// <param name="what">What the segment is, for the messages.</param>
    /// <exception cref="InvalidDataException">Thrown when the region is empty, too large, or the total work is spent.</exception>
    private void ChargeRegion(uint width, uint height, uint number, string what)
    {
        if (width == 0 || height == 0)
        {
            throw Malformed($"{what} segment {number} is {width} x {height} pixels; a region needs both sides.");
        }

        if (width > _limits.MaxWidth || height > _limits.MaxHeight)
        {
            throw Malformed($"{what} segment {number} is {width} x {height} pixels; the limits are {_limits.MaxWidth} x {_limits.MaxHeight}.");
        }

        CheckBitmapSize(width, height, $"region of segment {number}");
        _regionPixels += (long)width * height;
        if (_regionPixels > _limits.MaxRegionPixels)
        {
            throw Malformed($"the regions to decode total more than the limit of {_limits.MaxRegionPixels} pixels.");
        }
    }

    /// <summary>Reads and validates the adaptive template pixel offsets (T.88 section 7.4.6.3).</summary>
    /// <param name="data">The buffer.</param>
    /// <param name="position">The first byte of the offsets.</param>
    /// <param name="end">One past the last byte of the segment data.</param>
    /// <param name="count">The number of adaptive pixels.</param>
    /// <param name="number">The segment number, for the message.</param>
    /// <returns>The (x, y) offsets, <c>2 * count</c> values.</returns>
    /// <exception cref="InvalidDataException">Thrown when the offsets are truncated or point at a pixel not yet decoded.</exception>
    private static int[] ReadAdaptivePixels(byte[] data, int position, int end, int count, uint number)
    {
        if (position + (count * 2) > end)
        {
            throw Malformed($"generic region segment {number} is truncated in its template pixels.");
        }

        var offsets = new int[count * 2];
        for (var i = 0; i < count; i++)
        {
            var dx = (sbyte)data[position + (i * 2)];
            var dy = (sbyte)data[position + (i * 2) + 1];

            // The pixel must be one that is decoded before the current pixel: above, or to the left in the same row
            if (dy > 0 || (dy == 0 && dx >= 0))
            {
                throw Malformed($"generic region segment {number} has a template pixel at ({dx}, {dy}), which is not yet decoded.");
            }

            offsets[i * 2] = dx;
            offsets[(i * 2) + 1] = dy;
        }

        return offsets;
    }

    /// <summary>Finds the end of an immediate generic region of unknown length: the end marker of its coding (0xFFAC for
    ///     arithmetic, 0x0000 for MMR) after the adaptive pixel bytes, followed by the four-byte row count (T.88 section 7.2.7).
    /// </summary>
    /// <param name="data">The buffer.</param>
    /// <param name="start">The first byte of the segment data.</param>
    /// <returns>The length of the data including the marker and the row count.</returns>
    /// <exception cref="InvalidDataException">Thrown when no end marker follows within the limits.</exception>
    private int FindGenericRegionEnd(byte[] data, int start)
    {
        // The coding, the template and so the number of adaptive pixel bytes are told by the generic region flags after
        // the region information field; the scan must begin after those bytes, which may hold any value (such as 0xFF 0xAC)
        Require(data, start, RegionInformationLength + 1, "a generic region of unknown length");
        var flags = data[start + RegionInformationLength];
        var mmr = (flags & 0x01) != 0;
        if ((flags & 0x10) != 0)
        {
            throw new UnsupportedImageFeatureException("jbig2-extended-template", "The JBIG2 extended generic region template is not supported.");
        }

        var adaptiveBytes = 0;
        if (!mmr)
        {
            adaptiveBytes = ((flags >> 1) & 0x03) == 0 ? 8 : 2;
        }

        var codedStart = start + RegionInformationLength + 1 + adaptiveBytes;
        var marker0 = mmr ? (byte)0x00 : (byte)0xFF;
        var marker1 = mmr ? (byte)0x00 : (byte)0xAC;

        // The marker and the four-byte row count count against the segment limit: the whole segment data may not be
        // longer than MaxSegmentDataBytes, so the marker cannot start later than that leaves room for
        var lastMarker = Math.Min(data.Length - 2L, start + _limits.MaxSegmentDataBytes - 6);
        for (long p = codedStart; p <= lastMarker; p++)
        {
            if (data[p] == marker0 && data[p + 1] == marker1)
            {
                var total = p + 2 + 4 - start;
                Require(data, start, total, "a generic region of unknown length");
                return (int)total;
            }
        }

        throw Malformed("a generic region of unknown data length has no end marker within the segment limit and the data.");
    }

    /// <summary>
    ///     Decodes the pixels of an MMR-coded generic region (T.88 section 6.2.6): ITU-T T.6 two-dimensional coding
    ///     with black as 1, line by line against the line above.
    /// </summary>
    /// <param name="data">The buffer.</param>
    /// <param name="start">The first byte of the coded data.</param>
    /// <param name="length">The length of the coded data.</param>
    /// <param name="width">The region width.</param>
    /// <param name="height">The region height (the rows to decode).</param>
    /// <returns>The region bitmap.</returns>
    /// <exception cref="InvalidDataException">Thrown when the T.6 data is invalid or ends before the last row.</exception>
    private static Jbig2Bitmap DecodeMmrGenericRegion(byte[] data, int start, int length, int width, int height)
    {
        // The T.6 reader takes the whole array, so the coded bytes of the segment are copied out of the stream
        var coded = start == 0 && length == data.Length ? data : data.AsSpan(start, length).ToArray();
        var reader = new CcittBitReader(coded);
        var bitmap = new Jbig2Bitmap(width, height, false);
        IReadOnlyList<int> reference = [];
        try
        {
            for (var y = 0; y < height; y++)
            {
                // The changing elements of a row alternate white to black and black to white, starting from white
                var changes = CcittFaxCoding.Decode2DLine(reader, reference, width);
                for (var i = 0; i < changes.Count; i += 2)
                {
                    var runEnd = i + 1 < changes.Count ? Math.Min(changes[i + 1], width) : width;
                    bitmap.SetBlackRun(y, Math.Min(changes[i], width), runEnd);
                }

                reference = changes;
            }
        }
        catch (InvalidDataException ex)
        {
            throw Malformed("an MMR generic region is damaged: " + ex.Message);
        }

        return bitmap;
    }

    /// <summary>
    ///     Decodes the pixels of an arithmetic-coded generic region (T.88 section 6.2.5): every pixel is coded with
    ///     the MQ coder in the context of its already decoded neighbors, optionally with typical prediction of rows.
    /// </summary>
    /// <param name="data">The buffer.</param>
    /// <param name="start">The first byte of the coded data.</param>
    /// <param name="length">The length of the coded data.</param>
    /// <param name="width">The region width.</param>
    /// <param name="height">The region height (the rows to decode).</param>
    /// <param name="template">The coding template.</param>
    /// <param name="typicalPrediction">Whether each row starts with a bit that says it repeats the row above (TPGDON).</param>
    /// <param name="adaptive">The offsets of the adaptive template pixels, as read by <see cref="ReadAdaptivePixels"/>.</param>
    /// <returns>The region bitmap.</returns>
    private Jbig2Bitmap DecodeArithmeticGenericRegion(
        byte[] data,
        int start,
        int length,
        int width,
        int height,
        GenericTemplate template,
        bool typicalPrediction,
        int[] adaptive)
    {
        var mq = _arithmetic ??= new MqArithmeticDecoder(GenericContextCount);
        mq.ResetContexts();

        var bitmap = new Jbig2Bitmap(width, height, false);
        try
        {
            mq.Init(data, start, length, MaxArithmeticFillBytes);
            DecodeArithmeticRows(mq, bitmap, template, typicalPrediction, adaptive);
        }
        catch (InvalidDataException)
        {
            // The MQ decoder was fed more fill than a terminated segment can need: the coded data is cut short
            throw Malformed("an arithmetic-coded generic region ends before all of its pixels are decoded.");
        }

        return bitmap;
    }

    /// <summary>Decodes every row of an arithmetic-coded region into <paramref name="bitmap"/> with the MQ coder already started.</summary>
    /// <param name="mq">The started MQ decoder with reset contexts.</param>
    /// <param name="bitmap">The region bitmap, all white.</param>
    /// <param name="template">The coding template.</param>
    /// <param name="typicalPrediction">Whether each row starts with a typical-prediction bit.</param>
    /// <param name="adaptive">The offsets of the adaptive template pixels.</param>
    private static void DecodeArithmeticRows(
        MqArithmeticDecoder mq,
        Jbig2Bitmap bitmap,
        GenericTemplate template,
        bool typicalPrediction,
        int[] adaptive)
    {
        var width = bitmap.Width;
        var height = bitmap.Height;
        var pixels = bitmap.Data;
        var stride = bitmap.Stride;
        var mask0 = (1 << template.W0Bits) - 1;
        var mask1 = (1 << template.W1Bits) - 1;
        var mask2 = (1 << template.W2Bits) - 1;
        var typical = 0;
        for (var y = 0; y < height; y++)
        {
            // Typical prediction: one bit per row says whether the row repeats the one above (T.88 section 6.2.5.7)
            if (typicalPrediction)
            {
                typical ^= mq.DecodeBit(template.TypicalContext);
                if (typical == 1)
                {
                    bitmap.CopyRow(y, y - 1);
                    continue;
                }
            }

            // The windows start with the pixels at and to the right of the first column; those to the left are white
            var window0 = 0;
            var window1 = 0;
            var window2 = 0;
            for (var k = 0; k <= template.W1Ahead; k++)
            {
                window1 = (window1 << 1) | bitmap.GetPixel(k, y - 1);
            }

            for (var k = 0; k <= template.W2Ahead && template.W2Bits > 0; k++)
            {
                window2 = (window2 << 1) | bitmap.GetPixel(k, y - 2);
            }

            var row = y * stride;
            for (var x = 0; x < width; x++)
            {
                var context = window0 | (window1 << template.W1Shift) | (window2 << template.W2Shift);
                for (var i = 0; i < template.AdaptiveBits.Length; i++)
                {
                    context |= bitmap.GetPixel(x + adaptive[i * 2], y + adaptive[(i * 2) + 1]) << template.AdaptiveBits[i];
                }

                var bit = mq.DecodeBit(context);
                if (bit == 1)
                {
                    pixels[row + (x >> 3)] |= (byte)(0x80 >> (x & 7));
                }

                window0 = ((window0 << 1) | bit) & mask0;
                window1 = ((window1 << 1) | bitmap.GetPixel(x + 1 + template.W1Ahead, y - 1)) & mask1;
                if (template.W2Bits > 0)
                {
                    window2 = ((window2 << 1) | bitmap.GetPixel(x + 1 + template.W2Ahead, y - 2)) & mask2;
                }
            }
        }
    }
}
