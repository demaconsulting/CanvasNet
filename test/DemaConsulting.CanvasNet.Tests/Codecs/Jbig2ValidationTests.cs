using DemaConsulting.CanvasNet.Codecs;

namespace DemaConsulting.CanvasNet.Tests.Codecs;

/// <summary>
///     Fail-closed tests of the <see cref="Jbig2Codec"/>: segment types the decoder does not support are reported by
///     name, malformed structure is rejected with <see cref="InvalidDataException"/>, and every resource limit raises a
///     deterministic limit error before the memory or work it guards is spent.
/// </summary>
public class Jbig2ValidationTests
{
    // ------------------------------------------------------------------------------------------
    // Helpers
    // ------------------------------------------------------------------------------------------

    /// <summary>A valid page: 24 x 12 pixels with one arithmetic region.</summary>
    private static byte[] ValidPage() =>
        Jbig2CodecTests.OnePage(Jbig2CodecTests.Bitmap("structured", 24, 12), 24, 12, new Jbig2TestEncoder.RegionOptions());

    /// <summary>The page information segment of a 24 x 12 page.</summary>
    private static byte[] PageSegment(uint width = 24, uint height = 12) =>
        Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(width, height));

    /// <summary>Builds the data of a generic region with explicit fields, to be able to break them one by one.</summary>
    private static byte[] RegionData(uint width = 24, uint height = 12, int flags = 0, int regionFlags = 0, sbyte[]? adaptive = null)
    {
        List<byte> bytes = [];
        foreach (var value in new[] { width, height, 0u, 0u })
        {
            bytes.AddRange([(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value]);
        }

        bytes.Add((byte)regionFlags);
        bytes.Add((byte)flags);
        bytes.AddRange((adaptive ?? []).Select(a => (byte)a));
        bytes.AddRange(new byte[40]);
        return [.. bytes];
    }

    /// <summary>Patches the declared height (the low byte) of a region's data.</summary>
    private static byte[] DeclaredHeight(byte[] region, byte height)
    {
        region[7] = height;
        return region;
    }

    /// <summary>Decodes and returns the exception, which must be of the given type and carry no inner exception.</summary>
    private static T Fails<T>(byte[] data, byte[]? globals = null, Jbig2DecoderLimits? limits = null)
        where T : Exception
    {
        var ex = Assert.Throws<T>(() => Jbig2Codec.Decode(data, globals, limits ?? Jbig2DecoderLimits.Default));
        Assert.Null(ex.InnerException);
        return ex;
    }

    // ------------------------------------------------------------------------------------------
    // Unsupported features are reported by name
    // ------------------------------------------------------------------------------------------

    /// <summary>Tests that each segment type of the later steps (pattern dictionaries and halftone regions) is reported with its type number and name.</summary>
    [Theory]
    [InlineData(16, "pattern dictionary")]
    [InlineData(20, "intermediate halftone region")]
    [InlineData(22, "immediate halftone region")]
    [InlineData(23, "immediate lossless halftone region")]
    [InlineData(5, "unknown segment type")]
    [InlineData(63, "unknown segment type")]
    public void Jbig2Codec_Decode_UnsupportedSegmentType_ReportsTheTypeByName(int type, string name)
    {
        // Arrange: a valid page with the unsupported segment inserted before its region
        byte[] stream = [.. PageSegment(), .. Jbig2TestEncoder.Segment(1, type, [1, 2, 3]), .. Jbig2TestEncoder.Segment(2, 49, [])];

        // Act
        var ex = Fails<UnsupportedImageFeatureException>(stream);

        // Assert
        Assert.Equal($"jbig2-segment-type-{type}", ex.Feature);
        Assert.Equal($"JBIG2 segment type {type} ({name}) is not supported.", ex.Message);
    }

    /// <summary>Tests that an unsupported segment among the global segments is reported too.</summary>
    [Fact]
    public void Jbig2Codec_Decode_UnsupportedSegmentInGlobals_IsReported()
    {
        // Arrange: a pattern dictionary in the globals, as a halftone PDF has
        var globals = Jbig2TestEncoder.Segment(0, 16, [0, 0], page: 0);

        // Act
        var ex = Fails<UnsupportedImageFeatureException>(ValidPage(), globals);

        // Assert
        Assert.Equal("jbig2-segment-type-16", ex.Feature);
    }

    /// <summary>Tests the extended template and the color extension flags.</summary>
    [Fact]
    public void Jbig2Codec_Decode_ExtendedTemplateAndColor_AreReported()
    {
        // Arrange / Act
        var extended = Fails<UnsupportedImageFeatureException>([.. PageSegment(), .. Jbig2TestEncoder.Segment(1, 38, RegionData(flags: 0x10))]);
        var color = Fails<UnsupportedImageFeatureException>([.. PageSegment(), .. Jbig2TestEncoder.Segment(1, 38, RegionData(regionFlags: 0x08))]);

        // Assert
        Assert.Equal("jbig2-extended-template", extended.Feature);
        Assert.Equal("jbig2-color-extension", color.Feature);
    }

    /// <summary>Tests that a stream that starts with a file header is reported, not read as segments.</summary>
    [Fact]
    public void Jbig2Codec_Decode_FileHeader_IsReported()
    {
        // Arrange: the identification string of a stand-alone file, then a flags byte and a page count
        byte[] stream = [0x97, 0x4A, 0x42, 0x32, 0x0D, 0x0A, 0x1A, 0x0A, 0x01, 0x00, 0x00, 0x00, 0x01, .. ValidPage()];

        // Act
        var ex = Fails<UnsupportedImageFeatureException>(stream);

        // Assert
        Assert.Equal("jbig2-file-header", ex.Feature);
    }

    /// <summary>Tests that a second page is reported instead of mixing it into the first.</summary>
    [Fact]
    public void Jbig2Codec_Decode_SecondPage_IsReported()
    {
        // Arrange
        byte[] stream = [.. ValidPage(), .. Jbig2TestEncoder.Segment(3, 48, Jbig2TestEncoder.PageInformation(8, 8), page: 2)];

        // Act
        var ex = Fails<UnsupportedImageFeatureException>(stream);

        // Assert
        Assert.Equal("jbig2-multiple-pages", ex.Feature);
    }

    // ------------------------------------------------------------------------------------------
    // Malformed structure
    // ------------------------------------------------------------------------------------------

    /// <summary>Tests every truncation of a valid stream: each prefix that is not a whole number of segments is rejected.</summary>
    [Fact]
    public void Jbig2Codec_Decode_EveryTruncation_FailsClosed()
    {
        // Arrange: every prefix that is not a whole number of segments
        var valid = ValidPage();
        var endOfPageLength = Jbig2TestEncoder.Segment(2, 49, []).Length;
        var pageLength = PageSegment().Length;

        for (var length = 0; length < valid.Length - endOfPageLength; length++)
        {
            // The page information alone is a valid (blank) page
            if (length == pageLength)
            {
                continue;
            }

            // Act / Assert: no other exception type escapes
            var cut = valid[..length];
            Assert.ThrowsAny<InvalidDataException>(() => Jbig2Codec.Decode(cut));
        }
    }

    /// <summary>Tests the structural errors one by one, each with its own message and no inner exception.</summary>
    [Theory]
    [InlineData("no segments", "holds no page information")]
    [InlineData("region before page", "comes before the page information")]
    [InlineData("stripe before page", "comes before the page information")]
    [InlineData("page too short", "has 18 data bytes instead of 19")]
    [InlineData("zero page width", "page width 0")]
    [InlineData("zero page height", "page height 0")]
    [InlineData("region too short", "has only 10 data bytes")]
    [InlineData("zero region width", "a region needs both sides")]
    [InlineData("zero region height", "a region needs both sides")]
    [InlineData("bad combination operator", "reserved combination operator 5")]
    [InlineData("template pixel below", "which is not yet decoded")]
    [InlineData("template pixel right", "which is not yet decoded")]
    [InlineData("template pixels truncated", "truncated in its template pixels")]
    [InlineData("stripe wrong length", "has 3 data bytes instead of 4")]
    [InlineData("unknown length on other type", "unknown data length")]
    [InlineData("unknown length without marker", "no end marker")]
    [InlineData("row count over height", "more than the 12 its header declares")]
    [InlineData("data past end", "the data of segment 1 is truncated")]
    [InlineData("header truncated", "a segment header is truncated")]
    [InlineData("referred count 5", "not a valid count")]
    [InlineData("mmr damaged", "an MMR generic region is damaged")]
    public void Jbig2Codec_Decode_MalformedStructure_IsRejected(string scenario, string expectedMessage)
    {
        // Arrange
        var stream = scenario switch
        {
            "no segments" => Jbig2TestEncoder.Segment(0, 49, []),
            "region before page" => Jbig2TestEncoder.Segment(0, 38, RegionData()),
            "stripe before page" => Jbig2TestEncoder.Segment(0, 50, Jbig2TestEncoder.EndOfStripe(3)),
            "page too short" => Jbig2TestEncoder.Segment(0, 48, new byte[18]),
            "zero page width" => Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(0, 5)),
            "zero page height" => Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(5, 0)),
            "region too short" => [.. PageSegment(), .. Jbig2TestEncoder.Segment(1, 38, new byte[10])],
            "zero region width" => [.. PageSegment(), .. Jbig2TestEncoder.Segment(1, 38, RegionData(width: 0))],
            "zero region height" => [.. PageSegment(), .. Jbig2TestEncoder.Segment(1, 38, RegionData(height: 0))],
            "bad combination operator" => [.. PageSegment(), .. Jbig2TestEncoder.Segment(1, 38, RegionData(regionFlags: 5, adaptive: [3, -1, -3, -1, 2, -2, -2, -2]))],
            "template pixel below" => [.. PageSegment(), .. Jbig2TestEncoder.Segment(1, 38, RegionData(adaptive: [3, 1, -3, -1, 2, -2, -2, -2]))],
            "template pixel right" => [.. PageSegment(), .. Jbig2TestEncoder.Segment(1, 38, RegionData(adaptive: [3, -1, -3, -1, 2, -2, 0, 0]))],
            "template pixels truncated" => [.. PageSegment(), .. Jbig2TestEncoder.Segment(1, 38, RegionData(adaptive: [3, -1])[..20])],
            "stripe wrong length" => [.. PageSegment(), .. Jbig2TestEncoder.Segment(1, 50, [0, 0, 3])],
            "unknown length on other type" => [.. PageSegment(), .. Jbig2TestEncoder.Segment(1, 50, [0, 0, 0, 3], unknownLength: true)],
            "unknown length without marker" => [.. PageSegment(), .. Jbig2TestEncoder.Segment(1, 38, RegionData(adaptive: [3, -1, -3, -1, 2, -2, -2, -2])[..30], unknownLength: true)],
            "row count over height" => [.. PageSegment(), .. Jbig2TestEncoder.Segment(1, 38, DeclaredHeight(Jbig2TestEncoder.GenericRegion(Jbig2CodecTests.Bitmap("random", 24, 20), 24, 20, new Jbig2TestEncoder.RegionOptions(), unknownLength: true), 12), unknownLength: true)],
            "data past end" => [.. PageSegment(), .. Jbig2TestEncoder.Segment(1, 38, RegionData())[..^30]],
            "header truncated" => [.. PageSegment(), 0, 0, 0],
            "referred count 5" => [.. PageSegment(), 0, 0, 0, 1, 38, 0xA0, 0, 0, 0, 0, 0, 0],
            _ => [.. PageSegment(), .. Jbig2TestEncoder.Segment(1, 38, RegionData(flags: 1, adaptive: [])[..18])],
        };

        // Act
        var ex = Fails<InvalidDataException>(stream);

        // Assert
        Assert.StartsWith("Invalid JBIG2 data: ", ex.Message, StringComparison.Ordinal);
        Assert.Contains(expectedMessage, ex.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Tests that reserved flag bits and reserved combination operators are rejected as malformed data, with the page
    ///     allowing a region to override the operator or not, and before the region is charged (a region-pixel limit that
    ///     the region would exceed does not change the error).
    /// </summary>
    [Theory]
    [InlineData("region flag 4", "reserved region flag bit")]
    [InlineData("region flag 7", "reserved region flag bit")]
    [InlineData("operator 5", "reserved combination operator 5")]
    [InlineData("operator 6", "reserved combination operator 6")]
    [InlineData("operator 7 without override", "reserved combination operator 7")]
    [InlineData("generic flag 5", "sets a reserved flag bit")]
    [InlineData("generic flag 6", "sets a reserved flag bit")]
    [InlineData("generic flag 7", "sets a reserved flag bit")]
    [InlineData("page flag 7", "page information sets a reserved flag bit")]
    public void Jbig2Codec_Decode_ReservedFlagsAndOperators_AreRejectedBeforeCharging(string scenario, string expectedMessage)
    {
        // Arrange: a region of 288 pixels with a total-pixel limit of 100, so that charging it would fail first
        var adaptive = new sbyte[] { 3, -1, -3, -1, 2, -2, -2, -2 };
        var page = PageSegment();
        var region = RegionData(adaptive: adaptive);
        switch (scenario)
        {
            case "region flag 4":
                region = RegionData(regionFlags: 0x10, adaptive: adaptive);
                break;
            case "region flag 7":
                region = RegionData(regionFlags: 0x80, adaptive: adaptive);
                break;
            case "operator 5":
                region = RegionData(regionFlags: 5, adaptive: adaptive);
                break;
            case "operator 6":
                region = RegionData(regionFlags: 6, adaptive: adaptive);
                break;
            case "operator 7 without override":
                page = Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(24, 12, overrideAllowed: false));
                region = RegionData(regionFlags: 7, adaptive: adaptive);
                break;
            case "generic flag 5":
                region = RegionData(flags: 0x20, adaptive: adaptive);
                break;
            case "generic flag 6":
                region = RegionData(flags: 0x40, adaptive: adaptive);
                break;
            case "generic flag 7":
                region = RegionData(flags: 0x80, adaptive: adaptive);
                break;
            default:
                page = Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(24, 12).Select((b, i) => i == 16 ? (byte)(b | 0x80) : b).ToArray());
                break;
        }

        byte[] stream = [.. page, .. Jbig2TestEncoder.Segment(1, 38, region)];
        var limits = new Jbig2DecoderLimits { MaxRegionPixels = 100 };

        // Act
        var ex = Fails<InvalidDataException>(stream, limits: limits);

        // Assert
        Assert.StartsWith("Invalid JBIG2 data: ", ex.Message, StringComparison.Ordinal);
        Assert.Contains(expectedMessage, ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("limit", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>Tests that the same region with its flags valid is charged against the limit (so the test above proves the order).</summary>
    [Fact]
    public void Jbig2Codec_Decode_RegionWithValidFlagsOverTheLimit_IsChargedAndRejected()
    {
        // Arrange
        byte[] stream = [.. PageSegment(), .. Jbig2TestEncoder.Segment(1, 38, RegionData(adaptive: [3, -1, -3, -1, 2, -2, -2, -2]))];

        // Act
        var ex = Fails<InvalidDataException>(stream, limits: new Jbig2DecoderLimits { MaxRegionPixels = 100 });

        // Assert
        Assert.Contains("limit of 100 pixels", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>Tests that an unknown segment type is reported even when its data length is huge or the data is missing.</summary>
    [Fact]
    public void Jbig2Codec_Decode_UnsupportedSegmentWithMissingData_IsStillReportedByName()
    {
        // Arrange: a pattern dictionary header that claims more data than the stream has
        var stream = Jbig2TestEncoder.Segment(0, 16, [1, 2, 3])[..^2];

        // Act
        var ex = Fails<UnsupportedImageFeatureException>(stream);

        // Assert
        Assert.Equal("jbig2-segment-type-16", ex.Feature);
    }

    // ------------------------------------------------------------------------------------------
    // Resource limits
    // ------------------------------------------------------------------------------------------

    /// <summary>Tests that each limit raises its own error, and that the same stream passes with the default limits.</summary>
    [Theory]
    [InlineData("input", "larger than the limit of 100 bytes")]
    [InlineData("width", "page width 24 is outside 1 to the limit of 16")]
    [InlineData("height", "page height 12 is outside 1 to the limit of 8")]
    [InlineData("pixels", "page is 24 x 12 pixels; the limit is 200 pixels")]
    [InlineData("region pixels", "total more than the limit of 400 pixels")]
    [InlineData("segments", "more than the limit of 2 segments")]
    [InlineData("segment bytes", "limit is 20")]
    [InlineData("region width", "limits are 8 x 100")]
    public void Jbig2Codec_Decode_Limits_AreEnforced(string limit, string expectedMessage)
    {
        // Arrange: tight limits one at a time; the page is 24 x 12 with a region of the same size
        var stream = ValidPage();
        var limits = limit switch
        {
            "input" => new Jbig2DecoderLimits { MaxInputBytes = 100 },
            "width" => new Jbig2DecoderLimits { MaxWidth = 16 },
            "height" => new Jbig2DecoderLimits { MaxHeight = 8 },
            "pixels" => new Jbig2DecoderLimits { MaxPixels = 200 },
            "region pixels" => new Jbig2DecoderLimits { MaxRegionPixels = 400 },
            "segments" => new Jbig2DecoderLimits { MaxSegments = 2 },
            "segment bytes" => new Jbig2DecoderLimits { MaxSegmentDataBytes = 20 },
            _ => new Jbig2DecoderLimits { MaxWidth = 8, MaxHeight = 100 },
        };
        if (limit == "region pixels")
        {
            // Two regions of 288 pixels pass the page limit but not the total
            stream = [.. stream, .. Jbig2TestEncoder.Segment(3, 38, Jbig2TestEncoder.GenericRegion(Jbig2CodecTests.Bitmap("black", 24, 12), 24, 12, new Jbig2TestEncoder.RegionOptions()))];
        }

        if (limit == "region width")
        {
            // A page within the limits, a region wider than them
            stream = [.. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(8, 12)), .. Jbig2TestEncoder.Segment(1, 38, RegionData())];
        }

        // Act
        var ex = Fails<InvalidDataException>(stream, limits: limits);

        // Assert
        Assert.Contains(expectedMessage, ex.Message, StringComparison.Ordinal);
        if (limit != "region width" && limit != "region pixels")
        {
            Assert.NotNull(Jbig2Codec.Decode(stream));
        }
    }

    /// <summary>Tests that a region of unknown height that grows the page past the height or pixel limit is rejected before it is allocated.</summary>
    [Theory]
    [InlineData(0xFFFFFFF0u, "over the page height limit")]
    [InlineData(1000u, "pixels; the limit is")]
    public void Jbig2Codec_Decode_PageGrowth_IsBounded(uint y, string expectedMessage)
    {
        // Arrange: a page of unknown height and a region far below the first rows
        byte[] stream =
        [
            .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(100, Jbig2TestEncoder.UnknownHeight, striped: true)),
            .. Jbig2TestEncoder.Segment(1, 38, Jbig2TestEncoder.GenericRegion(Jbig2CodecTests.Bitmap("blank", 24, 12), 24, 12, new Jbig2TestEncoder.RegionOptions(Y: y))),
        ];
        var limits = new Jbig2DecoderLimits { MaxPixels = 50000 };

        // Act
        var ex = Fails<InvalidDataException>(stream, limits: limits);

        // Assert
        Assert.Contains(expectedMessage, ex.Message, StringComparison.Ordinal);
    }

    /// <summary>Tests that a stripe end beyond the limits is rejected.</summary>
    [Fact]
    public void Jbig2Codec_Decode_StripeEndBeyondLimit_IsRejected()
    {
        // Arrange
        byte[] stream =
        [
            .. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(10, Jbig2TestEncoder.UnknownHeight, striped: true)),
            .. Jbig2TestEncoder.Segment(1, 50, Jbig2TestEncoder.EndOfStripe(1_000_000)),
        ];

        // Act
        var ex = Fails<InvalidDataException>(stream);

        // Assert
        Assert.Contains("over the limit of 8192", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>Tests that a page of unknown height that never gets a row is rejected.</summary>
    [Fact]
    public void Jbig2Codec_Decode_PageWithoutRows_IsRejected()
    {
        // Arrange
        var stream = Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(10, Jbig2TestEncoder.UnknownHeight, striped: true));

        // Act
        var ex = Fails<InvalidDataException>(stream);

        // Assert
        Assert.Contains("the page has no rows", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>Tests that invalid limits are rejected up front.</summary>
    [Theory]
    [InlineData(0, 1, 1)]
    [InlineData(1, 0, 1)]
    [InlineData(1, 1, 0)]
    [InlineData(1, 1, -5)]
    public void Jbig2DecoderLimits_InvalidValues_AreRejected(int inputBytes, int width, int segments)
    {
        // Arrange
        var limits = new Jbig2DecoderLimits { MaxInputBytes = inputBytes, MaxWidth = width, MaxSegments = segments };

        // Act / Assert
        Assert.Throws<ArgumentOutOfRangeException>(() => Jbig2Codec.Decode(ValidPage(), null, limits));
    }

    // ------------------------------------------------------------------------------------------
    // Hostile data
    // ------------------------------------------------------------------------------------------

    /// <summary>
    ///     Tests that corrupting every byte of valid streams of every coding never makes the decoder throw anything but the
    ///     documented exceptions, or allocate beyond the (tight) limits.
    /// </summary>
    [Fact]
    public void Jbig2Codec_Decode_CorruptedStreams_OnlyDocumentedExceptionsEscape()
    {
        // Arrange: tight limits keep every mutated size small
        var limits = new Jbig2DecoderLimits { MaxWidth = 512, MaxHeight = 512, MaxPixels = 1 << 14, MaxRegionPixels = 1 << 16 };
        var streams = new[]
        {
            ValidPage(),
            Jbig2CodecTests.OnePage(Jbig2CodecTests.Bitmap("random", 24, 12), 24, 12, new Jbig2TestEncoder.RegionOptions(Mmr: true)),
            Jbig2CodecTests.OnePage(Jbig2CodecTests.Bitmap("random", 24, 12), 24, 12, new Jbig2TestEncoder.RegionOptions(Template: 1, Typical: true)),
        };
        var random = new Random(77);

        foreach (var stream in streams)
        {
            for (var i = 0; i < stream.Length; i++)
            {
                foreach (var value in new byte[] { 0x00, 0xFF, (byte)random.Next(256) })
                {
                    var mutated = (byte[])stream.Clone();
                    mutated[i] = value;

                    // Act
                    var ex = Record.Exception(() => Jbig2Codec.Decode(mutated, null, limits));

                    // Assert: success, or one of the documented failures
                    Assert.True(
                        ex is null or InvalidDataException or UnsupportedImageFeatureException,
                        $"byte {i} set to {value:X2} raised {ex?.GetType().Name}: {ex?.Message}");
                }
            }
        }
    }

    /// <summary>Tests that an arithmetic region whose coded data is cut short is rejected, for every template and prediction setting.</summary>
    [Theory]
    [InlineData(0, false, 8)]
    [InlineData(0, true, 100)]
    [InlineData(1, false, 100)]
    [InlineData(2, true, 8)]
    [InlineData(3, false, 200)]
    public void Jbig2Codec_Decode_ArithmeticDataEndingEarly_IsRejected(int template, bool typical, int keptBytes)
    {
        // Arrange: noise coded in full, then the coded data cut to keptBytes (which also removes the end marker)
        var pixels = Jbig2CodecTests.Bitmap("random", 64, 64);
        var options = new Jbig2TestEncoder.RegionOptions(Template: template, Typical: typical);
        var region = Jbig2TestEncoder.GenericRegion(pixels, 64, 64, options);
        var header = 18 + (template == 0 ? 8 : 2);
        byte[] cut = [.. region[..(header + keptBytes)]];
        byte[] stream = [.. Jbig2TestEncoder.Segment(0, 48, Jbig2TestEncoder.PageInformation(64, 64)), .. Jbig2TestEncoder.Segment(1, 38, cut)];

        // Act
        var ex = Fails<InvalidDataException>(stream);

        // Assert
        Assert.Contains("ends before all of its pixels are decoded", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>Tests that a valid region is never rejected by the fill bound, whatever it codes, and that a blank tail may be cut.</summary>
    [Fact]
    public void Jbig2Codec_Decode_FillBound_AcceptsEveryTerminatedRegion()
    {
        // Arrange / Act / Assert: every kind of bitmap at several sizes, in every template
        foreach (var template in Enumerable.Range(0, 4))
        {
            foreach (var kind in Jbig2CodecTests.Kinds)
            {
                foreach (var (w, h) in new[] { (1, 1), (13, 9), (64, 64), (200, 40) })
                {
                    var pixels = Jbig2CodecTests.Bitmap(kind, w, h);
                    var stream = Jbig2CodecTests.OnePage(pixels, w, h, new Jbig2TestEncoder.RegionOptions(Template: template, Typical: template % 2 == 1));
                    Assert.Equal(pixels, Jbig2CodecTests.Pixels(Jbig2Codec.Decode(stream)));
                }
            }
        }
    }

    /// <summary>Tests the reference and retain-flag rules of the segment header, each with its own message.</summary>
    [Theory]
    [InlineData("unknown reference", "does not precede it")]
    [InlineData("self reference", "does not precede it")]
    [InlineData("forward reference", "does not precede it")]
    [InlineData("duplicate number", "used by more than one segment")]
    [InlineData("too many references", "but only 2 precede it")]
    [InlineData("retain flags short form", "sets retain flags beyond its 0 referred-to")]
    [InlineData("retain flags long form", "sets retain flags beyond its 5 referred-to")]
    [InlineData("region with reference", "refers to other segments")]
    [InlineData("region of another page", "is associated with page 2, but the page is 1")]
    [InlineData("region of the globals", "is associated with page 0, but the page is 1")]
    [InlineData("stripe of another page", "is associated with page 3, but the page is 1")]
    public void Jbig2Codec_Decode_SegmentReferencesAndPages_AreValidated(string scenario, string expectedMessage)
    {
        // Arrange: a page (number 0), an extension segment (1) and a region or another segment that breaks one rule
        var region = Jbig2TestEncoder.GenericRegion(Jbig2CodecTests.Bitmap("random", 24, 12), 24, 12, new Jbig2TestEncoder.RegionOptions());
        byte[] comment = [0x20, 0, 0, 0, 65];
        var prefix = (byte[])[.. PageSegment(), .. Jbig2TestEncoder.Segment(1, 62, comment)];
        byte[] stream = scenario switch
        {
            "unknown reference" => [.. prefix, .. Jbig2TestEncoder.Segment(5, 62, comment, referred: [3])],
            "self reference" => [.. prefix, .. Jbig2TestEncoder.Segment(5, 62, comment, referred: [5])],
            "forward reference" => [.. prefix, .. Jbig2TestEncoder.Segment(2, 62, comment, referred: [5])],
            "duplicate number" => [.. prefix, .. Jbig2TestEncoder.Segment(1, 62, comment)],
            "too many references" => [.. prefix, .. Jbig2TestEncoder.Segment(2, 62, comment, referred: [0, 1, 0])],
            "retain flags short form" => [.. prefix, .. PatchRetain(Jbig2TestEncoder.Segment(2, 62, comment), 0x04)],
            "retain flags long form" => [.. prefix, .. Jbig2TestEncoder.Segment(2, 62, comment), .. Jbig2TestEncoder.Segment(3, 62, comment), .. Jbig2TestEncoder.Segment(4, 62, comment), .. Jbig2TestEncoder.Segment(5, 62, comment), .. Jbig2TestEncoder.Segment(6, 62, comment), .. PatchLongRetain(Jbig2TestEncoder.Segment(7, 62, comment, referred: [1, 2, 3, 4, 5]), 0x40)],
            "region with reference" => [.. prefix, .. Jbig2TestEncoder.Segment(2, 38, region, referred: [1])],
            "region of another page" => [.. prefix, .. Jbig2TestEncoder.Segment(2, 38, region, page: 2)],
            "region of the globals" => [.. prefix, .. Jbig2TestEncoder.Segment(2, 38, region, page: 0)],
            _ => [.. prefix, .. Jbig2TestEncoder.Segment(2, 50, Jbig2TestEncoder.EndOfStripe(3), page: 3)],
        };

        // Act
        var ex = Fails<InvalidDataException>(stream);

        // Assert
        Assert.Contains(expectedMessage, ex.Message, StringComparison.Ordinal);
    }

    /// <summary>Sets retain bits in the count byte of a short-form segment header (the byte after the number and flags).</summary>
    private static byte[] PatchRetain(byte[] segment, byte bits)
    {
        segment[5] |= bits;
        return segment;
    }

    /// <summary>Sets bits in the retain byte of a long-form segment header (after the four-byte count).</summary>
    private static byte[] PatchLongRetain(byte[] segment, byte bits)
    {
        segment[9] |= bits;
        return segment;
    }

    /// <summary>Tests that the search for the end marker of an unknown-length region is bounded by the segment limit and ignores a marker that is only template pixel bytes.</summary>
    [Fact]
    public void Jbig2Codec_Decode_UnknownLength_MarkerSearchIsBounded()
    {
        // Arrange: a region whose end marker lies beyond a tight segment limit
        var region = Jbig2TestEncoder.GenericRegion(Jbig2CodecTests.Bitmap("random", 40, 30), 40, 30, new Jbig2TestEncoder.RegionOptions(), unknownLength: true);
        byte[] stream = [.. PageSegment(40, 30), .. Jbig2TestEncoder.Segment(1, 38, region, unknownLength: true)];

        // Act
        var ex = Fails<InvalidDataException>(stream, limits: new Jbig2DecoderLimits { MaxSegmentDataBytes = 100 });

        // Assert: with the limit lifted the same stream decodes
        Assert.Contains("no end marker within the segment limit", ex.Message, StringComparison.Ordinal);
        Assert.Equal(40, Jbig2Codec.Decode(stream).Width);
    }

    /// <summary>Tests that the marker and the row-count trailer are charged to the segment limit.</summary>
    [Fact]
    public void Jbig2Codec_Decode_UnknownLength_TrailerIsChargedToTheLimit()
    {
        // Arrange: a small region; the limit allows exactly its data (marker and trailer included) or one byte less
        var region = Jbig2TestEncoder.GenericRegion(Jbig2CodecTests.Bitmap("black", 8, 4), 8, 4, new Jbig2TestEncoder.RegionOptions(Mmr: true), unknownLength: true);
        byte[] stream = [.. PageSegment(8, 4), .. Jbig2TestEncoder.Segment(1, 38, region, unknownLength: true)];

        // Act / Assert
        Assert.Equal(8, Jbig2Codec.Decode(stream, null, new Jbig2DecoderLimits { MaxSegmentDataBytes = region.Length }).Width);
        Fails<InvalidDataException>(stream, limits: new Jbig2DecoderLimits { MaxSegmentDataBytes = region.Length - 1 });
    }

    /// <summary>Tests that the extended template is reported for an unknown-length region before any scan.</summary>
    [Fact]
    public void Jbig2Codec_Decode_UnknownLengthExtendedTemplate_IsReported()
    {
        // Arrange
        var region = RegionData(flags: 0x10);
        byte[] stream = [.. PageSegment(), .. Jbig2TestEncoder.Segment(1, 38, region, unknownLength: true)];

        // Act
        var ex = Fails<UnsupportedImageFeatureException>(stream);

        // Assert
        Assert.Equal("jbig2-extended-template", ex.Feature);
    }
}
