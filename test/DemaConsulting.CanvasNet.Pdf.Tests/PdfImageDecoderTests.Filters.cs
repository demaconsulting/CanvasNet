using System.Text;
using DemaConsulting.CanvasNet.Canvas;

namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>Filters, predictors, CCITT parameters and bit depths of <see cref="PdfImageDecoder"/>.</summary>
public partial class PdfImageDecoderTests
{
    /// <summary>Encodes bytes as ASCII base-85 (<c>ASCII85Decode</c>) with the <c>~&gt;</c> terminator.</summary>
    private static byte[] Ascii85(byte[] data)
    {
        var text = new StringBuilder();
        for (var i = 0; i < data.Length; i += 4)
        {
            var count = Math.Min(4, data.Length - i);
            uint value = 0;
            for (var j = 0; j < 4; j++)
            {
                value = (value << 8) | (j < count ? data[i + j] : (byte)0);
            }

            if (count == 4 && value == 0)
            {
                text.Append('z');
                continue;
            }

            var chars = new char[5];
            for (var k = 4; k >= 0; k--)
            {
                chars[k] = (char)((value % 85) + 33);
                value /= 85;
            }

            text.Append(chars, 0, count + 1);
        }

        return Encoding.ASCII.GetBytes(text + "~>");
    }

    /// <summary>Encodes bytes as classic LZW using only literal codes (valid for fewer than 250 bytes), 9-bit codes.</summary>
    private static byte[] LiteralLzw(byte[] data)
    {
        var bits = new List<bool>();

        void Emit(int code)
        {
            for (var i = 8; i >= 0; i--)
            {
                bits.Add(((code >> i) & 1) != 0);
            }
        }

        Emit(256);
        foreach (var b in data)
        {
            Emit(b);
        }

        Emit(257);
        var bytes = new byte[(bits.Count + 7) / 8];
        for (var i = 0; i < bits.Count; i++)
        {
            if (bits[i])
            {
                bytes[i / 8] |= (byte)(0x80 >> (i % 8));
            }
        }

        return bytes;
    }

    /// <summary>
    ///     Applies the PNG predictors to raw rows: row <c>i</c> uses filter type <c>i % 5</c> (None, Sub, Up, Average,
    ///     Paeth), each preceded by its type byte.
    /// </summary>
    private static byte[] PngPredict(byte[][] rows, int bytesPerPixel)
    {
        var output = new List<byte>();
        var previous = new byte[rows[0].Length];
        for (var r = 0; r < rows.Length; r++)
        {
            var type = r % 5;
            output.Add((byte)type);
            var row = rows[r];
            for (var i = 0; i < row.Length; i++)
            {
                int left = i >= bytesPerPixel ? row[i - bytesPerPixel] : 0;
                int up = previous[i];
                int upLeft = i >= bytesPerPixel ? previous[i - bytesPerPixel] : 0;
                int predicted = type switch
                {
                    1 => left,
                    2 => up,
                    3 => (left + up) / 2,
                    4 => Paeth(left, up, upLeft),
                    _ => 0,
                };
                output.Add((byte)(row[i] - predicted));
            }

            previous = row;
        }

        return [.. output];
    }

    private static int Paeth(int a, int b, int c)
    {
        var p = a + b - c;
        var pa = Math.Abs(p - a);
        var pb = Math.Abs(p - b);
        var pc = Math.Abs(p - c);
        if (pa <= pb && pa <= pc)
        {
            return a;
        }

        return pb <= pc ? b : c;
    }

    /// <summary>Decodes a 3 x 2 gray image with the given filter entries and stream bytes; asserts the expected gray rows.</summary>
    private static void AssertGray3x2(byte[] stream, string filterEntries, byte[][] expectedRows)
    {
        var result = PdfImageFixture.DecodeXObject(PdfImageFixture.GrayImage(3, 2, stream, filterEntries));
        using var png = PdfImageFixture.LoadPng(result);
        for (var y = 0; y < expectedRows.Length; y++)
        {
            for (var x = 0; x < expectedRows[y].Length; x++)
            {
                PdfImageFixture.AssertPixel(png, x, y, expectedRows[y][x], expectedRows[y][x], expectedRows[y][x]);
            }
        }
    }

    private static readonly byte[][] GrayRows = [[10, 20, 30], [11, 21, 31]];

    /// <summary>Proves that Flate data decodes.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_Flate_DecodesSamples() =>
        AssertGray3x2(PdfImageFixture.Flate([10, 20, 30, 11, 21, 31]), "/Filter /FlateDecode", GrayRows);

    /// <summary>Proves that every PNG predictor type (None, Sub, Up, Average, Paeth) is undone, for gray data.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_FlateWithPngPredictors_UndoesEveryFilterType()
    {
        // Arrange: five rows, one per PNG filter type
        byte[][] rows = [[10, 20, 30], [40, 35, 60], [41, 36, 70], [90, 10, 200], [91, 12, 150]];
        var data = PdfImageFixture.Flate(PngPredict(rows, 1));

        // Act
        var result = PdfImageFixture.DecodeXObject(PdfImageFixture.GrayImage(
            3, 5, data, "/Filter /FlateDecode /DecodeParms << /Predictor 15 /Colors 1 /Columns 3 >>"));

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        for (var y = 0; y < rows.Length; y++)
        {
            for (var x = 0; x < 3; x++)
            {
                PdfImageFixture.AssertPixel(png, x, y, rows[y][x], rows[y][x], rows[y][x]);
            }
        }
    }

    /// <summary>Proves that PNG predictors work with several bytes per pixel (RGB).</summary>
    [Fact]
    public void PdfImageDecoder_Decode_FlateWithPngPredictorsOnRgb_UndoesEveryFilterType()
    {
        // Arrange: five rows of two RGB pixels
        byte[][] rows =
        [
            [1, 2, 3, 4, 5, 6],
            [10, 20, 30, 12, 22, 32],
            [100, 90, 80, 70, 60, 50],
            [5, 5, 5, 250, 250, 250],
            [0, 128, 255, 255, 128, 0],
        ];
        var data = PdfImageFixture.Flate(PngPredict(rows, 3));

        // Act
        var result = PdfImageFixture.DecodeXObject(PdfImageFixture.RgbImage(
            2, 5, data, "/Filter /FlateDecode /DecodeParms << /Predictor 15 /Colors 3 /Columns 2 >>"));

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        for (var y = 0; y < rows.Length; y++)
        {
            for (var x = 0; x < 2; x++)
            {
                PdfImageFixture.AssertPixel(png, x, y, rows[y][3 * x], rows[y][(3 * x) + 1], rows[y][(3 * x) + 2]);
            }
        }
    }

    /// <summary>Proves that the TIFF horizontal-differencing predictor is undone.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_FlateWithTiffPredictor_UndoesDifferencing() =>
        AssertGray3x2(
            PdfImageFixture.Flate([10, 10, 10, 11, 10, 10]),
            "/Filter /FlateDecode /DecodeParms << /Predictor 2 /Colors 1 /Columns 3 >>",
            [[10, 20, 30], [11, 21, 31]]);

    /// <summary>Proves that LZW data decodes.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_Lzw_DecodesSamples() =>
        AssertGray3x2(LiteralLzw([10, 20, 30, 11, 21, 31]), "/Filter /LZWDecode", GrayRows);

    /// <summary>Proves that LZW data with a PNG predictor decodes.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_LzwWithPredictor_DecodesSamples() =>
        AssertGray3x2(
            LiteralLzw(PngPredict(GrayRows, 1)),
            "/Filter /LZWDecode /DecodeParms << /Predictor 12 /Colors 1 /Columns 3 >>",
            GrayRows);

    /// <summary>Proves that run-length data (a literal run and a repeat run) decodes.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_RunLength_DecodesSamples() =>
        AssertGray3x2(
            [2, 10, 20, 30, 254, 11, 128],
            "/Filter /RunLengthDecode",
            [[10, 20, 30], [11, 11, 11]]);

    /// <summary>Proves that ASCII hexadecimal data decodes.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_AsciiHex_DecodesSamples() =>
        AssertGray3x2(Encoding.ASCII.GetBytes("0A141E 0B151F>"), "/Filter /ASCIIHexDecode", GrayRows);

    /// <summary>Proves that ASCII base-85 data decodes.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_Ascii85_DecodesSamples() =>
        AssertGray3x2(Ascii85([10, 20, 30, 11, 21, 31]), "/Filter /ASCII85Decode", GrayRows);

    /// <summary>Proves that a chain of filters (ASCII85 then Flate with a predictor) is decoded in order.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_FilterChain_DecodesInOrder() =>
        AssertGray3x2(
            Ascii85(PdfImageFixture.Flate(PngPredict(GrayRows, 1))),
            "/Filter [/ASCII85Decode /FlateDecode] /DecodeParms [null << /Predictor 12 /Colors 1 /Columns 3 >>]",
            GrayRows);

    /// <summary>Proves that 1-bit samples are unpacked (high bit first) and scaled to 0 and 255.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_OneBit_UnpacksAndScales()
    {
        // Arrange: 8 samples 1 0 1 0 1 0 1 0
        var image = PdfImageFixture.Image("/Width 8 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 1", [0xAA]);

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        for (var x = 0; x < 8; x++)
        {
            var expected = (byte)(x % 2 == 0 ? 255 : 0);
            PdfImageFixture.AssertPixel(png, x, 0, expected, expected, expected);
        }
    }

    /// <summary>Proves that 2-bit samples are unpacked and scaled to 0, 85, 170 and 255.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_TwoBit_UnpacksAndScales()
    {
        // Arrange: samples 0 1 2 3
        var image = PdfImageFixture.Image("/Width 4 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 2", [0b00011011]);

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        byte[] expected = [0, 85, 170, 255];
        for (var x = 0; x < 4; x++)
        {
            PdfImageFixture.AssertPixel(png, x, 0, expected[x], expected[x], expected[x]);
        }
    }

    /// <summary>Proves that 4-bit samples are unpacked and scaled, and that rows are padded to whole bytes.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_FourBit_UnpacksScalesAndPadsRows()
    {
        // Arrange: a 3 x 2 image; each row is 2 bytes (the second row's padding nibble is ignored)
        var image = PdfImageFixture.Image(
            "/Width 3 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 4", [0x0F, 0x70, 0xF0, 0xFF]);

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert: row 0 = 0, 15, 7; row 1 = 15, 0, 15
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 0, 0, 0, 0, 0);
        PdfImageFixture.AssertPixel(png, 1, 0, 255, 255, 255);
        PdfImageFixture.AssertPixel(png, 2, 0, 119, 119, 119);
        PdfImageFixture.AssertPixel(png, 0, 1, 255, 255, 255);
        PdfImageFixture.AssertPixel(png, 1, 1, 0, 0, 0);
        PdfImageFixture.AssertPixel(png, 2, 1, 255, 255, 255);
    }

    /// <summary>Proves that 16-bit samples are reduced to their high byte and the reduction is reported.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_SixteenBit_ReducesToEightBitsAndReportsIt()
    {
        // Arrange: gray samples 0x1234 and 0xFFFF
        var image = PdfImageFixture.Image(
            "/Width 2 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 16", [0x12, 0x34, 0xFF, 0xFF]);

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 0, 0, 0x12, 0x12, 0x12);
        PdfImageFixture.AssertPixel(png, 1, 0, 255, 255, 255);
        PdfImageFixture.AssertConversion(result, "bit-depth-reduced");
    }

    /// <summary>Proves that 16-bit RGB samples keep their high bytes.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_SixteenBitRgb_KeepsHighBytes()
    {
        // Arrange
        var image = PdfImageFixture.Image(
            "/Width 1 /Height 1 /ColorSpace /DeviceRGB /BitsPerComponent 16", [0x80, 0x01, 0x40, 0xFF, 0x20, 0x00]);

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 0, 0, 0x80, 0x40, 0x20);
    }

    /// <summary>Proves that an 8-bit image reports no bit-depth conversion.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_EightBit_ReportsNoBitDepthConversion()
    {
        // Arrange / Act
        var result = PdfImageFixture.DecodeXObject(Gray2x2());

        // Assert
        Assert.DoesNotContain(result.Conversions, c => c.Code == "bit-depth-reduced");
    }

    /// <summary>Proves that a CCITT Group 4 stream decodes (an all-white row, then an all-black row).</summary>
    [Fact]
    public void PdfImageDecoder_Decode_CcittGroup4_DecodesRows()
    {
        // Arrange: row 0 white ("1" = V0), row 1 black (horizontal mode: white run 0, black run 8)
        var image = CcittImage("/K -1 /Columns 8 /Rows 2", [0x93, 0x51, 0x40]);

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 0, 0, 255, 255, 255);
        PdfImageFixture.AssertPixel(png, 7, 0, 255, 255, 255);
        PdfImageFixture.AssertPixel(png, 0, 1, 0, 0, 0);
        PdfImageFixture.AssertPixel(png, 7, 1, 0, 0, 0);
    }

    /// <summary>Proves that <c>/BlackIs1</c> inverts the decoded polarity.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_CcittBlackIs1_InvertsPolarity()
    {
        // Arrange: the same data as the Group 4 test
        var image = CcittImage("/K -1 /Columns 8 /Rows 2 /BlackIs1 true", [0x93, 0x51, 0x40]);

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert: the white row is now 0 and the black row 255
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 3, 0, 0, 0, 0);
        PdfImageFixture.AssertPixel(png, 3, 1, 255, 255, 255);
    }

    /// <summary>Proves that <c>/EncodedByteAlign</c> starts every row on a byte boundary.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_CcittEncodedByteAlign_AlignsRows()
    {
        // Arrange: row 0 white padded to a byte, row 1 black
        var image = CcittImage("/K -1 /Columns 8 /Rows 2 /EncodedByteAlign true", [0x80, 0x26, 0xA2, 0x80]);

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 4, 0, 255, 255, 255);
        PdfImageFixture.AssertPixel(png, 4, 1, 0, 0, 0);
    }

    /// <summary>Proves that an absent <c>/Rows</c> defaults to the image height.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_CcittWithoutRows_UsesImageHeight()
    {
        // Arrange
        var image = CcittImage("/K -1 /Columns 8", [0x93, 0x51, 0x40]);

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        Assert.Equal(8, result.Width);
        Assert.Equal(2, result.Height);
    }

    /// <summary>Proves that a CCITT Group 3 stream (one-dimensional, with <c>EOL</c> codes) decodes through the decoder.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_CcittGroup3_DecodesRows()
    {
        // Arrange: row 0 white (white run 8), row 1 black (white run 0, black run 8), each after an EOL
        var image = CcittImage("/K 0 /Columns 8 /Rows 2 /EndOfLine true", CcittTestEncoder.FromBitString("000000000001 10011 000000000001 00110101 000101"));

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 0, 0, 255, 255, 255);
        PdfImageFixture.AssertPixel(png, 7, 0, 255, 255, 255);
        PdfImageFixture.AssertPixel(png, 0, 1, 0, 0, 0);
        PdfImageFixture.AssertPixel(png, 7, 1, 0, 0, 0);
    }

    /// <summary>Proves that a CCITT image with a multi-component color space is reported as an unsupported color space.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_CcittWithRgbColorSpace_ReportsUnsupportedColorSpace()
    {
        // Arrange
        var image = PdfImageFixture.Image(
            "/Width 8 /Height 2 /ColorSpace /DeviceRGB /BitsPerComponent 1 /Filter /CCITTFaxDecode "
            + "/DecodeParms << /K -1 /Columns 8 /Rows 2 >>",
            [0x93, 0x51, 0x40]);

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        PdfImageFixture.AssertFailure(result, PdfImageDecodeStatus.Unsupported, "unsupported-color-space");
    }

    /// <summary>Proves that CCITT Group 4 with <c>/EndOfLine true</c> decodes (the flag does not apply to Group 4).</summary>
    [Fact]
    public void PdfImageDecoder_Decode_CcittGroup4WithEndOfLine_IgnoresTheFlag()
    {
        // Arrange
        var image = CcittImage("/K -1 /Columns 8 /Rows 2 /EndOfLine true", [0x93, 0x51, 0x40]);

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 0, 0, 255, 255, 255);
        PdfImageFixture.AssertPixel(png, 0, 1, 0, 0, 0);
    }

    /// <summary>Proves that a color key on CCITT data (not applied) is reported rather than silently dropped.</summary>
    [Fact]
    public void PdfImageDecoder_Decode_CcittWithColorKey_ReportsItIsNotApplied()
    {
        // Arrange
        var image = PdfImageFixture.Image(
            "/Width 8 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 1 /Mask [0 0] /Filter /CCITTFaxDecode "
            + "/DecodeParms << /K -1 /Columns 8 /Rows 2 >>",
            [0x93, 0x51, 0x40]);

        // Act
        var result = PdfImageFixture.DecodeXObject(image);

        // Assert: still decoded, opaque, with the omission reported
        using var png = PdfImageFixture.LoadPng(result);
        PdfImageFixture.AssertPixel(png, 0, 1, 0, 0, 0, 255);
        PdfImageFixture.AssertConversion(result, "color-key-mask-ignored");
    }

    private static byte[] CcittImage(string decodeParms, byte[] data) =>
        PdfImageFixture.Image(
            $"/Width 8 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 1 /Filter /CCITTFaxDecode /DecodeParms << {decodeParms} >>",
            data);
}
