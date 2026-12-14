using DemaConsulting.CanvasNet.Canvas;

namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>
///     Tests of the <c>/Decode</c> array on images of 1, 2 and 4 bits per component (ISO 32000-1 8.9.5.2: each sample
///     maps to <c>Dmin + sample * (Dmax - Dmin) / (2^bits - 1)</c>), through both the page renderer and
///     <see cref="PdfImageDecoder"/>, which share the sample pipeline.
/// </summary>
public class PdfImageLowBitDecodeTests
{
    /// <summary>A 4 x 1 image with the given bit depth, color space, <c>/Decode</c> array and packed sample byte.</summary>
    private static byte[] Image(int bits, string colorSpace, string decode, byte packed) =>
        PdfImageFixture.Image(
            $"/Width 4 /Height 1 /ColorSpace {colorSpace} /BitsPerComponent {bits} /Decode {decode}", [packed]);

    private static Surface Render(byte[] image)
    {
        using var document = PdfDocument.Open(new MemoryStream(PdfImageFixture.ImagePdf(image)));
        return document.Render(0, 100, 100);
    }

    private static Surface Decode(byte[] image) => PdfImageFixture.LoadPng(PdfImageFixture.DecodeXObject(image));

    /// <summary>Asserts the four block centers of a rendered 4 x 1 image, and the same four pixels of the decoded image.</summary>
    private static void AssertGray(byte[] image, byte[] expected)
    {
        using var rendered = Render(image);
        using var decoded = Decode(image);
        for (var x = 0; x < 4; x++)
        {
            PdfImageFixture.AssertPixel(rendered, (25 * x) + 12, 50, expected[x], expected[x], expected[x], 255, 1);
            PdfImageFixture.AssertPixel(decoded, x, 0, expected[x], expected[x], expected[x], 255, 1);
        }
    }

    /// <summary>Proves that a 2-bit gray image with <c>/Decode [1 0]</c> is inverted sample by sample.</summary>
    [Fact]
    public void PdfImageLowBitDecode_TwoBitGray_InvertedDecode_MapsEverySample() =>
        AssertGray(Image(2, "/DeviceGray", "[1 0]", 0b00011011), [255, 170, 85, 0]);

    /// <summary>Proves that a 1-bit gray image with a partial <c>/Decode</c> range maps its two samples to the range ends.</summary>
    [Fact]
    public void PdfImageLowBitDecode_OneBitGray_PartialRange_MapsToRangeEnds() =>
        AssertGray(Image(1, "/DeviceGray", "[0.2 0.8]", 0b01010000), [51, 204, 51, 204]);

    /// <summary>Proves that a 4-bit gray image with a partial <c>/Decode</c> range maps intermediate samples linearly.</summary>
    [Fact]
    public void PdfImageLowBitDecode_FourBitGray_PartialRange_MapsIntermediateSamples()
    {
        // Arrange: a 4 x 1 image is two bytes of 4-bit samples 0, 5, 15, 10
        var image = PdfImageFixture.Image(
            "/Width 4 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 4 /Decode [0.2 0.8]", [0x05, 0xFA]);

        // Act / Assert: 0.2 + s / 15 * 0.6 = 0.2, 0.4, 0.8, 0.6 of 255
        AssertGray(image, [51, 102, 204, 153]);
    }

    /// <summary>Proves that a 2-bit RGB image maps each component through its own <c>/Decode</c> range.</summary>
    [Fact]
    public void PdfImageLowBitDecode_TwoBitRgb_MapsEachComponent()
    {
        // Arrange: one pixel with samples (3, 0, 1) = bytes 11 00 01 in a 2-bit row; R inverted, G and B default
        var image = PdfImageFixture.Image(
            "/Width 1 /Height 1 /ColorSpace /DeviceRGB /BitsPerComponent 2 /Decode [1 0 0 1 0 1]", [0b11000100]);

        // Act
        using var decoded = Decode(image);

        // Assert: R = 1 - 3/3 = 0, G = 0, B = 1/3 of 255 = 85
        PdfImageFixture.AssertPixel(decoded, 0, 0, 0, 0, 85, 255, 1);
    }

    /// <summary>Proves that a 2-bit Indexed image maps the palette indices through <c>/Decode</c> in index units.</summary>
    [Fact]
    public void PdfImageLowBitDecode_TwoBitIndexed_DecodeMapsIndexRange()
    {
        // Arrange: palette 00 40 80 C0, indices 0 1 2 3 decoded through [3 0] become 3 2 1 0
        var image = Image(2, "[/Indexed /DeviceGray 3 <00 40 80 C0>]", "[3 0]", 0b00011011);

        // Act / Assert
        AssertGray(image, [0xC0, 0x80, 0x40, 0x00]);
    }

    /// <summary>Proves that a 4-bit Indexed image scales the <c>/Decode</c> range by the 15 steps of its samples.</summary>
    [Fact]
    public void PdfImageLowBitDecode_FourBitIndexed_DecodeScalesBySampleRange()
    {
        // Arrange: samples 0, 5, 15, 10 decoded through [3 0] give indices round(3 - 3 s / 15) = 3, 2, 0, 1
        var image = PdfImageFixture.Image(
            "/Width 4 /Height 1 /ColorSpace [/Indexed /DeviceGray 3 <00 40 80 C0>] /BitsPerComponent 4 /Decode [3 0]",
            [0x05, 0xFA]);

        // Act / Assert
        AssertGray(image, [0xC0, 0x80, 0x00, 0x40]);
    }
}
