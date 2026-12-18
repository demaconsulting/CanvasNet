namespace DemaConsulting.CanvasNet.Codecs;

/// <summary>
///     The state of one JBIG2 decode: reads the segments of the embedded stream organization, keeps the page bitmap,
///     the symbol dictionaries, code tables and intermediate regions decoded so far, and dispatches each segment to its
///     decoder (see <c>Jbig2Decoder.GenericRegion.cs</c>, <c>Jbig2Decoder.SymbolDictionary.cs</c>,
///     <c>Jbig2Decoder.TextRegion.cs</c> and <c>Jbig2Decoder.Refinement.cs</c> for the regions and dictionaries).
/// </summary>
/// <remarks>
///     One instance decodes one image and is then discarded; it holds the limits, the counters that bound the total
///     work, and the page. It is not thread-safe and is internal: <see cref="Jbig2Codec"/> is the public entry point.
/// </remarks>
internal sealed partial class Jbig2Decoder
{
    /// <summary>The segment type of an immediate generic region.</summary>
    private const int TypeImmediateGenericRegion = 38;

    /// <summary>The segment type of an immediate lossless generic region.</summary>
    private const int TypeImmediateLosslessGenericRegion = 39;

    /// <summary>The segment type of the page information.</summary>
    private const int TypePageInformation = 48;

    /// <summary>The segment type of the end of a page.</summary>
    private const int TypeEndOfPage = 49;

    /// <summary>The segment type of the end of a stripe.</summary>
    private const int TypeEndOfStripe = 50;

    /// <summary>The segment type of the end of the file.</summary>
    private const int TypeEndOfFile = 51;

    /// <summary>The segment type of the profiles.</summary>
    private const int TypeProfiles = 52;

    /// <summary>The segment type of an extension (comments and the like).</summary>
    private const int TypeExtension = 62;

    /// <summary>The segment type of an intermediate halftone region (a refinement region may refine one; it is not decoded yet).</summary>
    private const int TypeIntermediateHalftoneRegion = 20;

    /// <summary>The data length value that means "unknown": only an immediate generic region may use it.</summary>
    private const uint UnknownDataLength = 0xFFFFFFFF;

    /// <summary>The height value of the page information that means "unknown": the stripes tell the height.</summary>
    private const uint UnknownPageHeight = 0xFFFFFFFF;

    /// <summary>The number of data bytes of a page information segment.</summary>
    private const int PageInformationLength = 19;

    /// <summary>The identification string that starts a stand-alone JBIG2 file (ITU-T T.88 section D.4.1).</summary>
    private static readonly byte[] FileHeaderId = [0x97, 0x4A, 0x42, 0x32, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>The resource limits.</summary>
    private readonly Jbig2DecoderLimits _limits;

    /// <summary>The number of segments read so far.</summary>
    private int _segmentCount;

    /// <summary>The region pixels decoded so far (the work counter).</summary>
    private long _regionPixels;

    /// <summary>The page bitmap, or <see langword="null"/> before the page information.</summary>
    private Jbig2Bitmap? _page;

    /// <summary>Whether the page information declared its height (otherwise the stripes tell it).</summary>
    private bool _pageHeightKnown;

    /// <summary>The number of rows the last end-of-stripe segment declared, or 0 when there was none.</summary>
    private int _stripeRows;

    /// <summary>The numbers of the segments read so far (the referred-to segments must be among them).</summary>
    private readonly HashSet<uint> _segmentNumbers = [];

    /// <summary>The type and the page association of each segment read so far, for the validation of what a segment refers to.</summary>
    private readonly Dictionary<uint, (int Type, uint Page)> _segmentOrigins = [];

    /// <summary>The page's default combination operator (0 OR, 1 AND, 2 XOR, 3 XNOR), from the page information.</summary>
    private int _pageOperator;

    /// <summary>Whether a region may use a combination operator other than the page's default.</summary>
    private bool _operatorOverride;

    /// <summary>The page number: the page association of the page information segment.</summary>
    private uint _pageNumber;

    /// <summary>Initializes a decoder.</summary>
    /// <param name="limits">The validated resource limits.</param>
    public Jbig2Decoder(Jbig2DecoderLimits limits) => _limits = limits;

    /// <summary>Decodes the global segments (if any) and then the image's own segments into the page.</summary>
    /// <param name="data">The image's segments.</param>
    /// <param name="globals">The global segments, or <see langword="null"/>.</param>
    /// <returns>The decoded page.</returns>
    /// <exception cref="InvalidDataException">Thrown for malformed data or when a limit is exceeded.</exception>
    /// <exception cref="UnsupportedImageFeatureException">Thrown for a feature the decoder does not support.</exception>
    public Jbig2Image Decode(byte[] data, byte[]? globals)
    {
        // Reject oversized input first: nothing below allocates by the input's size, but the limit is a contract
        if ((long)data.Length + (globals?.Length ?? 0) > _limits.MaxInputBytes)
        {
            throw Malformed($"the input is larger than the limit of {_limits.MaxInputBytes} bytes.");
        }

        // Global segments come first (ISO 32000-1 7.4.7), then the image's own, as one sequence of segments
        if (globals is not null)
        {
            ProcessSegments(globals);
        }

        ProcessSegments(data);

        var page = _page ?? throw Malformed("the data holds no page information segment.");

        // A page of unknown height is as tall as its last stripe says, or else as tall as its regions reach
        if (!_pageHeightKnown)
        {
            if (_stripeRows > 0)
            {
                page.Truncate(_stripeRows);
            }

            if (page.Height < 1)
            {
                throw Malformed("the page has no rows: no end-of-stripe segment and no region gave it a height.");
            }
        }

        var bytes = new byte[page.Stride * page.Height];
        Buffer.BlockCopy(page.Data, 0, bytes, 0, bytes.Length);
        return new Jbig2Image(page.Width, page.Height, bytes);
    }

    /// <summary>Creates the exception of malformed data.</summary>
    /// <param name="message">What is wrong, without a leading prefix.</param>
    /// <returns>The exception to throw.</returns>
    internal static InvalidDataException Malformed(string message) => new("Invalid JBIG2 data: " + message);

    /// <summary>Reads a big-endian 32-bit value; the caller has checked the bounds.</summary>
    private static uint ReadUInt32(byte[] data, int position) =>
        ((uint)data[position] << 24) | ((uint)data[position + 1] << 16) | ((uint)data[position + 2] << 8) | data[position + 3];

    /// <summary>Checks that <paramref name="count"/> bytes are left at <paramref name="position"/>.</summary>
    /// <param name="data">The buffer.</param>
    /// <param name="position">The first byte wanted.</param>
    /// <param name="count">The number of bytes wanted.</param>
    /// <param name="what">What is being read, for the message.</param>
    /// <exception cref="InvalidDataException">Thrown when the buffer ends sooner.</exception>
    private static void Require(byte[] data, long position, long count, string what)
    {
        if (position + count > data.Length)
        {
            throw Malformed($"{what} is truncated.");
        }
    }

    /// <summary>Reads the segments of one buffer in order (embedded organization: each header is followed by its data).</summary>
    /// <param name="data">The buffer: the global segments or the image's own.</param>
    private void ProcessSegments(byte[] data)
    {
        // A stand-alone JBIG2 file starts with an eight-byte identification string; PDF streams never do, and the
        // segments behind a file header are organized differently, so say what it is instead of reading it as a segment
        if (data.AsSpan().StartsWith(FileHeaderId))
        {
            throw new UnsupportedImageFeatureException(
                "jbig2-file-header",
                "JBIG2 data with a file header is not supported; a PDF stream holds the segments only (the embedded organization).");
        }

        var position = 0;
        while (position < data.Length)
        {
            if (++_segmentCount > _limits.MaxSegments)
            {
                throw Malformed($"the data has more than the limit of {_limits.MaxSegments} segments.");
            }

            var header = ReadSegmentHeader(data, ref position);
            RejectUnsupportedType(header.Type);
            if (header.Type == TypeEndOfFile)
            {
                // Nothing after the end of the file is part of the image
                return;
            }

            var length = ResolveDataLength(data, position, header);
            ProcessSegment(data, position, length, header);
            position += length;
        }
    }

    /// <summary>
    ///     Reads one segment header (ITU-T T.88 section 7.2) and validates its structure: the retain flags against the
    ///     number of referred-to segments, each referred-to number against the segments read so far, and the segment's
    ///     own number for uniqueness.
    /// </summary>
    /// <param name="data">The buffer.</param>
    /// <param name="position">The start of the header; advanced to the first byte of the segment data.</param>
    /// <returns>The header.</returns>
    /// <exception cref="InvalidDataException">Thrown when the header is truncated or invalid.</exception>
    private SegmentHeader ReadSegmentHeader(byte[] data, ref int position)
    {
        // Segment number (4 bytes) and flags (type in bits 0-5, page association size in bit 6)
        Require(data, position, 5, "a segment header");
        var number = ReadUInt32(data, position);
        var flags = data[position + 4];
        position += 5;
        var type = flags & 0x3F;
        var longPageAssociation = (flags & 0x40) != 0;
        if (!_segmentNumbers.Add(number))
        {
            throw Malformed($"segment number {number} is used by more than one segment.");
        }

        // The count of referred-to segments and their retain bits: one byte for up to four, else a four-byte count
        Require(data, position, 1, "a segment header");
        long referredCount = data[position] >> 5;
        if (referredCount == 7)
        {
            Require(data, position, 4, "a segment header");
            referredCount = ReadUInt32(data, position) & 0x1FFFFFFF;
            position += 4;

            // One retain bit for the segment itself and one for each referred-to segment, in as many bytes as they need;
            // the bits after them are unused and zero
            var retainBytes = (referredCount + 8) / 8;
            Require(data, position, retainBytes, "a segment header");
            var usedBits = (int)((referredCount + 1) & 7);
            if (usedBits != 0 && (data[position + retainBytes - 1] >> usedBits) != 0)
            {
                throw Malformed($"segment {number} sets retain flags beyond its {referredCount} referred-to segments.");
            }

            position += (int)retainBytes;
        }
        else if (referredCount <= 4)
        {
            // The low five bits are the retain flags of the segment and of up to four referred-to segments
            if ((data[position] & 0x1F) >> (int)(referredCount + 1) != 0)
            {
                throw Malformed($"segment {number} sets retain flags beyond its {referredCount} referred-to segments.");
            }

            position++;
        }
        else
        {
            throw Malformed($"a segment header declares {referredCount} referred-to segments, which is not a valid count.");
        }

        // A segment cannot refer to more segments than precede it: bounds the count before anything is read for it
        if (referredCount > _segmentNumbers.Count - 1)
        {
            throw Malformed($"segment {number} refers to {referredCount} segments, but only {_segmentNumbers.Count - 1} precede it.");
        }

        // The referred-to segment numbers take as many bytes each as the segment's own number needs (T.88 7.2.5);
        // each must be the number of a segment that was read before this one
        var referenceSize = 4;
        if (number <= 256)
        {
            referenceSize = 1;
        }
        else if (number <= 65536)
        {
            referenceSize = 2;
        }

        Require(data, position, referredCount * referenceSize, "a segment header");
        var referredNumbers = new uint[referredCount];
        for (var i = 0; i < referredCount; i++)
        {
            uint referred = 0;
            for (var b = 0; b < referenceSize; b++)
            {
                referred = (referred << 8) | data[position + (i * referenceSize) + b];
            }

            if (referred >= number || !_segmentNumbers.Contains(referred))
            {
                throw Malformed($"segment {number} refers to segment {referred}, which does not precede it.");
            }

            referredNumbers[i] = referred;
        }

        position += (int)(referredCount * referenceSize);

        // The page association (1 or 4 bytes) and the data length
        var associationSize = longPageAssociation ? 4 : 1;
        Require(data, position, associationSize + 4, "a segment header");
        var pageAssociation = associationSize == 4 ? ReadUInt32(data, position) : data[position];
        position += associationSize;
        var dataLength = ReadUInt32(data, position);
        position += 4;

        // The segments that make the page take no references (T.88 7.4.6 to 7.4.10), except the ones that build on other
        // segments: symbol dictionaries and text regions (dictionaries and tables) and refinement regions (one region)
        if (referredCount != 0 && type is not (TypeProfiles or TypeExtension or TypeEndOfFile) && IsSupportedType(type) && !MayRefer(type))
        {
            throw Malformed($"segment {number} (type {type}) refers to other segments, which a segment of this type cannot do.");
        }

        ValidateReferences(number, type, pageAssociation, referredNumbers);
        _segmentOrigins[number] = (type, pageAssociation);
        return new SegmentHeader(number, type, dataLength, pageAssociation, referredNumbers);
    }

    /// <summary>
    ///     Checks what a segment refers to against the rules of T.88 sections 7.3.1 and 7.3.2, in one place for every segment
    ///     type: the type of each referred-to segment, how many there may be, and the page it belongs to.
    /// </summary>
    /// <remarks>
    ///     Symbol dictionaries and text regions use symbol dictionaries and code tables; a refinement region refines the
    ///     one intermediate region it refers to, and an intermediate refinement region (type 40) must refer to one, as
    ///     the page bitmap is not an admissible reference for it. A dictionary or table belongs to the page of its user or
    ///     to no page (the global segments, page 0); an intermediate region only to the page of its user.
    /// </remarks>
    /// <param name="number">The number of the referring segment.</param>
    /// <param name="type">The type of the referring segment.</param>
    /// <param name="page">The page association of the referring segment.</param>
    /// <param name="referred">The numbers of the referred-to segments (each has been read before).</param>
    /// <exception cref="InvalidDataException">Thrown when a reference breaks a rule.</exception>
    private void ValidateReferences(uint number, int type, uint page, uint[] referred)
    {
        var refinement = type is TypeIntermediateRefinementRegion or TypeImmediateRefinementRegion or TypeImmediateLosslessRefinementRegion;
        if (refinement && (referred.Length > 1 || (type == TypeIntermediateRefinementRegion && referred.Length == 0)))
        {
            throw Malformed($"segment {number} (type {type}) refers to {referred.Length} segments, but it must refine exactly " +
                $"{(type == TypeIntermediateRefinementRegion ? "one intermediate region" : "no more than one intermediate region")}.");
        }

        foreach (var referredNumber in referred)
        {
            var (referredType, referredPage) = _segmentOrigins[referredNumber];
            if (refinement)
            {
                if (referredType is not (TypeIntermediateTextRegion or TypeIntermediateGenericRegion or TypeIntermediateRefinementRegion or TypeIntermediateHalftoneRegion))
                {
                    throw Malformed($"segment {number} (type {type}) refers to segment {referredNumber} (type {referredType}), which is not an intermediate region.");
                }

                if (referredPage != page)
                {
                    throw Malformed($"segment {number} refers to the region of segment {referredNumber}, which belongs to page {referredPage}, not to page {page}.");
                }
            }
            else if (type is TypeSymbolDictionary or TypeIntermediateTextRegion or TypeImmediateTextRegion or TypeImmediateLosslessTextRegion)
            {
                if (referredType is not (TypeSymbolDictionary or TypeCodeTable))
                {
                    throw Malformed($"segment {number} (type {type}) refers to segment {referredNumber} (type {referredType}), which is neither a symbol dictionary nor a code table.");
                }

                if (referredPage != 0 && referredPage != page)
                {
                    throw Malformed($"segment {number} refers to segment {referredNumber}, which belongs to page {referredPage}, not to page {page} or to the global segments.");
                }
            }
        }
    }

    /// <summary>Determines whether a segment of a type may refer to other segments.</summary>
    /// <param name="type">The segment type.</param>
    /// <returns><see langword="true"/> for the types that use the results of other segments.</returns>
    private static bool MayRefer(int type) =>
        type is TypeSymbolDictionary or TypeIntermediateTextRegion or TypeImmediateTextRegion or TypeImmediateLosslessTextRegion
            or TypeIntermediateRefinementRegion or TypeImmediateRefinementRegion or TypeImmediateLosslessRefinementRegion;

    /// <summary>Determines whether a segment type is one the decoder decodes or skips (see <see cref="RejectUnsupportedType"/>).</summary>
    /// <param name="type">The segment type.</param>
    /// <returns><see langword="true"/> for a supported type.</returns>
    private static bool IsSupportedType(int type) =>
        type is TypeImmediateGenericRegion or TypeImmediateLosslessGenericRegion or TypeIntermediateGenericRegion or TypePageInformation
            or TypeEndOfPage or TypeEndOfStripe or TypeEndOfFile or TypeProfiles or TypeExtension or TypeSymbolDictionary
            or TypeIntermediateTextRegion or TypeImmediateTextRegion or TypeImmediateLosslessTextRegion
            or TypeIntermediateRefinementRegion or TypeImmediateRefinementRegion or TypeImmediateLosslessRefinementRegion or TypeCodeTable;

    /// <summary>
    ///     Reports a segment type the decoder cannot use, naming it, so that the caller learns what is missing instead
    ///     of drawing a page without it.
    /// </summary>
    /// <param name="type">The segment type.</param>
    /// <exception cref="UnsupportedImageFeatureException">Thrown for every type but the supported ones.</exception>
    private static void RejectUnsupportedType(int type)
    {
        if (IsSupportedType(type))
        {
            return;
        }

        var name = type switch
        {
            16 => "pattern dictionary",
            20 => "intermediate halftone region",
            22 => "immediate halftone region",
            23 => "immediate lossless halftone region",
            _ => "unknown segment type",
        };
        throw new UnsupportedImageFeatureException(
            $"jbig2-segment-type-{type}",
            $"JBIG2 segment type {type} ({name}) is not supported.");
    }

    /// <summary>
    ///     Determines how many bytes a segment's data takes, checking it against the limits and the buffer; the data
    ///     of an immediate generic region of unknown length is found by its end marker (T.88 section 7.2.7).
    /// </summary>
    /// <param name="data">The buffer.</param>
    /// <param name="start">The first byte of the segment data.</param>
    /// <param name="header">The segment header.</param>
    /// <returns>The data length in bytes.</returns>
    /// <exception cref="InvalidDataException">Thrown when the length is over a limit, past the buffer or cannot be found.</exception>
    private int ResolveDataLength(byte[] data, int start, SegmentHeader header)
    {
        if (header.DataLength == UnknownDataLength)
        {
            if (header.Type is not (TypeImmediateGenericRegion or TypeImmediateLosslessGenericRegion))
            {
                throw Malformed($"segment {header.Number} (type {header.Type}) has an unknown data length, which only an immediate generic region may have.");
            }

            return FindGenericRegionEnd(data, start);
        }

        if (header.DataLength > _limits.MaxSegmentDataBytes)
        {
            throw Malformed($"segment {header.Number} has {header.DataLength} data bytes; the limit is {_limits.MaxSegmentDataBytes}.");
        }

        Require(data, start, header.DataLength, $"the data of segment {header.Number}");
        return (int)header.DataLength;
    }

    /// <summary>
    ///     Dispatches one segment to its decoder.
    /// </summary>
    /// <param name="data">The buffer.</param>
    /// <param name="start">The first byte of the segment data.</param>
    /// <param name="length">The data length.</param>
    /// <param name="header">The segment header.</param>
    private void ProcessSegment(byte[] data, int start, int length, SegmentHeader header)
    {
        switch (header.Type)
        {
            case TypePageInformation:
                ReadPageInformation(data, start, length, header);
                break;
            case TypeImmediateGenericRegion:
            case TypeImmediateLosslessGenericRegion:
            case TypeIntermediateGenericRegion:
                RequirePageAssociation(header);
                DecodeGenericRegionSegment(data, start, length, header);
                break;
            case TypeSymbolDictionary:
                DecodeSymbolDictionarySegment(data, start, length, header);
                break;
            case TypeCodeTable:
                ChargeTable(data, start, length, header.Number);
                _customTables[header.Number] = Jbig2HuffmanTable.Parse(data, start, length, _limits.MaxHuffmanTableLines);
                break;
            case TypeIntermediateTextRegion:
            case TypeImmediateTextRegion:
            case TypeImmediateLosslessTextRegion:
                RequirePageAssociation(header);
                DecodeTextRegionSegment(data, start, length, header);
                break;
            case TypeIntermediateRefinementRegion:
            case TypeImmediateRefinementRegion:
            case TypeImmediateLosslessRefinementRegion:
                RequirePageAssociation(header);
                DecodeRefinementRegionSegment(data, start, length, header);
                break;
            case TypeEndOfStripe:
                RequirePageAssociation(header);
                ReadEndOfStripe(data, start, length);
                break;
            case TypeEndOfPage:
                RequirePageAssociation(header);
                break;
            default:
                // Profiles and extensions (comments) do not change the page: the data is skipped
                break;
        }
    }

    /// <summary>
    ///     Checks that a page segment (a region, an end of stripe or the end of the page) belongs to the page the page
    ///     information started: the association of a page segment is the page number, never 0 (the global segments).
    /// </summary>
    /// <param name="header">The segment header.</param>
    /// <exception cref="InvalidDataException">Thrown when the segment belongs to no page or to another page.</exception>
    private void RequirePageAssociation(SegmentHeader header)
    {
        if (_page is not null && header.PageAssociation != _pageNumber)
        {
            throw Malformed($"segment {header.Number} (type {header.Type}) is associated with page {header.PageAssociation}, but the page is {_pageNumber}.");
        }
    }

    /// <summary>Reads the page information segment (T.88 section 7.4.8) and creates the page bitmap.</summary>
    /// <param name="data">The buffer.</param>
    /// <param name="start">The first byte of the segment data.</param>
    /// <param name="length">The data length.</param>
    /// <param name="header">The segment header; its page association becomes the page number.</param>
    /// <exception cref="InvalidDataException">Thrown for an invalid or oversized page.</exception>
    /// <exception cref="UnsupportedImageFeatureException">Thrown when a second page starts.</exception>
    private void ReadPageInformation(byte[] data, int start, int length, SegmentHeader header)
    {
        if (_page is not null)
        {
            throw new UnsupportedImageFeatureException("jbig2-multiple-pages", "A JBIG2 stream with more than one page is not supported.");
        }

        if (length != PageInformationLength)
        {
            throw Malformed($"the page information segment has {length} data bytes instead of {PageInformationLength}.");
        }

        var width = ReadUInt32(data, start);
        var height = ReadUInt32(data, start + 4);
        var flags = data[start + 16];
        var defaultBlack = (flags & 0x04) != 0;

        // Bit 7 of the page flags is reserved (T.88 section 7.4.8.5)
        if ((flags & 0x80) != 0)
        {
            throw Malformed("the page information sets a reserved flag bit.");
        }

        // Bits 3-4 are the page's default combination operator (OR, AND, XOR or XNOR), bit 6 says whether a region may
        // use another one (T.88 section 7.4.8.5)
        _pageOperator = (flags >> 3) & 0x03;
        _operatorOverride = (flags & 0x40) != 0;
        _pageNumber = header.PageAssociation;
        if (width == 0 || width > _limits.MaxWidth)
        {
            throw Malformed($"the page width {width} is outside 1 to the limit of {_limits.MaxWidth}.");
        }

        // A page of unknown height starts empty and grows with its regions and stripes, within the limits
        _pageHeightKnown = height != UnknownPageHeight;
        if (_pageHeightKnown)
        {
            if (height == 0 || height > _limits.MaxHeight)
            {
                throw Malformed($"the page height {height} is outside 1 to the limit of {_limits.MaxHeight}.");
            }

            CheckBitmapSize(width, height, "page");
        }

        _page = new Jbig2Bitmap((int)width, _pageHeightKnown ? (int)height : 0, defaultBlack);
    }

    /// <summary>Reads an end-of-stripe segment (T.88 section 7.4.10): the last row of the stripe, which fixes a page of unknown height.</summary>
    /// <param name="data">The buffer.</param>
    /// <param name="start">The first byte of the segment data.</param>
    /// <param name="length">The data length.</param>
    /// <exception cref="InvalidDataException">Thrown when the segment is invalid or the page would exceed the limits.</exception>
    private void ReadEndOfStripe(byte[] data, int start, int length)
    {
        var page = _page ?? throw Malformed("an end-of-stripe segment comes before the page information.");
        if (length != 4)
        {
            throw Malformed($"the end-of-stripe segment has {length} data bytes instead of 4.");
        }

        if (_pageHeightKnown)
        {
            return;
        }

        var rows = (long)ReadUInt32(data, start) + 1;
        if (rows > _limits.MaxHeight)
        {
            throw Malformed($"the page height {rows} is over the limit of {_limits.MaxHeight}.");
        }

        CheckBitmapSize(page.Width, rows, "page");
        page.GrowTo((int)rows);
        _stripeRows = Math.Max(_stripeRows, (int)rows);
    }

    /// <summary>Checks the size of a bitmap against the pixel limit before it is allocated.</summary>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="what">What the bitmap is, for the message.</param>
    /// <exception cref="InvalidDataException">Thrown when the bitmap has more pixels than the limit.</exception>
    private void CheckBitmapSize(long width, long height, string what)
    {
        if (width * height > _limits.MaxPixels)
        {
            throw Malformed($"the {what} is {width} x {height} pixels; the limit is {_limits.MaxPixels} pixels.");
        }
    }

    /// <summary>The fields of a segment header the decoder uses.</summary>
    /// <param name="Number">The segment number.</param>
    /// <param name="Type">The segment type (0 to 63).</param>
    /// <param name="DataLength">The declared data length, or <c>0xFFFFFFFF</c> for unknown.</param>
    /// <param name="PageAssociation">The page the segment belongs to (0 for a global segment).</param>
    /// <param name="Referred">The numbers of the segments this one refers to, all of them earlier segments.</param>
    private readonly record struct SegmentHeader(uint Number, int Type, uint DataLength, uint PageAssociation, uint[] Referred);
}
