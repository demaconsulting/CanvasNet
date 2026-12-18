namespace DemaConsulting.CanvasNet.Codecs;

internal sealed partial class Jbig2Decoder
{
    /// <summary>The number of contexts of the refinement templates 0 (13 pixels) and 1 (10 pixels).</summary>
    private static readonly int[] RefinementContextCounts = [1 << 13, 1 << 10];

    /// <summary>
    ///     The typical-prediction context (SLTP) of each refinement template: the one in which only the reference pixel
    ///     at the position being decoded is black (T.88 section 6.3.5.6, figures 14 and 15).
    /// </summary>
    private static readonly int[] RefinementTypicalContexts = [0x0020, 0x0008];

    /// <summary>
    ///     The pixels of the refinement templates, in context bit order (most significant bit first): first those of the
    ///     bitmap being decoded, then those of the reference bitmap (T.88 section 6.3.5.3, figures 12 and 13). An entry
    ///     with an adaptive index of 0 or 1 is the pixel the adaptive template pixel A1 (of the decoded bitmap) or A2 (of the
    ///     reference) replaces.
    /// </summary>
    private static readonly RefinementTemplate[] RefinementTemplates =
    [
        new(
            [(0, -1, -1), (1, -1, -1), (-1, 0, -1), (0, 0, 0)],
            [(0, -1, -1), (1, -1, -1), (-1, 0, -1), (0, 0, -1), (1, 0, -1), (-1, 1, -1), (0, 1, -1), (1, 1, -1), (0, 0, 1)]),
        new(
            [(-1, -1, -1), (0, -1, -1), (1, -1, -1), (-1, 0, -1)],
            [(0, -1, -1), (-1, 0, -1), (0, 0, -1), (1, 0, -1), (0, 1, -1), (1, 1, -1)]),
    ];

    /// <summary>The nominal positions of the two adaptive refinement pixels (A1, A2): both at (-1, -1).</summary>
    private static readonly int[] NominalRefinementAdaptive = [-1, -1, -1, -1];

    /// <summary>
    ///     The pixel offsets of one refinement template.
    /// </summary>
    /// <param name="Coded">The pixels of the bitmap being decoded as (x, y, adaptive) where adaptive is 0 for the pixel A1 replaces and -1 otherwise.</param>
    /// <param name="Reference">The pixels of the reference bitmap as (x, y, adaptive) where adaptive is 1 for the pixel A2 replaces and -1 otherwise.</param>
    private readonly record struct RefinementTemplate((int X, int Y, int Adaptive)[] Coded, (int X, int Y, int Adaptive)[] Reference);

    /// <summary>The segment type of an intermediate text region.</summary>
    private const int TypeIntermediateTextRegion = 4;

    /// <summary>The segment type of an intermediate generic region.</summary>
    private const int TypeIntermediateGenericRegion = 36;

    /// <summary>The segment type of an intermediate generic refinement region.</summary>
    private const int TypeIntermediateRefinementRegion = 40;

    /// <summary>The segment type of an immediate generic refinement region.</summary>
    private const int TypeImmediateRefinementRegion = 42;

    /// <summary>The segment type of an immediate lossless generic refinement region.</summary>
    private const int TypeImmediateLosslessRefinementRegion = 43;

    /// <summary>The bitmaps of the intermediate regions decoded so far, by segment number; a refinement region may refine one.</summary>
    private readonly Dictionary<uint, Jbig2Bitmap> _intermediateRegions = [];

    /// <summary>
    ///     Reads the adaptive template pixels of a refinement (T.88 section 7.4.7.3): A1 of the bitmap being decoded,
    ///     which must be a pixel decoded before the current one, and A2 of the reference bitmap, which may be anywhere.
    /// </summary>
    /// <param name="data">The buffer.</param>
    /// <param name="position">The first byte of the four offset bytes.</param>
    /// <param name="end">One past the last byte of the segment data.</param>
    /// <param name="number">The segment number, for the message.</param>
    /// <returns>The offsets <c>(A1x, A1y, A2x, A2y)</c>.</returns>
    /// <exception cref="InvalidDataException">Thrown when the offsets are truncated or A1 is not yet decoded.</exception>
    private static int[] ReadRefinementAdaptivePixels(byte[] data, int position, int end, uint number)
    {
        if (position + 4 > end)
        {
            throw Malformed($"segment {number} is truncated in its refinement template pixels.");
        }

        var offsets = new int[] { (sbyte)data[position], (sbyte)data[position + 1], (sbyte)data[position + 2], (sbyte)data[position + 3] };
        if (offsets[1] > 0 || (offsets[1] == 0 && offsets[0] >= 0))
        {
            throw Malformed($"segment {number} has a refinement template pixel at ({offsets[0]}, {offsets[1]}), which is not yet decoded.");
        }

        return offsets;
    }

    /// <summary>
    ///     Decodes a generic refinement region (T.88 section 6.3): a bitmap coded in the context of a reference bitmap
    ///     that it refines, pixel by pixel with the MQ coder.
    /// </summary>
    /// <param name="mq">The started MQ decoder.</param>
    /// <param name="contextOffset">The index of the first refinement context in the decoder's context array.</param>
    /// <param name="width">The width of the bitmap to decode (GRW); the caller has checked it against the limits.</param>
    /// <param name="height">The height of the bitmap to decode (GRH); the caller has checked it against the limits.</param>
    /// <param name="template">The refinement template (GRTEMPLATE), 0 or 1.</param>
    /// <param name="reference">The bitmap to refine (GRREFERENCE).</param>
    /// <param name="referenceDx">The reference's offset in columns (GRREFERENCEDX): the pixel <c>(x, y)</c> corresponds to the reference pixel <c>(x - dx, y - dy)</c>.</param>
    /// <param name="referenceDy">The reference's offset in rows (GRREFERENCEDY).</param>
    /// <param name="typicalPrediction">Whether each row starts with a bit that says its pixels are implied by uniform reference neighborhoods (TPGRON).</param>
    /// <param name="adaptive">The adaptive pixel offsets <c>(A1x, A1y, A2x, A2y)</c>; used by template 0 only.</param>
    /// <returns>The refined bitmap.</returns>
    /// <exception cref="InvalidDataException">Thrown when the arithmetic-coded data ends too soon.</exception>
    private static Jbig2Bitmap DecodeRefinement(
        MqArithmeticDecoder mq,
        int contextOffset,
        int width,
        int height,
        int template,
        Jbig2Bitmap reference,
        long referenceDx,
        long referenceDy,
        bool typicalPrediction,
        int[] adaptive)
    {
        var layout = RefinementTemplates[template];
        var bitmap = new Jbig2Bitmap(width, height, false);
        var typical = 0;
        for (var y = 0; y < height; y++)
        {
            if (typicalPrediction)
            {
                typical ^= mq.DecodeBit(contextOffset + RefinementTypicalContexts[template]);
            }

            for (var x = 0; x < width; x++)
            {
                // A typical row takes the value of a uniform 3 x 3 reference neighborhood instead of decoding it
                if (typical == 1 && TryImplicitPixel(reference, x - referenceDx, y - referenceDy, out var implicitValue))
                {
                    if (implicitValue == 1)
                    {
                        bitmap.SetBlack(x, y);
                    }

                    continue;
                }

                var context = 0;
                foreach (var (dx, dy, adaptiveIndex) in layout.Coded)
                {
                    var (ox, oy) = adaptiveIndex == 0 ? (adaptive[0], adaptive[1]) : (dx, dy);
                    context = (context << 1) | bitmap.GetPixel(x + ox, y + oy);
                }

                foreach (var (dx, dy, adaptiveIndex) in layout.Reference)
                {
                    var (ox, oy) = adaptiveIndex == 1 ? (adaptive[2], adaptive[3]) : (dx, dy);
                    context = (context << 1) | ReferencePixel(reference, x + ox - referenceDx, y + oy - referenceDy);
                }

                if (mq.DecodeBit(contextOffset + context) == 1)
                {
                    bitmap.SetBlack(x, y);
                }
            }
        }

        return bitmap;
    }

    /// <summary>Gets a pixel of the reference bitmap; any position outside it (even one beyond the range of an integer) is white.</summary>
    private static int ReferencePixel(Jbig2Bitmap reference, long x, long y) =>
        x < 0 || y < 0 || x >= reference.Width || y >= reference.Height ? 0 : reference.GetPixel((int)x, (int)y);

    /// <summary>Tests whether the 3 x 3 reference pixels around a position all have one value (TPGRPIX), and gives it.</summary>
    private static bool TryImplicitPixel(Jbig2Bitmap reference, long x, long y, out int value)
    {
        value = ReferencePixel(reference, x, y);
        for (var j = -1; j <= 1; j++)
        {
            for (var i = -1; i <= 1; i++)
            {
                if (ReferencePixel(reference, x + i, y + j) != value)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>
    ///     Decodes a generic refinement region segment (types 40, 42 and 43; T.88 sections 7.4.7 and 6.3): refines the
    ///     intermediate region it refers to, or the part of the page it covers when it refers to none, and combines the
    ///     result onto the page (types 42 and 43) or keeps it for a later refinement (type 40).
    /// </summary>
    /// <param name="data">The buffer.</param>
    /// <param name="start">The first byte of the segment data.</param>
    /// <param name="length">The data length.</param>
    /// <param name="header">The segment header.</param>
    /// <exception cref="InvalidDataException">Thrown for malformed data or when a limit is exceeded.</exception>
    private void DecodeRefinementRegionSegment(byte[] data, int start, int length, SegmentHeader header)
    {
        const string what = "generic refinement region";
        var page = _page ?? throw Malformed($"{what} segment {header.Number} comes before the page information.");

        // The region information and the flags: GRTEMPLATE and TPGRON, then A1 and A2 for template 0
        var info = ReadRegionInformation(data, start, length, header, what, RegionInformationLength + 1);
        var flags = data[start + RegionInformationLength];
        if ((flags & 0xFC) != 0)
        {
            throw Malformed($"{what} segment {header.Number} sets a reserved flag bit.");
        }

        ChargeRegion(info.Width, info.Height, header.Number, what);
        var template = flags & 1;
        var typicalPrediction = (flags & 2) != 0;
        var position = start + RegionInformationLength + 1;
        var adaptive = NominalRefinementAdaptive;
        if (template == 0)
        {
            adaptive = ReadRefinementAdaptivePixels(data, position, start + length, header.Number);
            position += 4;
        }

        // The reference: the intermediate region the segment refers to (it must have the size of this region), or else
        // the part of the page this region covers
        Jbig2Bitmap reference;
        if (header.Referred.Length > 1)
        {
            throw Malformed($"{what} segment {header.Number} refers to {header.Referred.Length} segments; it can refine one region.");
        }

        if (header.Referred.Length == 1)
        {
            if (!_intermediateRegions.TryGetValue(header.Referred[0], out reference!))
            {
                throw Malformed($"{what} segment {header.Number} refers to segment {header.Referred[0]}, which is not an intermediate region.");
            }

            if (reference.Width != info.Width || reference.Height != info.Height)
            {
                throw Malformed($"{what} segment {header.Number} is {info.Width} x {info.Height} pixels, but the region it refines is {reference.Width} x {reference.Height}.");
            }
        }
        else
        {
            reference = new Jbig2Bitmap((int)info.Width, (int)info.Height, false);
            reference.Compose(page, -info.X, -info.Y, Jbig2Bitmap.OperatorReplace);
        }

        var mq = new MqArithmeticDecoder(RefinementContextCounts[template]);
        Jbig2Bitmap region;
        try
        {
            mq.Init(data, position, start + length - position, MaxArithmeticFillBytes);
            region = DecodeRefinement(mq, 0, (int)info.Width, (int)info.Height, template, reference, 0, 0, typicalPrediction, adaptive);
        }
        catch (InvalidDataException)
        {
            throw Malformed("an arithmetic-coded generic refinement region ends before all of its pixels are decoded.");
        }

        if (header.Type == TypeIntermediateRefinementRegion)
        {
            _intermediateRegions[header.Number] = region;
            return;
        }

        ComposeRegion(region, info.X, info.Y, info.CombinationOperator, header.Number, what);
    }
}
