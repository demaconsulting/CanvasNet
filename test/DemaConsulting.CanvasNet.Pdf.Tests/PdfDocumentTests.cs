using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.CanvasNet.Tests.TestSupport;
using DemaConsulting.Fonts.Liberation;
using DemaConsulting.Fonts.NotoMath;
using DemaConsulting.Fonts.NotoSans;
using DemaConsulting.Fonts.NotoSymbols;

namespace DemaConsulting.CanvasNet.Pdf.Tests;

/// <summary>
///     Unit-level tests for the <see cref="PdfDocument"/> public API surface and the rendering it performs on
///     top of PdfKit (document opening and repair, page list, content-event painting, color spaces, functions,
///     shadings, patterns, images, fonts, transparency and soft masks).
///     Complements <see cref="PdfSystemIntegrationTests"/>, which proves the same behaviors
///     end-to-end through the public API only.
/// </summary>
public class PdfDocumentTests
{
    /// <summary>
    ///     Asserts that every channel of <paramref name="actual"/> is within <paramref name="tolerance"/>
    ///     levels of <paramref name="expected"/>. Images are now smoothly resampled (Catmull-Rom
    ///     when enlarged) rather than point sampled, so a sample taken just off the center of an
    ///     enlarged source pixel differs from that pixel's exact value by a couple of levels.
    /// </summary>
    private static void AssertNear(Canvas.Rgba32 expected, Canvas.Rgba32 actual, int tolerance = 4)
    {
        Assert.True(Math.Abs(expected.R - actual.R) <= tolerance, $"R expected {expected.R} actual {actual.R}");
        Assert.True(Math.Abs(expected.G - actual.G) <= tolerance, $"G expected {expected.G} actual {actual.G}");
        Assert.True(Math.Abs(expected.B - actual.B) <= tolerance, $"B expected {expected.B} actual {actual.B}");
        Assert.True(Math.Abs(expected.A - actual.A) <= tolerance, $"A expected {expected.A} actual {actual.A}");
    }

    /// <summary>The directory containing the hand-authored PDF fixtures (see <c>PdfFixtures\README.md</c>).</summary>
    private static string FixturesPath => Path.Join(AppContext.BaseDirectory, "PdfFixtures");

    private static string Fixture(string name) => Path.Join(FixturesPath, name);

    /// <summary>The opaque black color every Phase 2 fill/stroke operator paints with.</summary>
    private static readonly Canvas.Rgba32 Black = new(0, 0, 0, 255);

    /// <summary>
    ///     A fully transparent <see cref="PdfRenderOptions.BackgroundColor"/>, used by tests that
    ///     assert an unpainted region equals <see langword="default"/> to prove paint isolation
    ///     from neighboring drawing, reproducing the fully transparent background <c>Render</c>
    ///     always produced before <see cref="PdfRenderOptions"/> was introduced.
    /// </summary>
    private static readonly PdfRenderOptions Transparent = new() { BackgroundColor = new(0, 0, 0, 0) };

    /// <summary>
    ///     Builds an in-memory, single-page, classic-xref PDF (matching
    ///     <c>PdfFixtures\README.md</c>'s hand-authored template) whose one page declares the
    ///     given <c>/MediaBox</c>, optional <c>/Rotate</c>, and a single <c>/Contents</c> stream
    ///     holding <paramref name="content"/> verbatim - used by tests that only need arbitrary
    ///     content-stream text against a fixed page size, without a dedicated fixture file on disk.
    /// </summary>
    private static byte[] BuildSinglePagePdf(double mediaBoxWidth, double mediaBoxHeight, string content, int rotate = 0)
    {
        var contentBytes = System.Text.Encoding.ASCII.GetBytes(content);
        var rotateEntry = rotate == 0 ? string.Empty : $" /Rotate {rotate}";
        var streamHeader = System.Text.Encoding.ASCII.GetBytes($"<< /Length {contentBytes.Length} >>\nstream\n");
        var streamFooter = "\nendstream"u8.ToArray();
        var streamBody = new byte[streamHeader.Length + contentBytes.Length + streamFooter.Length];
        streamHeader.CopyTo(streamBody, 0);
        contentBytes.CopyTo(streamBody, streamHeader.Length);
        streamFooter.CopyTo(streamBody, streamHeader.Length + contentBytes.Length);

        var bodies = new List<byte[]>
        {
            "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray(),
            System.Text.Encoding.ASCII.GetBytes(
                $"<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 {mediaBoxWidth} {mediaBoxHeight}] >>"),
            System.Text.Encoding.ASCII.GetBytes($"<< /Type /Page /Parent 2 0 R{rotateEntry} /Contents 4 0 R >>"),
            streamBody,
        };

        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());
        var offsets = new List<int>();
        for (var i = 0; i < bodies.Count; i++)
        {
            offsets.Add(buffer.Count);
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{i + 1} 0 obj\n"));
            buffer.AddRange(bodies[i]);
            buffer.AddRange("\nendobj\n"u8.ToArray());
        }

        var xrefOffset = buffer.Count;
        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"xref\n0 {bodies.Count + 1}\n"));
        buffer.AddRange("0000000000 65535 f \n"u8.ToArray());
        foreach (var offset in offsets)
        {
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{offset:D10} 00000 n \n"));
        }

        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes(
            $"trailer\n<< /Size {bodies.Count + 1} /Root 1 0 R >>\nstartxref\n{xrefOffset}\n%%EOF\n"));
        return [.. buffer];
    }

    /// <summary>
    ///     Renders malformed <paramref name="content"/> and asserts that it is tolerated (PdfKit reports an
    ///     issue and carries on): the render does not throw and nothing is painted.
    /// </summary>
    /// <param name="content">The malformed page content.</param>
    private static void AssertToleratedAndBlank(string content)
    {
        using var surface = RenderContent(content);
        Assert.Equal(default, surface[50, 50]);
    }

    /// <summary>
    ///     Renders <paramref name="content"/> against a single-page PDF built by
    ///     <see cref="BuildSinglePagePdf"/>, returning the resulting <see cref="Canvas.Surface"/>.
    /// </summary>
    private static Canvas.Surface RenderContent(
        string content,
        int width = 100,
        int height = 100,
        double mediaBoxWidth = 100,
        double mediaBoxHeight = 100,
        int rotate = 0)
    {
        var bytes = BuildSinglePagePdf(mediaBoxWidth, mediaBoxHeight, content, rotate);
        using var stream = new MemoryStream(bytes);
        using var document = PdfDocument.Open(stream);
        return document.Render(0, width, height, Transparent);
    }

    /// <summary>
    ///     Builds an in-memory, single-page, classic-xref PDF exactly like
    ///     <see cref="BuildSinglePagePdf"/>, but with the page declaring a
    ///     <c>/Resources &lt;&lt; ... &gt;&gt;</c> dictionary (<paramref name="resourcesBody"/>,
    ///     inserted verbatim between the outer <c>&lt;&lt; &gt;&gt;</c>) and 0 or more extra
    ///     indirect objects (<paramref name="extraObjectBodies"/>, numbered <c>5 0 obj</c>,
    ///     <c>6 0 obj</c>, ... in order) that <paramref name="resourcesBody"/> may reference by
    ///     number - used by every color-space-resource and image-XObject test that needs a
    ///     <c>/Resources</c> dictionary (plain color-operator tests needing no <c>/Resources</c>
    ///     keep using <see cref="BuildSinglePagePdf"/>/<see cref="RenderContent"/> unchanged).
    /// </summary>
    private static byte[] BuildSinglePagePdfWithResources(
        double mediaBoxWidth,
        double mediaBoxHeight,
        string content,
        string resourcesBody,
        IReadOnlyList<byte[]> extraObjectBodies,
        int rotate = 0)
    {
        var contentBytes = System.Text.Encoding.ASCII.GetBytes(content);
        var rotateEntry = rotate == 0 ? string.Empty : $" /Rotate {rotate}";
        var streamHeader = System.Text.Encoding.ASCII.GetBytes($"<< /Length {contentBytes.Length} >>\nstream\n");
        var streamFooter = "\nendstream"u8.ToArray();
        var streamBody = new byte[streamHeader.Length + contentBytes.Length + streamFooter.Length];
        streamHeader.CopyTo(streamBody, 0);
        contentBytes.CopyTo(streamBody, streamHeader.Length);
        streamFooter.CopyTo(streamBody, streamHeader.Length + contentBytes.Length);

        var bodies = new List<byte[]>
        {
            "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray(),
            System.Text.Encoding.ASCII.GetBytes(
                $"<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 {mediaBoxWidth} {mediaBoxHeight}] >>"),
            System.Text.Encoding.ASCII.GetBytes(
                $"<< /Type /Page /Parent 2 0 R{rotateEntry} /Contents 4 0 R /Resources << {resourcesBody} >> >>"),
            streamBody,
        };
        bodies.AddRange(extraObjectBodies);

        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());
        var offsets = new List<int>();
        for (var i = 0; i < bodies.Count; i++)
        {
            offsets.Add(buffer.Count);
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{i + 1} 0 obj\n"));
            buffer.AddRange(bodies[i]);
            buffer.AddRange("\nendobj\n"u8.ToArray());
        }

        var xrefOffset = buffer.Count;
        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"xref\n0 {bodies.Count + 1}\n"));
        buffer.AddRange("0000000000 65535 f \n"u8.ToArray());
        foreach (var offset in offsets)
        {
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{offset:D10} 00000 n \n"));
        }

        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes(
            $"trailer\n<< /Size {bodies.Count + 1} /Root 1 0 R >>\nstartxref\n{xrefOffset}\n%%EOF\n"));
        return [.. buffer];
    }

    /// <summary>
    ///     Builds an indirect-object body (dictionary header + raw stream bytes) for use as one of
    ///     <see cref="BuildSinglePagePdfWithResources"/>'s <c>extraObjectBodies</c> - the
    ///     <paramref name="dictionaryEntries"/> text is inserted verbatim between the dictionary's
    ///     outer <c>&lt;&lt; &gt;&gt;</c> alongside an automatically computed <c>/Length</c>.
    /// </summary>
    private static byte[] BuildStreamObjectBody(string dictionaryEntries, byte[] streamData)
    {
        var header = System.Text.Encoding.ASCII.GetBytes($"<< {dictionaryEntries} /Length {streamData.Length} >>\nstream\n");
        var footer = "\nendstream"u8.ToArray();
        var body = new byte[header.Length + streamData.Length + footer.Length];
        header.CopyTo(body, 0);
        streamData.CopyTo(body, header.Length);
        footer.CopyTo(body, header.Length + streamData.Length);
        return body;
    }

    /// <summary>Compresses <paramref name="data"/> into a standards-conformant zlib stream (header + deflate + Adler-32), as <c>FlateDecode</c> expects.</summary>
    private static byte[] ZlibCompress(byte[] data)
    {
        using var output = new MemoryStream();
        using (var zlib = new System.IO.Compression.ZLibStream(output, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(data, 0, data.Length);
        }

        return output.ToArray();
    }

    /// <summary>Renders page 0 of an in-memory PDF built by <see cref="BuildSinglePagePdfWithResources"/>.</summary>
    private static Canvas.Surface RenderPdfBytes(byte[] bytes, int width = 100, int height = 100)
    {
        using var stream = new MemoryStream(bytes);
        using var document = PdfDocument.Open(stream);
        return document.Render(0, width, height, Transparent);
    }

    /// <summary>
    ///     Renders a <paramref name="width"/>x1 <c>DeviceGray</c> image XObject (declaring
    ///     <paramref name="filterAndParams"/>, e.g. <c>"/Filter /LZWDecode"</c>) placed to exactly
    ///     fill a <paramref name="width"/>x1 page/device surface - giving an exact 1:1
    ///     nearest-neighbor correspondence between decoded-byte index and device pixel column, so
    ///     every filter unit test below can directly assert <c>surface[i, 0]</c> against the
    ///     exact byte it expects <c>GetStreamDecodedBytes</c> to have produced at index
    ///     <c>i</c>, exactly like the existing predictor tests already do for 2x2 images.
    /// </summary>
    private static Canvas.Surface RenderGrayscaleImage(int width, byte[] streamData, string filterAndParams) =>
        RenderPdfBytes(BuildGrayscaleImagePdf(width, streamData, filterAndParams), width, 1);

    /// <summary>
    ///     Builds the PDF <see cref="RenderGrayscaleImage"/> renders: one page of <paramref name="width"/>x1 points
    ///     showing a <paramref name="width"/>x1 <c>DeviceGray</c> image XObject that declares
    ///     <paramref name="filterAndParams"/>. Split out so a test can render it with
    ///     <see cref="PdfRenderOutcome.Render"/> and see the notes of an image that could not be decoded.
    /// </summary>
    private static byte[] BuildGrayscaleImagePdf(int width, byte[] streamData, string filterAndParams)
    {
        var imageStream = BuildStreamObjectBody(
            $"/Type /XObject /Subtype /Image /Width {width} /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 {filterAndParams}",
            streamData);

        return BuildSinglePagePdfWithResources(
            width,
            1,
            $"{width} 0 0 1 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);
    }

    /// <summary>
    ///     Builds the deterministic, synthetic (not spec-provided) 320-byte data vector the
    ///     <c>EarlyChange</c> growth-timing tests use - long enough for the dictionary to cross
    ///     dynamic code 511 (the point where code width must grow from 9 to 10 bits), so the two
    ///     <c>/EarlyChange</c> timings actually diverge (independently confirmed via a Python
    ///     prototype during this phase's planning: shorter vectors never reach the boundary and
    ///     cannot distinguish the two timings at all).
    /// </summary>
    private static byte[] BuildLzwGrowthTestData()
    {
        var data = new byte[320];
        for (var i = 0; i < data.Length; i++)
        {
            data[i] = (byte)(((i * 37) + 11) % 199);
        }

        return data;
    }

    /// <summary>
    ///     A minimal, test-only classic-LZW encoder that produces exactly the byte sequence the
    ///     production <see cref="PdfDocument"/> PDF-variant <c>LZWDecode</c> decoder expects -
    ///     used only to synthesize test vectors, never shipped in <c>src/</c>. Mirrors the
    ///     encoder side of the same classic-LZW algorithm described in
    ///     <c>PdfDocument.Filters.Lzw.cs</c>'s own remarks: the encoder grows its code width one
    ///     table entry earlier than the decoder's own growth check, because the encoder omits a
    ///     dictionary addition only for its final flushed code, while the decoder omits one only
    ///     for its very first code after a Clear.
    /// </summary>
    private static byte[] EncodeLzwForTest(byte[] data, bool earlyChange)
    {
        var earlyChangeAmount = earlyChange ? 1 : 0;
        var bits = new List<int>();

        void Emit(int code, int width)
        {
            for (var i = width - 1; i >= 0; i--)
            {
                bits.Add((code >> i) & 1);
            }
        }

        var table = new Dictionary<(int Prefix, byte Suffix), int>();
        var codeWidth = 9;
        var nextCode = 258;
        var extCode = (1 << codeWidth) + 1 - earlyChangeAmount;

        Emit(256, codeWidth); // Clear

        if (data.Length == 0)
        {
            Emit(257, codeWidth); // EOD
        }
        else
        {
            var currentCode = (int)data[0];
            for (var i = 1; i < data.Length; i++)
            {
                var next = data[i];
                if (table.TryGetValue((currentCode, next), out var extended))
                {
                    currentCode = extended;
                    continue;
                }

                Emit(currentCode, codeWidth);
                if (nextCode < 4096)
                {
                    table[(currentCode, next)] = nextCode;
                    nextCode++;
                    if (nextCode >= extCode && codeWidth < 12)
                    {
                        codeWidth++;
                        extCode = (1 << codeWidth) + 1 - earlyChangeAmount;
                    }
                }

                currentCode = next;
            }

            Emit(currentCode, codeWidth);
            Emit(257, codeWidth); // EOD
        }

        while (bits.Count % 8 != 0)
        {
            bits.Add(0);
        }

        var output = new byte[bits.Count / 8];
        for (var i = 0; i < output.Length; i++)
        {
            var b = 0;
            for (var j = 0; j < 8; j++)
            {
                b = (b << 1) | bits[(i * 8) + j];
            }

            output[i] = (byte)b;
        }

        return output;
    }

    /// <summary>
    ///     Renders a <paramref name="columns"/>x<paramref name="rows"/> <c>DeviceGray</c>
    ///     <c>CCITTFaxDecode</c> image XObject placed to exactly fill a same-size device surface -
    ///     giving an exact 1:1 nearest-neighbor correspondence between decoded pixel
    ///     <c>(x, y)</c> and device pixel <c>(x, y)</c>, mirroring <see cref="RenderGrayscaleImage"/>'s
    ///     own precedent for the other filter unit tests. <paramref name="extraDecodeParms"/> is
    ///     inserted verbatim into <c>/DecodeParms</c> (after the mandatory <c>/K -1 /Columns
    ///     /Rows</c> entries) so callers can add <c>/BlackIs1</c>/<c>/EncodedByteAlign</c>/
    ///     <c>/EndOfLine</c> or override <c>/K</c> for the rejection-path tests.
    /// </summary>
    private static Canvas.Surface RenderCcittFaxImage(
        int columns,
        int rows,
        byte[] encodedData,
        string extraDecodeParms = "",
        string extraImageEntries = "") =>
        RenderPdfBytes(BuildCcittFaxImagePdf(columns, rows, encodedData, extraDecodeParms, extraImageEntries), columns, rows);

    /// <summary>
    ///     Builds the PDF <see cref="RenderCcittFaxImage"/> renders, so a test can render it with
    ///     <see cref="PdfRenderOutcome.Render"/> and see the notes of an image that could not be decoded.
    /// </summary>
    private static byte[] BuildCcittFaxImagePdf(
        int columns,
        int rows,
        byte[] encodedData,
        string extraDecodeParms = "",
        string extraImageEntries = "")
    {
        var imageStream = BuildStreamObjectBody(
            $"/Type /XObject /Subtype /Image /Width {columns} /Height {rows} /ColorSpace /DeviceGray "
            + $"/BitsPerComponent 8 {extraImageEntries} /Filter /CCITTFaxDecode "
            + $"/DecodeParms << /K -1 /Columns {columns} /Rows {rows}{extraDecodeParms} >>",
            encodedData);

        return BuildSinglePagePdfWithResources(
            columns,
            rows,
            $"{columns} 0 0 {rows} 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);
    }

    /// <summary>
    ///     A minimal, test-only ITU-T T.6 Group 4 (MMR) two-dimensional encoder, parameterized
    ///     over an arbitrary <c>pixels[x, y]</c> grid (<see langword="true"/> = black) - used only
    ///     to synthesize trustworthy encoded test vectors, never shipped in <c>src/</c>. Mirrors
    ///     <see cref="EncodeLzwForTest"/>'s precedent: an independent, from-scratch
    ///     implementation of the encode side of the same algorithm the production decoder
    ///     implements, written separately (and, per the mode-code/run-length tables below,
    ///     transcribed separately) so that a bug in one is not mechanically guaranteed to be
    ///     masked by a matching bug in the other.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Deliberately supports only run lengths <c>&lt; 64</c> (a single terminating code,
    ///         never a makeup code) - every test pattern in this file uses small images for which
    ///         this is never a true limitation, and it keeps this test-only encoder's own
    ///         run-length table small enough to transcribe (and visually cross-check) by hand.
    ///         Throws <see cref="InvalidOperationException"/> if a test accidentally supplies a
    ///         pattern requiring a run of 64 or more pixels.
    ///     </para>
    ///     <para>
    ///         Round-tripping a pattern through this encoder and then the production
    ///         <c>DecodeCcittFax</c> decoder alone is <strong>not</strong> sufficient to prove the
    ///         decoder correct, since a bug here could happen to exactly cancel a bug there - see
    ///         <see cref="PdfDocument_Images_DoOperator_CcittFaxGroup4_PlacesExpectedPixels"/>'s
    ///         own remarks for the independent, hand-verified (bit-by-bit, outside of any C# code)
    ///         cross-check this file relies on instead.
    ///     </para>
    /// </remarks>
    private static byte[] EncodeCcittGroup4ForTest(bool[,] pixels)
    {
        var columns = pixels.GetLength(0);
        var rows = pixels.GetLength(1);
        var bits = new List<int>();

        void EmitBits(int length, int code)
        {
            for (var i = length - 1; i >= 0; i--)
            {
                bits.Add((code >> i) & 1);
            }
        }

        var modeCodes = new Dictionary<string, (int Length, int Code)>
        {
            ["Pass"] = (4, 0b0001),
            ["Horizontal"] = (3, 0b001),
            ["V0"] = (1, 0b1),
            ["VR1"] = (3, 0b011),
            ["VR2"] = (6, 0b000011),
            ["VR3"] = (7, 0b0000011),
            ["VL1"] = (3, 0b010),
            ["VL2"] = (6, 0b000010),
            ["VL3"] = (7, 0b0000010),
        };

        // ITU-T T.4 Table 3 White / Table 2 Black terminating codes (run lengths 0-63 only, see
        // this method's own remarks), transcribed independently of
        // PdfDocument.CcittFax.cs's own WhiteCodeEntries/BlackCodeEntries (same ultimate ITU-T
        // source, but retyped separately here rather than referencing those internals, so a
        // transcription slip in one is not silently hidden by reusing the other).
        var whiteTerm = new Dictionary<int, (int Length, int Code)>
        {
            [0] = (8, 0x35),
            [1] = (6, 0x7),
            [2] = (4, 0x7),
            [3] = (4, 0x8),
            [4] = (4, 0xB),
            [5] = (4, 0xC),
            [6] = (4, 0xE),
            [7] = (4, 0xF),
            [8] = (5, 0x13),
            [9] = (5, 0x14),
            [10] = (5, 0x7),
            [11] = (5, 0x8),
            [12] = (6, 0x8),
            [13] = (6, 0x3),
            [14] = (6, 0x34),
            [15] = (6, 0x35),
            [16] = (6, 0x2A),
            [17] = (6, 0x2B),
            [18] = (7, 0x27),
            [19] = (7, 0xC),
            [20] = (7, 0x8),
            [21] = (7, 0x17),
            [22] = (7, 0x3),
            [23] = (7, 0x4),
            [24] = (7, 0x28),
            [25] = (7, 0x2B),
            [26] = (7, 0x13),
            [27] = (7, 0x24),
            [28] = (7, 0x18),
            [29] = (8, 0x2),
            [30] = (8, 0x3),
            [31] = (8, 0x1A),
            [32] = (8, 0x1B),
            [33] = (8, 0x12),
            [34] = (8, 0x13),
            [35] = (8, 0x14),
            [36] = (8, 0x15),
            [37] = (8, 0x16),
            [38] = (8, 0x17),
            [39] = (8, 0x28),
            [40] = (8, 0x29),
            [41] = (8, 0x2A),
            [42] = (8, 0x2B),
            [43] = (8, 0x2C),
            [44] = (8, 0x2D),
            [45] = (8, 0x4),
            [46] = (8, 0x5),
            [47] = (8, 0xA),
            [48] = (8, 0xB),
            [49] = (8, 0x52),
            [50] = (8, 0x53),
            [51] = (8, 0x54),
            [52] = (8, 0x55),
            [53] = (8, 0x24),
            [54] = (8, 0x25),
            [55] = (8, 0x58),
            [56] = (8, 0x59),
            [57] = (8, 0x5A),
            [58] = (8, 0x5B),
            [59] = (8, 0x4A),
            [60] = (8, 0x4B),
            [61] = (8, 0x32),
            [62] = (8, 0x33),
            [63] = (8, 0x34),
        };
        var blackTerm = new Dictionary<int, (int Length, int Code)>
        {
            [0] = (10, 0x37),
            [1] = (3, 0x2),
            [2] = (2, 0x3),
            [3] = (2, 0x2),
            [4] = (3, 0x3),
            [5] = (4, 0x3),
            [6] = (4, 0x2),
            [7] = (5, 0x3),
            [8] = (6, 0x5),
            [9] = (6, 0x4),
            [10] = (7, 0x4),
            [11] = (7, 0x5),
            [12] = (7, 0x7),
            [13] = (8, 0x4),
            [14] = (8, 0x7),
            [15] = (9, 0x18),
            [16] = (10, 0x17),
            [17] = (10, 0x18),
            [18] = (10, 0x8),
            [19] = (11, 0x67),
            [20] = (11, 0x68),
            [21] = (11, 0x6C),
            [22] = (11, 0x37),
            [23] = (11, 0x28),
            [24] = (11, 0x17),
            [25] = (11, 0x18),
            [26] = (12, 0xCA),
            [27] = (12, 0xCB),
            [28] = (12, 0xCC),
            [29] = (12, 0xCD),
            [30] = (12, 0x68),
            [31] = (12, 0x69),
            [32] = (12, 0x6A),
            [33] = (12, 0x6B),
            [34] = (12, 0xD2),
            [35] = (12, 0xD3),
            [36] = (12, 0xD4),
            [37] = (12, 0xD5),
            [38] = (12, 0xD6),
            [39] = (12, 0xD7),
            [40] = (12, 0x6C),
            [41] = (12, 0x6D),
            [42] = (12, 0xDA),
            [43] = (12, 0xDB),
            [44] = (12, 0x54),
            [45] = (12, 0x55),
            [46] = (12, 0x56),
            [47] = (12, 0x57),
            [48] = (12, 0x64),
            [49] = (12, 0x65),
            [50] = (12, 0x52),
            [51] = (12, 0x53),
            [52] = (12, 0x24),
            [53] = (12, 0x37),
            [54] = (12, 0x38),
            [55] = (12, 0x27),
            [56] = (12, 0x28),
            [57] = (12, 0x58),
            [58] = (12, 0x59),
            [59] = (12, 0x2B),
            [60] = (12, 0x2C),
            [61] = (12, 0x5A),
            [62] = (12, 0x66),
            [63] = (12, 0x67),
        };

        void EmitRun(bool isBlack, int run)
        {
            if (run >= 64)
            {
                throw new InvalidOperationException(
                    $"Test-only encoder limitation: run length {run} requires a makeup code, which this encoder does not support.");
            }

            var (length, code) = (isBlack ? blackTerm : whiteTerm)[run];
            EmitBits(length, code);
        }

        List<int> RowChanges(int y)
        {
            var changes = new List<int>();
            var color = false;
            for (var x = 0; x < columns; x++)
            {
                if (pixels[x, y] != color)
                {
                    changes.Add(x);
                    color = pixels[x, y];
                }
            }

            return changes;
        }

        (int B1, int B2) FindB1B2(IReadOnlyList<int> reference, int a0, bool currentIsBlack)
        {
            var idx = 0;
            while (idx < reference.Count && reference[idx] <= a0)
            {
                idx++;
            }

            var colorAtIdxIsBlack = idx % 2 == 0;
            if (colorAtIdxIsBlack == currentIsBlack)
            {
                idx++;
            }

            var b1 = idx < reference.Count ? reference[idx] : columns;
            var b2 = idx + 1 < reference.Count ? reference[idx + 1] : columns;
            return (b1, b2);
        }

        int NextChangeAfter(List<int> changes, int position)
        {
            foreach (var c in changes)
            {
                if (c > position)
                {
                    return c;
                }
            }

            return columns;
        }

        var referenceChanges = new List<int>();
        for (var y = 0; y < rows; y++)
        {
            var changes = RowChanges(y);
            var a0 = -1;
            var color = false;
            while (a0 < columns)
            {
                var (b1, b2) = FindB1B2(referenceChanges, a0, color);
                var a1 = NextChangeAfter(changes, a0);

                if (a1 > b2)
                {
                    EmitBits(modeCodes["Pass"].Length, modeCodes["Pass"].Code);
                    a0 = b2;
                }
                else
                {
                    var delta = a1 - b1;
                    if (delta is >= -3 and <= 3)
                    {
                        var name = delta switch
                        {
                            0 => "V0",
                            1 => "VR1",
                            2 => "VR2",
                            3 => "VR3",
                            -1 => "VL1",
                            -2 => "VL2",
                            _ => "VL3",
                        };
                        EmitBits(modeCodes[name].Length, modeCodes[name].Code);
                        a0 = a1;
                        color = !color;
                    }
                    else
                    {
                        var a2 = NextChangeAfter(changes, a1);
                        var start = a0 < 0 ? 0 : a0;
                        EmitBits(modeCodes["Horizontal"].Length, modeCodes["Horizontal"].Code);
                        EmitRun(color, a1 - start);
                        EmitRun(!color, a2 - a1);
                        a0 = a2;
                    }
                }
            }

            referenceChanges = changes;
        }

        while (bits.Count % 8 != 0)
        {
            bits.Add(0);
        }

        var output = new byte[bits.Count / 8];
        for (var i = 0; i < output.Length; i++)
        {
            var b = 0;
            for (var j = 0; j < 8; j++)
            {
                b = (b << 1) | bits[(i * 8) + j];
            }

            output[i] = (byte)b;
        }

        return output;
    }

    /// <summary>
    ///     Builds a minimal, well-formed synthetic embedded TrueType font (see
    ///     <see cref="SyntheticFontBuilder"/>): a 1000-unit em square, glyph 0 the
    ///     (empty-outline) <c>.notdef</c>, and every glyph from index 1 onward a filled square
    ///     outline spanning font-design-space <c>(100, 100)</c>-<c>(500, 500)</c> with a fixed
    ///     600-unit advance width - used by every Phase 4 unit test that needs a real, loadable
    ///     <c>TrueTypeFont</c> without depending on a real-world font file (see
    ///     <see cref="PdfSystemIntegrationTests"/> for the one required real-embedded-font,
    ///     real-glyph-shape pixel-level test, using the shared Open Sans fixture instead).
    /// </summary>
    /// <param name="cmapMappings">The <c>cmap</c> table's codepoint-to-glyph-index mappings.</param>
    /// <param name="glyphCount">The total number of glyphs (including glyph 0).</param>
    private static byte[] BuildEmbeddedFontBytes(
        IReadOnlyList<(int Codepoint, int GlyphId)> cmapMappings,
        int glyphCount = 3)
    {
        var square = SyntheticFontBuilder.SimpleGlyph(
        [
            [(100, 100, true), (500, 100, true), (500, 500, true), (100, 500, true)],
        ]);

        var glyphLengths = new List<int> { 0 };
        var glyf = new List<byte>();
        var advanceWidths = new List<int> { 0 };
        for (var glyphIndex = 1; glyphIndex < glyphCount; glyphIndex++)
        {
            glyphLengths.Add(square.Length);
            glyf.AddRange(square);
            advanceWidths.Add(600);
        }

        var cmap = SyntheticFontBuilder.CmapFormat4(3, 1, cmapMappings);

        return new SyntheticFontBuilder()
            .AddTable("head", SyntheticFontBuilder.Head(1000, 0))
            .AddTable("maxp", SyntheticFontBuilder.Maxp(glyphCount))
            .AddTable("hhea", SyntheticFontBuilder.Hhea(800, -200, 0, glyphCount))
            .AddTable("hmtx", SyntheticFontBuilder.Hmtx(advanceWidths))
            .AddTable("loca", SyntheticFontBuilder.Loca(glyphLengths, longFormat: false))
            .AddTable("glyf", [.. glyf])
            .AddTable("cmap", cmap)
            .Build();
    }

    /// <summary>
    ///     Reads the raw bytes of a font of the <c>DemaConsulting.Fonts</c> packages (for example
    ///     <c>LiberationFonts.SansRegular</c>), for use as a test fixture's own real <c>/FontFile2</c>
    ///     payload - letting a test embed the exact same font bytes the substitution would otherwise load,
    ///     so the test's expectations never depend on which fonts happen to be installed on the host running it.
    /// </summary>
    /// <param name="face">The font face.</param>
    private static byte[] ReadFontBytes(DemaConsulting.Fonts.FontFace face) => face.ReadAllBytes();

    /// <summary>
    ///     Builds a single glyph's Type 2 charstring bytecode: a filled square outline spanning
    ///     font-design-space <c>(100, 100)</c>-<c>(500, 500)</c> (matching
    ///     <see cref="BuildEmbeddedFontBytes"/>'s own TrueType-outline square glyph, so both
    ///     descendant-font flavors paint identical ink for a given glyph index), via
    ///     <c>rmoveto</c> to <c>(100, 100)</c> then a single <c>rlineto</c> with three relative
    ///     deltas - the Type 2 charstring language auto-closes the final segment back to the
    ///     starting point at <c>endchar</c>, exactly like
    ///     <c>Fonts.TrueTypeFontTests.BuildWellFormedCffFont</c>'s own square glyph.
    /// </summary>
    private static byte[] BuildSquareCffCharstring()
    {
        var cs = new List<byte>();
        SyntheticFontBuilder.WriteCharstringNumber(cs, 100);
        SyntheticFontBuilder.WriteCharstringNumber(cs, 100);
        SyntheticFontBuilder.WriteCharstringOperator(cs, 21); // rmoveto
        SyntheticFontBuilder.WriteCharstringNumber(cs, 400);
        SyntheticFontBuilder.WriteCharstringNumber(cs, 0);
        SyntheticFontBuilder.WriteCharstringNumber(cs, 0);
        SyntheticFontBuilder.WriteCharstringNumber(cs, 400);
        SyntheticFontBuilder.WriteCharstringNumber(cs, -400);
        SyntheticFontBuilder.WriteCharstringNumber(cs, 0);
        SyntheticFontBuilder.WriteCharstringOperator(cs, 5); // rlineto
        SyntheticFontBuilder.WriteCharstringOperator(cs, 14); // endchar
        return [.. cs];
    }

    /// <summary>
    ///     Builds a minimal, well-formed synthetic embedded OTTO/CFF-flavored SFNT font (see
    ///     <see cref="SyntheticFontBuilder.Cff"/>): a 1000-unit em square, glyph 0 the
    ///     (empty-outline) <c>.notdef</c>, and every glyph from index 1 onward
    ///     <see cref="BuildSquareCffCharstring"/>'s filled square outline with a fixed 600-unit
    ///     advance width - the <c>CIDFontType0</c>/<c>/FontFile3</c> counterpart of
    ///     <see cref="BuildEmbeddedFontBytes"/>, built via the exact
    ///     <c>WithSfntVersion(0x4F54544F)</c> ('OTTO') + <c>maxp</c> version <c>0x00005000</c> +
    ///     <c>CFF </c>-table pattern already proven in
    ///     <c>Fonts.TrueTypeFontTests.BuildWellFormedCffFont</c>. No <c>cmap</c> table is included
    ///     (composite fonts never consult <c>cmap</c> - a CID is used directly as a glyph index),
    ///     mirroring how <c>Fonts.TrueTypeFont.Load</c> tolerates a missing <c>cmap</c> entirely.
    /// </summary>
    /// <param name="glyphCount">The total number of glyphs (including glyph 0).</param>
    /// <param name="includeRos">
    ///     When <see langword="true"/>, the embedded CFF program's Top DICT declares the
    ///     <c>ROS</c> operator (CID-keyed font identification) but carries no <c>FDArray</c>, which
    ///     <c>Fonts.CffTable.Parse</c> rejects as malformed - used to prove the failure is noted with its reason.
    /// </param>
    private static byte[] BuildEmbeddedCffFontBytes(int glyphCount = 2, bool includeRos = false)
    {
        var notdefCharstring = new List<byte>();
        SyntheticFontBuilder.WriteCharstringOperator(notdefCharstring, 14); // endchar
        var charStrings = new List<byte[]> { notdefCharstring.ToArray() }; // glyph 0: empty .notdef
        var advanceWidths = new List<int> { 0 };
        for (var glyphIndex = 1; glyphIndex < glyphCount; glyphIndex++)
        {
            charStrings.Add(BuildSquareCffCharstring());
            advanceWidths.Add(600);
        }

        var cff = SyntheticFontBuilder.Cff(charStrings, includeRos: includeRos);

        return new SyntheticFontBuilder()
            .WithSfntVersion(0x4F54544F) // 'OTTO'
            .AddTable("head", SyntheticFontBuilder.Head(1000, 0))
            .AddTable("maxp", SyntheticFontBuilder.Maxp(glyphCount, version: 0x00005000))
            .AddTable("hhea", SyntheticFontBuilder.Hhea(800, -200, 0, glyphCount))
            .AddTable("hmtx", SyntheticFontBuilder.Hmtx(advanceWidths))
            .AddTable("CFF ", cff)
            .Build();
    }

    /// <summary>
    ///     Builds a <c>/Resources/Font</c> dictionary (as a <see cref="BuildSinglePagePdfWithResources"/>-
    ///     compatible <c>resourcesBody</c>/<c>extraObjectBodies</c> pair) declaring a single simple
    ///     TrueType font resource named <c>/F1</c>, with the given embedded <c>/FontFile2</c> bytes
    ///     and font-dictionary/font-descriptor entries appended verbatim.
    /// </summary>
    /// <remarks>
    ///     Numbered so <paramref name="fontFileBytes"/> is always object <c>7</c> (referenced as
    ///     <c>7 0 R</c> by the descriptor, object <c>6</c>, in turn referenced as <c>6 0 R</c> by
    ///     the font dictionary, object <c>5</c>, in turn referenced as <c>5 0 R</c> by the
    ///     returned <c>/Font</c> resources entry) - matching every other Phase 3 image-XObject
    ///     test's own "extra objects start at 5" convention.
    /// </remarks>
    private static (string ResourcesBody, List<byte[]> ExtraObjects) BuildSimpleTrueTypeFontResources(
        byte[] fontFileBytes,
        string fontDictExtra = "/FirstChar 65 /LastChar 66 /Widths [600 600]",
        string descriptorExtra = "",
        string fontResourceName = "F1")
    {
        var fontFileObj = BuildStreamObjectBody(string.Empty, fontFileBytes);
        var descriptorObj = System.Text.Encoding.ASCII.GetBytes(
            $"<< /Type /FontDescriptor /FontName /Test {descriptorExtra} /FontFile2 7 0 R >>");
        var fontDictObj = System.Text.Encoding.ASCII.GetBytes(
            $"<< /Type /Font /Subtype /TrueType /BaseFont /Test {fontDictExtra} /FontDescriptor 6 0 R >>");

        return ($"/Font << /{fontResourceName} 5 0 R >>", [fontDictObj, descriptorObj, fontFileObj]);
    }

    /// <summary>
    ///     Builds a classic PostScript Type 1 glyph charstring: <c>hsbw</c> (left side bearing 0,
    ///     advance <paramref name="width"/>) then an empty-outline <c>endchar</c> - used for the
    ///     <c>.notdef</c>/<c>space</c> glyphs of <see cref="BuildEmbeddedType1FontResources"/>'s
    ///     synthetic font, mirroring <c>Type1TableTests.SpaceCharstring</c>'s own shape.
    /// </summary>
    private static byte[] BuildEmptyType1Charstring(int width = 300)
    {
        var buf = new List<byte>();
        SyntheticFontBuilder.WriteType1CharstringNumber(buf, 0);
        SyntheticFontBuilder.WriteType1CharstringNumber(buf, width);
        SyntheticFontBuilder.WriteType1CharstringOperator(buf, 13); // hsbw
        SyntheticFontBuilder.WriteType1CharstringOperator(buf, 14); // endchar
        return [.. buf];
    }

    /// <summary>
    ///     Builds a classic PostScript Type 1 <c>"A"</c> glyph charstring: <c>hsbw</c> then a
    ///     filled square outline spanning font-design-space <c>(100, 100)</c>-<c>(500, 500)</c> of
    ///     a 1000-unit em (matching <see cref="BuildEmbeddedFontBytes"/>'s own TrueType-outline
    ///     square glyph and <see cref="BuildSquareCffCharstring"/>'s own CFF-outline square glyph,
    ///     so every embedded-font flavor paints identical ink for its own square glyph), via
    ///     <c>rmoveto</c> to <c>(100, 100)</c> then three relative <c>rlineto</c> segments and a
    ///     <c>closepath</c>.
    /// </summary>
    private static byte[] BuildSquareType1Charstring(int width = 600)
    {
        var buf = new List<byte>();
        SyntheticFontBuilder.WriteType1CharstringNumber(buf, 0);
        SyntheticFontBuilder.WriteType1CharstringNumber(buf, width);
        SyntheticFontBuilder.WriteType1CharstringOperator(buf, 13); // hsbw
        SyntheticFontBuilder.WriteType1CharstringNumber(buf, 100);
        SyntheticFontBuilder.WriteType1CharstringNumber(buf, 100);
        SyntheticFontBuilder.WriteType1CharstringOperator(buf, 21); // rmoveto
        SyntheticFontBuilder.WriteType1CharstringNumber(buf, 400);
        SyntheticFontBuilder.WriteType1CharstringNumber(buf, 0);
        SyntheticFontBuilder.WriteType1CharstringOperator(buf, 5); // rlineto
        SyntheticFontBuilder.WriteType1CharstringNumber(buf, 0);
        SyntheticFontBuilder.WriteType1CharstringNumber(buf, 400);
        SyntheticFontBuilder.WriteType1CharstringOperator(buf, 5); // rlineto
        SyntheticFontBuilder.WriteType1CharstringNumber(buf, -400);
        SyntheticFontBuilder.WriteType1CharstringNumber(buf, 0);
        SyntheticFontBuilder.WriteType1CharstringOperator(buf, 5); // rlineto
        SyntheticFontBuilder.WriteType1CharstringOperator(buf, 9); // closepath
        SyntheticFontBuilder.WriteType1CharstringOperator(buf, 14); // endchar
        return [.. buf];
    }

    /// <summary>
    ///     Builds a <c>/Resources/Font</c> dictionary (as a <see cref="BuildSinglePagePdfWithResources"/>-
    ///     compatible <c>resourcesBody</c>/<c>extraObjectBodies</c> pair) declaring a single simple
    ///     <c>/Subtype /Type1</c> font resource named <c>/F1</c>, backed by a synthetic, entirely
    ///     hand-authored, <c>SyntheticFontBuilder.Type1</c>-built classic PostScript Type 1 font
    ///     program embedded via <c>/FontDescriptor/FontFile</c> - the Phase B counterpart of
    ///     <see cref="BuildSimpleTrueTypeFontResources"/>. The synthetic font declares three
    ///     glyphs (<c>.notdef</c>, <c>space</c>, and <c>A</c> - glyph <c>A</c> being
    ///     <see cref="BuildSquareType1Charstring"/>'s filled square), matching
    ///     <c>PdfDocument.Fonts.cs</c>'s own <c>StandardGlyphNames</c> Adobe glyph-name
    ///     vocabulary so codepoint 65 ('A') resolves to the square glyph via that file's own
    ///     <c>CodepointToStandardGlyphName</c> reverse map.
    /// </summary>
    /// <remarks>
    ///     Numbered identically to <see cref="BuildSimpleTrueTypeFontResources"/> (font-file
    ///     object <c>7</c>, descriptor object <c>6</c>, font dictionary object <c>5</c>) - the
    ///     <c>/FontDescriptor/FontFile</c> stream's own <c>/Length1</c>/<c>/Length2</c> entries
    ///     (not the descriptor's) are always emitted, matching real PDF producers and
    ///     <c>PdfDocument.Fonts.Type1.cs</c>'s own <c>LoadType1Font</c> documented requirement.
    ///     When <paramref name="customGlyphName"/> is set, the third glyph (<see
    ///     cref="BuildSquareType1Charstring"/>'s filled square) is named this literal custom glyph
    ///     name instead of the default <c>"A"</c> - mirroring
    ///     <c>BuildEmbeddedType1CFontResources</c>'s own <c>customGlyphName</c> parameter, used by
    ///     <c>/Differences</c>-enrichment regression tests exercising this classic <c>/FontFile</c>
    ///     path (not only the bare-CFF <c>/FontFile3</c> path) with a glyph name outside
    ///     <c>PdfDocument.Fonts.cs</c>'s own <c>StandardGlyphNames</c>/
    ///     <c>CodepointToStandardGlyphName</c> vocabulary (for example an AGL <c>uniXXXX</c>-style
    ///     name).
    /// </remarks>
    private static (string ResourcesBody, List<byte[]> ExtraObjects) BuildEmbeddedType1FontResources(
        string fontDictExtra = "/FirstChar 65 /LastChar 65 /Widths [600]",
        string descriptorExtra = "",
        string fontResourceName = "F1",
        bool omitLength2 = false,
        string baseFontName = "Test",
        string? customGlyphName = null)
    {
        var (fontFileBytes, length1, length2) = SyntheticFontBuilder.Type1(
        [
            (".notdef", BuildEmptyType1Charstring()),
            ("space", BuildEmptyType1Charstring()),
            (customGlyphName ?? "A", BuildSquareType1Charstring()),
        ]);

        var lengthEntries = omitLength2 ? $"/Length1 {length1}" : $"/Length1 {length1} /Length2 {length2}";
        var fontFileObj = BuildStreamObjectBody(lengthEntries, fontFileBytes);
        var descriptorObj = System.Text.Encoding.ASCII.GetBytes(
            $"<< /Type /FontDescriptor /FontName /{baseFontName} {descriptorExtra} /FontFile 7 0 R >>");
        var fontDictObj = System.Text.Encoding.ASCII.GetBytes(
            $"<< /Type /Font /Subtype /Type1 /BaseFont /{baseFontName} {fontDictExtra} /FontDescriptor 6 0 R >>");

        return ($"/Font << /{fontResourceName} 5 0 R >>", [fontDictObj, descriptorObj, fontFileObj]);
    }

    /// <summary>
    ///     Builds a <c>/Resources/Font</c> dictionary (as a <see cref="BuildSinglePagePdfWithResources"/>-
    ///     compatible <c>resourcesBody</c>/<c>extraObjectBodies</c> pair) declaring a single simple
    ///     <c>/Subtype /Type1</c> font resource named <c>/F1</c>, backed by a synthetic, bare
    ///     Type1C/CFF (no SFNT/OpenType wrapper) font program embedded via
    ///     <c>/FontDescriptor/FontFile3</c> (the <c>/FontFile3</c> stream's own <c>/Subtype</c> set
    ///     to <paramref name="fontFileSubtype"/>) - the simple-font counterpart of
    ///     <see cref="BuildCidFontType0FontResources"/>'s composite-font bare-CFF pattern. The
    ///     synthetic CFF program declares two glyphs (<c>.notdef</c> and, via a custom charset
    ///     format 0 table, glyph 1 resolved to Standard String SID <c>34</c> i.e. <c>A</c> -
    ///     <see cref="BuildSquareCffCharstring"/>'s filled square), matching
    ///     <c>PdfDocument.Fonts.cs</c>'s own <c>CodepointToStandardGlyphName</c> reverse map so
    ///     codepoint 65 ('A') resolves to the square glyph exactly like
    ///     <see cref="BuildEmbeddedType1FontResources"/>'s classic <c>/FontFile</c> counterpart.
    /// </summary>
    /// <param name="fontFileSubtype">
    ///     The declared <c>/FontFile3</c> stream <c>/Subtype</c> name (empty to omit the key
    ///     entirely). As of the shape-sniffing dispatch in <c>PdfDocument.Fonts.Type1.cs</c>'s
    ///     <c>LoadType1CFont</c>, this value is never consulted for dispatch - only
    ///     <paramref name="fontFileBytes"/>'s own byte container shape is - so a caller can
    ///     deliberately declare a mismatched or missing name here to prove that leniency.
    /// </param>
    /// <param name="fontDictExtra">Extra entries appended verbatim to the font dictionary.</param>
    /// <param name="descriptorExtra">Extra entries appended verbatim to the <c>/FontDescriptor</c>.</param>
    /// <param name="fontResourceName">The font resource's key within <c>/Resources/Font</c>.</param>
    /// <param name="fontFileBytes">
    ///     The <c>/FontFile3</c> stream's raw bytes, overriding the default synthetic bare
    ///     Type1C/CFF program described above - used by a caller proving the "genuinely
    ///     unrecognized bytes" rejection path with bytes that are neither a valid SFNT container
    ///     nor a valid bare CFF header. When <see langword="null"/> (the default), the usual
    ///     synthetic bare CFF program is built and used instead.
    /// </param>
    /// <param name="customGlyphName">
    ///     When set (and <paramref name="fontFileBytes"/> is <see langword="null"/>), glyph 1's
    ///     charset entry names it this literal custom glyph name (via a CFF custom String INDEX
    ///     entry at SID <c>391</c>) instead of the default Standard String SID <c>34</c>
    ///     (<c>A</c>) - used by <c>/Differences</c>-enrichment regression tests whose font's own
    ///     charset spells a glyph outside <c>PdfDocument.Fonts.cs</c>'s own
    ///     <c>StandardGlyphNames</c>/<c>CodepointToStandardGlyphName</c> vocabulary (for example
    ///     an AGL <c>uniXXXX</c>-style name), mirroring a real-world subsetted font's own
    ///     non-generic charset spelling.
    /// </param>
    /// <remarks>
    ///     Numbered identically to <see cref="BuildSimpleTrueTypeFontResources"/>/
    ///     <see cref="BuildEmbeddedType1FontResources"/> (font-file object <c>7</c>, descriptor
    ///     object <c>6</c>, font dictionary object <c>5</c>).
    /// </remarks>
    private static (string ResourcesBody, List<byte[]> ExtraObjects) BuildEmbeddedType1CFontResources(
        string fontFileSubtype = "/Type1C",
        string fontDictExtra = "/FirstChar 65 /LastChar 65 /Widths [600]",
        string descriptorExtra = "",
        string fontResourceName = "F1",
        byte[]? fontFileBytes = null,
        string? customGlyphName = null)
    {
        byte[] cff;
        if (fontFileBytes is not null)
        {
            cff = fontFileBytes;
        }
        else
        {
            var notdefCharstring = new List<byte>();
            SyntheticFontBuilder.WriteCharstringOperator(notdefCharstring, 14); // endchar

            if (customGlyphName is null)
            {
                byte[] charsetTable = [0, 0, 34]; // format 0: glyph 1 -> SID 34 (A)
                cff = SyntheticFontBuilder.Cff(
                    [[.. notdefCharstring], BuildSquareCffCharstring()],
                    charsetTable: charsetTable);
            }
            else
            {
                // Custom String INDEX entry 0 is SID 391 (the first SID past the 391
                // predefined Standard Strings) - format 0: glyph 1 -> SID 391 (0x0187).
                byte[] charsetTable = [0, 0x01, 0x87];
                cff = SyntheticFontBuilder.Cff(
                    [[.. notdefCharstring], BuildSquareCffCharstring()],
                    stringIndexEntries: [System.Text.Encoding.ASCII.GetBytes(customGlyphName)],
                    charsetTable: charsetTable);
            }
        }

        var fontFileDictEntries = string.IsNullOrEmpty(fontFileSubtype) ? string.Empty : $"/Subtype {fontFileSubtype}";
        var fontFileObj = BuildStreamObjectBody(fontFileDictEntries, cff);
        var descriptorObj = System.Text.Encoding.ASCII.GetBytes(
            $"<< /Type /FontDescriptor /FontName /Test {descriptorExtra} /FontFile3 7 0 R >>");
        var fontDictObj = System.Text.Encoding.ASCII.GetBytes(
            $"<< /Type /Font /Subtype /Type1 /BaseFont /Test {fontDictExtra} /FontDescriptor 6 0 R >>");

        return ($"/Font << /{fontResourceName} 5 0 R >>", [fontDictObj, descriptorObj, fontFileObj]);
    }

    /// <summary>
    ///     Builds a <c>/Resources/Font</c> dictionary (as a <see cref="BuildSinglePagePdfWithResources"/>-
    ///     compatible <c>resourcesBody</c>/<c>extraObjectBodies</c> pair) declaring a single
    ///     synthetic <c>/Subtype /Type3</c> font resource named <c>/F1</c>, with its
    ///     <c>/CharProcs</c> glyph-procedure content streams supplied verbatim in
    ///     <paramref name="glyphProcs"/> (each one becomes its own extra object, referenced from
    ///     an inline <c>/CharProcs</c> dictionary by glyph name), an inline <c>/Encoding</c>
    ///     <c>/Differences</c> array built from <paramref name="differencesBody"/> (omitted
    ///     entirely when empty, so callers can exercise the "no <c>/Encoding</c> at all" case),
    ///     and <paramref name="fontMatrix"/>/<paramref name="fontDictExtra"/>/
    ///     <paramref name="type3ResourcesBody"/> appended verbatim.
    /// </summary>
    /// <remarks>
    ///     Numbered so the Type3 font dictionary is object <c>5</c> (referenced as <c>5 0 R</c> by
    ///     the returned <c>/Font</c> resources entry) and each glyph procedure content stream in
    ///     <paramref name="glyphProcs"/> is object <c>6</c>, <c>7</c>, ... in order - matching
    ///     every other font-resource helper's own "extra objects start at 5" convention.
    /// </remarks>
    private static (string ResourcesBody, List<byte[]> ExtraObjects) BuildType3FontResources(
        IReadOnlyList<(string GlyphName, byte[] ContentBytes)> glyphProcs,
        string differencesBody,
        string fontMatrix = "[0.001 0 0 0.001 0 0]",
        string fontDictExtra = "/FirstChar 65 /LastChar 65 /Widths [750]",
        string? type3ResourcesBody = null,
        string fontResourceName = "F1")
    {
        var extraObjects = new List<byte[]>();
        var charProcEntries = new List<string>();
        var objNum = 6;
        foreach (var (glyphName, contentBytes) in glyphProcs)
        {
            extraObjects.Add(BuildStreamObjectBody(string.Empty, contentBytes));
            charProcEntries.Add($"/{glyphName} {objNum} 0 R");
            objNum++;
        }

        var encodingClause = string.IsNullOrEmpty(differencesBody)
            ? string.Empty
            : $" /Encoding << /Differences [{differencesBody}] >>";
        var resourcesClause = type3ResourcesBody is null ? string.Empty : $" /Resources << {type3ResourcesBody} >>";

        var fontDictObj = System.Text.Encoding.ASCII.GetBytes(
            $"<< /Type /Font /Subtype /Type3 /FontMatrix {fontMatrix} " +
            $"/CharProcs << {string.Join(' ', charProcEntries)} >>{encodingClause}{resourcesClause} {fontDictExtra} >>");

        extraObjects.Insert(0, fontDictObj);

        return ($"/Font << /{fontResourceName} 5 0 R >>", extraObjects);
    }

    /// <summary>
    ///     Builds a <c>/Resources/Font</c> dictionary (as a <see cref="BuildSinglePagePdfWithResources"/>-
    ///     compatible <c>resourcesBody</c>/<c>extraObjectBodies</c> pair) declaring a single
    ///     Type0/CIDFontType2 composite font resource named <c>/F1</c>, with the given embedded
    ///     <c>/FontFile2</c> bytes and <c>/Encoding</c>, descendant <c>/Subtype</c>,
    ///     <c>/CIDToGIDMap</c> stream, and other descendant-dictionary entries appended verbatim.
    /// </summary>
    /// <remarks>
    ///     Numbered so the Type0 font dictionary is object <c>5</c> (referenced as <c>5 0 R</c> by
    ///     the returned <c>/Font</c> resources entry), the CIDFontType2 descendant dictionary is
    ///     object <c>6</c> (referenced as <c>6 0 R</c> by the font dictionary's
    ///     <c>/DescendantFonts</c>), the <c>/FontDescriptor</c> is object <c>7</c>, the
    ///     <c>/FontFile2</c> stream is object <c>8</c>, and (only when
    ///     <paramref name="cidToGidMapStreamBytes"/> is supplied) the <c>/CIDToGIDMap</c> stream is
    ///     object <c>9</c> - matching every other Phase 3+ image-XObject/font test's own
    ///     "extra objects start at 5" convention.
    /// </remarks>
    private static (string ResourcesBody, List<byte[]> ExtraObjects) BuildCompositeFontResources(
        byte[] fontFileBytes,
        string encoding = "/Identity-H",
        string descendantSubtype = "/CIDFontType2",
        string cidFontExtra = "",
        byte[]? cidToGidMapStreamBytes = null,
        string fontResourceName = "F1")
    {
        var cidToGidEntry = cidToGidMapStreamBytes is not null ? " /CIDToGIDMap 9 0 R" : string.Empty;

        var fontDictObj = System.Text.Encoding.ASCII.GetBytes(
            $"<< /Type /Font /Subtype /Type0 /BaseFont /Test /Encoding {encoding} /DescendantFonts [6 0 R] >>");
        var descendantObj = System.Text.Encoding.ASCII.GetBytes(
            $"<< /Type /Font /Subtype {descendantSubtype} /BaseFont /Test " +
            "/CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> " +
            $"/FontDescriptor 7 0 R{cidToGidEntry} {cidFontExtra} >>");
        var descriptorObj = "<< /Type /FontDescriptor /FontFile2 8 0 R >>"u8.ToArray();
        var fontFileObj = BuildStreamObjectBody(string.Empty, fontFileBytes);

        var extraObjects = new List<byte[]> { fontDictObj, descendantObj, descriptorObj, fontFileObj };
        if (cidToGidMapStreamBytes is not null)
        {
            extraObjects.Add(BuildStreamObjectBody(string.Empty, cidToGidMapStreamBytes));
        }

        return ($"/Font << /{fontResourceName} 5 0 R >>", extraObjects);
    }

    /// <summary>
    ///     Builds a <c>/Resources/Font</c> dictionary (as a <see cref="BuildSinglePagePdfWithResources"/>-
    ///     compatible <c>resourcesBody</c>/<c>extraObjectBodies</c> pair) declaring a single
    ///     Type0/CIDFontType0 composite font resource named <c>/F1</c>, with the given embedded
    ///     <c>/FontFile3</c> bytes (the <c>/FontFile3</c> stream's own <c>/Subtype</c> set to
    ///     <paramref name="fontFileSubtype"/>) and descendant-dictionary entries appended
    ///     verbatim - the <c>CIDFontType0</c> counterpart of
    ///     <see cref="BuildCompositeFontResources"/>.
    /// </summary>
    /// <remarks>
    ///     Numbered so the Type0 font dictionary is object <c>5</c> (referenced as <c>5 0 R</c> by
    ///     the returned <c>/Font</c> resources entry), the CIDFontType0 descendant dictionary is
    ///     object <c>6</c> (referenced as <c>6 0 R</c> by the font dictionary's
    ///     <c>/DescendantFonts</c>), the <c>/FontDescriptor</c> is object <c>7</c>, and the
    ///     <c>/FontFile3</c> stream is object <c>8</c> - matching
    ///     <see cref="BuildCompositeFontResources"/>'s own "extra objects start at 5" convention.
    /// </remarks>
    private static (string ResourcesBody, List<byte[]> ExtraObjects) BuildCidFontType0FontResources(
        byte[] fontFileBytes,
        string fontFileSubtype = "/OpenType",
        string cidFontExtra = "",
        string fontResourceName = "F1")
    {
        var fontDictObj = System.Text.Encoding.ASCII.GetBytes(
            "<< /Type /Font /Subtype /Type0 /BaseFont /Test /Encoding /Identity-H /DescendantFonts [6 0 R] >>");
        var descendantObj = System.Text.Encoding.ASCII.GetBytes(
            "<< /Type /Font /Subtype /CIDFontType0 /BaseFont /Test " +
            "/CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> " +
            $"/FontDescriptor 7 0 R {cidFontExtra} >>");
        var descriptorObj = "<< /Type /FontDescriptor /FontFile3 8 0 R >>"u8.ToArray();
        var fontFileDictEntries = string.IsNullOrEmpty(fontFileSubtype) ? string.Empty : $"/Subtype {fontFileSubtype}";
        var fontFileObj = BuildStreamObjectBody(fontFileDictEntries, fontFileBytes);

        return ($"/Font << /{fontResourceName} 5 0 R >>", [fontDictObj, descendantObj, descriptorObj, fontFileObj]);
    }

    /// <summary>Encodes each CID in <paramref name="cids"/> as a 2-byte big-endian code, returning the resulting hex-string content-stream operand text (including the enclosing angle brackets).</summary>
    private static string BuildIdentityHHexString(params int[] cids) =>
        "<" + string.Concat(cids.Select(cid => $"{cid:X4}")) + ">";

    #region Cross-reference forms

    /// <summary>
    ///     Builds an in-memory, single-page, <c>/Type /XRef</c> cross-reference-stream-only PDF
    ///     (no classic table) whose stream dictionary declares the given raw <c>/W</c> array
    ///     literal verbatim - used to craft a malformed/adversarial <c>/W</c> entry (for example a
    ///     negative field width) that the classic-xref-table builders above cannot express.
    ///     Hides the <c>/Type /Catalog</c> object inside a compressed <c>/Type /ObjStm</c>
    ///     container (object 6, compressed inside object 1) rather than leaving it as a plain
    ///     top-level object, so this fixture also doubles as coverage for
    ///     <see cref="PdfDocument"/>'s <c>BuildLinearScanFallback</c> recovery path: that raw
    ///     byte-scan recovery (triggered whenever normal cross-reference parsing throws
    ///     <see cref="InvalidDataException"/>) locates plain <c>N G obj</c> headers directly and
    ///     also decodes any directly-located <c>/Type /ObjStm</c> object it finds that way to
    ///     register the objects compressed inside it - so a crafted <c>/W</c> entry that forces
    ///     the normal cross-reference stream parse to fail no longer prevents the document from
    ///     opening: recovery still locates object 1's <c>ObjStm</c> by the raw scan, decodes it,
    ///     and resolves the catalog compressed within it. Callers that want to prove a malformed
    ///     <c>/W</c> entry is converted into a controlled, typed failure rather than a raw CLR
    ///     crash must therefore assert successful, gracefully-recovered output (see
    ///     <see cref="PdfDocument_Open_XrefStream_NegativeWidth_RecoversViaLinearScanFallback"/>
    ///     and
    ///     <see cref="PdfDocument_Open_XrefStream_AllZeroWidths_RecoversViaLinearScanFallback"/>),
    ///     not a thrown exception.
    /// </summary>
    private static byte[] BuildXrefStreamPdfWithWidths(string wLiteral)
    {
        var catalogBytes = "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray();
        var objStmHeader = "6 0\n"u8.ToArray();
        var objStmContent = new List<byte>();
        objStmContent.AddRange(objStmHeader);
        objStmContent.AddRange(catalogBytes);
        var compressedObjStm = ZlibCompress([.. objStmContent]);

        var bodies = new List<byte[]>
        {
            BuildStreamObjectBody($"/Type /ObjStm /N 1 /First {objStmHeader.Length} /Filter /FlateDecode", compressedObjStm),
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>"u8.ToArray(),
            "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>"u8.ToArray(),
            BuildStreamObjectBody(string.Empty, []),
        };

        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());
        for (var i = 0; i < bodies.Count; i++)
        {
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{i + 1} 0 obj\n"));
            buffer.AddRange(bodies[i]);
            buffer.AddRange("\nendobj\n"u8.ToArray());
        }

        // Object 5: the self-referential, /Filter-less cross-reference stream, declaring the
        // caller's crafted /W literal. Its raw entry bytes describe: object 0 (free), objects
        // 1-5 (plain, direct), and object 6 (compressed, inside object 1 at index 0) - 7 entries
        // of 10 zero-filled bytes each, far more than any legal (<=8-byte-wide field) entry could
        // ever need, so a truncation check never short-circuits before reaching the actual
        // malformed-width read this helper means to exercise.
        var entryBytes = new byte[70];
        var xrefStreamOffset = buffer.Count;
        buffer.AddRange("5 0 obj\n"u8.ToArray());
        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes(
            $"<< /Type /XRef /Size 7 /W {wLiteral} /Root 6 0 R /Length {entryBytes.Length} >>\nstream\n"));
        buffer.AddRange(entryBytes);
        buffer.AddRange("\nendstream\nendobj\n"u8.ToArray());

        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"startxref\n{xrefStreamOffset}\n%%EOF\n"));
        return [.. buffer];
    }

    /// <summary>Proves that a classic <c>xref</c>/<c>trailer</c> document resolves the catalog and its single page.</summary>
    [Fact]
    public void PdfDocument_Open_ClassicXref_ResolvesRootAndPage()
    {
        // Arrange & Act
        using var document = PdfDocument.Open(Fixture("classic-xref-single-page.pdf"));

        // Assert
        Assert.Equal(1, document.PageCount);
        var info = document.GetPageInfo(0);
        Assert.Equal(200, info.Width);
        Assert.Equal(300, info.Height);
        Assert.Equal(0, info.Rotation);
    }

    /// <summary>Proves that a <c>/Type /XRef</c> cross-reference stream (no classic table) resolves the catalog and its single page.</summary>
    [Fact]
    public void PdfDocument_Open_XrefStream_ResolvesRootAndPage()
    {
        // Arrange & Act
        using var document = PdfDocument.Open(Fixture("xref-stream-single-page.pdf"));

        // Assert
        Assert.Equal(1, document.PageCount);
        var info = document.GetPageInfo(0);
        Assert.Equal(200, info.Width);
        Assert.Equal(300, info.Height);
    }

    /// <summary>
    ///     Proves that a cross-reference stream's <c>/W</c> entry with a negative field width
    ///     (which would otherwise drive a negative byte offset into
    ///     <see cref="IndexOutOfRangeException"/>) never reaches the caller as a raw CLR crash:
    ///     normal cross-reference parsing rejects it with a controlled, typed exception
    ///     internally, and the document still opens successfully by falling back to the raw
    ///     linear scan (which locates the catalog compressed inside object 1's object stream, as
    ///     described on <see cref="BuildXrefStreamPdfWithWidths"/>).
    /// </summary>
    [Fact]
    public void PdfDocument_Open_XrefStream_NegativeWidth_RecoversViaLinearScanFallback()
    {
        // Arrange
        var pdfBytes = BuildXrefStreamPdfWithWidths("[-1 1 1]");

        // Act
        using var stream = new MemoryStream(pdfBytes);
        using var document = PdfDocument.Open(stream);

        // Assert
        Assert.Equal(1, document.PageCount);
    }

    /// <summary>
    ///     Proves that a cross-reference stream's <c>/W</c> entry whose three widths are all zero
    ///     (which would otherwise produce a zero-length per-entry stride and never advance the
    ///     decode position, allowing a crafted large <c>/Size</c> or <c>/Index</c> to spin
    ///     indefinitely) never reaches the caller as an infinite loop: normal cross-reference
    ///     parsing rejects it with a controlled, typed exception internally, and the document
    ///     still opens successfully by falling back to the raw linear scan (which locates the
    ///     catalog compressed inside object 1's object stream, as described on
    ///     <see cref="BuildXrefStreamPdfWithWidths"/>).
    /// </summary>
    [Fact]
    public void PdfDocument_Open_XrefStream_AllZeroWidths_RecoversViaLinearScanFallback()
    {
        // Arrange
        var pdfBytes = BuildXrefStreamPdfWithWidths("[0 0 0]");

        // Act
        using var stream = new MemoryStream(pdfBytes);
        using var document = PdfDocument.Open(stream);

        // Assert
        Assert.Equal(1, document.PageCount);
    }

    /// <summary>
    ///     Rewrites the trailing <c>startxref\n&lt;offset&gt;\n%%EOF</c> marker of an otherwise
    ///     well-formed PDF (built via <see cref="BuildXrefStreamPdfWithWidths"/>, with its catalog
    ///     hidden inside an <c>/Type /ObjStm</c> object stream so <c>BuildLinearScanFallback</c>'s
    ///     raw-byte-header scan cannot recover it either) with an attacker-controlled literal
    ///     offset, to exercise the bounds validation applied to a <c>startxref</c> value before it
    ///     is ever used by the reader.
    /// </summary>
    private static byte[] CorruptStartXrefOffset(string offsetLiteral)
    {
        var pdfBytes = BuildXrefStreamPdfWithWidths("[1 2 1]");
        var text = System.Text.Encoding.ASCII.GetString(pdfBytes);
        var markerIndex = text.LastIndexOf("startxref\n", StringComparison.Ordinal);
        var valueStart = markerIndex + "startxref\n".Length;
        var valueEnd = text.IndexOf('\n', valueStart);
        var corrupted = text[..valueStart] + offsetLiteral + text[valueEnd..];
        return System.Text.Encoding.ASCII.GetBytes(corrupted);
    }

    /// <summary>Proves that a negative <c>startxref</c> offset (which would otherwise index the tokenizer's buffer negatively, leaking an <see cref="IndexOutOfRangeException"/>) throws <see cref="InvalidDataException"/> instead.</summary>
    [Fact]
    public void PdfDocument_Open_NegativeStartXrefOffset_ThrowsInvalidDataException()
    {
        // Arrange
        var pdfBytes = CorruptStartXrefOffset("-1");

        // Act & Assert
        using var stream = new MemoryStream(pdfBytes);
        Assert.Throws<InvalidDataException>(() => PdfDocument.Open(stream));
    }

    /// <summary>Proves that a <c>startxref</c> offset far beyond the end of the buffer throws <see cref="InvalidDataException"/> instead of being used as-is.</summary>
    [Fact]
    public void PdfDocument_Open_OutOfRangeStartXrefOffset_ThrowsInvalidDataException()
    {
        // Arrange
        var pdfBytes = CorruptStartXrefOffset("999999999");

        // Act & Assert
        using var stream = new MemoryStream(pdfBytes);
        Assert.Throws<InvalidDataException>(() => PdfDocument.Open(stream));
    }

    /// <summary>
    ///     Builds an in-memory, <c>/Type /XRef</c> cross-reference-stream-only PDF (no classic
    ///     table, no explicit <c>trailer</c> keyword) whose object 1 - the trailer's intended
    ///     <c>/Root</c> catalog - is marked, via its own raw cross-reference entry, as a
    ///     compressed object (type 2) living inside object stream "1": itself. No object 1 bytes
    ///     ever actually appear in the file (there is nothing to decompress into) - the crafted
    ///     entry alone is enough to make resolving object 1 recurse back into resolving object 1
    ///     as its own container, exercising the compressed-object-resolution cycle guard rather
    ///     than overflowing the stack. Mirrors <see cref="BuildXrefStreamPdfWithWidths"/>'s own
    ///     filter-less raw-entry-bytes technique.
    /// </summary>
    private static byte[] BuildCompressedObjectSelfCyclePdf()
    {
        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());

        // Object 2: the self-referential, /Filter-less cross-reference stream, declaring 3 raw
        // 6-byte entries (/W [1 4 1]): object 0 (free), object 1 (compressed, claiming to live
        // inside object stream "1" - itself - at index 0), and object 2 (this very xref stream,
        // direct, at its own real offset).
        var xrefStreamOffset = buffer.Count;

        static byte[] Entry(byte type, int field2, byte field3) =>
        [
            type,
            (byte)(field2 >> 24), (byte)(field2 >> 16), (byte)(field2 >> 8), (byte)field2,
            field3,
        ];

        var entryBytes = new List<byte>();
        entryBytes.AddRange(Entry(0, 0, 0));
        entryBytes.AddRange(Entry(2, 1, 0));
        entryBytes.AddRange(Entry(1, xrefStreamOffset, 0));

        buffer.AddRange("2 0 obj\n"u8.ToArray());
        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes(
            $"<< /Type /XRef /Size 3 /W [1 4 1] /Root 1 0 R /Length {entryBytes.Count} >>\nstream\n"));
        buffer.AddRange(entryBytes);
        buffer.AddRange("\nendstream\nendobj\n"u8.ToArray());

        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"startxref\n{xrefStreamOffset}\n%%EOF\n"));
        return [.. buffer];
    }

    /// <summary>
    ///     Proves that a crafted cross-reference table marking an object stream's own container
    ///     object as itself compressed (a reference cycle entirely through the
    ///     compressed-object-resolution path) throws <see cref="InvalidDataException"/> instead
    ///     of recursing indefinitely into a <see cref="StackOverflowException"/>, which cannot be caught.
    /// </summary>
    [Fact]
    public void PdfDocument_Open_CompressedObjectStreamSelfCycle_ThrowsInvalidDataException()
    {
        // Arrange
        var pdfBytes = BuildCompressedObjectSelfCyclePdf();

        // Act & Assert
        using var stream = new MemoryStream(pdfBytes);
        Assert.Throws<InvalidDataException>(() => PdfDocument.Open(stream));
    }

    /// <summary>
    ///     Builds an in-memory, <c>/Type /XRef</c> cross-reference-stream-only PDF whose object 1
    ///     - an object-stream (<c>/Type /ObjStm</c>) container - holds exactly one compressed
    ///     entry whose header declares a non-integer object number ("2.5", not "2"), even though
    ///     the cross-reference stream's own entry for object 2 claims it lives inside this
    ///     container at index 0. Narrowing "2.5" to an <see cref="int"/> via a bare cast before
    ///     comparing it against the expected object number (2) would truncate it to 2 and
    ///     coincidentally match, silently accepting a header the PDF grammar does not actually
    ///     permit; comparing the un-narrowed value instead correctly rejects the mismatch.
    /// </summary>
    private static byte[] BuildCompressedObjectNonIntegerNumberPdf()
    {
        var catalogBytes = "<< /Type /Catalog >>"u8.ToArray();
        var objStmHeader = "2.5 0\n"u8.ToArray();
        var objStmContent = new List<byte>();
        objStmContent.AddRange(objStmHeader);
        objStmContent.AddRange(catalogBytes);

        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());

        var objStmOffset = buffer.Count;
        buffer.AddRange("1 0 obj\n"u8.ToArray());
        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes(
            $"<< /Type /ObjStm /N 1 /First {objStmHeader.Length} >>\nstream\n"));
        buffer.AddRange(objStmContent);
        buffer.AddRange("\nendstream\nendobj\n"u8.ToArray());

        // Object 3: the self-referential, /Filter-less cross-reference stream, declaring 4 raw
        // 6-byte entries (/W [1 4 1]): object 0 (free), object 1 (direct, the ObjStm container),
        // object 2 (compressed, claiming to live inside object stream 1 at index 0), and object 3
        // (this very xref stream, direct, at its own real offset).
        var xrefStreamOffset = buffer.Count;

        static byte[] Entry(byte type, int field2, byte field3) =>
        [
            type,
            (byte)(field2 >> 24), (byte)(field2 >> 16), (byte)(field2 >> 8), (byte)field2,
            field3,
        ];

        var entryBytes = new List<byte>();
        entryBytes.AddRange(Entry(0, 0, 0));
        entryBytes.AddRange(Entry(1, objStmOffset, 0));
        entryBytes.AddRange(Entry(2, 1, 0));
        entryBytes.AddRange(Entry(1, xrefStreamOffset, 0));

        buffer.AddRange("3 0 obj\n"u8.ToArray());
        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes(
            $"<< /Type /XRef /Size 4 /W [1 4 1] /Root 2 0 R /Length {entryBytes.Count} >>\nstream\n"));
        buffer.AddRange(entryBytes);
        buffer.AddRange("\nendstream\nendobj\n"u8.ToArray());

        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"startxref\n{xrefStreamOffset}\n%%EOF\n"));
        return [.. buffer];
    }

    /// <summary>
    ///     Proves that a compressed object's header declaring a non-integer object number (for
    ///     example "2.5" where "2" is expected) is rejected with <see cref="InvalidDataException"/>
    ///     rather than silently accepted via truncation to a coincidentally-matching integer.
    /// </summary>
    [Fact]
    public void PdfDocument_Open_CompressedObjectNonIntegerNumber_ThrowsInvalidDataException()
    {
        // Arrange
        var pdfBytes = BuildCompressedObjectNonIntegerNumberPdf();

        // Act & Assert
        using var stream = new MemoryStream(pdfBytes);
        Assert.Throws<InvalidDataException>(() => PdfDocument.Open(stream));
    }

    /// <summary>
    ///     Builds an in-memory, <c>/Type /XRef</c> cross-reference-stream-only PDF whose object 1
    ///     - an object-stream (<c>/Type /ObjStm</c>) container - declares its own <c>/Length</c>
    ///     as an indirect reference to object 2, a compressed object that lives inside object 1
    ///     itself. Decoding object 1's own stream bytes (to in turn decompress and resolve object
    ///     2) therefore requires first resolving object 1's <c>/Length</c>, which requires
    ///     resolving object 2, which requires decoding object 1's stream bytes - a resolution
    ///     cycle reachable entirely through <em>direct</em>-then-<em>compressed</em>
    ///     <see cref="InvalidDataException"/> dependency (not a container marking itself
    ///     compressed, as in <see cref="BuildCompressedObjectSelfCyclePdf"/>), exercising the
    ///     general-purpose <c>GetObject</c> resolution-stack guard rather than overflowing the
    ///     stack.
    /// </summary>
    private static byte[] BuildContainerLengthReferencesOwnCompressedObjectCyclePdf()
    {
        // The object-stream header declares one entry: object 2 at relative offset 0.
        var objStmHeader = "2 0\n"u8.ToArray();
        var objStmContent = new List<byte>();
        objStmContent.AddRange(objStmHeader);
        objStmContent.AddRange("<< /Type /Catalog >>"u8.ToArray());
        var compressedObjStm = ZlibCompress([.. objStmContent]);

        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());

        var object1Offset = buffer.Count;
        buffer.AddRange("1 0 obj\n"u8.ToArray());
        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes(
            $"<< /Type /ObjStm /N 1 /First {objStmHeader.Length} /Filter /FlateDecode /Length 2 0 R >>\nstream\n"));
        buffer.AddRange(compressedObjStm);
        buffer.AddRange("\nendstream\nendobj\n"u8.ToArray());

        // Object 3: the self-referential, /Filter-less cross-reference stream, declaring 4 raw
        // 6-byte entries (/W [1 4 1]): object 0 (free), object 1 (direct, the ObjStm container),
        // object 2 (compressed, inside object stream "1" at index 0 - the crafted /Length
        // target), and object 3 (this very xref stream, direct, at its own real offset).
        var xrefStreamOffset = buffer.Count;

        static byte[] Entry(byte type, int field2, byte field3) =>
        [
            type,
            (byte)(field2 >> 24), (byte)(field2 >> 16), (byte)(field2 >> 8), (byte)field2,
            field3,
        ];

        var entryBytes = new List<byte>();
        entryBytes.AddRange(Entry(0, 0, 0));
        entryBytes.AddRange(Entry(1, object1Offset, 0));
        entryBytes.AddRange(Entry(2, 1, 0));
        entryBytes.AddRange(Entry(1, xrefStreamOffset, 0));

        buffer.AddRange("3 0 obj\n"u8.ToArray());
        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes(
            $"<< /Type /XRef /Size 4 /W [1 4 1] /Root 2 0 R /Length {entryBytes.Count} >>\nstream\n"));
        buffer.AddRange(entryBytes);
        buffer.AddRange("\nendstream\nendobj\n"u8.ToArray());

        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"startxref\n{xrefStreamOffset}\n%%EOF\n"));
        return [.. buffer];
    }

    /// <summary>
    ///     Proves that a crafted object-stream container whose own <c>/Length</c> indirectly
    ///     references a compressed object living inside itself (a resolution cycle reachable via
    ///     the general-purpose, not compressed-object-specific, <c>GetObject</c> guard) throws
    ///     <see cref="InvalidDataException"/> instead of recursing indefinitely into a
    ///     <see cref="StackOverflowException"/>, which cannot be caught.
    /// </summary>
    [Fact]
    public void PdfDocument_Open_ContainerLengthReferencesOwnCompressedObjectCycle_ThrowsInvalidDataException()
    {
        // Arrange
        var pdfBytes = BuildContainerLengthReferencesOwnCompressedObjectCyclePdf();

        // Act & Assert
        using var stream = new MemoryStream(pdfBytes);
        Assert.Throws<InvalidDataException>(() => PdfDocument.Open(stream));
    }

    /// <summary>
    ///     Builds an in-memory, <c>/Type /XRef</c> cross-reference-stream-only PDF whose object 1
    ///     - an object-stream (<c>/Type /ObjStm</c>) container - declares a wildly inflated
    ///     <c>/N</c> (one million) while its actual decoded content holds only a single, tiny
    ///     header entry. Without an upfront bound check relating <c>/N</c> to the decoded byte
    ///     length, the object-stream header-reading loop would keep calling <c>NextToken</c> for
    ///     up to <c>/N</c> iterations even after the header's real content is exhausted, burning
    ///     CPU time proportional to the attacker's chosen <c>/N</c> rather than the stream's
    ///     actual size.
    /// </summary>
    private static byte[] BuildObjectStreamDeclaredCountExceedsDecodedLengthPdf()
    {
        var objStmHeader = "2 0\n"u8.ToArray();
        var objStmContent = new List<byte>();
        objStmContent.AddRange(objStmHeader);
        objStmContent.AddRange("<< /Type /Catalog >>"u8.ToArray());
        var compressedObjStm = ZlibCompress([.. objStmContent]);

        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());

        var object1Offset = buffer.Count;
        buffer.AddRange("1 0 obj\n"u8.ToArray());
        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes(
            $"<< /Type /ObjStm /N 1000000 /First {objStmHeader.Length} /Filter /FlateDecode /Length {compressedObjStm.Length} >>\nstream\n"));
        buffer.AddRange(compressedObjStm);
        buffer.AddRange("\nendstream\nendobj\n"u8.ToArray());

        var xrefStreamOffset = buffer.Count;

        static byte[] Entry(byte type, int field2, byte field3) =>
        [
            type,
            (byte)(field2 >> 24), (byte)(field2 >> 16), (byte)(field2 >> 8), (byte)field2,
            field3,
        ];

        var entryBytes = new List<byte>();
        entryBytes.AddRange(Entry(0, 0, 0));
        entryBytes.AddRange(Entry(1, object1Offset, 0));
        entryBytes.AddRange(Entry(2, 1, 0));
        entryBytes.AddRange(Entry(1, xrefStreamOffset, 0));

        buffer.AddRange("3 0 obj\n"u8.ToArray());
        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes(
            $"<< /Type /XRef /Size 4 /W [1 4 1] /Root 2 0 R /Length {entryBytes.Count} >>\nstream\n"));
        buffer.AddRange(entryBytes);
        buffer.AddRange("\nendstream\nendobj\n"u8.ToArray());

        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"startxref\n{xrefStreamOffset}\n%%EOF\n"));
        return [.. buffer];
    }

    /// <summary>Proves that an object stream declaring an <c>/N</c> far larger than its decoded byte length is rejected up front instead of spinning through a huge declared entry count.</summary>
    [Fact]
    public void PdfDocument_Open_ObjectStream_DeclaredCountExceedsDecodedLength_ThrowsInvalidDataException()
    {
        // Arrange
        var pdfBytes = BuildObjectStreamDeclaredCountExceedsDecodedLengthPdf();

        // Act & Assert
        using var stream = new MemoryStream(pdfBytes);
        Assert.Throws<InvalidDataException>(() => PdfDocument.Open(stream));
    }

    /// <summary>
    ///     Builds an in-memory, classic <c>xref</c>-table PDF whose single subsection header
    ///     declares a wildly inflated entry count (one million) immediately followed by only a
    ///     literal <c>trailer</c> keyword and a tiny trailer dictionary - no real entry bytes at
    ///     all. Without an upfront bound check relating the declared count to the bytes actually
    ///     remaining in the buffer, the classic cross-reference parser's entry-reading loop would
    ///     keep calling <c>NextToken</c> for up to the declared count of iterations, burning CPU
    ///     time proportional to the attacker's chosen count rather than the file's real content.
    /// </summary>
    private static byte[] BuildClassicXrefSubsectionCountExceedsBufferLengthPdf()
    {
        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());

        var xrefOffset = buffer.Count;

        // A declared subsection count of one million, with no real entry bytes following it at
        // all - the "trailer" keyword appears immediately, far short of satisfying even one real
        // "N G n\n" entry triplet, let alone a million of them.
        buffer.AddRange("xref\n0 1000000\n"u8.ToArray());
        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes(
            $"trailer\n<< /Size 1 /Root 1 0 R >>\nstartxref\n{xrefOffset}\n%%EOF\n"));

        return [.. buffer];
    }

    /// <summary>Proves that a classic cross-reference subsection header declaring an entry count far larger than the bytes remaining in the buffer is rejected up front instead of spinning through a huge declared count.</summary>
    [Fact]
    public void PdfDocument_Open_ClassicXref_SubsectionCountExceedsBufferLength_ThrowsInvalidDataException()
    {
        // Arrange
        var pdfBytes = BuildClassicXrefSubsectionCountExceedsBufferLengthPdf();

        // Act & Assert
        using var stream = new MemoryStream(pdfBytes);
        Assert.Throws<InvalidDataException>(() => PdfDocument.Open(stream));
    }

    /// <summary>Proves that a page object compressed inside a <c>/Type /ObjStm</c> object stream is decompressed and resolved correctly.</summary>
    [Fact]
    public void PdfDocument_Open_ObjectStream_DecompressesAndResolvesCompressedPage()
    {
        // Arrange & Act
        using var document = PdfDocument.Open(Fixture("object-stream.pdf"));

        // Assert
        Assert.Equal(1, document.PageCount);
        var info = document.GetPageInfo(0);
        Assert.Equal(220, info.Width);
        Assert.Equal(320, info.Height);
    }

    /// <summary>Proves that a hybrid classic trailer with an <c>/XRefStm</c> link resolves an entry that only the supplementary xref stream describes.</summary>
    [Fact]
    public void PdfDocument_Open_HybridXref_ResolvesCompressedEntryViaXRefStm()
    {
        // Arrange & Act
        using var document = PdfDocument.Open(Fixture("hybrid-xref.pdf"));

        // Assert
        Assert.Equal(1, document.PageCount);
        var info = document.GetPageInfo(0);
        Assert.Equal(250, info.Width);
        Assert.Equal(350, info.Height);
    }

    /// <summary>Proves that a document with no <c>startxref</c>/<c>xref</c>/<c>trailer</c> at all still resolves via the linear-scan fallback.</summary>
    [Fact]
    public void PdfDocument_Open_MalformedStartxref_FallsBackToLinearScan()
    {
        // Arrange & Act
        using var document = PdfDocument.Open(Fixture("malformed-startxref.pdf"));

        // Assert
        Assert.Equal(1, document.PageCount);
        var info = document.GetPageInfo(0);
        Assert.Equal(180, info.Width);
        Assert.Equal(260, info.Height);
    }

    /// <summary>
    ///     Proves that a stream object declaring a crafted, near-<see cref="int.MaxValue"/>
    ///     <c>/Length</c> far beyond the end of the file is recovered by PdfKit (it ends the stream at the
    ///     real <c>endstream</c>): the document still opens and renders without throwing and without an
    ///     undocumented exception. Builds the stream object by hand (rather than via
    ///     <see cref="BuildStreamObjectBody"/>, which always computes a correct, consistent <c>/Length</c>)
    ///     specifically so the declared <c>/Length</c> can diverge from the actual byte count present.
    /// </summary>
    [Fact]
    public void PdfDocument_Render_StreamLengthBeyondTheFile_IsRecovered()
    {
        // Arrange: a /Length just below int.MaxValue on a form stream of two bytes
        const int declaredLength = int.MaxValue - 100;
        var streamData = "AB"u8.ToArray();
        var header = System.Text.Encoding.ASCII.GetBytes(
            $"<< /Type /XObject /Subtype /Form /BBox [0 0 100 100] /Length {declaredLength} >>\nstream\n");
        var footer = "\nendstream"u8.ToArray();
        var formStream = new byte[header.Length + streamData.Length + footer.Length];
        header.CopyTo(formStream, 0);
        streamData.CopyTo(formStream, header.Length);
        footer.CopyTo(formStream, header.Length + streamData.Length);

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/Fm0 Do",
            "/XObject << /Fm0 5 0 R >>",
            [formStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert
        Assert.Equal(100, surface.Width);
    }

    /// <summary>
    ///     Proves that the linear-scan fallback (<c>linear-scan-stream-noise.pdf</c> - no
    ///     <c>startxref</c>/<c>xref</c>/<c>trailer</c> at all, mirroring
    ///     <c>malformed-startxref.pdf</c>) still opens successfully even though an unrelated,
    ///     unreferenced stream object's raw payload contains a stray <c>&lt;</c> byte
    ///     immediately followed by <c>Z</c> - neither a hex digit nor whitespace. Before the
    ///     crash fix, <c>ScanObjectOffsets</c>/<c>ScanForTrailerDictionary</c> located "N G obj"/
    ///     "trailer" markers by tokenizing the *entire* raw buffer with a general-purpose
    ///     tokenizer (including stream payloads never meant to be parsed as PDF syntax): the
    ///     tokenizer's hex-string reader would reach the stray <c>&lt;Z</c> and throw
    ///     <see cref="InvalidDataException"/> from inside the fallback itself, with no further
    ///     <c>catch</c> around it, escaping <see cref="PdfDocument.Open(Stream, string?)"/>
    ///     entirely as an unhandled exception. The fix instead locates markers via raw
    ///     byte-pattern matching (and, for the trailer scan, a narrowly-scoped per-candidate
    ///     tokenizer wrapped in its own <c>try</c>/<c>catch</c>), so the same noise byte is simply
    ///     skipped over.
    /// </summary>
    [Fact]
    public void PdfDocument_Open_LinearScanFallback_StreamPayloadContainsInvalidHexByte_OpensWithoutThrowing()
    {
        // Arrange
        PdfDocument? document = null;

        // Act
        var exception = Record.Exception(() => document = PdfDocument.Open(Fixture("linear-scan-stream-noise.pdf")));
        using (document)
        {
            // Assert
            Assert.Null(exception);
            Assert.NotNull(document);
            Assert.Equal(1, document.PageCount);
            var info = document.GetPageInfo(0);
            Assert.Equal(150, info.Width);
            Assert.Equal(220, info.Height);
        }
    }

    /// <summary>
    ///     Proves that a page dictionary compressed inside a <c>/Type /ObjStm</c> object stream
    ///     (<c>object-stream-linear-scan-fallback.pdf</c>) is resolvable even when normal
    ///     cross-reference/trailer parsing cannot run at all (the fixture, like
    ///     <c>malformed-startxref.pdf</c>, has no <c>startxref</c>/<c>xref</c>/<c>trailer</c>),
    ///     forcing <c>BuildLinearScanFallback</c> to be the document's only route to a working
    ///     object table. The fallback's raw byte scan finds the object stream directly (it has
    ///     its own literal <c>5 0 obj</c> marker), and
    ///     <c>RegisterCompressedObjectsFromObjectStreams</c> then decodes it to register the page
    ///     dictionary (object 3) compressed within it - resolved here via fully public,
    ///     observable behavior (rendering the page that depends on it, not an internal
    ///     test-only accessor): the fixture's single page paints an opaque red rectangle across
    ///     its entire 100x100 <c>/MediaBox</c>, so a successful render with the expected color
    ///     proves the compressed page dictionary - and its <c>/Contents</c> reference - were both
    ///     genuinely recovered, not merely that <see cref="PdfDocument.PageCount"/> reports 1.
    /// </summary>
    [Fact]
    public void PdfDocument_Open_LinearScanFallback_ResolvesPageCompressedInObjectStream()
    {
        // Arrange & Act
        using var document = PdfDocument.Open(Fixture("object-stream-linear-scan-fallback.pdf"));

        // Assert
        Assert.Equal(1, document.PageCount);
        var info = document.GetPageInfo(0);
        Assert.Equal(100, info.Width);
        Assert.Equal(100, info.Height);

        using var surface = document.Render(0, 100, 100, Transparent);
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[50, 50]);
    }

    /// <summary>
    ///     Builds an in-memory, single-page PDF with no <c>xref</c> table or <c>startxref</c> at
    ///     all (forcing <c>BuildLinearScanFallback</c>'s raw byte scan to be the only route to a
    ///     working object table), where object 3 (the Page) is first defined directly and early
    ///     in the file (pointing its <c>/Contents</c> at object 4, a red-filling stream), then
    ///     redefined later in physical file order via a compressed <c>/Type /ObjStm</c> container
    ///     (object 6, pointing <c>/Contents</c> instead at object 5, a blue-filling stream) -
    ///     mirroring a realistic incrementally-updated document where a later save redefines an
    ///     object via a compressed object stream rather than a fresh direct definition. The two
    ///     candidate definitions are otherwise identical (same parent, same media box) so the only
    ///     observable difference is which content stream ends up referenced.
    /// </summary>
    private static byte[] BuildLinearScanFallbackWithLaterCompressedPageRedefinitionPdf()
    {
        var redPageBytes = "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>"u8.ToArray();
        var bluePageBytes = "<< /Type /Page /Parent 2 0 R /Contents 5 0 R >>"u8.ToArray();
        var objStmHeader = "3 0\n"u8.ToArray();
        var objStmContent = new List<byte>();
        objStmContent.AddRange(objStmHeader);
        objStmContent.AddRange(bluePageBytes);

        var redContentBytes = "1 0 0 rg 0 0 100 100 re f"u8.ToArray();
        var blueContentBytes = "0 0 1 rg 0 0 100 100 re f"u8.ToArray();

        // Objects appear, in physical file order, as: 1 (Catalog), 2 (Pages), 3 (Page, the
        // ORIGINAL direct definition pointing at the red content stream), 4 (red content
        // stream), 5 (blue content stream), 6 (the ObjStm, physically last, compressing a
        // redefinition of object 3 that instead points at the blue content stream). Object 3's
        // only direct "3 0 obj" header is the original/red one; its later/blue redefinition
        // exists solely compressed inside object 6.
        var numbers = new[] { 1, 2, 3, 4, 5, 6 };
        var bodies = new List<byte[]>
        {
            "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray(),
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>"u8.ToArray(),
            redPageBytes,
            BuildStreamObjectBody($"/Length {redContentBytes.Length}", redContentBytes),
            BuildStreamObjectBody($"/Length {blueContentBytes.Length}", blueContentBytes),
            BuildStreamObjectBody($"/Type /ObjStm /N 1 /First {objStmHeader.Length}", [.. objStmContent]),
        };

        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());
        for (var i = 0; i < bodies.Count; i++)
        {
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{numbers[i]} 0 obj\n"));
            buffer.AddRange(bodies[i]);
            buffer.AddRange("\nendobj\n"u8.ToArray());
        }

        return [.. buffer];
    }

    /// <summary>
    ///     Proves that when a compressed object stream redefines an object number that was
    ///     already registered by an earlier direct definition, the fallback's compressed-object
    ///     registration (<c>RegisterCompressedObjectsFromObjectStreams</c>) keeps the definition
    ///     that physically occurs later in the file - matching <c>ScanObjectOffsets</c>'s own
    ///     "later occurrence wins" rule for direct objects - rather than unconditionally
    ///     preferring whichever definition happened to be registered first. See
    ///     <see cref="BuildLinearScanFallbackWithLaterCompressedPageRedefinitionPdf"/>: object 3
    ///     (the Page) is first defined directly (pointing at a red content stream) and then
    ///     redefined, later in the file, compressed inside an <c>/Type /ObjStm</c> (pointing at a
    ///     blue content stream). The rendered page must be blue, proving the later compressed
    ///     redefinition - not the earlier direct one - was resolved.
    /// </summary>
    [Fact]
    public void PdfDocument_Open_LinearScanFallback_LaterCompressedRedefinitionOverridesEarlierDirectObject()
    {
        // Arrange
        var pdfBytes = BuildLinearScanFallbackWithLaterCompressedPageRedefinitionPdf();

        // Act
        using var stream = new MemoryStream(pdfBytes);
        using var document = PdfDocument.Open(stream);

        // Assert
        Assert.Equal(1, document.PageCount);
        using var surface = document.Render(0, 100, 100, Transparent);
        Assert.Equal(new Canvas.Rgba32(0, 0, 255, 255), surface[50, 50]);
    }

    /// <summary>
    ///     Builds an in-memory, single-page PDF with no <c>xref</c> table or <c>startxref</c> at
    ///     all (forcing <c>BuildLinearScanFallback</c>'s raw byte scan to be the only route to a
    ///     working object table), where object 3 (the Page, referenced by object 2's <c>/Kids</c>)
    ///     is never directly defined - it exists only compressed inside object 4's
    ///     <c>/Type /ObjStm</c> container, whose header entry declares a non-integer object
    ///     number ("3.5", not "3"). Narrowing "3.5" to an <see cref="int"/> via a bare cast before
    ///     registering it as a compressed-object entry would truncate it to 3 and coincidentally
    ///     register a working (if grammatically illegitimate) entry for object 3; correctly
    ///     rejecting the malformed header instead leaves object 3 permanently undefined.
    /// </summary>
    private static byte[] BuildLinearScanFallbackWithNonIntegerCompressedObjectNumberPdf()
    {
        var pageBytes = "<< /Type /Page /Parent 2 0 R /Contents 5 0 R >>"u8.ToArray();
        var objStmHeader = "3.5 0\n"u8.ToArray();
        var objStmContent = new List<byte>();
        objStmContent.AddRange(objStmHeader);
        objStmContent.AddRange(pageBytes);

        var contentBytes = "10 10 40 40 re f"u8.ToArray();
        // Index 0 -> object 1, index 1 -> object 2, index 2 -> object 4, index 3 -> object 5:
        // object 3 (the Page) is deliberately skipped here - it exists only compressed inside
        // object 4's /ObjStm, never as its own directly-scannable "3 0 obj" marker.
        var numbers = new[] { 1, 2, 4, 5 };
        var bodies = new List<byte[]>
        {
            "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray(),
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>"u8.ToArray(),
            BuildStreamObjectBody($"/Type /ObjStm /N 1 /First {objStmHeader.Length}", [.. objStmContent]),
            BuildStreamObjectBody($"/Length {contentBytes.Length}", contentBytes),
        };

        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());
        for (var i = 0; i < bodies.Count; i++)
        {
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{numbers[i]} 0 obj\n"));
            buffer.AddRange(bodies[i]);
            buffer.AddRange("\nendobj\n"u8.ToArray());
        }

        return [.. buffer];
    }

    /// <summary>
    ///     Proves that a compressed object's header declaring a non-integer object number (for
    ///     example "3.5" where "3" is expected, see
    ///     <see cref="BuildLinearScanFallbackWithNonIntegerCompressedObjectNumberPdf"/>) is never
    ///     registered under its truncated integer value during linear-scan-fallback recovery: the
    ///     referencing object remains genuinely undefined and resolution fails with
    ///     <see cref="InvalidDataException"/>, rather than silently succeeding against an object
    ///     the PDF grammar does not actually permit.
    /// </summary>
    [Fact]
    public void PdfDocument_Open_LinearScanFallback_CompressedObjectNonIntegerNumber_ThrowsInvalidDataException()
    {
        // Arrange
        var pdfBytes = BuildLinearScanFallbackWithNonIntegerCompressedObjectNumberPdf();

        // Act & Assert
        using var stream = new MemoryStream(pdfBytes);
        Assert.Throws<InvalidDataException>(() => PdfDocument.Open(stream));
    }

    /// <summary>
    ///     Builds an in-memory, single-page PDF with no <c>xref</c> table or <c>startxref</c> at
    ///     all (forcing linear-scan fallback), whose object 3 - the Page - is never directly
    ///     defined - it exists only compressed inside object 4's <c>/Type /ObjStm</c> container,
    ///     whose dictionary declares a non-integer entry count (<c>/N 1.5</c>, not <c>/N 1</c>)
    ///     even though the container's own header content still spells out exactly one
    ///     well-formed <c>3 0</c> entry. Narrowing "1.5" to an <see cref="int"/> via a bare cast
    ///     before using it as the number of header entries to read would truncate it to 1 and
    ///     coincidentally read that one legitimate-looking entry anyway, accepting a container the
    ///     PDF grammar does not actually permit; correctly rejecting the malformed <c>/N</c>
    ///     instead discards the whole container's entries, leaving object 3 permanently
    ///     undefined.
    /// </summary>
    private static byte[] BuildLinearScanFallbackWithNonIntegerObjectStreamCountPdf()
    {
        var pageBytes = "<< /Type /Page /Parent 2 0 R /Contents 5 0 R >>"u8.ToArray();
        var objStmHeader = "3 0\n"u8.ToArray();
        var objStmContent = new List<byte>();
        objStmContent.AddRange(objStmHeader);
        objStmContent.AddRange(pageBytes);

        var contentBytes = "10 10 40 40 re f"u8.ToArray();
        // Index 0 -> object 1, index 1 -> object 2, index 2 -> object 4, index 3 -> object 5:
        // object 3 (the Page) is deliberately skipped here - it exists only compressed inside
        // object 4's /ObjStm, never as its own directly-scannable "3 0 obj" marker.
        var numbers = new[] { 1, 2, 4, 5 };
        var bodies = new List<byte[]>
        {
            "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray(),
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>"u8.ToArray(),
            BuildStreamObjectBody($"/Type /ObjStm /N 1.5 /First {objStmHeader.Length}", [.. objStmContent]),
            BuildStreamObjectBody($"/Length {contentBytes.Length}", contentBytes),
        };

        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());
        for (var i = 0; i < bodies.Count; i++)
        {
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{numbers[i]} 0 obj\n"));
            buffer.AddRange(bodies[i]);
            buffer.AddRange("\nendobj\n"u8.ToArray());
        }

        return [.. buffer];
    }

    /// <summary>
    ///     Proves that an object stream's declared entry count (for example <c>/N 1.5</c> where
    ///     <c>/N 1</c> is expected, see
    ///     <see cref="BuildLinearScanFallbackWithNonIntegerObjectStreamCountPdf"/>) is never
    ///     narrowed to its truncated integer value and used to read header entries during
    ///     linear-scan-fallback recovery: the container is rejected outright and the compressed
    ///     object it would otherwise have declared remains genuinely undefined, so resolution
    ///     fails with <see cref="InvalidDataException"/> rather than silently succeeding against a
    ///     container the PDF grammar does not actually permit.
    /// </summary>
    [Fact]
    public void PdfDocument_Open_LinearScanFallback_ObjectStreamNonIntegerCount_ThrowsInvalidDataException()
    {
        // Arrange
        var pdfBytes = BuildLinearScanFallbackWithNonIntegerObjectStreamCountPdf();

        // Act & Assert
        using var stream = new MemoryStream(pdfBytes);
        Assert.Throws<InvalidDataException>(() => PdfDocument.Open(stream));
    }

    /// <summary>
    ///     Builds an in-memory, single-page PDF with no <c>xref</c> table or <c>startxref</c> at
    ///     all (forcing <c>BuildLinearScanFallback</c>'s raw byte scan to be the only route to a
    ///     working object table, mirroring <c>malformed-startxref.pdf</c>'s own precedent), whose
    ///     object 4 (the <c>/Contents</c> stream) payload embeds a PDF comment
    ///     (<c>% ...noise... 3 0 obj ...noise...</c>) that byte-for-byte matches the literal
    ///     <c>N G obj</c> pattern <c>ScanObjectOffsets</c> searches for - a benign, syntactically
    ///     valid content-stream comment that nonetheless coincidentally spells out what looks
    ///     like a header for object 3 (the real Page object, already declared earlier in the
    ///     file). Without excluding stream payloads from the raw byte scan, this later,
    ///     in-payload match would overwrite object 3's real, legitimate offset (the scan's
    ///     documented "later match wins" semantics) with a bogus offset pointing into the middle
    ///     of object 4's own stream payload - corrupting an unrelated object's cross-reference
    ///     entry from binary/text noise that was never meant to be parsed as PDF syntax.
    /// </summary>
    private static byte[] BuildLinearScanFallbackWithObjMarkerInsideStreamPayload()
    {
        var contentBytes = System.Text.Encoding.ASCII.GetBytes(
            "10 10 40 40 re f\n% noise noise 3 0 obj noise noise\n");

        var bodies = new List<byte[]>
        {
            "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray(),
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>"u8.ToArray(),
            "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>"u8.ToArray(),
            BuildStreamObjectBody($"/Length {contentBytes.Length}", contentBytes),
        };

        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());
        for (var i = 0; i < bodies.Count; i++)
        {
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{i + 1} 0 obj\n"));
            buffer.AddRange(bodies[i]);
            buffer.AddRange("\nendobj\n"u8.ToArray());
        }

        return [.. buffer];
    }

    /// <summary>
    ///     Proves that a byte sequence resembling an <c>N G obj</c> marker inside a stream
    ///     payload (here, a syntactically valid content-stream comment that happens to spell out
    ///     <c>3 0 obj</c> - see
    ///     <see cref="BuildLinearScanFallbackWithObjMarkerInsideStreamPayload"/>) is never mistaken
    ///     for a genuine object header by the linear-scan fallback's raw byte scan: the document
    ///     still resolves object 3 (the Page) to its real, correct offset and renders the expected
    ///     filled rectangle, rather than having that offset silently overwritten by the bogus
    ///     in-payload match.
    /// </summary>
    [Fact]
    public void PdfDocument_Open_LinearScanFallback_ObjMarkerInsideStreamPayload_DoesNotCorruptOffsets()
    {
        // Arrange
        var pdfBytes = BuildLinearScanFallbackWithObjMarkerInsideStreamPayload();

        // Act
        using var stream = new MemoryStream(pdfBytes);
        using var document = PdfDocument.Open(stream);

        // Assert
        Assert.Equal(1, document.PageCount);
        var info = document.GetPageInfo(0);
        Assert.Equal(100, info.Width);
        Assert.Equal(100, info.Height);

        using var surface = document.Render(0, 100, 100, Transparent);
        Assert.Equal(Black, surface[30, 70]);
        Assert.Equal(default, surface[5, 5]);
    }

    /// <summary>
    ///     Builds an in-memory, single-page PDF with no <c>xref</c> table or <c>startxref</c> at
    ///     all (forcing <c>BuildLinearScanFallback</c>'s raw byte scan to be the only route to a
    ///     working object table), where object 3 (the Page) is a plain dictionary - not a stream -
    ///     whose own value content happens to contain the standalone word "stream" (inside a
    ///     string literal, a perfectly ordinary and syntactically valid dictionary value). Object
    ///     4 (the real <c>/Contents</c> stream) immediately follows it.
    /// </summary>
    private static byte[] BuildLinearScanFallbackWithStreamWordInsideDictionaryValue()
    {
        var contentBytes = "10 10 40 40 re f"u8.ToArray();

        var bodies = new List<byte[]>
        {
            "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray(),
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>"u8.ToArray(),
            "<< /Type /Page /Parent 2 0 R /Contents 4 0 R /Description (this is a stream of data, not a real stream keyword) >>"u8
                .ToArray(),
            BuildStreamObjectBody($"/Length {contentBytes.Length}", contentBytes),
        };

        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());
        for (var i = 0; i < bodies.Count; i++)
        {
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{i + 1} 0 obj\n"));
            buffer.AddRange(bodies[i]);
            buffer.AddRange("\nendobj\n"u8.ToArray());
        }

        return [.. buffer];
    }

    /// <summary>
    ///     Proves that the word "stream" occurring inside a plain (non-stream) dictionary's own
    ///     value content - rather than as the dictionary's real, immediately-following
    ///     <c>stream</c> keyword - is never mistaken by the linear-scan fallback for the start of
    ///     that object's payload (see
    ///     <see cref="BuildLinearScanFallbackWithStreamWordInsideDictionaryValue"/>). Before this
    ///     was fixed, the raw byte scan would treat that coincidental "stream" word as genuine,
    ///     then search forward for the next "endstream" keyword - which belongs to the real,
    ///     unrelated object 4 - and skip straight past object 4's own "4 0 obj" header in the
    ///     process, silently dropping it from the reconstructed cross-reference table. This test
    ///     proves object 4 (the page's <c>/Contents</c> stream) still resolves and renders
    ///     correctly instead.
    /// </summary>
    [Fact]
    public void PdfDocument_Open_LinearScanFallback_StreamWordInsideDictionaryValue_DoesNotSkipFollowingObject()
    {
        // Arrange
        var pdfBytes = BuildLinearScanFallbackWithStreamWordInsideDictionaryValue();

        // Act
        using var stream = new MemoryStream(pdfBytes);
        using var document = PdfDocument.Open(stream);

        // Assert
        Assert.Equal(1, document.PageCount);
        var info = document.GetPageInfo(0);
        Assert.Equal(100, info.Width);
        Assert.Equal(100, info.Height);

        using var surface = document.Render(0, 100, 100, Transparent);
        Assert.Equal(Black, surface[30, 70]);
        Assert.Equal(default, surface[5, 5]);
    }

    /// <summary>
    ///     Builds an in-memory, single-page PDF with no cross-reference table or
    ///     <c>startxref</c> at all (forcing linear-scan fallback): the real object 3 (the Page)
    ///     is defined with a genuine, early <c>3 0 obj</c> header, while an unrelated, later
    ///     object 5's own plain (non-stream) dictionary contains a <c>/Decoy</c> string value
    ///     whose text happens to spell out a byte-perfect <c>3 0 obj</c> sequence of its own -
    ///     but embedded mid-line, never at the start of a line the way a genuine indirect-object
    ///     header always is.
    /// </summary>
    private static byte[] BuildLinearScanFallbackWithObjMarkerInsideNonStreamDictionaryValue()
    {
        var contentBytes = "10 10 40 40 re f"u8.ToArray();
        var bodies = new List<byte[]>
        {
            "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray(),
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>"u8.ToArray(),
            "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>"u8.ToArray(),
            BuildStreamObjectBody($"/Length {contentBytes.Length}", contentBytes),
            "<< /Decoy (unrelated text mentions 3 0 obj in passing) >>"u8.ToArray(),
        };

        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());
        for (var i = 0; i < bodies.Count; i++)
        {
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{i + 1} 0 obj\n"));
            buffer.AddRange(bodies[i]);
            buffer.AddRange("\nendobj\n"u8.ToArray());
        }

        return [.. buffer];
    }

    /// <summary>
    ///     Proves that a byte-perfect <c>N G obj</c> sequence embedded mid-line inside an
    ///     unrelated, later object's own dictionary value (see
    ///     <see cref="BuildLinearScanFallbackWithObjMarkerInsideNonStreamDictionaryValue"/>) is
    ///     never mistaken for a genuine indirect-object header, even though it is positioned
    ///     later in the file than the real header for the same object number and so would
    ///     otherwise win under the scan's own "later occurrence overrides an earlier one"
    ///     semantics - corrupting that object's real, correct offset. The real object 3 (the
    ///     page) must still resolve and render correctly using its own genuine, earlier header.
    /// </summary>
    [Fact]
    public void PdfDocument_Open_LinearScanFallback_ObjMarkerInsideNonStreamDictionaryValue_DoesNotCorruptOffset()
    {
        // Arrange
        var pdfBytes = BuildLinearScanFallbackWithObjMarkerInsideNonStreamDictionaryValue();

        // Act
        using var stream = new MemoryStream(pdfBytes);
        using var document = PdfDocument.Open(stream);

        // Assert
        Assert.Equal(1, document.PageCount);
        using var surface = document.Render(0, 100, 100, Transparent);
        Assert.Equal(Black, surface[30, 70]);
        Assert.Equal(default, surface[5, 5]);
    }

    /// <summary>
    ///     Builds an in-memory, single-page PDF with no cross-reference table or
    ///     <c>startxref</c> at all (forcing linear-scan fallback): an unreferenced object 4's own
    ///     stream payload deliberately contains an early, coincidental <c>endstream</c> byte
    ///     sequence followed by further payload bytes that themselves spell out a byte-perfect,
    ///     line-start <c>3 0 obj</c> header - mimicking the real object 3's own header - all
    ///     covered by object 4's declared <c>/Length</c>, with the genuine <c>endstream</c>
    ///     keyword only at the true end of that declared length.
    /// </summary>
    private static byte[] BuildLinearScanFallbackWithEarlyFalseEndstreamInStreamPayload()
    {
        var bodies = new List<byte[]>
        {
            "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray(),
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>"u8.ToArray(),
            "<< /Type /Page /Parent 2 0 R /Contents 5 0 R >>"u8.ToArray(),
        };

        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());
        for (var i = 0; i < bodies.Count; i++)
        {
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{i + 1} 0 obj\n"));
            buffer.AddRange(bodies[i]);
            buffer.AddRange("\nendobj\n"u8.ToArray());
        }

        // Object 4 is an unreferenced, irrelevant stream. Its declared /Length covers the whole
        // payload below, through the real, final "endstream" keyword - but the payload's own
        // bytes contain an early, false "endstream" occurrence partway through, followed by a
        // false, line-start "3 0 obj" header of their own.
        var payloadBody = "XXXXX\nendstream\n3 0 obj\n<< /Bogus (decoy) >>\nendobj\n"u8.ToArray();
        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"4 0 obj\n<< /Length {payloadBody.Length} >>\nstream\n"));
        buffer.AddRange(payloadBody);
        buffer.AddRange("endstream\nendobj\n"u8.ToArray());

        var contentBytes = "10 10 40 40 re f"u8.ToArray();
        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes("5 0 obj\n"));
        buffer.AddRange(BuildStreamObjectBody($"/Length {contentBytes.Length}", contentBytes));
        buffer.AddRange("\nendobj\n"u8.ToArray());

        buffer.AddRange("%%EOF\n"u8.ToArray());
        return [.. buffer];
    }

    /// <summary>
    ///     Proves that an early, coincidental <c>endstream</c> byte sequence occurring partway
    ///     through a stream's own payload (see
    ///     <see cref="BuildLinearScanFallbackWithEarlyFalseEndstreamInStreamPayload"/>) does not
    ///     end the protected payload range too soon. Ending it early would leave the remainder of
    ///     the real payload bytes - including a false, line-start <c>3 0 obj</c> header embedded
    ///     within them - to be scanned again as ordinary document bytes, corrupting the real object
    ///     3's correct offset. The real object 3 (the page) must still resolve and render
    ///     correctly.
    /// </summary>
    [Fact]
    public void PdfDocument_Open_LinearScanFallback_EarlyFalseEndstreamInPayload_DoesNotCorruptOffsets()
    {
        // Arrange
        var pdfBytes = BuildLinearScanFallbackWithEarlyFalseEndstreamInStreamPayload();

        // Act
        using var stream = new MemoryStream(pdfBytes);
        using var document = PdfDocument.Open(stream);

        // Assert
        Assert.Equal(1, document.PageCount);
        using var surface = document.Render(0, 100, 100, Transparent);
        Assert.Equal(Black, surface[30, 70]);
        Assert.Equal(default, surface[5, 5]);
    }

    /// <summary>
    ///     Builds the same scenario as
    ///     <see cref="BuildLinearScanFallbackWithEarlyFalseEndstreamInStreamPayload"/> (an early,
    ///     coincidental <c>endstream</c> byte sequence partway through a stream's own payload,
    ///     followed by a false, line-start <c>3 0 obj</c> header), except the stream's own
    ///     <c>/Length</c> is an indirect reference rather than a direct integer - so
    ///     <c>TryGetDeclaredStreamEnd</c> cannot trust it, forcing the fallback raw
    ///     <c>endstream</c> search to be exercised instead of the declared-length path.
    /// </summary>
    private static byte[] BuildLinearScanFallbackWithEarlyFalseEndstreamAndIndirectLength()
    {
        var bodies = new List<byte[]>
        {
            "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray(),
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>"u8.ToArray(),
            "<< /Type /Page /Parent 2 0 R /Contents 5 0 R >>"u8.ToArray(),
        };

        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());
        for (var i = 0; i < bodies.Count; i++)
        {
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{i + 1} 0 obj\n"));
            buffer.AddRange(bodies[i]);
            buffer.AddRange("\nendobj\n"u8.ToArray());
        }

        // Object 4 is an unreferenced, irrelevant stream whose /Length is an indirect reference
        // (object 6), so the declared-length boundary check cannot be used. Its payload contains
        // an early, false "endstream" occurrence that is NOT itself immediately followed by
        // "endobj" (it is instead followed by a false, line-start "3 0 obj" header) - so it must
        // be rejected in favor of the later, real "endstream" that IS followed by "endobj".
        var payloadBody = "XXXXX\nendstream\n3 0 obj\n<< /Bogus (decoy) >>\nendobj\nYYYY"u8.ToArray();
        buffer.AddRange("4 0 obj\n<< /Length 6 0 R >>\nstream\n"u8.ToArray());
        buffer.AddRange(payloadBody);
        buffer.AddRange("endstream\nendobj\n"u8.ToArray());

        var contentBytes = "10 10 40 40 re f"u8.ToArray();
        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes("5 0 obj\n"));
        buffer.AddRange(BuildStreamObjectBody($"/Length {contentBytes.Length}", contentBytes));
        buffer.AddRange("\nendobj\n"u8.ToArray());

        // Object 6: the /Length value object 4's stream dictionary points to. Its own value is
        // irrelevant to this test - it is never trusted as a declared length boundary merely by
        // being referenced indirectly.
        buffer.AddRange("6 0 obj\n9999\nendobj\n"u8.ToArray());

        buffer.AddRange("%%EOF\n"u8.ToArray());
        return [.. buffer];
    }

    /// <summary>
    ///     Proves that when a stream's own <c>/Length</c> is an indirect reference (so the
    ///     declared-length boundary cannot be trusted), the fallback raw <c>endstream</c> search
    ///     rejects an early, coincidental <c>endstream</c> byte sequence that is not itself
    ///     immediately followed by <c>endobj</c>, instead continuing to the later, real
    ///     <c>endstream</c> that is. Accepting the first, false match would end the protected
    ///     payload range too soon, exposing the remainder of the payload - including a false,
    ///     line-start <c>3 0 obj</c> header embedded within it - to be scanned again as ordinary
    ///     document bytes, corrupting the real object 3's correct offset. The real object 3 (the
    ///     page) must still resolve and render correctly.
    /// </summary>
    [Fact]
    public void PdfDocument_Open_LinearScanFallback_EarlyFalseEndstreamWithIndirectLength_DoesNotCorruptOffsets()
    {
        // Arrange
        var pdfBytes = BuildLinearScanFallbackWithEarlyFalseEndstreamAndIndirectLength();

        // Act
        using var stream = new MemoryStream(pdfBytes);
        using var document = PdfDocument.Open(stream);

        // Assert
        Assert.Equal(1, document.PageCount);
        using var surface = document.Render(0, 100, 100, Transparent);
        Assert.Equal(Black, surface[30, 70]);
        Assert.Equal(default, surface[5, 5]);
    }

    /// <summary>
    ///     Builds an in-memory, single-page PDF with no cross-reference table or
    ///     <c>startxref</c> at all (forcing linear-scan fallback), whose object 1 (the catalog)
    ///     and object 2 (the Pages node) headers are deliberately written on the same physical
    ///     line, separated only by a single space after the first object's <c>endobj</c> rather
    ///     than a line break - valid per the PDF grammar (whitespace alone separates tokens; an
    ///     indirect object is not required to begin its own line) but previously rejected by a
    ///     line-start heuristic this fallback no longer relies on.
    /// </summary>
    private static byte[] BuildLinearScanFallbackWithObjectHeaderNotAtLineStart()
    {
        var catalogBytes = "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray();
        var pagesBytes = "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>"u8.ToArray();
        var pageBytes = "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>"u8.ToArray();
        var contentBytes = "10 10 40 40 re f"u8.ToArray();

        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());

        buffer.AddRange("1 0 obj\n"u8.ToArray());
        buffer.AddRange(catalogBytes);
        buffer.AddRange(" endobj 2 0 obj\n"u8.ToArray());
        buffer.AddRange(pagesBytes);
        buffer.AddRange("\nendobj\n"u8.ToArray());

        buffer.AddRange("3 0 obj\n"u8.ToArray());
        buffer.AddRange(pageBytes);
        buffer.AddRange("\nendobj\n"u8.ToArray());

        buffer.AddRange("4 0 obj\n"u8.ToArray());
        buffer.AddRange(BuildStreamObjectBody($"/Length {contentBytes.Length}", contentBytes));
        buffer.AddRange("\nendobj\n"u8.ToArray());

        buffer.AddRange("%%EOF\n"u8.ToArray());
        return [.. buffer];
    }

    /// <summary>
    ///     Proves that an object header not conventionally placed at the start of its own line
    ///     (see <see cref="BuildLinearScanFallbackWithObjectHeaderNotAtLineStart"/>) is still
    ///     located by the linear-scan fallback. A previous line-start heuristic would wrongly
    ///     reject this entirely valid header, leaving the Pages node unresolvable so the
    ///     document could not be opened.
    /// </summary>
    [Fact]
    public void PdfDocument_Open_LinearScanFallback_ObjectHeaderNotAtLineStart_StillResolves()
    {
        // Arrange
        var pdfBytes = BuildLinearScanFallbackWithObjectHeaderNotAtLineStart();

        // Act
        using var stream = new MemoryStream(pdfBytes);
        using var document = PdfDocument.Open(stream);

        // Assert
        Assert.Equal(1, document.PageCount);
        using var surface = document.Render(0, 100, 100, Transparent);
        Assert.Equal(Black, surface[30, 70]);
        Assert.Equal(default, surface[5, 5]);
    }

    /// <summary>
    ///     Builds an in-memory, single-page PDF with no cross-reference table or
    ///     <c>startxref</c> at all (forcing linear-scan fallback): the real object 3 (the page) is
    ///     written normally, but a later, unreferenced object 9 contains a literal string value
    ///     spanning several lines whose second line is a byte-perfect, line-start <c>3 0 obj</c>
    ///     decoy header, followed by syntax (<c>bogus</c>) that cannot be parsed as a PDF value.
    ///     A scanner that merely checks "is this candidate at the start of a line" - without
    ///     tracking whether it is lexically inside a string at all - cannot tell this decoy apart
    ///     from a genuine header, and (being the later match) would overwrite the real object 3's
    ///     offset with this bogus one.
    /// </summary>
    private static byte[] BuildLinearScanFallbackWithObjectHeaderDecoyInsideMultilineString()
    {
        var bodies = new List<byte[]>
        {
            "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray(),
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>"u8.ToArray(),
            "<< /Type /Page /Parent 2 0 R /Contents 5 0 R >>"u8.ToArray(),
        };

        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());
        for (var i = 0; i < bodies.Count; i++)
        {
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{i + 1} 0 obj\n"));
            buffer.AddRange(bodies[i]);
            buffer.AddRange("\nendobj\n"u8.ToArray());
        }

        var contentBytes = "10 10 40 40 re f"u8.ToArray();
        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes("5 0 obj\n"));
        buffer.AddRange(BuildStreamObjectBody($"/Length {contentBytes.Length}", contentBytes));
        buffer.AddRange("\nendobj\n"u8.ToArray());

        // Object 9 is an unreferenced, irrelevant dictionary whose /Note value is a literal
        // string spanning several lines. The decoy "3 0 obj" text on the string's second line
        // begins at the start of that line - satisfying a line-start-only check - but it is
        // lexically still inside the enclosing "(...)" string, not real top-level PDF syntax.
        buffer.AddRange("9 0 obj\n<< /Note (line one\n3 0 obj\nbogus\nline four) >>\nendobj\n"u8.ToArray());

        buffer.AddRange("%%EOF\n"u8.ToArray());
        return [.. buffer];
    }

    /// <summary>
    ///     Proves that a byte-perfect, line-start <c>N G obj</c> decoy embedded inside another
    ///     object's literal string value (see
    ///     <see cref="BuildLinearScanFallbackWithObjectHeaderDecoyInsideMultilineString"/>) is
    ///     never mistaken for a real header, regardless of its position on its own line: the real
    ///     object 3 (the page) must still resolve and render correctly, rather than the decoy's
    ///     bogus offset overwriting its real one.
    /// </summary>
    [Fact]
    public void PdfDocument_Open_LinearScanFallback_ObjectHeaderDecoyInsideMultilineString_DoesNotCorruptOffsets()
    {
        // Arrange
        var pdfBytes = BuildLinearScanFallbackWithObjectHeaderDecoyInsideMultilineString();

        // Act
        using var stream = new MemoryStream(pdfBytes);
        using var document = PdfDocument.Open(stream);

        // Assert
        Assert.Equal(1, document.PageCount);
        using var surface = document.Render(0, 100, 100, Transparent);
        Assert.Equal(Black, surface[30, 70]);
        Assert.Equal(default, surface[5, 5]);
    }

    /// <summary>
    ///     Builds an in-memory, single-page PDF with no cross-reference table or
    ///     <c>startxref</c> at all (forcing linear-scan fallback): the catalog is reachable only
    ///     compressed inside object 1's <c>/Type /ObjStm</c> container (so recovering it depends
    ///     on the fallback's compressed-object recovery pass succeeding), while an unrelated,
    ///     directly-located object 7 is also a <c>/Type /ObjStm</c> container declaring a stream
    ///     filter (<c>/DCTDecode</c>) this library does not support for generic stream decoding -
    ///     something that is rejected with <see cref="UnsupportedImageFeatureException"/> rather
    ///     than <see cref="InvalidDataException"/>.
    /// </summary>
    private static byte[] BuildLinearScanFallbackWithUnsupportedFilterObjectStream()
    {
        var catalogBytes = "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray();
        var objStmHeader = "6 0\n"u8.ToArray();
        var objStmContent = new List<byte>();
        objStmContent.AddRange(objStmHeader);
        objStmContent.AddRange(catalogBytes);
        var compressedObjStm = ZlibCompress([.. objStmContent]);

        var bodies = new List<byte[]>
        {
            BuildStreamObjectBody($"/Type /ObjStm /N 1 /First {objStmHeader.Length} /Filter /FlateDecode", compressedObjStm),
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>"u8.ToArray(),
            "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>"u8.ToArray(),
            BuildStreamObjectBody(string.Empty, []),
        };

        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());
        for (var i = 0; i < bodies.Count; i++)
        {
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{i + 1} 0 obj\n"));
            buffer.AddRange(bodies[i]);
            buffer.AddRange("\nendobj\n"u8.ToArray());
        }

        // Object 7: an unrelated, directly-located /Type /ObjStm container declaring an
        // unsupported filter. It contributes nothing needed to resolve the catalog or page, and
        // must not prevent either from being recovered.
        buffer.AddRange("7 0 obj\n"u8.ToArray());
        buffer.AddRange(BuildStreamObjectBody("/Type /ObjStm /N 1 /First 4 /Filter /DCTDecode", "0 0\n1"u8.ToArray()));
        buffer.AddRange("\nendobj\n"u8.ToArray());

        buffer.AddRange("%%EOF\n"u8.ToArray());
        return [.. buffer];
    }

    /// <summary>
    ///     Proves that an unrelated <c>/Type /ObjStm</c> object stream declaring a stream filter
    ///     this library does not support (see
    ///     <see cref="BuildLinearScanFallbackWithUnsupportedFilterObjectStream"/>) does not abort
    ///     recovery of every other object: the real catalog, compressed inside a different,
    ///     supported object stream, must still resolve and the page must still render correctly.
    /// </summary>
    [Fact]
    public void PdfDocument_Open_LinearScanFallback_UnsupportedFilterObjectStream_DoesNotAbortRecovery()
    {
        // Arrange
        var pdfBytes = BuildLinearScanFallbackWithUnsupportedFilterObjectStream();

        // Act
        using var stream = new MemoryStream(pdfBytes);
        using var document = PdfDocument.Open(stream);

        // Assert
        Assert.Equal(1, document.PageCount);
        using var surface = document.Render(0, 100, 100, Transparent);
        Assert.Equal(default, surface[5, 5]);
    }

    /// <summary>
    ///     Builds an in-memory, single-page PDF with no cross-reference table or
    ///     <c>startxref</c> at all (forcing linear-scan fallback) preceded by many unrelated small
    ///     stream objects, so that <c>ScanForTrailerDictionary</c>'s own
    ///     <c>streamPayloadRanges</c> list accumulates many entries before the real trailer
    ///     keyword is ever reached.
    /// </summary>
    private static byte[] BuildLinearScanFallbackWithManyStreamPayloadRangesBeforeTrailer()
    {
        var bodies = new List<byte[]>
        {
            "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray(),
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>"u8.ToArray(),
            "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>"u8.ToArray(),
            BuildStreamObjectBody(string.Empty, []),
        };

        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());
        for (var i = 0; i < bodies.Count; i++)
        {
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{i + 1} 0 obj\n"));
            buffer.AddRange(bodies[i]);
            buffer.AddRange("\nendobj\n"u8.ToArray());
        }

        // Many unrelated, directly-located stream objects - each one contributes its own
        // [Start, End) entry to streamPayloadRanges before the trailer keyword is reached.
        var nextObjectNumber = bodies.Count + 1;
        for (var i = 0; i < 500; i++)
        {
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{nextObjectNumber++} 0 obj\n"));
            buffer.AddRange(BuildStreamObjectBody(string.Empty, System.Text.Encoding.ASCII.GetBytes($"filler-payload-{i}")));
            buffer.AddRange("\nendobj\n"u8.ToArray());
        }

        buffer.AddRange("trailer\n<< /Size 1 /Root 1 0 R >>\n"u8.ToArray());
        buffer.AddRange("%%EOF\n"u8.ToArray());
        return [.. buffer];
    }

    /// <summary>
    ///     Proves that the real trailer is still correctly located when it is preceded by many
    ///     unrelated stream objects (see
    ///     <see cref="BuildLinearScanFallbackWithManyStreamPayloadRangesBeforeTrailer"/>),
    ///     exercising <c>ScanForTrailerDictionary</c>'s monotonically-advancing stream-payload-
    ///     range index across many entries rather than just the one or two ranges earlier,
    ///     smaller fixtures produce.
    /// </summary>
    [Fact]
    public void PdfDocument_Open_LinearScanFallback_ManyStreamPayloadRangesBeforeTrailer_StillResolvesTrailer()
    {
        // Arrange
        var pdfBytes = BuildLinearScanFallbackWithManyStreamPayloadRangesBeforeTrailer();

        // Act
        using var stream = new MemoryStream(pdfBytes);
        using var document = PdfDocument.Open(stream);

        // Assert
        Assert.Equal(1, document.PageCount);
        using var surface = document.Render(0, 100, 100, Transparent);
        Assert.Equal(default, surface[5, 5]);
    }

    /// <summary>
    ///     Builds an in-memory, single-page PDF with no cross-reference table or
    ///     <c>startxref</c> at all (forcing linear-scan fallback): the real object 3 (the Page)
    ///     is defined with a genuine, early <c>3 0 obj</c> header, while later, unstructured raw
    ///     bytes - not inside any comment, string, or stream payload - spell out
    ///     <c>decoy3 0 obj</c>: a byte-perfect <c>3 0 obj</c> sequence whose object number digit
    ///     is only the suffix of the larger regular-byte token <c>decoy3</c>, not a standalone
    ///     number token of its own.
    /// </summary>
    private static byte[] BuildLinearScanFallbackWithObjectNumberAsTokenSuffix()
    {
        var contentBytes = "10 10 40 40 re f"u8.ToArray();
        var bodies = new List<byte[]>
        {
            "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray(),
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>"u8.ToArray(),
            "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>"u8.ToArray(),
            BuildStreamObjectBody($"/Length {contentBytes.Length}", contentBytes),
        };

        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());
        for (var i = 0; i < bodies.Count; i++)
        {
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{i + 1} 0 obj\n"));
            buffer.AddRange(bodies[i]);
            buffer.AddRange("\nendobj\n"u8.ToArray());
        }

        // This decoy is physically positioned after the real "3 0 obj" header above, so it would
        // otherwise win under the scan's "later occurrence overrides an earlier one" semantics
        // were its "3" digit wrongly treated as a standalone object-number token. It sits outside
        // any comment, string, or stream payload, reaching the raw "obj" scan directly.
        buffer.AddRange("decoy3 0 obj\n<< /Foo true >>\nendobj\n"u8.ToArray());

        buffer.AddRange("%%EOF\n"u8.ToArray());
        return [.. buffer];
    }

    /// <summary>
    ///     Proves that an object number embedded as only the numeric suffix of a larger
    ///     regular-byte token (see
    ///     <see cref="BuildLinearScanFallbackWithObjectNumberAsTokenSuffix"/>) is never mistaken
    ///     for a genuine, standalone object-number token, even though the decoy is physically
    ///     positioned later in the file than the real header for the same object number and so
    ///     would otherwise win under the scan's own "later occurrence overrides an earlier one"
    ///     semantics - corrupting that object's real, correct offset. The real object 3 (the
    ///     page) must still resolve and render correctly using its own genuine, earlier header.
    /// </summary>
    [Fact]
    public void PdfDocument_Open_LinearScanFallback_ObjectNumberAsTokenSuffix_DoesNotCorruptOffset()
    {
        // Arrange
        var pdfBytes = BuildLinearScanFallbackWithObjectNumberAsTokenSuffix();

        // Act
        using var stream = new MemoryStream(pdfBytes);
        using var document = PdfDocument.Open(stream);

        // Assert
        Assert.Equal(1, document.PageCount);
        using var surface = document.Render(0, 100, 100, Transparent);
        Assert.Equal(Black, surface[30, 70]);
        Assert.Equal(default, surface[5, 5]);
    }

    /// <summary>
    ///     Builds an in-memory, single-page PDF with no cross-reference table or
    ///     <c>startxref</c> at all (forcing linear-scan fallback): the real object 3 (the Page)
    ///     is defined with a genuine, early <c>3 0 obj</c> header, while later, unstructured raw
    ///     bytes - not inside any comment, string, or stream payload - spell out
    ///     <c>/3 0 obj</c>: a byte-perfect <c>3 0 obj</c> sequence whose object number digit is
    ///     immediately preceded by <c>/</c>, making it lexically the PDF <em>name</em> token
    ///     <c>/3</c> (whose text happens to read "3") rather than a standalone number token.
    /// </summary>
    private static byte[] BuildLinearScanFallbackWithObjectNumberAsNameToken()
    {
        var contentBytes = "10 10 40 40 re f"u8.ToArray();
        var bodies = new List<byte[]>
        {
            "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray(),
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>"u8.ToArray(),
            "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>"u8.ToArray(),
            BuildStreamObjectBody($"/Length {contentBytes.Length}", contentBytes),
        };

        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());
        for (var i = 0; i < bodies.Count; i++)
        {
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{i + 1} 0 obj\n"));
            buffer.AddRange(bodies[i]);
            buffer.AddRange("\nendobj\n"u8.ToArray());
        }

        // This decoy is physically positioned after the real "3 0 obj" header above, so it would
        // otherwise win under the scan's "later occurrence overrides an earlier one" semantics
        // were its "/3" name token wrongly treated as a standalone object-number token. It sits
        // outside any comment, string, or stream payload, reaching the raw "obj" scan directly.
        buffer.AddRange("/3 0 obj\n<< /Foo true >>\nendobj\n"u8.ToArray());

        buffer.AddRange("%%EOF\n"u8.ToArray());
        return [.. buffer];
    }

    /// <summary>
    ///     Proves that an object number embedded as a PDF name token's text (see
    ///     <see cref="BuildLinearScanFallbackWithObjectNumberAsNameToken"/>) is never mistaken
    ///     for a genuine, standalone object-number token, even though the decoy is physically
    ///     positioned later in the file than the real header for the same object number and so
    ///     would otherwise win under the scan's own "later occurrence overrides an earlier one"
    ///     semantics - corrupting that object's real, correct offset. The real object 3 (the
    ///     page) must still resolve and render correctly using its own genuine, earlier header.
    /// </summary>
    [Fact]
    public void PdfDocument_Open_LinearScanFallback_ObjectNumberAsNameToken_DoesNotCorruptOffset()
    {
        // Arrange
        var pdfBytes = BuildLinearScanFallbackWithObjectNumberAsNameToken();

        // Act
        using var stream = new MemoryStream(pdfBytes);
        using var document = PdfDocument.Open(stream);

        // Assert
        Assert.Equal(1, document.PageCount);
        using var surface = document.Render(0, 100, 100, Transparent);
        Assert.Equal(Black, surface[30, 70]);
        Assert.Equal(default, surface[5, 5]);
    }

    /// <summary>
    ///     Builds an in-memory, single-page PDF with no cross-reference table or
    ///     <c>startxref</c> at all (forcing linear-scan fallback): the real object 3 (the Page)
    ///     is defined with a genuine, early <c>3 0 obj</c> header, while later, unstructured raw
    ///     bytes form a dictionary opener <c>&lt;&lt;</c> immediately followed by a literal string
    ///     <c>(dummy&gt;3 0 obj&lt;&lt; /Foo true &gt;&gt;\nendobj\ntail)</c> whose content itself
    ///     contains a byte-perfect, properly-bounded <c>3 0 obj</c> header. A lexically correct
    ///     scanner must recognize the literal string's own opening <c>(</c> and treat its entire
    ///     balanced content - including the embedded "3 0 obj" text - as unreachable string data,
    ///     never as object syntax.
    /// </summary>
    private static byte[] BuildLinearScanFallbackWithSecondAngleBracketAsHexStringStart()
    {
        var contentBytes = "10 10 40 40 re f"u8.ToArray();
        var bodies = new List<byte[]>
        {
            "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray(),
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>"u8.ToArray(),
            "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>"u8.ToArray(),
            BuildStreamObjectBody($"/Length {contentBytes.Length}", contentBytes),
        };

        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());
        for (var i = 0; i < bodies.Count; i++)
        {
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{i + 1} 0 obj\n"));
            buffer.AddRange(bodies[i]);
            buffer.AddRange("\nendobj\n"u8.ToArray());
        }

        // If the dictionary opener's second '<' is wrongly treated as the start of a hex string,
        // that premature (and incorrect) hex-string scan stops at the literal '>' right after
        // "dummy" - well before the real literal string's own '(' is ever examined - leaving the
        // embedded "3 0 obj" reachable as if it were ordinary syntax and overwriting the real
        // object 3's offset recorded above.
        buffer.AddRange("<<(dummy>3 0 obj<< /Foo true >>\nendobj\ntail)>>\n"u8.ToArray());

        buffer.AddRange("%%EOF\n"u8.ToArray());
        return [.. buffer];
    }

    /// <summary>
    ///     Proves that the second <c>&lt;</c> of a dictionary's <c>&lt;&lt;</c> opener is never
    ///     mistaken for the start of a hex string (see
    ///     <see cref="BuildLinearScanFallbackWithSecondAngleBracketAsHexStringStart"/>), which
    ///     would otherwise let a literal string's own embedded <c>&gt;</c> byte terminate a bogus
    ///     hex-string scan early, exposing an object header lexically nested inside that string's
    ///     content to the raw object scan and corrupting the real object's offset.
    /// </summary>
    [Fact]
    public void PdfDocument_Open_LinearScanFallback_SecondAngleBracketAsHexStringStart_DoesNotCorruptOffset()
    {
        // Arrange
        var pdfBytes = BuildLinearScanFallbackWithSecondAngleBracketAsHexStringStart();

        // Act
        using var stream = new MemoryStream(pdfBytes);
        using var document = PdfDocument.Open(stream);

        // Assert
        Assert.Equal(1, document.PageCount);
        using var surface = document.Render(0, 100, 100, Transparent);
        Assert.Equal(Black, surface[30, 70]);
        Assert.Equal(default, surface[5, 5]);
    }

    /// <summary>
    ///     Builds an in-memory, single-page PDF with no cross-reference table or
    ///     <c>startxref</c> at all (forcing linear-scan fallback): the real object 3 (the Page)
    ///     is defined with a genuine, early <c>3 0 obj</c> header, while later, unstructured raw
    ///     bytes consist of a very long run of unmatched, unescaped <c>(</c> bytes with no
    ///     closing <c>)</c> anywhere before the end of the buffer.
    /// </summary>
    private static byte[] BuildLinearScanFallbackWithLongUnterminatedLiteralStringRun()
    {
        var contentBytes = "10 10 40 40 re f"u8.ToArray();
        var bodies = new List<byte[]>
        {
            "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray(),
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>"u8.ToArray(),
            "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>"u8.ToArray(),
            BuildStreamObjectBody($"/Length {contentBytes.Length}", contentBytes),
        };

        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());
        for (var i = 0; i < bodies.Count; i++)
        {
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{i + 1} 0 obj\n"));
            buffer.AddRange(bodies[i]);
            buffer.AddRange("\nendobj\n"u8.ToArray());
        }

        // Without a bound on repeated failed literal-string scans, each of these 200,000 bytes
        // would independently trigger its own scan of the remaining buffer looking for a '('
        // close that never comes, making this fallback scanner quadratic in the run's length.
        buffer.AddRange(new byte[200_000]);
        for (var i = buffer.Count - 200_000; i < buffer.Count; i++)
        {
            buffer[i] = (byte)'(';
        }

        buffer.AddRange("\n%%EOF\n"u8.ToArray());
        return [.. buffer];
    }

    /// <summary>
    ///     Proves that a long run of unmatched, never-closing literal-string <c>(</c> bytes (see
    ///     <see cref="BuildLinearScanFallbackWithLongUnterminatedLiteralStringRun"/>) does not stop
    ///     PdfKit's repair of a document with no cross-reference data: the real object 3 (the page)
    ///     still resolves and renders correctly.
    /// </summary>
    [Fact]
    public void PdfDocument_Open_LinearScanFallback_LongUnterminatedLiteralStringRun_OpensAndRenders()
    {
        // Arrange
        var pdfBytes = BuildLinearScanFallbackWithLongUnterminatedLiteralStringRun();

        // Act
        using var stream = new MemoryStream(pdfBytes);
        using var document = PdfDocument.Open(stream);

        // Assert
        Assert.Equal(1, document.PageCount);
        using var surface = document.Render(0, 100, 100, Transparent);
        Assert.Equal(Black, surface[30, 70]);
        Assert.Equal(default, surface[5, 5]);
    }

    /// <summary>
    ///     Builds an in-memory, single-page PDF with no cross-reference table or
    ///     <c>startxref</c> at all (forcing linear-scan fallback): a run of unmatched,
    ///     never-closing literal-string <c>(</c> bytes with no closing <c>)</c> anywhere in the
    ///     remainder of the buffer - unrelated binary noise, not an attempted decoy - appears
    ///     <em>before</em> the real object 3 (the Page) header rather than after it, so the real
    ///     header is only reachable by a scan that keeps looking for genuine markers once a
    ///     string-opening attempt has failed, instead of abandoning the rest of the buffer
    ///     entirely.
    /// </summary>
    private static byte[] BuildLinearScanFallbackWithUnrelatedUnterminatedLiteralStringBeforeObjectHeader()
    {
        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());

        // Unrelated binary noise containing an unmatched '(' with no ')' anywhere in the rest of
        // the buffer (including inside the real headers that follow) - this is exactly the kind
        // of incidental corruption/noise this fallback scanner must still recover past, not a
        // crafted decoy of its own.
        buffer.AddRange(new byte[500]);
        for (var i = buffer.Count - 500; i < buffer.Count; i++)
        {
            buffer[i] = (byte)'(';
        }

        buffer.AddRange("\n"u8.ToArray());

        var contentBytes = "10 10 40 40 re f"u8.ToArray();
        var bodies = new List<byte[]>
        {
            "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray(),
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>"u8.ToArray(),
            "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>"u8.ToArray(),
            BuildStreamObjectBody($"/Length {contentBytes.Length}", contentBytes),
        };

        for (var i = 0; i < bodies.Count; i++)
        {
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{i + 1} 0 obj\n"));
            buffer.AddRange(bodies[i]);
            buffer.AddRange("\nendobj\n"u8.ToArray());
        }

        buffer.AddRange("%%EOF\n"u8.ToArray());
        return [.. buffer];
    }

    /// <summary>
    ///     Proves that an unmatched, never-closing literal-string run that is unrelated binary
    ///     noise rather than a crafted decoy (see
    ///     <see cref="BuildLinearScanFallbackWithUnrelatedUnterminatedLiteralStringBeforeObjectHeader"/>)
    ///     does not prevent the repair from recovering every genuine object header that
    ///     follows it: once a string-opening attempt fails to find its close, the scanner must
    ///     keep searching the remainder of the buffer for real markers (see
    ///     <see cref="PdfDocument_Open_LinearScanFallback_LongUnterminatedLiteralStringRun_OpensAndRenders"/>),
    ///     to at most one further failed string-opening attempt), rather than abandoning recovery
    ///     of the rest of an otherwise perfectly valid document. Real-world corrupted or recovered
    ///     PDFs routinely contain unrelated binary noise with stray unmatched delimiters well
    ///     before any genuine object header.
    /// </summary>
    [Fact]
    public void PdfDocument_Open_LinearScanFallback_UnrelatedUnterminatedLiteralStringBeforeObjectHeader_StillResolvesDocument()
    {
        // Arrange
        var pdfBytes = BuildLinearScanFallbackWithUnrelatedUnterminatedLiteralStringBeforeObjectHeader();

        // Act
        using var stream = new MemoryStream(pdfBytes);
        using var document = PdfDocument.Open(stream);

        // Assert
        Assert.Equal(1, document.PageCount);
        using var surface = document.Render(0, 100, 100, Transparent);
        Assert.Equal(Black, surface[30, 70]);
        Assert.Equal(default, surface[5, 5]);
    }

    /// <summary>
    ///     Builds an in-memory, single-page, classic-xref PDF (via <see cref="BuildSinglePagePdf"/>)
    ///     with genuine, correctly-bounded <c>xref</c>/<c>trailer</c>/<c>startxref</c> syntax,
    ///     followed by a second, structurally complete and independently valid classic
    ///     cross-reference section (objects 5-8, a differently-shaped single page) whose own
    ///     <c>startxref</c>-like marker is spelled <c>xstartxref</c> - a byte-perfect
    ///     <c>startxref</c> sequence whose preceding byte <c>x</c> makes it only the suffix of the
    ///     larger regular-byte token <c>xstartxref</c>, not a standalone keyword token of its own.
    ///     Because the decoy section is itself fully valid (not merely a bogus offset), a search
    ///     that wrongly selects it does not throw - it silently resolves the wrong document
    ///     revision instead, so this is not masked by the linear-scan fallback that normally
    ///     recovers from a thrown exception.
    /// </summary>
    private static byte[] BuildClassicXrefPdfWithStartxrefAsTokenSuffix()
    {
        var buffer = BuildSinglePagePdf(100, 100, "10 10 40 40 re f").ToList();

        // A second, independently valid document revision (objects 5-8) with deliberately
        // different content (a small square far from the real document's black square), used
        // purely as a decoy target: if the corrupted search wrongly selects its "xstartxref", the
        // active trailer silently becomes this revision's instead of throwing.
        var contentB = "60 60 10 10 re f"u8.ToArray();
        var bodiesB = new List<byte[]>
        {
            "<< /Type /Catalog /Pages 6 0 R >>"u8.ToArray(),
            "<< /Type /Pages /Kids [7 0 R] /Count 1 /MediaBox [0 0 100 100] >>"u8.ToArray(),
            "<< /Type /Page /Parent 6 0 R /Contents 8 0 R >>"u8.ToArray(),
            BuildStreamObjectBody($"/Length {contentB.Length}", contentB),
        };

        var offsetsB = new List<int>();
        for (var i = 0; i < bodiesB.Count; i++)
        {
            offsetsB.Add(buffer.Count);
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{i + 5} 0 obj\n"));
            buffer.AddRange(bodiesB[i]);
            buffer.AddRange("\nendobj\n"u8.ToArray());
        }

        var xrefOffsetB = buffer.Count;
        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"xref\n5 {bodiesB.Count}\n"));
        foreach (var offset in offsetsB)
        {
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{offset:D10} 00000 n \n"));
        }

        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes("trailer\n<< /Size 9 /Root 5 0 R >>\n"));

        // This decoy is physically positioned after the real "startxref" marker above, so it
        // would otherwise be selected by a raw last-byte-match search were its "startxref" text
        // wrongly treated as a standalone keyword token - redirecting cross-reference parsing to
        // this structurally valid, but different, decoy revision.
        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"xstartxref\n{xrefOffsetB}\n%%EOF\n"));
        return [.. buffer];
    }

    /// <summary>
    ///     Proves that a <c>startxref</c> keyword embedded as only the suffix of a larger
    ///     regular-byte token (see
    ///     <see cref="BuildClassicXrefPdfWithStartxrefAsTokenSuffix"/>) is never mistaken for a
    ///     genuine, standalone <c>startxref</c> marker, even though the decoy is physically
    ///     positioned later in the file than the real marker, points at an independently valid
    ///     cross-reference section, and so would otherwise be selected by a raw last-byte-match
    ///     search and silently resolve to the wrong document revision instead of the genuine one.
    /// </summary>
    [Fact]
    public void PdfDocument_Open_ClassicXref_StartxrefAsTokenSuffix_DoesNotRedirectToBogusOffset()
    {
        // Arrange
        var pdfBytes = BuildClassicXrefPdfWithStartxrefAsTokenSuffix();

        // Act
        using var stream = new MemoryStream(pdfBytes);
        using var document = PdfDocument.Open(stream);

        // Assert
        Assert.Equal(1, document.PageCount);
        using var surface = document.Render(0, 100, 100, Transparent);
        Assert.Equal(Black, surface[30, 70]);
        Assert.Equal(default, surface[5, 5]);
    }

    /// <summary>
    ///     Builds an in-memory, single-page, classic-xref PDF (via <see cref="BuildSinglePagePdf"/>)
    ///     with genuine, correctly-bounded <c>xref</c>/<c>trailer</c>/<c>startxref</c> syntax,
    ///     followed by a second, structurally complete and independently valid classic
    ///     cross-reference section (objects 5-8, a differently-shaped single page) preceded by a
    ///     decoy PDF name token <c>/startxref</c> - a byte-perfect <c>startxref</c> sequence whose
    ///     preceding byte <c>/</c> makes it only a name token's text, not a standalone keyword
    ///     token of its own. Because the decoy section is itself fully valid (not merely a bogus
    ///     offset), a search that wrongly selects it does not throw - it silently resolves the
    ///     wrong document revision instead, so this is not masked by the linear-scan fallback that
    ///     normally recovers from a thrown exception.
    /// </summary>
    private static byte[] BuildClassicXrefPdfWithStartxrefAsNameToken()
    {
        var buffer = BuildSinglePagePdf(100, 100, "10 10 40 40 re f").ToList();

        // A second, independently valid document revision (objects 5-8) with deliberately
        // different content (a small square far from the real document's black square), used
        // purely as a decoy target: if the corrupted search wrongly selects its "/startxref", the
        // active trailer silently becomes this revision's instead of throwing.
        var contentB = "60 60 10 10 re f"u8.ToArray();
        var bodiesB = new List<byte[]>
        {
            "<< /Type /Catalog /Pages 6 0 R >>"u8.ToArray(),
            "<< /Type /Pages /Kids [7 0 R] /Count 1 /MediaBox [0 0 100 100] >>"u8.ToArray(),
            "<< /Type /Page /Parent 6 0 R /Contents 8 0 R >>"u8.ToArray(),
            BuildStreamObjectBody($"/Length {contentB.Length}", contentB),
        };

        var offsetsB = new List<int>();
        for (var i = 0; i < bodiesB.Count; i++)
        {
            offsetsB.Add(buffer.Count);
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{i + 5} 0 obj\n"));
            buffer.AddRange(bodiesB[i]);
            buffer.AddRange("\nendobj\n"u8.ToArray());
        }

        var xrefOffsetB = buffer.Count;
        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"xref\n5 {bodiesB.Count}\n"));
        foreach (var offset in offsetsB)
        {
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{offset:D10} 00000 n \n"));
        }

        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes("trailer\n<< /Size 9 /Root 5 0 R >>\n"));

        // This decoy is physically positioned after the real "startxref" marker above, so it
        // would otherwise be selected by a raw last-byte-match search were its "startxref" text
        // (the trailing part of the "/startxref" name token) wrongly treated as a standalone
        // keyword token - redirecting cross-reference parsing to this structurally valid, but
        // different, decoy revision.
        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"/startxref\n{xrefOffsetB}\n%%EOF\n"));
        return [.. buffer];
    }

    /// <summary>
    ///     Proves that a <c>startxref</c> keyword embedded as only the text of a PDF name token
    ///     (see <see cref="BuildClassicXrefPdfWithStartxrefAsNameToken"/>) is never mistaken for a
    ///     genuine, standalone <c>startxref</c> marker, even though the decoy is physically
    ///     positioned later in the file than the real marker, points at an independently valid
    ///     cross-reference section, and so would otherwise be selected by a raw last-byte-match
    ///     search and silently resolve to the wrong document revision instead of the genuine one.
    /// </summary>
    [Fact]
    public void PdfDocument_Open_ClassicXref_StartxrefAsNameToken_DoesNotRedirectToBogusOffset()
    {
        // Arrange
        var pdfBytes = BuildClassicXrefPdfWithStartxrefAsNameToken();

        // Act
        using var stream = new MemoryStream(pdfBytes);
        using var document = PdfDocument.Open(stream);

        // Assert
        Assert.Equal(1, document.PageCount);
        using var surface = document.Render(0, 100, 100, Transparent);
        Assert.Equal(Black, surface[30, 70]);
        Assert.Equal(default, surface[5, 5]);
    }

    /// <summary>
    ///     Builds an in-memory, single-page PDF with no cross-reference table or
    ///     <c>startxref</c> at all (forcing linear-scan fallback): object 4 is an unreferenced,
    ///     irrelevant stream whose <c>/Length</c> is an indirect reference (object 6), so the
    ///     declared-length boundary check cannot be used, forcing <c>FindStructurallyValidEndstream</c>
    ///     to be exercised. Its payload contains a false, line-start <c>3 0 obj</c> header
    ///     (overwriting the real, earlier object 3 if the payload is left unprotected) followed by
    ///     the genuine <c>endstream</c> keyword, itself separated from the following, genuine
    ///     <c>endobj</c> keyword by ordinary whitespace and a PDF comment - a layout the PDF
    ///     grammar permits (any amount of whitespace, and comments, may separate tokens) but which
    ///     a CRLF-only separator check would reject, wrongly treating this genuine endstream match
    ///     as coincidental payload noise and leaving the whole payload - including the false
    ///     <c>3 0 obj</c> decoy - unprotected and open to being scanned again.
    /// </summary>
    private static byte[] BuildLinearScanFallbackWithCommentBeforeEndobj()
    {
        var bodies = new List<byte[]>
        {
            "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray(),
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>"u8.ToArray(),
            "<< /Type /Page /Parent 2 0 R /Contents 5 0 R >>"u8.ToArray(),
        };

        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());
        for (var i = 0; i < bodies.Count; i++)
        {
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{i + 1} 0 obj\n"));
            buffer.AddRange(bodies[i]);
            buffer.AddRange("\nendobj\n"u8.ToArray());
        }

        var payloadBody = "XXXX\n3 0 obj\n<< /Bogus (decoy) >>\nendobj\nYYYY"u8.ToArray();
        buffer.AddRange("4 0 obj\n<< /Length 6 0 R >>\nstream\n"u8.ToArray());
        buffer.AddRange(payloadBody);
        buffer.AddRange("\nendstream  % trailing comment\nendobj\n"u8.ToArray());

        var contentBytes = "10 10 40 40 re f"u8.ToArray();
        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes("5 0 obj\n"));
        buffer.AddRange(BuildStreamObjectBody($"/Length {contentBytes.Length}", contentBytes));
        buffer.AddRange("\nendobj\n"u8.ToArray());

        // Object 6: the /Length value object 4's stream dictionary points to. Its own value is
        // irrelevant to this test - it is never trusted as a declared length boundary merely by
        // being referenced indirectly.
        buffer.AddRange("6 0 obj\n9999\nendobj\n"u8.ToArray());

        buffer.AddRange("%%EOF\n"u8.ToArray());
        return [.. buffer];
    }

    /// <summary>
    ///     Proves that whitespace and a PDF comment between a genuine <c>endstream</c> keyword and
    ///     the <c>endobj</c> keyword that follows it (see
    ///     <see cref="BuildLinearScanFallbackWithCommentBeforeEndobj"/>) do not cause that
    ///     genuine match to be wrongly rejected as coincidental payload noise. Rejecting it would
    ///     leave the stream's payload unprotected, exposing a false, line-start <c>3 0 obj</c>
    ///     header embedded within it to be scanned again as if it were real document syntax -
    ///     overwriting the real, earlier object 3's correct offset with the decoy's. The real
    ///     object 3 (the page) must still resolve and render correctly using its own genuine,
    ///     earlier header.
    /// </summary>
    [Fact]
    public void PdfDocument_Open_LinearScanFallback_CommentBeforeEndobj_DoesNotCorruptOffsets()
    {
        // Arrange
        var pdfBytes = BuildLinearScanFallbackWithCommentBeforeEndobj();

        // Act
        using var stream = new MemoryStream(pdfBytes);
        using var document = PdfDocument.Open(stream);

        // Assert
        Assert.Equal(1, document.PageCount);
        using var surface = document.Render(0, 100, 100, Transparent);
        Assert.Equal(Black, surface[30, 70]);
        Assert.Equal(default, surface[5, 5]);
    }

    /// <summary>
    ///     Builds an in-memory, single-page PDF with no cross-reference table or
    ///     <c>startxref</c> at all (forcing linear-scan fallback), whose object 3 (the page)
    ///     header places a PDF comment between its generation number and the <c>obj</c> keyword -
    ///     <c>3 0 % comment\nobj</c> - valid per the PDF grammar (a comment is whitespace-equivalent
    ///     token separation) but previously unrecognized by a backward object-header scan that
    ///     only walked raw whitespace bytes, making this genuine object appear entirely missing
    ///     during fallback recovery.
    /// </summary>
    private static byte[] BuildLinearScanFallbackWithCommentInObjectHeader()
    {
        var contentBytes = "10 10 40 40 re f"u8.ToArray();
        var bodies = new List<byte[]>
        {
            "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray(),
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>"u8.ToArray(),
            "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>"u8.ToArray(),
            BuildStreamObjectBody($"/Length {contentBytes.Length}", contentBytes),
        };

        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());
        buffer.AddRange("1 0 obj\n"u8.ToArray());
        buffer.AddRange(bodies[0]);
        buffer.AddRange("\nendobj\n"u8.ToArray());
        buffer.AddRange("2 0 obj\n"u8.ToArray());
        buffer.AddRange(bodies[1]);
        buffer.AddRange("\nendobj\n"u8.ToArray());

        // Object 3's header places a comment between the generation number and "obj".
        buffer.AddRange("3 0 % object header comment\nobj\n"u8.ToArray());
        buffer.AddRange(bodies[2]);
        buffer.AddRange("\nendobj\n"u8.ToArray());

        buffer.AddRange("4 0 obj\n"u8.ToArray());
        buffer.AddRange(bodies[3]);
        buffer.AddRange("\nendobj\n"u8.ToArray());

        buffer.AddRange("%%EOF\n"u8.ToArray());
        return [.. buffer];
    }

    /// <summary>
    ///     Proves that a PDF comment separating an object header's generation number from its
    ///     <c>obj</c> keyword (see <see cref="BuildLinearScanFallbackWithCommentInObjectHeader"/>)
    ///     does not make the backward object-header scan miss that object entirely. A real forward
    ///     parser treats the comment as insignificant whitespace and finds the header; fallback
    ///     recovery's backward scan must recognize the same header so the object resolves
    ///     correctly instead of appearing to be missing from the document.
    /// </summary>
    [Fact]
    public void PdfDocument_Open_LinearScanFallback_CommentInObjectHeader_ResolvesObject()
    {
        // Arrange
        var pdfBytes = BuildLinearScanFallbackWithCommentInObjectHeader();

        // Act
        using var stream = new MemoryStream(pdfBytes);
        using var document = PdfDocument.Open(stream);

        // Assert
        Assert.Equal(1, document.PageCount);
        using var surface = document.Render(0, 100, 100, Transparent);
        Assert.Equal(Black, surface[30, 70]);
        Assert.Equal(default, surface[5, 5]);
    }

    /// <summary>
    ///     Builds an in-memory, single-page PDF with no cross-reference table or
    ///     <c>startxref</c> at all (forcing linear-scan fallback): object 4 is an unreferenced
    ///     stream with a genuine, direct, correctly-declared <c>/Length</c> covering its whole
    ///     payload, but whose terminating <c>endstream</c> keyword is separated from the end of
    ///     that declared payload by ordinary whitespace and a PDF comment rather than a bare
    ///     end-of-line sequence - valid per the PDF grammar, but previously rejected by a
    ///     declared-length validator that only tolerated an optional CRLF. The payload itself
    ///     contains an early, coincidental <c>endstream</c> immediately followed by a genuine
    ///     <c>endobj</c> (so it passes the structural "followed by endobj" check on its own), and
    ///     then a false, line-start <c>3 0 obj</c> header - if the comment-separated, genuinely
    ///     declared length is wrongly distrusted, the raw fallback scan accepts this early,
    ///     coincidental match instead, ending the protected payload range too soon and exposing
    ///     the false header to corrupt the real, earlier object 3's offset.
    /// </summary>
    private static byte[] BuildLinearScanFallbackWithCommentBeforeDeclaredLengthEndstream()
    {
        var bodies = new List<byte[]>
        {
            "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray(),
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>"u8.ToArray(),
            "<< /Type /Page /Parent 2 0 R /Contents 5 0 R >>"u8.ToArray(),
        };

        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());
        for (var i = 0; i < bodies.Count; i++)
        {
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{i + 1} 0 obj\n"));
            buffer.AddRange(bodies[i]);
            buffer.AddRange("\nendobj\n"u8.ToArray());
        }

        // An early, coincidental "endstream" that IS immediately followed by "endobj" (so it
        // would be accepted by the raw fallback scan's own structural check on its own merits),
        // followed by a false, line-start "3 0 obj" header - both fully inside the declared
        // /Length below, and so never reachable by the raw scan at all when the declared length
        // is correctly trusted.
        var payloadBody = "AAAA\nendstream\nendobj\nBBBB\n3 0 obj\n<< /Bogus (decoy) >>\nendobj\nCCCC"u8.ToArray();
        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"4 0 obj\n<< /Length {payloadBody.Length} >>\nstream\n"));
        buffer.AddRange(payloadBody);
        buffer.AddRange("  % trailing comment\nendstream\nendobj\n"u8.ToArray());

        var contentBytes = "10 10 40 40 re f"u8.ToArray();
        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes("5 0 obj\n"));
        buffer.AddRange(BuildStreamObjectBody($"/Length {contentBytes.Length}", contentBytes));
        buffer.AddRange("\nendobj\n"u8.ToArray());

        buffer.AddRange("%%EOF\n"u8.ToArray());
        return [.. buffer];
    }

    /// <summary>
    ///     Proves that whitespace and a PDF comment between the end of a stream's correctly
    ///     declared <c>/Length</c> payload and its terminating <c>endstream</c> keyword (see
    ///     <see cref="BuildLinearScanFallbackWithCommentBeforeDeclaredLengthEndstream"/>) do not
    ///     cause that genuinely correct declared length to be distrusted. Distrusting it would
    ///     fall through to the much weaker raw fallback scan, which accepts an early, coincidental
    ///     <c>endstream</c>/<c>endobj</c> pair embedded within the payload itself - ending the
    ///     protected payload range too soon and exposing a false, line-start <c>3 0 obj</c> header
    ///     within it to corrupt the real, earlier object 3's correct offset. The real object 3
    ///     (the page) must still resolve and render correctly using its own genuine, earlier
    ///     header.
    /// </summary>
    [Fact]
    public void PdfDocument_Open_LinearScanFallback_CommentBeforeDeclaredLengthEndstream_DoesNotCorruptOffsets()
    {
        // Arrange
        var pdfBytes = BuildLinearScanFallbackWithCommentBeforeDeclaredLengthEndstream();

        // Act
        using var stream = new MemoryStream(pdfBytes);
        using var document = PdfDocument.Open(stream);

        // Assert
        Assert.Equal(1, document.PageCount);
        using var surface = document.Render(0, 100, 100, Transparent);
        Assert.Equal(Black, surface[30, 70]);
        Assert.Equal(default, surface[5, 5]);
    }

    /// <summary>
    ///     Builds an in-memory, single-page PDF with no cross-reference table or
    ///     <c>startxref</c> at all (forcing linear-scan fallback): object 4 is an unreferenced
    ///     stream with an indirect, unresolvable <c>/Length</c> (forcing the raw
    ///     <c>FindStructurallyValidEndstream</c> fallback search), whose payload begins with an
    ///     early, coincidental <c>endstream</c> keyword immediately followed by a PDF comment that
    ///     deliberately does not reach its own end-of-line terminator within
    ///     <c>SkipMarkerWhitespaceAndCommentsForward</c>'s bounded scan window, with the literal
    ///     text <c>endobj</c> positioned exactly at that window's cutoff. Followed by that is a
    ///     false, line-start <c>3 0 obj</c> header, and then the stream's genuine, final
    ///     <c>endstream</c>/<c>endobj</c> pair. A separator scan that mistook the bounded cutoff
    ///     for a genuine comment terminator would read the <c>endobj</c> text sitting there - which
    ///     is, per the PDF comment grammar, still ambiguous (possibly still part of the
    ///     unterminated comment) - as confirmation that the early, coincidental <c>endstream</c> is
    ///     structurally valid, ending the protected payload range far too soon.
    /// </summary>
    private static byte[] BuildLinearScanFallbackWithUnterminatedCommentAtForwardScanBound()
    {
        var bodies = new List<byte[]>
        {
            "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray(),
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>"u8.ToArray(),
            "<< /Type /Page /Parent 2 0 R /Contents 5 0 R >>"u8.ToArray(),
        };

        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());
        for (var i = 0; i < bodies.Count; i++)
        {
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{i + 1} 0 obj\n"));
            buffer.AddRange(bodies[i]);
            buffer.AddRange("\nendobj\n"u8.ToArray());
        }

        // "endstream" immediately followed by a comment of exactly 256 bytes ('%' plus 255 'A'
        // bytes) with no end-of-line anywhere in it - the same length as
        // SkipMarkerWhitespaceAndCommentsForward's own bounded scan window - so that window's
        // cutoff lands exactly on the following "endobj" text, which (since the comment never
        // actually reached a real terminator) must not be mistaken for a genuine, standalone
        // keyword.
        var unterminatedComment = "%" + new string('A', 255);
        var payloadBody = "endstream" + unterminatedComment + "endobj" +
                           "\nBBBB\n3 0 obj\n<< /Bogus (decoy) >>\nendobj\nCCCC";
        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"4 0 obj\n<< /Length 6 0 R >>\nstream\n"));
        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes(payloadBody));
        buffer.AddRange("\nendstream\nendobj\n"u8.ToArray());

        var contentBytes = "10 10 40 40 re f"u8.ToArray();
        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes("5 0 obj\n"));
        buffer.AddRange(BuildStreamObjectBody($"/Length {contentBytes.Length}", contentBytes));
        buffer.AddRange("\nendobj\n"u8.ToArray());

        // Object 6: the /Length value object 4's stream dictionary points to. Its own value is
        // irrelevant to this test - it is never trusted as a declared length boundary merely by
        // being referenced indirectly.
        buffer.AddRange("6 0 obj\n9999\nendobj\n"u8.ToArray());

        buffer.AddRange("%%EOF\n"u8.ToArray());
        return [.. buffer];
    }

    /// <summary>
    ///     Proves that when the bounded forward whitespace-and-comment scan runs out before an
    ///     in-progress comment reaches its own end-of-line terminator (see
    ///     <see cref="BuildLinearScanFallbackWithUnterminatedCommentAtForwardScanBound"/>), the
    ///     bytes sitting exactly at that bound are never mistaken for a genuine keyword even when
    ///     they spell one exactly - because, per the PDF comment grammar, they may in fact still be
    ///     part of the comment's own (longer than the bound) body. Accepting them regardless would
    ///     let an early, coincidental <c>endstream</c> be mistaken for the stream's real terminator,
    ///     ending the protected payload range too soon and exposing a false, line-start
    ///     <c>3 0 obj</c> header to corrupt the real, earlier object 3's correct offset. The real
    ///     object 3 (the page) must still resolve and render correctly using its own genuine,
    ///     earlier header.
    /// </summary>
    [Fact]
    public void PdfDocument_Open_LinearScanFallback_UnterminatedCommentAtForwardScanBound_DoesNotCorruptOffsets()
    {
        // Arrange
        var pdfBytes = BuildLinearScanFallbackWithUnterminatedCommentAtForwardScanBound();

        // Act
        using var stream = new MemoryStream(pdfBytes);
        using var document = PdfDocument.Open(stream);

        // Assert
        Assert.Equal(1, document.PageCount);
        using var surface = document.Render(0, 100, 100, Transparent);
        Assert.Equal(Black, surface[30, 70]);
        Assert.Equal(default, surface[5, 5]);
    }

    /// <summary>
    ///     Returns the character offset, within <paramref name="text"/> (the ASCII text of a PDF
    ///     built by <see cref="BuildSinglePagePdf"/>), of the fixed-width 10-digit offset field
    ///     belonging to the single classic cross-reference subsection's entry for
    ///     <paramref name="objectNumber"/> - used by tests that corrupt one entry's declared
    ///     offset in place without disturbing the table's fixed-width line layout.
    /// </summary>
    private static int FindClassicXrefEntryOffsetStart(string text, int objectNumber)
    {
        var xrefKeywordIndex = text.IndexOf("xref\n", StringComparison.Ordinal);
        var entryStart = text.IndexOf('\n', xrefKeywordIndex + "xref\n".Length) + 1;
        for (var i = 0; i < objectNumber; i++)
        {
            entryStart = text.IndexOf('\n', entryStart) + 1;
        }

        return entryStart;
    }

    /// <summary>
    ///     Builds an in-memory, single-page, classic-xref PDF (via <see cref="BuildSinglePagePdf"/>)
    ///     whose object 3 (the page) entry is rewritten to declare its own genuine offset plus
    ///     2^32 (still within the ten fixed-width digits the classic cross-reference format
    ///     allows, and so a value a conforming reader must reject as out of bounds) - chosen
    ///     specifically because narrowing it to <see langword="int"/> via an unchecked,
    ///     wraparound cast recovers the exact original, genuinely valid offset. A naive
    ///     implementation that narrows to <see langword="int"/> before validating bounds would
    ///     therefore accept this out-of-range offset and parse object 3 completely normally,
    ///     silently masking the very validation bypass this test exists to catch; validating the
    ///     original 64-bit value first instead rejects it outright.
    /// </summary>
    private static byte[] BuildClassicXrefPdfWithEntryOffsetBeyondInt32Range()
    {
        var pdfBytes = BuildSinglePagePdf(100, 100, "10 10 40 40 re f");
        var text = System.Text.Encoding.ASCII.GetString(pdfBytes);
        var entryStart = FindClassicXrefEntryOffsetStart(text, 3);
        var realOffset = long.Parse(text.AsSpan(entryStart, 10), System.Globalization.CultureInfo.InvariantCulture);
        var wrapped = (realOffset + (1L << 32)).ToString("D10", System.Globalization.CultureInfo.InvariantCulture);
        var corrupted = text[..entryStart] + wrapped + text[(entryStart + 10)..];
        return System.Text.Encoding.ASCII.GetBytes(corrupted);
    }

    /// <summary>
    ///     Proves that a classic cross-reference entry declaring an offset beyond
    ///     <see cref="int.MaxValue"/> (see
    ///     <see cref="BuildClassicXrefPdfWithEntryOffsetBeyondInt32Range"/>) is repaired by PdfKit: the
    ///     document opens and its page is found, instead of the offset being narrowed to
    ///     <see langword="int"/> and wrapping around to some unrelated, in-bounds offset.
    /// </summary>
    [Fact]
    public void PdfDocument_Open_ClassicXref_EntryOffsetBeyondInt32Range_IsRepaired()
    {
        // Arrange
        var pdfBytes = BuildClassicXrefPdfWithEntryOffsetBeyondInt32Range();

        // Act
        using var stream = new MemoryStream(pdfBytes);
        using var document = PdfDocument.Open(stream);

        // Assert
        Assert.Equal(1, document.PageCount);
    }

    /// <summary>
    ///     Builds an in-memory, single-page, classic-xref PDF (via <see cref="BuildSinglePagePdf"/>)
    ///     with genuine, correctly-bounded <c>xref</c>/<c>trailer</c>/<c>startxref</c> syntax,
    ///     followed by two independently valid, orphaned objects appended after the real
    ///     document's own <c>%%EOF</c> - object 5 a complete <c>/Type /Page</c> dictionary (with
    ///     its own distinct <c>/Contents</c> stream, object 6, drawing a different shape) never
    ///     reachable through any genuine <c>xref</c>/<c>trailer</c> path. Object 3's (the real
    ///     page's) cross-reference entry is then rewritten to declare object 5's genuine offset
    ///     instead of its own. Because object 5 is itself shape-compatible with a legitimate leaf
    ///     page (not a different <c>/Type</c> or a non-dictionary stream, whose mismatch would be
    ///     caught - for an unrelated reason - by the page-tree's own <c>/Type</c> validation), a
    ///     missing object-number cross-check would let this resolve completely successfully with
    ///     object 5's content, silently rendering the wrong page instead of throwing.
    /// </summary>
    private static byte[] BuildClassicXrefPdfWithEntryPointingAtWrongObjectHeader()
    {
        var buffer = BuildSinglePagePdf(100, 100, "10 10 40 40 re f").ToList();

        var decoyContent = "60 60 10 10 re f"u8.ToArray();
        var object5Offset = buffer.Count;
        buffer.AddRange("5 0 obj\n<< /Type /Page /Parent 2 0 R /Contents 6 0 R >>\nendobj\n"u8.ToArray());
        buffer.AddRange("6 0 obj\n"u8.ToArray());
        buffer.AddRange(BuildStreamObjectBody(string.Empty, decoyContent));
        buffer.AddRange("\nendobj\n"u8.ToArray());

        var text = System.Text.Encoding.ASCII.GetString([.. buffer]);
        var object3EntryStart = FindClassicXrefEntryOffsetStart(text, 3);
        var corrupted = text[..object3EntryStart] +
            object5Offset.ToString("D10", System.Globalization.CultureInfo.InvariantCulture) +
            text[(object3EntryStart + 10)..];
        return System.Text.Encoding.ASCII.GetBytes(corrupted);
    }

    /// <summary>
    ///     Proves that a classic cross-reference entry whose declared offset leads to a
    ///     different, genuine (and shape-compatible) object's header (see
    ///     <see cref="BuildClassicXrefPdfWithEntryPointingAtWrongObjectHeader"/>) is repaired by PdfKit:
    ///     the document opens and its page is found, instead of the wrong object's content being
    ///     silently accepted and relabeled with the requested object number.
    /// </summary>
    [Fact]
    public void PdfDocument_Open_ClassicXref_EntryPointingAtWrongObjectHeader_IsRepaired()
    {
        // Arrange
        var pdfBytes = BuildClassicXrefPdfWithEntryPointingAtWrongObjectHeader();

        // Act
        using var stream = new MemoryStream(pdfBytes);
        using var document = PdfDocument.Open(stream);

        // Assert
        Assert.Equal(1, document.PageCount);
    }

    /// <summary>
    ///     Builds an in-memory, single-page, classic-xref PDF whose object 3 (the Page) header is
    ///     deliberately written as <c>3.5 0 obj</c> rather than <c>3 0 obj</c> - a malformed,
    ///     non-integer declared object number - even though the classic <c>xref</c> table's own
    ///     entry for object 3 correctly points at this exact offset. Narrowing "3.5" to an
    ///     <see cref="int"/> via a bare cast before comparing it against the expected object
    ///     number (3) would truncate it to 3 and coincidentally match, silently accepting a
    ///     header the PDF grammar does not actually permit; comparing the un-narrowed value
    ///     instead correctly rejects the mismatch.
    /// </summary>
    private static byte[] BuildClassicXrefPdfWithNonIntegerObjectNumberHeader()
    {
        var contentBytes = "10 10 40 40 re f"u8.ToArray();
        var bodies = new List<byte[]>
        {
            "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray(),
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>"u8.ToArray(),
            "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>"u8.ToArray(),
            BuildStreamObjectBody($"/Length {contentBytes.Length}", contentBytes),
        };
        var headerNumbers = new[] { "1", "2", "3.5", "4" };

        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());
        var offsets = new List<int>();
        for (var i = 0; i < bodies.Count; i++)
        {
            offsets.Add(buffer.Count);
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{headerNumbers[i]} 0 obj\n"));
            buffer.AddRange(bodies[i]);
            buffer.AddRange("\nendobj\n"u8.ToArray());
        }

        var xrefOffset = buffer.Count;
        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"xref\n0 {bodies.Count + 1}\n"));
        buffer.AddRange("0000000000 65535 f \n"u8.ToArray());
        foreach (var offset in offsets)
        {
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{offset:D10} 00000 n \n"));
        }

        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes(
            $"trailer\n<< /Size {bodies.Count + 1} /Root 1 0 R >>\nstartxref\n{xrefOffset}\n%%EOF\n"));
        return [.. buffer];
    }

    /// <summary>
    ///     Proves that a direct indirect-object header declaring a non-integer object number (for
    ///     example "3.5" where "3" is expected, see
    ///     <see cref="BuildClassicXrefPdfWithNonIntegerObjectNumberHeader"/>) throws
    ///     <see cref="InvalidDataException"/> rather than silently accepting it via truncation to
    ///     a coincidentally-matching integer.
    /// </summary>
    [Fact]
    public void PdfDocument_Open_ClassicXref_NonIntegerObjectNumberHeader_ThrowsInvalidDataException()
    {
        // Arrange
        var pdfBytes = BuildClassicXrefPdfWithNonIntegerObjectNumberHeader();

        // Act & Assert
        using var stream = new MemoryStream(pdfBytes);
        Assert.Throws<InvalidDataException>(() => PdfDocument.Open(stream));
    }

    #endregion

    #region Page tree

    /// <summary>
    ///     Builds a one-page document (no cross-reference table: the document is repaired when opened) whose
    ///     page dictionary carries <paramref name="pageEntries"/> and whose content is <paramref name="content"/>.
    /// </summary>
    private static byte[] BuildPdfWithPageEntries(string pageEntries, string content)
    {
        var bodies = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            $"<< /Type /Page /Parent 2 0 R /Contents 4 0 R {pageEntries} >>",
            $"<< /Length {content.Length} >>\nstream\n{content}\nendstream",
        };

        var text = new System.Text.StringBuilder("%PDF-1.7\n");
        for (var i = 0; i < bodies.Length; i++)
        {
            text.Append(i + 1).Append(" 0 obj\n").Append(bodies[i]).Append("\nendobj\n");
        }

        text.Append("trailer\n<< /Root 1 0 R /Size 5 >>\n%%EOF\n");
        return System.Text.Encoding.ASCII.GetBytes(text.ToString());
    }

    /// <summary>Proves that a page's size is that of its <c>/CropBox</c> (what viewers display), not its <c>/MediaBox</c>.</summary>
    [Fact]
    public void PdfDocument_PageTree_CropBox_DeterminesThePageSize()
    {
        // Arrange: a 200 x 200 media box cropped to 100 x 100
        var bytes = BuildPdfWithPageEntries("/MediaBox [0 0 200 200] /CropBox [50 50 150 150]", "BT ET");

        // Act
        using var document = PdfDocument.Open(new MemoryStream(bytes));

        // Assert
        Assert.Equal(new PdfPageInfo(100, 100, 0), document.GetPageInfo(0));
    }

    /// <summary>Proves that a <c>/CropBox</c> reaching beyond the <c>/MediaBox</c> is clipped to it.</summary>
    [Fact]
    public void PdfDocument_PageTree_CropBoxBeyondTheMediaBox_IsClippedToTheMediaBox()
    {
        // Arrange
        var bytes = BuildPdfWithPageEntries("/MediaBox [0 0 100 80] /CropBox [-50 -50 250 250]", "BT ET");

        // Act
        using var document = PdfDocument.Open(new MemoryStream(bytes));

        // Assert
        Assert.Equal(new PdfPageInfo(100, 80, 0), document.GetPageInfo(0));
    }

    /// <summary>Proves that the crop box and <c>/Rotate</c> combine: the crop box size is swapped for a rotation of 90 degrees.</summary>
    [Fact]
    public void PdfDocument_PageTree_CropBoxWithRotate_SwapsTheCropBoxSize()
    {
        // Arrange: a 100 x 50 crop box inside a 300 x 200 media box, rotated 90 degrees
        var bytes = BuildPdfWithPageEntries("/MediaBox [0 0 300 200] /CropBox [10 20 110 70] /Rotate 90", "BT ET");

        // Act
        using var document = PdfDocument.Open(new MemoryStream(bytes));

        // Assert
        Assert.Equal(new PdfPageInfo(50, 100, 90), document.GetPageInfo(0));
    }

    /// <summary>Proves that rendering shows the crop box region of the page: content is positioned relative to the crop box and content outside it is clipped.</summary>
    [Fact]
    public void PdfDocument_Render_CropBox_ShowsOnlyTheCropBoxRegion()
    {
        // Arrange: a 200 x 200 media box cropped to [50 50 150 150]; a red square at user [50 50 100 100] (the lower-left
        // quarter of the crop box) and a blue square entirely outside the crop box
        var bytes = BuildPdfWithPageEntries(
            "/MediaBox [0 0 200 200] /CropBox [50 50 150 150]",
            "1 0 0 rg 50 50 50 50 re f 0 0 1 rg 0 0 40 40 re f");
        using var document = PdfDocument.Open(new MemoryStream(bytes));

        // Act
        using var surface = document.Render(0, 100, 100, Transparent);

        // Assert: the red square is the lower-left quarter (device y grows downward), nothing else is painted
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[25, 75]);
        Assert.Equal(default, surface[75, 25]);
        Assert.Equal(default, surface[75, 75]);
    }

    /// <summary>Proves that a <c>/Rotate 90</c> page maps its geometry to the correct device pixel (not the mirrored one a rotation-sign error would give).</summary>
    [Fact]
    public void PdfDocument_Render_RotatedPage_MapsGeometryToCorrectPixelPosition()
    {
        // Arrange: a 200 x 100 media box rotated 90 degrees, with an asymmetric rectangle near its raw lower-left corner
        var bytes = BuildSinglePagePdf(200, 100, "10 10 30 20 re f", rotate: 90);
        using var document = PdfDocument.Open(new MemoryStream(bytes));

        // Act: the displayed size swaps to 100 x 200
        using var surface = document.Render(0, 100, 200, Transparent);

        // Assert: the rectangle lands inside px [10,30) x py [10,40); a 270-degree error would put it near (80, 175)
        Assert.Equal(Black, surface[20, 25]);
        Assert.Equal(default, surface[80, 175]);
    }

    /// <summary>Proves that the stream and path overloads of <c>Open</c> open the same document.</summary>
    [Fact]
    public void PdfDocument_Open_StreamAndPath_OpenTheSameDocument()
    {
        // Arrange
        var path = Fixture("multi-page-mixed-mediabox-rotate.pdf");
        using var stream = new MemoryStream(File.ReadAllBytes(path));

        // Act
        using var fromStream = PdfDocument.Open(stream);
        using var fromPath = PdfDocument.Open(path);

        // Assert
        Assert.Equal(fromPath.PageCount, fromStream.PageCount);
        for (var page = 0; page < fromPath.PageCount; page++)
        {
            Assert.Equal(fromPath.GetPageInfo(page), fromStream.GetPageInfo(page));
        }
    }

    /// <summary>Proves that <c>Open(Stream)</c> leaves a caller-supplied stream open, also after the document is disposed.</summary>
    [Fact]
    public void PdfDocument_Open_Stream_LeavesCallerStreamOpen()
    {
        // Arrange
        using var stream = new MemoryStream(File.ReadAllBytes(Fixture("classic-xref-single-page.pdf")));

        // Act
        var document = PdfDocument.Open(stream);
        var openAfterOpen = stream.CanRead;
        document.Dispose();

        // Assert
        Assert.True(openAfterOpen);
        Assert.True(stream.CanRead);
    }

    /// <summary>Proves that <c>/UserUnit</c> does not change the reported size: sizes stay in default user space units (1/72 inch).</summary>
    [Fact]
    public void PdfDocument_PageTree_UserUnit_DoesNotChangeThePageSize()
    {
        // Arrange
        var bytes = BuildPdfWithPageEntries("/MediaBox [0 0 100 100] /UserUnit 4", "BT ET");

        // Act
        using var document = PdfDocument.Open(new MemoryStream(bytes));

        // Assert
        Assert.Equal(new PdfPageInfo(100, 100, 0), document.GetPageInfo(0));
    }

    /// <summary>Proves that a document without any page fails closed with <see cref="InvalidDataException"/> (no usable pages) when it is opened.</summary>
    [Fact]
    public void PdfDocument_Open_DocumentWithoutPages_ThrowsInvalidDataException()
    {
        // Arrange: a well-formed document whose page tree has no kids
        const string text =
            "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n" +
            "2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\ntrailer\n<< /Root 1 0 R /Size 3 >>\n%%EOF\n";
        var bytes = System.Text.Encoding.ASCII.GetBytes(text);

        // Act & Assert
        Assert.Throws<InvalidDataException>(() => PdfDocument.Open(new MemoryStream(bytes)));
    }

    /// <summary>The bytes of a well-formed document whose page tree lists no page.</summary>
    private static byte[] ZeroPagePdf() => System.Text.Encoding.ASCII.GetBytes(
        "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n" +
        "2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\ntrailer\n<< /Root 1 0 R /Size 3 >>\n%%EOF\n");

    /// <summary>Proves that a document without pages is told apart by the stable code <c>pdf-no-pages</c> in the exception's data, from the stream (issue 254).</summary>
    [Fact]
    public void PdfDocument_Open_DocumentWithoutPagesFromStream_CarriesNoPagesCode()
    {
        // Arrange
        var bytes = ZeroPagePdf();

        // Act
        var exception = Assert.Throws<InvalidDataException>(() => PdfDocument.Open(new MemoryStream(bytes)));

        // Assert
        Assert.Equal("pdf-no-pages", exception.Data["Code"]);
        Assert.Equal("The document has no usable pages.", exception.Message);
    }

    /// <summary>Proves that the path overload reports a document without pages with the same stable code.</summary>
    [Fact]
    public void PdfDocument_Open_DocumentWithoutPagesFromPath_CarriesNoPagesCode()
    {
        // Arrange
        var path = Path.Join(Path.GetTempPath(), $"canvasnet-no-pages-{Guid.NewGuid():N}.pdf");
        File.WriteAllBytes(path, ZeroPagePdf());

        try
        {
            // Act
            var exception = Assert.Throws<InvalidDataException>(() => PdfDocument.Open(path));

            // Assert
            Assert.Equal("pdf-no-pages", exception.Data["Code"]);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Proves that the PdfKit-document overload reports a document without pages with the same stable code.</summary>
    [Fact]
    public void PdfDocument_Open_DocumentWithoutPagesFromPdfKitDocument_CarriesNoPagesCode()
    {
        // Arrange
        using var kit = DemaConsulting.PdfKit.PdfDocument.Open(ZeroPagePdf());
        Assert.DoesNotContain(kit.Issues, issue => issue.Code == DemaConsulting.PdfKit.PdfErrorCodes.PagesNoneRecoverable);
        // Act
        var exception = Assert.Throws<InvalidDataException>(() => PdfDocument.Open(kit));

        // Assert
        Assert.Equal("pdf-no-pages", exception.Data["Code"]);
    }

    /// <summary>Proves that a failure that is not a missing page list carries no such code.</summary>
    [Fact]
    public void PdfDocument_Open_NotAPdf_CarriesNoNoPagesCode()
    {
        // Arrange / Act
        var exception = Assert.Throws<InvalidDataException>(() => PdfDocument.Open(new MemoryStream("not a PDF"u8.ToArray())));

        // Assert
        Assert.False(exception.Data.Contains("Code"));
    }

    /// <summary>The bytes of a document whose page tree declares or lists pages (<paramref name="pagesBody"/>) but whose objects 3 and up are <paramref name="otherObjects"/>.</summary>
    private static byte[] PageTreePdf(string pagesBody, string otherObjects) => System.Text.Encoding.ASCII.GetBytes(
        "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n" +
        $"2 0 obj\n{pagesBody}\nendobj\n{otherObjects}trailer\n<< /Root 1 0 R /Size 9 >>\n%%EOF\n");

    /// <summary>
    ///     Proves that a page tree that declares or lists pages of which none can be recovered (PdfKit reports the
    ///     <c>pages.none-recoverable</c> error) is a document with no usable pages: <c>pdf-no-pages</c>, like an empty
    ///     tree, and the declared count is available from PdfKit.
    /// </summary>
    [Theory]
    [InlineData("<< /Type /Pages /Kids [7 0 R] /Count 1 >>", "", 1)]
    [InlineData("<< /Type /Pages /Kids [3 0 R] /Count 4 >>", "3 0 obj\n42\nendobj\n", 4)]
    [InlineData("<< /Type /Pages /Kids [3 0 R 8 0 R] >>", "3 0 obj\n<< /Type /Pages /Kids [3 0 R] >>\nendobj\n", null)]
    public void PdfDocument_Open_DeclaredPagesNoneRecoverable_CarriesNoPagesCode(string pagesBody, string otherObjects, int? declared)
    {
        // Arrange
        var bytes = PageTreePdf(pagesBody, otherObjects);
        using (var kit = DemaConsulting.PdfKit.PdfDocument.Open(bytes))
        {
            Assert.Empty(kit.Pages);
            Assert.Contains(kit.Issues, issue => issue.Code == DemaConsulting.PdfKit.PdfErrorCodes.PagesNoneRecoverable);
            Assert.Equal(declared, kit.DeclaredPageCount);
        }

        // Act
        var fromStream = Assert.Throws<InvalidDataException>(() => PdfDocument.Open(new MemoryStream(bytes)));
        using var kitDocument = DemaConsulting.PdfKit.PdfDocument.Open(bytes);
        var fromKit = Assert.Throws<InvalidDataException>(() => PdfDocument.Open(kitDocument));

        // Assert
        Assert.Equal("pdf-no-pages", fromStream.Data["Code"]);
        Assert.Equal("pdf-no-pages", fromKit.Data["Code"]);
        Assert.Equal("The document has no usable pages.", fromStream.Message);
    }

    /// <summary>
    ///     Proves that every other outcome that leaves a document without a page - a file cut before its page tree, a
    ///     catalog without a page tree, a page-tree root that is not a dictionary, a missing catalog - is the same
    ///     fail-closed case: PdfKit records the one <c>pages.none-recoverable</c> error for each (with no declared
    ///     count, since the root cannot be read), and the exception is the <c>pdf-no-pages</c> one with this unit's own
    ///     message, exactly once and ending with a period, never text taken from PdfKit's issues.
    /// </summary>
    [Theory]
    [InlineData("%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n")]
    [InlineData("%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\ntrailer\n<< /Root 1 0 R /Size 3 >>\n%%EOF\n")]
    [InlineData("%PDF-1.7\n1 0 obj\n<< /Type /Catalog >>\nendobj\ntrailer\n<< /Root 1 0 R /Size 2 >>\n%%EOF\n")]
    [InlineData("%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n42\nendobj\ntrailer\n<< /Root 1 0 R /Size 3 >>\n%%EOF\n")]
    [InlineData("%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\ntrailer\n<< /Size 3 >>\n%%EOF\n")]
    public void PdfDocument_Open_PageTreeUnrecoverable_CarriesNoPagesCode(string text)
    {
        // Arrange
        var bytes = System.Text.Encoding.ASCII.GetBytes(text);
        using (var kit = DemaConsulting.PdfKit.PdfDocument.Open(bytes))
        {
            Assert.Empty(kit.Pages);
            Assert.Contains(kit.Issues, issue => issue.Code == DemaConsulting.PdfKit.PdfErrorCodes.PagesNoneRecoverable);
            Assert.Null(kit.DeclaredPageCount);
        }

        // Act
        var fromStream = Assert.Throws<InvalidDataException>(() => PdfDocument.Open(new MemoryStream(bytes)));
        using var kitDocument = DemaConsulting.PdfKit.PdfDocument.Open(bytes);
        var fromKit = Assert.Throws<InvalidDataException>(() => PdfDocument.Open(kitDocument));

        // Assert
        Assert.Equal("pdf-no-pages", fromStream.Data["Code"]);
        Assert.Equal("pdf-no-pages", fromKit.Data["Code"]);
        Assert.Equal("The document has no usable pages.", fromStream.Message);
        Assert.Equal("The document has no usable pages.", fromKit.Message);
    }

    /// <summary>
    ///     Proves that a valid one-page document cut off before its page tree - at every length from the start of the
    ///     file up to the start of the page tree object - never opens: a cut that leaves the catalog but no page tree
    ///     (PdfKit records <c>pages.none-recoverable</c> with the page-access failure) is the <c>pdf-no-pages</c> case,
    ///     and a cut before any object is the unreadable-file one, which carries no code; a cut is never rendered as an
    ///     empty document.
    /// </summary>
    [Fact]
    public void PdfDocument_Open_FileCutBeforePageTree_FailsClosedWithNoPage()
    {
        // Arrange
        var text =
            "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n" +
            "2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n" +
            "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 50] >>\nendobj\ntrailer\n<< /Root 1 0 R /Size 4 >>\n%%EOF\n";
        var firstPageTreeByte = text.IndexOf("2 0 obj", StringComparison.Ordinal);
        var catalogEnd = text.IndexOf(">>", StringComparison.Ordinal) + 2;

        for (var length = 8; length < firstPageTreeByte + 8; length++)
        {
            var bytes = System.Text.Encoding.ASCII.GetBytes(text[..length]);

            // Act
            var exception = Record.Exception(() => PdfDocument.Open(new MemoryStream(bytes)).Dispose());

            // Assert: the document never opens; a cut that leaves the catalog but no page tree is the no-pages case,
            // a cut before any object is the unreadable-file one
            var failure = Assert.IsType<InvalidDataException>(exception);
            if (length >= catalogEnd)
            {
                Assert.Equal("pdf-no-pages", failure.Data["Code"]);
                Assert.Equal("The document has no usable pages.", failure.Message);
            }
            else
            {
                Assert.False(failure.Data.Contains("Code"));
            }
        }
    }

    /// <summary>
    ///     Proves that a page tree that loses some of its declared pages is not an error: the pages that can be read
    ///     open and render, the lost one does not exist (a request for it is a missing page), and PdfKit reports no
    ///     <c>pages.none-recoverable</c> error.
    /// </summary>
    [Fact]
    public void PdfDocument_Open_SomeDeclaredPagesLost_OpensWithTheRecoveredPages()
    {
        // Arrange: two pages declared, the second kid does not exist
        var bytes = PageTreePdf(
            "<< /Type /Pages /Kids [3 0 R 8 0 R] /Count 2 >>",
            "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 50] >>\nendobj\n");
        using (var kit = DemaConsulting.PdfKit.PdfDocument.Open(bytes))
        {
            Assert.DoesNotContain(kit.Issues, issue => issue.Code == DemaConsulting.PdfKit.PdfErrorCodes.PagesNoneRecoverable);
            Assert.Equal(2, kit.DeclaredPageCount);
        }

        // Act
        using var document = PdfDocument.Open(new MemoryStream(bytes));
        using var surface = document.Render(0, 100, 50);

        // Assert
        Assert.Equal(1, document.PageCount);
        Assert.Equal(100, surface.Width);
        Assert.Throws<ArgumentOutOfRangeException>(() => document.GetPageInfo(1));
    }

    /// <summary>Proves that data that is not a PDF at all fails closed with <see cref="InvalidDataException"/>.</summary>
    [Fact]
    public void PdfDocument_Open_NotAPdf_ThrowsInvalidDataException()
    {
        // Arrange
        var bytes = "this is not a PDF document"u8.ToArray();

        // Act & Assert
        Assert.Throws<InvalidDataException>(() => PdfDocument.Open(new MemoryStream(bytes)));
    }

    /// <summary>Proves that all pages across a multi-level page tree are reported, in document order.</summary>
    [Fact]
    public void PdfDocument_PageTree_Traversal_ReportsAllPagesInDocumentOrder()
    {
        // Arrange & Act
        using var document = PdfDocument.Open(Fixture("multi-page-mixed-mediabox-rotate.pdf"));

        // Assert
        Assert.Equal(3, document.PageCount);
    }

    /// <summary>Proves that a page with its own explicit <c>/MediaBox</c> and no <c>/Rotate</c> reports that MediaBox unchanged.</summary>
    [Fact]
    public void PdfDocument_PageTree_Inheritance_ExplicitMediaBoxAndNoRotationIsUnchanged()
    {
        // Arrange & Act
        using var document = PdfDocument.Open(Fixture("multi-page-mixed-mediabox-rotate.pdf"));
        var info = document.GetPageInfo(0);

        // Assert
        Assert.Equal(200, info.Width);
        Assert.Equal(300, info.Height);
        Assert.Equal(0, info.Rotation);
    }

    /// <summary>Proves that a <c>/Rotate 90</c> page swaps its displayed width and height relative to its raw <c>/MediaBox</c>.</summary>
    [Fact]
    public void PdfDocument_PageTree_Inheritance_Rotation90SwapsDisplayedWidthAndHeight()
    {
        // Arrange & Act
        using var document = PdfDocument.Open(Fixture("multi-page-mixed-mediabox-rotate.pdf"));
        var info = document.GetPageInfo(1);

        // Assert: raw /MediaBox is [0 0 400 100]; /Rotate 90 swaps it for display
        Assert.Equal(100, info.Width);
        Assert.Equal(400, info.Height);
        Assert.Equal(90, info.Rotation);
    }

    /// <summary>Proves that a page omitting its own <c>/MediaBox</c> inherits its ancestor <c>/Pages</c> node's MediaBox.</summary>
    [Fact]
    public void PdfDocument_PageTree_Inheritance_MediaBoxInheritedFromPagesNodeWhenPageOmitsIt()
    {
        // Arrange & Act
        using var document = PdfDocument.Open(Fixture("multi-page-mixed-mediabox-rotate.pdf"));
        var info = document.GetPageInfo(2);

        // Assert: the third page declares no MediaBox of its own, so it inherits its ancestor
        // Pages node's box (width 150, height 250); Rotate 180 does not swap width/height.
        Assert.Equal(150, info.Width);
        Assert.Equal(250, info.Height);
        Assert.Equal(180, info.Rotation);
    }

    /// <summary>Proves that a <c>/Kids</c> reference forming a cycle back to an ancestor throws instead of looping forever.</summary>
    [Fact]
    public void PdfDocument_PageTree_CycleRejection_ThrowsInvalidDataException()
    {
        // Arrange, Act & Assert
        Assert.Throws<InvalidDataException>(() => PdfDocument.Open(Fixture("cyclic-page-tree.pdf")));
    }

    /// <summary>
    ///     Builds an in-memory PDF whose page tree is a chain of <paramref name="depth"/> nested,
    ///     distinct (never-repeated) <c>/Type /Pages</c> objects, each with a single <c>/Kids</c>
    ///     entry pointing to the next - deliberately never revisiting an object number, so the
    ///     existing cycle-detecting <c>visited</c> set cannot catch it, isolating the dedicated
    ///     nesting-depth guard under test. Modeled on <see cref="BuildSinglePagePdf"/>'s own
    ///     object/xref/trailer-writing tail.
    /// </summary>
    private static byte[] BuildDeepPageTreePdf(int depth)
    {
        var bodies = new List<byte[]>
        {
            "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray(),
        };

        // Objects 2..(1 + depth): a chain of distinct /Pages nodes, each pointing only forward.
        for (var i = 0; i < depth; i++)
        {
            var nextObjectNumber = 2 + i + 1;
            bodies.Add(System.Text.Encoding.ASCII.GetBytes(
                $"<< /Type /Pages /Kids [{nextObjectNumber} 0 R] /Count 1 /MediaBox [0 0 100 100] >>"));
        }

        // Final leaf page, parented to the last /Pages node.
        var leafObjectNumber = 2 + depth;
        var contentsObjectNumber = leafObjectNumber + 1;
        bodies.Add(System.Text.Encoding.ASCII.GetBytes(
            $"<< /Type /Page /Parent {leafObjectNumber - 1} 0 R /Contents {contentsObjectNumber} 0 R >>"));
        bodies.Add(BuildStreamObjectBody(string.Empty, []));

        var buffer = new List<byte>();
        buffer.AddRange("%PDF-1.7\n"u8.ToArray());
        var offsets = new List<int>();
        for (var i = 0; i < bodies.Count; i++)
        {
            offsets.Add(buffer.Count);
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{i + 1} 0 obj\n"));
            buffer.AddRange(bodies[i]);
            buffer.AddRange("\nendobj\n"u8.ToArray());
        }

        var xrefOffset = buffer.Count;
        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"xref\n0 {bodies.Count + 1}\n"));
        buffer.AddRange("0000000000 65535 f \n"u8.ToArray());
        foreach (var offset in offsets)
        {
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{offset:D10} 00000 n \n"));
        }

        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes(
            $"trailer\n<< /Size {bodies.Count + 1} /Root 1 0 R >>\nstartxref\n{xrefOffset}\n%%EOF\n"));
        return [.. buffer];
    }

    /// <summary>Proves that a page tree nested within the supported depth (via distinct, never-repeated <c>/Pages</c> objects) still opens, and that one nested beyond PdfKit's depth limit (64) has no reachable page and fails closed with <see cref="InvalidDataException"/> (no usable pages) instead of exhausting the call stack.</summary>
    [Theory]
    [InlineData(40, true)]
    [InlineData(100, false)]
    public void PdfDocument_PageTree_NestingDepth_OpensWithinTheLimitAndFailsClosedBeyondIt(int depth, bool opens)
    {
        // Arrange
        var pdfBytes = BuildDeepPageTreePdf(depth);

        // Act & Assert
        using var stream = new MemoryStream(pdfBytes);
        if (opens)
        {
            using var document = PdfDocument.Open(stream);
            Assert.Equal(1, document.PageCount);
        }
        else
        {
            Assert.Throws<InvalidDataException>(() => PdfDocument.Open(stream));
        }
    }

    #endregion

    #region Encryption detection

    /// <summary>Proves that a non-<c>/Standard</c> security handler (for example <c>/Adobe.PubSec</c>) throws <see cref="UnsupportedImageFeatureException"/> (token <c>pdf-unsupported</c>) without decoding any content.</summary>
    [Fact]
    public void PdfDocument_Open_EncryptedTrailer_ThrowsUnsupportedImageFeatureException()
    {
        // Arrange, Act & Assert
        var exception = Assert.Throws<UnsupportedImageFeatureException>(
            () => PdfDocument.Open(Fixture("encrypted-trailer.pdf")));
        Assert.Equal("pdf-unsupported", exception.Feature);
    }

    #endregion

    #region Open validation

    /// <summary>Proves that <see cref="PdfDocument.Open(System.IO.Stream, string?)"/> rejects a null stream.</summary>
    [Fact]
    public void PdfDocument_Open_NullStream_ThrowsArgumentNullException()
    {
        // Arrange, Act & Assert
        Assert.Throws<ArgumentNullException>(() => PdfDocument.Open((Stream)null!));
    }

    /// <summary>Proves that <see cref="PdfDocument.Open(string, string?)"/> rejects a null path.</summary>
    [Fact]
    public void PdfDocument_Open_NullPath_ThrowsArgumentNullException()
    {
        // Arrange, Act & Assert
        Assert.Throws<ArgumentNullException>(() => PdfDocument.Open((string)null!));
    }

    /// <summary>Proves that <see cref="PdfDocument.Open(string, string?)"/> rejects an empty or whitespace-only path.</summary>
    /// <param name="path">The invalid path under test.</param>
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void PdfDocument_Open_EmptyOrWhitespacePath_ThrowsArgumentException(string path)
    {
        // Arrange, Act & Assert
        Assert.Throws<ArgumentException>(() => PdfDocument.Open(path));
    }

    #endregion

    #region GetPageInfo validation

    /// <summary>Proves that <see cref="PdfDocument.GetPageInfo"/> rejects a negative or too-large page index.</summary>
    /// <param name="pageIndex">The out-of-range page index under test.</param>
    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void PdfDocument_GetPageInfo_OutOfRangeIndex_ThrowsArgumentOutOfRangeException(int pageIndex)
    {
        // Arrange
        using var document = PdfDocument.Open(Fixture("classic-xref-single-page.pdf"));

        // Act & Assert
        Assert.Throws<ArgumentOutOfRangeException>(() => document.GetPageInfo(pageIndex));
    }

    #endregion

    #region Render

    /// <summary>Proves that <see cref="PdfDocument.Render(int, int, int, PdfRenderOptions?)"/> returns an opaque-white surface of the caller-requested size by default (Phase 1 renders no content; the surface is cleared to <see cref="PdfRenderOptions.Default"/>'s opaque white background).</summary>
    [Fact]
    public void PdfDocument_Render_ValidPageIndex_ReturnsCorrectlySizedOpaqueWhiteSurface()
    {
        // Arrange
        using var document = PdfDocument.Open(Fixture("classic-xref-single-page.pdf"));

        // Act
        using var surface = document.Render(0, 64, 48);

        // Assert
        Assert.Equal(64, surface.Width);
        Assert.Equal(48, surface.Height);
        for (var y = 0; y < surface.Height; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                Assert.Equal(new Canvas.Rgba32(255, 255, 255, 255), surface[x, y]);
            }
        }
    }

    /// <summary>Proves that <see cref="PdfDocument.Render(int, int, int, PdfRenderOptions?)"/> defaults to an opaque white background when no <see cref="PdfRenderOptions"/> is passed.</summary>
    [Fact]
    public void PdfDocument_Render_NoOptions_DefaultsToOpaqueWhiteBackground()
    {
        // Arrange
        using var document = PdfDocument.Open(Fixture("no-contents-page.pdf"));

        // Act
        using var surface = document.Render(0, 20, 20);

        // Assert
        for (var y = 0; y < surface.Height; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                Assert.Equal(new Canvas.Rgba32(255, 255, 255, 255), surface[x, y]);
            }
        }
    }

    /// <summary>Proves that a custom, non-white, opaque <see cref="PdfRenderOptions.BackgroundColor"/> clears the surface to exactly that color.</summary>
    [Fact]
    public void PdfDocument_Render_CustomBackgroundColor_ClearsSurfaceToThatColor()
    {
        // Arrange
        using var document = PdfDocument.Open(Fixture("no-contents-page.pdf"));
        var options = new PdfRenderOptions { BackgroundColor = new Canvas.Rgba32(10, 20, 30, 255) };

        // Act
        using var surface = document.Render(0, 20, 20, options);

        // Assert
        for (var y = 0; y < surface.Height; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                Assert.Equal(new Canvas.Rgba32(10, 20, 30, 255), surface[x, y]);
            }
        }
    }

    /// <summary>Proves that passing a fully transparent <see cref="PdfRenderOptions.BackgroundColor"/> reproduces the fully transparent background <c>Render</c> always produced before <see cref="PdfRenderOptions"/> was introduced.</summary>
    [Fact]
    public void PdfDocument_Render_TransparentBackgroundColor_ReproducesOldFullyTransparentBehavior()
    {
        // Arrange
        using var document = PdfDocument.Open(Fixture("no-contents-page.pdf"));

        // Act
        using var surface = document.Render(0, 20, 20, Transparent);

        // Assert
        for (var y = 0; y < surface.Height; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                Assert.Equal(default, surface[x, y]);
            }
        }
    }

    /// <summary>Proves that <see cref="PdfRenderOptions.Default"/>'s <see cref="PdfRenderOptions.BackgroundColor"/> is opaque white.</summary>
    [Fact]
    public void PdfRenderOptions_Default_BackgroundColorIsOpaqueWhite()
    {
        // Assert
        Assert.Equal(new Canvas.Rgba32(255, 255, 255, 255), PdfRenderOptions.Default.BackgroundColor);
    }

    /// <summary>Proves that <see cref="PdfDocument.Render(int, int, int, PdfRenderOptions?)"/> rejects an out-of-range page index the same way <see cref="PdfDocument.GetPageInfo"/> does.</summary>
    [Fact]
    public void PdfDocument_Render_OutOfRangePageIndex_ThrowsArgumentOutOfRangeException()
    {
        // Arrange
        using var document = PdfDocument.Open(Fixture("classic-xref-single-page.pdf"));

        // Act & Assert
        Assert.Throws<ArgumentOutOfRangeException>(() => document.Render(5, 10, 10));
    }

    /// <summary>Proves that <see cref="PdfDocument.Render(int, int, int, PdfRenderOptions?)"/> lets <see cref="Canvas.Surface"/>'s own constructor validate width/height rather than duplicating that check.</summary>
    [Fact]
    public void PdfDocument_Render_InvalidWidth_PropagatesSurfaceArgumentOutOfRangeException()
    {
        // Arrange
        using var document = PdfDocument.Open(Fixture("classic-xref-single-page.pdf"));

        // Act & Assert
        Assert.Throws<ArgumentOutOfRangeException>(() => document.Render(0, 0, 10));
    }

    /// <summary>Proves that <see cref="PdfDocument.Render(int, float, PdfRenderOptions?)"/> scales the page's own point-space size by DPI/72, preserving aspect ratio.</summary>
    [Theory]
    [InlineData(72f, 200, 300)]
    [InlineData(36f, 100, 150)]
    [InlineData(144f, 400, 600)]
    public void PdfDocument_RenderWithDpi_ScalesPageSizeByDpiOver72(float dpi, int expectedWidth, int expectedHeight)
    {
        // Arrange
        using var document = PdfDocument.Open(Fixture("classic-xref-single-page.pdf"));

        // Act
        using var surface = document.Render(0, dpi);

        // Assert
        Assert.Equal(expectedWidth, surface.Width);
        Assert.Equal(expectedHeight, surface.Height);
    }

    /// <summary>Proves that <see cref="PdfDocument.Render(int, float, PdfRenderOptions?)"/> rejects a non-positive or non-finite DPI.</summary>
    /// <param name="dpi">The invalid DPI value under test.</param>
    [Theory]
    [InlineData(0f)]
    [InlineData(-72f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void PdfDocument_RenderWithDpi_InvalidDpi_ThrowsArgumentOutOfRangeException(float dpi)
    {
        // Arrange
        using var document = PdfDocument.Open(Fixture("classic-xref-single-page.pdf"));

        // Act & Assert
        Assert.Throws<ArgumentOutOfRangeException>(() => document.Render(0, dpi));
    }

    /// <summary>Proves that <see cref="PdfDocument.Render(int, float, PdfRenderOptions?)"/> forwards its options parameter unchanged to <see cref="PdfDocument.Render(int, int, int, PdfRenderOptions?)"/>, so a custom <see cref="PdfRenderOptions.BackgroundColor"/> is honored by the DPI-based overload too, not just the default opaque-white background.</summary>
    [Fact]
    public void PdfDocument_RenderWithDpi_PropagatesOptionsBackgroundColor()
    {
        // Arrange
        using var document = PdfDocument.Open(Fixture("classic-xref-single-page.pdf"));
        var options = new PdfRenderOptions { BackgroundColor = new Canvas.Rgba32(0, 255, 0, 255) };

        // Act
        using var surface = document.Render(0, 72f, options);

        // Assert: the page paints no content of its own, so every pixel still equals the
        // custom background color supplied via options - proving it was actually forwarded,
        // not silently dropped in favor of the opaque-white default.
        Assert.Equal(new Canvas.Rgba32(0, 255, 0, 255), surface[0, 0]);
        Assert.Equal(new Canvas.Rgba32(0, 255, 0, 255), surface[surface.Width - 1, surface.Height - 1]);
    }

    /// <summary>Proves that <see cref="PdfDocument.Render(int, float, PdfRenderOptions?)"/> rejects an out-of-range page index the same way <see cref="PdfDocument.GetPageInfo"/> does.</summary>
    [Fact]
    public void PdfDocument_RenderWithDpi_OutOfRangePageIndex_ThrowsArgumentOutOfRangeException()
    {
        // Arrange
        using var document = PdfDocument.Open(Fixture("classic-xref-single-page.pdf"));

        // Act & Assert
        Assert.Throws<ArgumentOutOfRangeException>(() => document.Render(5, 72f));
    }

    /// <summary>Proves that <see cref="PdfDocument.Render(int, float, PdfRenderOptions?)"/> throws <see cref="ObjectDisposedException"/> once the document is disposed.</summary>
    [Fact]
    public void PdfDocument_RenderWithDpi_AfterDispose_ThrowsObjectDisposedException()
    {
        // Arrange
        var document = PdfDocument.Open(Fixture("classic-xref-single-page.pdf"));
        document.Dispose();

        // Act & Assert
        Assert.Throws<ObjectDisposedException>(() => document.Render(0, 72f));
    }

    #endregion

    #region Dispose

    /// <summary>Proves that calling <see cref="PdfDocument.Dispose"/> a second time is a no-op rather than throwing.</summary>
    [Fact]
    public void PdfDocument_Dispose_CalledTwice_DoesNotThrow()
    {
        // Arrange
        var document = PdfDocument.Open(Fixture("classic-xref-single-page.pdf"));

        // Act
        var exception = Record.Exception(() =>
        {
            document.Dispose();
            document.Dispose();
        });

        // Assert
        Assert.Null(exception);
    }

    /// <summary>Proves that <see cref="PdfDocument.PageCount"/> throws <see cref="ObjectDisposedException"/> once the document is disposed.</summary>
    [Fact]
    public void PdfDocument_PageCount_AfterDispose_ThrowsObjectDisposedException()
    {
        // Arrange
        var document = PdfDocument.Open(Fixture("classic-xref-single-page.pdf"));
        document.Dispose();

        // Act & Assert
        Assert.Throws<ObjectDisposedException>(() => document.PageCount);
    }

    /// <summary>Proves that <see cref="PdfDocument.GetPageInfo"/> throws <see cref="ObjectDisposedException"/> once the document is disposed.</summary>
    [Fact]
    public void PdfDocument_GetPageInfo_AfterDispose_ThrowsObjectDisposedException()
    {
        // Arrange
        var document = PdfDocument.Open(Fixture("classic-xref-single-page.pdf"));
        document.Dispose();

        // Act & Assert
        Assert.Throws<ObjectDisposedException>(() => document.GetPageInfo(0));
    }

    /// <summary>Proves that <see cref="PdfDocument.Render(int, int, int, PdfRenderOptions?)"/> throws <see cref="ObjectDisposedException"/> once the document is disposed.</summary>
    [Fact]
    public void PdfDocument_Render_AfterDispose_ThrowsObjectDisposedException()
    {
        // Arrange
        var document = PdfDocument.Open(Fixture("classic-xref-single-page.pdf"));
        document.Dispose();

        // Act & Assert
        Assert.Throws<ObjectDisposedException>(() => document.Render(0, 10, 10));
    }

    /// <summary>
    ///     Proves that a document that has rendered (so its PdfKit caches are populated) can be disposed twice
    ///     without error, and that afterwards every member rejects use with <see cref="ObjectDisposedException"/>.
    /// </summary>
    [Fact]
    public void PdfDocument_Dispose_AfterRender_IsIdempotentAndRejectsFurtherUse()
    {
        // Arrange: render once so fonts, resolved objects and layers have been created
        var document = PdfDocument.Open(Fixture("classic-xref-single-page.pdf"));
        document.Render(0, 20, 20).Dispose();

        // Act
        var exception = Record.Exception(() =>
        {
            document.Dispose();
            document.Dispose();
        });

        // Assert
        Assert.Null(exception);
        Assert.Throws<ObjectDisposedException>(() => document.Render(0, 20, 20));
        Assert.Throws<ObjectDisposedException>(() => document.Render(0, 72f));
        Assert.Throws<ObjectDisposedException>(() => document.PageCount);
        Assert.Throws<ObjectDisposedException>(() => document.GetPageInfo(0));
    }

    #endregion

    #region ContentStream

    /// <summary>Proves that an unknown/unimplemented operator is silently skipped and does not stop subsequent operators from executing.</summary>
    [Fact]
    public void PdfDocument_ContentStream_UnknownOperator_IsSkippedWithoutThrowing()
    {
        // Arrange
        const string content = "/GS1 gs 2 w 10 10 m 10 90 l S";

        // Act
        using var surface = RenderContent(content);

        // Assert: the 'gs' naming an ExtGState resource that does not exist was ignored, and the stroke after it still painted.
        Assert.Equal(Black, surface[10, 50]);
    }

    /// <summary>Proves that a <c>/Contents</c> array of streams is concatenated with a space separator, rather than merging adjacent tokens.</summary>
    [Fact]
    public void PdfDocument_ContentStream_ContentsArray_ConcatenatesStreamsWithSpaceSeparator()
    {
        // Arrange
        using var document = PdfDocument.Open(Fixture("contents-array-two-streams.pdf"));

        // Act: stream 4 holds "10 10 40" and stream 5 holds "40 re f"; correct concatenation
        // with a space separator reconstructs "10 10 40 40 re f" (a filled 40x40 square).
        using var surface = document.Render(0, 100, 100, Transparent);

        // Assert
        Assert.Equal(Black, surface[30, 70]);
        Assert.Equal(default, surface[90, 90]);
    }

    /// <summary>
    ///     Proves that a marked-content <c>BDC</c> operator's inline properties dictionary
    ///     operand (e.g. <c>/P &lt;&lt; /MCID 0 &gt;&gt; BDC</c>, as commonly emitted by tagged-PDF
    ///     producers such as Word/LibreOffice/browser print-to-PDF) is parsed as a dictionary
    ///     operand rather than throwing - regression test for a real-world content stream that
    ///     previously failed with "Unexpected token 'DictStart'".
    /// </summary>
    [Fact]
    public void PdfDocument_ContentStream_BdcWithInlinePropertiesDictionary_IsParsedWithoutThrowing()
    {
        // Arrange
        const string content = "/P << /MCID 0 >> BDC 20 20 30 30 re f EMC";

        // Act
        using var surface = RenderContent(content);

        // Assert: the fill after the BDC operator still painted, proving the inline dictionary
        // operand was consumed correctly rather than corrupting subsequent operator parsing.
        Assert.Equal(Black, surface[30, 65]);
    }

    /// <summary>Proves that a page with no <c>/Contents</c> key at all renders without throwing.</summary>
    [Fact]
    public void PdfDocument_ContentStream_NoContents_RendersWithoutThrowing()
    {
        // Arrange
        using var document = PdfDocument.Open(Fixture("no-contents-page.pdf"));

        // Act
        var exception = Record.Exception(() => document.Render(0, 20, 20, Transparent));

        // Assert
        Assert.Null(exception);
    }

    #endregion

    #region GraphicsState

    /// <summary>Proves that <c>q</c>/<c>cm</c>/<c>Q</c> restores the prior transform after the matching pop.</summary>
    [Fact]
    public void PdfDocument_GraphicsState_QPushCmThenQPop_RestoresPriorTransform()
    {
        // Arrange: inside q/Q, 'cm' doubles the scale, so the first diagonal segment is drawn
        // through a different device location than the second, identical, segment issued after Q.
        const string content = "2 w q 2 0 0 2 0 0 cm 10 10 m 20 20 l S Q 10 10 m 20 20 l S";

        // Act
        using var surface = RenderContent(content);

        // Assert: the second segment (after Q) is drawn at the unscaled location - proving the
        // CTM was restored, not left doubled.
        Assert.NotEqual(default, surface[15, 85]);
    }

    /// <summary>Proves that nested <c>q</c>/<c>cm</c>/<c>q</c>/<c>cm</c>/.../<c>Q</c>/<c>Q</c> composes both matrices, in order, onto the same drawing operation.</summary>
    [Fact]
    public void PdfDocument_GraphicsState_NestedQQ_ComposesTransformsInOrder()
    {
        // Arrange: an outer cm scales X only (x2), an inner cm scales Y only (x2); only their
        // composition scales both axes, placing the drawn segment at (30,70)-ish. A bug applying
        // only one of the two cm's would place it at (30,85) (X-only) or (15,70) (Y-only) instead.
        const string content = "2 w q 2 0 0 1 0 0 cm q 1 0 0 2 0 0 cm 10 10 m 20 20 l S Q Q";

        // Act
        using var surface = RenderContent(content);

        // Assert
        Assert.NotEqual(default, surface[30, 70]);
        Assert.Equal(default, surface[30, 85]);
        Assert.Equal(default, surface[15, 70]);
    }

    /// <summary>Proves that an unbalanced <c>Q</c> with no matching prior <c>q</c> is tolerated as a no-op, rather than throwing.</summary>
    [Fact]
    public void PdfDocument_GraphicsState_UnbalancedQWithNoMatchingPush_DoesNotThrow()
    {
        // Arrange
        const string content = "Q 2 w 10 10 m 20 20 l S";

        // Act
        var exception = Record.Exception(() => RenderContent(content).Dispose());

        // Assert
        Assert.Null(exception);
    }

    /// <summary>Proves that a malformed <c>cm</c> operand count is tolerated (PdfKit ignores the operator and reports an issue): the page renders, nothing is painted, and no exception is thrown.</summary>
    [Fact]
    public void PdfDocument_GraphicsState_MalformedCmOperandCount_IsTolerated()
    {
        // Arrange
        const string content = "1 2 3 cm";

        // Act
        using var surface = RenderContent(content);

        // Assert
        Assert.Equal(default, surface[50, 50]);
    }

    /// <summary>
    ///     Proves that a non-finite <c>cm</c> operand is tolerated: the page still renders without
    ///     throwing. A PDF content stream has no literal syntax for <c>NaN</c>/infinity, but an all-digit literal
    ///     with enough digits to overflow <see cref="double"/> (per IEEE 754, rounds to positive
    ///     infinity rather than failing to parse) reaches the same non-finite value through
    ///     entirely well-formed PDF numeric-token syntax.
    /// </summary>
    [Fact]
    public void PdfDocument_GraphicsState_CmNonFiniteOperand_IsTolerated()
    {
        // Arrange: a 400-digit literal overflows double to +Infinity.
        var hugeDigits = new string('9', 400);
        var content = $"1 0 0 1 {hugeDigits} 0 cm";

        // Act
        using var surface = RenderContent(content);

        // Assert
        Assert.Equal(default, surface[50, 50]);
    }

    /// <summary>
    ///     Proves that <c>q</c> operators nested beyond the graphics-state stack's maximum
    ///     supported depth fail closed with <see cref="InvalidDataException"/> (an exhausted
    ///     resource limit) rather than letting an unbounded run of unmatched <c>q</c> operators
    ///     grow the stack without limit.
    /// </summary>
    [Fact]
    public void PdfDocument_GraphicsState_ExcessiveQNestingDepth_ThrowsInvalidDataException()
    {
        // Arrange: far more 'q' than the 256-entry cap allows.
        var content = string.Concat(Enumerable.Repeat("q ", 300));

        // Act & Assert
        var exception = Assert.Throws<InvalidDataException>(() => RenderContent(content));
        Assert.Contains("StateDepthExceeded", exception.Message, StringComparison.Ordinal);
    }

    #endregion

    #region PathOps

    /// <summary>Proves that <c>m</c>/<c>l</c>/<c>c</c>/<c>v</c>/<c>y</c>/<c>re</c> each build the geometry the PDF specification documents for them.</summary>
    [Fact]
    public void PdfDocument_PathOps_MoveLineRectCurve_BuildExpectedGeometry()
    {
        // m/l/h: an explicit square built from move/line/closepath, filled.
        using (var surface = RenderContent("10 10 m 90 10 l 90 90 l 10 90 l h f"))
        {
            Assert.Equal(Black, surface[50, 50]);
        }

        // re: a rectangle built via the single-operator shorthand, filled.
        using (var surface = RenderContent("20 20 30 30 re f"))
        {
            Assert.Equal(Black, surface[30, 65]);
            Assert.Equal(default, surface[5, 5]);
        }

        // c: a full cubic Bezier curve with two explicit control points, stroked.
        using (var surface = RenderContent("3 w 10 50 m 10 10 90 10 90 50 c S"))
        {
            Assert.Equal(Black, surface[50, 80]);
        }

        // v: the first control point defaults to the current point.
        using (var surface = RenderContent("3 w 10 50 m 90 10 90 50 v S"))
        {
            Assert.Equal(Black, surface[50, 65]);
        }

        // y: the second control point defaults to the curve's own endpoint.
        using (var surface = RenderContent("3 w 10 50 m 30 10 90 50 y S"))
        {
            Assert.Equal(Black, surface[58, 65]);
        }
    }

    /// <summary>
    ///     Regression guard for the stroke-outliner false inner-ring collapse fix shared with
    ///     <c>DemaConsulting.CanvasNet.Pptx</c> (see the companion planning report): a closed,
    ///     stroke-only (no fill) circular path built from four cubic Bezier <c>c</c> curves must
    ///     render as a thin ring - its own center must remain unpainted (the <c>Transparent</c>
    ///     background), not the stroke color - rather than collapsing to a solid-filled disc.
    /// </summary>
    /// <remarks>
    ///     <c>PdfDocument.PaintStroke</c> strokes an already device-space-baked path (per its own
    ///     XML doc remarks), so unlike <c>PptxDocument.ResolveStrokeOutline</c> (which
    ///     strokes shape geometry in native, large-magnitude EMU space before any device
    ///     transform), a typical PDF content stream's device-space coordinates stay modest - the
    ///     investigation behind this fix found this makes the shared <c>StrokeOutliner</c> defect
    ///     unlikely to trigger in practice for PDF. This test still exercises the identical,
    ///     shared <c>StrokeOutliner.BuildClosedSide</c> code path with a genuinely closed,
    ///     curved (not merely straight-edged) contour, guarding against any future regression of
    ///     the underlying fix.
    /// </remarks>
    [Fact]
    public void PdfDocument_PathOps_StrokeOnlyClosedBezierCircle_RendersThinRingNotSolidDisc()
    {
        // A closed circle approximated by four cubic Bezier arcs (center 50,50; radius 35; the
        // standard kappa = 0.5522847498 control-point offset), stroked only (no fill) with a 6
        // unit-wide line - thick enough to sample reliably, thin enough to leave the circle's own
        // center well clear of the ring.
        const string content =
            "6 w 85 50 m " +
            "85 69.33 69.33 85 50 85 c " +
            "30.67 85 15 69.33 15 50 c " +
            "15 30.67 30.67 15 50 15 c " +
            "69.33 15 85 30.67 85 50 c " +
            "h S";

        using var surface = RenderContent(content);

        // The circle's own center (PDF-space (50,50) -> pixel row 100-50=50) remains the
        // Transparent background - proving the ring's own interior is not filled solid.
        Assert.Equal(default, surface[50, 50]);

        // The circle's own top boundary (PDF-space (50,85) -> pixel row 100-85=15) is painted
        // the stroke color - proving the ring itself still paints.
        Assert.Equal(Black, surface[50, 15]);

        // A corner of the canvas, well outside the circle's own bounding box, remains unpainted.
        Assert.Equal(default, surface[5, 5]);
    }

    /// <summary>Proves that a malformed operand count for a path-construction operator is tolerated: the page renders, nothing is painted, and no exception is thrown.</summary>
    [Theory]
    [InlineData("m")]
    [InlineData("1 m")]
    [InlineData("1 2 3 m")]
    [InlineData("10 10 m 1 l")]
    [InlineData("10 10 m 1 2 3 4 5 c")]
    [InlineData("10 10 m 1 2 3 v")]
    [InlineData("10 10 m 1 2 3 y")]
    [InlineData("1 2 3 re")]
    public void PdfDocument_PathOps_MalformedOperandCount_IsTolerated(string content)
    {
        AssertToleratedAndBlank(content);
    }

    /// <summary>
    ///     Proves that a non-finite path-construction operand is tolerated: the page still renders
    ///     without throwing. See <see cref="PdfDocument_GraphicsState_CmNonFiniteOperand_IsTolerated"/>'s
    ///     own remarks for why an all-digit overflowing literal is used instead of a literal
    ///     <c>NaN</c>/infinity token (which PDF content-stream syntax has no way to express).
    /// </summary>
    [Fact]
    public void PdfDocument_PathOps_NonFiniteOperand_IsTolerated()
    {
        // Arrange: a 400-digit literal overflows double to +Infinity.
        var hugeDigits = new string('9', 400);
        var content = $"{hugeDigits} 10 m";

        // Act
        using var surface = RenderContent(content);

        // Assert
        Assert.Equal(default, surface[50, 50]);
    }

    /// <summary>Proves that issuing a draw operator before any <c>m</c>/<c>re</c> is tolerated: nothing is painted and no exception is thrown.</summary>
    [Fact]
    public void PdfDocument_PathOps_DrawBeforeMoveTo_IsTolerated()
    {
        // Arrange
        const string content = "10 10 l";

        // Act
        using var surface = RenderContent(content);

        // Assert
        Assert.Equal(default, surface[50, 50]);
    }

    /// <summary>
    ///     Proves that a redundant <c>h</c> issued right after <c>re</c> (which already
    ///     self-closes its rectangle subpath) is a no-op per PDF 32000-1:2008 &#xA7;8.5.2.1,
    ///     rather than throwing <see cref="InvalidDataException"/> - a common real-world idiom
    ///     (for example emitted by MuPDF/fitz).
    /// </summary>
    [Fact]
    public void PdfDocument_PathOps_CloseAfterRectangle_IsNoOp()
    {
        // Arrange
        const string content = "10 10 40 40 re h f";

        // Act
        using var surface = RenderContent(content);

        // Assert
        Assert.Equal(Black, surface[30, 70]);
        Assert.Equal(default, surface[5, 5]);
    }

    /// <summary>Proves that a bare <c>h</c> issued with no path constructed at all is a no-op, not an error.</summary>
    [Fact]
    public void PdfDocument_PathOps_CloseWithNoSubpath_IsNoOp()
    {
        // Arrange
        const string content = "h";

        // Act
        using var surface = RenderContent(content);

        // Assert
        Assert.Equal(default, surface[5, 5]);
    }

    /// <summary>Proves that <c>f</c> fills using the nonzero winding rule.</summary>
    [Fact]
    public void PdfDocument_PathOps_FillNonZero_PaintsExpectedPixels()
    {
        // Arrange
        const string content = "10 10 40 40 re f";

        // Act
        using var surface = RenderContent(content);

        // Assert
        Assert.Equal(Black, surface[30, 70]);
        Assert.Equal(default, surface[5, 5]);
    }

    /// <summary>Proves that <c>f*</c> fills using the even-odd rule, leaving a nested same-winding rectangle unfilled as a "hole".</summary>
    [Fact]
    public void PdfDocument_PathOps_FillEvenOdd_PaintsExpectedPixels()
    {
        // Arrange
        const string content = "10 10 80 80 re 30 30 40 40 re f*";

        // Act
        using var surface = RenderContent(content);

        // Assert: the outer ring is filled, but the doubly-covered inner region is not (even-odd hole).
        Assert.Equal(Black, surface[15, 50]);
        Assert.Equal(default, surface[50, 50]);
    }

    /// <summary>Proves that <c>S</c> strokes the current path without filling it.</summary>
    [Fact]
    public void PdfDocument_PathOps_Stroke_PaintsExpectedPixels()
    {
        // Arrange
        const string content = "2 w 60 10 m 60 90 l S";

        // Act
        using var surface = RenderContent(content);

        // Assert
        Assert.Equal(Black, surface[60, 50]);
        Assert.Equal(default, surface[70, 50]);
    }

    /// <summary>
    ///     Regression test: proves a literal <c>0 w</c> stroke still renders as a visible,
    ///     ~full-opacity, ~one-device-pixel-wide line - the PDF specification's "thinnest
    ///     renderable line" rule for a zero line width must be unaffected by the hairline-stroke
    ///     fix in <c>PdfDocument.PathOps.cs</c>'s <c>DeviceLineWidth()</c>, which now only relaxes
    ///     the one-device-pixel floor for a <em>genuinely positive</em> line width (see
    ///     <c>PdfDocument_PathOps_Stroke_ThinNonzeroWidth_RendersLighterThanWideStroke</c>).
    /// </summary>
    [Fact]
    public void PdfDocument_PathOps_Stroke_ZeroWidth_RendersFullOpacityHairline()
    {
        // Arrange: a vertical line at x=60.5 (so the one-device-pixel-wide floored stroke falls
        // exactly on pixel column 60's boundaries) stroked with a literal 0 w (no magnitude of
        // its own to preserve).
        const string content = "0 w 60.5 10 m 60.5 90 l S";

        // Act
        using var surface = RenderContent(content);

        // Assert: some pixel in the narrow column straddling the centerline is fully opaque (the
        // one-device-pixel floor still applies), and a pixel well clear of that column is
        // untouched - matching this renderer's pre-fix 0 w behavior exactly.
        var maxAlphaNearLine = Enumerable.Range(58, 5).Max(x => surface[x, 50].A);
        Assert.Equal(255, maxAlphaNearLine);
        Assert.Equal(default, surface[70, 50]);
    }

    /// <summary>
    ///     Fix-proof test: proves a small-but-genuinely-nonzero width (e.g. <c>0.25 w</c>) now
    ///     resolves to a true sub-device-pixel stroke - painted with measurably lower average
    ///     coverage/opacity than a <c>2 w</c> stroke at the same position, with at least one
    ///     partially-transparent (neither fully opaque nor fully transparent) pixel proving
    ///     genuine antialiased coverage rather than a forced full-opacity pixel. Also proves a
    ///     normal/large width (<c>2 w</c>) is unaffected by the fix: it still paints the expected
    ///     pixel at full opacity, exactly like the pre-fix <see cref="PdfDocument_PathOps_Stroke_PaintsExpectedPixels"/>
    ///     baseline.
    /// </summary>
    [Fact]
    public void PdfDocument_PathOps_Stroke_ThinNonzeroWidth_RendersLighterThanWideStroke()
    {
        // Arrange: identical vertical line geometry, differing only by stroke width.
        const string thinContent = "0.25 w 60 10 m 60 90 l S";
        const string wideContent = "2 w 60 10 m 60 90 l S";

        // Act
        using var thinSurface = RenderContent(thinContent);
        using var wideSurface = RenderContent(wideContent);
        var thinAlphas = Enumerable.Range(58, 5).Select(x => (int)thinSurface[x, 50].A).ToArray();
        var wideAlphas = Enumerable.Range(58, 5).Select(x => (int)wideSurface[x, 50].A).ToArray();

        // Assert: the thin stroke's average coverage across the same pixel window is measurably
        // lower than the wide stroke's (genuinely thinner, not forced to full opacity), the thin
        // stroke has at least one partially-transparent pixel (true antialiased sub-pixel
        // coverage), and the wide stroke still paints its expected pixel fully opaque unchanged.
        Assert.True(thinAlphas.Average() < wideAlphas.Average());
        Assert.Contains(thinAlphas, a => a is > 0 and < 255);
        Assert.Equal(Black, wideSurface[60, 50]);
    }

    /// <summary>
    ///     Edge-case test: proves a nonzero width below <c>PdfDocument.PathOps.cs</c>'s
    ///     <c>MinimumPositiveDeviceLineWidth</c> numerical-safety floor (e.g. <c>0.001 w</c>)
    ///     still renders as something visible - a nonzero-alpha pixel - rather than vanishing to
    ///     fully transparent. This proves the floor exists purely to avoid a zero-area/degenerate
    ///     stroke outline, not to reintroduce the old full-opacity clamp.
    /// </summary>
    [Fact]
    public void PdfDocument_PathOps_Stroke_SubEpsilonWidth_RendersVisibleLine()
    {
        // Arrange: a vertical line stroked with a width far below the numerical-safety floor.
        const string content = "0.001 w 60 10 m 60 90 l S";

        // Act
        using var surface = RenderContent(content);

        // Assert: some pixel in the narrow column straddling the centerline carries nonzero
        // alpha - the stroke is visible, not degenerate/invisible.
        var maxAlphaNearLine = Enumerable.Range(58, 5).Max(x => surface[x, 50].A);
        Assert.True(maxAlphaNearLine > 0);
    }

    /// <summary>
    ///     Proves that a dash-dot pattern set via the <c>d</c> operator with a zero-length "on"
    ///     entry (e.g. <c>[4 8 0 8] 0 d</c>, the standard PDF/SVG/CSS dash-dot "dot" technique)
    ///     renders the dot as a distinct painted pixel, isolated by unpainted gap pixels on either
    ///     side, rather than vanishing into the surrounding gap.
    /// </summary>
    /// <remarks>
    ///     Reproduces the reported upstream bug end-to-end: a 4-unit-wide round-cap (<c>1 J</c>)
    ///     stroke along a horizontal line from <c>(10,50)</c> to <c>(90,50)</c>, dash pattern
    ///     <c>[4, 8, 0, 8]</c> (dash=4, gap=8, dot=0, gap=8; cycle=20) at offset 0 - the gaps are
    ///     wide enough (relative to the 4-unit line width's 2-unit round-cap radius) that the
    ///     dash's and dot's caps do not touch, leaving a genuinely unpainted pixel gap on each
    ///     side of the dot for this pixel-level assertion to observe. Hand-tracing
    ///     <c>DashSplitter.BuildOnIntervals</c>'s cost model over the 80-unit path yields dash
    ///     <c>[10,14]</c>, gap <c>[14,22]</c>, a dot at <c>22</c>, gap <c>[22,30]</c>, dash
    ///     <c>[30,34]</c>, and so on. Before the fix, the zero-length "on" entry was silently
    ///     skipped by <c>AdvanceDash</c>, so the dot at <c>x=22</c> was never emitted and that
    ///     pixel was indistinguishable from the surrounding gap; this test directly proves the fix
    ///     restores the dot's visibility as a round-cap point distinct from both neighboring
    ///     dashes.
    /// </remarks>
    [Fact]
    public void PdfDocument_PathOps_DashDotPattern_RendersDistinctDotBetweenDashesAndGaps()
    {
        // Arrange
        const string content = "4 w 1 J [4 8 0 8] 0 d 10 50 m 90 50 l S";

        // Act
        using var surface = RenderContent(content);

        // Assert
        Assert.Multiple(
            () => Assert.Equal(Black, surface[12, 50]), // inside the first dash run
            () => Assert.Equal(default, surface[18, 50]), // inside the gap immediately before the dot
            () => Assert.Equal(Black, surface[22, 50]), // the dot itself
            () => Assert.Equal(default, surface[26, 50]), // inside the gap immediately after the dot
            () => Assert.Equal(Black, surface[32, 50])); // inside the second dash run
    }

    /// <summary>Proves that <c>b</c> closes the current (still-open) subpath before both filling and stroking it.</summary>
    [Fact]
    public void PdfDocument_PathOps_CloseAndFillAndStroke_PaintsExpectedPixels()
    {
        // Arrange: an open triangle (no 'h'); 'b' must close it before painting.
        const string closed = "2 w 20 20 m 80 20 l 50 70 l b";
        const string open = "2 w 20 20 m 80 20 l 50 70 l S";

        // Act
        using var closedSurface = RenderContent(closed);
        using var openSurface = RenderContent(open);

        // Assert: the interior is filled, and the implicit closing edge is stroked - proven by
        // comparison against a plain 'S' (no closing), which leaves that same pixel unpainted.
        Assert.Equal(Black, closedSurface[50, 63]);
        Assert.Equal(Black, closedSurface[35, 55]);
        Assert.Equal(default, openSurface[35, 55]);
    }

    /// <summary>Proves that <c>n</c> discards the current path without painting anything.</summary>
    [Fact]
    public void PdfDocument_PathOps_NoOp_DiscardsPathWithoutPainting()
    {
        // Arrange
        const string content = "10 10 40 40 re n";

        // Act
        using var surface = RenderContent(content);

        // Assert
        for (var y = 0; y < surface.Height; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                Assert.Equal(default, surface[x, y]);
            }
        }
    }

    /// <summary>Proves that a path-painting operator clears the current path, but leaves the surrounding graphics state (CTM/line width) untouched for the next path.</summary>
    [Fact]
    public void PdfDocument_PathOps_PaintOperator_ClearsPathButPreservesGraphicsState()
    {
        // Arrange: the first rectangle is filled, then a second, unrelated rectangle is filled
        // under the same (still-scaled) graphics state - if the first path were not cleared, the
        // second 're' would incorrectly append to (rather than replace) it.
        const string content = "2 0 0 2 0 0 cm 5 5 10 10 re f 20 20 10 10 re f";

        // Act
        using var surface = RenderContent(content);

        // Assert: second rectangle (user 20..30,20..30, scaled x2 = device 40..60, then flipped
        // y => device y 40..60) is painted, and the first rectangle's area does not bleed into it.
        Assert.Equal(Black, surface[50, 50]);
        Assert.Equal(default, surface[15, 15]);
    }

    #endregion

    #region Clipping

    /// <summary>
    ///     Proves that <c>W n</c> marks the current path as the new clipping path (PDF 32000-1
    ///     &#xA7;8.5.4), applied starting with the very next path-painting operator: a full-page
    ///     fill issued after <c>W n</c> only paints the intersection of the fill's own geometry
    ///     and the clip rectangle, not the full page.
    /// </summary>
    [Fact]
    public void PdfDocument_Clipping_WThenFill_PaintsOnlyIntersectedRegion()
    {
        // Arrange: W n marks a 50x50 clip rectangle (no-op paint, since n neither fills nor
        // strokes); the following full-page fill is then restricted to that rectangle. PDF rect
        // (10,10)-(60,60) -> device x [10, 60], device y [40, 90] (y flipped: 100 - pdfY).
        const string content = "10 10 50 50 re W n 0 0 100 100 re f";

        // Act
        using var surface = RenderContent(content);

        // Assert: inside the clip rectangle (and the fill), the fill paints.
        Assert.Equal(Black, surface[30, 70]);

        // Assert: inside the fill's own geometry, but outside the clip rectangle, nothing paints.
        Assert.Equal(default, surface[80, 80]);
    }

    /// <summary>
    ///     Proves that a clipping path set inside a <c>q</c> ... <c>Q</c> block does not leak past
    ///     the matching <c>Q</c> (PDF 32000-1 &#xA7;8.4.2: the clipping path is part of the
    ///     graphics state): a second, full-page fill issued after <c>Q</c> paints the entire page,
    ///     proving the earlier clip is no longer active.
    /// </summary>
    [Fact]
    public void PdfDocument_Clipping_SetInsideQQ_DoesNotLeakPastQ()
    {
        // Arrange: a clip is established and consumed entirely inside q ... Q; after Q restores
        // the prior (unclipped) graphics state, a second full-page fill should paint everywhere.
        const string content = "q 10 10 50 50 re W n 0 0 100 100 re f Q 0 0 100 100 re f";

        // Act
        using var surface = RenderContent(content);

        // Assert: a pixel that was outside the q-scoped clip rectangle is nonetheless painted by
        // the second, post-Q fill - proving the clip did not survive the Q.
        Assert.Equal(Black, surface[80, 80]);
    }

    /// <summary>
    ///     Proves that <c>W*</c> interprets the current path for clipping purposes using the
    ///     even-odd rule (PDF 32000-1 &#xA7;8.5.4): two overlapping rectangles clip to their own
    ///     symmetric difference (XOR), leaving a hole where the two rectangles overlap, rather
    ///     than the union <c>W</c> (nonzero winding) would produce for the same geometry.
    /// </summary>
    [Fact]
    public void PdfDocument_Clipping_WStar_UsesEvenOddFillRule()
    {
        // Arrange: rect1 pdf (10,10)-(70,70), rect2 pdf (30,30)-(90,90); their overlap
        // (30,30)-(70,70) has winding 2, folding to a hole under even-odd.
        const string content = "10 10 60 60 re 30 30 60 60 re W* n 0 0 100 100 re f";

        // Act
        using var surface = RenderContent(content);

        // Assert: a pixel in rect1 only (pdf (15,15) -> device (15, 85)) is painted.
        Assert.Equal(Black, surface[15, 85]);

        // Assert: a pixel in the overlap (pdf (50,50) -> device (50, 50)) is a hole - not painted.
        Assert.Equal(default, surface[50, 50]);

        // Assert: a pixel in rect2 only (pdf (80,80) -> device (80, 20)) is painted.
        Assert.Equal(Black, surface[80, 20]);

        // Assert: a pixel outside both rectangles (pdf (95,95) -> device (95, 5)) is not painted.
        Assert.Equal(default, surface[95, 5]);
    }

    /// <summary>
    ///     Proves that two successive <c>W n</c> clips (without any intervening <c>q</c>/<c>Q</c>)
    ///     intersect rather than replace one another (PDF 32000-1 &#xA7;8.5.4: "the new clipping
    ///     path ... shall be the intersection of the current clipping path and the newly
    ///     constructed path"): only the geometric overlap of the two clip rectangles is painted.
    /// </summary>
    [Fact]
    public void PdfDocument_Clipping_NestedWOperators_IntersectRatherThanReplace()
    {
        // Arrange: clip A pdf (10,10)-(80,80), clip B pdf (30,30)-(100,100); their intersection
        // is pdf (30,30)-(80,80) -> device x [30, 80], device y [20, 70].
        const string content = "10 10 70 70 re W n 30 30 70 70 re W n 0 0 100 100 re f";

        // Act
        using var surface = RenderContent(content);

        // Assert: a pixel in the intersection is painted.
        Assert.Equal(Black, surface[50, 50]);

        // Assert: a pixel in clip A only (pdf (15,15) -> device (15, 85)) is not painted.
        Assert.Equal(default, surface[15, 85]);

        // Assert: a pixel in clip B only (pdf (90,90) -> device (90, 10)) is not painted.
        Assert.Equal(default, surface[90, 10]);
    }

    /// <summary>
    ///     Proves that many <c>q re W n ... Q</c> wrapped operations whose clips cover the whole
    ///     page (the pattern emitted by document exporters) render pixel-identically to the same
    ///     operations without any clips, and that a nested partial clip still restricts painting.
    ///     Assertions are on pixel results only.
    /// </summary>
    [Fact]
    public void PdfDocument_Clipping_ManyFullPageRectangleClips_RenderIdenticalToUnclipped()
    {
        // Arrange: 200 wrapped fills at varying positions, half with an exactly page-sized clip
        // and half with a slightly-larger one; the unclipped twin has no clip operators.
        var clipped = new System.Text.StringBuilder();
        var plain = new System.Text.StringBuilder();
        for (var i = 0; i < 200; i++)
        {
            var x = 2 + (i % 20 * 4);
            var y = 2 + (i / 20 * 9);
            var fill = $"{(i % 5) / 4.0:0.00} {(i % 3) / 2.0:0.00} 0.5 rg {x} {y} 3 6 re f ";
            var clip = i % 2 == 0 ? "0 0 100 100 re W n " : "-5 -5 110 110 re W n ";
            clipped.Append("q ").Append(clip).Append(fill).Append("Q ");
            plain.Append(fill);
        }

        // Act
        using var withClips = RenderContent(clipped.ToString());
        using var without = RenderContent(plain.ToString());

        // Assert: identical pixels
        for (var y = 0; y < 100; y++)
        {
            for (var x = 0; x < 100; x++)
            {
                Assert.Equal(without[x, y], withClips[x, y]);
            }
        }

        // Arrange/Act: nested rectangle clips inside a partial clip
        using var nested = RenderContent(
            "q 20 20 60 60 re W n q 0 0 100 100 re W n 10 10 80 80 re W n 0 0 100 100 re f Q Q");

        // Assert: only the partial clip region is painted
        Assert.Equal(Black, nested[50, 50]);
        Assert.Equal(default, nested[10, 50]);
        Assert.Equal(default, nested[50, 90]);
    }

    /// <summary>
    ///     Proves that an active clipping path restricts an image XObject's <c>Do</c> painting
    ///     exactly like it restricts an ordinary fill: the right half of a full-page image
    ///     placement is suppressed by a clip rectangle covering only the left half of the page.
    /// </summary>
    [Fact]
    public void PdfDocument_Clipping_ClipThenImageDo_RestrictsImageToClipRegion()
    {
        // Arrange: the same 2x2 DeviceGray image fixture used by the Images tests, placed across
        // the full page, but clipped to the left half (pdf x [0, 50)) beforehand.
        byte[] raw = [0, 255, 64, 192];
        var compressed = ZlibCompress(raw);

        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 8 /Filter /FlateDecode",
            compressed);

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "0 0 50 100 re W n 100 0 0 100 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: inside the clip (left half), the image's own top-right-quadrant-adjacent pixel
        // still paints its expected sample value.
        AssertNear(new Canvas.Rgba32(0, 0, 0, 255), surface[25, 25]);

        // Assert: outside the clip (right half), the image no longer paints - compare against
        // PdfDocument_Images_DoOperator_DeviceGrayFlateDecode_PlacesExpectedPixels, where this
        // same pixel is opaque white without a clip in effect.
        Assert.Equal(default, surface[75, 25]);
    }

    /// <summary>
    ///     Proves that an active clipping path restricts glyph-fill painting exactly like it
    ///     restricts an ordinary fill: a clip rectangle covering only part of a glyph's own device
    ///     bounding box suppresses the portion of the glyph outside the clip.
    /// </summary>
    [Fact]
    public void PdfDocument_Clipping_ClipThenShowText_RestrictsGlyphToClipRegion()
    {
        // Arrange: same font/glyph geometry as
        // PdfDocument_Text_ShowText_PaintsGlyphAtComposedTextRenderingMatrix (glyph paints device
        // x [7, 15), y [40, 48)), but clipped to pdf x [0, 9) beforehand (device x [0, 9), full
        // page height).
        var fontBytes = BuildEmbeddedFontBytes([(65, 1), (66, 2)]);
        var (resourcesBody, extraObjects) = BuildSimpleTrueTypeFontResources(fontBytes);
        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "0 0 9 100 re W n BT /F1 20 Tf 5 50 Td (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: inside both the glyph and the clip, the glyph paints.
        Assert.NotEqual(default, surface[8, 44]);

        // Assert: inside the glyph's own bounding box, but outside the clip, nothing paints -
        // compare against PdfDocument_Text_ShowText_PaintsGlyphAtComposedTextRenderingMatrix,
        // where this same pixel is painted without a clip in effect.
        Assert.Equal(default, surface[10, 44]);
    }

    /// <summary>
    ///     Proves that a pending <c>W</c> clip survives a tiling-pattern fill of the very same
    ///     path: the pattern cell's own nested content-stream execution (which paints its own
    ///     path(s) via a recursive internal <c>PaintCurrentPath</c> call) must not consume/clear
    ///     the outer, still-pending clip - a later, unrelated full-page fill issued after the
    ///     pattern-filled path remains restricted to the clip rectangle.
    /// </summary>
    /// <remarks>
    ///     Regression test: before isolating <c>_pendingClipFillRule</c> per nested content-stream
    ///     execution, the tile cell's own first path-painting operator would read and clear the
    ///     outer's still-pending clip flag (both nested and outer execution shared the same field)
    ///     and install it onto the tile's own throwaway graphics state instead - which is then
    ///     discarded when the nested execution returns - silently losing the outer clip.
    /// </remarks>
    [Fact]
    public void PdfDocument_Clipping_PendingClipSurvivesTilingPatternFillOfSamePath_RestrictsLaterFill()
    {
        // Arrange: a colored tiling pattern whose own cell content paints a solid fill (its own
        // path-painting operator, with no W of its own). The outer path is both marked as the
        // pending clip (W) and painted with that pattern (scn + f) in the same painting step -
        // exactly per PDF 32000-1 §8.5.4's "next painting operator" pairing. A second, unrelated
        // full-page fill issued afterward should then be restricted to the clip rectangle pdf
        // (10,10)-(90,90) -> device x [10, 90], device y [10, 90] (y flipped: 100 - pdfY).
        var cellContent = "1 0 0 rg 0 0 10 10 re f";
        var patternStream = BuildStreamObjectBody(
            "/PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 10 10] /XStep 10 /YStep 10",
            System.Text.Encoding.ASCII.GetBytes(cellContent));
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "10 10 80 80 re W /Pattern cs /P1 scn f 0 g 0 0 100 100 re f",
            "/Pattern << /P1 5 0 R >>",
            [patternStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: inside the clip rectangle, the second (unrelated) full-page fill's black
        // overwrites the pattern tile's own red.
        Assert.Equal(Black, surface[50, 50]);

        // Assert: outside the clip rectangle, the second full-page fill is suppressed - the clip
        // installed by the pending W survived the pattern-fill painting operator that consumed
        // it, rather than being silently lost to the pattern cell's own nested execution.
        Assert.Equal(default, surface[95, 5]);
    }

    #endregion

    #region Color

    /// <summary>Proves that <c>g</c> sets the fill color to the expected gray RGBA value.</summary>
    [Fact]
    public void PdfDocument_Color_SetGrayFill_SetsExpectedRgbaColor()
    {
        // Arrange: 0.5 gray rounds (round-half-to-even) to byte 128.
        const string content = "0.5 g 10 10 80 80 re f";

        // Act
        using var surface = RenderContent(content);

        // Assert
        Assert.Equal(new Canvas.Rgba32(128, 128, 128, 255), surface[50, 50]);
    }

    /// <summary>Proves that <c>G</c> sets the stroke color to the expected gray RGBA value.</summary>
    [Fact]
    public void PdfDocument_Color_SetGrayStroke_SetsExpectedRgbaColor()
    {
        // Arrange
        const string content = "0.5 G 4 w 10 50 m 90 50 l S";

        // Act
        using var surface = RenderContent(content);

        // Assert
        Assert.Equal(new Canvas.Rgba32(128, 128, 128, 255), surface[50, 50]);
    }

    /// <summary>Proves that <c>rg</c> sets the fill color to the expected RGB value.</summary>
    [Fact]
    public void PdfDocument_Color_SetRgbFill_SetsExpectedRgbaColor()
    {
        // Arrange
        const string content = "1 0 0 rg 10 10 80 80 re f";

        // Act
        using var surface = RenderContent(content);

        // Assert
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[50, 50]);
    }

    /// <summary>Proves that <c>RG</c> sets the stroke color to the expected RGB value.</summary>
    [Fact]
    public void PdfDocument_Color_SetRgbStroke_SetsExpectedRgbaColor()
    {
        // Arrange
        const string content = "0 1 0 RG 4 w 10 50 m 90 50 l S";

        // Act
        using var surface = RenderContent(content);

        // Assert
        Assert.Equal(new Canvas.Rgba32(0, 255, 0, 255), surface[50, 50]);
    }

    /// <summary>Proves that <c>k</c> converts CMYK to the expected RGB fill color.</summary>
    [Fact]
    public void PdfDocument_Color_SetCmykFill_ConvertsToExpectedRgbaColor()
    {
        // Arrange: C=0 M=1 Y=1 K=0 -> R=255*(1-0)*(1-0)=255, G=255*(1-1)*(1-0)=0, B=255*(1-1)*(1-0)=0 (red).
        const string content = "0 1 1 0 k 10 10 80 80 re f";

        // Act
        using var surface = RenderContent(content);

        // Assert
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[50, 50]);
    }

    /// <summary>Proves that <c>K</c> converts CMYK to the expected RGB stroke color.</summary>
    [Fact]
    public void PdfDocument_Color_SetCmykStroke_ConvertsToExpectedRgbaColor()
    {
        // Arrange: C=1 M=0 Y=0 K=0 -> R=0, G=255, B=255 (cyan).
        const string content = "1 0 0 0 K 4 w 10 50 m 90 50 l S";

        // Act
        using var surface = RenderContent(content);

        // Assert
        Assert.Equal(new Canvas.Rgba32(0, 255, 255, 255), surface[50, 50]);
    }

    /// <summary>Proves that color-component values outside <c>[0, 1]</c> are clamped, not rejected.</summary>
    [Theory]
    [InlineData("-1 2 -0.5 rg 10 10 80 80 re f", 0, 255, 0)]
    [InlineData("2 -1 -1 rg 10 10 80 80 re f", 255, 0, 0)]
    public void PdfDocument_Color_ComponentValuesOutsideZeroToOne_AreClamped(string content, byte r, byte g, byte b)
    {
        // Act
        using var surface = RenderContent(content);

        // Assert
        Assert.Equal(new Canvas.Rgba32(r, g, b, 255), surface[50, 50]);
    }

    /// <summary>
    ///     Proves that a device color or color operator with too few operands, or a device color operator with a
    ///     non-numeric operand, is ignored (the paint that follows keeps the prior color) and that PdfKit's
    ///     operand-mismatch issue is recorded in the content issues; the render does not throw. (Surplus operands
    ///     are not part of this guarantee: PdfKit applies, for example, <c>0.5 0.5 g</c>.)
    /// </summary>
    [Theory]
    [InlineData(" g", false)]
    [InlineData(" G", true)]
    [InlineData("1 0 rg", false)]
    [InlineData("1 0 RG", true)]
    [InlineData("1 0 0 k", false)]
    [InlineData("1 0 0 K", true)]
    [InlineData(" cs", false)]
    [InlineData(" CS", true)]
    [InlineData(" sc", false)]
    [InlineData(" SC", true)]
    [InlineData(" scn", false)]
    [InlineData(" SCN", true)]
    [InlineData("/A g", false)]
    [InlineData("/A G", true)]
    [InlineData("(a) 0 0 rg", false)]
    [InlineData("(a) 0 0 RG", true)]
    [InlineData("1 /B 0 0 k", false)]
    [InlineData("1 /B 0 0 K", true)]
    public void PdfDocument_Color_TooFewOrNonNumericOperands_AreIgnoredAndReported(string malformed, bool stroke)
    {
        // Arrange: set a known blue fill (or stroke) color, then the malformed operator, then paint
        var content = stroke
            ? $"0 0 1 RG 10 w {malformed} 10 50 m 90 50 l S"
            : $"0 0 1 rg {malformed} 20 20 60 60 re f";
        var bytes = BuildSinglePagePdf(100, 100, content);

        // Act
        using var stream = new MemoryStream(bytes);
        using var document = PdfDocument.Open(stream);
        using var surface = document.Render(0, 100, 100, Transparent);

        // Assert: the operator was ignored, so the paint keeps the prior color, and the mismatch was reported
        Assert.Equal(new Canvas.Rgba32(0, 0, 255, 255), surface[50, 50]);
        Assert.Contains(document.ContentIssues, issue => issue.Kind == DemaConsulting.PdfKit.PdfContentIssueKind.OperandMismatch);
    }

    /// <summary>
    ///     Proves that content with more malformed arrays than PdfKit's content parser attempts (a stream of array
    ///     openers that never close) is tolerated like any other malformed content, not treated as an exhausted
    ///     limit: PdfKit stops attempting containers after a fixed number of failures and reads the rest as plain
    ///     tokens, reports a syntax-error issue that carries no limit code, and the operators after the openers
    ///     are still drawn, so the render neither throws nor loses the paint.
    /// </summary>
    [Fact]
    public void PdfDocument_Render_ManyMalformedArrayOpeners_ReportsSyntaxIssueAndStillPaints()
    {
        // Arrange: far more unclosed array openers than the parser attempts, then a green square
        var content = new string('[', 20_000) + " 0 1 0 rg 20 20 60 60 re f";
        var bytes = BuildSinglePagePdf(100, 100, content);

        // Act
        using var stream = new MemoryStream(bytes);
        using var document = PdfDocument.Open(stream);
        using var surface = document.Render(0, 100, 100, Transparent);

        // Assert: the paint after the openers is drawn, and PdfKit reports exactly one issue that it stopped
        // attempting containers, a syntax issue that carries none of the three codes this unit fails closed on
        Assert.Equal(new Canvas.Rgba32(0, 255, 0, 255), surface[50, 50]);
        var stopped = Assert.Single(
            document.ContentIssues,
            issue => issue.Message.Contains("arrays or dictionaries are malformed", StringComparison.Ordinal));
        Assert.Equal(DemaConsulting.PdfKit.PdfContentIssueKind.SyntaxError, stopped.Kind);
        Assert.DoesNotContain(
            document.ContentIssues,
            issue => issue.Code is DemaConsulting.PdfKit.PdfErrorCodes.LimitExceeded
                or DemaConsulting.PdfKit.PdfErrorCodes.LimitDecodedSize
                or DemaConsulting.PdfKit.PdfErrorCodes.LimitNestingDepth);
    }

    /// <summary>Proves that <c>cs</c> accepts the three device color-space names and resets the fill color to black.</summary>
    [Theory]
    [InlineData("DeviceGray")]
    [InlineData("DeviceRGB")]
    [InlineData("DeviceCMYK")]
    public void PdfDocument_Color_SetColorSpaceFill_DeviceNames_ResetsColorToBlack(string colorSpaceName)
    {
        // Arrange: paint red first, then switch color space (resetting to black), then fill.
        var content = $"1 0 0 rg 10 10 40 80 re f /{colorSpaceName} cs 60 10 20 80 re f";

        // Act
        using var surface = RenderContent(content);

        // Assert
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[20, 50]);
        Assert.Equal(Black, surface[70, 50]);
    }

    /// <summary>Proves that <c>CS</c> accepts the three device color-space names and resets the stroke color to black.</summary>
    [Theory]
    [InlineData("DeviceGray")]
    [InlineData("DeviceRGB")]
    [InlineData("DeviceCMYK")]
    public void PdfDocument_Color_SetColorSpaceStroke_DeviceNames_ResetsColorToBlack(string colorSpaceName)
    {
        // Arrange: stroke red first, then switch stroke color space (resetting to black), then stroke again.
        var content = $"1 0 0 RG 4 w 10 30 m 90 30 l S /{colorSpaceName} CS 10 70 m 90 70 l S";

        // Act
        using var surface = RenderContent(content);

        // Assert: PDF y-up user space flips to device y-down, so user y=30 -> device y=70, and
        // user y=70 -> device y=30.
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[50, 70]);
        Assert.Equal(Black, surface[50, 30]);
    }

    /// <summary>Proves that <c>sc</c> paints using the current fill color space's component count.</summary>
    [Fact]
    public void PdfDocument_Color_SetColorFillUsingCurrentColorSpace_Sc_PaintsExpectedColor()
    {
        // Arrange: switch to DeviceRGB (resets to black), then 'sc' with 3 components.
        const string content = "/DeviceRGB cs 0 0 1 sc 10 10 80 80 re f";

        // Act
        using var surface = RenderContent(content);

        // Assert
        Assert.Equal(new Canvas.Rgba32(0, 0, 255, 255), surface[50, 50]);
    }

    /// <summary>Proves that <c>SC</c> paints using the current stroke color space's component count.</summary>
    [Fact]
    public void PdfDocument_Color_SetColorStrokeUsingCurrentColorSpace_SC_PaintsExpectedColor()
    {
        // Arrange
        const string content = "/DeviceRGB CS 0 0 1 SC 4 w 10 50 m 90 50 l S";

        // Act
        using var surface = RenderContent(content);

        // Assert
        Assert.Equal(new Canvas.Rgba32(0, 0, 255, 255), surface[50, 50]);
    }

    /// <summary>
    ///     Proves that <c>/Pattern cs</c> alone (no base color space) resolves without throwing -
    ///     a smoke test against the new <c>cs</c> <c>/Pattern</c> handling.
    /// </summary>
    [Fact]
    public void PdfDocument_Color_PatternColorSpace_Cs_ResolvesToPatternFamily()
    {
        // Arrange
        const string content = "/Pattern cs";

        // Act & Assert: no exception.
        using var surface = RenderContent(content);
        Assert.NotNull(surface);
    }

    /// <summary>
    ///     Proves that <c>/CS0 cs</c> naming a <c>[/Pattern /DeviceRGB]</c> array form declared in
    ///     <c>/Resources/ColorSpace</c> (an array form declaring an underlying tint base) parses,
    ///     and that a declared shading pattern selected afterward via <c>scn</c> (with the 3
    ///     leading numeric operands this implementation's <c>ResolvePatternOperand</c> requires
    ///     whenever the color space declares an underlying base - regardless of whether the
    ///     resolved pattern turns out to be a shading or tiling pattern) paints its own
    ///     tint-independent shading color. (An inline array is not itself a legal <c>cs</c>
    ///     operand - PDF content streams only allow a <c>Name</c> operand there, resolved against
    ///     <c>/Resources/ColorSpace</c>.)
    /// </summary>
    [Fact]
    public void PdfDocument_Color_PatternColorSpace_ArrayWithBase_ResolvesPatternBase()
    {
        // Arrange: an uncolored (/PaintType 2) tiling pattern selected against a /Pattern color
        // space with an underlying /DeviceRGB base - the base is only actually consulted for an
        // uncolored tiling pattern (see ResolvePatternOperand's own remarks: a shading pattern or
        // a colored tiling pattern takes 0 leading operands regardless of the declared base).
        var cellContent = "0 0 0 rg 0 0 10 10 re f";
        var patternStream = BuildStreamObjectBody(
            "/PatternType 1 /PaintType 2 /TilingType 1 /BBox [0 0 10 10] /XStep 10 /YStep 10",
            System.Text.Encoding.ASCII.GetBytes(cellContent));
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/CS0 cs 0 1 0 /P1 scn 10 10 80 80 re f",
            "/ColorSpace << /CS0 [/Pattern /DeviceRGB] >> /Pattern << /P1 5 0 R >>",
            [patternStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: the supplied (0, 1, 0) tint (green) is resolved via the declared /DeviceRGB
        // base and applied to the uncolored tile's painted pixels.
        Assert.Equal(new Canvas.Rgba32(0, 255, 0, 255), surface[50, 50]);
    }

    /// <summary>
    ///     Proves that painting after <c>/CS0 cs</c> naming a <c>[/Pattern /DeviceRGB /DeviceGray]</c> array
    ///     (3 array elements) declared in <c>/Resources/ColorSpace</c> paints nothing and notes the unsupported
    ///     feature <c>pdf-colorspace-Pattern</c> (a color space is resolved when it is first painted with).
    /// </summary>
    [Fact]
    public void PdfDocument_Color_PatternColorSpace_TooManyArrayElements_SkipsPaintAndNotesUnsupportedFeature()
    {
        // Arrange
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/CS0 cs 0 0 10 10 re f",
            "/ColorSpace << /CS0 [/Pattern /DeviceRGB /DeviceGray] >>",
            []);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-colorspace-Pattern", outcome.FirstCode);
        Assert.Equal(ImageSources.ImageDiagnosticSeverity.Unsupported, outcome.FirstSeverity);
    }

    /// <summary>
    ///     Proves that painting after <c>/CS0 cs</c> naming a nested <c>[/Pattern /Pattern]</c> array (a
    ///     <c>/Pattern</c> color space whose own declared base is itself another <c>/Pattern</c>
    ///     color space) declared in <c>/Resources/ColorSpace</c> paints nothing and notes the unsupported feature
    ///     <c>pdf-colorspace-Pattern-nested</c>. The nesting is rejected when the color space is
    ///     resolved (inside <c>ResolvePatternColorSpace</c>), and the page is still rendered.
    /// </summary>
    [Fact]
    public void PdfDocument_Color_PatternColorSpace_NestedPatternBase_SkipsPaintAndNotesUnsupportedFeature()
    {
        // Arrange: a /Pattern color space array whose own 2nd element is itself a /Pattern array.
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/CS0 cs 0 0 10 10 re f",
            "/ColorSpace << /CS0 [/Pattern /Pattern] >>",
            []);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-colorspace-Pattern-nested", outcome.FirstCode);
        Assert.Equal(ImageSources.ImageDiagnosticSeverity.Unsupported, outcome.FirstSeverity);
    }

    /// <summary>Proves that <c>/P1 scn</c> (colored pattern operand, name alone, no base space) resolves a declared pattern successfully.</summary>
    [Fact]
    public void PdfDocument_Color_Scn_ColoredPatternOperand_NameAlone_ResolvesPattern()
    {
        // Arrange: a flat shading pattern selected with no leading numeric operands (/Pattern cs
        // declares no underlying base, so 0 numeric operands are expected before the name).
        // Object numbering: 5 = patternDict, 6 = shadingDict, 7 = functionStream.
        var patternDict = "<< /PatternType 2 /Shading 6 0 R >>"u8.ToArray();
        var shadingDict = "<< /ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 100 0] /Function 7 0 R >>"u8.ToArray();
        var functionStream = BuildStreamObjectBody(
            "/FunctionType 2 /Domain [0 1] /C0 [1 0 0] /C1 [1 0 0] /N 1", []);
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/Pattern cs /P1 scn 10 10 80 80 re f",
            "/Pattern << /P1 5 0 R >>",
            [patternDict, shadingDict, functionStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[50, 50]);
    }

    /// <summary>
    ///     Proves that <c>scn</c> selecting a <em>colored</em> (<c>/PaintType 1</c>) tiling
    ///     pattern with name alone (no leading tint operands) succeeds even when the active
    ///     color space was declared with an underlying <c>/DeviceRGB</c> base - a common
    ///     real-world PDF producer pattern (declaring <c>[/Pattern baseSpace]</c> regardless of
    ///     the referenced pattern's own <c>/PaintType</c>) that every mainstream viewer
    ///     tolerates, since a colored pattern never actually needs a tint - regression test for
    ///     a corpus-observed failure.
    /// </summary>
    [Fact]
    public void PdfDocument_Color_Scn_ColoredPatternOperand_DeclaredBaseIgnored_ResolvesPattern()
    {
        // Arrange: /CS0 declares [/Pattern /DeviceRGB], but /P1 is a colored (/PaintType 1)
        // tiling pattern - 'scn' supplies only the pattern name, no leading tint components.
        var cellContent = "1 0 0 rg 0 0 10 10 re f";
        var patternStream = BuildStreamObjectBody(
            "/PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 10 10] /XStep 10 /YStep 10",
            System.Text.Encoding.ASCII.GetBytes(cellContent));
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/CS0 cs /P1 scn 10 10 80 80 re f",
            "/ColorSpace << /CS0 [/Pattern /DeviceRGB] >> /Pattern << /P1 5 0 R >>",
            [patternStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: the colored tile's own declared red paints through, unaffected by the
        // declared-but-unused /DeviceRGB base.
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[50, 50]);
    }

    /// <summary>Proves that an uncolored-pattern <c>scn</c> operand with the wrong leading numeric-operand count is tolerated (PdfKit ignores the operator and reports an issue): the page renders without throwing.</summary>
    [Fact]
    public void PdfDocument_Color_Scn_UncoloredPatternOperand_WrongComponentCount_IsTolerated()
    {
        // Arrange: base space /DeviceRGB requires 3 numeric operands before the pattern name,
        // but only 2 are supplied. The base is declared via a named /CS0 color-space resource
        // (an inline array is not itself a legal 'cs' operand).
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/CS0 cs 0.5 0.5 /P1 scn 0 0 10 10 re f",
            "/ColorSpace << /CS0 [/Pattern /DeviceRGB] >> /Pattern << /P1 5 0 R >>",
            [BuildStreamObjectBody("/PatternType 1 /PaintType 2 /BBox [0 0 10 10] /XStep 10 /YStep 10", [])]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert
        Assert.Equal(100, surface.Width);
    }

    /// <summary>Proves that a <c>scn</c> operand against a <c>/Pattern</c> color space with no trailing <c>Name</c> operand is tolerated: the page renders without throwing.</summary>
    [Fact]
    public void PdfDocument_Color_Scn_PatternOperand_MissingTrailingName_IsTolerated()
    {
        // Arrange
        const string content = "/Pattern cs 1 scn 20 20 60 60 re f";

        // Act
        using var surface = RenderContent(content);

        // Assert
        Assert.Equal(100, surface.Width);
    }

    /// <summary>Proves that selecting an undeclared pattern name via <c>scn</c> is tolerated (PdfKit reports a missing resource): the page renders without throwing and the fill paints nothing.</summary>
    [Fact]
    public void PdfDocument_Color_Scn_PatternOperand_UndeclaredPatternName_PaintsNothing()
    {
        // Arrange: /Pattern resource dictionary exists but does not declare /P0.
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/Pattern cs /P0 scn 20 20 60 60 re f",
            "/Pattern << >>",
            []);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert
        Assert.Equal(default, surface[50, 50]);
    }

    /// <summary>Proves that painting with an unsupported <c>/PatternType</c> (regression guard: only 1/2 are supported) paints nothing and notes the unsupported feature <c>pdf-pattern-type-{n}</c>, rather than failing the page.</summary>
    [Fact]
    public void PdfDocument_Color_Scn_PatternOperand_UnsupportedPatternType_SkipsFillAndNotesUnsupportedFeature()
    {
        // Arrange
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/Pattern cs /P1 scn 20 20 60 60 re f",
            "/Pattern << /P1 5 0 R >>",
            ["<< /PatternType 3 >>"u8.ToArray()]);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-pattern-type-3", outcome.FirstCode);
        Assert.Equal(ImageSources.ImageDiagnosticSeverity.Unsupported, outcome.FirstSeverity);
    }

    /// <summary>Proves that <c>cs</c> naming a color space that is not declared in <c>/Resources/ColorSpace</c> is tolerated (PdfKit reports a missing resource): the render completes and a later paint is still drawn.</summary>
    [Fact]
    public void PdfDocument_Color_UndeclaredColorSpaceName_IsTolerated()
    {
        // Arrange: no /ColorSpace resource declares /Nope; a rectangle painted afterwards sets its own color.
        const string content = "/Nope cs 0 0 10 10 re f 1 0 0 rg 40 40 20 20 re f";

        // Act
        using var surface = RenderContent(content);

        // Assert: the later red rectangle is painted (user y 40-60 is device y 40-60).
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[50, 50]);
    }

    /// <summary>Proves that painting with an unsupported named color space (resolved via <c>/Resources/ColorSpace</c>) after <c>cs</c> paints nothing and notes an unsupported feature, rather than failing the page.</summary>
    [Theory]
    [InlineData("[/Bogus /Spot]")]
    [InlineData("[/ICCBased 4 0 R]")]
    public void PdfDocument_Color_UnsupportedNamedColorSpace_SkipsPaintAndNotesUnsupportedFeature(string colorSpaceArray)
    {
        // Arrange: an unknown color-space family, and an /ICCBased stream with neither a usable
        // /N nor /Alternate (object 4 is the page content stream).
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/CS0 cs 0 0 10 10 re f",
            $"/ColorSpace << /CS0 {colorSpaceArray} >>",
            []);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.NotEmpty(outcome.Notes);
    }

    /// <summary>
    ///     Proves that a color-space name that resolves back to itself (directly, or via a cycle
    ///     of several names) paints nothing and notes malformed data when painted with, instead of recursing until
    ///     the process' call stack is exhausted (a regression test for a real-world malformed PDF
    ///     that crashed the whole process with an unrecoverable <see cref="StackOverflowException"/>) and instead of
    ///     failing the page.
    /// </summary>
    [Theory]
    [InlineData("/ColorSpace << /CS0 /CS0 >>")]
    [InlineData("/ColorSpace << /CS0 /CS1 /CS1 /CS0 >>")]
    public void PdfDocument_Color_SelfReferentialNamedColorSpace_SkipsPaintAndNotesMalformedData(string colorSpaceDictionary)
    {
        // Arrange
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/CS0 cs 0 0 10 10 re f",
            colorSpaceDictionary,
            []);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-color-space-malformed", outcome.FirstCode);
    }

    /// <summary>Proves that an <c>/ICCBased</c> color space with <c>/N 3</c> (and no <c>/Alternate</c>) resolves/paints identically to <c>DeviceRGB</c>.</summary>
    [Fact]
    public void PdfDocument_Color_IccBasedN3_ResolvesAsDeviceRgb()
    {
        // Arrange: object 5 is an ICC profile stream declaring only /N 3 (no /Alternate).
        var iccStream = BuildStreamObjectBody("/N 3", [0x00]);
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/CS0 cs 0 0 1 scn 10 10 80 80 re f",
            "/ColorSpace << /CS0 [/ICCBased 5 0 R] >>",
            [iccStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: 3 operands were accepted (/N 3 implies DeviceRGB's component count) and the
        // fill painted blue, exactly like DeviceRGB would.
        Assert.Equal(new Canvas.Rgba32(0, 0, 255, 255), surface[50, 50]);
    }

    /// <summary>
    ///     Proves that a <c>[/CalRGB dict]</c> color space is converted through its
    ///     <c>/WhitePoint</c>/<c>/Gamma</c>/<c>/Matrix</c> (no longer ignored as <c>DeviceRGB</c>):
    ///     a non-trivial space paints a color different from the same operands in <c>DeviceRGB</c>.
    /// </summary>
    [Fact]
    public void PdfDocument_Color_CalRgbColorSpace_AppliesCalibration()
    {
        // Arrange: a /CalRGB color space declaring a non-trivial /WhitePoint/Gamma/Matrix.
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/CS0 cs 0 0 1 scn 10 10 80 80 re f",
            "/ColorSpace << /CS0 [/CalRGB << /WhitePoint [0.9505 1.0 1.089] " +
            "/Gamma [2.2 2.2 2.2] /Matrix [0.41 0.21 0.019 0.36 0.72 0.12 0.18 0.07 0.95] >>] >>",
            []);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: 3 operands were accepted and the fill is a blue-dominant color that is not
        // identical to the DeviceRGB result (the matrix is not exactly the sRGB primaries).
        var pixel = surface[50, 50];
        Assert.True(pixel.B > 200 && pixel.R < 60);
        Assert.NotEqual(new Canvas.Rgba32(0, 0, 255, 255), pixel);
    }

    /// <summary>Proves that an <c>/ICCBased</c> color space prefers a present, supported <c>/Alternate</c> over its own <c>/N</c> when their component counts agree.</summary>
    [Fact]
    public void PdfDocument_Color_IccBasedWithAlternate_PrefersAlternateOverN()
    {
        // Arrange: object 5 declares /N 3 and /Alternate /DeviceRGB (3 components, agreeing). A
        // 3-operand 'scn' paints red through the alternate; a mismatching /Alternate is covered by
        // the /N-authoritative test in PdfDocumentColorSpaceTests.
        var iccStream = BuildStreamObjectBody("/N 3 /Alternate /DeviceRGB", [0x00]);
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/CS0 cs 1 0 0 scn 10 10 80 80 re f",
            "/ColorSpace << /CS0 [/ICCBased 5 0 R] >>",
            [iccStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[50, 50]);
    }

    /// <summary>Proves that painting with an <c>/ICCBased</c> color space with an unsupported <c>/N</c> and no usable <c>/Alternate</c> paints nothing and notes an unsupported feature, rather than failing the page.</summary>
    [Fact]
    public void PdfDocument_Color_IccBasedUnsupportedN_SkipsPaintAndNotesUnsupportedFeature()
    {
        // Arrange: object 5 declares /N 2, which maps to no device color space, and no /Alternate.
        var iccStream = BuildStreamObjectBody("/N 2", [0x00]);
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/CS0 cs 0 0 10 10 re f",
            "/ColorSpace << /CS0 [/ICCBased 5 0 R] >>",
            [iccStream]);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert: the color space cannot be read and no color was set, so there is nothing to paint with
        Assert.True(outcome.IsBlank);
        Assert.Equal(ImageSources.ImageDiagnosticSeverity.Unsupported, outcome.FirstSeverity);
    }

    /// <summary>Proves that an <c>/Indexed</c> color space selected via <c>scn</c> paints the expected palette entry.</summary>
    [Fact]
    public void PdfDocument_Color_IndexedColorSpace_Scn_PaintsExpectedPaletteColor()
    {
        // Arrange: a 2-entry (Hival = 1) DeviceRGB palette: index 0 = red, index 1 = green.
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/CS0 cs 1 scn 10 10 80 80 re f",
            "/ColorSpace << /CS0 [/Indexed /DeviceRGB 1 <FF000000FF00>] >>",
            []);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: index 1 selects the green palette entry.
        Assert.Equal(new Canvas.Rgba32(0, 255, 0, 255), surface[50, 50]);
    }

    /// <summary>Proves that an <c>/Indexed</c> color space clamps an out-of-range index to the highest valid palette entry instead of throwing.</summary>
    [Fact]
    public void PdfDocument_Color_IndexedColorSpace_OutOfRangeIndex_ClampsToHighestPaletteEntry()
    {
        // Arrange: same 2-entry (Hival = 1) palette as above, but 'scn' selects index 5.
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/CS0 cs 5 scn 10 10 80 80 re f",
            "/ColorSpace << /CS0 [/Indexed /DeviceRGB 1 <FF000000FF00>] >>",
            []);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: index 5 clamps to Hival (1), the highest valid (green) palette entry.
        Assert.Equal(new Canvas.Rgba32(0, 255, 0, 255), surface[50, 50]);
    }

    /// <summary>Proves that painting with an <c>/Indexed</c> color space whose base color space is itself unsupported paints nothing and notes an unsupported feature, rather than failing the page.</summary>
    [Fact]
    public void PdfDocument_Color_IndexedColorSpace_UnsupportedBase_SkipsPaintAndNotesUnsupportedFeature()
    {
        // Arrange: the base color space (an unknown family) is unsupported, and is rejected before the
        // /Hival/lookup table are ever consulted.
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/CS0 cs 0 0 10 10 re f",
            "/ColorSpace << /CS0 [/Indexed [/Bogus /Spot] 1 <00>] >>",
            []);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-colorspace-Bogus", outcome.FirstCode);
        Assert.Equal(ImageSources.ImageDiagnosticSeverity.Unsupported, outcome.FirstSeverity);
    }

    /// <summary>Proves that painting with an <c>/Indexed</c> color space whose <c>/Hival</c> exceeds the spec's 8-bit index maximum (255) paints nothing and notes malformed data, rather than silently corrupting the palette-length validation via <c>int</c> overflow or failing the page.</summary>
    [Fact]
    public void PdfDocument_Color_IndexedColorSpace_HivalExceeds255_SkipsPaintAndNotesMalformedData()
    {
        // Arrange: /Hival 999999999 is far outside the 8-bit index range (0-255) /Hival must stay
        // within per the PDF specification.
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/CS0 cs 0 0 10 10 re f",
            "/ColorSpace << /CS0 [/Indexed /DeviceRGB 999999999 <00>] >>",
            []);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-color-space-malformed", outcome.FirstCode);
        Assert.Equal(ImageSources.ImageDiagnosticSeverity.Warning, outcome.FirstSeverity);
    }

    #endregion

    #region Filters

    /// <summary>Proves that a <c>FlateDecode</c>+PNG-predictor image XObject decodes the expected raw pixels.</summary>
    [Fact]
    public void PdfDocument_Images_FlateDecodePngPredictor_DecodesExpectedPixels()
    {
        // Arrange: a 2x2 DeviceRGB image, PNG predictor 15 (adaptive). Row 0 uses filter type 0
        // (None): raw pixels (255,0,0) (0,255,0). Row 1 uses filter type 2 (Up): stored as the
        // difference from row 0, encoding raw pixels (0,0,255) (255,255,0).
        byte[] row0 = [0, 255, 0, 0, 0, 255, 0];
        byte[] row1raw = [0, 0, 255, 255, 255, 0];
        var row1Filtered = new byte[row1raw.Length];
        for (var i = 0; i < row1raw.Length; i++)
        {
            row1Filtered[i] = (byte)(row1raw[i] - row0[i + 1]);
        }

        var rawRows = new List<byte>();
        rawRows.AddRange(row0);
        rawRows.Add(2); // filter type: Up
        rawRows.AddRange(row1Filtered);
        var compressed = ZlibCompress([.. rawRows]);

        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceRGB /BitsPerComponent 8 "
            + "/Filter /FlateDecode /DecodeParms << /Predictor 15 /Colors 3 /BitsPerComponent 8 /Columns 2 >>",
            compressed);

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "100 0 0 100 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: row 0 (top of unit square) -> device top half; row 1 -> device bottom half.
        AssertNear(new Canvas.Rgba32(255, 0, 0, 255), surface[25, 25]);
        AssertNear(new Canvas.Rgba32(0, 255, 0, 255), surface[75, 25]);
        AssertNear(new Canvas.Rgba32(0, 0, 255, 255), surface[25, 75]);
        AssertNear(new Canvas.Rgba32(255, 255, 0, 255), surface[75, 75]);
    }

    /// <summary>
    ///     Proves that a <c>FlateDecode</c>+PNG fixed-predictor (<c>/Predictor 12</c>, "Up")
    ///     image XObject decodes correctly: per ISO 32000-1 §7.4.4.4 every PNG predictor value
    ///     (<c>10</c>-<c>15</c>), not just the adaptive <c>15</c>, prefixes each row with a
    ///     filter-type tag byte, so a row is <c>1 + /Columns * /Colors * /BitsPerComponent / 8</c>
    ///     bytes.
    /// </summary>
    [Fact]
    public void PdfDocument_Images_FlateDecodePngFixedPredictor_DecodesExpectedPixels()
    {
        // Arrange: a 2x2 DeviceGray image. Row 0 raw: (10, 200); "Up" filtered against an
        // implicit all-zero previous row leaves it unchanged. Row 1 raw: (50, 90); "Up" filtered
        // against row 0 stores the difference. Each row is prefixed by its filter-type tag byte (2 = Up).
        byte[] row0Raw = [10, 200];
        byte[] row1Raw = [50, 90];
        byte[] row0Filtered = [.. row0Raw];
        var row1Filtered = new byte[] { (byte)(row1Raw[0] - row0Raw[0]), (byte)(row1Raw[1] - row0Raw[1]) };
        var rawRows = new List<byte> { 2 };
        rawRows.AddRange(row0Filtered);
        rawRows.Add(2);
        rawRows.AddRange(row1Filtered);
        var compressed = ZlibCompress([.. rawRows]);

        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 8 "
            + "/Filter /FlateDecode /DecodeParms << /Predictor 12 /Colors 1 /BitsPerComponent 8 /Columns 2 >>",
            compressed);

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "100 0 0 100 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: row 0 (top of unit square) -> device top half; row 1 -> device bottom half.
        AssertNear(new Canvas.Rgba32(10, 10, 10, 255), surface[25, 25]);
        AssertNear(new Canvas.Rgba32(200, 200, 200, 255), surface[75, 25]);
        AssertNear(new Canvas.Rgba32(50, 50, 50, 255), surface[25, 75]);
        AssertNear(new Canvas.Rgba32(90, 90, 90, 255), surface[75, 75]);
    }

    /// <summary>
    ///     Proves that the per-row filter-type tag byte, not the declared <c>/Predictor</c> value, selects
    ///     the filter: a stream declaring <c>/Predictor 10</c> ("None") whose rows are tagged with
    ///     different filter types (None, Sub, Up, Average, Paeth) still decodes to the expected pixels,
    ///     as ISO 32000-1 §7.4.4.4 says the value only records the encoder's choice.
    /// </summary>
    [Fact]
    public void PdfDocument_Images_FlateDecodePngFixedPredictor_RowTagOverridesDeclaredPredictor()
    {
        // Arrange: a 2x5 DeviceGray image (bpp = 1); each row is filtered with a different
        // PNG filter type from its raw pixels and prefixed with that type's tag byte.
        byte[][] raw = [[10, 200], [30, 40], [50, 90], [60, 70], [80, 20]];
        // Row 0: None
        List<byte> rawRows = [0, .. raw[0]];

        // Row 1: Sub (difference from the left neighbor)
        rawRows.Add(1);
        rawRows.Add(raw[1][0]);
        rawRows.Add((byte)(raw[1][1] - raw[1][0]));

        // Row 2: Up (difference from the row above)
        rawRows.Add(2);
        rawRows.Add((byte)(raw[2][0] - raw[1][0]));
        rawRows.Add((byte)(raw[2][1] - raw[1][1]));

        // Row 3: Average of left and up (floor)
        rawRows.Add(3);
        rawRows.Add((byte)(raw[3][0] - ((0 + raw[2][0]) / 2)));
        rawRows.Add((byte)(raw[3][1] - ((raw[3][0] + raw[2][1]) / 2)));

        // Row 4: Paeth
        rawRows.Add(4);
        rawRows.Add((byte)(raw[4][0] - PaethPredictor(0, raw[3][0], 0)));
        rawRows.Add((byte)(raw[4][1] - PaethPredictor(raw[4][0], raw[3][1], raw[3][0])));

        var compressed = ZlibCompress([.. rawRows]);
        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 2 /Height 5 /ColorSpace /DeviceGray /BitsPerComponent 8 "
            + "/Filter /FlateDecode /DecodeParms << /Predictor 10 /Colors 1 /BitsPerComponent 8 /Columns 2 >>",
            compressed);

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "100 0 0 100 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: each of the five rows (20 device pixels tall) decodes to its raw pixels
        for (var row = 0; row < raw.Length; row++)
        {
            var y = (row * 20) + 10;
            AssertNear(new Canvas.Rgba32(raw[row][0], raw[row][0], raw[row][0], 255), surface[25, y]);
            AssertNear(new Canvas.Rgba32(raw[row][1], raw[row][1], raw[row][1], 255), surface[75, y]);
        }
    }

    /// <summary>
    ///     Proves that the PNG predictor's bytes-per-pixel is rounded up (ISO 32000-1 §7.4.4.4): a
    ///     4-bit three-component (<c>12</c> bits per pixel) "Sub" image uses a two-byte pixel step, not
    ///     the one-byte step a floor division would give.
    /// </summary>
    [Fact]
    public void PdfDocument_Images_FlateDecodePngFixedPredictor_SubByteMultiComponent_RoundsBytesPerPixelUp()
    {
        // Arrange: a 2x1 4-bit DeviceRGB image (row = 3 bytes, bytes per pixel = 2). Pixel 0 is
        // red (F,0,0) and pixel 1 is green (0,F,0), so the raw row is F0 00 F0. "Sub" with a
        // two-byte step encodes it as F0 00 (F0 - F0): only the third byte differs from the raw row.
        var compressed = ZlibCompress([1, 0xF0, 0x00, 0x00]);
        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 2 /Height 1 /ColorSpace /DeviceRGB /BitsPerComponent 4 "
            + "/Filter /FlateDecode /DecodeParms << /Predictor 11 /Colors 3 /BitsPerComponent 4 /Columns 2 >>",
            compressed);

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "100 0 0 100 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert
        AssertNear(new Canvas.Rgba32(255, 0, 0, 255), surface[25, 50]);
        AssertNear(new Canvas.Rgba32(0, 255, 0, 255), surface[75, 50]);
    }

    /// <summary>
    ///     Proves that a 1-bit gray "Sub" PNG-predictor image (a row narrower than one byte per pixel,
    ///     so the pixel step is the one-byte minimum) decodes to the expected pixels.
    /// </summary>
    [Fact]
    public void PdfDocument_Images_FlateDecodePngFixedPredictor_OneBitGray_DecodesExpectedPixels()
    {
        // Arrange: a 2x1 1-bit DeviceGray image; raw row 10------ (0x80) - "Sub" with a one-byte step
        // against an implicit zero left neighbor leaves the single byte unchanged.
        var compressed = ZlibCompress([1, 0x80]);
        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 2 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 1 "
            + "/Filter /FlateDecode /DecodeParms << /Predictor 11 /Colors 1 /BitsPerComponent 1 /Columns 2 >>",
            compressed);

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "100 0 0 100 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert
        AssertNear(new Canvas.Rgba32(255, 255, 255, 255), surface[25, 50]);
        AssertNear(new Canvas.Rgba32(0, 0, 0, 255), surface[75, 50]);
    }

    /// <summary>
    ///     Proves that a 16-bit gray "Sub" PNG-predictor image uses the two-byte pixel step.
    /// </summary>
    [Fact]
    public void PdfDocument_Images_FlateDecodePngFixedPredictor_SixteenBitGray_DecodesExpectedPixels()
    {
        // Arrange: a 2x1 16-bit DeviceGray image; pixel 0 = 0xFFFF (white), pixel 1 = 0x0000 (black).
        // "Sub" with a two-byte step encodes pixel 1 as 00 - FF = 01 for each of its two bytes.
        var compressed = ZlibCompress([1, 0xFF, 0xFF, 0x01, 0x01]);
        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 2 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 16 "
            + "/Filter /FlateDecode /DecodeParms << /Predictor 11 /Colors 1 /BitsPerComponent 16 /Columns 2 >>",
            compressed);

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "100 0 0 100 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert
        AssertNear(new Canvas.Rgba32(255, 255, 255, 255), surface[25, 50]);
        AssertNear(new Canvas.Rgba32(0, 0, 0, 255), surface[75, 50]);
    }

    /// <summary>The PNG Paeth predictor (RFC 2083 §6.6), used to hand-encode test rows.</summary>
    private static int PaethPredictor(int left, int up, int upperLeft)
    {
        var estimate = left + up - upperLeft;
        var distanceLeft = Math.Abs(estimate - left);
        var distanceUp = Math.Abs(estimate - up);
        var distanceUpperLeft = Math.Abs(estimate - upperLeft);
        if (distanceLeft <= distanceUp && distanceLeft <= distanceUpperLeft)
        {
            return left;
        }

        return distanceUp <= distanceUpperLeft ? up : upperLeft;
    }

    /// <summary>
    ///     Proves that a <c>FlateDecode</c>+PNG fixed-predictor (<c>/Predictor 11</c>, "Sub")
    ///     image whose decoded length is not an exact multiple of the row stride (one filter-type
    ///     tag byte plus <c>rowBytes</c>) is not drawn and is noted as malformed
    ///     rather than silently truncating the incomplete trailing row via integer-division.
    /// </summary>
    [Fact]
    public void PdfDocument_Images_FlateDecodePngFixedPredictor_LengthNotMultipleOfRowStride_SkipsImageAndNotesMalformedData()
    {
        // Arrange: rowBytes is 2 (1 colors * 8 bits * 2 columns / 8) so the stride is 3 with the tag
        // byte, but only 4 bytes of decoded payload are supplied - not a multiple of the stride.
        var compressed = ZlibCompress([1, 10, 20, 30]);

        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 8 "
            + "/Filter /FlateDecode /DecodeParms << /Predictor 11 /Colors 1 /BitsPerComponent 8 /Columns 2 >>",
            compressed);

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "100 0 0 100 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-image-malformed", outcome.FirstCode);
    }

    /// <summary>
    ///     Proves that an image whose predictor parameters imply an absurd row size (PdfKit's
    ///     <c>format.predictor-row-size</c>: one malformed object, rejected at once, no work spent) is skipped with a
    ///     note like any other unreadable image, and does not fail the render the way a spent budget does.
    /// </summary>
    [Fact]
    public void PdfDocument_Images_FlateDecodePredictorRowSizeBeyondBound_SkipsImageAndNotesMalformedData()
    {
        // Arrange: a row of two billion samples of four colors
        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 8 "
            + "/Filter /FlateDecode /DecodeParms << /Predictor 12 /Colors 4 /BitsPerComponent 8 /Columns 2000000000 >>",
            ZlibCompress([1, 2, 3, 4]));
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "100 0 0 100 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert: the page renders (blank), and the image is noted rather than failing the render
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-image-malformed", outcome.FirstCode);
    }

    /// <summary>Proves that a <c>FlateDecode</c>+TIFF-predictor image XObject decodes the expected raw pixels.</summary>
    [Fact]
    public void PdfDocument_Images_FlateDecodeTiffPredictor_DecodesExpectedPixels()
    {
        // Arrange: a 2x2 DeviceGray image, TIFF predictor 2. Raw pixels per row: (10, 200).
        // TIFF-encoded: byte 0 verbatim, byte 1 = raw[1] - raw[0].
        byte[] rawRow = [10, 200];
        var encodedRow = new byte[] { rawRow[0], (byte)(rawRow[1] - rawRow[0]) };
        var rawBytes = new List<byte>();
        rawBytes.AddRange(encodedRow);
        rawBytes.AddRange(encodedRow);
        var compressed = ZlibCompress([.. rawBytes]);

        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 8 "
            + "/Filter /FlateDecode /DecodeParms << /Predictor 2 /Colors 1 /BitsPerComponent 8 /Columns 2 >>",
            compressed);

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "100 0 0 100 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: both source pixels in a row decode to (10) then (200); both rows identical.
        AssertNear(new Canvas.Rgba32(10, 10, 10, 255), surface[25, 25]);
        AssertNear(new Canvas.Rgba32(200, 200, 200, 255), surface[75, 25]);
        AssertNear(new Canvas.Rgba32(10, 10, 10, 255), surface[25, 75]);
        AssertNear(new Canvas.Rgba32(200, 200, 200, 255), surface[75, 75]);
    }

    /// <summary>
    ///     Proves that a <c>FlateDecode</c>+TIFF-predictor (<c>/Predictor 2</c>) image whose
    ///     decoded length is not an exact multiple of the row stride (<c>rowBytes</c>) is not drawn
    ///     and is noted as malformed rather than silently truncating the incomplete
    ///     trailing row via integer-division - the same validation
    ///     <see cref="PdfDocument_Images_FlateDecodePngFixedPredictor_LengthNotMultipleOfRowStride_SkipsImageAndNotesMalformedData"/>
    ///     already proves for the sibling PNG predictor path.
    /// </summary>
    [Fact]
    public void PdfDocument_Images_FlateDecodeTiffPredictor_LengthNotMultipleOfRowStride_SkipsImageAndNotesMalformedData()
    {
        // Arrange: rowBytes is 2 (1 colors * 8 bits * 2 columns / 8), but only 3 bytes of decoded
        // payload are supplied for a 2x2 image (needs 4) - not a multiple of the stride.
        var compressed = ZlibCompress([10, 20, 30]);

        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 8 "
            + "/Filter /FlateDecode /DecodeParms << /Predictor 2 /Colors 1 /BitsPerComponent 8 /Columns 2 >>",
            compressed);

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "100 0 0 100 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-image-malformed", outcome.FirstCode);
    }

    /// <summary>
    ///     Proves that an image with a <c>/DecodeParms /Colors 0</c> predictor declaration is not drawn and is
    ///     noted as malformed instead of being silently accepted (defense-in-depth:
    ///     <see cref="PdfDocument"/>'s own TIFF/PNG predictor row/stride arithmetic already guards
    ///     its internal divisors via <c>Math.Max(1, ...)</c>/ternary zero-checks, so this input
    ///     does not currently reproduce a raw CLR crash - this test instead proves the
    ///     upfront validation rejects a spec-illegal value outright).
    /// </summary>
    [Fact]
    public void PdfDocument_Images_FlateDecodeTiffPredictor_ZeroColors_SkipsImageAndNotesMalformedData()
    {
        // Arrange: /Colors 0 is not a legal PDF /DecodeParms value (must be a positive integer).
        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 8 "
            + "/Filter /FlateDecode /DecodeParms << /Predictor 2 /Colors 0 /BitsPerComponent 8 /Columns 2 >>",
            ZlibCompress([10, 190, 10, 190]));

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "100 0 0 100 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-image-malformed", outcome.FirstCode);
    }

    /// <summary>
    ///     Proves that an image with a <c>/DecodeParms /Columns 0</c> predictor declaration is not drawn and is
    ///     noted as malformed (the same "must be a positive integer" guard
    ///     already applied to <c>/Colors</c>, exercised here for <c>/Columns</c>'s own
    ///     independent check).
    /// </summary>
    [Fact]
    public void PdfDocument_Images_FlateDecodeTiffPredictor_ZeroColumns_SkipsImageAndNotesMalformedData()
    {
        // Arrange: /Columns 0 is not a legal PDF /DecodeParms value (must be a positive integer).
        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 8 "
            + "/Filter /FlateDecode /DecodeParms << /Predictor 2 /Colors 1 /BitsPerComponent 8 /Columns 0 >>",
            ZlibCompress([10, 190, 10, 190]));

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "100 0 0 100 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-image-malformed", outcome.FirstCode);
    }

    /// <summary>
    ///     Proves that an image with a <c>/DecodeParms /Columns</c> declaration so large that
    ///     <c>/Colors * /BitsPerComponent * /Columns</c> would overflow plain <c>int32</c>
    ///     arithmetic (wrapping the computed row stride to a small or negative value and
    ///     defeating the positivity checks already applied to <c>/Colors</c>/<c>/Columns</c>
    ///     themselves) is not drawn and is noted as malformed instead of corrupting the
    ///     downstream TIFF/PNG predictor row/stride allocation or failing the page.
    /// </summary>
    [Fact]
    public void PdfDocument_Images_FlateDecodeTiffPredictor_ColumnsOverflowsRowStride_SkipsImageAndNotesMalformedData()
    {
        // Arrange: /Colors 1, /BitsPerComponent 16, /Columns int.MaxValue - the row-stride product
        // (1 * 16 * 2147483647 + 7) / 8 overflows int32 but is still rejected safely via the
        // `long`-arithmetic bounds-check added for this case.
        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 8 "
            + "/Filter /FlateDecode /DecodeParms << /Predictor 2 /Colors 1 /BitsPerComponent 16 /Columns 2147483647 >>",
            ZlibCompress([10, 190, 10, 190]));

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "100 0 0 100 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-image-malformed", outcome.FirstCode);
        Assert.Contains("predictor row size", outcome.Notes[0].Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Proves that an image with a <c>/DecodeParms</c> declaring huge <c>/Colors</c> and <c>/Columns</c> whose
    ///     bits-per-pixel x columns product overflows even <c>int64</c> arithmetic (and would wrap to a
    ///     negative value that slips under the row-size cap) is not drawn and is noted as malformed exactly like any
    ///     other oversized predictor row.
    /// </summary>
    [Fact]
    public void PdfDocument_Images_FlateDecodePngPredictor_HugeColorsAndColumns_SkipsImageAndNotesMalformedData()
    {
        // Arrange: 2147483647 * 16 bits * 2147483647 columns is about 2^66 bits, which wraps to a
        // negative number of bits in 64-bit arithmetic
        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 8 "
            + "/Filter /FlateDecode /DecodeParms << /Predictor 15 /Colors 2147483647 /BitsPerComponent 16 "
            + "/Columns 2147483647 >>",
            ZlibCompress([10, 190, 10, 190]));

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "100 0 0 100 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-image-malformed", outcome.FirstCode);
        Assert.Contains("predictor row size", outcome.Notes[0].Message, StringComparison.Ordinal);
    }

    /// <summary>Proves that an image XObject declaring an unsupported filter is not drawn and the unsupported feature is noted, rather than failing the page.</summary>
    [Fact]
    public void PdfDocument_Images_UnsupportedFilter_SkipsImageAndNotesUnsupportedFeature()
    {
        // Arrange: an unknown image filter is genuinely unsupported (unlike /LZWDecode, /CCITTFaxDecode,
        // /JBIG2Decode and /JPXDecode, all of which this library implements - see PdfFixtures/README.md/design docs).
        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 8 /Filter /FooDecode",
            [1, 2, 3, 4]);

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "100 0 0 100 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal(ImageSources.ImageDiagnosticSeverity.Unsupported, outcome.FirstSeverity);
    }

    /// <summary>Proves that an image XObject declaring an <c>LZWDecode</c>+PNG-predictor filter decodes the expected raw pixels.</summary>
    [Fact]
    public void PdfDocument_Images_LzwDecodePngPredictor_DecodesExpectedPixels()
    {
        // Arrange: same 2x2 DeviceRGB/PNG-predictor-15 raw layout as
        // PdfDocument_Images_FlateDecodePngPredictor_DecodesExpectedPixels, but compressed with
        // LZWDecode instead of FlateDecode - proves predictor reversal applies after LZWDecode too.
        byte[] row0 = [0, 255, 0, 0, 0, 255, 0];
        byte[] row1raw = [0, 0, 255, 255, 255, 0];
        var row1Filtered = new byte[row1raw.Length];
        for (var i = 0; i < row1raw.Length; i++)
        {
            row1Filtered[i] = (byte)(row1raw[i] - row0[i + 1]);
        }

        var rawRows = new List<byte>();
        rawRows.AddRange(row0);
        rawRows.Add(2); // filter type: Up
        rawRows.AddRange(row1Filtered);
        var compressed = EncodeLzwForTest([.. rawRows], earlyChange: true);

        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceRGB /BitsPerComponent 8 "
            + "/Filter /LZWDecode /DecodeParms << /Predictor 15 /Colors 3 /BitsPerComponent 8 /Columns 2 >>",
            compressed);

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "100 0 0 100 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: row 0 (top of unit square) -> device top half; row 1 -> device bottom half.
        AssertNear(new Canvas.Rgba32(255, 0, 0, 255), surface[25, 25]);
        AssertNear(new Canvas.Rgba32(0, 255, 0, 255), surface[75, 25]);
        AssertNear(new Canvas.Rgba32(0, 0, 255, 255), surface[25, 75]);
        AssertNear(new Canvas.Rgba32(255, 255, 0, 255), surface[75, 75]);
    }

    /// <summary>Proves that a plain (unpredicted) <c>LZWDecode</c> image XObject decodes and places the expected pixels via <c>Do</c>.</summary>
    [Fact]
    public void PdfDocument_Images_DoOperator_DeviceGrayLzwDecode_PlacesExpectedPixels()
    {
        // Arrange: a 2x1 DeviceGray image, raw samples (10, 200), no predictor.
        byte[] rawSamples = [10, 200];
        var compressed = EncodeLzwForTest(rawSamples, earlyChange: true);

        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 2 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 /Filter /LZWDecode",
            compressed);

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "100 0 0 100 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert
        AssertNear(new Canvas.Rgba32(10, 10, 10, 255), surface[25, 50]);
        AssertNear(new Canvas.Rgba32(200, 200, 200, 255), surface[75, 50]);
    }

    /// <summary>
    ///     Proves that the mandatory ISO 32000-1/2 section 7.4.4.2 <c>Table 7</c>/<c>EXAMPLE 2</c>
    ///     worked LZWDecode vector (input <c>45 45 45 45 45 65 45 45 45 66</c>, i.e. ASCII
    ///     <c>"-----A---B"</c>, packed per <c>EXAMPLE 2</c> as <c>80 0B 60 50 22 0C 0C 85 01</c>)
    ///     decodes to the exact expected bytes.
    /// </summary>
    [Fact]
    public void PdfDocument_Filters_LzwDecode_SpecExampleTable7_DecodesExpectedBytes()
    {
        // Arrange: the spec's own EXAMPLE 2 byte sequence, as a 10x1 DeviceGray image so each
        // decoded byte becomes one directly inspectable pixel.
        byte[] specBytes = [0x80, 0x0B, 0x60, 0x50, 0x22, 0x0C, 0x0C, 0x85, 0x01];

        // Act
        using var surface = RenderGrayscaleImage(10, specBytes, "/Filter /LZWDecode");

        // Assert: "-----A---B" == 2D 2D 2D 2D 2D 41 2D 2D 2D 42
        byte[] expected = [0x2D, 0x2D, 0x2D, 0x2D, 0x2D, 0x41, 0x2D, 0x2D, 0x2D, 0x42];
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(new Canvas.Rgba32(expected[i], expected[i], expected[i], 255), surface[i, 0]);
        }
    }

    /// <summary>
    ///     Proves that the default (<c>/EarlyChange</c> absent, meaning <c>1</c>) code-width
    ///     growth timing decodes a synthetic vector deliberately long enough to cross the 9-to-10
    ///     bit boundary, and that decoding the very same bytes with <c>/EarlyChange 0</c> instead
    ///     (the wrong timing for how they were encoded) cannot be decoded and the image is skipped - proving
    ///     the two timings are genuinely different, not merely two names for the same behavior.
    /// </summary>
    [Fact]
    public void PdfDocument_Filters_LzwDecode_EarlyChangeDefault_GrowsCodeWidthOneCodeEarly()
    {
        // Arrange: a synthetic (not spec-provided), deterministically generated 320-byte vector
        // long enough for the dictionary to cross code 511 (the 9-to-10-bit growth boundary).
        var data = BuildLzwGrowthTestData();
        var encoded = EncodeLzwForTest(data, earlyChange: true);

        // Act
        using var correctSurface = RenderGrayscaleImage(data.Length, encoded, "/Filter /LZWDecode");

        // Assert: decoded with the matching (default) EarlyChange timing, every byte round-trips.
        for (var i = 0; i < data.Length; i++)
        {
            Assert.Equal(new Canvas.Rgba32(data[i], data[i], data[i], 255), correctSurface[i, 0]);
        }

        // Assert: decoding the same bytes with the opposite (late) timing does not decode, so the image is skipped.
        using var oppositeTiming = PdfRenderOutcome.Render(
            BuildGrayscaleImagePdf(data.Length, encoded, "/Filter /LZWDecode /DecodeParms << /EarlyChange 0 >>"), data.Length, 1);
        Assert.True(oppositeTiming.IsBlank);
        Assert.Equal("pdf-image-malformed", oppositeTiming.FirstCode);
    }

    /// <summary>
    ///     Proves that <c>/EarlyChange 0</c> code-width growth timing decodes a synthetic vector
    ///     encoded with that same (later) timing, and that decoding the very same bytes with the
    ///     default (early) timing instead cannot be decoded and the image is skipped.
    /// </summary>
    [Fact]
    public void PdfDocument_Filters_LzwDecode_EarlyChangeZero_GrowsCodeWidthOneCodeLater()
    {
        // Arrange: the same synthetic vector, this time encoded with EarlyChange 0 timing.
        var data = BuildLzwGrowthTestData();
        var encoded = EncodeLzwForTest(data, earlyChange: false);

        // Act
        using var correctSurface = RenderGrayscaleImage(
            data.Length, encoded, "/Filter /LZWDecode /DecodeParms << /EarlyChange 0 >>");

        // Assert: decoded with the matching (EarlyChange 0) timing, every byte round-trips.
        for (var i = 0; i < data.Length; i++)
        {
            Assert.Equal(new Canvas.Rgba32(data[i], data[i], data[i], 255), correctSurface[i, 0]);
        }

        // Assert: decoding the same bytes with the default (early) timing instead does not decode, so the image is skipped.
        using var oppositeTiming = PdfRenderOutcome.Render(BuildGrayscaleImagePdf(data.Length, encoded, "/Filter /LZWDecode"), data.Length, 1);
        Assert.True(oppositeTiming.IsBlank);
        Assert.Equal("pdf-image-malformed", oppositeTiming.FirstCode);
    }

    /// <summary>
    ///     Proves that a Clear-table code occurring mid-stream is handled by PdfKit's LZW decoder
    ///     (which stops at the first code not yet in the table instead of failing): the image still decodes
    ///     and renders without throwing.
    /// </summary>
    [Fact]
    public void PdfDocument_Filters_LzwDecode_ClearCodeMidStream_IsTolerated()
    {
        // Arrange: 9-bit codes [256 (Clear), 65, 65, 65, 256 (Clear), 66, 260], hand-packed MSB-first.
        byte[] data = [0x80, 0x10, 0x48, 0x24, 0x18, 0x01, 0x0A, 0x08];

        // Act
        using var surface = RenderGrayscaleImage(1, data, "/Filter /LZWDecode");

        // Assert
        Assert.NotNull(surface);
    }

    /// <summary>Proves that a bit stream truncated before an EOD code is reached is decoded as far as it goes (PdfKit's LZW decoder is lenient) and the image renders without throwing.</summary>
    [Fact]
    public void PdfDocument_Filters_LzwDecode_MissingEodCode_IsTolerated()
    {
        // Arrange: 9-bit codes [256 (Clear), 65, 66] with no EOD code, hand-packed MSB-first.
        byte[] data = [0x80, 0x10, 0x48, 0x40];

        // Act
        using var surface = RenderGrayscaleImage(1, data, "/Filter /LZWDecode");

        // Assert
        Assert.NotNull(surface);
    }

    /// <summary>Proves that an <c>LZWDecode</c> image with an out-of-range code (not yet present in the table, and not the very next code) is not drawn and is noted as malformed, rather than failing the page.</summary>
    [Fact]
    public void PdfDocument_Filters_LzwDecode_InvalidCode_SkipsImageAndNotesMalformedData()
    {
        // Arrange: 9-bit codes [256 (Clear), 300] - 300 is not a valid code before any table
        // entry exists (only 0-257 are), hand-packed MSB-first.
        byte[] data = [0x80, 0x4B, 0x00];

        // Act
        using var outcome = PdfRenderOutcome.Render(BuildGrayscaleImagePdf(1, data, "/Filter /LZWDecode"), 1, 1);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-image-malformed", outcome.FirstCode);
    }

    /// <summary>Proves that an <c>LZWDecode</c> stream whose decoded output would exceed the decoder's output-size cap (a decompression-bomb-style crafted stream: a tiny, highly repetitive, well-compressed input expanding into tens of megabytes) throws <see cref="InvalidDataException"/> instead of exhausting memory.</summary>
    [Fact]
    public void PdfDocument_Filters_LzwDecode_OutputExceedsMaxSize_ThrowsInvalidDataException()
    {
        // Arrange: a single repeated byte value compresses to a tiny LZW stream (classic-LZW's
        // well-known exponential-chain-growth behavior for a run of one repeated symbol), but
        // decodes back to just over the decoder's 64 MiB output cap - used via a Form XObject's
        // content stream (rather than an image XObject) so the image /Width x /Height dimension
        // cap added by this same hardening pass cannot short-circuit this test before ever
        // reaching the LZW decoder itself.
        var rawData = new byte[(64 * 1024 * 1024) + (1024 * 1024)];
        Array.Fill(rawData, (byte)'A');
        var encoded = EncodeLzwForTest(rawData, earlyChange: true);

        var formStream = BuildStreamObjectBody("/Type /XObject /Subtype /Form /BBox [0 0 100 100] /Filter /LZWDecode", encoded);

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/Fm0 Do",
            "/XObject << /Fm0 5 0 R >>",
            [formStream]);

        // Act & Assert
        Assert.Throws<InvalidDataException>(() => RenderPdfBytes(bytes));
    }

    /// <summary>
    ///     Proves that a <c>FlateDecode</c> stream whose decoded output would exceed the
    ///     decoder's output-size cap (a decompression-bomb-style crafted zlib stream: a tiny,
    ///     highly repetitive, well-compressed input expanding into tens of megabytes) throws
    ///     <see cref="InvalidDataException"/> instead of exhausting memory.
    /// </summary>
    [Fact]
    public void PdfDocument_Filters_FlateDecode_OutputExceedsMaxSize_ThrowsInvalidDataException()
    {
        // Arrange: a single repeated byte value compresses to a tiny zlib stream, but decodes
        // back to just over the decoder's 64 MiB output cap - used via a Form XObject's content
        // stream (rather than an image XObject) so the image /Width x /Height dimension cap
        // cannot short-circuit this test before ever reaching the FlateDecode decoder itself.
        var rawData = new byte[(64 * 1024 * 1024) + (1024 * 1024)];
        Array.Fill(rawData, (byte)'A');
        var encoded = ZlibCompress(rawData);

        var formStream = BuildStreamObjectBody("/Type /XObject /Subtype /Form /BBox [0 0 100 100] /Filter /FlateDecode", encoded);

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/Fm0 Do",
            "/XObject << /Fm0 5 0 R >>",
            [formStream]);

        // Act & Assert
        Assert.Throws<InvalidDataException>(() => RenderPdfBytes(bytes));
    }

    /// <summary>Proves that an all-zero-group <c>ASCII85Decode</c> <c>z</c> shorthand decodes to four zero bytes.</summary>
    [Fact]
    public void PdfDocument_Filters_Ascii85Decode_ZeroGroup_DecodesToFourZeroBytes()
    {
        // Arrange: "z~>" - the z shorthand for 00 00 00 00, then EOD.
        var data = "z~>"u8.ToArray();

        // Act
        using var surface = RenderGrayscaleImage(4, data, "/Filter /ASCII85Decode");

        // Assert
        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(new Canvas.Rgba32(0, 0, 0, 255), surface[i, 0]);
        }
    }

    /// <summary>
    ///     Proves that a full 5-character ASCII85 group decodes to its expected 4 bytes -
    ///     self-derived (per the spec's own section 7.4.3 formula) vector: bytes
    ///     <c>00 01 02 03</c> encode to <c>!!*-'</c>.
    /// </summary>
    [Fact]
    public void PdfDocument_Filters_Ascii85Decode_FullGroup_DecodesExpectedBytes()
    {
        // Arrange
        var data = "!!*-'~>"u8.ToArray();

        // Act
        using var surface = RenderGrayscaleImage(4, data, "/Filter /ASCII85Decode");

        // Assert
        byte[] expected = [0x00, 0x01, 0x02, 0x03];
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(new Canvas.Rgba32(expected[i], expected[i], expected[i], 255), surface[i, 0]);
        }
    }

    /// <summary>
    ///     Proves the final-partial-group padding rule: self-derived vectors <c>4D 61</c> (2
    ///     bytes) encodes to <c>9jn</c> (n+1 = 3 characters), and <c>4D 61 6E</c> (3 bytes)
    ///     encodes to <c>9jqo</c> (n+1 = 4 characters).
    /// </summary>
    [Fact]
    public void PdfDocument_Filters_Ascii85Decode_PartialFinalGroup_AppliesPaddingRule()
    {
        // Arrange & Act
        using var twoByteSurface = RenderGrayscaleImage(2, "9jn~>"u8.ToArray(), "/Filter /ASCII85Decode");
        using var threeByteSurface = RenderGrayscaleImage(3, "9jqo~>"u8.ToArray(), "/Filter /ASCII85Decode");

        // Assert
        Assert.Equal(new Canvas.Rgba32(0x4D, 0x4D, 0x4D, 255), twoByteSurface[0, 0]);
        Assert.Equal(new Canvas.Rgba32(0x61, 0x61, 0x61, 255), twoByteSurface[1, 0]);
        Assert.Equal(new Canvas.Rgba32(0x4D, 0x4D, 0x4D, 255), threeByteSurface[0, 0]);
        Assert.Equal(new Canvas.Rgba32(0x61, 0x61, 0x61, 255), threeByteSurface[1, 0]);
        Assert.Equal(new Canvas.Rgba32(0x6E, 0x6E, 0x6E, 255), threeByteSurface[2, 0]);
    }

    /// <summary>Proves that PDF white-space characters interspersed within an <c>ASCII85Decode</c> stream are ignored.</summary>
    [Fact]
    public void PdfDocument_Filters_Ascii85Decode_WhitespaceIgnored_DecodesExpectedBytes()
    {
        // Arrange: the same "!!*-'" vector, with whitespace inserted between every character.
        var data = "! ! \t* \n - \r ' \f ~ >"u8.ToArray();

        // Act
        using var surface = RenderGrayscaleImage(4, data, "/Filter /ASCII85Decode");

        // Assert
        byte[] expected = [0x00, 0x01, 0x02, 0x03];
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(new Canvas.Rgba32(expected[i], expected[i], expected[i], 255), surface[i, 0]);
        }
    }

    /// <summary>Proves that an <c>ASCII85Decode</c> image with a <c>z</c> character in the middle of a group is not drawn and is noted as malformed, rather than failing the page.</summary>
    [Fact]
    public void PdfDocument_Filters_Ascii85Decode_ZInMiddleOfGroup_SkipsImageAndNotesMalformedData()
    {
        // Arrange: 'z' after one already-accumulated group character is invalid.
        var data = "!z~>"u8.ToArray();

        // Act
        using var outcome = PdfRenderOutcome.Render(BuildGrayscaleImagePdf(1, data, "/Filter /ASCII85Decode"), 1, 1);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-image-malformed", outcome.FirstCode);
    }

    /// <summary>Proves that an <c>ASCII85Decode</c> image with a 5-character group whose base-85 value exceeds <c>2^32 - 1</c> is not drawn and is noted as malformed, rather than failing the page.</summary>
    [Fact]
    public void PdfDocument_Filters_Ascii85Decode_ValueExceedsRange_SkipsImageAndNotesMalformedData()
    {
        // Arrange: five 'u' (84) digits: 84*85^4 + 84*85^3 + 84*85^2 + 84*85 + 84 = 85^5 - 1,
        // which exceeds uint.MaxValue (2^32 - 1 = 4294967295 < 85^5 - 1 = 4437053124).
        var data = "uuuuu~>"u8.ToArray();

        // Act
        using var outcome = PdfRenderOutcome.Render(BuildGrayscaleImagePdf(1, data, "/Filter /ASCII85Decode"), 1, 1);

        // Assert: malformed data (not a spent limit, though PdfKit words it as a value out of range) is skipped
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-image-malformed", outcome.FirstCode);
    }

    /// <summary>Proves that a missing <c>~&gt;</c> EOD marker is tolerated (PdfKit's ASCII85 decoder treats the end of the data as the end): the image renders without throwing.</summary>
    [Fact]
    public void PdfDocument_Filters_Ascii85Decode_MissingEodMarker_IsTolerated()
    {
        // Arrange: a well-formed group, but no ~> terminator.
        var data = "!!*-'"u8.ToArray();

        // Act
        using var surface = RenderGrayscaleImage(4, data, "/Filter /ASCII85Decode");

        // Assert
        Assert.NotNull(surface);
    }

    /// <summary>
    ///     Proves that an <c>ASCII85Decode</c> stream whose decoded output would exceed the
    ///     decoder's output-size cap (a decompression-bomb-style crafted stream: the <c>z</c>
    ///     shorthand's 4x amplification - 1 input byte expands to 4 output bytes - applied many
    ///     times) throws <see cref="InvalidDataException"/> instead of exhausting memory. Used
    ///     via a Form XObject's content stream (rather than an image XObject) so the image
    ///     /Width x /Height dimension cap cannot short-circuit this test before ever reaching the
    ///     ASCII85Decode decoder itself. Mirrors
    ///     <see cref="PdfDocument_Filters_LzwDecode_OutputExceedsMaxSize_ThrowsInvalidDataException"/>.
    /// </summary>
    [Fact]
    public void PdfDocument_Filters_Ascii85Decode_OutputExceedsMaxSize_ThrowsInvalidDataException()
    {
        // Arrange: enough 'z' characters (each expanding to 4 output bytes) to push the total
        // decoded output just over the decoder's 64 MiB output cap, followed by the ~> EOD marker.
        const int maxOutputBytes = 64 * 1024 * 1024;
        var zCount = (maxOutputBytes / 4) + (1024 * 1024);
        var data = new byte[zCount + 2];
        Array.Fill(data, (byte)'z', 0, zCount);
        data[zCount] = (byte)'~';
        data[zCount + 1] = (byte)'>';

        var formStream = BuildStreamObjectBody("/Type /XObject /Subtype /Form /BBox [0 0 100 100] /Filter /ASCII85Decode", data);

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/Fm0 Do",
            "/XObject << /Fm0 5 0 R >>",
            [formStream]);

        // Act & Assert
        Assert.Throws<InvalidDataException>(() => RenderPdfBytes(bytes));
    }

    /// <summary>Proves that hex-digit pairs decode to the expected bytes.</summary>
    [Fact]
    public void PdfDocument_Filters_AsciiHexDecode_HexDigitPairs_DecodesExpectedBytes()
    {
        // Arrange
        var data = "0A1B2C>"u8.ToArray();

        // Act
        using var surface = RenderGrayscaleImage(3, data, "/Filter /ASCIIHexDecode");

        // Assert
        Assert.Equal(new Canvas.Rgba32(0x0A, 0x0A, 0x0A, 255), surface[0, 0]);
        Assert.Equal(new Canvas.Rgba32(0x1B, 0x1B, 0x1B, 255), surface[1, 0]);
        Assert.Equal(new Canvas.Rgba32(0x2C, 0x2C, 0x2C, 255), surface[2, 0]);
    }

    /// <summary>Proves that an odd trailing hex digit is implicitly padded with a zero low nibble.</summary>
    [Fact]
    public void PdfDocument_Filters_AsciiHexDecode_OddTrailingDigit_PadsWithZeroNibble()
    {
        // Arrange: a single trailing "A" digit, implicitly followed by a zero nibble -> 0xA0.
        var data = "0A1BA>"u8.ToArray();

        // Act
        using var surface = RenderGrayscaleImage(3, data, "/Filter /ASCIIHexDecode");

        // Assert
        Assert.Equal(new Canvas.Rgba32(0x0A, 0x0A, 0x0A, 255), surface[0, 0]);
        Assert.Equal(new Canvas.Rgba32(0x1B, 0x1B, 0x1B, 255), surface[1, 0]);
        Assert.Equal(new Canvas.Rgba32(0xA0, 0xA0, 0xA0, 255), surface[2, 0]);
    }

    /// <summary>Proves that PDF white-space characters interspersed within an <c>ASCIIHexDecode</c> stream are ignored.</summary>
    [Fact]
    public void PdfDocument_Filters_AsciiHexDecode_WhitespaceIgnored_DecodesExpectedBytes()
    {
        // Arrange
        var data = "0A \t1B\n2C\r\f>"u8.ToArray();

        // Act
        using var surface = RenderGrayscaleImage(3, data, "/Filter /ASCIIHexDecode");

        // Assert
        Assert.Equal(new Canvas.Rgba32(0x0A, 0x0A, 0x0A, 255), surface[0, 0]);
        Assert.Equal(new Canvas.Rgba32(0x1B, 0x1B, 0x1B, 255), surface[1, 0]);
        Assert.Equal(new Canvas.Rgba32(0x2C, 0x2C, 0x2C, 255), surface[2, 0]);
    }

    /// <summary>Proves that an <c>ASCIIHexDecode</c> image with a non-hexadecimal, non-whitespace character is not drawn and is noted as malformed, rather than failing the page.</summary>
    [Fact]
    public void PdfDocument_Filters_AsciiHexDecode_InvalidCharacter_SkipsImageAndNotesMalformedData()
    {
        // Arrange: 'G' is not a valid hex digit.
        var data = "0AG1>"u8.ToArray();

        // Act
        using var outcome = PdfRenderOutcome.Render(BuildGrayscaleImagePdf(2, data, "/Filter /ASCIIHexDecode"), 2, 1);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-image-malformed", outcome.FirstCode);
    }

    /// <summary>Proves that a missing <c>&gt;</c> EOD marker is tolerated (PdfKit's ASCIIHex decoder treats the end of the data as the end): the image renders without throwing.</summary>
    [Fact]
    public void PdfDocument_Filters_AsciiHexDecode_MissingEodMarker_IsTolerated()
    {
        // Arrange: well-formed hex digits, but no > terminator.
        var data = "0A1B2C"u8.ToArray();

        // Act
        using var surface = RenderGrayscaleImage(3, data, "/Filter /ASCIIHexDecode");

        // Assert
        Assert.NotNull(surface);
    }

    /// <summary>Proves that a length byte 0-127 (a literal run) copies the following <c>length + 1</c> bytes verbatim.</summary>
    [Fact]
    public void PdfDocument_Filters_RunLengthDecode_LiteralRun_CopiesBytesVerbatim()
    {
        // Arrange: length byte 2 -> copy the next 3 literal bytes, then EOD (128).
        byte[] data = [2, 0x10, 0x20, 0x30, 128];

        // Act
        using var surface = RenderGrayscaleImage(3, data, "/Filter /RunLengthDecode");

        // Assert
        Assert.Equal(new Canvas.Rgba32(0x10, 0x10, 0x10, 255), surface[0, 0]);
        Assert.Equal(new Canvas.Rgba32(0x20, 0x20, 0x20, 255), surface[1, 0]);
        Assert.Equal(new Canvas.Rgba32(0x30, 0x30, 0x30, 255), surface[2, 0]);
    }

    /// <summary>Proves that a length byte 129-255 (a repeat run) repeats the following single byte <c>257 - length</c> times.</summary>
    [Fact]
    public void PdfDocument_Filters_RunLengthDecode_RepeatRun_RepeatsSingleByte()
    {
        // Arrange: length byte 254 -> repeat the next byte 257 - 254 = 3 times, then EOD (128).
        byte[] data = [254, 0x55, 128];

        // Act
        using var surface = RenderGrayscaleImage(3, data, "/Filter /RunLengthDecode");

        // Assert
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(new Canvas.Rgba32(0x55, 0x55, 0x55, 255), surface[i, 0]);
        }
    }

    /// <summary>Proves that the EOD length byte (<c>128</c>) stops decoding, ignoring any trailing bytes after it.</summary>
    [Fact]
    public void PdfDocument_Filters_RunLengthDecode_EodMarker_StopsDecoding()
    {
        // Arrange: a literal run, then EOD, then trailing bytes that must be ignored.
        byte[] data = [1, 0x10, 0x20, 128, 0xFF, 0xFF];

        // Act
        using var surface = RenderGrayscaleImage(2, data, "/Filter /RunLengthDecode");

        // Assert
        Assert.Equal(new Canvas.Rgba32(0x10, 0x10, 0x10, 255), surface[0, 0]);
        Assert.Equal(new Canvas.Rgba32(0x20, 0x20, 0x20, 255), surface[1, 0]);
    }

    /// <summary>Proves that a literal run requiring more bytes than remain (truncated, no EOD) is tolerated (PdfKit's RunLength decoder returns what it has): the image renders without throwing.</summary>
    [Fact]
    public void PdfDocument_Filters_RunLengthDecode_TruncatedRun_IsTolerated()
    {
        // Arrange: length byte 5 declares a 6-byte literal run, but only 2 bytes follow.
        byte[] data = [5, 0x10, 0x20];

        // Act
        using var surface = RenderGrayscaleImage(1, data, "/Filter /RunLengthDecode");

        // Assert
        Assert.NotNull(surface);
    }

    /// <summary>
    ///     Proves that a <c>RunLengthDecode</c> stream whose decoded output would exceed the
    ///     decoded-size budget (a decompression-bomb-style crafted stream: a small run of
    ///     repeat-run pairs, each a 128x amplification, expanding into tens of megabytes) throws
    ///     <see cref="InvalidDataException"/> instead of exhausting memory. Used via a Form
    ///     XObject's content stream (rather than an image XObject) so the image /Width x /Height
    ///     dimension cap cannot short-circuit this test before ever reaching the RunLengthDecode
    ///     decoder itself.
    /// </summary>
    [Fact]
    public void PdfDocument_Filters_RunLengthDecode_OutputExceedsMaxSize_ThrowsInvalidDataException()
    {
        // Arrange: enough [254, 0x41] repeat-run pairs (each expanding to 3 bytes) to push the
        // total decoded output just over the decoder's 64 MiB output cap, followed by EOD (128).
        const int maxOutputBytes = 64 * 1024 * 1024;
        const int bytesPerRepeat = 3;
        var pairCount = (maxOutputBytes / bytesPerRepeat) + 1024;
        var data = new byte[(pairCount * 2) + 1];
        for (var i = 0; i < pairCount; i++)
        {
            data[i * 2] = 254;
            data[(i * 2) + 1] = 0x41;
        }

        data[^1] = 128;

        var formStream = BuildStreamObjectBody("/Type /XObject /Subtype /Form /BBox [0 0 100 100] /Filter /RunLengthDecode", data);

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/Fm0 Do",
            "/XObject << /Fm0 5 0 R >>",
            [formStream]);

        // Act & Assert
        Assert.Throws<InvalidDataException>(() => RenderPdfBytes(bytes));
    }

    /// <summary>
    ///     Proves <c>PdfDocument.CcittFax.cs</c>'s White/Black Modified Huffman run-length code
    ///     tables are internally self-consistent: writing any single table entry's own exact bits
    ///     through <see cref="CcittBitReader"/> and reading it back via
    ///     <see cref="CcittFaxCoding.ReadVariableLengthCode"/> recovers the exact same run length -
    ///     independently of whether any single rendered test image happens to exercise that
    ///     particular code (most test images in this file only ever exercise a handful of small
    ///     run lengths). Exercises the <c>internal</c> (not <c>private</c>) visibility
    ///     deliberately given to these members for this exact purpose.
    /// </summary>
    [Fact]
    public void PdfDocument_Filters_CcittFaxRunLengthTables_RoundTripEveryCode()
    {
        foreach (var table in new[] { CcittFaxCoding.WhiteCodeTable, CcittFaxCoding.BlackCodeTable })
        {
            foreach (var ((length, code), run) in table)
            {
                // Arrange: pack just this one code's bits (MSB-first), left-justified in enough
                // bytes to hold it, zero-padded - exactly what CcittBitReader expects.
                var byteCount = (length + 7) / 8;
                var bytes = new byte[byteCount];
                for (var i = 0; i < length; i++)
                {
                    var bit = (code >> (length - 1 - i)) & 1;
                    if (bit == 1)
                    {
                        bytes[i / 8] |= (byte)(0x80 >> (i % 8));
                    }
                }

                var reader = new CcittBitReader(bytes);

                // Act
                var decodedRun = CcittFaxCoding.ReadVariableLengthCode(reader, table, length);

                // Assert
                Assert.Equal(run, decodedRun);
            }
        }
    }

    /// <summary>
    ///     Proves the shared <c>CcittFaxCoding.ModeCodeTable</c> (all nine ITU-T T.6
    ///     two-dimensional mode codes: Pass, Horizontal, V0, VR1-3, VL1-3) is internally
    ///     self-consistent: writing any single table entry's own exact bits through
    ///     <see cref="CcittBitReader"/> and reading it back via
    ///     <see cref="CcittFaxCoding.ReadMode"/> recovers the exact same mode - independently of
    ///     whether any single rendered test image happens to exercise that particular mode code
    ///     (most rendered test images in this file only ever exercise Horizontal/V0/VL1/VR2).
    ///     Mirrors <see cref="PdfDocument_Filters_CcittFaxRunLengthTables_RoundTripEveryCode"/>'s
    ///     own precedent; exercises the <c>internal</c> (not <c>private</c>) visibility
    ///     deliberately given to <c>ModeCodeTable</c>/<c>CcittMode</c>/<c>ReadMode</c> for this
    ///     exact purpose.
    /// </summary>
    [Fact]
    public void PdfDocument_Filters_CcittFaxModeCodeTable_RoundTripEveryCode()
    {
        foreach (var ((length, code), mode) in CcittFaxCoding.ModeCodeTable)
        {
            // Arrange: pack just this one code's bits (MSB-first), left-justified in enough
            // bytes to hold it, zero-padded - exactly what CcittBitReader expects.
            var byteCount = (length + 7) / 8;
            var bytes = new byte[byteCount];
            for (var i = 0; i < length; i++)
            {
                var bit = (code >> (length - 1 - i)) & 1;
                if (bit == 1)
                {
                    bytes[i / 8] |= (byte)(0x80 >> (i % 8));
                }
            }

            var reader = new CcittBitReader(bytes);

            // Act
            var decodedMode = CcittFaxCoding.ReadMode(reader);

            // Assert
            Assert.Equal(mode, decodedMode);
        }
    }

    #endregion

    #region Images

    /// <summary>Proves that <c>Do</c> decodes and places a raw 8-bit <c>DeviceGray</c> <c>FlateDecode</c> image XObject at the expected device pixels.</summary>
    [Fact]
    public void PdfDocument_Images_DoOperator_DeviceGrayFlateDecode_PlacesExpectedPixels()
    {
        // Arrange: a 2x2 DeviceGray image: row0 = (0, 255), row1 = (64, 192).
        byte[] raw = [0, 255, 64, 192];
        var compressed = ZlibCompress(raw);

        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 8 /Filter /FlateDecode",
            compressed);

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "100 0 0 100 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert
        AssertNear(new Canvas.Rgba32(0, 0, 0, 255), surface[25, 25]);
        AssertNear(new Canvas.Rgba32(255, 255, 255, 255), surface[75, 25]);
        AssertNear(new Canvas.Rgba32(64, 64, 64, 255), surface[25, 75]);
        AssertNear(new Canvas.Rgba32(192, 192, 192, 255), surface[75, 75]);
    }

    /// <summary>
    ///     Proves that a <c>FlateDecode</c> stream whose trailing Adler-32 checksum does not match
    ///     the compressed data still decodes successfully - matching real-world reader tolerance
    ///     for the wrong/placeholder checksums some PDF producers emit, found via a batch-rendering
    ///     survey against a public real-world PDF test corpus.
    /// </summary>
    [Fact]
    public void PdfDocument_Images_DeviceGrayFlateDecode_CorruptAdlerChecksum_StillDecodes()
    {
        // Arrange: a 2x2 DeviceGray image, with the zlib stream's last byte (part of the trailing
        // Adler-32 checksum) deliberately flipped - the DEFLATE payload itself is untouched.
        byte[] raw = [0, 255, 64, 192];
        var compressed = ZlibCompress(raw);
        compressed[^1] ^= 0xFF;

        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 8 /Filter /FlateDecode",
            compressed);

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "100 0 0 100 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: decoded exactly as if the checksum had been correct.
        AssertNear(new Canvas.Rgba32(0, 0, 0, 255), surface[25, 25]);
        AssertNear(new Canvas.Rgba32(255, 255, 255, 255), surface[75, 25]);
        AssertNear(new Canvas.Rgba32(64, 64, 64, 255), surface[25, 75]);
        AssertNear(new Canvas.Rgba32(192, 192, 192, 255), surface[75, 75]);
    }

    /// <summary>Proves that <c>Do</c> decodes and places a raw 8-bit <c>DeviceRGB</c> <c>FlateDecode</c> image XObject at the expected device pixels.</summary>
    [Fact]
    public void PdfDocument_Images_DoOperator_DeviceRgbFlateDecode_PlacesExpectedPixels()
    {
        // Arrange: a 2x2 DeviceRGB image: row0 = red, green; row1 = blue, white.
        byte[] raw = [255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 255];
        var compressed = ZlibCompress(raw);

        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /FlateDecode",
            compressed);

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "100 0 0 100 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert
        AssertNear(new Canvas.Rgba32(255, 0, 0, 255), surface[25, 25]);
        AssertNear(new Canvas.Rgba32(0, 255, 0, 255), surface[75, 25]);
        AssertNear(new Canvas.Rgba32(0, 0, 255, 255), surface[25, 75]);
        AssertNear(new Canvas.Rgba32(255, 255, 255, 255), surface[75, 75]);
    }

    /// <summary>Proves that <c>Do</c> decodes and places a raw 8-bit <c>DeviceCMYK</c> <c>FlateDecode</c> image XObject at the expected device pixels.</summary>
    [Fact]
    public void PdfDocument_Images_DoOperator_DeviceCmykFlateDecode_PlacesExpectedPixels()
    {
        // Arrange: a single-pixel 1x1 DeviceCMYK image: C=0 M=1 Y=1 K=0 -> red.
        byte[] raw = [0, 255, 255, 0];
        var compressed = ZlibCompress(raw);

        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceCMYK /BitsPerComponent 8 /Filter /FlateDecode",
            compressed);

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "100 0 0 100 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[50, 50]);
    }

    /// <summary>Proves that <c>Do</c> decodes and places an <c>/Indexed</c> image XObject's palette colors at the expected device pixels.</summary>
    [Fact]
    public void PdfDocument_Images_DoOperator_IndexedColorSpace_PlacesExpectedPaletteColors()
    {
        // Arrange: a 2x2 image over a 3-entry (Hival = 2) DeviceRGB palette (red/green/blue).
        // Raw index samples: row0 = (0, 1), row1 = (2, 2).
        byte[] raw = [0, 1, 2, 2];
        var compressed = ZlibCompress(raw);

        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 2 /Height 2 "
            + "/ColorSpace [/Indexed /DeviceRGB 2 <FF000000FF000000FF>] /BitsPerComponent 8 /Filter /FlateDecode",
            compressed);

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "100 0 0 100 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert
        AssertNear(new Canvas.Rgba32(255, 0, 0, 255), surface[25, 25]);
        AssertNear(new Canvas.Rgba32(0, 255, 0, 255), surface[75, 25]);
        AssertNear(new Canvas.Rgba32(0, 0, 255, 255), surface[25, 75]);
        AssertNear(new Canvas.Rgba32(0, 0, 255, 255), surface[75, 75]);
    }

    /// <summary>Proves that <c>Do</c> decodes a bare <c>DCTDecode</c> (JPEG) image XObject via <see cref="JpegCodec.Load(Stream)"/> and places the expected (solid-color, lossless-for-flat-blocks) pixels.</summary>
    [Fact]
    public void PdfDocument_Images_DoOperator_DctDecodeJpeg_PlacesExpectedPixels()
    {
        // Arrange: an 8x8 (one MCU block), solid blue surface - a flat color block's DCT has only
        // a DC coefficient, so a high-quality encode/decode round-trip reproduces it exactly (or
        // within a tiny rounding tolerance).
        var solid = new Canvas.Surface(8, 8);
        var blue = new Canvas.Rgba32(0, 0, 255, 255);
        for (var y = 0; y < 8; y++)
        {
            for (var x = 0; x < 8; x++)
            {
                solid[x, y] = blue;
            }
        }

        using var jpegStream = new MemoryStream();
        JpegCodec.Save(solid, jpegStream, quality: 100);
        var jpegBytes = jpegStream.ToArray();

        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 8 /Height 8 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode",
            jpegBytes);

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "100 0 0 100 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: within a small per-channel tolerance of solid blue.
        var pixel = surface[50, 50];
        Assert.True(Math.Abs(pixel.R - blue.R) <= 8, $"R={pixel.R}");
        Assert.True(Math.Abs(pixel.G - blue.G) <= 8, $"G={pixel.G}");
        Assert.True(Math.Abs(pixel.B - blue.B) <= 8, $"B={pixel.B}");
        Assert.Equal(255, pixel.A);
    }

    /// <summary>
    ///     Proves that <c>Do</c> decodes a Group 4 (T.6 MMR) <c>CCITTFaxDecode</c> image XObject
    ///     and places the expected black/white pixels at specific <c>(x, y)</c> coordinates.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Uses the 8x4 pattern below, encoded via the test-only
    ///         <see cref="EncodeCcittGroup4ForTest"/>. Per that method's own remarks, a
    ///         round-trip through the test encoder and the production decoder alone cannot rule
    ///         out a matching pair of bugs, so this test additionally hand-verifies, bit by bit,
    ///         the exact encoded byte sequence this pattern must produce - worked out independently
    ///         of both the production C# decoder and the test-only C# encoder (originally derived
    ///         and cross-checked via a from-scratch Python prototype, then re-derived by hand
    ///         below) - and asserts the encoder actually produces those exact bytes before even
    ///         reaching the decoder, so a mismatch here would fail loudly as a wrong-test-vector
    ///         bug rather than silently validating nothing.
    ///     </para>
    ///     <para>
    ///         Pattern (<c>W</c>=white, <c>B</c>=black), 8 columns x 4 rows:
    ///         <code>
    ///         row 0: W W W W B B B B
    ///         row 1: W W W W B B B B   (identical to row 0 -> both changing elements at V0)
    ///         row 2: W W W B B B B B   (black run starts 1 pixel earlier -> VL1)
    ///         row 3: W W W W W B B B   (black run starts 2 pixels later -> VR2)
    ///         </code>
    ///     </para>
    ///     <para>
    ///         Hand-derived bit trace (reference line for row 0 is the imaginary all-white line,
    ///         so <c>b1</c>/<c>b2</c> both default to <c>columns</c> = 8):
    ///     </para>
    ///     <para>
    ///         <strong>Row 0</strong> (changing element at 4): <c>a0=-1</c>, white.
    ///         <c>b1=8, b2=8</c> (empty reference). <c>a1=4</c> (the only change). Since
    ///         <c>a1(4) &lt;= b2(8)</c>, not Pass. <c>delta = a1 - b1 = 4 - 8 = -4</c>, outside
    ///         <c>[-3, 3]</c>, so Horizontal: run1 (white) = <c>4 - 0 = 4</c> -&gt; code
    ///         <c>1011</c> (length 4); run2 (black) = <c>8 - 4 = 4</c> -&gt; code <c>011</c>
    ///         (length 3). Bits: Horizontal <c>001</c> + white-4 <c>1011</c> + black-4 <c>011</c>
    ///         = <c>0011011011</c> (10 bits). <c>a0</c> becomes 8, row done.
    ///     </para>
    ///     <para>
    ///         <strong>Row 1</strong> (reference = row 0's changes <c>[4, 8]</c>): first element:
    ///         <c>a0=-1</c>, white, <c>b1=4, b2=8</c>; <c>a1=4</c>; <c>delta=4-4=0</c> -&gt; V0
    ///         (bit <c>1</c>), <c>a0=4</c>, color -&gt; black. Second element: <c>b1=8, b2=8</c>
    ///         (no further reference change past <c>a0=4</c> except the sentinel at 8);
    ///         <c>a1=8</c> (no further row-1 change, i.e. black runs to the end);
    ///         <c>delta=8-8=0</c> -&gt; V0 (bit <c>1</c>), <c>a0=8</c>, row done. Bits: <c>11</c>
    ///         (2 bits).
    ///     </para>
    ///     <para>
    ///         Running total so far: <c>0011011011</c> + <c>11</c> = <c>001101101111</c> (12
    ///         bits); the first byte (<c>00110110</c>) = <c>0x36</c>.
    ///     </para>
    ///     <para>
    ///         <strong>Row 2</strong> (reference = row 1's changes <c>[4, 8]</c>, changing
    ///         element at 3): <c>a0=-1</c>, white, <c>b1=4, b2=8</c>; <c>a1=3</c>;
    ///         <c>delta=3-4=-1</c> -&gt; VL1 (code <c>010</c>, length 3), <c>a0=3</c>, color -&gt;
    ///         black. Second element: reference index advances past <c>b1=4&lt;=a0(3)</c>? No
    ///         (4 &gt; 3), so <c>b1</c> search continues from the same reference index but the
    ///         color now matches (black at index 0 already consumed as b1 above) - working
    ///         through <see cref="PdfDocument"/>'s own <c>FindB1B2</c> logic by hand gives
    ///         <c>b1=8, b2=8</c>; <c>a1=8</c> (no further row-2 change);
    ///         <c>delta=8-8=0</c> -&gt; V0 (bit <c>1</c>), <c>a0=8</c>, row done. Bits:
    ///         <c>010</c> + <c>1</c> = <c>0101</c> (4 bits).
    ///     </para>
    ///     <para>
    ///         Running total: 12 + 4 = 16 bits; bits 8-15 (<c>11110101</c>) = <c>0xF5</c> (the
    ///         second byte).
    ///     </para>
    ///     <para>
    ///         <strong>Row 3</strong> (reference = row 2's changes <c>[3, 8]</c>, changing
    ///         element at 5): <c>a0=-1</c>, white, <c>b1=3, b2=8</c>; <c>a1=5</c>;
    ///         <c>delta=5-3=2</c> -&gt; VR2 (code <c>000011</c>, length 6), <c>a0=5</c>, color
    ///         -&gt; black. Second element: <c>b1=8, b2=8</c>; <c>a1=8</c>; <c>delta=0</c> -&gt;
    ///         V0 (bit <c>1</c>), <c>a0=8</c>, row done. Bits: <c>000011</c> + <c>1</c> =
    ///         <c>0000111</c> (7 bits).
    ///     </para>
    ///     <para>
    ///         Running total: 16 + 7 = 23 bits, zero-padded to 24: the final 8 bits are
    ///         <c>00001110</c> = <c>0x0E</c>. Final expected encoded bytes:
    ///         <c>0x36 0xF5 0x0E</c> - exactly matching both this hand trace and the
    ///         independent Python prototype's output (confidence: high - every single bit of
    ///         all 23 was traced by hand above, not merely asserted).
    ///     </para>
    /// </remarks>
    [Fact]
    public void PdfDocument_Images_DoOperator_CcittFaxGroup4_PlacesExpectedPixels()
    {
        // Arrange
        var pixels = new bool[8, 4];
        for (var y = 0; y < 4; y++)
        {
            for (var x = 0; x < 8; x++)
            {
                pixels[x, y] = y switch
                {
                    0 or 1 => x >= 4,
                    2 => x >= 3,
                    _ => x >= 5,
                };
            }
        }

        var encoded = EncodeCcittGroup4ForTest(pixels);

        // Assert the hand-derived test vector itself, before even reaching the decoder.
        Assert.Equal<byte>([0x36, 0xF5, 0x0E], encoded);

        // Act
        using var surface = RenderCcittFaxImage(8, 4, encoded);

        // Assert: white -> (255,255,255,255); black -> (0,0,0,255) under the default /BlackIs1.
        var white = new Canvas.Rgba32(255, 255, 255, 255);
        var black = new Canvas.Rgba32(0, 0, 0, 255);
        Assert.Equal(white, surface[0, 0]);
        Assert.Equal(black, surface[4, 0]);
        Assert.Equal(white, surface[0, 1]);
        Assert.Equal(black, surface[4, 1]);
        Assert.Equal(white, surface[2, 2]);
        Assert.Equal(black, surface[3, 2]);
        Assert.Equal(white, surface[4, 3]);
        Assert.Equal(black, surface[5, 3]);
    }

    /// <summary>Proves that <c>/Decode [1 0]</c> on a <c>CCITTFaxDecode</c> image swaps black and white.</summary>
    [Fact]
    public void PdfDocument_Images_DoOperator_CcittFaxWithDecode_InvertsPixels()
    {
        // Arrange: the same hand-verified 8x4 pattern as the Group 4 test above.
        var pixels = new bool[8, 4];
        for (var y = 0; y < 4; y++)
        {
            for (var x = 0; x < 8; x++)
            {
                pixels[x, y] = y switch
                {
                    0 or 1 => x >= 4,
                    2 => x >= 3,
                    _ => x >= 5,
                };
            }
        }

        // Act
        using var surface = RenderCcittFaxImage(8, 4, EncodeCcittGroup4ForTest(pixels), extraImageEntries: "/Decode [1 0]");

        // Assert: black is now white and white is now black.
        Assert.Equal(new Canvas.Rgba32(0, 0, 0, 255), surface[0, 0]);
        Assert.Equal(new Canvas.Rgba32(255, 255, 255, 255), surface[4, 0]);
        Assert.Equal(new Canvas.Rgba32(0, 0, 0, 255), surface[2, 2]);
        Assert.Equal(new Canvas.Rgba32(255, 255, 255, 255), surface[3, 2]);
    }

    /// <summary>Proves that <c>/Decode [2 0]</c> on a 2-bit <c>/Indexed</c> image remaps the palette indices.</summary>
    [Fact]
    public void PdfDocument_Images_DoOperator_IndexedWithDecode_RemapsIndices()
    {
        // Arrange: 2x1 image of 2-bit indices (0, 3) over a 3-entry palette (red/green/blue).
        // /Decode [2 0] maps raw 0 -> 2 and raw 3 (the maximum) -> 0.
        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 2 /Height 1 /Decode [2 0] "
            + "/ColorSpace [/Indexed /DeviceRGB 2 <FF000000FF000000FF>] /BitsPerComponent 2 /Filter /FlateDecode",
            ZlibCompress([0b0011_0000]));
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "100 0 0 100 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert
        AssertNear(new Canvas.Rgba32(0, 0, 255, 255), surface[25, 50]);
        AssertNear(new Canvas.Rgba32(255, 0, 0, 255), surface[75, 50]);
    }

    /// <summary>Proves that the default (absent) <c>/BlackIs1</c> maps a physically black pixel to packed bit <c>0</c> (and a decoded gray value of <c>0</c>).</summary>
    [Fact]
    public void PdfDocument_Images_DoOperator_CcittFaxBlackIs1Default_MapsZeroBitToBlack()
    {
        // Arrange: same 8x4 pattern/encoding as the hand-verified test above.
        var pixels = new bool[8, 4];
        for (var y = 0; y < 4; y++)
        {
            for (var x = 0; x < 8; x++)
            {
                pixels[x, y] = x >= 4;
            }
        }

        var encoded = EncodeCcittGroup4ForTest(pixels);

        // Act
        using var surface = RenderCcittFaxImage(8, 4, encoded);

        // Assert: default /BlackIs1 (absent -> false) -> black pixel -> gray 0.
        Assert.Equal(new Canvas.Rgba32(255, 255, 255, 255), surface[0, 0]);
        Assert.Equal(new Canvas.Rgba32(0, 0, 0, 255), surface[4, 0]);
    }

    /// <summary>Proves that <c>/BlackIs1 true</c> inverts the polarity of the identical encoded bit stream relative to the default.</summary>
    [Fact]
    public void PdfDocument_Images_DoOperator_CcittFaxBlackIs1True_InvertsPolarity()
    {
        // Arrange: the exact same encoded bytes as the Default test above.
        var pixels = new bool[8, 4];
        for (var y = 0; y < 4; y++)
        {
            for (var x = 0; x < 8; x++)
            {
                pixels[x, y] = x >= 4;
            }
        }

        var encoded = EncodeCcittGroup4ForTest(pixels);

        // Act
        using var surface = RenderCcittFaxImage(8, 4, encoded, " /BlackIs1 true");

        // Assert: polarity inverted relative to the default-/BlackIs1 test - the physically black
        // run (x >= 4) now decodes to gray 255 (white), and the physically white run to gray 0.
        Assert.Equal(new Canvas.Rgba32(0, 0, 0, 255), surface[0, 0]);
        Assert.Equal(new Canvas.Rgba32(255, 255, 255, 255), surface[4, 0]);
    }

    /// <summary>Proves that non-byte-aligned <c>/Columns</c> values (not a multiple of 8) still decode every row's correct pixel colors, with no padding-bit leakage.</summary>
    [Theory]
    [InlineData(10)]
    [InlineData(20)]
    public void PdfDocument_Images_DoOperator_CcittFaxNonByteAlignedColumns_DecodesExpectedRowPadding(int columns)
    {
        // Arrange: 3 rows, each with a single black run covering the row's final 3 columns (and
        // shifted by 1 column between rows, to force real 2D vertical-mode coding rather than
        // every row trivially matching its reference) - deliberately placed across the
        // not-a-multiple-of-8 /Columns boundary so a padding-bit bug would corrupt either this
        // run or the next row's leading pixels.
        var pixels = new bool[columns, 3];
        for (var y = 0; y < 3; y++)
        {
            var blackStart = columns - 3 - y;
            for (var x = 0; x < columns; x++)
            {
                pixels[x, y] = x >= blackStart;
            }
        }

        var encoded = EncodeCcittGroup4ForTest(pixels);

        // Act
        using var surface = RenderCcittFaxImage(columns, 3, encoded);

        // Assert: every column of every row matches the source pattern exactly.
        var white = new Canvas.Rgba32(255, 255, 255, 255);
        var black = new Canvas.Rgba32(0, 0, 0, 255);
        for (var y = 0; y < 3; y++)
        {
            var blackStart = columns - 3 - y;
            for (var x = 0; x < columns; x++)
            {
                Assert.Equal(x >= blackStart ? black : white, surface[x, y]);
            }
        }
    }

    /// <summary>
    ///     Proves that <c>Do</c> decodes a Group 4 (T.6 MMR) <c>CCITTFaxDecode</c> image XObject
    ///     whose second row decodes via a <c>Pass</c> mode element, and places the expected
    ///     black/white pixels at specific <c>(x, y)</c> coordinates.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         None of this file's other CCITTFaxDecode tests happen to force a <c>Pass</c> mode
    ///         element (ITU-T T.6's "the current run extends past the reference line's <c>b2</c>
    ///         changing element without itself changing color" case), so this test uses a
    ///         dedicated hand-derived literal byte array (not <see cref="EncodeCcittGroup4ForTest"/>
    ///         - that test-only encoder's own output for this exact pattern was independently
    ///         cross-checked against the hand trace below and happens to match, but the literal
    ///         bytes are asserted directly so this test's evidence does not depend on the test
    ///         encoder's own correctness).
    ///     </para>
    ///     <para>
    ///         Pattern (<c>W</c>=white, <c>B</c>=black), 8 columns x 2 rows:
    ///         <code>
    ///         row 0: W W B B W W W W   (changing elements at x=2, x=4)
    ///         row 1: W W W W W W W W   (no changing element - all white)
    ///         </code>
    ///     </para>
    ///     <para>
    ///         <strong>Row 0</strong> (reference line empty, i.e. <c>b1=b2=8</c>): first element:
    ///         <c>a0=-1</c>, white; <c>a1=2</c>; <c>delta = a1 - b1 = 2 - 8 = -6</c>, outside
    ///         <c>[-3, 3]</c> -&gt; Horizontal: run1 (white) = <c>2</c> -&gt; code <c>0111</c>
    ///         (length 4); run2 (black) = <c>4 - 2 = 2</c> -&gt; code <c>11</c> (length 2). Bits:
    ///         Horizontal <c>001</c> + white-2 <c>0111</c> + black-2 <c>11</c> = <c>0010111 11</c>
    ///         (9 bits), <c>a0</c> becomes 4. Second element: <c>b1=b2=8</c> (reference exhausted);
    ///         <c>a1=8</c> (sentinel); <c>delta=0</c> -&gt; V0 (bit <c>1</c>), <c>a0=8</c>, row
    ///         done. Row 0 bits: <c>0010111111</c> (10 bits).
    ///     </para>
    ///     <para>
    ///         <strong>Row 1</strong> (reference <c>[2, 4]</c>): first element: <c>a0=-1</c>,
    ///         white; <c>FindB1B2([2,4], a0=-1, isBlack=false)</c> walks <c>idx</c> from 0 (no
    ///         reference element <c>&lt;= -1</c>); the color at <c>idx=0</c> is black (even index
    ///         = black, per <c>FindB1B2</c>'s own color-parity convention), which already differs
    ///         from the current white, so <c>idx</c> is <strong>not</strong> incremented:
    ///         <c>b1 = referenceChanges[0] = 2</c>, <c>b2 = referenceChanges[1] = 4</c>. Row 1 has
    ///         no changing element at all, so its next change (conceptually at <c>columns</c>,
    ///         i.e. 8) is strictly greater than <c>b2 = 4</c> - exactly ITU-T T.6's Pass condition
    ///         - so <c>Pass</c> is coded (<c>0001</c>, 4 bits), advancing <c>a0</c> to
    ///         <c>b2 = 4</c> without emitting any changing element. Second element: <c>b1=b2=8</c>
    ///         (no further reference elements remain past index 2); <c>a1=8</c>; <c>delta=0</c>
    ///         -&gt; V0 (bit <c>1</c>), <c>a0=8</c>, row done. Row 1 bits: <c>00011</c> (5 bits).
    ///     </para>
    ///     <para>
    ///         Row 0 (10 bits) + row 1 (5 bits) = 15 bits, zero-padded to 16: <c>0010111111000110</c>
    ///         -&gt; bytes <c>0x2F, 0xC6</c>. This was independently re-verified by stepping a
    ///         from-scratch Python re-implementation of <see cref="PdfDocument"/>'s own
    ///         <c>ReadMode</c>/<c>FindB1B2</c>/<c>DecodeCcittRow</c> logic through these exact
    ///         bytes, which printed each decoded mode in turn and confirmed the second row's
    ///         very first coding element is read as <c>Pass</c> before producing the expected
    ///         <c>[2, 4]</c> / all-white rows.
    ///     </para>
    /// </remarks>
    [Fact]
    public void PdfDocument_Images_DoOperator_CcittFaxPassModeElement_PlacesExpectedPixels()
    {
        // Arrange
        var pixels = new bool[8, 2];
        for (var x = 0; x < 8; x++)
        {
            pixels[x, 0] = x is 2 or 3;
            pixels[x, 1] = false;
        }

        var encoded = EncodeCcittGroup4ForTest(pixels);

        // Assert the hand-derived test vector itself, before even reaching the decoder.
        Assert.Equal<byte>([0x2F, 0xC6], encoded);

        // Act
        using var surface = RenderCcittFaxImage(8, 2, encoded);

        // Assert: row 0 is W W B B W W W W; row 1 (decoded via a Pass mode element) is all white.
        var white = new Canvas.Rgba32(255, 255, 255, 255);
        var black = new Canvas.Rgba32(0, 0, 0, 255);
        Assert.Equal(white, surface[0, 0]);
        Assert.Equal(white, surface[1, 0]);
        Assert.Equal(black, surface[2, 0]);
        Assert.Equal(black, surface[3, 0]);
        Assert.Equal(white, surface[4, 0]);
        Assert.Equal(white, surface[7, 0]);
        Assert.Equal(white, surface[0, 1]);
        Assert.Equal(white, surface[3, 1]);
        Assert.Equal(white, surface[7, 1]);
    }

    /// <summary>
    ///     Proves that <c>CCITTFaxDecode</c> with <c>/EncodedByteAlign true</c> actually invokes
    ///     <c>AlignToByte</c> before each row (not merely happens to work by coincidence): the
    ///     second row's leading padding bits after row 0 are deliberately non-zero garbage, which
    ///     would corrupt row 1's decode if <c>AlignToByte</c> were not called (or were a no-op
    ///     bug) - the test still recovers the exact same expected pixels as
    ///     <see cref="PdfDocument_Images_DoOperator_CcittFaxPassModeElement_PlacesExpectedPixels"/>,
    ///     proving the garbage bits were correctly skipped rather than misinterpreted as row 1
    ///     data.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Uses the same 8x2 pattern as the Pass-mode test above, but with <c>/Rows</c>
    ///         byte-aligned independently rather than packed back-to-back: row 0's 10 bits
    ///         (<c>0010111111</c>) occupy byte 0 (<c>00101111</c> = <c>0x2F</c>) plus 2 bits into
    ///         byte 1. Byte 1's remaining 6 bits are deliberately set to non-zero garbage
    ///         (<c>111111</c>, not the zero padding a decoder might coincidentally tolerate) -
    ///         byte 1 = <c>11111111</c> = <c>0xFF</c>. Row 1's own 5 bits (<c>00011</c>) plus 3
    ///         zero pad bits then form byte 2: <c>00011000</c> = <c>0x18</c>. Final bytes:
    ///         <c>0x2F, 0xFF, 0x18</c>. This literal byte array (not produced by
    ///         <see cref="EncodeCcittGroup4ForTest"/>, since that test-only helper has no
    ///         per-row byte-alignment/padding concept) was independently re-verified by stepping
    ///         the same from-scratch Python re-implementation referenced above through these
    ///         exact bytes with byte-alignment applied before each row, which confirmed byte 1 is
    ///         skipped in its entirety (regardless of its garbage content) and row 1 still decodes
    ///         to the expected all-white, Pass-mode-driven result.
    ///     </para>
    /// </remarks>
    [Fact]
    public void PdfDocument_Images_DoOperator_CcittFaxEncodedByteAlignTrue_SkipsRowPaddingBits()
    {
        // Arrange: hand-derived bytes - see remarks above for the full bit-level derivation.
        byte[] encoded = [0x2F, 0xFF, 0x18];

        // Act
        using var surface = RenderCcittFaxImage(8, 2, encoded, " /EncodedByteAlign true");

        // Assert: identical expected pixels to the Pass-mode test above.
        var white = new Canvas.Rgba32(255, 255, 255, 255);
        var black = new Canvas.Rgba32(0, 0, 0, 255);
        Assert.Equal(white, surface[0, 0]);
        Assert.Equal(white, surface[1, 0]);
        Assert.Equal(black, surface[2, 0]);
        Assert.Equal(black, surface[3, 0]);
        Assert.Equal(white, surface[4, 0]);
        Assert.Equal(white, surface[7, 0]);
        Assert.Equal(white, surface[0, 1]);
        Assert.Equal(white, surface[3, 1]);
        Assert.Equal(white, surface[7, 1]);
    }

    /// <summary>
    ///     Proves that a <c>CCITTFaxDecode</c> image with an oversized <c>/Columns</c>/<c>/Rows</c> is
    ///     not drawn and is noted as malformed before <c>DecodeCcittFax</c> ever
    ///     allocates its internal output buffer sized by those attacker-controlled values - the
    ///     bounds-check must run before the decode call, not merely before the later
    ///     <c>new Surface(...)</c> call - and the page is still rendered.
    /// </summary>
    [Fact]
    public void PdfDocument_Images_CcittFaxOversizedDimensions_SkipsImageBeforeDecoding()
    {
        // Arrange: /Columns and /Rows both declare a value far beyond Surface.MaxDimension; the
        // stream bytes themselves can be tiny/garbage since the decoder must never be reached.
        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 "
            + "/Filter /CCITTFaxDecode /DecodeParms << /K -1 /Columns 1000000 /Rows 1000000 >>",
            [0x00]);

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "100 0 0 100 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-image-malformed", outcome.FirstCode);
        Assert.Contains("exceed the maximum supported size", outcome.Notes[0].Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Proves that a <c>CCITTFaxDecode</c> image with <c>/Columns 0</c> is not drawn and is noted as
    ///     malformed before <c>DecodeCcittFax</c> ever allocates its
    ///     internal output buffer (sized <c>rowBytes * rows</c>) using that invalid dimension.
    /// </summary>
    [Fact]
    public void PdfDocument_Images_CcittFaxZeroColumns_SkipsImageAndNotesMalformedData()
    {
        // Arrange: /Columns 0 is neither oversized nor negative, but still an invalid dimension
        // that must be rejected before DecodeCcittFax's buffer allocation and row-decoding loop.
        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 "
            + "/Filter /CCITTFaxDecode /DecodeParms << /K -1 /Columns 0 /Rows 1 >>",
            [0x00]);

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "100 0 0 100 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-image-malformed", outcome.FirstCode);
    }

    /// <summary>
    ///     Proves that a <c>CCITTFaxDecode</c> image with a negative <c>/Columns</c> is not drawn and is noted as
    ///     malformed before <c>DecodeCcittFax</c> ever allocates its
    ///     internal output buffer using that invalid dimension. (A negative <c>/Rows</c> cannot
    ///     reach this check as a negative value: unlike <c>/Columns</c>, an absent-or-non-positive
    ///     <c>/Rows</c> falls back to the already-validated-positive <c>/Height</c> before this
    ///     check runs, so only <c>/Columns</c> can carry a crafted negative value this far.)
    /// </summary>
    [Fact]
    public void PdfDocument_Images_CcittFaxNegativeColumns_SkipsImageAndNotesMalformedData()
    {
        // Arrange: a negative /Columns value reaches this check unchanged via GetIntEntry.
        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 "
            + "/Filter /CCITTFaxDecode /DecodeParms << /K -1 /Columns -1 /Rows 1 >>",
            [0x00]);

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "100 0 0 100 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-image-malformed", outcome.FirstCode);
    }

    /// <summary>Proves that an image XObject with <c>CCITTFaxDecode</c> combined with another filter is not drawn and is noted as malformed, rather than failing the page.</summary>
    [Fact]
    public void PdfDocument_Images_CcittFaxCombinedWithAnotherFilter_SkipsImageAndNotesMalformedData()
    {
        // Arrange
        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 8 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 "
            + "/Filter [/FlateDecode /CCITTFaxDecode] /DecodeParms [null << /K -1 /Columns 8 /Rows 1 >>]",
            ZlibCompress([0x00]));

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "100 0 0 100 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-image-malformed", outcome.FirstCode);
    }

    /// <summary>Proves that an image XObject with an unsupported <c>/BitsPerComponent</c> is not drawn and the unsupported feature <c>pdf-image-bitdepth-3</c> is noted, rather than failing the page.</summary>
    [Fact]
    public void PdfDocument_Images_UnsupportedBitsPerComponent_SkipsImageAndNotesUnsupportedFeature()
    {
        // Arrange
        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 3 /Filter /FlateDecode",
            ZlibCompress([0x00]));

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "100 0 0 100 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-image-bitdepth-3", outcome.FirstCode);
        Assert.Equal(ImageSources.ImageDiagnosticSeverity.Unsupported, outcome.FirstSeverity);
    }

    /// <summary>Proves that an image XObject with an unsupported <c>/ColorSpace</c> is not drawn and the unsupported feature is noted, rather than failing the page.</summary>
    [Fact]
    public void PdfDocument_Images_UnsupportedColorSpace_SkipsImageAndNotesUnsupportedFeature()
    {
        // Arrange: an unknown color-space family is unsupported (unlike /CalRGB, /CalGray, /Lab,
        // /Separation and /DeviceN - see PdfDocumentColorSpaceTests).
        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace [/Bogus /Spot] /BitsPerComponent 8 /Filter /FlateDecode",
            ZlibCompress([0x00]));

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "100 0 0 100 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-colorspace-Bogus", outcome.FirstCode);
        Assert.Equal(ImageSources.ImageDiagnosticSeverity.Unsupported, outcome.FirstSeverity);
    }

    /// <summary>Proves that a raw image XObject with no <c>/ColorSpace</c> is not drawn and is noted as malformed data, rather than failing the page.</summary>
    [Fact]
    public void PdfDocument_Images_MissingColorSpace_SkipsImageAndNotesMalformedData()
    {
        // Arrange: a 1x1 raw image whose dictionary has no /ColorSpace.
        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 1 /Height 1 /BitsPerComponent 8 /Filter /FlateDecode",
            ZlibCompress([0x00]));

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "100 0 0 100 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-image-malformed", outcome.FirstCode);
        Assert.Equal(ImageSources.ImageDiagnosticSeverity.Warning, outcome.FirstSeverity);
    }

    /// <summary>Proves that a <c>CCITTFaxDecode</c> image whose <c>/ColorSpace</c> has more than one component is not drawn and the unsupported feature is noted.</summary>
    [Fact]
    public void PdfDocument_Images_CcittFaxMultiComponentColorSpace_SkipsImageAndNotesUnsupportedFeature()
    {
        // Arrange: Group 4 data (a valid all-white row) declared as DeviceRGB, which has 3 components.
        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 8 /Height 1 /ColorSpace /DeviceRGB /BitsPerComponent 1 "
            + "/Filter /CCITTFaxDecode /DecodeParms << /K -1 /Columns 8 /Rows 1 >>",
            EncodeCcittGroup4ForTest(new bool[8, 1]));

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "100 0 0 100 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-ccittfax-colorspace", outcome.FirstCode);
        Assert.Equal(ImageSources.ImageDiagnosticSeverity.Unsupported, outcome.FirstSeverity);
    }

    /// <summary>Proves that <c>Do</c> with a name not declared in <c>/Resources/XObject</c> is tolerated (PdfKit reports a missing resource): the page renders without throwing.</summary>
    [Fact]
    public void PdfDocument_Images_DoOperator_UndefinedXObjectName_IsTolerated()
    {
        // Arrange
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/NotDeclared Do",
            "/XObject << >>",
            []);

        // Act
        using var stream = new MemoryStream(bytes);
        using var document = PdfDocument.Open(stream);
        using var surface = document.Render(0, 100, 100, Transparent);

        // Assert
        Assert.Equal(default, surface[50, 50]);
        Assert.Contains(document.ContentIssues, issue => issue.Kind == DemaConsulting.PdfKit.PdfContentIssueKind.MissingResource);
    }

    /// <summary>Proves that <c>Do</c> on a <c>/Subtype /Form</c> XObject executes its nested content stream, painting at the expected device pixel and leaving pixels outside the painted rectangle untouched.</summary>
    [Fact]
    public void PdfDocument_Images_DoOperator_FormXObject_PaintsNestedContentStream()
    {
        // Arrange: a Form whose own content stream fills a centered rectangle.
        var formStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Form /BBox [0 0 100 100]",
            "10 10 80 80 re f"u8.ToArray());

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/Fm0 Do",
            "/XObject << /Fm0 5 0 R >>",
            [formStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: the rectangle's device footprint is painted; outside it is left blank.
        Assert.Equal(Black, surface[50, 50]);
        Assert.Equal(default, surface[5, 5]);
    }

    /// <summary>Proves that a Form XObject's own <c>/Matrix</c> is concatenated into the CTM using the same left-multiply convention as <c>cm</c>, before the CTM in effect when <c>Do</c> was invoked.</summary>
    [Fact]
    public void PdfDocument_Images_DoOperator_FormXObjectWithMatrix_AppliesMatrixToNestedContent()
    {
        // Arrange: the Form's own /Matrix translates its content by (40, 40) user-space units.
        var formStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Form /BBox [0 0 100 100] /Matrix [1 0 0 1 40 40]",
            "0 0 10 10 re f"u8.ToArray());

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/Fm0 Do",
            "/XObject << /Fm0 5 0 R >>",
            [formStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: the translated rectangle (device x:40-50, y:50-60) is painted; the
        // un-translated rectangle's device position (x:0-10, y:90-100) is left blank, proving
        // the /Matrix was actually applied (not silently ignored).
        Assert.Equal(Black, surface[45, 55]);
        Assert.Equal(default, surface[5, 95]);
    }

    /// <summary>Proves that a Form XObject with no <c>/Resources</c> entry of its own falls back to (and successfully resolves against) the invoking content stream's <c>/Resources</c>.</summary>
    [Fact]
    public void PdfDocument_Images_DoOperator_FormXObjectWithoutOwnResources_FallsBackToInvokingResources()
    {
        // Arrange: the Form declares no /Resources of its own, so its "/CS1 cs" must resolve
        // against the invoking page's /Resources/ColorSpace.
        var formStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Form /BBox [0 0 100 100]",
            "/CS1 cs 1 0 0 sc 10 10 80 80 re f"u8.ToArray());

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/Fm0 Do",
            "/ColorSpace << /CS1 /DeviceRGB >> /XObject << /Fm0 5 0 R >>",
            [formStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: /CS1 resolved to DeviceRGB (3 operands accepted by "sc"), painting red.
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[50, 50]);
    }

    /// <summary>Proves that a Form XObject's own <c>/Resources</c> takes precedence over the invoking content stream's <c>/Resources</c> when both declare the same color-space name.</summary>
    [Fact]
    public void PdfDocument_Images_DoOperator_FormXObjectWithOwnResources_TakesPrecedenceOverInvokingResources()
    {
        // Arrange: the page declares /CS1 as DeviceGray (1 component); the Form declares its own
        // /CS1 as DeviceRGB (3 components). "/CS1 cs 1 0 0 sc" supplies 3 numeric operands -
        // this only succeeds (rather than throwing for a wrong operand count) if the Form's own
        // /Resources definition is consulted, not the page's.
        var formStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Form /BBox [0 0 100 100] /Resources << /ColorSpace << /CS1 /DeviceRGB >> >>",
            "/CS1 cs 1 0 0 sc 10 10 80 80 re f"u8.ToArray());

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/Fm0 Do",
            "/ColorSpace << /CS1 /DeviceGray >> /XObject << /Fm0 5 0 R >>",
            [formStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[50, 50]);
    }

    /// <summary>Proves that a two-level-deep nested Form XObject paints at the correctly compounded transform, and that the invoking content stream's own painting after <c>Do</c> returns is unaffected by the nested Forms' CTM mutations.</summary>
    [Fact]
    public void PdfDocument_Images_DoOperator_NestedFormXObjects_RestoresGraphicsStateAfterReturn()
    {
        // Arrange: the page invokes an outer Form (/Fm0), which applies "2 0 0 2 0 0 cm" and
        // invokes an inner Form (/Fm1), which paints a rectangle in its own content stream; the
        // page then paints its own rectangle after /Fm0's Do returns.
        var outerFormStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Form /BBox [0 0 100 100]",
            "2 0 0 2 0 0 cm /Fm1 Do"u8.ToArray());
        var innerFormStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Form /BBox [0 0 100 100]",
            "5 5 10 10 re f"u8.ToArray());

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/Fm0 Do 40 10 5 5 re f",
            "/XObject << /Fm0 5 0 R /Fm1 6 0 R >>",
            [outerFormStream, innerFormStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: the inner Form's rectangle, scaled 2x by the outer Form's "cm", lands at
        // device (10,70)-(30,90) - its center is painted.
        Assert.Equal(Black, surface[20, 80]);

        // Assert: the page's own rectangle (painted after /Fm0's Do returns) lands at its own
        // normal, unscaled device position (40,85)-(45,90) - proving the outer Form's "cm" did
        // not leak back out into the invoking stream's graphics state.
        Assert.Equal(Black, surface[42, 87]);

        // Assert: the device position the page's rectangle would occupy if the 2x scale had
        // leaked ((80,70)-(90,80)) is left blank.
        Assert.Equal(default, surface[85, 75]);
    }

    /// <summary>Proves that a non-group Form XObject's content is clipped to its <c>/BBox</c> (ISO 32000-1 8.10.1): a rectangle larger than the <c>/BBox</c> paints only inside it.</summary>
    [Fact]
    public void PdfDocument_Images_DoOperator_FormXObject_ClipsContentToBBox()
    {
        // Arrange: the Form's /BBox is (20,20)-(60,60); its content fills far beyond that.
        var formStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Form /BBox [20 20 60 60]",
            "-1000 -1000 3000 3000 re f"u8.ToArray());

        var bytes = BuildSinglePagePdfWithResources(100, 100, "/Fm0 Do", "/XObject << /Fm0 5 0 R >>", [formStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: painted inside the /BBox (device x:20-60, y:40-80), blank on every side outside it.
        Assert.Equal(Black, surface[40, 60]);
        Assert.Equal(default, surface[10, 60]);
        Assert.Equal(default, surface[70, 60]);
        Assert.Equal(default, surface[40, 90]);
        Assert.Equal(default, surface[40, 30]);
    }

    /// <summary>Proves that a Form XObject's <c>/BBox</c> is transformed by the Form's <c>/Matrix</c> and the CTM at the <c>Do</c> when clipping (scale).</summary>
    [Fact]
    public void PdfDocument_Images_DoOperator_FormXObjectWithScaleMatrix_ClipsToTransformedBBox()
    {
        // Arrange: /BBox (0,0)-(20,20) scaled 2x by /Matrix, then 1x by the page CTM = (0,0)-(40,40).
        var formStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Form /BBox [0 0 20 20] /Matrix [2 0 0 2 0 0]",
            "-1000 -1000 3000 3000 re f"u8.ToArray());

        var bytes = BuildSinglePagePdfWithResources(100, 100, "/Fm0 Do", "/XObject << /Fm0 5 0 R >>", [formStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: painted in device x:0-40, y:60-100 - beyond the unscaled /BBox (x:0-20) but
        // not beyond the scaled one.
        Assert.Equal(Black, surface[30, 70]);
        Assert.Equal(default, surface[50, 70]);
        Assert.Equal(default, surface[30, 50]);
    }

    /// <summary>Proves that a skewed Form XObject clips to the transformed parallelogram, not to its axis-aligned bounds.</summary>
    [Fact]
    public void PdfDocument_Images_DoOperator_FormXObjectWithSkewMatrix_ClipsToParallelogram()
    {
        // Arrange: /Matrix [1 0 1 1 0 0] maps (x,y) to (x+y,y), so the (0,0)-(20,20) /BBox becomes
        // a parallelogram: at user y=10 it spans x:10-30.
        var formStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Form /BBox [0 0 20 20] /Matrix [1 0 1 1 0 0]",
            "-1000 -1000 3000 3000 re f"u8.ToArray());

        var bytes = BuildSinglePagePdfWithResources(100, 100, "/Fm0 Do", "/XObject << /Fm0 5 0 R >>", [formStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: along device y=90 (user y=10) only x:10-30 is painted, although the
        // parallelogram's axis-aligned bounds span x:0-40.
        Assert.Equal(Black, surface[20, 90]);
        Assert.Equal(default, surface[5, 90]);
        Assert.Equal(default, surface[35, 90]);
    }

    /// <summary>Proves that nested non-group Form XObjects are clipped to the intersection of every enclosing <c>/BBox</c>.</summary>
    [Fact]
    public void PdfDocument_Images_DoOperator_NestedFormXObjects_ClipToIntersectionOfBBoxes()
    {
        // Arrange: the outer /BBox spans x:0-60 and the inner /BBox x:40-100, so only x:40-60 survives.
        var outerFormStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Form /BBox [0 0 60 100]",
            "/Fm1 Do"u8.ToArray());
        var innerFormStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Form /BBox [40 0 100 100]",
            "0 0 100 100 re f"u8.ToArray());

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/Fm0 Do",
            "/XObject << /Fm0 5 0 R /Fm1 6 0 R >>",
            [outerFormStream, innerFormStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert
        Assert.Equal(Black, surface[50, 50]);
        Assert.Equal(default, surface[30, 50]);
        Assert.Equal(default, surface[80, 50]);
    }

    /// <summary>Proves that a Form XObject with no (or a malformed) <c>/BBox</c> is tolerated: no extra clip is applied and its content paints unclipped.</summary>
    [Theory]
    [InlineData("/Type /XObject /Subtype /Form")]
    [InlineData("/Type /XObject /Subtype /Form /BBox [0 0 20]")]
    public void PdfDocument_Images_DoOperator_FormXObjectWithoutUsableBBox_PaintsUnclipped(string formDictionary)
    {
        // Arrange
        var formStream = BuildStreamObjectBody(formDictionary, "0 0 100 100 re f"u8.ToArray());

        var bytes = BuildSinglePagePdfWithResources(100, 100, "/Fm0 Do", "/XObject << /Fm0 5 0 R >>", [formStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: the whole page is painted.
        Assert.Equal(Black, surface[5, 5]);
        Assert.Equal(Black, surface[95, 95]);
    }

    /// <summary>Proves that a Form XObject that invokes itself is tolerated (PdfKit skips the cycle and reports a recursive form) rather than hanging or crashing the process: the page renders without throwing.</summary>
    [Fact]
    public void PdfDocument_Images_DoOperator_SelfReferencingFormXObject_IsSkipped()
    {
        // Arrange: a Form XObject that invokes itself by name, falling back to the invoking
        // page's /Resources/XObject (which declares it).
        var selfReferencingFormStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Form /BBox [0 0 100 100]",
            "/FmSelf Do"u8.ToArray());

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/FmSelf Do",
            "/XObject << /FmSelf 5 0 R >>",
            [selfReferencingFormStream]);

        // Act
        using var stream = new MemoryStream(bytes);
        using var document = PdfDocument.Open(stream);
        using var surface = document.Render(0, 100, 100, Transparent);

        // Assert
        Assert.Equal(100, surface.Width);
        Assert.Contains(document.ContentIssues, issue => issue.Kind == DemaConsulting.PdfKit.PdfContentIssueKind.RecursiveForm);
    }

    /// <summary>Proves that an image XObject declaring <c>/Width</c>/<c>/Height</c> beyond <see cref="Canvas.Surface.MaxDimension"/> is not drawn and is noted as malformed, instead of allocating an unbounded decode buffer.</summary>
    [Fact]
    public void PdfDocument_Images_DoOperator_WidthExceedsMaxDimension_SkipsImageAndNotesMalformedData()
    {
        // Arrange: /Width is declared far beyond Surface.MaxDimension; the stream itself can be
        // empty/tiny, since the dimension guard must fire before any pixel data is read.
        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 100000000 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8",
            []);

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-image-malformed", outcome.FirstCode);
    }

    /// <summary>Proves that an image XObject whose decoded sample data is shorter than its declared <c>/Width</c>/<c>/Height</c>/<c>/ColorSpace</c> require (a truncated stream) is not drawn and is noted as malformed, instead of failing the page with a raw <see cref="IndexOutOfRangeException"/>.</summary>
    [Fact]
    public void PdfDocument_Images_DoOperator_TruncatedSampleData_SkipsImageAndNotesMalformedData()
    {
        // Arrange: a 2x2 DeviceRGB image (needs 12 raw bytes) whose uncompressed stream supplies
        // only a single byte.
        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceRGB /BitsPerComponent 8",
            [0]);

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "100 0 0 100 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-image-malformed", outcome.FirstCode);
    }

    /// <summary>Proves that <c>Do</c> with a malformed (non-1, non-name) operand count/type is tolerated: the page renders without throwing.</summary>
    [Theory]
    [InlineData("Do")]
    [InlineData("/Im0 /Im1 Do")]
    [InlineData("1 Do")]
    public void PdfDocument_Images_DoOperator_MalformedOperandCount_IsTolerated(string content)
    {
        AssertToleratedAndBlank(content);
    }

    /// <summary>
    ///     Renders a blue page background, then a 2x2 image XObject declared by
    ///     <paramref name="imageEntries"/> with the raw (uncompressed) <paramref name="samples"/>, optionally
    ///     with an extra indirect object (<paramref name="extraObject"/>, numbered <c>6 0 obj</c>).
    /// </summary>
    private static Canvas.Surface RenderImageOverBlueBackground(
        string imageEntries, byte[] samples, byte[]? extraObject = null)
    {
        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 2 /Height 2 " + imageEntries, samples);
        List<byte[]> objects = [imageStream];
        if (extraObject is not null)
        {
            objects.Add(extraObject);
        }

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "0 0 1 rg 0 0 100 100 re f 100 0 0 100 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            objects);
        return RenderPdfBytes(bytes);
    }

    /// <summary>
    ///     Proves that an RGB image's <c>/Mask</c> color-key array makes every pixel whose raw components all
    ///     lie within the inclusive ranges transparent (the blue page background shows through), at both range
    ///     edges, while a pixel outside the range in just one component stays opaque (ISO 32000-1 §8.9.6.4).
    /// </summary>
    [Fact]
    public void PdfDocument_Images_ColorKeyMask_Rgb_MasksPixelsInRangeInclusive()
    {
        // Arrange: row 0 = (255,0,0) in range, (0,255,0) out of range; row 1 = (252,3,5) in range
        // (upper edge of the blue range), (255,0,6) out of range by one in the blue component
        byte[] samples = [255, 0, 0, 0, 255, 0, 252, 3, 5, 255, 0, 6];

        // Act
        using var surface = RenderImageOverBlueBackground(
            "/ColorSpace /DeviceRGB /BitsPerComponent 8 /Mask [250 255 0 5 0 5]", samples);

        // Assert
        AssertNear(new Canvas.Rgba32(0, 0, 255, 255), surface[25, 25]);
        AssertNear(new Canvas.Rgba32(0, 255, 0, 255), surface[75, 25]);
        AssertNear(new Canvas.Rgba32(0, 0, 255, 255), surface[25, 75]);
        AssertNear(new Canvas.Rgba32(255, 0, 6, 255), surface[75, 75]);
    }

    /// <summary>
    ///     Proves that an <c>/Indexed</c> image's one-component <c>/Mask</c> range is compared against the
    ///     raw palette index, masking exactly the indices inside the range.
    /// </summary>
    [Fact]
    public void PdfDocument_Images_ColorKeyMask_Indexed_MasksIndexRange()
    {
        // Arrange: palette red/green/blue/yellow; indices 0,1 / 2,3; /Mask [1 2] masks indices 1 and 2
        byte[] samples = [0, 1, 2, 3];

        // Act
        using var surface = RenderImageOverBlueBackground(
            "/ColorSpace [/Indexed /DeviceRGB 3 <FF000000FF000000FFFFFF00>] /BitsPerComponent 8 /Mask [1 2]",
            samples);

        // Assert
        AssertNear(new Canvas.Rgba32(255, 0, 0, 255), surface[25, 25]);
        AssertNear(new Canvas.Rgba32(0, 0, 255, 255), surface[75, 25]);
        AssertNear(new Canvas.Rgba32(0, 0, 255, 255), surface[25, 75]);
        AssertNear(new Canvas.Rgba32(255, 255, 0, 255), surface[75, 75]);
    }

    /// <summary>
    ///     Proves that the color-key range is compared in the image's own <c>/BitsPerComponent</c> units
    ///     (not after scaling to 8 bits): a 1-bit gray image masked by <c>/Mask [1 1]</c> loses its white
    ///     (sample value 1) pixels and keeps its black (0) ones.
    /// </summary>
    [Fact]
    public void PdfDocument_Images_ColorKeyMask_OneBitGray_ComparesRawSampleUnits()
    {
        // Arrange: each 2-pixel row is one byte: row 0 = (1, 0), row 1 = (0, 1)
        byte[] samples = [0b1000_0000, 0b0100_0000];

        // Act
        using var surface = RenderImageOverBlueBackground(
            "/ColorSpace /DeviceGray /BitsPerComponent 1 /Mask [1 1]", samples);

        // Assert
        AssertNear(new Canvas.Rgba32(0, 0, 255, 255), surface[25, 25]);
        AssertNear(new Canvas.Rgba32(0, 0, 0, 255), surface[75, 25]);
        AssertNear(new Canvas.Rgba32(0, 0, 0, 255), surface[25, 75]);
        AssertNear(new Canvas.Rgba32(0, 0, 255, 255), surface[75, 75]);
    }

    /// <summary>
    ///     Proves that an explicit <c>/SMask</c> takes precedence over a <c>/Mask</c> color-key array: a
    ///     fully opaque soft mask keeps every pixel opaque even though the color key matches them all.
    /// </summary>
    [Fact]
    public void PdfDocument_Images_ColorKeyMask_WithSMask_SoftMaskTakesPrecedence()
    {
        // Arrange: every pixel matches the color key, but the soft mask (object 6) is fully opaque
        byte[] samples = [255, 0, 0, 255, 0, 0, 255, 0, 0, 255, 0, 0];
        var softMask = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 8",
            [255, 255, 255, 255]);

        // Act
        using var surface = RenderImageOverBlueBackground(
            "/ColorSpace /DeviceRGB /BitsPerComponent 8 /Mask [250 255 0 5 0 5] /SMask 6 0 R", samples, softMask);

        // Assert
        AssertNear(new Canvas.Rgba32(255, 0, 0, 255), surface[25, 25]);
        AssertNear(new Canvas.Rgba32(255, 0, 0, 255), surface[75, 75]);
    }

    /// <summary>
    ///     Proves that a malformed <c>/Mask</c> array (wrong length for the color space) is ignored: the image
    ///     renders unmasked rather than failing.
    /// </summary>
    [Fact]
    public void PdfDocument_Images_ColorKeyMask_WrongLengthArray_RendersUnmasked()
    {
        // Arrange: an RGB image needs six numbers; two are supplied
        byte[] samples = [255, 0, 0, 255, 0, 0, 255, 0, 0, 255, 0, 0];

        // Act
        using var surface = RenderImageOverBlueBackground(
            "/ColorSpace /DeviceRGB /BitsPerComponent 8 /Mask [0 255]", samples);

        // Assert
        AssertNear(new Canvas.Rgba32(255, 0, 0, 255), surface[25, 25]);
        AssertNear(new Canvas.Rgba32(255, 0, 0, 255), surface[75, 75]);
    }

    /// <summary>
    ///     Proves that a malformed <c>/Mask</c> array (a non-number entry) is ignored: the image renders
    ///     unmasked rather than failing.
    /// </summary>
    [Fact]
    public void PdfDocument_Images_ColorKeyMask_NonNumberEntry_RendersUnmasked()
    {
        // Arrange: an RGB image needs six numbers; the last one is a name
        byte[] samples = [255, 0, 0, 255, 0, 0, 255, 0, 0, 255, 0, 0];

        // Act
        using var surface = RenderImageOverBlueBackground(
            "/ColorSpace /DeviceRGB /BitsPerComponent 8 /Mask [250 255 0 5 0 /Bad]", samples);

        // Assert
        AssertNear(new Canvas.Rgba32(255, 0, 0, 255), surface[25, 25]);
        AssertNear(new Canvas.Rgba32(255, 0, 0, 255), surface[75, 75]);
    }

    /// <summary>
    ///     Proves that a <c>/Mask</c> array with a fractional entry is treated as malformed and ignored:
    ///     <c>[0.9 1.1]</c> must not be truncated into <c>[0 1]</c> and mask pixels the key never named.
    /// </summary>
    [Fact]
    public void PdfDocument_Images_ColorKeyMask_FractionalEntry_RendersUnmasked()
    {
        // Arrange: a gray image whose samples (0 and 1) would both be masked by a truncated [0 1] range
        byte[] samples = [0, 1, 0, 1];

        // Act
        using var surface = RenderImageOverBlueBackground(
            "/ColorSpace /DeviceGray /BitsPerComponent 8 /Mask [0.9 1.1]", samples);

        // Assert: nothing is masked, so the black samples stay opaque over the blue background
        AssertNear(new Canvas.Rgba32(0, 0, 0, 255), surface[25, 25]);
        AssertNear(new Canvas.Rgba32(1, 1, 1, 255), surface[75, 25]);
    }

    /// <summary>
    ///     Proves that a <c>DCTDecode</c> image's <c>/Mask</c> color-key array is not applied: the red JPEG
    ///     renders opaque over the blue background even though the key matches red.
    /// </summary>
    [Fact]
    public void PdfDocument_Images_ColorKeyMask_DctDecodeImage_RendersUnmasked()
    {
        // Arrange: an 8x8 solid red JPEG with a color key that matches red
        var solid = new Canvas.Surface(8, 8);
        for (var y = 0; y < 8; y++)
        {
            for (var x = 0; x < 8; x++)
            {
                solid[x, y] = new Canvas.Rgba32(255, 0, 0, 255);
            }
        }

        using var jpegStream = new MemoryStream();
        JpegCodec.Save(solid, jpegStream, quality: 100);
        var imageStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Image /Width 8 /Height 8 /ColorSpace /DeviceRGB /BitsPerComponent 8 "
            + "/Filter /DCTDecode /Mask [240 255 0 15 0 15]",
            jpegStream.ToArray());
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "0 0 1 rg 0 0 100 100 re f 100 0 0 100 0 0 cm /Im0 Do",
            "/XObject << /Im0 5 0 R >>",
            [imageStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert
        AssertNear(new Canvas.Rgba32(255, 0, 0, 255), surface[50, 50], 8);
    }

    #endregion

    #region Fonts
    /// <summary>
    ///     Proves that a simple font <c>/Subtype</c> this library had no reader for (<c>/MMType1</c>,
    ///     Multiple Master Type 1) is rendered through PdfKit rather than rejected: the page renders without
    ///     throwing, drawing the text with the substitute font.
    /// </summary>
    [Theory]
    [InlineData("MMType1")]
    public void PdfDocument_Fonts_MultipleMasterSubtype_IsRenderedLeniently(string subtype)
    {
        // Arrange
        var fontFileObj = BuildStreamObjectBody(string.Empty, BuildEmbeddedFontBytes([(65, 1)]));
        var descriptorObj = "<< /Type /FontDescriptor /FontFile2 7 0 R >>"u8.ToArray();
        var fontDictObj = System.Text.Encoding.ASCII.GetBytes(
            $"<< /Type /Font /Subtype /{subtype} /BaseFont /Test /FontDescriptor 6 0 R >>");

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf (A) Tj ET", "/Font << /F1 5 0 R >>",
            [fontDictObj, descriptorObj, fontFileObj]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert
        Assert.Equal(100, surface.Width);
    }

    /// <summary>
    ///     Proves that a Standard-14 simple <c>/Subtype /TrueType</c> font (<c>/BaseFont /Helvetica</c>)
    ///     with no embedded <c>/FontFile2</c> resolves via the font resolver of <c>PdfDocument</c>
    ///     (a matching system font, or the bundled Liberation Sans fallback) rather than throwing,
    ///     and paints real visible glyph ink.
    /// </summary>
    [Fact]
    public void PdfDocument_BuildResolvedFont_Standard14NoEmbeddedFont_ResolvesViaFallback()
    {
        // Arrange: /Helvetica, no /FontFile2 - Standard-14, sans-serif, non-bold, non-italic
        var descriptorObj = "<< /Type /FontDescriptor >>"u8.ToArray();
        var fontDictObj =
            "<< /Type /Font /Subtype /TrueType /BaseFont /Helvetica /FirstChar 65 /LastChar 65 /Widths [600] /FontDescriptor 6 0 R >>"u8.ToArray();

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 40 Tf 10 30 Td (A) Tj ET", "/Font << /F1 5 0 R >>",
            [fontDictObj, descriptorObj]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: no exception, and some glyph ink was actually painted somewhere on the canvas
        var paintedAnyPixel = false;
        for (var y = 0; y < surface.Height && !paintedAnyPixel; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                if (surface[x, y].A > 0)
                {
                    paintedAnyPixel = true;
                    break;
                }
            }
        }

        Assert.True(paintedAnyPixel, "Expected the fallback-resolved font to paint at least one visible pixel.");
    }

    /// <summary>
    ///     Proves that a non-Standard-14 simple <c>/Subtype /TrueType</c> font with no embedded
    ///     <c>/FontFile2</c>, no <c>/FontDescriptor</c> flags, and a <c>/BaseFont</c> family name
    ///     unlikely to be installed on any host resolves via the bundled Liberation Sans fallback
    ///     (<see cref="FontChain.LoadDefault(bool, bool, bool, bool)"/>) rather than throwing.
    /// </summary>
    [Fact]
    public void PdfDocument_BuildResolvedFont_NonStandard14FlagsOnlyUnmatchedFamily_ResolvesViaBundledFallback()
    {
        // Arrange: an unmatched family name, no descriptor flags at all
        var descriptorObj = "<< /Type /FontDescriptor >>"u8.ToArray();
        var fontDictObj =
            "<< /Type /Font /Subtype /TrueType /BaseFont /TotallyUnlikelyFontFamilyXyzzy /FirstChar 65 /LastChar 65 /Widths [600] /FontDescriptor 6 0 R >>"u8.ToArray();

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 40 Tf 10 30 Td (A) Tj ET", "/Font << /F1 5 0 R >>",
            [fontDictObj, descriptorObj]);

        // Act & Assert: renders without throwing, using the bundled Liberation Sans fallback
        using var surface = RenderPdfBytes(bytes);
        Assert.NotNull(surface);
    }

    /// <summary>
    ///     Proves that a character that neither the primary candidate nor the bundled Liberation Sans covers
    ///     (U+221D, PROPORTIONAL TO, via <c>/Differences /uni221D</c>) is painted from the bundled Noto chain of
    ///     <c>GlyphFallback</c>: the render is pixel-identical to a reference fixture that embeds
    ///     <c>NotoSansMath-Regular.ttf</c> directly, and differs from the missing-glyph box that a private-use
    ///     character (U+E000) paints.
    /// </summary>
    [Fact]
    public void PdfDocument_BuildResolvedFont_CharacterOutsideLiberation_FallsBackToBundledNotoMath()
    {
        // Arrange: an unmatched, fixed-pitch family whose code 1 is U+221D, and the same with U+E000
        var descriptorObj = "<< /Type /FontDescriptor /Flags 1 >>"u8.ToArray();
        byte[] FontDict(string glyphName) => System.Text.Encoding.ASCII.GetBytes(
            "<< /Type /Font /Subtype /TrueType /BaseFont /TotallyUnlikelyFontFamilyXyzzyMono /FirstChar 1 /LastChar 1 /Widths [600] /FontDescriptor 6 0 R "
            + $"/Encoding << /Differences [1 /{glyphName}] >> >>");
        const string content = "BT /F1 40 Tf 10 30 Td <01> Tj ET";
        var bytes = BuildSinglePagePdfWithResources(100, 100, content, "/Font << /F1 5 0 R >>", [FontDict("uni221D"), descriptorObj]);
        var boxBytes = BuildSinglePagePdfWithResources(100, 100, content, "/Font << /F1 5 0 R >>", [FontDict("uniE000"), descriptorObj]);
        var (referenceResourcesBody, referenceExtraObjects) = BuildSimpleTrueTypeFontResources(
            ReadFontBytes(NotoMathFonts.Math),
            fontDictExtra: "/FirstChar 1 /LastChar 1 /Widths [600] /Encoding << /Differences [1 /uni221D] >>");
        var referenceBytes = BuildSinglePagePdfWithResources(100, 100, content, referenceResourcesBody, referenceExtraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);
        using var boxSurface = RenderPdfBytes(boxBytes);
        using var referenceSurface = RenderPdfBytes(referenceBytes);

        // Assert: identical to the Noto Sans Math reference, and not the box of the missing glyph
        var sameAsReference = true;
        var sameAsBox = true;
        var ink = false;
        for (var y = 0; y < surface.Height; y++)
        {
            sameAsReference &= surface.GetRowSpanBytes(y).SequenceEqual(referenceSurface.GetRowSpanBytes(y));
            sameAsBox &= surface.GetRowSpanBytes(y).SequenceEqual(boxSurface.GetRowSpanBytes(y));
            for (var x = 0; x < surface.Width; x++)
            {
                ink |= surface[x, y].A > 0;
            }
        }

        Assert.True(ink, "U+221D must paint ink");
        Assert.True(sameAsReference, "U+221D must be painted with the Noto Sans Math glyph");
        Assert.False(sameAsBox, "U+221D must not be the missing-glyph box");
    }

    /// <summary>
    ///     Proves that the Noto chain is consulted lazily: the substitute list for an ordinary non-embedded font
    ///     is exactly the primary match and the plain Liberation Sans, with none of the bundled Noto fonts
    ///     listed, so a page whose text those two fonts cover never loads (or touches) the Noto chain. The
    ///     Noto fonts are recognized by identity through the bundled-font cache (the chain loads through the same
    ///     cache), so the assertion itself never creates the process-wide chain and does not depend on test order.
    ///     The chain is only reached on a miss, which
    ///     <see cref="PdfDocument_BuildResolvedFont_CharacterOutsideLiberation_FallsBackToBundledNotoMath"/>
    ///     proves, and a fully covered render is unaffected.
    /// </summary>
    [Fact]
    public void PdfDocument_ResolveFallbackFont_OrdinaryFont_DoesNotMaterializeNotoChain()
    {
        // Arrange
        using var stream = new MemoryStream(BuildSinglePagePdf(100, 100, "BT ET"));
        using var document = PdfDocument.Open(stream);
        var generic = TrueTypeFont.Load(LiberationFonts.SansRegular);
        DemaConsulting.Fonts.FontFace[] notoFaces =
        [
            NotoSansFonts.Regular, NotoMathFonts.Math, NotoSymbolsFonts.Symbols2, NotoSymbolsFonts.Symbols,
        ];

        // Act
        var fonts = document.ResolveFallbackFont("TotallyUnlikelyFontFamilyXyzzyMono", PdfDocument.PdfObject.NullValue);

        // Assert: [primary, plain Liberation Sans] only, and none is a Noto font (by identity)
        Assert.Equal(2, fonts.Count);
        Assert.Same(generic, fonts[1]);
        foreach (var notoFace in notoFaces)
        {
            var noto = TrueTypeFont.Load(notoFace);
            Assert.DoesNotContain(fonts, font => ReferenceEquals(font, noto));
        }
    }

    /// <summary>
    ///     Proves that the 0.3.0 matching against the operating system's installed fonts is kept: the primary substitute of
    ///     a non-embedded font that names an installed family is that installed face (followed by the plain Liberation
    ///     Sans). Unconditional on every runner; the assertion is strengthened when a well-known family is installed.
    /// </summary>
    [Fact]
    public void PdfDocument_ResolveFallbackFont_InstalledFamily_UsesTheInstalledFaceFirst()
    {
        // Arrange
        var family = new[] { "Arial", "Helvetica", "Liberation Sans", "DejaVu Sans", "Nimbus Sans", "Segoe UI" }.FirstOrDefault(
            name => DemaConsulting.Fonts.SystemFontCatalog.Faces.Any(
                f => string.Equals(f.Family, name, StringComparison.OrdinalIgnoreCase)));
        using var stream = new MemoryStream(BuildSinglePagePdf(100, 100, "BT ET"));
        using var document = PdfDocument.Open(stream);

        // Act
        var fonts = document.ResolveFallbackFont(family ?? "TotallyUnlikelyFontFamilyXyzzy", PdfDocument.PdfObject.NullValue);

        // Assert
        Assert.Equal(2, fonts.Count);
        Assert.NotEqual(0, fonts[0].GetGlyphIndex('A'));
        Assert.Same(FontChain.LoadDefault(serif: false, fixedPitch: false, bold: false, italic: false), fonts[1]);
        if (family is not null)
        {
            Assert.True(FontFaceCache.Shared.TryGetFace(fonts[0], out var face));
            Assert.Equal(family, face.Family, ignoreCase: true);
        }
    }

    /// <summary>
    ///     Proves <c>PdfDocument.ResolveFallbackFont</c>'s new per-character
    ///     glyph-coverage fallback for an ordinary (non-<c>Symbol</c>/<c>ZapfDingbats</c>)
    ///     non-embedded font: an unmatched, fixed-pitch <c>/BaseFont</c> family's primary
    ///     candidate (the host's installed monospace substitute, or the bundled
    ///     <c>LiberationMono-Regular</c> font when none is installed) does not cover U+0237
    ///     (LATIN SMALL LETTER DOTLESS J, confirmed absent from both
    ///     <c>LiberationMono-Regular.ttf</c>'s and the host's own <c>Courier New</c>'s <c>cmap</c>
    ///     via a direct <c>fontTools</c> check performed while authoring this test) - but the
    ///     always-appended second candidate, plain bundled <c>LiberationSans-Regular</c>, does
    ///     cover it. A <c>/Differences</c> entry (<c>/uni0237</c>, the Adobe-Glyph-List generic
    ///     hex-codepoint naming convention) maps character code <c>1</c> directly to U+0237
    ///     without needing a Standard-14 name. Mirrors <c>PptxDocument.TextLayout.cs</c>'s own
    ///     per-character fallback regression tests for the parallel PPTX text-rendering path.
    ///     <para>
    ///     Rather than merely asserting "some pixel was painted" (which a mismatched primary
    ///     font's own <c>.notdef</c> glyph could also satisfy, since real-world <c>.notdef</c>
    ///     glyphs are often a non-empty box outline, not literally empty), this test renders a
    ///     second, reference fixture that embeds the bundled <c>LiberationSans-Regular.ttf</c>'s
    ///     own bytes directly as its <c>/FontFile2</c> (bypassing <c>ResolveFallbackFont</c>
    ///     entirely - embedded fonts always take priority, per
    ///     <c>PdfDocument_BuildResolvedFont_EmbeddedFontFileTakesPriorityOverFallback</c> above)
    ///     and asserts the two renders are pixel-identical - proving the fixed-pitch fixture
    ///     painted U+0237 via the exact same bundled <c>LiberationSans-Regular</c> glyph outline,
    ///     not its mismatched primary candidate's differently-shaped <c>.notdef</c> box.
    ///     </para>
    /// </summary>
    [Fact]
    public void PdfDocument_BuildResolvedFont_PrimaryMatchMissesCodepoint_FallsBackToBundledLiberationSans()
    {
        // Arrange: an unmatched, fixed-pitch family (/Flags 1 -> FixedPitch bit set, Serif unset)
        // with /Differences mapping code 1 to U+0237 - a codepoint the resolved primary candidate
        // lacks but the always-appended generic bundled LiberationSans-Regular candidate covers.
        var descriptorObj = "<< /Type /FontDescriptor /Flags 1 >>"u8.ToArray();
        var fontDictObj =
            "<< /Type /Font /Subtype /TrueType /BaseFont /TotallyUnlikelyFontFamilyXyzzyMono /FirstChar 1 /LastChar 1 /Widths [600] /FontDescriptor 6 0 R /Encoding << /Differences [1 /uni0237] >> >>"u8.ToArray();

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 40 Tf 10 30 Td <01> Tj ET", "/Font << /F1 5 0 R >>",
            [fontDictObj, descriptorObj]);

        // Arrange a reference fixture: identical content/position/width, but with the bundled
        // LiberationSans-Regular.ttf's own bytes embedded directly as /FontFile2, so its render is
        // guaranteed (independent of ResolveFallbackFont/the host's installed fonts) to be exactly
        // bundled LiberationSans-Regular's own U+0237 glyph outline.
        var liberationSansBytes = ReadFontBytes(LiberationFonts.SansRegular);
        var (referenceResourcesBody, referenceExtraObjects) = BuildSimpleTrueTypeFontResources(
            liberationSansBytes,
            fontDictExtra: "/FirstChar 1 /LastChar 1 /Widths [600] /Encoding << /Differences [1 /uni0237] >>");

        var referenceBytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 40 Tf 10 30 Td <01> Tj ET", referenceResourcesBody, referenceExtraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);
        using var referenceSurface = RenderPdfBytes(referenceBytes);

        // Assert: some glyph ink was actually painted...
        var paintedAnyPixel = false;
        for (var y = 0; y < surface.Height && !paintedAnyPixel; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                if (surface[x, y].A > 0)
                {
                    paintedAnyPixel = true;
                    break;
                }
            }
        }

        Assert.True(paintedAnyPixel, "Expected U+0237 to paint via the bundled Liberation Sans coverage fallback, not .notdef.");

        // ...and, crucially, it is pixel-identical to the embedded-LiberationSans reference render -
        // proving the painted ink is U+0237's actual LiberationSans-Regular glyph outline, not the
        // mismatched primary candidate's own (possibly also non-empty) .notdef box shape.
        Assert.Equal(referenceSurface.Width, surface.Width);
        Assert.Equal(referenceSurface.Height, surface.Height);
        for (var y = 0; y < surface.Height; y++)
        {
            Assert.True(
                surface.GetRowSpanBytes(y).SequenceEqual(referenceSurface.GetRowSpanBytes(y)),
                $"Row {y} differs from the LiberationSans-direct reference render.");
        }
    }

    /// <summary>
    ///     Proves that an embedded <c>/FontFile2</c> always takes priority over fallback
    ///     substitution: even though the <c>/BaseFont</c> name is entirely unmatched, the embedded
    ///     synthetic font's own known glyph shape is what gets rendered.
    /// </summary>
    [Fact]
    public void PdfDocument_BuildResolvedFont_EmbeddedFontFileTakesPriorityOverFallback()
    {
        // Arrange: an embedded font (mapping codepoint 65 to glyph 1's known square)
        var fontBytes = BuildEmbeddedFontBytes([(65, 1)]);
        var (resourcesBody, extraObjects) = BuildSimpleTrueTypeFontResources(fontBytes);

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf 5 50 Td (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: the embedded synthetic font's own known square glyph shape was painted (not a
        // fallback font's differently-shaped glyph) - matching every other embedded-font test's
        // own expected-pixel convention (text x [7, 15), text y [52, 60) -> device y [40, 48)).
        Assert.NotEqual(default, surface[10, 44]);
    }

    /// <summary>
    ///     Proves that a <c>/BaseFont /Symbol</c> font with no embedded <c>/FontFile2</c> no
    ///     longer fails closed: it resolves via the bundled Noto substitute font union (see
    ///     <c>PdfDocument.FontFallback.cs</c>'s <c>ResolveSymbolicNotoFallback</c>) and renders
    ///     without throwing.
    /// </summary>
    [Fact]
    public void PdfDocument_BuildResolvedFont_SymbolFont_ResolvesViaNotoSubstituteWithoutThrowing()
    {
        // Arrange
        var descriptorObj = "<< /Type /FontDescriptor >>"u8.ToArray();
        var fontDictObj = "<< /Type /Font /Subtype /TrueType /BaseFont /Symbol /FontDescriptor 6 0 R >>"u8.ToArray();

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf (A) Tj ET", "/Font << /F1 5 0 R >>",
            [fontDictObj, descriptorObj]);

        // Act & Assert: renders without throwing, using the bundled Noto substitute font union
        using var surface = RenderPdfBytes(bytes);
        Assert.NotNull(surface);
    }

    /// <summary>
    ///     Proves that a <c>/BaseFont /ZapfDingbats</c> font with no embedded <c>/FontFile2</c>
    ///     no longer fails closed: it resolves via the bundled
    ///     <c>NotoSansSymbols2-Regular.ttf</c> and <c>NotoSansSymbols-Regular.ttf</c> substitute fonts and renders without throwing.
    /// </summary>
    [Fact]
    public void PdfDocument_BuildResolvedFont_ZapfDingbatsFont_ResolvesViaNotoSubstituteWithoutThrowing()
    {
        // Arrange
        var descriptorObj = "<< /Type /FontDescriptor >>"u8.ToArray();
        var fontDictObj = "<< /Type /Font /Subtype /TrueType /BaseFont /ZapfDingbats /FontDescriptor 6 0 R >>"u8.ToArray();

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf (A) Tj ET", "/Font << /F1 5 0 R >>",
            [fontDictObj, descriptorObj]);

        // Act & Assert: renders without throwing, using the bundled Noto substitute font
        using var surface = RenderPdfBytes(bytes);
        Assert.NotNull(surface);
    }

    /// <summary>Renders one ZapfDingbats glyph (code <paramref name="code"/>) at a fixed position, optionally with a <c>/Differences</c> array.</summary>
    private static Canvas.Surface RenderZapfDingbatsCode(char code, string? differences = null)
    {
        // The code is written as a three-digit octal escape so that codes above 0x7F survive the ASCII content stream
        var escapedCode = "\\" + Convert.ToString(code, 8).PadLeft(3, '0');
        var encoding = differences is null ? string.Empty : $" /Encoding << /Differences [{differences}] >>";
        var fontDictObj = System.Text.Encoding.ASCII.GetBytes(
            $"<< /Type /Font /Subtype /Type1 /BaseFont /ZapfDingbats{encoding} >>");
        var bytes = BuildSinglePagePdfWithResources(
            100, 100, $"BT /F1 60 Tf 20 30 Td ({escapedCode}) Tj ET", "/Font << /F1 5 0 R >>", [fontDictObj]);
        return RenderPdfBytes(bytes);
    }

    /// <summary>Returns whether any pixel of <paramref name="surface"/> is non-transparent.</summary>
    private static bool HasInk(Canvas.Surface surface)
    {
        for (var y = 0; y < surface.Height; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                if (surface[x, y].A > 0)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Returns whether two surfaces of the same size are pixel-identical.</summary>
    private static bool SameSurface(Canvas.Surface first, Canvas.Surface second)
    {
        for (var y = 0; y < first.Height; y++)
        {
            if (!first.GetRowSpanBytes(y).SequenceEqual(second.GetRowSpanBytes(y)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    ///     Proves that a ZapfDingbats <c>/Differences</c> entry naming a glyph by its Adobe Zapf Dingbats
    ///     glyph name (<c>a1</c>, <c>a35</c>, <c>a71</c>, and the circled digits <c>a120</c> and
    ///     <c>a150</c>, which only the bundled Noto Sans Symbols font covers) paints exactly the glyph
    ///     the font's built-in encoding paints for that glyph's own code, rather than leaving the code
    ///     at the base encoding's (here different) glyph.
    /// </summary>
    [Theory]
    [InlineData("a1", '!')]
    [InlineData("a35", 'H')]
    [InlineData("a71", 'l')]
    [InlineData("a120", '\u00AC')]
    [InlineData("a150", '\u00CA')]
    public void PdfDocument_Fonts_ZapfDingbatsDifferencesGlyphName_PaintsSameGlyphAsBuiltInEncoding(
        string glyphName, char builtInCode)
    {
        // Arrange / Act: the glyph via the built-in encoding, via /Differences on code 65 ('A'), and the
        // glyph the built-in encoding assigns code 65 (U+2721)
        using var builtIn = RenderZapfDingbatsCode(builtInCode);
        using var named = RenderZapfDingbatsCode('A', $"65 /{glyphName}");
        using var unnamed = RenderZapfDingbatsCode('A');

        // Assert
        Assert.True(HasInk(builtIn), "the built-in encoding glyph must paint ink");
        Assert.True(HasInk(named), "the /Differences-named glyph must paint ink");
        Assert.True(SameSurface(builtIn, named), "the named glyph must equal the built-in encoding glyph");
        Assert.False(SameSurface(named, unnamed), "the named glyph must differ from the code's base-encoding glyph");
    }

    /// <summary>
    ///     Proves that the circled digits <c>a120</c> (U+2460, code 0xAC) and <c>a150</c> (U+278A, code 0xCA),
    ///     which Noto Sans Symbols 2 lacks, each paint ink through the built-in encoding and paint different
    ///     glyphs - two missing-glyph boxes would be identical, so distinct ink proves real glyphs were drawn.
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_ZapfDingbatsCircledDigits_PaintDistinctGlyphs()
    {
        // Arrange / Act
        using var a120 = RenderZapfDingbatsCode('\u00AC');
        using var a150 = RenderZapfDingbatsCode('\u00CA');

        // Assert
        Assert.True(HasInk(a120), "a120 must paint ink");
        Assert.True(HasInk(a150), "a150 must paint ink");
        Assert.False(SameSurface(a120, a150), "a120 and a150 must be different glyphs, not the same missing-glyph box");
    }

    /// <summary>
    ///     Proves that text in a non-Standard-14 font whose <c>/FontDescriptor/Flags</c> declares the
    ///     <c>Symbolic</c> bit (bit 3, value 4) without also declaring <c>Nonsymbolic</c> (bit 6,
    ///     value 32) is skipped exactly like text in an unsupported embedded font (an unrelated font is never
    ///     substituted for it): nothing is painted and the render notes <c>pdf-font-symbolic-not-embedded</c>, even
    ///     though its <c>/BaseFont</c> name is not one of the reserved <c>Symbol</c>/<c>ZapfDingbats</c> names.
    /// </summary>
    [Fact]
    public void PdfDocument_BuildResolvedFont_SymbolicFlagWithoutEmbeddedFont_SkipsTextAndNotesIt()
    {
        // Arrange: Flags = 4 (Symbolic bit only, no Nonsymbolic bit)
        var descriptorObj = "<< /Type /FontDescriptor /Flags 4 >>"u8.ToArray();
        var fontDictObj = "<< /Type /Font /Subtype /TrueType /BaseFont /SomeCustomSymbolFont /FontDescriptor 6 0 R >>"u8.ToArray();

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf (A) Tj ET", "/Font << /F1 5 0 R >>",
            [fontDictObj, descriptorObj]);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert: the text is not painted, and the unsupported feature is noted
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-font-symbolic-not-embedded", outcome.FirstCode);
        Assert.Equal(ImageSources.ImageDiagnosticSeverity.Unsupported, outcome.FirstSeverity);
    }

    /// <summary>Proves that an <c>/Encoding</c> base-encoding name this library had no table for (<c>/PDFDocEncoding</c>) is tolerated (PdfKit resolves the encoding): the page renders without throwing.</summary>
    [Fact]
    public void PdfDocument_Fonts_UnrecognizedEncoding_IsTolerated()
    {
        // Arrange
        var fontBytes = BuildEmbeddedFontBytes([(65, 1)]);
        var (resourcesBody, extraObjects) = BuildSimpleTrueTypeFontResources(
            fontBytes, fontDictExtra: "/FirstChar 65 /LastChar 66 /Widths [600 600] /Encoding /PDFDocEncoding");

        var bytes = BuildSinglePagePdfWithResources(100, 100, "BT /F1 20 Tf (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert
        Assert.Equal(100, surface.Width);
    }

    /// <summary>Proves that a <c>Tf</c> operator naming a font absent from <c>/Resources/Font</c> is tolerated (PdfKit reports a missing resource and the text is not drawn): the page renders without throwing.</summary>
    [Fact]
    public void PdfDocument_Fonts_UndefinedFontName_IsTolerated()
    {
        // Arrange
        var bytes = BuildSinglePagePdfWithResources(100, 100, "BT /NotDeclared 20 Tf (A) Tj ET", "/Font << >>", []);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert
        Assert.Equal(100, surface.Width);
    }

    /// <summary>Proves that a font with no <c>/Encoding</c> entry defaults to <c>/WinAnsiEncoding</c>: code <c>0xE0</c> maps to Unicode codepoint <c>224</c>.</summary>
    [Fact]
    public void PdfDocument_Fonts_DefaultEncoding_IsWinAnsiEncoding()
    {
        // Arrange: the font's only mapped codepoint (224) is WinAnsiEncoding's mapping for code
        // 0xE0 ('\340' octal) - MacRomanEncoding maps that same code to codepoint 8225 instead.
        var fontBytes = BuildEmbeddedFontBytes([(224, 1)]);
        var (resourcesBody, extraObjects) = BuildSimpleTrueTypeFontResources(
            fontBytes, fontDictExtra: "/FirstChar 0 /LastChar 255 /Widths [" + string.Join(' ', Enumerable.Repeat(600, 256)) + "]");

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf 5 50 Td (\\340) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: glyph 1's square is painted at the position code 0xE0 resolves to under WinAnsiEncoding.
        Assert.NotEqual(default, surface[11, 44]);
    }

    /// <summary>Proves that an <c>/Encoding/Differences</c> override changes a code's mapped codepoint away from its base encoding's own mapping.</summary>
    [Fact]
    public void PdfDocument_Fonts_Differences_OverridesBaseEncodingCode()
    {
        // Arrange: the font's only mapped codepoint is 224 ('agrave'). Code 65 ('A') would
        // ordinarily resolve (via the default WinAnsiEncoding) to codepoint 65, which the font
        // has no glyph for - but /Differences remaps code 65 to the "agrave" glyph name (U+00E0).
        var fontBytes = BuildEmbeddedFontBytes([(224, 1)]);
        var (resourcesBody, extraObjects) = BuildSimpleTrueTypeFontResources(
            fontBytes,
            fontDictExtra: "/FirstChar 65 /LastChar 66 /Widths [600 600] " +
                           "/Encoding << /Differences [65 /agrave] >>");

        var bytes = BuildSinglePagePdfWithResources(100, 100, "BT /F1 20 Tf 5 50 Td (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert
        Assert.NotEqual(default, surface[11, 44]);
    }

    /// <summary>Proves that without the <c>/Differences</c> override, the same code paints nothing (the font has no glyph for its base-encoding codepoint).</summary>
    [Fact]
    public void PdfDocument_Fonts_Differences_Absent_LeavesBaseEncodingCodeUnmapped()
    {
        // Arrange
        var fontBytes = BuildEmbeddedFontBytes([(224, 1)]);
        var (resourcesBody, extraObjects) = BuildSimpleTrueTypeFontResources(
            fontBytes, fontDictExtra: "/FirstChar 65 /LastChar 66 /Widths [600 600]");

        var bytes = BuildSinglePagePdfWithResources(100, 100, "BT /F1 20 Tf 5 50 Td (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert
        Assert.Equal(default, surface[11, 44]);
    }

    /// <summary>
    ///     Proves that a <c>/Differences</c> array referencing an unrecognized glyph name is
    ///     tolerated rather than rejected: the affected code is simply left at whatever its base
    ///     encoding already assigned it (here, WinAnsiEncoding's own default mapping of code 65 to
    ///     <c>U+0041</c>), so the glyph still paints via the embedded font's own <c>cmap</c>
    ///     mapping for that unchanged codepoint.
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_Differences_UnrecognizedGlyphName_FallsBackToBaseEncoding()
    {
        // Arrange
        var fontBytes = BuildEmbeddedFontBytes([(65, 1)]);
        var (resourcesBody, extraObjects) = BuildSimpleTrueTypeFontResources(
            fontBytes,
            fontDictExtra: "/FirstChar 65 /LastChar 66 /Widths [600 600] " +
                           "/Encoding << /Differences [65 /thisGlyphNameDoesNotExist] >>");

        var bytes = BuildSinglePagePdfWithResources(100, 100, "BT /F1 20 Tf 5 50 Td (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: no exception, and the glyph painted (base encoding's codepoint 65 mapping was
        // preserved rather than cleared by the unrecognized override).
        Assert.NotEqual(default, surface[11, 44]);
    }

    /// <summary>
    ///     Proves that a syntactically-valid-looking six-hex-digit <c>uXXXXXX</c> glyph name whose
    ///     value exceeds <c>0x10FFFF</c> (the highest valid Unicode codepoint) is rejected rather
    ///     than resolved: <c>/uFFFFFF</c> parses as valid uppercase hex digits, but
    ///     <c>0xFFFFFF</c> is not a valid AGL codepoint name, so <c>TryParseUppercaseHexDigits</c>
    ///     must reject it and leave the affected code at whatever its base encoding already
    ///     assigned it - exactly like <see cref="PdfDocument_Fonts_Differences_UnrecognizedGlyphName_FallsBackToBaseEncoding"/>'s
    ///     own genuinely-unrecognized-name case.
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_Differences_OutOfRangeUHexName_FallsBackToBaseEncoding()
    {
        // Arrange
        var fontBytes = BuildEmbeddedFontBytes([(65, 1)]);
        var (resourcesBody, extraObjects) = BuildSimpleTrueTypeFontResources(
            fontBytes,
            fontDictExtra: "/FirstChar 65 /LastChar 66 /Widths [600 600] " +
                           "/Encoding << /Differences [65 /uFFFFFF] >>");

        var bytes = BuildSinglePagePdfWithResources(100, 100, "BT /F1 20 Tf 5 50 Td (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: no exception, and the glyph painted (base encoding's codepoint 65 mapping was
        // preserved rather than overwritten by the out-of-range override).
        Assert.NotEqual(default, surface[11, 44]);
    }

    /// <summary>
    ///     Proves that a syntactically-valid-looking four-hex-digit <c>uniXXXX</c> glyph name
    ///     whose value falls within the UTF-16 surrogate range (<c>0xD800</c>-<c>0xDFFF</c>) is
    ///     rejected rather than resolved: a lone surrogate value is not a valid Unicode scalar
    ///     value on its own, so <c>TryParseUppercaseHexDigits</c> must reject it (exactly like the
    ///     above-<c>0x10FFFF</c> case) and leave the affected code at whatever its base encoding
    ///     already assigned it, rather than propagating an invalid codepoint that would later
    ///     throw <see cref="ArgumentOutOfRangeException"/> from <c>char.ConvertFromUtf32</c> if it
    ///     ever reached <c>TryResolveLigatureUnderscoreName</c>.
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_Differences_SurrogateRangeUniHexName_FallsBackToBaseEncoding()
    {
        // Arrange
        var fontBytes = BuildEmbeddedFontBytes([(65, 1)]);
        var (resourcesBody, extraObjects) = BuildSimpleTrueTypeFontResources(
            fontBytes,
            fontDictExtra: "/FirstChar 65 /LastChar 66 /Widths [600 600] " +
                           "/Encoding << /Differences [65 /uniD800] >>");

        var bytes = BuildSinglePagePdfWithResources(100, 100, "BT /F1 20 Tf 5 50 Td (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: no exception, and the glyph painted (base encoding's codepoint 65 mapping was
        // preserved rather than overwritten by the surrogate-range override).
        Assert.NotEqual(default, surface[11, 44]);
    }

    /// <summary>
    ///     Proves that a ligature-underscore glyph name whose components are all unresolvable (for example
    ///     <c>uniD800_uniD801</c>, a deliberately pathological name whose components each name a lone UTF-16
    ///     surrogate) does not throw <see cref="ArgumentOutOfRangeException"/>: no component resolves to a valid
    ///     scalar value, so the whole name is left unresolved and the affected code falls back to its
    ///     base encoding - exactly like any other unrecognized <c>/Differences</c> name. (PdfKit follows the Adobe
    ///     glyph-list algorithm, so a name with one resolvable component, such as <c>uniD800_i</c>, resolves to
    ///     that component's character instead.)
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_Differences_LigatureComponentSurrogateRange_FallsBackToBaseEncoding()
    {
        // Arrange
        var fontBytes = BuildEmbeddedFontBytes([(65, 1)]);
        var (resourcesBody, extraObjects) = BuildSimpleTrueTypeFontResources(
            fontBytes,
            fontDictExtra: "/FirstChar 65 /LastChar 66 /Widths [600 600] " +
                           "/Encoding << /Differences [65 /uniD800_uniD801] >>");

        var bytes = BuildSinglePagePdfWithResources(100, 100, "BT /F1 20 Tf 5 50 Td (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: no exception, and the glyph painted (base encoding's codepoint 65 mapping was
        // preserved rather than overwritten by the unresolved ligature override).
        Assert.NotEqual(default, surface[11, 44]);
    }

    /// <summary>
    ///     Proves that each of the AGL generic <c>uXXXX</c>/<c>uXXXXX</c>/<c>uXXXXXX</c>
    ///     hex-codepoint glyph-name lengths (four, five, and six uppercase hex digits) actually
    ///     resolves end-to-end rather than only rejecting the out-of-range case covered by
    ///     <see cref="PdfDocument_Fonts_Differences_OutOfRangeUHexName_FallsBackToBaseEncoding"/>:
    ///     a <c>/Differences</c> array names code 65 with the given <c>u...</c> name, and an
    ///     embedded Type1C font whose own CFF charset literally spells its only non-<c>.notdef</c>
    ///     glyph with that exact same name, so the glyph paints only if
    ///     <c>TryParseUppercaseHexDigits</c> both accepts the digit span and
    ///     <c>BuildEmbeddedFontGlyphNameMap</c>'s enrichment then wires the resolved codepoint to
    ///     that literal embedded glyph name.
    /// </summary>
    [Theory]
    [InlineData("u1234")] // Four hex digits -> U+1234 (Ethiopic syllable "see").
    [InlineData("u10000")] // Five hex digits -> U+10000 (the first Supplementary Plane codepoint).
    [InlineData("u10FFFF")] // Six hex digits -> U+10FFFF (the highest valid Unicode codepoint).
    public void PdfDocument_Fonts_Differences_ValidUHexName_ResolvesViaEnrichedEmbeddedFontGlyphMap(string glyphName)
    {
        // Arrange
        var (resourcesBody, extraObjects) = BuildEmbeddedType1CFontResources(
            fontDictExtra: "/FirstChar 65 /LastChar 65 /Widths [600] " +
                           $"/Encoding << /Differences [65 /{glyphName}] >>",
            customGlyphName: glyphName);

        var bytes = BuildSinglePagePdfWithResources(100, 100, "BT /F1 20 Tf 5 50 Td (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: the embedded font's square glyph painted at the expected text-space location.
        Assert.NotEqual(default, surface[11, 44]);
    }

    /// <summary>
    ///     Proves that the AGL underscore ligature-naming convention (<c>f_i</c>, <c>f_l</c>,
    ///     <c>f_f</c>, <c>f_f_i</c>, <c>f_f_l</c>) - the real-world spelling several PDF producers
    ///     (for example XeTeX/LuaTeX-derived toolchains) use for a subsetted font's own ligature
    ///     glyphs, as distinct from the AGL's own dedicated <c>fi</c>/<c>fl</c>/<c>ff</c>/<c>ffi</c>/
    ///     <c>ffl</c> names already covered by <c>StandardGlyphNames</c> - resolves end-to-end via
    ///     <c>TryResolveLigatureUnderscoreName</c>: a <c>/Differences</c> array names code 65 with
    ///     the given underscore name, and an embedded Type1C font whose own CFF charset literally
    ///     spells its only non-<c>.notdef</c> glyph with that exact same underscore name, so the
    ///     glyph paints only if the name's components ("f", "i", and so on) each resolve to a
    ///     codepoint, their concatenation matches one of <c>StandardGlyphNames</c>'s own dedicated
    ///     ligature names, and <c>BuildEmbeddedFontGlyphNameMap</c>'s enrichment then wires the
    ///     resolved codepoint back to the literal embedded glyph name (mirroring
    ///     <see cref="PdfDocument_Fonts_Differences_ValidUHexName_ResolvesViaEnrichedEmbeddedFontGlyphMap"/>'s
    ///     own end-to-end pattern). This is the reported real-world regression: a PDF's
    ///     <c>/Differences</c> array naming ligature glyphs this way previously rendered as
    ///     missing/tofu glyphs because neither <c>StandardGlyphNames</c> nor the AGL hex
    ///     convention recognized the underscore-joined name at all. The final case,
    ///     <c>uni0066_uni0069</c>, instead spells both components using the AGL's own generic
    ///     <c>uniXXXX</c> hex-codepoint convention (rather than a literal single-letter name),
    ///     proving <c>TryResolveLigatureUnderscoreName</c>'s per-component recursion into
    ///     <c>TryResolveGlyphNameToCodepoint</c> - not just a direct <c>StandardGlyphNames</c>
    ///     lookup - correctly resolves each component before concatenation.
    /// </summary>
    [Theory]
    [InlineData("f_i")] // "f" + "i" -> "fi" -> U+FB01 LATIN SMALL LIGATURE FI.
    [InlineData("f_l")] // "f" + "l" -> "fl" -> U+FB02 LATIN SMALL LIGATURE FL.
    [InlineData("f_f")] // "f" + "f" -> "ff" -> U+FB00 LATIN SMALL LIGATURE FF.
    [InlineData("f_f_i")] // "f" + "f" + "i" -> "ffi" -> U+FB03 LATIN SMALL LIGATURE FFI.
    [InlineData("f_f_l")] // "f" + "f" + "l" -> "ffl" -> U+FB04 LATIN SMALL LIGATURE FFL.
    [InlineData("uni0066_uni0069")] // AGL-hex components "uni0066" + "uni0069" -> "f" + "i" -> "fi" -> U+FB01.
    public void PdfDocument_Fonts_Differences_LigatureUnderscoreName_ResolvesViaEnrichedEmbeddedFontGlyphMap(
        string glyphName)
    {
        // Arrange
        var (resourcesBody, extraObjects) = BuildEmbeddedType1CFontResources(
            fontDictExtra: "/FirstChar 65 /LastChar 65 /Widths [600] " +
                           $"/Encoding << /Differences [65 /{glyphName}] >>",
            customGlyphName: glyphName);

        var bytes = BuildSinglePagePdfWithResources(100, 100, "BT /F1 20 Tf 5 50 Td (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: the embedded font's square glyph painted at the expected text-space location.
        Assert.NotEqual(default, surface[11, 44]);
    }

    /// <summary>
    ///     Proves that a glyph name with underscore-separated components none of which resolves to a
    ///     character (for example <c>"foo_baz"</c>: neither component is an Adobe glyph-list name) is
    ///     tolerated exactly like any other unrecognized <c>/Differences</c> name - left at whatever its
    ///     base encoding already assigned it - rather than throwing or otherwise failing: the name fails
    ///     closed rather than guessing or fabricating a codepoint. (PdfKit follows the Adobe glyph-list
    ///     algorithm, so a name such as <c>foo_bar</c>, whose component <c>bar</c> is the glyph name of U+007C,
    ///     resolves to that character instead.)
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_Differences_UnrecognizedUnderscoreName_FallsBackToBaseEncoding()
    {
        // Arrange
        var fontBytes = BuildEmbeddedFontBytes([(65, 1)]);
        var (resourcesBody, extraObjects) = BuildSimpleTrueTypeFontResources(
            fontBytes,
            fontDictExtra: "/FirstChar 65 /LastChar 66 /Widths [600 600] " +
                           "/Encoding << /Differences [65 /foo_baz] >>");

        var bytes = BuildSinglePagePdfWithResources(100, 100, "BT /F1 20 Tf 5 50 Td (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: no exception, and the glyph painted (base encoding's codepoint 65 mapping was
        // preserved rather than cleared by the unrecognized override).
        Assert.NotEqual(default, surface[11, 44]);
    }

    /// <summary>
    ///     Proves that <c>/Differences</c> recognizes the <c>ff</c>/<c>ffi</c>/<c>ffl</c> Latin
    ///     ligature glyph names (found via a real-world pdfLaTeX Computer Modern font from
    ///     py-pdf/sample-files, which declares them in its own <c>/Differences</c> array) -
    ///     previously only <c>fi</c>/<c>fl</c> were present in <c>StandardGlyphNames</c>.
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_Differences_FfFfiFflLigatureNames_DoNotThrow()
    {
        // Arrange
        var fontBytes = BuildEmbeddedFontBytes([(65, 1)]);
        var (resourcesBody, extraObjects) = BuildSimpleTrueTypeFontResources(
            fontBytes,
            fontDictExtra: "/FirstChar 65 /LastChar 68 /Widths [600 600 600 600] " +
                           "/Encoding << /Differences [65 /ff /ffi /ffl] >>");

        var bytes = BuildSinglePagePdfWithResources(100, 100, "BT /F1 20 Tf (A) Tj ET", resourcesBody, extraObjects);

        // Act & Assert: no exception
        using var surface = RenderPdfBytes(bytes);
        Assert.NotNull(surface);
    }

    /// <summary>
    ///     Proves that <c>/Differences</c> recognizes the <c>nacute</c> (Polish/Czech "ń") glyph
    ///     name (found via the same real-world pdfLaTeX Computer Modern font from
    ///     py-pdf/sample-files) - a Latin Extended-A accented letter previously absent from
    ///     <c>StandardGlyphNames</c>.
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_Differences_NacuteName_DoesNotThrow()
    {
        // Arrange
        var fontBytes = BuildEmbeddedFontBytes([(65, 1)]);
        var (resourcesBody, extraObjects) = BuildSimpleTrueTypeFontResources(
            fontBytes,
            fontDictExtra: "/FirstChar 65 /LastChar 65 /Widths [600] " +
                           "/Encoding << /Differences [65 /nacute] >>");

        var bytes = BuildSinglePagePdfWithResources(100, 100, "BT /F1 20 Tf (A) Tj ET", resourcesBody, extraObjects);

        // Act & Assert: no exception
        using var surface = RenderPdfBytes(bytes);
        Assert.NotNull(surface);
    }

    /// <summary>
    ///     Proves that <c>"thinspace"</c> (U+2009) - a legitimate, common Adobe Glyph List
    ///     standard name, previously missing entirely from <c>StandardGlyphNames</c> - now
    ///     resolves: a <c>/Differences</c> array names code 65 <c>/thinspace</c>, and an embedded
    ///     Type1C font whose own CFF charset literally spells its only non-<c>.notdef</c> glyph
    ///     <c>"thinspace"</c> (the same literal spelling) paints that glyph's outline, because
    ///     <c>PdfDocument.Fonts.cs</c>'s <c>StandardGlyphNames</c> table's new <c>thinspace</c> entry now (a) lets
    ///     <c>ApplyDifferences</c> resolve the code to codepoint <c>U+2009</c> and (b) seeds
    ///     <c>CodepointToStandardGlyphName</c>'s reverse map with that same name for the
    ///     embedded-font loader to find directly - isolating the <c>StandardGlyphNames</c>
    ///     addition itself, independent of the AGL <c>uniXXXX</c> hex fallback or the
    ///     <c>/Differences</c>-enrichment mechanism (see
    ///     <see cref="PdfDocument_Fonts_Differences_Uni03BCName_ResolvesViaEnrichedEmbeddedFontGlyphMap"/>
    ///     for a case that needs those too).
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_Differences_ThinspaceName_ResolvesAndPaintsEmbeddedGlyph()
    {
        // Arrange
        var (resourcesBody, extraObjects) = BuildEmbeddedType1CFontResources(
            fontDictExtra: "/FirstChar 65 /LastChar 65 /Widths [600] " +
                           "/Encoding << /Differences [65 /thinspace] >>",
            customGlyphName: "thinspace");

        var bytes = BuildSinglePagePdfWithResources(100, 100, "BT /F1 20 Tf 5 50 Td (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: the embedded font's square glyph painted at the expected text-space location.
        Assert.NotEqual(default, surface[11, 44]);
    }

    /// <summary>
    ///     Proves the <c>/Differences</c>-enrichment mechanism also reaches the classic
    ///     <c>/FontFile</c> (PostScript Type 1 program) path, not only the bare-CFF
    ///     <c>/FontFile3</c> path exercised by
    ///     <see cref="PdfDocument_Fonts_Differences_Uni03BCName_ResolvesViaEnrichedEmbeddedFontGlyphMap"/>:
    ///     a <c>/Differences</c> array names code 65 <c>/uni03BC</c>, and an embedded classic
    ///     Type 1 font whose own charstring vocabulary literally spells its only non-<c>.notdef</c>/
    ///     <c>space</c> glyph <c>"uni03BC"</c> (the exact <c>/Differences</c>-declared name).
    ///     <c>BuildResolvedSimpleFont</c> passes the same enriched
    ///     <c>embeddedFontGlyphNames</c> map into <c>LoadType1Font</c> as it does into
    ///     <c>LoadType1CFont</c>, so this must resolve and paint identically.
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_Differences_Uni03BCName_ResolvesViaEnrichedEmbeddedType1FontGlyphMap()
    {
        // Arrange
        var (resourcesBody, extraObjects) = BuildEmbeddedType1FontResources(
            fontDictExtra: "/FirstChar 65 /LastChar 65 /Widths [600] " +
                           "/Encoding << /Differences [65 /uni03BC] >>",
            customGlyphName: "uni03BC");

        var bytes = BuildSinglePagePdfWithResources(100, 100, "BT /F1 20 Tf 5 5 Td (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: the embedded font's square glyph painted at the expected text-space location.
        Assert.NotEqual(default, surface[11, 89]);
    }

    /// <summary>
    ///     Proves the full <c>/Differences</c>-enrichment mechanism together: a
    ///     <c>/Differences</c> array names code 65 <c>/uni03BC</c> (the Adobe Glyph List's generic
    ///     hex-codepoint naming convention for U+03BC GREEK SMALL LETTER MU - deliberately
    ///     distinct from <c>StandardGlyphNames</c>'s own pre-existing <c>"mu"</c> entry, which maps
    ///     to U+00B5 MICRO SIGN instead, per WinAnsiEncoding's own convention - so
    ///     <c>CodepointToStandardGlyphName</c>'s reverse map has no name at all for codepoint
    ///     <c>U+03BC</c>), and an embedded Type1C font whose own CFF charset literally spells its
    ///     only non-<c>.notdef</c> glyph <c>"uni03BC"</c> (the exact <c>/Differences</c>-declared
    ///     name, not a generic guess - mirroring this fix's real-world Gotham font fixture). This
    ///     resolves only because (a) <c>TryResolveGlyphNameToCodepoint</c>'s new AGL hex fallback
    ///     resolves <c>/uni03BC</c> to codepoint <c>U+03BC</c> at all (<c>StandardGlyphNames</c>
    ///     alone cannot), and (b) <c>BuildEmbeddedFontGlyphNameMap</c>'s enrichment then overwrites
    ///     the (entirely absent) generic guess for that codepoint with the literal declared name
    ///     <c>"uni03BC"</c> before the embedded font program is loaded - proving the embedded-font
    ///     loader actually receives and uses that enriched map, not just the generic one.
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_Differences_Uni03BCName_ResolvesViaEnrichedEmbeddedFontGlyphMap()
    {
        // Arrange
        var (resourcesBody, extraObjects) = BuildEmbeddedType1CFontResources(
            fontDictExtra: "/FirstChar 65 /LastChar 65 /Widths [600] " +
                           "/Encoding << /Differences [65 /uni03BC] >>",
            customGlyphName: "uni03BC");

        var bytes = BuildSinglePagePdfWithResources(100, 100, "BT /F1 20 Tf 5 50 Td (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: the embedded font's square glyph painted at the expected text-space location.
        Assert.NotEqual(default, surface[11, 44]);
    }

    /// <summary>Proves that a <c>/Differences</c> array starting with a glyph name (before any starting code number) is tolerated (PdfKit ignores the stray name): the page renders without throwing.</summary>
    [Fact]
    public void PdfDocument_Fonts_Differences_NameBeforeStartingCode_IsTolerated()
    {
        // Arrange
        var fontBytes = BuildEmbeddedFontBytes([(65, 1)]);
        var (resourcesBody, extraObjects) = BuildSimpleTrueTypeFontResources(
            fontBytes,
            fontDictExtra: "/FirstChar 65 /LastChar 66 /Widths [600 600] " +
                           "/Encoding << /Differences [/A 65 /B] >>");

        var bytes = BuildSinglePagePdfWithResources(100, 100, "BT /F1 20 Tf (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert
        Assert.Equal(100, surface.Width);
    }

    /// <summary>Proves that an explicit <c>/Widths</c> entry determines a glyph's advance width.</summary>
    [Fact]
    public void PdfDocument_Fonts_Widths_ExplicitEntry_DeterminesAdvance()
    {
        // Arrange: code 65's declared width is 1000 (a full em) -> advance = 1.0 * 20 = 20.
        var fontBytes = BuildEmbeddedFontBytes([(65, 1), (66, 2)]);
        var (resourcesBody, extraObjects) = BuildSimpleTrueTypeFontResources(
            fontBytes, fontDictExtra: "/FirstChar 65 /LastChar 66 /Widths [1000 600]");

        var bytes = BuildSinglePagePdfWithResources(100, 100, "BT /F1 20 Tf 5 5 Td (AB) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: 'A' paints at text x [7, 15); 'B' starts at Tm.x = 5 + 20 = 25, painting at
        // text x [27, 35) - clearly past the "no explicit width" 12-unit-advance gap boundary.
        Assert.NotEqual(default, surface[11, 89]);
        Assert.Equal(default, surface[16, 89]);
        Assert.NotEqual(default, surface[31, 89]);
    }

    /// <summary>Proves that <c>/FontDescriptor/MissingWidth</c> determines a code's advance width when it has no explicit <c>/Widths</c> entry.</summary>
    [Fact]
    public void PdfDocument_Fonts_Widths_MissingWidthFallback_DeterminesAdvance()
    {
        // Arrange: code 65 is outside [FirstChar, LastChar] (so has no explicit width), and
        // /MissingWidth is 500 -> advance = 0.5 * 20 = 10.
        var fontBytes = BuildEmbeddedFontBytes([(65, 1), (66, 2)]);
        var (resourcesBody, extraObjects) = BuildSimpleTrueTypeFontResources(
            fontBytes, fontDictExtra: "/FirstChar 66 /LastChar 66 /Widths [600]", descriptorExtra: "/MissingWidth 500");

        var bytes = BuildSinglePagePdfWithResources(100, 100, "BT /F1 20 Tf 5 5 Td (AB) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: 'B' starts at Tm.x = 5 + 10 = 15, painting at text x [17, 25).
        Assert.NotEqual(default, surface[11, 89]);
        Assert.Equal(default, surface[16, 89]);
        Assert.NotEqual(default, surface[21, 89]);
    }

    /// <summary>Proves that a <c>/Type0</c>/<c>/Identity-H</c>/<c>CIDFontType2</c> composite font resolves its embedded <c>/FontFile2</c> and paints real glyph ink rather than throwing.</summary>
    [Fact]
    public void PdfDocument_Fonts_Type0_IdentityHCidFontType2_ResolvesEmbeddedFont()
    {
        // Arrange: no /CIDToGIDMap declared -> identity (CID 1 -> GID 1, a painted square glyph).
        var fontBytes = BuildEmbeddedFontBytes([], glyphCount: 3);
        var (resourcesBody, extraObjects) = BuildCompositeFontResources(fontBytes);

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, $"BT /F1 20 Tf 5 5 Td {BuildIdentityHHexString(1)} Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: some glyph ink was actually painted somewhere on the canvas.
        var paintedAnyPixel = false;
        for (var y = 0; y < surface.Height && !paintedAnyPixel; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                if (surface[x, y].A > 0)
                {
                    paintedAnyPixel = true;
                    break;
                }
            }
        }

        Assert.True(paintedAnyPixel);
    }

    /// <summary>Proves that an explicit <c>/CIDToGIDMap /Identity</c> name behaves identically to an absent <c>/CIDToGIDMap</c> entry (CID used directly as GID).</summary>
    [Fact]
    public void PdfDocument_Fonts_Type0_CidToGidMapIdentity_UsesCidAsGid()
    {
        // Arrange: CID 1 -> GID 1 (a painted square glyph) via the explicit /Identity name.
        var fontBytes = BuildEmbeddedFontBytes([], glyphCount: 3);
        var (resourcesBody, extraObjects) = BuildCompositeFontResources(
            fontBytes, cidFontExtra: "/CIDToGIDMap /Identity");

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, $"BT /F1 20 Tf 5 5 Td {BuildIdentityHHexString(1)} Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: text x [7, 15) holds the painted square glyph (design x [100, 500) of 1000,
        // scaled by fontSize 20, offset by originX 5).
        Assert.NotEqual(default, surface[11, 89]);
    }

    /// <summary>Proves that a <c>/CIDToGIDMap</c> stream remaps a CID to a different glyph index rather than treating the CID as the glyph index directly.</summary>
    [Fact]
    public void PdfDocument_Fonts_Type0_CidToGidMapStream_RemapsCidToGid()
    {
        // Arrange: the stream remaps CID 1 -> GID 0 (.notdef, an empty glyph) - had the map been
        // ignored (or treated as identity), CID 1 would instead resolve to GID 1 (a painted
        // square), so no painted pixels proves the stream's remapping was actually applied.
        var fontBytes = BuildEmbeddedFontBytes([], glyphCount: 3);
        var cidToGidMapBytes = new byte[] { 0x00, 0x00, 0x00, 0x00 };
        var (resourcesBody, extraObjects) = BuildCompositeFontResources(
            fontBytes, cidToGidMapStreamBytes: cidToGidMapBytes);

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, $"BT /F1 20 Tf 5 5 Td {BuildIdentityHHexString(1)} Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: no glyph ink painted anywhere on the canvas.
        for (var y = 0; y < surface.Height; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                Assert.Equal(0, surface[x, y].A);
            }
        }
    }

    /// <summary>Proves that a CID beyond the end of a <c>/CIDToGIDMap</c> stream's table maps to <c>.notdef</c> (GID 0) rather than throwing.</summary>
    [Fact]
    public void PdfDocument_Fonts_Type0_CidToGidMapStream_OutOfRangeCid_MapsToNotdef()
    {
        // Arrange: the map's table has only 1 entry (index 0), so CID 5 is out of range.
        var fontBytes = BuildEmbeddedFontBytes([], glyphCount: 3);
        var cidToGidMapBytes = new byte[] { 0x00, 0x63 };
        var (resourcesBody, extraObjects) = BuildCompositeFontResources(
            fontBytes, cidToGidMapStreamBytes: cidToGidMapBytes);

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, $"BT /F1 20 Tf 5 5 Td {BuildIdentityHHexString(5)} Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: no exception, and no glyph ink painted anywhere on the canvas.
        for (var y = 0; y < surface.Height; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                Assert.Equal(0, surface[x, y].A);
            }
        }
    }

    /// <summary>Proves that a <c>/Type0</c> font's <c>/Encoding</c> other than <c>/Identity-H</c> (<c>/Identity-V</c>, a predefined CJK encoding name, an unknown name) is tolerated (PdfKit resolves the CMap or ignores the unknown one): the page renders without throwing.</summary>
    [Theory]
    [InlineData("/Identity-V")]
    [InlineData("/UniGB-UCS2-H")]
    [InlineData("/SomeOtherEncoding")]
    public void PdfDocument_Fonts_Type0_NonIdentityHEncoding_IsTolerated(string encoding)
    {
        // Arrange
        var fontBytes = BuildEmbeddedFontBytes([], glyphCount: 3);
        var (resourcesBody, extraObjects) = BuildCompositeFontResources(fontBytes, encoding: encoding);

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, $"BT /F1 20 Tf {BuildIdentityHHexString(1)} Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert
        Assert.Equal(100, surface.Width);
    }

    /// <summary>Proves that a <c>CIDFontType0</c> descendant font whose <c>/FontDescriptor</c> has no embedded <c>/FontFile3</c> (only <c>/FontFile2</c>) is tolerated: the page renders without throwing.</summary>
    [Fact]
    public void PdfDocument_Fonts_Type0_CidFontType0_NoFontFile3_IsTolerated()
    {
        // Arrange: a CIDFontType0 descendant whose /FontDescriptor declares only /FontFile2 (no /FontFile3).
        var fontBytes = BuildEmbeddedFontBytes([], glyphCount: 3);
        var (resourcesBody, extraObjects) = BuildCompositeFontResources(fontBytes, descendantSubtype: "/CIDFontType0");

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, $"BT /F1 20 Tf {BuildIdentityHHexString(1)} Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert
        Assert.Equal(100, surface.Width);
    }

    /// <summary>Proves that a <c>/Type0</c>/<c>/Identity-H</c>/<c>CIDFontType0</c> composite font resolves its embedded, <c>/OpenType</c>-wrapped, non-CID-keyed <c>/FontFile3</c> CFF program and paints real glyph ink - identity CID-to-glyph-index (no <c>/CIDToGIDMap</c> consulted) - rather than throwing.</summary>
    [Fact]
    public void PdfDocument_Fonts_Type0_CidFontType0_OpenTypeCff_ResolvesEmbeddedFont()
    {
        // Arrange: CID 1 -> GID 1 (identity, a painted square glyph) via a synthetic OTTO/CFF
        // /FontFile3.
        var fontBytes = BuildEmbeddedCffFontBytes(glyphCount: 3);
        var (resourcesBody, extraObjects) = BuildCidFontType0FontResources(fontBytes);

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, $"BT /F1 20 Tf 5 5 Td {BuildIdentityHHexString(1)} Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: text x [7, 15) holds the painted square glyph (design x [100, 500) of 1000,
        // scaled by fontSize 20, offset by originX 5) - matching the CIDFontType2 equivalent
        // (PdfDocument_Fonts_Type0_CidToGidMapIdentity_UsesCidAsGid) exactly, since both flavors
        // paint the same square glyph shape.
        Assert.NotEqual(default, surface[11, 89]);
    }

    /// <summary>Proves that a non-standard <c>/CIDToGIDMap</c> entry on a <c>CIDFontType0</c> descendant is ignored (identity CID-to-glyph-index is always used), rather than remapping the CID away from its painted glyph.</summary>
    [Fact]
    public void PdfDocument_Fonts_Type0_CidFontType0_NonStandardCidToGidMap_IsIgnored()
    {
        // Arrange: a /CIDToGIDMap /Identity entry (not a valid key for CIDFontType0 per the PDF
        // specification, but sometimes seen in real-world producers) is declared on the
        // descendant - had it been consulted (rather than ignored) as a stream remap or any other
        // shape, this would behave differently; here it is simply ignored, so CID 1 still resolves
        // to GID 1 via identity.
        var fontBytes = BuildEmbeddedCffFontBytes(glyphCount: 3);
        var (resourcesBody, extraObjects) = BuildCidFontType0FontResources(
            fontBytes, cidFontExtra: "/CIDToGIDMap /Identity");

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, $"BT /F1 20 Tf 5 5 Td {BuildIdentityHHexString(1)} Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: text x [7, 15) holds the painted square glyph.
        Assert.NotEqual(default, surface[11, 89]);
    }

    /// <summary>Proves that a <c>CIDFontType0</c> descendant's <c>/DW</c>/<c>/W</c> width resolution behaves identically to the <c>CIDFontType2</c> path (fully generic, no subtype-specific logic).</summary>
    [Fact]
    public void PdfDocument_Fonts_Type0_CidFontType0_Widths_WArrayIndividualForm_DeterminesAdvance()
    {
        // Arrange: CID 1's declared width is 500 (individual form) -> advance = 0.5 * 20 = 10.
        // CID 2 has no matching entry, so falls back to the default DW value of 1000.
        var fontBytes = BuildEmbeddedCffFontBytes(glyphCount: 3);
        var (resourcesBody, extraObjects) = BuildCidFontType0FontResources(fontBytes, cidFontExtra: "/W [1 [500]]");

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, $"BT /F1 20 Tf 5 5 Td {BuildIdentityHHexString(1, 2)} Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: CID 2 starts at Tm.x = 5 + 10 = 15, painting at text x [17, 25).
        Assert.NotEqual(default, surface[11, 89]);
        Assert.Equal(default, surface[16, 89]);
        Assert.NotEqual(default, surface[21, 89]);
    }

    /// <summary>
    ///     Proves that a <c>CIDFontType0</c> descendant's <c>/FontFile3</c> stream whose declared
    ///     <c>/Subtype</c> does not match its actual byte container shape - an SFNT-wrapped
    ///     (<c>'OTTO'</c>) CFF program declared as the bare <c>/Type1C</c> or <c>/CIDFontType0C</c>
    ///     names - still resolves and paints real glyph ink, per PDF 32000-1's leniency around
    ///     the declared <c>/Subtype</c> name versus the stream's actual byte container shape: as
    ///     of the shape-sniffing dispatch in <c>LoadCidFontType0Font</c>
    ///     (<c>PdfDocument.Fonts.Type0.cs</c>), the stream's own decoded bytes - not its declared
    ///     <c>/Subtype</c> - determine which loader runs.
    /// </summary>
    [Theory]
    [InlineData("/Type1C")]
    [InlineData("/CIDFontType0C")]
    public void PdfDocument_Fonts_Type0_CidFontType0_MismatchedSubtype_SfntBytes_ResolvesEmbeddedFont(string fontFileSubtype)
    {
        // Arrange: the bytes are a well-formed SFNT-wrapped ('OTTO') CFF program (the same shape
        // PdfDocument_Fonts_Type0_CidFontType0_OpenTypeCff_ResolvesEmbeddedFont uses), but the
        // stream's own declared /Subtype deliberately mismatches that shape.
        var fontBytes = BuildEmbeddedCffFontBytes(glyphCount: 3);
        var (resourcesBody, extraObjects) = BuildCidFontType0FontResources(fontBytes, fontFileSubtype: fontFileSubtype);

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, $"BT /F1 20 Tf 5 5 Td {BuildIdentityHHexString(1)} Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: text x [7, 15) holds the painted square glyph.
        Assert.NotEqual(default, surface[11, 89]);
    }

    /// <summary>
    ///     Proves that a <c>CIDFontType0</c> descendant's <c>/FontFile3</c> stream with no
    ///     <c>/Subtype</c> key at all still resolves and paints real glyph ink when its bytes are
    ///     a well-formed SFNT-wrapped CFF program - the shape-sniffing dispatch in
    ///     <c>LoadCidFontType0Font</c> never consults the declared <c>/Subtype</c> at all, so a
    ///     missing key is no different from any other (mismatched or absent) declared name.
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_Type0_CidFontType0_MissingFontFile3Subtype_ResolvesEmbeddedFont()
    {
        // Arrange
        var fontBytes = BuildEmbeddedCffFontBytes(glyphCount: 3);
        var (resourcesBody, extraObjects) = BuildCidFontType0FontResources(fontBytes, fontFileSubtype: "");

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, $"BT /F1 20 Tf 5 5 Td {BuildIdentityHHexString(1)} Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: text x [7, 15) holds the painted square glyph.
        Assert.NotEqual(default, surface[11, 89]);
    }

    /// <summary>
    ///     Proves that text in a <c>CIDFontType0</c> descendant whose <c>/FontFile3</c> stream's decoded
    ///     bytes match neither a recognized SFNT container nor a structurally plausible bare CFF
    ///     header is not drawn and the unsupported font program is noted - the
    ///     shape-sniffing dispatch in <c>LoadCidFontType0Font</c> is lenient about the declared
    ///     <c>/Subtype</c> name, never about the bytes themselves - while the rest of the page is still rendered.
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_Type0_CidFontType0_UnrecognizedFontFile3Bytes_SkipsTextAndNotesUnsupportedFont()
    {
        // Arrange: a short, synthetic, non-corpus byte array that is neither a recognized SFNT
        // version/collection tag nor a plausible bare-CFF header (major version byte != 1).
        byte[] garbageBytes = "NOTAFONT"u8.ToArray();
        var (resourcesBody, extraObjects) = BuildCidFontType0FontResources(garbageBytes, fontFileSubtype: "/OpenType");

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, $"BT /F1 20 Tf {BuildIdentityHHexString(1)} Tj ET", resourcesBody, extraObjects);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-font-fontfile3-unrecognized-shape", outcome.FirstCode);
        Assert.Equal(ImageSources.ImageDiagnosticSeverity.Unsupported, outcome.FirstSeverity);
    }

    /// <summary>
    ///     Builds a CID-keyed CFF program of three glyphs: <c>.notdef</c> (glyph 0, empty), a filled square (glyph 1,
    ///     CID 7) and an empty glyph (glyph 2, CID 1) - so a CID selects its glyph through the program's
    ///     <c>charset</c> and an identity CID-to-glyph-index reading would show the wrong glyph for both CIDs.
    /// </summary>
    private static byte[] BuildCidKeyedCffProgram() =>
        SyntheticCidKeyedCff.Build(
            [[14], BuildSquareCffCharstring(), [14]],
            glyphCids: [0, 7, 1],
            fontDicts: [new SyntheticCidFontDict(DefaultWidthX: 600)],
            glyphFontDicts: [0, 0, 0]);

    /// <summary>
    ///     Wraps <see cref="BuildCidKeyedCffProgram"/> in an <c>OTTO</c> SFNT container, as an OpenType font file
    ///     with a CID-keyed <c>CFF </c> table.
    /// </summary>
    private static byte[] BuildOpenTypeCidKeyedCffFontBytes() =>
        new SyntheticFontBuilder()
            .WithSfntVersion(0x4F54544F) // 'OTTO'
            .AddTable("head", SyntheticFontBuilder.Head(1000, 0))
            .AddTable("maxp", SyntheticFontBuilder.Maxp(3, version: 0x00005000))
            .AddTable("hhea", SyntheticFontBuilder.Hhea(800, -200, 0, 3))
            .AddTable("hmtx", SyntheticFontBuilder.Hmtx([0, 600, 600]))
            .AddTable("CFF ", BuildCidKeyedCffProgram())
            .Build();

    /// <summary>
    ///     Proves that text in a <c>CIDFontType0</c> descendant whose <c>/FontFile3</c> is a bare CID-keyed CFF
    ///     program (<c>/Subtype /CIDFontType0C</c>, the form a subsetting producer writes) is drawn: a CID selects its
    ///     glyph through the program's <c>charset</c>, not as the glyph index itself, and nothing is noted.
    /// </summary>
    /// <param name="cid">The CID shown.</param>
    /// <param name="expectInk">Whether its glyph is the filled square (CID 7) or the empty glyph (CID 1).</param>
    [Theory]
    [InlineData(7, true)]
    [InlineData(1, false)]
    public void PdfDocument_Fonts_Type0_CidFontType0C_BareCidKeyedCff_MapsCidThroughCharset(int cid, bool expectInk)
    {
        // Arrange
        var (resourcesBody, extraObjects) = BuildCidFontType0FontResources(BuildCidKeyedCffProgram(), fontFileSubtype: "/CIDFontType0C");
        var bytes = BuildSinglePagePdfWithResources(
            100, 100, $"BT /F1 20 Tf 5 5 Td {BuildIdentityHHexString(cid)} Tj ET", resourcesBody, extraObjects);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert: text x [7, 15) holds the square of CID 7 (design x [100, 500) of 1000, at size 20, origin x 5)
        Assert.Empty(outcome.Notes);
        Assert.Equal(expectInk, outcome.Surface[11, 89] != default);
        Assert.Equal(expectInk, !outcome.IsBlank);
    }

    /// <summary>
    ///     Proves that the same holds for an <c>OTTO</c> OpenType font whose <c>CFF </c> table is CID-keyed: a CID
    ///     selects its glyph through the <c>charset</c>.
    /// </summary>
    /// <param name="cid">The CID shown.</param>
    /// <param name="expectInk">Whether its glyph is the filled square.</param>
    [Theory]
    [InlineData(7, true)]
    [InlineData(1, false)]
    public void PdfDocument_Fonts_Type0_CidFontType0_OpenTypeCidKeyedCff_MapsCidThroughCharset(int cid, bool expectInk)
    {
        // Arrange
        var (resourcesBody, extraObjects) = BuildCidFontType0FontResources(BuildOpenTypeCidKeyedCffFontBytes());
        var bytes = BuildSinglePagePdfWithResources(
            100, 100, $"BT /F1 20 Tf 5 5 Td {BuildIdentityHHexString(cid)} Tj ET", resourcesBody, extraObjects);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.Empty(outcome.Notes);
        Assert.Equal(expectInk, outcome.Surface[11, 89] != default);
    }

    /// <summary>
    ///     Proves that text in a <c>CIDFontType0</c> descendant whose CID-keyed CFF program is malformed (here its
    ///     Top DICT declares <c>ROS</c> but has no <c>FDArray</c>) is not drawn and is not silent: the font is noted
    ///     as malformed, and the note's message carries the reason and names the font, while the page is still
    ///     rendered.
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_Type0_CidFontType0_MalformedCidKeyedCff_SkipsTextAndNotesTheReason()
    {
        // Arrange
        var fontBytes = BuildEmbeddedCffFontBytes(glyphCount: 3, includeRos: true);
        var (resourcesBody, extraObjects) = BuildCidFontType0FontResources(fontBytes);

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, $"BT /F1 20 Tf {BuildIdentityHHexString(1)} Tj ET", resourcesBody, extraObjects);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        var note = Assert.Single(outcome.Notes);
        Assert.Equal("pdf-font-malformed", note.Code);
        Assert.Equal(ImageSources.ImageDiagnosticSeverity.Warning, note.Severity);
        Assert.Contains("'Test'", note.Message);
        Assert.Contains("FDArray", note.Message);
    }

    /// <summary>Proves that a <c>/Type0</c> font dictionary with no <c>/DescendantFonts</c> entry is tolerated (PdfKit reports a font error and the text is not drawn): the page renders without throwing.</summary>
    [Fact]
    public void PdfDocument_Fonts_Type0_MissingDescendantFonts_IsTolerated()
    {
        // Arrange
        var fontDictObj = "<< /Type /Font /Subtype /Type0 /BaseFont /Test /Encoding /Identity-H >>"u8.ToArray();

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, $"BT /F1 20 Tf {BuildIdentityHHexString(1)} Tj ET", "/Font << /F1 5 0 R >>", [fontDictObj]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert
        Assert.Equal(100, surface.Width);
    }

    /// <summary>Proves that a <c>/DescendantFonts</c> array with other than exactly one element is tolerated: the page renders without throwing.</summary>
    [Fact]
    public void PdfDocument_Fonts_Type0_DescendantFontsNotSingleElement_IsTolerated()
    {
        // Arrange
        var fontDictObj =
            "<< /Type /Font /Subtype /Type0 /BaseFont /Test /Encoding /Identity-H /DescendantFonts [] >>"u8.ToArray();

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, $"BT /F1 20 Tf {BuildIdentityHHexString(1)} Tj ET", "/Font << /F1 5 0 R >>", [fontDictObj]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert
        Assert.Equal(100, surface.Width);
    }

    /// <summary>Proves that a descendant font whose <c>/FontDescriptor</c> has no embedded font program is tolerated (the text is drawn with a substitute font or skipped): the page renders without throwing.</summary>
    [Fact]
    public void PdfDocument_Fonts_Type0_NoEmbeddedFontFile_IsTolerated()
    {
        // Arrange
        var descriptorObj = "<< /Type /FontDescriptor >>"u8.ToArray();
        var descendantObj =
            "<< /Type /Font /Subtype /CIDFontType2 /BaseFont /Test /FontDescriptor 7 0 R >>"u8.ToArray();
        var fontDictObj =
            "<< /Type /Font /Subtype /Type0 /BaseFont /Test /Encoding /Identity-H /DescendantFonts [6 0 R] >>"u8.ToArray();

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, $"BT /F1 20 Tf {BuildIdentityHHexString(1)} Tj ET", "/Font << /F1 5 0 R >>",
            [fontDictObj, descendantObj, descriptorObj]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert
        Assert.Equal(100, surface.Width);
    }

    /// <summary>Proves that an absent <c>/DW</c> defaults to 1000 (a full em) and determines every CID's advance width when no <c>/W</c> entry applies.</summary>
    [Fact]
    public void PdfDocument_Fonts_Type0_Widths_DwDefault1000_DeterminesAdvance()
    {
        // Arrange: no /W declared, /DW absent -> defaults to 1000 -> advance = 1.0 * 20 = 20 for
        // both CIDs.
        var fontBytes = BuildEmbeddedFontBytes([], glyphCount: 3);
        var (resourcesBody, extraObjects) = BuildCompositeFontResources(fontBytes);

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, $"BT /F1 20 Tf 5 5 Td {BuildIdentityHHexString(1, 2)} Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: CID 1's square paints at text x [7, 15); CID 2 starts at Tm.x = 5 + 20 = 25,
        // painting at text x [27, 35) - clearly past the gap after CID 1's square.
        Assert.NotEqual(default, surface[11, 89]);
        Assert.Equal(default, surface[16, 89]);
        Assert.NotEqual(default, surface[31, 89]);
    }

    /// <summary>Proves that the individual-width <c>/W</c> sub-form (<c>c [w1 w2 ...]</c>) determines each listed CID's advance width.</summary>
    [Fact]
    public void PdfDocument_Fonts_Type0_Widths_WArrayIndividualForm_DeterminesAdvance()
    {
        // Arrange: CID 1's declared width is 500 (individual form) -> advance = 0.5 * 20 = 10.
        // CID 2 has no matching entry, so falls back to the default DW value of 1000.
        var fontBytes = BuildEmbeddedFontBytes([], glyphCount: 3);
        var (resourcesBody, extraObjects) = BuildCompositeFontResources(fontBytes, cidFontExtra: "/W [1 [500]]");

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, $"BT /F1 20 Tf 5 5 Td {BuildIdentityHHexString(1, 2)} Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: CID 2 starts at Tm.x = 5 + 10 = 15, painting at text x [17, 25).
        Assert.NotEqual(default, surface[11, 89]);
        Assert.Equal(default, surface[16, 89]);
        Assert.NotEqual(default, surface[21, 89]);
    }

    /// <summary>Proves that the range-width <c>/W</c> sub-form (<c>cFirst cLast w</c>) determines every CID in the range's advance width.</summary>
    [Fact]
    public void PdfDocument_Fonts_Type0_Widths_WArrayRangeForm_DeterminesAdvance()
    {
        // Arrange: both CID 1 and CID 2's declared width is 500 (range form) -> advance = 0.5 *
        // 20 = 10 each.
        var fontBytes = BuildEmbeddedFontBytes([], glyphCount: 3);
        var (resourcesBody, extraObjects) = BuildCompositeFontResources(fontBytes, cidFontExtra: "/W [1 2 500]");

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, $"BT /F1 20 Tf 5 5 Td {BuildIdentityHHexString(1, 2)} Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: CID 2 starts at Tm.x = 5 + 10 = 15, painting at text x [17, 25).
        Assert.NotEqual(default, surface[11, 89]);
        Assert.Equal(default, surface[16, 89]);
        Assert.NotEqual(default, surface[21, 89]);
    }

    /// <summary>Proves that a <c>/W</c> array entry whose second element is neither an array (individual form) nor a number (range form) is tolerated (PdfKit ignores the entry): the page renders without throwing.</summary>
    [Fact]
    public void PdfDocument_Fonts_Type0_Widths_MalformedWArray_IsTolerated()
    {
        // Arrange
        var fontBytes = BuildEmbeddedFontBytes([], glyphCount: 3);
        var (resourcesBody, extraObjects) = BuildCompositeFontResources(fontBytes, cidFontExtra: "/W [1 (bad)]");

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, $"BT /F1 20 Tf {BuildIdentityHHexString(1)} Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert
        Assert.Equal(100, surface.Width);
    }

    /// <summary>Proves that a <c>/W</c> array's <c>cFirst cLast w</c> range-form entry spanning an absurd number of CIDs (for example <c>[0 999999999 500]</c>) is tolerated without expanding the range or exhausting memory/time: the page renders without throwing.</summary>
    [Fact]
    public void PdfDocument_Fonts_Type0_Widths_WArrayRangeFormExcessiveSpan_IsTolerated()
    {
        // Arrange: a crafted range spanning essentially the entire CID space.
        var fontBytes = BuildEmbeddedFontBytes([], glyphCount: 3);
        var (resourcesBody, extraObjects) = BuildCompositeFontResources(fontBytes, cidFontExtra: "/W [0 999999999 500]");

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, $"BT /F1 20 Tf {BuildIdentityHHexString(1)} Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert
        Assert.Equal(100, surface.Width);
    }

    /// <summary>
    ///     Proves that a <c>/W</c> array's <c>cFirst cLast w</c> range-form entry whose
    ///     <c>cLast</c> is exactly <see cref="int.MaxValue"/> (a small, in-bounds span) still
    ///     terminates, rather than hanging forever: an <see cref="int"/>-typed loop counter would
    ///     overflow to <see cref="int.MinValue"/> on the final iteration and never satisfy its own
    ///     exit condition.
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_Type0_Widths_WArrayRangeFormCLastAtInt32MaxValue_Terminates()
    {
        // Arrange: a small, in-bounds span [int.MaxValue - 2, int.MaxValue].
        var fontBytes = BuildEmbeddedFontBytes([], glyphCount: 3);
        var (resourcesBody, extraObjects) = BuildCompositeFontResources(
            fontBytes, cidFontExtra: "/W [2147483645 2147483647 777]");

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, $"BT /F1 20 Tf {BuildIdentityHHexString(1)} Tj ET", resourcesBody, extraObjects);

        // Act: called synchronously with no timing assertion - a regression to an int-typed loop
        // counter would never return, which the test harness / CI job-level timeout reports as a
        // hung run (see the design notes on deterministic test guards).
        using var surface = RenderPdfBytes(bytes);

        // Assert
        Assert.NotNull(surface);
    }

    /// <summary>
    ///     Proves that <c>/Subtype /Type1</c> dispatches to simple-font resolution
    ///     (<c>BuildResolvedSimpleFont</c>) and, when the descriptor embeds a classic PostScript
    ///     <c>/FontDescriptor/FontFile</c> Type 1 font program, resolves and paints that program's
    ///     own glyph ink - proving the Phase B dispatch widening end to end.
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_Type1_DispatchesToSimpleFontResolution_PaintsGlyphInk()
    {
        // Arrange
        var (resourcesBody, extraObjects) = BuildEmbeddedType1FontResources();

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf 5 5 Td (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: text x [7, 15) holds the painted square glyph (design x [100, 500) of 1000,
        // scaled by fontSize 20, offset by originX 5, flipped for originY 5 on a 100-tall
        // MediaBox) - matching every other embedded-font flavor's own pixel-position convention.
        Assert.NotEqual(default, surface[11, 89]);
    }

    /// <summary>
    ///     Proves that an embedded <c>/FontDescriptor/FontFile</c> classic Type 1 program always
    ///     takes priority over fallback substitution: even though <c>/BaseFont</c> names an
    ///     entirely unmatched family, the embedded synthetic font's own known square glyph shape
    ///     is what gets rendered.
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_Type1_EmbeddedFontFileTakesPriorityOverFallback()
    {
        // Arrange: /BaseFont names a family unlikely to be installed/matched on any host.
        var (resourcesBody, extraObjects) = BuildEmbeddedType1FontResources(baseFontName: "TotallyUnlikelyFontFamilyXyzzy");

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf 5 5 Td (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: the embedded synthetic font's own known square glyph shape was painted (not a
        // differently-shaped fallback glyph).
        Assert.NotEqual(default, surface[11, 89]);
    }

    /// <summary>
    ///     Proves that a <c>/Subtype /Type1</c> font with no embedded <c>/FontFile</c> (and no
    ///     <c>/FontFile3</c>) resolves via <c>ResolveFallbackFont</c> (a Standard-14/system/
    ///     bundled-Liberation match) rather than throwing, and paints real visible glyph ink -
    ///     mirroring <c>PdfDocument_BuildResolvedFont_Standard14NoEmbeddedFont_ResolvesViaFallback</c>'s
    ///     own TrueType-subtype test, now proven reachable for <c>/Type1</c> too.
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_Type1_NoFontFile_ResolvesViaFallback()
    {
        // Arrange: /Helvetica, no /FontFile - Standard-14, sans-serif, non-bold, non-italic
        var descriptorObj = "<< /Type /FontDescriptor >>"u8.ToArray();
        var fontDictObj =
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /FirstChar 65 /LastChar 65 /Widths [600] /FontDescriptor 6 0 R >>"u8.ToArray();

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 40 Tf 10 30 Td (A) Tj ET", "/Font << /F1 5 0 R >>",
            [fontDictObj, descriptorObj]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: no exception, and some glyph ink was actually painted somewhere on the canvas
        var paintedAnyPixel = false;
        for (var y = 0; y < surface.Height && !paintedAnyPixel; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                if (surface[x, y].A > 0)
                {
                    paintedAnyPixel = true;
                    break;
                }
            }
        }

        Assert.True(paintedAnyPixel, "Expected the fallback-resolved /Type1 font to paint at least one visible pixel.");
    }

    /// <summary>
    ///     Proves that a simple font dictionary with no <c>/FontDescriptor</c> entry at all - as
    ///     PDF 32000-1 §9.6.2.2 explicitly permits for the standard 14 fonts, and as several
    ///     real-world producers (for example ReportLab) emit - resolves via
    ///     <c>ResolveFallbackFont</c> rather than throwing <see cref="InvalidDataException"/>.
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_SimpleFont_NoFontDescriptorAtAll_ResolvesViaFallback()
    {
        // Arrange: no /FontDescriptor key at all on the font dictionary.
        var fontDictObj = "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>"u8.ToArray();

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 40 Tf 10 30 Td (A) Tj ET", "/Font << /F1 5 0 R >>",
            [fontDictObj]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: no exception, and some glyph ink was actually painted somewhere on the canvas
        var paintedAnyPixel = false;
        for (var y = 0; y < surface.Height && !paintedAnyPixel; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                if (surface[x, y].A > 0)
                {
                    paintedAnyPixel = true;
                    break;
                }
            }
        }

        Assert.True(paintedAnyPixel, "Expected the fallback-resolved font (no /FontDescriptor at all) to paint at least one visible pixel.");
    }

    /// <summary>
    ///     Proves that a <c>/Subtype /Type1</c> descriptor declaring only <c>/FontFile3</c>
    ///     (neither <c>/FontFile</c> nor <c>/FontFile2</c>), whose <c>/FontFile3</c> stream is a
    ///     bare Type1C/CFF program (<c>/Subtype /Type1C</c>, no SFNT/OpenType wrapper), resolves
    ///     and paints that program's own glyph ink - the Type1C counterpart of
    ///     <see cref="PdfDocument_Fonts_Type1_DispatchesToSimpleFontResolution_PaintsGlyphInk"/>.
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_Type1_FontFile3Type1C_ResolvesEmbeddedFont_PaintsGlyphInk()
    {
        // Arrange
        var (resourcesBody, extraObjects) = BuildEmbeddedType1CFontResources();

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf 5 5 Td (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: text x [7, 15) holds the painted square glyph - matching every other
        // embedded-font flavor's own pixel-position convention.
        Assert.NotEqual(default, surface[11, 89]);
    }

    /// <summary>
    ///     Proves that a <c>/Subtype /Type1</c> descriptor's <c>/FontFile3</c> stream whose
    ///     declared <c>/Subtype</c> does not match its actual byte container shape - a bare,
    ///     standalone CFF program declared as <c>/OpenType</c> or <c>/CIDFontType0C</c> - still
    ///     resolves and paints real glyph ink, rather than throwing, per PDF 32000-1's leniency
    ///     around the declared <c>/Subtype</c> name versus the stream's actual byte container
    ///     shape: as of the shape-sniffing dispatch in <c>LoadType1CFont</c>
    ///     (<c>PdfDocument.Fonts.Type1.cs</c>), the stream's own decoded bytes - not its declared
    ///     <c>/Subtype</c> - determine which loader runs - the simple-font counterpart of
    ///     <see cref="PdfDocument_Fonts_Type0_CidFontType0_MismatchedSubtype_SfntBytes_ResolvesEmbeddedFont"/>.
    /// </summary>
    [Theory]
    [InlineData("/OpenType")]
    [InlineData("/CIDFontType0C")]
    public void PdfDocument_Fonts_Type1_MismatchedSubtype_BareCffBytes_ResolvesEmbeddedFont(string fontFileSubtype)
    {
        // Arrange: the bytes are a well-formed bare (standalone, non-SFNT-wrapped) CFF program
        // (the same shape PdfDocument_Fonts_Type1_FontFile3Type1C_ResolvesEmbeddedFont_PaintsGlyphInk
        // uses), but the stream's own declared /Subtype deliberately mismatches that shape.
        var (resourcesBody, extraObjects) = BuildEmbeddedType1CFontResources(fontFileSubtype: fontFileSubtype);

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf 5 5 Td (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: text x [7, 15) holds the painted square glyph.
        Assert.NotEqual(default, surface[11, 89]);
    }

    /// <summary>
    ///     Proves that a <c>/Subtype /Type1</c> descriptor's <c>/FontFile3</c> stream with no
    ///     <c>/Subtype</c> key at all still resolves and paints real glyph ink when its bytes are
    ///     a well-formed bare CFF program - the shape-sniffing dispatch in
    ///     <c>LoadType1CFont</c> never consults the declared <c>/Subtype</c> at all, so a missing
    ///     key is no different from any other (mismatched or absent) declared name.
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_Type1_MissingFontFile3Subtype_ResolvesEmbeddedFont()
    {
        // Arrange
        var (resourcesBody, extraObjects) = BuildEmbeddedType1CFontResources(fontFileSubtype: "");

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf 5 5 Td (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: text x [7, 15) holds the painted square glyph.
        Assert.NotEqual(default, surface[11, 89]);
    }

    /// <summary>
    ///     Proves that text in a <c>/Subtype /Type1</c> font whose descriptor's <c>/FontFile3</c> stream has
    ///     decoded bytes that match neither a recognized SFNT container nor a structurally plausible
    ///     bare CFF header is not drawn and the unsupported font program is noted - the
    ///     shape-sniffing dispatch in <c>LoadType1CFont</c> is lenient about the declared
    ///     <c>/Subtype</c> name, never about the bytes themselves - the simple-font counterpart
    ///     of <see cref="PdfDocument_Fonts_Type0_CidFontType0_UnrecognizedFontFile3Bytes_SkipsTextAndNotesUnsupportedFont"/>.
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_Type1_UnrecognizedFontFile3Bytes_SkipsTextAndNotesUnsupportedFont()
    {
        // Arrange: a short, synthetic, non-corpus byte array that is neither a recognized SFNT
        // version/collection tag nor a plausible bare-CFF header (major version byte != 1).
        byte[] garbageBytes = "NOTAFONT"u8.ToArray();
        var (resourcesBody, extraObjects) = BuildEmbeddedType1CFontResources(fontFileBytes: garbageBytes);

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-font-fontfile3-unrecognized-shape", outcome.FirstCode);
        Assert.Equal(ImageSources.ImageDiagnosticSeverity.Unsupported, outcome.FirstSeverity);
    }

    /// <summary>
    ///     Proves that text in a font whose embedded <c>/FontFile</c> stream is missing its own required
    ///     <c>/Length1</c> entry (read from the stream itself, not the <c>/FontDescriptor</c>) is not drawn and the
    ///     font is noted as malformed, rather than failing the page.
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_Type1_FontFileMissingLength1_SkipsTextAndNotesMalformedFont()
    {
        // Arrange: a /FontFile stream declaring only /Length2 (no /Length1 at all).
        var (fontFileBytes, _, length2) = SyntheticFontBuilder.Type1(
            [(".notdef", BuildEmptyType1Charstring()), ("A", BuildSquareType1Charstring())]);
        var fontFileObj = BuildStreamObjectBody($"/Length2 {length2}", fontFileBytes);
        var descriptorObj = "<< /Type /FontDescriptor /FontFile 7 0 R >>"u8.ToArray();
        var fontDictObj =
            "<< /Type /Font /Subtype /Type1 /BaseFont /Test /FirstChar 65 /LastChar 65 /Widths [600] /FontDescriptor 6 0 R >>"u8.ToArray();

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf (A) Tj ET", "/Font << /F1 5 0 R >>",
            [fontDictObj, descriptorObj, fontFileObj]);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-font-malformed", outcome.FirstCode);
    }

    /// <summary>
    ///     Proves that text in a font whose embedded <c>/FontFile</c> stream is missing its own required
    ///     <c>/Length2</c> entry (read from the stream itself, not the <c>/FontDescriptor</c>) is not drawn and the
    ///     font is noted as malformed.
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_Type1_FontFileMissingLength2_SkipsTextAndNotesMalformedFont()
    {
        // Arrange: BuildEmbeddedType1FontResources(omitLength2: true) declares only /Length1.
        var (resourcesBody, extraObjects) = BuildEmbeddedType1FontResources(omitLength2: true);

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-font-malformed", outcome.FirstCode);
    }

    /// <summary>
    ///     Proves that text in a font whose embedded <c>/FontFile</c> stream has a <c>/Length2</c> entry that is
    ///     present but not a number is not drawn and the font is noted as malformed.
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_Type1_FontFileNonNumericLength2_SkipsTextAndNotesMalformedFont()
    {
        // Arrange
        var (fontFileBytes, length1, _) = SyntheticFontBuilder.Type1(
            [(".notdef", BuildEmptyType1Charstring()), ("A", BuildSquareType1Charstring())]);
        var fontFileObj = BuildStreamObjectBody($"/Length1 {length1} /Length2 /NotANumber", fontFileBytes);
        var descriptorObj = "<< /Type /FontDescriptor /FontFile 7 0 R >>"u8.ToArray();
        var fontDictObj =
            "<< /Type /Font /Subtype /Type1 /BaseFont /Test /FirstChar 65 /LastChar 65 /Widths [600] /FontDescriptor 6 0 R >>"u8.ToArray();

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf (A) Tj ET", "/Font << /F1 5 0 R >>",
            [fontDictObj, descriptorObj, fontFileObj]);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-font-malformed", outcome.FirstCode);
    }

    /// <summary>
    ///     Proves that an explicit <c>/Encoding /StandardEncoding</c> resolves code <c>0x27</c>
    ///     ("quoteright", Unicode <c>U+2019</c>) differently than <c>/WinAnsiEncoding</c> does
    ///     (which maps the same code to "quotesingle", Unicode <c>U+0027</c>) - the code's mapped
    ///     codepoint is what actually differs between the two base encodings for this fixture, not
    ///     merely the glyph name.
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_StandardEncoding_DiffersFromWinAnsiEncoding()
    {
        // Arrange: the font's only mapped codepoint is U+2019 (quoteright), which /StandardEncoding
        // maps code 0x27 to, but /WinAnsiEncoding maps code 0x27 to U+0027 (quotesingle) instead.
        var fontBytes = BuildEmbeddedFontBytes([(0x2019, 1)]);
        var (resourcesBody, extraObjects) = BuildSimpleTrueTypeFontResources(
            fontBytes,
            fontDictExtra: "/FirstChar 0 /LastChar 255 /Widths [" + string.Join(' ', Enumerable.Repeat(600, 256)) + "] /Encoding /StandardEncoding");

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf 5 50 Td (') Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: glyph 1's square is painted at the position code 0x27 resolves to under
        // /StandardEncoding (U+2019), which this font has a mapped glyph for.
        Assert.NotEqual(default, surface[11, 44]);
    }

    /// <summary>
    ///     Proves that, unlike <see cref="PdfDocument_Fonts_StandardEncoding_DiffersFromWinAnsiEncoding"/>,
    ///     the default (no <c>/Encoding</c> entry) <c>/WinAnsiEncoding</c> base encoding does not
    ///     paint the same code's glyph, since it resolves code <c>0x27</c> to Unicode <c>U+0027</c>
    ///     (quotesingle) instead of <c>U+2019</c> (quoteright) - confirming the two base encodings
    ///     are genuinely different for this code, not merely that some encoding resolved.
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_StandardEncoding_Absent_DefaultWinAnsiDoesNotPaintQuoteright()
    {
        // Arrange: same font as the /StandardEncoding test (only codepoint U+2019 mapped), but no
        // /Encoding entry at all, so the default /WinAnsiEncoding applies instead.
        var fontBytes = BuildEmbeddedFontBytes([(0x2019, 1)]);
        var (resourcesBody, extraObjects) = BuildSimpleTrueTypeFontResources(
            fontBytes,
            fontDictExtra: "/FirstChar 0 /LastChar 255 /Widths [" + string.Join(' ', Enumerable.Repeat(600, 256)) + "]");

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf 5 50 Td (') Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: no glyph outline is painted anywhere in the expected region.
        Assert.Equal(default, surface[11, 44]);
    }

    /// <summary>
    ///     Proves <c>BuildResolvedFont</c>'s <c>Type3</c> dispatch: a minimal
    ///     <c>/Subtype /Type3</c> font declaring a single glyph (code <c>65</c> ('A'), mapped via
    ///     <c>/Encoding</c>/<c>/Differences</c> to glyph name <c>/Square</c>, whose
    ///     <c>/CharProcs</c> content stream paints a filled design-space rectangle) paints that
    ///     glyph's ink, at the device location its default <c>/FontMatrix</c>
    ///     (<c>[0.001 0 0 0.001 0 0]</c>) scales it to - the same location an equivalent
    ///     <c>/UnitsPerEm 1000</c> TrueType outline glyph would paint at (see
    ///     <c>PdfDocument_Fonts_Type1_*</c> tests' own, numerically identical, pixel assertions).
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_Type3_MinimalFont_DifferencesAndCharProcs_PaintsGlyphInk()
    {
        // Arrange: glyph /Square paints a filled rectangle spanning design (100,100)-(500,500).
        var (resourcesBody, extraObjects) = BuildType3FontResources(
            [("Square", "100 100 400 400 re f"u8.ToArray())],
            "65 /Square");

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf 5 5 Td (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: device x [7,15), y [85,93) - identical to the Type1/TrueType embedded-font
        // tests' own pixel assertions for the same design-space rectangle and /FontMatrix-
        // equivalent 0.001 scale.
        Assert.NotEqual(default, surface[11, 89]);

        // Assert: well outside the glyph's painted region, nothing is painted.
        Assert.Equal(default, surface[50, 50]);
    }

    /// <summary>
    ///     Proves that a non-default, anisotropic <c>/FontMatrix</c>
    ///     (<c>[0.002 0 0 0.0015 0 0]</c> - a different horizontal/vertical scale, neither of which
    ///     is the conventional <c>0.001</c>) is actually consulted to compute the glyph's painted
    ///     device location - not merely accepted and ignored in favor of a hardcoded
    ///     <c>0.001</c>/1000-unit-em assumption (the highest-risk area of this feature, per the
    ///     implementation plan).
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_Type3_NonDefaultFontMatrix_ScalesGlyphGeometry()
    {
        // Arrange: same glyph rectangle (100,100)-(500,500) as the minimal-font test, but with
        // /FontMatrix [0.002 0 0.0015 0 0] instead of the conventional [0.001 0 0 0.001 0 0].
        var (resourcesBody, extraObjects) = BuildType3FontResources(
            [("Square", "100 100 400 400 re f"u8.ToArray())],
            "65 /Square",
            fontMatrix: "[0.002 0 0 0.0015 0 0]");

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf 5 5 Td (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: under this /FontMatrix, the rectangle lands at device x [9,25), y [80,92) -
        // verified empirically against the implementation's own rasterization.
        Assert.NotEqual(default, surface[17, 86]);

        // Assert: device (8,92) lies inside the region the rectangle would occupy under the
        // conventional (but, for this font, wrong) 0.001 /FontMatrix scale (x [7,15), y [85,93))
        // but outside this font's own, correctly-scaled region (x [9,25), y [80,92)) - proving the
        // glyph was positioned using this font's actual /FontMatrix, not a hardcoded assumption.
        Assert.Equal(default, surface[8, 92]);
    }

    /// <summary>
    ///     Proves that <c>Resolve</c>'s glyph-advance width is the <c>/Widths</c> entry scaled
    ///     through <c>/FontMatrix</c> (<c>Vector2.TransformNormal</c>) - not divided by the
    ///     simple/composite-font convention of <c>1000</c> - by painting two glyphs in a single
    ///     <c>Tj</c> and asserting the second glyph's device position reflects the first glyph's
    ///     <c>/FontMatrix</c>-scaled (not <c>/1000</c>-scaled) advance.
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_Type3_Widths_ScaledViaFontMatrix_DeterminesAdvance()
    {
        // Arrange: /FontMatrix [0.0025 0 0 0.001 0 0] (a deliberately non-conventional horizontal
        // scale); code 65 ('A') declares /Widths entry 1000 (glyph-space units). The correct
        // advance is 1000 * 0.0025 * 20pt = 50 text-space units; a /1000-divided (wrong)
        // convention would instead advance only 1000/1000 * 20pt = 20 units.
        var (resourcesBody, extraObjects) = BuildType3FontResources(
            [("Square", "100 100 400 400 re f"u8.ToArray())],
            "65 /Square 66 /Square",
            fontMatrix: "[0.0025 0 0 0.001 0 0]",
            fontDictExtra: "/FirstChar 65 /LastChar 66 /Widths [1000 1000]");

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf 5 5 Td (AB) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: the first glyph paints at its own origin (device x [10,30)).
        Assert.NotEqual(default, surface[20, 89]);

        // Assert: the second glyph paints at the correctly-advanced origin (tx = 5 + 50 = 55,
        // device x [60,80)) - proving the /FontMatrix-scaled (not /1000-scaled) width was used.
        Assert.NotEqual(default, surface[70, 89]);

        // Assert: the second glyph does NOT paint at the position a wrong, /1000-divided-width
        // advance would have produced (tx = 5 + 20 = 25, device x [30,50)).
        Assert.Equal(default, surface[40, 89]);
    }

    /// <summary>
    ///     Proves that a character code with no <c>/Encoding</c>/<c>/Differences</c> mapping at
    ///     all paints nothing (no exception), but still advances the text position by its declared
    ///     <c>/Widths</c> entry.
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_Type3_UnmappedCode_NoDifferencesEntry_PaintsNothingButAdvances()
    {
        // Arrange: only code 65 ('A') is mapped via /Differences; code 66 ('B') has a declared
        // /Widths entry (750) but no glyph-name mapping at all. "(BA)" shows B first (unmapped,
        // paints nothing, but still advances 750 * 0.001 * 20pt = 15 units), then A (mapped,
        // painted at the resulting, advanced origin).
        var (resourcesBody, extraObjects) = BuildType3FontResources(
            [("Square", "100 100 400 400 re f"u8.ToArray())],
            "65 /Square",
            fontDictExtra: "/FirstChar 65 /LastChar 66 /Widths [750 750]");

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf 5 5 Td (BA) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: 'A' paints at the advanced origin (tx = 5 + 15 = 20, device x [22,30)) - proving
        // the unmapped 'B' code's declared width was still applied.
        Assert.NotEqual(default, surface[25, 89]);

        // Assert: nothing paints at the un-advanced origin (tx = 5, device x [7,15)) - proving 'B'
        // itself painted nothing.
        Assert.Equal(default, surface[10, 89]);
    }

    /// <summary>
    ///     Proves that a character code mapped (via <c>/Differences</c>) to a glyph name absent
    ///     from <c>/CharProcs</c> paints nothing (no exception), but still advances the text
    ///     position by its declared <c>/Widths</c> entry - the companion leniency case to
    ///     <see cref="PdfDocument_Fonts_Type3_UnmappedCode_NoDifferencesEntry_PaintsNothingButAdvances"/>.
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_Type3_MappedGlyphNameAbsentFromCharProcs_PaintsNothingButAdvances()
    {
        // Arrange: code 66 ('B') is mapped via /Differences to glyph name /Missing, which has no
        // corresponding /CharProcs entry (only /Square, for code 65 ('A'), is supplied).
        var (resourcesBody, extraObjects) = BuildType3FontResources(
            [("Square", "100 100 400 400 re f"u8.ToArray())],
            "65 /Square 66 /Missing",
            fontDictExtra: "/FirstChar 65 /LastChar 66 /Widths [750 750]");

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf 5 5 Td (BA) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: 'A' paints at the advanced origin (tx = 5 + 15 = 20, device x [22,30)).
        Assert.NotEqual(default, surface[25, 89]);

        // Assert: nothing paints at the un-advanced origin (tx = 5, device x [7,15)).
        Assert.Equal(default, surface[10, 89]);
    }

    /// <summary>
    ///     Proves that a <c>/Subtype /Type3</c> font dictionary with a missing or malformed required entry
    ///     (<c>/FontMatrix</c> absent, of the wrong length, or holding a non-number; <c>/CharProcs</c> absent
    ///     or not a dictionary) is tolerated: PdfKit reads what it can and the page renders without throwing.
    /// </summary>
    /// <param name="entries">The font dictionary entries under test.</param>
    [Theory]
    [InlineData("/CharProcs << /Square 6 0 R >>")]
    [InlineData("/FontMatrix [0.001 0 0 0.001 0] /CharProcs << /Square 6 0 R >>")]
    [InlineData("/FontMatrix [0.001 0 0 0.001 0 0 0] /CharProcs << /Square 6 0 R >>")]
    [InlineData("/FontMatrix [0.001 0 0 0.001 /Foo 0] /CharProcs << /Square 6 0 R >>")]
    [InlineData("/FontMatrix [0.001 0 0 0.001 0 0]")]
    [InlineData("/FontMatrix [0.001 0 0 0.001 0 0] /CharProcs 42")]
    public void PdfDocument_Fonts_Type3_MalformedFontDictionary_IsTolerated(string entries)
    {
        // Arrange: a /Subtype /Type3 font dictionary with the entries under test.
        var glyphStreamObj = BuildStreamObjectBody(string.Empty, "100 100 400 400 re f"u8.ToArray());
        var fontDictObj = System.Text.Encoding.ASCII.GetBytes(
            $"<< /Type /Font /Subtype /Type3 {entries} " +
            "/Encoding << /Differences [65 /Square] >> /FirstChar 65 /LastChar 65 /Widths [750] >>");

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf (A) Tj ET", "/Font << /F1 5 0 R >>", [fontDictObj, glyphStreamObj]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert
        Assert.Equal(100, surface.Width);
    }

    /// <summary>
    ///     Proves that a glyph procedure's own <c>cm</c>/color-operator mutations are fully
    ///     isolated - they do not leak back into the invoking content stream's graphics state
    ///     after the glyph finishes painting - mirroring
    ///     <see cref="PdfDocument_Images_DoOperator_NestedFormXObjects_RestoresGraphicsStateAfterReturn"/>'s
    ///     own Form-XObject state-isolation proof, applied to a Type3 glyph procedure's re-entrant
    ///     execution instead.
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_Type3_GlyphProc_GraphicsStateIsolated_DoesNotLeakOut()
    {
        // Arrange: /FontMatrix [1 0 0 1 0 0] (identity) with /Tf 1 and no /Td, so the glyph's own
        // content-stream coordinates map 1:1 onto the same device space a Form XObject's own
        // BBox-space coordinates would (see the Form XObject test this mirrors). The glyph
        // procedure applies "2 0 0 2 0 0 cm 1 0 0 rg" before painting its own rectangle; the page
        // then paints its own rectangle, in its own default (black) fill color, after Tj returns.
        var (resourcesBody, extraObjects) = BuildType3FontResources(
            [("Square", "2 0 0 2 0 0 cm 1 0 0 rg 5 5 10 10 re f"u8.ToArray())],
            "65 /Square",
            fontMatrix: "[1 0 0 1 0 0]",
            fontDictExtra: "/FirstChar 65 /LastChar 65 /Widths [0]");

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 1 Tf (A) Tj ET 40 10 5 5 re f", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: the glyph's own rectangle, scaled 2x and filled red by its own "cm"/"rg", lands
        // at device (10,70)-(30,90) - its center is painted red.
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[20, 80]);

        // Assert: the page's own rectangle (painted after Tj returns) lands at its own normal,
        // unscaled device position (40,85)-(45,90), in the page's own default black fill color -
        // proving the glyph's "cm"/"rg" did not leak back out into the invoking stream's graphics
        // state.
        Assert.Equal(Black, surface[42, 87]);

        // Assert: the device position the page's rectangle would occupy if the glyph's 2x scale
        // had leaked ((80,70)-(90,80)) is left blank.
        Assert.Equal(default, surface[85, 75]);
    }

    /// <summary>
    ///     Proves that a <c>d0</c> operator inside a glyph procedure is parsed (operand
    ///     count/type validated) and then discarded - its <c>wx</c> operand is never fed back into
    ///     glyph-advance layout, which remains solely determined by the font's own declared
    ///     <c>/Widths</c> entry (scaled via <c>/FontMatrix</c>).
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_Type3_D0Operator_ParsedButDoesNotAffectAdvanceWidth()
    {
        // Arrange: code 65's glyph procedure declares "2000 d0" (a /d0 width wildly different from
        // the font's own declared /Widths entry of 750) before painting; "(AA)" shows the same
        // glyph twice. The correct second-glyph advance is 750 * 0.001 * 20pt = 15 units (from
        // /Widths); a bug that fed d0's wx back into layout would instead advance
        // 2000 * 0.001 * 20pt = 40 units.
        var (resourcesBody, extraObjects) = BuildType3FontResources(
            [("Square", "2000 0 d0 100 100 400 400 re f"u8.ToArray())],
            "65 /Square",
            fontDictExtra: "/FirstChar 65 /LastChar 65 /Widths [750]");

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf 5 5 Td (AA) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: the second glyph paints at the /Widths-correct origin (tx = 5 + 15 = 20, device
        // x [22,30)).
        Assert.NotEqual(default, surface[25, 89]);

        // Assert: the second glyph does NOT paint at the position a d0-driven (wrong) advance
        // would have produced (tx = 5 + 40 = 45, device x [47,55)).
        Assert.Equal(default, surface[50, 89]);
    }

    /// <summary>
    ///     Proves that a <c>/Subtype /Type3</c> font with no <c>/Resources</c> entry of its own
    ///     falls back, at glyph-paint time, to the invoking page's own <c>/Resources</c> - exactly
    ///     like a <c>/Subtype /Form</c> XObject with no <c>/Resources</c> of its own (per PDF
    ///     specification section 9.6.5.3) - proven by a glyph procedure that invokes a Form
    ///     XObject (<c>/Fm0</c>) declared only in the page's own <c>/Resources</c>, not the
    ///     Type3 font's.
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_Type3_NoOwnResources_FallsBackToOuterPageResources()
    {
        // Arrange: the glyph procedure for code 65 ('A') does "/Fm0 Do"; /Fm0 is declared only in
        // the page's own /Resources (the Type3 font declares no /Resources of its own at all).
        var formStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Form /BBox [0 0 1000 1000]", "100 100 400 400 re f"u8.ToArray());

        var (fontResourcesBody, fontExtraObjects) = BuildType3FontResources(
            [("Square", "/Fm0 Do"u8.ToArray())],
            "65 /Square");

        var resourcesBody = fontResourcesBody + " /XObject << /Fm0 7 0 R >>";
        var extraObjects = new List<byte[]>(fontExtraObjects) { formStream };

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf 5 5 Td (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: the Form XObject's rectangle paints at the same device location the minimal-
        // font test's own directly-painted rectangle does (device x [7,15), y [85,93)) - proving
        // /Fm0 was successfully resolved from the page's own /Resources while painting the glyph.
        Assert.NotEqual(default, surface[11, 89]);
    }

    /// <summary>
    ///     Proves that a self-referencing Type 3 glyph procedure - one that re-shows its own code
    ///     via <c>Tj</c> from inside its own content stream - is tolerated: PdfKit stops the
    ///     recursion and reports an issue, so the page renders without throwing, hanging or
    ///     overflowing the call stack.
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_Type3_SelfReferencingGlyphProc_IsTolerated()
    {
        // Arrange: glyph /Square (code 65) re-shows its own code via "(A) Tj" inside its own
        // content stream.
        var (resourcesBody, extraObjects) = BuildType3FontResources(
            [("Square", "(A) Tj"u8.ToArray())],
            "65 /Square");

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var stream = new MemoryStream(bytes);
        using var document = PdfDocument.Open(stream);
        using var surface = document.Render(0, 100, 100, Transparent);

        // Assert
        Assert.Equal(100, surface.Width);
    }

    /// <summary>
    ///     Proves that a render mode of <c>3</c> (invisible) skips Type3 glyph-procedure execution
    ///     entirely - <c>ShowGlyph</c>'s <c>ResolvedType3Font</c> branch only calls
    ///     <c>PaintType3Glyph</c> when <c>_gs.RenderMode != 3</c> - while the shared, unconditional
    ///     trailing displacement/advance logic still advances the text position by each glyph's
    ///     declared <c>/Widths</c> entry.
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_Type3_RenderMode3_SkipsGlyphProcedureButStillAdvances()
    {
        // Arrange: the same minimal filled-rectangle /Square glyph (code 65, /Widths [750]) as
        // PdfDocument_Fonts_Type3_MinimalFont_DifferencesAndCharProcs_PaintsGlyphInk. "3 Tr (AA)
        // Tj" shows two glyphs under render mode 3 (invisible) - each should advance the text
        // position by its declared width (750 * 0.001 * 20pt = 15 units) without painting
        // anything. "0 Tr (A) Tj" then shows a third, visible glyph at the now fully-advanced
        // origin.
        var (resourcesBody, extraObjects) = BuildType3FontResources(
            [("Square", "100 100 400 400 re f"u8.ToArray())],
            "65 /Square");

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf 5 5 Td 3 Tr (AA) Tj 0 Tr (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: nothing paints at the first invisible glyph's own, would-be-painted device
        // location (tx = 5, device x [7,15), y [85,93)) - proving the glyph procedure never
        // executed.
        Assert.Equal(default, surface[11, 89]);

        // Assert: nothing paints at the second invisible glyph's own, would-be-painted device
        // location either (tx = 5 + 15 = 20, device x [22,30)).
        Assert.Equal(default, surface[25, 89]);

        // Assert: the third, visible glyph paints at the fully-advanced origin (tx = 5 + 15 + 15
        // = 35, device x [37,45)) - proving both invisible glyphs' declared widths were applied
        // to the text position even though neither painted.
        Assert.NotEqual(default, surface[40, 89]);
    }

    /// <summary>
    ///     Proves that Type3 glyphs behave identically under <c>Tr</c> modes <c>1</c> (stroke) and
    ///     <c>2</c> (fill+stroke) as they do under mode <c>0</c> (fill) - a Type3 glyph is an
    ///     arbitrary re-executed content-stream procedure, not an outline, so
    ///     <c>PaintType3Glyph</c>/<c>ShowGlyph</c>'s <c>ResolvedType3Font</c> branch has no
    ///     fill/stroke distinction at all (only the shared <c>!= 3</c> invisible-mode gate applies);
    ///     the new mode-aware outline fill/stroke logic added to <c>ShowGlyph</c>'s non-Type3
    ///     branch is therefore never reached for a Type3 font, and the glyph procedure's own ink
    ///     paints exactly as it does for <see cref="PdfDocument_Fonts_Type3_MinimalFont_DifferencesAndCharProcs_PaintsGlyphInk"/>.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void PdfDocument_Fonts_Type3_RenderMode1Or2_BehavesLikeRenderMode0(int mode)
    {
        // Arrange: the same minimal filled-rectangle /Square glyph (code 65) as
        // PdfDocument_Fonts_Type3_MinimalFont_DifferencesAndCharProcs_PaintsGlyphInk.
        var (resourcesBody, extraObjects) = BuildType3FontResources(
            [("Square", "100 100 400 400 re f"u8.ToArray())],
            "65 /Square");

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, $"BT /F1 20 Tf {mode} Tr 5 5 Td (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: device x [7,15), y [85,93) - identical to mode 0's own pixel assertions; the
        // glyph procedure's ink paints regardless of the (irrelevant, for Type3) render mode.
        Assert.NotEqual(default, surface[11, 89]);

        // Assert: well outside the glyph's painted region, nothing is painted.
        Assert.Equal(default, surface[50, 50]);
    }

    /// <summary>
    ///     Proves that a <c>d1</c> operator (6 operands: <c>wx wy llx lly urx ury</c>) inside a
    ///     glyph procedure is parsed (operand count/type validated) and then discarded - its
    ///     <c>wx</c> operand is never fed back into glyph-advance layout, which remains solely
    ///     determined by the font's own declared <c>/Widths</c> entry - mirroring
    ///     <see cref="PdfDocument_Fonts_Type3_D0Operator_ParsedButDoesNotAffectAdvanceWidth"/>'s own
    ///     <c>d0</c> proof, applied to <c>d1</c>'s own 6-operand path instead.
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_Type3_D1Operator_ParsedButDoesNotAffectAdvanceWidth()
    {
        // Arrange: code 65's glyph procedure declares "2000 0 0 0 100 100 d1" (a /d1 wx wildly
        // different from the font's own declared /Widths entry of 750) before painting; "(AA)"
        // shows the same glyph twice. The correct second-glyph advance is 750 * 0.001 * 20pt = 15
        // units (from /Widths); a bug that fed d1's wx back into layout would instead advance
        // 2000 * 0.001 * 20pt = 40 units.
        var (resourcesBody, extraObjects) = BuildType3FontResources(
            [("Square", "2000 0 0 0 100 100 d1 100 100 400 400 re f"u8.ToArray())],
            "65 /Square",
            fontDictExtra: "/FirstChar 65 /LastChar 65 /Widths [750]");

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf 5 5 Td (AA) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: the second glyph paints at the /Widths-correct origin (tx = 5 + 15 = 20, device
        // x [22,30)).
        Assert.NotEqual(default, surface[25, 89]);

        // Assert: the second glyph does NOT paint at the position a d1-driven (wrong) advance
        // would have produced (tx = 5 + 40 = 45, device x [47,55)).
        Assert.Equal(default, surface[50, 89]);
    }

    /// <summary>
    ///     Proves that a stray <c>d0</c>/<c>d1</c> pair issued in an ordinary, non-Type3 page
    ///     content stream (no font ever selected at all) renders successfully with no exception
    ///     and no visible effect - proving the shared <c>d0</c>/<c>d1</c>
    ///     dispatch (<c>PdfDocument.ContentStream.cs</c>) is unconditional, not gated on "currently
    ///     inside a Type3 glyph procedure".
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_Type3_StrayD0D1OutsideGlyphProc_NoExceptionNoEffect()
    {
        // Arrange/Act: a stray d0 (2 operands) and d1 (6 operands) issued directly in an ordinary
        // page content stream, followed by an ordinary filled rectangle.
        using var surface = RenderContent("5 5 d0 1 1 2 2 3 3 d1 10 10 20 20 re f");

        // Assert: no exception was thrown (RenderContent above completed), and the rectangle
        // after the stray d0/d1 painted normally at its expected device location (device x
        // [10,30), y [70,90)).
        Assert.Equal(Black, surface[20, 80]);
    }

    /// <summary>
    ///     Proves that a Type 3 font's own <c>/Resources</c> takes precedence over the invoking
    ///     page's own <c>/Resources</c> when both declare an XObject of the same name - the
    ///     non-null branch of <c>PaintType3Glyph</c>'s <c>_resources = font.Resources ??
    ///     _resources</c> fallback, distinct from
    ///     <see cref="PdfDocument_Fonts_Type3_NoOwnResources_FallsBackToOuterPageResources"/>'s own
    ///     null-branch proof.
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_Type3_OwnResourcesTakePrecedenceOverPageResources_UsesFontResources()
    {
        // Arrange: both the Type3 font's own /Resources and the page's own /Resources declare an
        // XObject named /Fm0 - the font's own paints red, the page's own paints blue. The glyph
        // procedure for code 65 ('A') does "/Fm0 Do".
        var redFormStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Form /BBox [0 0 1000 1000]", "1 0 0 rg 0 0 1000 1000 re f"u8.ToArray());
        var blueFormStream = BuildStreamObjectBody(
            "/Type /XObject /Subtype /Form /BBox [0 0 1000 1000]", "0 0 1 rg 0 0 1000 1000 re f"u8.ToArray());

        var (fontResourcesBody, fontExtraObjects) = BuildType3FontResources(
            [("Square", "/Fm0 Do"u8.ToArray())],
            "65 /Square",
            type3ResourcesBody: "/XObject << /Fm0 7 0 R >>");

        var resourcesBody = fontResourcesBody + " /XObject << /Fm0 8 0 R >>";
        var extraObjects = new List<byte[]>(fontExtraObjects) { redFormStream, blueFormStream };

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf 5 5 Td (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: the glyph paints red (the font's own /Fm0, not the page's blue /Fm0) at the
        // expected glyph-matrix-transformed device location (device x [5,25), y [75,95)).
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[15, 85]);
    }

    #endregion

    #region Text

    /// <summary>Proves that <c>Tj</c> paints a glyph outline through the composed text-rendering matrix, positioned per <c>Tf</c>/<c>Td</c>.</summary>
    [Fact]
    public void PdfDocument_Text_ShowText_PaintsGlyphAtComposedTextRenderingMatrix()
    {
        // Arrange
        var fontBytes = BuildEmbeddedFontBytes([(65, 1), (66, 2)]);
        var (resourcesBody, extraObjects) = BuildSimpleTrueTypeFontResources(fontBytes);
        var bytes = BuildSinglePagePdfWithResources(100, 100, "BT /F1 20 Tf 5 50 Td (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: text x [7, 15), text y [52, 60) -> device x [7, 15), device y [40, 48).
        Assert.NotEqual(default, surface[10, 44]);
        Assert.Equal(default, surface[50, 50]);
    }

    /// <summary>Proves that a text-showing operator issued before any <c>Tf</c> is tolerated (PdfKit skips the text and reports an issue): the page renders without throwing.</summary>
    [Theory]
    [InlineData("BT (A) Tj ET")]
    [InlineData("BT (A) ' ET")]
    [InlineData("BT 0 0 (A) \" ET")]
    [InlineData("BT [(A)] TJ ET")]
    public void PdfDocument_Text_ShowText_NoFontSelected_IsTolerated(string content)
    {
        AssertToleratedAndBlank(content);
    }

    /// <summary>Proves that render mode 3 (invisible) lays out but does not paint a glyph.</summary>
    [Fact]
    public void PdfDocument_Text_RenderMode3_Invisible_DoesNotPaintGlyph()
    {
        // Arrange
        var fontBytes = BuildEmbeddedFontBytes([(65, 1), (66, 2)]);
        var (resourcesBody, extraObjects) = BuildSimpleTrueTypeFontResources(fontBytes);
        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf 3 Tr 5 50 Td (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: nowhere in the surface has any painted pixel.
        for (var y = 0; y < 100; y++)
        {
            for (var x = 0; x < 100; x++)
            {
                Assert.Equal(default, surface[x, y]);
            }
        }
    }

    /// <summary>Proves that render mode 3 still advances the text position (glyphs are laid out, just not painted).</summary>
    [Fact]
    public void PdfDocument_Text_RenderMode3_Invisible_StillAdvancesTextPosition()
    {
        // Arrange: 'A' is invisible (mode 3); 'B' switches back to mode 0 (fill) and should
        // still appear offset by 'A's own advance, proving 'A' was laid out, not skipped.
        var fontBytes = BuildEmbeddedFontBytes([(65, 1), (66, 2)]);
        var (resourcesBody, extraObjects) = BuildSimpleTrueTypeFontResources(fontBytes);
        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf 5 5 Td 3 Tr (A) Tj 0 Tr (B) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: 'A' paints nothing; 'B' starts at Tm.x = 5 + 12 = 17, painting at text x [19, 27).
        Assert.Equal(default, surface[11, 89]);
        Assert.NotEqual(default, surface[23, 89]);
    }

    /// <summary>
    ///     Proves that render mode <c>1</c> (stroke) paints a stroked glyph outline without
    ///     filling the glyph's interior - the stroke color (red) appears along the outline's edge,
    ///     while the glyph's geometric center (which mode <c>0</c>/<c>2</c> would fill) remains
    ///     unpainted.
    /// </summary>
    [Fact]
    public void PdfDocument_Text_RenderMode1_Stroke_PaintsStrokedOutlineNotSolidFill()
    {
        // Arrange: square glyph (device x [7,15), y [40,48) - see
        // PdfDocument_Text_ShowText_PaintsGlyphAtComposedTextRenderingMatrix) stroked red with a
        // thick (2 device pixel) line width, so the stroke reliably covers its edge pixels. Fill
        // color (black, the default) would paint the center under mode 0/2, but must NOT appear
        // here under mode 1.
        var fontBytes = BuildEmbeddedFontBytes([(65, 1)]);
        var (resourcesBody, extraObjects) = BuildSimpleTrueTypeFontResources(fontBytes);
        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf 2 w 1 Tr 1 0 0 RG 5 50 Td (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: the left edge of the glyph's outline (device x = 7) is stroked red.
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[7, 44]);

        // Assert: the glyph's geometric center (device x = 11, equidistant from all four edges)
        // is not painted at all - only the outline was stroked, not the interior filled.
        Assert.Equal(default, surface[11, 44]);
    }

    /// <summary>
    ///     Proves that render mode <c>2</c> (fill, then stroke) paints both the glyph's solid
    ///     interior fill and its stroked outline, with the stroke painted on top of (and thus
    ///     visible over) the fill at the outline's edge - matching the path-painting operators'
    ///     own fill-then-stroke paint order (<c>B</c>/<c>b</c>).
    /// </summary>
    [Fact]
    public void PdfDocument_Text_RenderMode2_FillAndStroke_PaintsBothFillAndStroke()
    {
        // Arrange: distinct fill (green) and stroke (red) colors, so the center (fill-only) and
        // edge (stroke-over-fill) pixels are unambiguously distinguishable.
        var fontBytes = BuildEmbeddedFontBytes([(65, 1)]);
        var (resourcesBody, extraObjects) = BuildSimpleTrueTypeFontResources(fontBytes);
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "BT /F1 20 Tf 2 w 2 Tr 0 1 0 rg 1 0 0 RG 5 50 Td (A) Tj ET",
            resourcesBody,
            extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: the center is filled green (proving the fill still happened under mode 2).
        Assert.Equal(new Canvas.Rgba32(0, 255, 0, 255), surface[11, 44]);

        // Assert: the left edge is stroked red, painted on top of the green fill.
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[7, 44]);
    }

    /// <summary>
    ///     Proves that a glyph stroke (<c>Tr</c> mode <c>1</c>) painted under a <c>/Pattern</c>
    ///     stroke color space uses the resolved tiling pattern's own tile colors - exercising
    ///     <c>PaintStroke</c>'s <c>/Pattern</c>-aware branch (shared, via the <c>PaintCurrentPath</c>
    ///     extraction, with ordinary path stroking) for a glyph outline for the first time.
    /// </summary>
    [Fact]
    public void PdfDocument_Text_RenderMode1_StrokePattern_PaintsPatternStroke()
    {
        // Arrange: a colored (/PaintType 1) checkerboard tiling pattern (left half of each 10x10
        // cell red, right half blue - see BuildCheckerboardTilingPatternStream), selected as the
        // stroke color space via '/Pattern CS'/'SCN'. At 1:1 device scale, device column x = 7
        // (the glyph outline's left edge - see
        // PdfDocument_Text_RenderMode1_Stroke_PaintsStrokedOutlineNotSolidFill) falls in the
        // pattern cell's right (blue) half (7 mod 10 = 7, which is >= 5).
        var fontBytes = BuildEmbeddedFontBytes([(65, 1)]);
        var (fontResourcesBody, fontExtraObjects) = BuildSimpleTrueTypeFontResources(fontBytes);
        var resourcesBody = fontResourcesBody + " /Pattern << /P1 8 0 R >>";
        var extraObjects = new List<byte[]>(fontExtraObjects) { BuildCheckerboardTilingPatternStream() };

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "BT /F1 20 Tf 2 w 1 Tr /Pattern CS /P1 SCN 5 50 Td (A) Tj ET",
            resourcesBody,
            extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: the stroked left edge takes the pattern's blue tile color - not a flat
        // StrokeColor (which defaults to opaque black).
        Assert.Equal(new Canvas.Rgba32(0, 0, 255, 255), surface[7, 44]);
    }

    /// <summary>Proves that the clipping text-rendering modes 4-7 are accepted by <c>Tr</c> on their own.</summary>
    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void PdfDocument_Text_RenderMode_ClipModes_AcceptedByTr(int mode)
    {
        var exception = Record.Exception(() => RenderContent($"BT {mode} Tr ET"));
        Assert.Null(exception);
    }

    /// <summary>Renders one 'A' (and optionally 'B') glyph page with the given content and returns the surface.</summary>
    private static Canvas.Surface RenderTextClipContent(string content)
    {
        var fontBytes = BuildEmbeddedFontBytes([(65, 1), (66, 2)]);
        var (resourcesBody, extraObjects) = BuildSimpleTrueTypeFontResources(fontBytes);
        return RenderPdfBytes(BuildSinglePagePdfWithResources(100, 100, content, resourcesBody, extraObjects));
    }

    /// <summary>Proves that mode 7 paints no glyph ink but clips a later fill to the glyph outline.</summary>
    [Fact]
    public void PdfDocument_Text_RenderMode7_ClipOnly_ClipsSubsequentFillToGlyph()
    {
        using var surface = RenderTextClipContent(
            "BT /F1 20 Tf 7 Tr 5 50 Td (A) Tj ET 1 0 0 rg 0 0 100 100 re f");

        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[11, 44]);
        Assert.Equal(default, surface[50, 50]);
        Assert.Equal(default, surface[11, 60]);
    }

    /// <summary>Proves that mode 7 itself paints nothing when no later painting occurs.</summary>
    [Fact]
    public void PdfDocument_Text_RenderMode7_ClipOnly_PaintsNoGlyphInk()
    {
        using var surface = RenderTextClipContent("BT /F1 20 Tf 7 Tr 5 50 Td (A) Tj ET");

        Assert.Equal(default, surface[11, 44]);
    }

    /// <summary>Proves that mode 4 fills the glyph and then clips a later fill to it.</summary>
    [Fact]
    public void PdfDocument_Text_RenderMode4_FillAndClip_FillsThenClips()
    {
        using var surface = RenderTextClipContent(
            "0 1 0 rg BT /F1 20 Tf 4 Tr 5 50 Td (A) Tj ET 1 0 0 rg 0 0 100 100 re f");

        // The later red fill covers the glyph; outside the glyph nothing is painted.
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[11, 44]);
        Assert.Equal(default, surface[50, 50]);
    }

    /// <summary>Proves that mode 4 paints the glyph fill itself.</summary>
    [Fact]
    public void PdfDocument_Text_RenderMode4_FillAndClip_PaintsGlyphFill()
    {
        using var surface = RenderTextClipContent("0 1 0 rg BT /F1 20 Tf 4 Tr 5 50 Td (A) Tj ET");

        Assert.Equal(new Canvas.Rgba32(0, 255, 0, 255), surface[11, 44]);
    }

    /// <summary>Proves that mode 5 strokes the outline without filling, then clips.</summary>
    [Fact]
    public void PdfDocument_Text_RenderMode5_StrokeAndClip_StrokesThenClips()
    {
        using var surface = RenderTextClipContent(
            "BT /F1 20 Tf 2 w 5 Tr 1 0 0 RG 5 50 Td (A) Tj ET");

        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[7, 44]);
        Assert.Equal(default, surface[11, 44]);

        using var clipped = RenderTextClipContent(
            "BT /F1 20 Tf 2 w 5 Tr 1 0 0 RG 5 50 Td (A) Tj ET 0 0 1 rg 0 0 100 100 re f");
        Assert.Equal(new Canvas.Rgba32(0, 0, 255, 255), clipped[11, 44]);
        Assert.Equal(default, clipped[50, 50]);
    }

    /// <summary>Proves that mode 6 fills and strokes the glyph, then clips.</summary>
    [Fact]
    public void PdfDocument_Text_RenderMode6_FillStrokeClip_PaintsBothThenClips()
    {
        using var surface = RenderTextClipContent(
            "BT /F1 20 Tf 2 w 6 Tr 0 1 0 rg 1 0 0 RG 5 50 Td (A) Tj ET 0 0 1 rg 30 0 70 100 re f");

        Assert.Equal(new Canvas.Rgba32(0, 255, 0, 255), surface[11, 44]);
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[7, 44]);

        // The later blue fill lies outside the glyph, so the clip removes it entirely.
        Assert.Equal(default, surface[50, 50]);
    }

    /// <summary>Proves that the clip is the union of every glyph shown in one BT/ET.</summary>
    [Fact]
    public void PdfDocument_Text_RenderMode7_ClipAccumulatesAcrossMultipleGlyphs()
    {
        using var surface = RenderTextClipContent(
            "BT /F1 20 Tf 7 Tr 5 50 Td (AB) Tj ET 1 0 0 rg 0 0 100 100 re f");

        // 'A' occupies x [7,15), 'B' x [19,27); the gap at x = 17 stays unpainted.
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[11, 44]);
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[23, 44]);
        Assert.Equal(default, surface[17, 44]);
    }

    /// <summary>Proves that the text clip intersects with an existing clip.</summary>
    [Fact]
    public void PdfDocument_Text_RenderMode7_ClipIntersectsWithExistingClip()
    {
        // Existing clip covers x [0,12) only, so only the left part of 'A' (x [7,15)) survives.
        using var surface = RenderTextClipContent(
            "0 0 12 100 re W n BT /F1 20 Tf 7 Tr 5 50 Td (A) Tj ET 1 0 0 rg 0 0 100 100 re f");

        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[9, 44]);
        Assert.Equal(default, surface[13, 44]);
    }

    /// <summary>Proves that the clip is not applied until <c>ET</c>.</summary>
    [Fact]
    public void PdfDocument_Text_RenderMode7_ClipNotAppliedUntilEndText()
    {
        using var surface = RenderTextClipContent(
            "BT /F1 20 Tf 7 Tr 5 50 Td (A) Tj 1 0 0 rg 0 0 100 100 re f ET");

        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[50, 50]);
    }

    /// <summary>Proves that <c>Q</c> restores the pre-text clip.</summary>
    [Fact]
    public void PdfDocument_Text_RenderMode7_ClipRestoredByRestoreState()
    {
        using var surface = RenderTextClipContent(
            "q BT /F1 20 Tf 7 Tr 5 50 Td (A) Tj ET Q 1 0 0 rg 0 0 100 100 re f");

        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[50, 50]);
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[11, 44]);
    }

    /// <summary>Proves that clip modes work with a composite (Type 0, Identity-H) font.</summary>
    [Fact]
    public void PdfDocument_Text_RenderMode7_ClipWithCompositeFont()
    {
        var fontBytes = BuildEmbeddedFontBytes([(65, 1)]);
        var (resourcesBody, extraObjects) = BuildCompositeFontResources(fontBytes);
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "BT /F1 20 Tf 7 Tr 5 50 Td <0001> Tj ET 1 0 0 rg 0 0 100 100 re f",
            resourcesBody,
            extraObjects);

        using var surface = RenderPdfBytes(bytes);

        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[11, 44]);
        Assert.Equal(default, surface[50, 50]);
    }

    /// <summary>Proves that a Type 3 glyph shown under a clipping mode adds the shape its glyph procedure fills to the clip: a later fill is painted only inside that shape, not suppressed by an empty clip and not left unclipped.</summary>
    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void PdfDocument_Text_RenderMode_ClipModes_Type3Font_ClipsSubsequentFillToGlyphShape(int mode)
    {
        // Arrange: the glyph procedure fills a square of 0.1 to 0.5 em, i.e. [7, 15) in both axes at 20 points from (5, 5)
        var (resourcesBody, extraObjects) = BuildType3FontResources(
            [("Square", "100 100 400 400 re f"u8.ToArray())],
            "65 /Square");
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            $"BT /F1 20 Tf {mode} Tr 5 5 Td (A) Tj ET 1 0 0 rg 0 0 100 100 re f",
            resourcesBody,
            extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: red inside the glyph's square, nothing elsewhere
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[11, 89]);
        Assert.Equal(default, surface[50, 50]);
        Assert.Equal(default, surface[3, 89]);
        Assert.Equal(default, surface[11, 60]);
    }

    /// <summary>Proves that a Type 3 glyph shown under a clipping mode is rendered (PdfKit interprets the glyph procedure) rather than rejected: the page renders without throwing.</summary>
    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void PdfDocument_Text_RenderMode_ClipModes_Type3Font_RendersWithoutThrowing(int mode)
    {
        var (resourcesBody, extraObjects) = BuildType3FontResources(
            [("Square", "100 100 400 400 re f"u8.ToArray())],
            "65 /Square");
        var bytes = BuildSinglePagePdfWithResources(
            100, 100, $"BT /F1 20 Tf {mode} Tr 5 5 Td (A) Tj ET", resourcesBody, extraObjects);

        using var surface = RenderPdfBytes(bytes);

        Assert.Equal(100, surface.Width);
    }

    /// <summary>
    ///     Proves that the glyph procedures a text clip runs against the separate Type 3 clip interpreter draw on the
    ///     render-wide budget: 20 clips of a glyph whose procedure has 20 operations, so that the page and the
    ///     procedures each fit a limit of one less than their total but not together,
    ///     fail the render with the documented <see cref="InvalidDataException"/>, and render with the limit at the total.
    /// </summary>
    [Fact]
    public void PdfDocument_Text_Type3ClipGlyphProcedures_CountInRenderWideOperationBudget()
    {
        // Arrange: the same page with mode 7 (the clip interpreter runs the procedure) and with mode 3 (nothing runs it)
        var procedure = System.Text.Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("100 100 400 400 re f ", 10)));
        byte[] BuildPage(int mode)
        {
            var (resourcesBody, extraObjects) = BuildType3FontResources([("Square", procedure)], "65 /Square");
            return BuildSinglePagePdfWithResources(
                100,
                100,
                string.Concat(Enumerable.Repeat($"q BT /F1 20 Tf {mode} Tr 5 5 Td (A) Tj ET Q ", 20)),
                resourcesBody,
                extraObjects);
        }

        static long Operations(byte[] pdf)
        {
            using var stream = new MemoryStream(pdf);
            using var document = PdfDocument.Open(stream);
            using var surface = document.Render(0, 100, 100, Transparent);
            return document.LastRenderStatistics.Operations;
        }

        var pageOnly = Operations(BuildPage(3));
        var total = Operations(BuildPage(7));

        // Assert: the procedures add to the render's operations, and each part alone is under the limit that the whole exceeds
        var procedures = total - pageOnly;
        Assert.True(pageOnly > 0 && procedures > 0, $"page {pageOnly}, procedures {procedures}");
        var clipped = BuildPage(7);
        var exception = Assert.Throws<InvalidDataException>(() => RenderPdfBytesWithMaxOperations(clipped, total - 1));
        Assert.Contains("OperationLimitReached", exception.Message);
        using var surface = RenderPdfBytesWithMaxOperations(clipped, total);
        Assert.Equal(100, surface.Width);
    }

    /// <summary>Proves that a BT...ET inside a Form XObject invoked mid-BT of an outer clip-mode text block does not clobber the outer text-clip accumulation.</summary>
    [Fact]
    public void PdfDocument_Text_RenderMode7_NestedFormXObjectText_DoesNotClobberOuterClip()
    {
        // Arrange: the outer block accumulates 'A' under mode 7, then invokes a Form (mid-BT)
        // whose own BT...ET clips to 'B' further right; the outer ET must still apply 'A' only.
        var fontBytes = BuildEmbeddedFontBytes([(65, 1), (66, 2)]);
        var (fontResourcesBody, fontExtraObjects) = BuildSimpleTrueTypeFontResources(fontBytes);
        var formObjectNumber = 5 + fontExtraObjects.Count;
        var resourcesBody = fontResourcesBody + $" /XObject << /Fm0 {formObjectNumber} 0 R >>";
        var extraObjects = new List<byte[]>(fontExtraObjects)
        {
            BuildStreamObjectBody(
                "/Type /XObject /Subtype /Form /BBox [0 0 100 100] /Resources << " +
                fontResourcesBody + " >>",
                "BT /F1 20 Tf 7 Tr 60 50 Td (B) Tj ET"u8.ToArray()),
        };

        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "BT /F1 20 Tf 7 Tr 5 50 Td (A) Tj /Fm0 Do ET 1 0 0 rg 0 0 100 100 re f",
            resourcesBody,
            extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: only the outer 'A' glyph survives as the clip.
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[11, 44]);
        Assert.Equal(default, surface[50, 50]);
    }

    /// <summary>Proves that a clip mode with no glyphs shown leaves the clip unchanged.</summary>

    [Fact]
    public void PdfDocument_Text_RenderMode7_NoGlyphsShown_DoesNotChangeClip()
    {
        using var surface = RenderTextClipContent("BT 7 Tr ET 1 0 0 rg 0 0 100 100 re f");

        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[50, 50]);
    }

    /// <summary>Proves that a text-rendering mode outside the PDF specification's defined [0, 7] range is tolerated: the page renders without throwing.</summary>
    [Theory]
    [InlineData(-1)]
    [InlineData(8)]
    public void PdfDocument_Text_RenderMode_OutOfDefinedRange_IsTolerated(int mode)
    {
        using var surface = RenderContent($"BT {mode} Tr ET");

        Assert.Equal(default, surface[50, 50]);
    }

    /// <summary>Proves that <c>BT</c> resets the text/line matrix to identity, but leaves the selected font (and every other text-state graphics parameter) untouched.</summary>
    [Fact]
    public void PdfDocument_Text_BeginText_ResetsTextMatrixButPreservesFontAndTextState()
    {
        // Arrange: the second BT/ET block issues no Tf of its own - it must still have a font
        // selected (from the first block) to show text without throwing, and its Tm/Tlm must
        // have reset to identity (not still be positioned at (5, 50) from the first block).
        var fontBytes = BuildEmbeddedFontBytes([(65, 1), (66, 2)]);
        var (resourcesBody, extraObjects) = BuildSimpleTrueTypeFontResources(fontBytes);
        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf 5 50 Td (A) Tj ET BT (B) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: the second block's glyph paints at text x [2, 10), y [2, 10) -> device y [90, 98).
        Assert.NotEqual(default, surface[6, 94]);
    }

    /// <summary>Proves that <c>q</c>/<c>Q</c> save/restore the font size (part of the graphics state), independently of the (never saved/restored) text/line matrix.</summary>
    [Fact]
    public void PdfDocument_Text_PushPopGraphicsState_RestoresFontSize()
    {
        // Arrange: 'q' saves FontSize=20; the nested '40 Tf' changes it to 40; 'Q' restores 20 -
        // if it did not, the glyph painted afterward would be twice as large (and shifted).
        var fontBytes = BuildEmbeddedFontBytes([(65, 1), (66, 2)]);
        var (resourcesBody, extraObjects) = BuildSimpleTrueTypeFontResources(fontBytes);
        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf 5 50 Td q /F1 40 Tf Q (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: with FontSize correctly restored to 20, the glyph paints at text y [52, 60) ->
        // device y [40, 48) - device y = 47 is inside that restored-size band, but outside the
        // much taller band an un-restored FontSize = 40 would have produced (device y [30, 46)).
        Assert.NotEqual(default, surface[11, 47]);
    }

    /// <summary>Proves that <c>Td</c> offsets the line matrix (not the text matrix as last advanced by a preceding show operator), and both are made equal.</summary>
    [Fact]
    public void PdfDocument_Text_Td_OffsetsLineMatrixNotLastTextMatrix()
    {
        // Arrange: after showing 'A', the text matrix has advanced past the line matrix's own
        // (5, 5) position - '10 0 Td' must offset the *line* matrix's (5, 5), landing 'B' at
        // Tm.x = 15, not at (5 + 'A's own advance + 10).
        var fontBytes = BuildEmbeddedFontBytes([(65, 1), (66, 2)]);
        var (resourcesBody, extraObjects) = BuildSimpleTrueTypeFontResources(fontBytes);
        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf 5 5 Td (A) Tj 10 0 Td (B) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: 'B' paints at text x [17, 25) -> device x [17, 25); a buggy "offset from the
        // last text matrix" implementation would instead land it at text x [29, 37).
        Assert.NotEqual(default, surface[20, 89]);
        Assert.Equal(default, surface[32, 89]);
    }

    /// <summary>Proves that <c>TD</c> behaves like <c>Td</c> and additionally sets the leading to <c>-ty</c>, observable via a subsequent <c>T*</c>.</summary>
    [Fact]
    public void PdfDocument_Text_TD_SetsLeadingToNegativeTy()
    {
        // Arrange
        var fontBytes = BuildEmbeddedFontBytes([(65, 1), (66, 2)]);
        var (resourcesBody, extraObjects) = BuildSimpleTrueTypeFontResources(fontBytes);
        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf 5 50 Td (A) Tj 0 -7 TD (A) Tj T* (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: line y = 50, then 43 (TD), then 36 (T* using leading = 7 set by TD) -> device
        // y centers approximately 44, 51, 58 respectively.
        Assert.NotEqual(default, surface[11, 44]);
        Assert.NotEqual(default, surface[11, 51]);
        Assert.NotEqual(default, surface[11, 58]);
    }

    /// <summary>Proves that <c>Tm</c> replaces (rather than composes with) the text/line matrix.</summary>
    [Fact]
    public void PdfDocument_Text_Tm_ReplacesTextAndLineMatrix()
    {
        // Arrange
        var fontBytes = BuildEmbeddedFontBytes([(65, 1), (66, 2)]);
        var (resourcesBody, extraObjects) = BuildSimpleTrueTypeFontResources(fontBytes);
        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf 5 50 Td (A) Tj 1 0 0 1 30 30 Tm (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: 'Tm' replaces (5, 50) outright with (30, 30) - text x/y [32, 40) -> device y
        // [60, 68) - not composed with the prior (5, 50) (which would instead land at (35, 80)).
        Assert.NotEqual(default, surface[36, 64]);
        Assert.Equal(default, surface[41, 14]);
    }

    /// <summary>Proves that <c>T*</c> moves to the next line using the current leading (set via <c>TL</c>).</summary>
    [Fact]
    public void PdfDocument_Text_TStar_UsesCurrentLeading()
    {
        // Arrange
        var fontBytes = BuildEmbeddedFontBytes([(65, 1), (66, 2)]);
        var (resourcesBody, extraObjects) = BuildSimpleTrueTypeFontResources(fontBytes);
        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf 7 TL 5 50 Td (A) Tj T* (A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: line y = 50, then 43 (T* using leading = 7) -> device y centers 44 and 51.
        Assert.NotEqual(default, surface[11, 44]);
        Assert.NotEqual(default, surface[11, 51]);
    }

    /// <summary>Proves that <c>Tc</c> (character spacing) is added to every glyph's advance.</summary>
    [Fact]
    public void PdfDocument_Text_Tc_AddsToGlyphAdvance()
    {
        // Arrange: 'A's own advance is 0.6 * 20 = 12; with Tc = 3, 'B' starts at Tm.x = 5 + 15 = 20.
        var fontBytes = BuildEmbeddedFontBytes([(65, 1), (66, 2)]);
        var (resourcesBody, extraObjects) = BuildSimpleTrueTypeFontResources(fontBytes);
        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf 5 50 Td 3 Tc (AB) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: 'B' paints at text x [22, 30); without Tc it would paint at [19, 27) instead.
        Assert.NotEqual(default, surface[29, 44]);
        Assert.Equal(default, surface[20, 44]);
    }

    /// <summary>Proves that <c>Tw</c> (word spacing) applies only to single-byte character code 32 (space), not to any other code.</summary>
    [Fact]
    public void PdfDocument_Text_Tw_AppliesOnlyToCode32()
    {
        // Arrange: "A A" is codes 65, 32, 65. 'A's own advance is 12; the space (code 32, no
        // glyph, zero declared/font advance) gets an extra 5 units from Tw. The final 'A'
        // starts at Tm.x = 5 + 12 + 5 = 22, painting at text x [24, 32).
        var fontBytes = BuildEmbeddedFontBytes([(65, 1), (66, 2)]);
        var (resourcesBody, extraObjects) = BuildSimpleTrueTypeFontResources(fontBytes);
        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf 5 50 Td 5 Tw (A A) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: without Tw applied to the space, the final 'A' would instead paint at [19, 27).
        Assert.NotEqual(default, surface[30, 44]);
        Assert.Equal(default, surface[20, 44]);
    }

    /// <summary>Proves that <c>Tz</c> (horizontal scaling) scales both glyph shape and advance along the x-axis only.</summary>
    [Fact]
    public void PdfDocument_Text_Tz_ScalesHorizontalShapeAndAdvance()
    {
        // Arrange: Th = 0.5 halves the glyph's horizontal extent (font-space x scale factor
        // becomes 0.01 * 20 * 0.5 = 0.01, so the 100-500 unit square spans text x [1, 5) instead
        // of the unscaled [2, 10)) and halves 'A's own advance (0.6 * 20 * 0.5 = 6).
        var fontBytes = BuildEmbeddedFontBytes([(65, 1), (66, 2)]);
        var (resourcesBody, extraObjects) = BuildSimpleTrueTypeFontResources(fontBytes);
        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf 50 Tz 5 50 Td (AB) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: 'A' paints narrowly at text x [6, 10); the unscaled width would instead extend
        // well past text x 11, but the correctly-narrowed shape leaves the gap before 'B' empty.
        // 'B' starts at Tm.x = 5 + 6 = 11, painting at text x [12, 16).
        Assert.NotEqual(default, surface[8, 44]);
        Assert.Equal(default, surface[11, 44]);
        Assert.NotEqual(default, surface[14, 44]);
    }

    /// <summary>Proves that <c>TJ</c>'s numeric array elements pre-adjust the text position, in thousandths of text-space units.</summary>
    [Fact]
    public void PdfDocument_Text_TJ_AppliesPositionAdjustments()
    {
        // Arrange: after showing 'A' (advance 12), a "-250" adjustment adds
        // -(-250 / 1000) * 20 = 5 further units before 'B' - landing 'B' at Tm.x = 5 + 12 + 5 = 22.
        var fontBytes = BuildEmbeddedFontBytes([(65, 1), (66, 2)]);
        var (resourcesBody, extraObjects) = BuildSimpleTrueTypeFontResources(fontBytes);
        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf 5 50 Td [(A) -250 (B)] TJ ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: 'B' paints at text x [24, 32); without the adjustment it would paint at [19, 27).
        Assert.NotEqual(default, surface[28, 44]);
        Assert.Equal(default, surface[20, 44]);
    }

    /// <summary>Proves that a <c>TJ</c> array entry that is neither a string nor a number is tolerated: the page renders without throwing.</summary>
    [Fact]
    public void PdfDocument_Text_TJ_ArrayEntryNotStringOrNumber_IsTolerated()
    {
        using var surface = RenderContent("BT [true] TJ ET");

        Assert.Equal(default, surface[50, 50]);
    }

    /// <summary>Proves that the <c>'</c> operator moves to the next line (using the current leading) and then shows its string operand.</summary>
    [Fact]
    public void PdfDocument_Text_QuoteOperator_MovesToNextLineThenShows()
    {
        // Arrange
        var fontBytes = BuildEmbeddedFontBytes([(65, 1), (66, 2)]);
        var (resourcesBody, extraObjects) = BuildSimpleTrueTypeFontResources(fontBytes);
        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf 5 50 Td (A) Tj 7 TL (B) ' ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: 'A' at device y 44; ' moves to the next line (leading 7, from the line
        // matrix's own (5, 50), not the text matrix advanced by 'A') and shows 'B' at text x
        // [7, 15) again, device y 51 - a buggy "advance from the text matrix" would instead
        // shift 'B' rightward, out of this x window.
        Assert.NotEqual(default, surface[11, 44]);
        Assert.NotEqual(default, surface[11, 51]);
    }

    /// <summary>Proves that the <c>"</c> operator sets word/character spacing, then behaves like <c>'</c>.</summary>
    [Fact]
    public void PdfDocument_Text_DoubleQuoteOperator_SetsSpacingThenMovesAndShows()
    {
        // Arrange: '4 2 (A) "' sets Tw=4/Tc=2 then shows 'A' (advance 12 + 2 = 14); the
        // following 'Tj' for 'B' starts at Tm.x = 5 + 14 = 19, painting at text x [21, 29).
        var fontBytes = BuildEmbeddedFontBytes([(65, 1), (66, 2)]);
        var (resourcesBody, extraObjects) = BuildSimpleTrueTypeFontResources(fontBytes);
        var bytes = BuildSinglePagePdfWithResources(
            100, 100, "BT /F1 20 Tf 5 50 Td 4 2 (A) \" (B) Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: without Tc applied, 'B' would instead paint at text x [19, 27) only.
        Assert.NotEqual(default, surface[28, 44]);
    }

    /// <summary>Proves that every text operator's malformed operand count/type is tolerated (PdfKit ignores the operator and reports an issue): the page renders without throwing.</summary>
    [Theory]
    [InlineData("BT 1 2 ET")]
    [InlineData("1 2 Tc")]
    [InlineData("1 2 Tw")]
    [InlineData("1 2 Tz")]
    [InlineData("1 2 TL")]
    [InlineData("1 2 Ts")]
    [InlineData("/F1 Tf")]
    [InlineData("24 /F1 Tf")]
    [InlineData("Tr")]
    [InlineData("1 2 Tr")]
    [InlineData("1 Td")]
    [InlineData("1 2 3 Td")]
    [InlineData("1 TD")]
    [InlineData("1 2 3 4 5 Tm")]
    [InlineData("1 T*")]
    [InlineData("(A) (B) Tj")]
    [InlineData("1 Tj")]
    [InlineData("1 '")]
    [InlineData("1 2 \"")]
    [InlineData("1 2 (A) 3 \"")]
    [InlineData("(A) TJ")]
    public void PdfDocument_Text_MalformedOperandCount_IsTolerated(string content)
    {
        AssertToleratedAndBlank(content);
    }

    /// <summary>Proves that showing a hex string with an odd byte count against a <c>/Type0</c> (2-byte-per-code) composite font is tolerated: the page renders without throwing.</summary>
    [Fact]
    public void PdfDocument_ShowText_Type0_OddByteLengthString_IsTolerated()
    {
        // Arrange: a single-byte hex string cannot be split into whole 2-byte composite codes.
        var fontBytes = BuildEmbeddedFontBytes([], glyphCount: 3);
        var (resourcesBody, extraObjects) = BuildCompositeFontResources(fontBytes);

        var bytes = BuildSinglePagePdfWithResources(100, 100, "BT /F1 20 Tf <01> Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert
        Assert.Equal(100, surface.Width);
    }

    /// <summary>Proves that <c>Tj</c> against a <c>/Type0</c> composite font decodes 2 bytes per code and paints each resolved glyph at its correctly advanced position.</summary>
    [Fact]
    public void PdfDocument_ShowText_Type0_TwoByteCodes_ShowsEachGlyphAtCorrectPosition()
    {
        // Arrange: CID 1's declared width is 1000 (a full em) -> advance = 1.0 * 20 = 20; CID 2's
        // declared width is 600 -> advance = 0.6 * 20 = 12 (unused here, but present to mirror the
        // simple-font "ExplicitEntry" width test's exact numeric pattern).
        var fontBytes = BuildEmbeddedFontBytes([], glyphCount: 3);
        var (resourcesBody, extraObjects) = BuildCompositeFontResources(
            fontBytes, cidFontExtra: "/W [1 [1000] 2 3 600]");

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, $"BT /F1 20 Tf 5 5 Td {BuildIdentityHHexString(1, 2)} Tj ET", resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: CID 1 paints at text x [7, 15); CID 2 starts at Tm.x = 5 + 20 = 25, painting at
        // text x [27, 35) - clearly past the "no explicit width applied yet" gap boundary.
        Assert.NotEqual(default, surface[11, 89]);
        Assert.Equal(default, surface[16, 89]);
        Assert.NotEqual(default, surface[31, 89]);
    }

    /// <summary>
    ///     Proves that <c>Tw</c> (word spacing) is <b>not</b> applied to a composite
    ///     <c>/Type0</c>/<c>/Identity-H</c> font's 2-byte code <c>32</c> - per PDF specification
    ///     section 9.3.3, word spacing only applies to the single-byte code <c>32</c> of a simple
    ///     font, never to any code decoded from a composite font (even one numerically equal to
    ///     <c>32</c>). Regression test for a bug where the word-spacing check compared the
    ///     decoded code to <c>32</c> without also checking the font's code-byte-width.
    /// </summary>
    [Fact]
    public void PdfDocument_ShowText_Type0_WordSpacingCode32_IsNotAppliedToCompositeFont()
    {
        // Arrange: CID 32 declares width 1000 (a full em -> 20 device units at font size 20); a
        // large 1000 Tw would grossly displace the following CID 1 glyph if incorrectly applied.
        var fontBytes = BuildEmbeddedFontBytes([], glyphCount: 33);
        var (resourcesBody, extraObjects) = BuildCompositeFontResources(
            fontBytes, cidFontExtra: "/W [32 [1000] 1 [1000]]");

        var bytes = BuildSinglePagePdfWithResources(
            100, 100, $"BT /F1 20 Tf 1000 Tw 5 5 Td {BuildIdentityHHexString(32, 1)} Tj ET",
            resourcesBody, extraObjects);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: CID 1 (the second glyph) begins immediately after CID 32's own 20-unit advance
        // (Tm.x = 5 + 20 = 25), not displaced by any extra Tw - it paints starting at text x
        // ~[27, 35), well short of where an incorrectly-applied 1000 Tw would push it off-canvas.
        Assert.NotEqual(default, surface[31, 89]);
    }

    #endregion

    #region Patterns

    /// <summary>Proves that an axial (<c>/ShadingType 2</c>) shading pattern driven by a <c>/FunctionType 2</c> function fills with a visibly varying gradient (near-black at the start coordinate, near-white at the end coordinate).</summary>
    [Fact]
    public void PdfDocument_Patterns_ShadingPattern_AxialFunctionType2_FillsVisiblyVaryingGradient()
    {
        // Arrange: axis from (0,0) to (100,0), black -> white. Object numbering (via
        // BuildSinglePagePdfWithResources's extraObjectBodies, starting at 5): 5 = patternDict,
        // 6 = shadingDict, 7 = functionStream.
        var patternDict = "<< /PatternType 2 /Shading 6 0 R >>"u8.ToArray();
        var shadingDict = "<< /ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 100 0] /Function 7 0 R >>"u8.ToArray();
        var functionStream = BuildStreamObjectBody(
            "/FunctionType 2 /Domain [0 1] /C0 [0 0 0] /C1 [1 1 1] /N 1", []);
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/Pattern cs /P1 scn 0 0 100 100 re f",
            "/Pattern << /P1 5 0 R >>",
            [patternDict, shadingDict, functionStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: at least 2 distinct colors across the fill, plus specific endpoint colors.
        var distinctColors = new HashSet<Canvas.Rgba32>();
        for (var x = 0; x < 100; x += 10)
        {
            distinctColors.Add(surface[x, 50]);
        }

        Assert.True(distinctColors.Count >= 2);
        Assert.True(surface[2, 50].R < 50);
        Assert.True(surface[97, 50].R > 200);
    }

    /// <summary>Proves that a radial (<c>/ShadingType 3</c>) shading pattern driven by a <c>/FunctionType 2</c> function fills with a visibly varying gradient (center color differs from edge color).</summary>
    [Fact]
    public void PdfDocument_Patterns_ShadingPattern_RadialFunctionType2_FillsVisiblyVaryingGradient()
    {
        // Arrange: two concentric circles centered at (50,50), inner radius 0, outer radius 50,
        // black -> white.
        var patternDict = "<< /PatternType 2 /Shading 6 0 R >>"u8.ToArray();
        var shadingDict = "<< /ShadingType 3 /ColorSpace /DeviceRGB /Coords [50 50 0 50 50 50] /Function 7 0 R >>"u8.ToArray();
        var functionStream = BuildStreamObjectBody(
            "/FunctionType 2 /Domain [0 1] /C0 [0 0 0] /C1 [1 1 1] /N 1", []);
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/Pattern cs /P1 scn 0 0 100 100 re f",
            "/Pattern << /P1 5 0 R >>",
            [patternDict, shadingDict, functionStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: the center is darker than near the outer edge.
        Assert.True(surface[50, 50].R < surface[95, 50].R);
    }

    /// <summary>
    ///     Proves that <see cref="PdfDocument"/> reads the shading dictionary's own <c>/Domain</c>
    ///     entry (PDF 32000-1 §8.7.4.5.3) when present, instead of always assuming the default
    ///     <c>[0, 1]</c> - a non-default <c>/Domain</c> must shift which portion of the axial
    ///     gradient's own color ramp is sampled at a given position along <c>/Coords</c>.
    /// </summary>
    [Fact]
    public void PdfDocument_Patterns_ShadingPattern_NonDefaultDomain_RespectsDomainBoundsWhenSampling()
    {
        // Arrange: axis from (0,0) to (100,0), /Domain [0.2 0.8], linear black -> white function.
        // With the correct (non-default) /Domain, t=0.2 (near x=2) must map to domain value 0.2
        // (not 0.0) and t=0.8 (near x=97) must map to domain value 0.8 (not 1.0) - i.e. the
        // sampled color at both ends is noticeably less extreme than it would be under the
        // (buggy) always-[0,1] behavior.
        var patternDict = "<< /PatternType 2 /Shading 6 0 R >>"u8.ToArray();
        var shadingDict = "<< /ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 100 0] /Domain [0.2 0.8] /Function 7 0 R >>"u8.ToArray();
        var functionStream = BuildStreamObjectBody(
            "/FunctionType 2 /Domain [0 1] /C0 [0 0 0] /C1 [1 1 1] /N 1", []);
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/Pattern cs /P1 scn 0 0 100 100 re f",
            "/Pattern << /P1 5 0 R >>",
            [patternDict, shadingDict, functionStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: near x=2 (t~0.02 along /Coords), the correct sampled domain value is
        // ~0.2 + 0.02*(0.8-0.2) ~= 0.212 -> R ~= 54; under the old always-[0,1] bug it would be
        // near-black (R close to 0). Near x=97 (t~0.97), correct domain value is
        // ~0.2 + 0.97*0.6 ~= 0.782 -> R ~= 199; under the old bug it would be near-white (R close
        // to 255). Generous ranges absorb anti-aliasing/rounding while still distinguishing
        // correct-domain sampling from the old hardcoded-[0,1] behavior.
        Assert.InRange(surface[2, 50].R, 40, 70);
        Assert.InRange(surface[97, 50].R, 185, 215);
    }

    /// <summary>Proves that a shading pattern with an unsupported <c>/ShadingType</c> (<c>0</c>, <c>1</c> or <c>8</c>) paints nothing and notes the unsupported feature <c>pdf-shading-type-{n}</c>, rather than failing the page.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(8)]
    public void PdfDocument_Patterns_ShadingPattern_UnsupportedShadingType_SkipsFillAndNotesUnsupportedFeature(int shadingType)
    {
        // Arrange: 5 = patternDict, 6 = shadingDict.
        var patternDict = "<< /PatternType 2 /Shading 6 0 R >>"u8.ToArray();
        var shadingDict = System.Text.Encoding.ASCII.GetBytes($"<< /ShadingType {shadingType} >>");
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/Pattern cs /P1 scn 0 0 100 100 re f",
            "/Pattern << /P1 5 0 R >>",
            [patternDict, shadingDict]);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal($"pdf-shading-type-{shadingType}", outcome.FirstCode);
        Assert.Equal(ImageSources.ImageDiagnosticSeverity.Unsupported, outcome.FirstSeverity);
    }

    /// <summary>Proves that a shading pattern whose <c>/Function</c> is an unknown <c>/FunctionType</c> (5) paints nothing and notes the unsupported feature <c>pdf-functiontype-5</c> (regression guard: still reported even when reached through a shading pattern), rather than failing the page.</summary>
    [Fact]
    public void PdfDocument_Patterns_ShadingPattern_UnsupportedFunctionType_SkipsFillAndNotesUnsupportedFeature()
    {
        // Arrange: 5 = patternDict, 6 = shadingDict, 7 = functionStream.
        var patternDict = "<< /PatternType 2 /Shading 6 0 R >>"u8.ToArray();
        var shadingDict = "<< /ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 100 0] /Function 7 0 R >>"u8.ToArray();
        var functionStream = BuildStreamObjectBody("/FunctionType 5", "{ }"u8.ToArray());
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/Pattern cs /P1 scn 0 0 100 100 re f",
            "/Pattern << /P1 5 0 R >>",
            [patternDict, shadingDict, functionStream]);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-functiontype-5", outcome.FirstCode);
        Assert.Equal(ImageSources.ImageDiagnosticSeverity.Unsupported, outcome.FirstSeverity);
    }

    /// <summary>Proves that a shading pattern's <c>/Function</c> array-of-1-output-functions form (3 separate <c>/FunctionType 2</c> functions, one per RGB component) builds a working gradient.</summary>
    [Fact]
    public void PdfDocument_Patterns_ShadingPattern_FunctionArrayForm_ThreeOneOutputFunctions_BuildsRgbGradient()
    {
        // Arrange: red ramps 0->1, green stays 0, blue stays 0 - a pure red gradient. Object
        // numbering: 5 = patternDict, 6 = shadingDict, 7/8/9 = fnR/fnG/fnB.
        var patternDict = "<< /PatternType 2 /Shading 6 0 R >>"u8.ToArray();
        var shadingDict = "<< /ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 100 0] /Function [7 0 R 8 0 R 9 0 R] >>"u8.ToArray();
        var fnR = BuildStreamObjectBody("/FunctionType 2 /Domain [0 1] /C0 [0] /C1 [1] /N 1", []);
        var fnG = BuildStreamObjectBody("/FunctionType 2 /Domain [0 1] /C0 [0] /C1 [0] /N 1", []);
        var fnB = BuildStreamObjectBody("/FunctionType 2 /Domain [0 1] /C0 [0] /C1 [0] /N 1", []);
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/Pattern cs /P1 scn 0 0 100 100 re f",
            "/Pattern << /P1 5 0 R >>",
            [patternDict, shadingDict, fnR, fnG, fnB]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert
        Assert.True(surface[2, 50].R < 50);
        Assert.Equal(0, surface[2, 50].G);
        Assert.Equal(0, surface[2, 50].B);
        Assert.True(surface[97, 50].R > 200);
    }

    /// <summary>
    ///     Renders a full-page fill with a shading pattern whose dictionary entries are
    ///     <paramref name="shadingEntries"/> (object 6) and whose function objects (numbered from 7)
    ///     are <paramref name="functionObjects"/>.
    /// </summary>
    private static Canvas.Surface RenderShadingPatternFill(
        string shadingEntries,
        byte[][] functionObjects,
        int width = 100,
        int height = 100) =>
        RenderPdfBytes(BuildShadingPatternFillPdf(shadingEntries, functionObjects, width, height), width, height);

    /// <summary>
    ///     Builds the PDF <see cref="RenderShadingPatternFill"/> renders (a shading pattern with the given shading
    ///     dictionary entries filling the whole page), so a test can render it with
    ///     <see cref="PdfRenderOutcome.Render"/> and see the notes of a pattern that could not be read.
    /// </summary>
    private static byte[] BuildShadingPatternFillPdf(
        string shadingEntries,
        byte[][] functionObjects,
        int width = 100,
        int height = 100)
    {
        var patternDict = "<< /PatternType 2 /Shading 6 0 R >>"u8.ToArray();
        var shadingDict = System.Text.Encoding.ASCII.GetBytes($"<< {shadingEntries} >>");
        var objects = new List<byte[]> { patternDict, shadingDict };
        objects.AddRange(functionObjects);
        return BuildSinglePagePdfWithResources(
            width,
            height,
            $"/Pattern cs /P1 scn 0 0 {width} {height} re f",
            "/Pattern << /P1 5 0 R >>",
            [.. objects]);
    }

    /// <summary>A black (0) to white (1) linear <c>/FunctionType 2</c> function stream object body.</summary>
    private static byte[] BuildBlackToWhiteFunction() =>
        BuildStreamObjectBody("/FunctionType 2 /Domain [0 1] /C0 [0 0 0] /C1 [1 1 1] /N 1", []);

    /// <summary>Proves that without <c>/Extend</c> an axial shading paints nothing beyond its start and end coordinates.</summary>
    [Fact]
    public void PdfDocument_Patterns_ShadingPattern_AxialNoExtend_LeavesOutsideUnpainted()
    {
        // Arrange/Act: axis from x=30 to x=70 on a 100-wide fill, no /Extend.
        using var surface = RenderShadingPatternFill(
            "/ShadingType 2 /ColorSpace /DeviceRGB /Coords [30 0 70 0] /Function 7 0 R",
            [BuildBlackToWhiteFunction()]);

        // Assert: outside [30,70] is untouched (transparent); inside is painted.
        Assert.Equal(0, surface[10, 50].A);
        Assert.Equal(0, surface[90, 50].A);
        Assert.Equal(255, surface[50, 50].A);
        Assert.Equal(255, surface[32, 50].A);
        Assert.Equal(255, surface[68, 50].A);
    }

    /// <summary>Proves that <c>/Extend [true true]</c> holds the end colors beyond both ends of an axial shading.</summary>
    [Fact]
    public void PdfDocument_Patterns_ShadingPattern_AxialExtendBoth_HoldsEndColors()
    {
        using var surface = RenderShadingPatternFill(
            "/ShadingType 2 /ColorSpace /DeviceRGB /Coords [30 0 70 0] /Extend [true true] /Function 7 0 R",
            [BuildBlackToWhiteFunction()]);

        Assert.Equal(255, surface[5, 50].A);
        Assert.True(surface[5, 50].R < 5);
        Assert.Equal(255, surface[95, 50].A);
        Assert.True(surface[95, 50].R > 250);
        Assert.InRange(surface[50, 50].R, 100, 155);
    }

    /// <summary>Proves that <c>/Extend</c> is honored independently per end for an axial shading.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void PdfDocument_Patterns_ShadingPattern_AxialExtendOneEnd_ExtendsOnlyThatEnd(bool extendStart, bool extendEnd)
    {
        using var surface = RenderShadingPatternFill(
            $"/ShadingType 2 /ColorSpace /DeviceRGB /Coords [30 0 70 0] /Extend [{(extendStart ? "true" : "false")} {(extendEnd ? "true" : "false")}] /Function 7 0 R",
            [BuildBlackToWhiteFunction()]);

        Assert.Equal(extendStart ? 255 : 0, surface[10, 50].A);
        Assert.Equal(extendEnd ? 255 : 0, surface[90, 50].A);
    }

    /// <summary>Proves that <c>/Extend</c> is also honored by the <c>sh</c> operator.</summary>
    [Fact]
    public void PdfDocument_ShadingOperator_Axial_ExtendHonored()
    {
        var shadingDict = "<< /ShadingType 2 /ColorSpace /DeviceRGB /Coords [30 0 70 0] /Extend [true false] /Function 6 0 R >>"u8.ToArray();
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/Sh1 sh",
            "/Shading << /Sh1 5 0 R >>",
            [shadingDict, BuildBlackToWhiteFunction()]);

        using var surface = RenderPdfBytes(bytes);

        Assert.Equal(255, surface[10, 50].A);
        Assert.Equal(0, surface[90, 50].A);
    }

    /// <summary>Proves that a radial shading honors <c>/Extend</c> at the outer end and leaves the outside unpainted without it.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PdfDocument_Patterns_ShadingPattern_RadialExtendEnd_PaintsOutsideOuterCircleOnlyWhenExtended(bool extend)
    {
        using var surface = RenderShadingPatternFill(
            $"/ShadingType 3 /ColorSpace /DeviceRGB /Coords [50 50 10 50 50 20] /Extend [false {(extend ? "true" : "false")}] /Function 7 0 R",
            [BuildBlackToWhiteFunction()]);

        // Corner (2,2) is far outside the r=20 end circle; (50,50) is inside the r=10 start circle.
        Assert.Equal(extend ? 255 : 0, surface[2, 2].A);
        if (extend)
        {
            Assert.True(surface[2, 2].R > 250);
        }

        Assert.Equal(0, surface[50, 50].A);
    }

    /// <summary>Proves that a radial shading with <c>/Extend [true false]</c> and a growing radius fills the inner circle down to the cone vertex, with the start color.</summary>
    [Fact]
    public void PdfDocument_Patterns_ShadingPattern_RadialExtendStart_FillsInsideStartCircle()
    {
        using var surface = RenderShadingPatternFill(
            "/ShadingType 3 /ColorSpace /DeviceRGB /Coords [50 50 10 50 50 20] /Extend [true false] /Function 7 0 R",
            [BuildBlackToWhiteFunction()]);

        Assert.Equal(255, surface[50, 50].A);
        Assert.True(surface[50, 50].R < 5);
        Assert.Equal(0, surface[2, 2].A);
    }

    /// <summary>Proves that a shading pattern with a malformed <c>/Extend</c> (not two booleans) paints nothing and is noted as a malformed pattern, rather than failing the page.</summary>
    [Fact]
    public void PdfDocument_Patterns_ShadingPattern_MalformedExtend_SkipsFillAndNotesMalformedPattern()
    {
        var functions = new[] { BuildBlackToWhiteFunction() };
        foreach (var extend in new[] { "[true]", "[1 0]" })
        {
            using var outcome = PdfRenderOutcome.Render(BuildShadingPatternFillPdf(
                $"/ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 100 0] /Extend {extend} /Function 7 0 R",
                functions));
            Assert.True(outcome.IsBlank);
            Assert.Equal("pdf-pattern-malformed", outcome.FirstCode);
        }
    }

    /// <summary>
    ///     Proves that a long gradient is sampled with more than 32 stops: a hard step in a
    ///     stitching function is resolved to within a few device pixels instead of being smeared
    ///     over the width of a 32-stop segment (~32 px on a 1000 px gradient).
    /// </summary>
    [Fact]
    public void PdfDocument_Patterns_ShadingPattern_LongGradient_UsesAdaptiveSampleCount()
    {
        var low = BuildStreamObjectBody("/FunctionType 2 /Domain [0 1] /C0 [0] /C1 [0] /N 1", []);
        var high = BuildStreamObjectBody("/FunctionType 2 /Domain [0 1] /C0 [1] /C1 [1] /N 1", []);
        var stitch = BuildStreamObjectBody(
            "/FunctionType 3 /Domain [0 1] /Functions [8 0 R 9 0 R] /Bounds [0.5] /Encode [0 1 0 1]", []);

        using var surface = RenderShadingPatternFill(
            "/ShadingType 2 /ColorSpace /DeviceGray /Coords [0 0 1000 0] /Function 7 0 R",
            [stitch, low, high],
            1000,
            20);

        // With 32 stops, x=490 would blend ~20% toward white; with 256 stops it is still black.
        Assert.Equal(0, surface[490, 10].R);
        Assert.Equal(255, surface[510, 10].R);
    }

    /// <summary>Proves that a shading pattern's own <c>/Matrix</c> positions the gradient: translating it by 50 moves the start of the (unextended) axial gradient from the page's left edge to x = 50.</summary>
    [Fact]
    public void PdfDocument_Patterns_ShadingPattern_PatternMatrix_ShiftsTheGradient()
    {
        // Arrange: axis (0,0)-(100,0) black -> white, pattern /Matrix translating by (50, 0), no extension
        var function = BuildStreamObjectBody("/FunctionType 2 /Domain [0 1] /C0 [0 0 0] /C1 [1 1 1] /N 1", []);
        var patternDict = "<< /PatternType 2 /Matrix [1 0 0 1 50 0] /Shading 6 0 R >>"u8.ToArray();
        var shadingDict = "<< /ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 100 0] /Function 7 0 R >>"u8.ToArray();
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/Pattern cs /P1 scn 0 0 100 100 re f",
            "/Pattern << /P1 5 0 R >>",
            [patternDict, shadingDict, function]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: left of the shifted start nothing is painted; just after it the gradient is dark; it brightens to the right
        Assert.Equal(0, surface[25, 50].A);
        Assert.True(surface[55, 50].R < 60);
        Assert.True(surface[95, 50].R > surface[55, 50].R + 50);
    }

    /// <summary>
    ///     Renders an axial shading pattern fill whose <c>/Function</c> is object 7 (followed by any further function
    ///     objects) and asserts the fill was skipped: nothing is painted and the first note has the given severity.
    /// </summary>
    private static void AssertShadingSkippedForFunction(ImageSources.ImageDiagnosticSeverity severity, params byte[][] functionObjects)
    {
        var bytes = BuildShadingPatternFillPdf(
            "/ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 100 0] /Function 7 0 R",
            functionObjects);

        using var outcome = PdfRenderOutcome.Render(bytes);

        Assert.True(outcome.IsBlank);
        Assert.Equal(severity, outcome.FirstSeverity);
    }

    /// <summary>Proves that a shading whose sampled function has a fractional <c>/Size</c> is skipped and noted as malformed, rather than reading the wrong samples.</summary>
    [Fact]
    public void PdfDocument_Patterns_ShadingPattern_FunctionFractionalSize_SkipsFillAndNotesMalformedData() =>
        AssertShadingSkippedForFunction(
            ImageSources.ImageDiagnosticSeverity.Warning,
            BuildStreamObjectBody(
                "/FunctionType 0 /Domain [0 1] /Range [0 1 0 1 0 1] /Size [1.5] /BitsPerSample 8",
                [0, 0, 0, 255, 255, 255]));

    /// <summary>Proves that a shading whose sampled function has a fractional <c>/BitsPerSample</c> is skipped and noted as malformed.</summary>
    [Fact]
    public void PdfDocument_Patterns_ShadingPattern_FunctionFractionalBitsPerSample_SkipsFillAndNotesMalformedData() =>
        AssertShadingSkippedForFunction(
            ImageSources.ImageDiagnosticSeverity.Warning,
            BuildStreamObjectBody(
                "/FunctionType 0 /Domain [0 1] /Range [0 1 0 1 0 1] /Size [2] /BitsPerSample 8.5",
                [0, 0, 0, 255, 255, 255]));

    /// <summary>Proves that a shading whose stitching function has bounds outside its domain is skipped and noted as malformed.</summary>
    [Fact]
    public void PdfDocument_Patterns_ShadingPattern_StitchingBoundsOutsideDomain_SkipsFillAndNotesMalformedData() =>
        AssertShadingSkippedForFunction(
            ImageSources.ImageDiagnosticSeverity.Warning,
            BuildStreamObjectBody(
                "/FunctionType 3 /Domain [0 1] /Functions [8 0 R 9 0 R] /Bounds [2] /Encode [0 1 0 1]",
                []),
            BuildStreamObjectBody("/FunctionType 2 /Domain [0 1] /C0 [0 0 0] /C1 [1 1 1] /N 1", []),
            BuildStreamObjectBody("/FunctionType 2 /Domain [0 1] /C0 [1 1 1] /C1 [0 0 0] /N 1", []));

    /// <summary>Proves that a shading whose stitching function joins sub-functions with different output counts is skipped and noted as malformed.</summary>
    [Fact]
    public void PdfDocument_Patterns_ShadingPattern_StitchingMismatchedOutputCounts_SkipsFillAndNotesMalformedData() =>
        AssertShadingSkippedForFunction(
            ImageSources.ImageDiagnosticSeverity.Warning,
            BuildStreamObjectBody(
                "/FunctionType 3 /Domain [0 1] /Functions [8 0 R 9 0 R] /Bounds [0.5] /Encode [0 1 0 1]",
                []),
            BuildStreamObjectBody("/FunctionType 2 /Domain [0 1] /C0 [0 0 0] /C1 [1 1 1] /N 1", []),
            BuildStreamObjectBody("/FunctionType 2 /Domain [0 1] /C0 [0] /C1 [1] /N 1", []));

    /// <summary>Proves that a shading whose stitching function refers to itself is skipped and noted as malformed, rather than recursing until the stack is exhausted.</summary>
    [Fact]
    public void PdfDocument_Patterns_ShadingPattern_SelfReferencingStitching_SkipsFillAndNotesMalformedData() =>
        AssertShadingSkippedForFunction(
            ImageSources.ImageDiagnosticSeverity.Warning,
            BuildStreamObjectBody(
                "/FunctionType 3 /Domain [0 1] /Functions [7 0 R] /Bounds [] /Encode [0 1]",
                []));

    /// <summary>Proves that a shading whose PostScript function is not a stream is skipped and noted as malformed.</summary>
    [Fact]
    public void PdfDocument_Patterns_ShadingPattern_PostScriptFunctionNotAStream_SkipsFillAndNotesMalformedData() =>
        AssertShadingSkippedForFunction(
            ImageSources.ImageDiagnosticSeverity.Warning,
            "<< /FunctionType 4 /Domain [0 1] /Range [0 1 0 1 0 1] >>"u8.ToArray());

    /// <summary>Proves that a shading whose PostScript function program is malformed (here, one that underflows its stack) is skipped and noted as malformed.</summary>
    [Fact]
    public void PdfDocument_Patterns_ShadingPattern_PostScriptMalformedProgram_SkipsFillAndNotesMalformedData() =>
        AssertShadingSkippedForFunction(
            ImageSources.ImageDiagnosticSeverity.Warning,
            BuildStreamObjectBody("/FunctionType 4 /Domain [0 1] /Range [0 1 0 1 0 1]", "{ add add }"u8.ToArray()));

    /// <summary>Proves that a shading whose PostScript function yields a non-finite result is skipped and noted as malformed.</summary>
    [Fact]
    public void PdfDocument_Patterns_ShadingPattern_PostScriptNonFiniteResult_SkipsFillAndNotesMalformedData() =>
        AssertShadingSkippedForFunction(
            ImageSources.ImageDiagnosticSeverity.Warning,
            BuildStreamObjectBody(
                "/FunctionType 4 /Domain [0 1] /Range [0 1 0 1 0 1]",
                System.Text.Encoding.ASCII.GetBytes(
                    "{ pop 1000000000.0" + string.Concat(Enumerable.Repeat(" dup mul", 12)) + " dup dup }")));

    /// <summary>Proves that a shading whose PostScript function program is far longer than the supported limit is skipped and noted.</summary>
    [Fact]
    public void PdfDocument_Patterns_ShadingPattern_PostScriptProgramBeyondLimits_SkipsFillAndNotesMalformedData() =>
        AssertShadingSkippedForFunction(
            ImageSources.ImageDiagnosticSeverity.Warning,
            BuildStreamObjectBody(
                "/FunctionType 4 /Domain [0 1] /Range [0 1 0 1 0 1]",
                System.Text.Encoding.ASCII.GetBytes("{ pop 0 0 0" + string.Concat(Enumerable.Repeat(" 1 pop", 6000)) + " }")));

    /// <summary>Proves that a shading whose sampled function has more than one input is skipped and noted, rather than evaluated as if it had one.</summary>
    [Fact]
    public void PdfDocument_Patterns_ShadingPattern_MultiInputSampledFunction_SkipsFillAndNotes() =>
        AssertShadingSkippedForFunction(
            ImageSources.ImageDiagnosticSeverity.Unsupported,
            BuildStreamObjectBody(
                "/FunctionType 0 /Domain [0 1 0 1] /Range [0 1 0 1 0 1] /Size [2 2] /BitsPerSample 8",
                new byte[12]));

    /// <summary>Proves that a shading pattern fill whose shading <c>/ColorSpace</c> is unsupported paints nothing and notes the unsupported color-space feature, rather than failing the page.</summary>
    [Fact]
    public void PdfDocument_Patterns_ShadingPattern_UnsupportedColorSpace_SkipsFillAndNotesUnsupportedFeature()
    {
        // Arrange
        var function = BuildStreamObjectBody("/FunctionType 2 /Domain [0 1] /C0 [0 0 0] /C1 [1 1 1] /N 1", []);
        var bytes = BuildShadingPatternFillPdf(
            "/ShadingType 2 /ColorSpace [/Bogus /Spot] /Coords [0 0 100 0] /Function 7 0 R",
            [function]);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-colorspace-Bogus", outcome.FirstCode);
        Assert.Equal(ImageSources.ImageDiagnosticSeverity.Unsupported, outcome.FirstSeverity);
    }

    /// <summary>
    ///     Proves that each <c>/Function</c>-array sub-function clamps its input to its own
    ///     <c>/Domain</c> (here narrower than the shading's own <c>/Domain</c>) and that the
    ///     shading's <c>/Domain</c> maps linearly onto the shading parameter.
    /// </summary>
    [Fact]
    public void PdfDocument_Patterns_ShadingPattern_FunctionArraySubFunctionDomain_ClampsInputToOwnDomain()
    {
        // Red sub-function: domain [0 0.5], so inputs above 0.5 are clamped to 0.5 (R <= 0.5).
        var fnR = BuildStreamObjectBody("/FunctionType 2 /Domain [0 0.5] /C0 [0] /C1 [1] /N 1", []);
        var fnG = BuildStreamObjectBody("/FunctionType 2 /Domain [0 1] /C0 [0] /C1 [0] /N 1", []);
        var fnB = BuildStreamObjectBody("/FunctionType 2 /Domain [0 1] /C0 [0] /C1 [0] /N 1", []);

        using var surface = RenderShadingPatternFill(
            "/ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 100 0] /Function [7 0 R 8 0 R 9 0 R]",
            [fnR, fnG, fnB]);

        Assert.InRange(surface[25, 50].R, 55, 72);   // input ~0.25
        Assert.InRange(surface[97, 50].R, 120, 135); // clamped at 0.5 -> ~127
    }

    /// <summary>Proves that a shading <c>/Domain</c> wider than the default maps onto a function-array whose sub-functions share that wider domain.</summary>
    [Fact]
    public void PdfDocument_Patterns_ShadingPattern_FunctionArrayWithWideDomain_ShadingDomainMapsToFunctionInput()
    {
        var fnR = BuildStreamObjectBody("/FunctionType 2 /Domain [0 2] /C0 [0] /C1 [1] /N 1", []);
        var fnG = BuildStreamObjectBody("/FunctionType 2 /Domain [0 2] /C0 [0] /C1 [0] /N 1", []);
        var fnB = BuildStreamObjectBody("/FunctionType 2 /Domain [0 2] /C0 [0] /C1 [0] /N 1", []);

        using var surface = RenderShadingPatternFill(
            "/ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 100 0] /Domain [0 2] /Function [7 0 R 8 0 R 9 0 R]",
            [fnR, fnG, fnB]);

        // x=50 -> t=0.5 -> input 1.0 -> R = 1.0 (255); x=25 -> input 0.5 -> R ~ 128.
        Assert.InRange(surface[25, 50].R, 118, 138);
        Assert.True(surface[50, 50].R > 245);
    }

    /// <summary>Builds a simple colored (<c>/PaintType 1</c>) tiling pattern stream: a 10x10 cell whose left half is red and whose right half is blue.</summary>
    private static byte[] BuildCheckerboardTilingPatternStream(string extraEntries = "")
    {
        const string cellContent = "1 0 0 rg 0 0 5 10 re f 0 0 1 rg 5 0 5 10 re f";
        return BuildStreamObjectBody(
            $"/PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 10 10] /XStep 10 /YStep 10 {extraEntries}",
            System.Text.Encoding.ASCII.GetBytes(cellContent));
    }

    /// <summary>Proves that a colored (<c>/PaintType 1</c>) tiling pattern fill paints a repeating tile, with both tile colors appearing at multiple correctly offset sample points.</summary>
    [Fact]
    public void PdfDocument_Patterns_TilingPattern_ColoredPaintType1_FillsRepeatingTile()
    {
        // Arrange: 10x10 pattern-space cell, left half red / right half blue, tiled across a
        // 100x100 fill - at 1:1 scale, device pixel columns repeat identically to pattern-space
        // columns (device y is flipped, but the tile content is uniform along y).
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/Pattern cs /P1 scn 0 0 100 100 re f",
            "/Pattern << /P1 5 0 R >>",
            [BuildCheckerboardTilingPatternStream()]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: both colors appear, at multiple repeated tile offsets (every 10 device pixels).
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[2, 50]);
        Assert.Equal(new Canvas.Rgba32(0, 0, 255, 255), surface[7, 50]);
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[12, 50]);
        Assert.Equal(new Canvas.Rgba32(0, 0, 255, 255), surface[17, 50]);
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[92, 50]);
        Assert.Equal(new Canvas.Rgba32(0, 0, 255, 255), surface[97, 50]);
    }

    /// <summary>Proves that an uncolored (<c>/PaintType 2</c>) tiling pattern applies the <c>scn</c>-supplied tint to painted pixels while preserving alpha, leaving unpainted (transparent) cell regions untouched.</summary>
    [Fact]
    public void PdfDocument_Patterns_TilingPattern_UncoloredPaintType2_AppliesSuppliedTintPreservingAlpha()
    {
        // Arrange: a /PaintType 2 cell that paints only a small centered 4x4 square (leaving the
        // rest of the 10x10 cell transparent); 'scn' supplies a green tint via a /CS0 named
        // color space resolving to [/Pattern /DeviceRGB] (an inline array is not itself a legal
        // 'cs' operand - PDF content streams only allow a Name operand there, resolved against
        // /Resources/ColorSpace). Object numbering: 5 = patternStream.
        var cellContent = "0 0 0 rg 3 3 4 4 re f";
        var patternStream = BuildStreamObjectBody(
            "/PatternType 1 /PaintType 2 /TilingType 1 /BBox [0 0 10 10] /XStep 10 /YStep 10",
            System.Text.Encoding.ASCII.GetBytes(cellContent));
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/CS0 cs 0 1 0 /P1 scn 0 0 10 10 re f",
            "/ColorSpace << /CS0 [/Pattern /DeviceRGB] >> /Pattern << /P1 5 0 R >>",
            [patternStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: the painted 4x4 square (pattern-space x in [3,7), y in [3,7), device y flipped
        // to [93,97)) takes the green tint; the untouched corner of the cell stays transparent.
        Assert.Equal(new Canvas.Rgba32(0, 255, 0, 255), surface[5, 95]);
        Assert.Equal(default, surface[1, 99]);
    }

    /// <summary>Proves that a pathological <c>/XStep</c>/<c>/YStep</c> combined with an extreme CTM scale (that would otherwise allocate a tile surface exceeding <c>MaxTileSurfaceDimension</c>) paints nothing and notes the unsupported feature <c>pdf-pattern-tile-too-large</c>, rather than failing the page.</summary>
    [Fact]
    public void PdfDocument_Patterns_TilingPattern_OversizedTileDimensions_SkipsFillAndNotesUnsupportedFeature()
    {
        // Arrange: a tiny 0.01x0.01 pattern-space cell, but the pattern's own /Matrix scales it
        // up 1,000,000x - the resulting tile would need a 10,000x10,000 device-pixel surface,
        // far exceeding MaxTileSurfaceDimension (2048).
        var patternStream = BuildStreamObjectBody(
            "/PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 0.01 0.01] /XStep 0.01 /YStep 0.01 " +
            "/Matrix [1000000 0 0 1000000 0 0]",
            "1 0 0 rg 0 0 0.01 0.01 re f"u8.ToArray());
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/Pattern cs /P1 scn 0 0 100 100 re f",
            "/Pattern << /P1 5 0 R >>",
            [patternStream]);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-pattern-tile-too-large", outcome.FirstCode);
        Assert.Equal(ImageSources.ImageDiagnosticSeverity.Unsupported, outcome.FirstSeverity);
    }

    /// <summary>
    ///     Proves that the operation limit bounds the whole render rather than each interpreter run: many pattern
    ///     fills whose cells each stay far under the limit (as does the page) together exceed it, and the render
    ///     fails with the documented <see cref="InvalidDataException"/>.
    /// </summary>
    [Fact]
    public void PdfDocument_Patterns_ManyTilingCells_CombinedOperationsExceedLimit_ThrowsInvalidDataException()
    {
        // Arrange: 30 pattern fills - 4 operations each in the page run (about 120), 3 in each cell run (90 more)
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            string.Concat(Enumerable.Repeat("/Pattern cs /P1 scn 0 0 100 100 re f ", 30)),
            "/Pattern << /P1 5 0 R >>",
            [BuildCheckerboardTilingPatternStream()]);

        // Act and assert: neither the page run nor any cell run reaches the limit of 150, their sum does
        var exception = Assert.Throws<InvalidDataException>(() => RenderPdfBytesWithMaxOperations(bytes, 150));
        Assert.Contains("OperationLimitReached", exception.Message);
        using var surface = RenderPdfBytesWithMaxOperations(bytes, 100_000);
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[2, 50]);
    }

    /// <summary>Renders page 0 of an in-memory PDF with the per-render operation limit lowered to <paramref name="maxOperations"/>.</summary>
    private static Canvas.Surface RenderPdfBytesWithMaxOperations(byte[] bytes, long maxOperations) =>
        RenderPdfBytesWithLimits(bytes, limits => limits with { MaxOperations = maxOperations });

    /// <summary>Renders page 0 of an in-memory PDF with the per-render limits adjusted by <paramref name="adjust"/>.</summary>
    private static Canvas.Surface RenderPdfBytesWithLimits(
        byte[] bytes,
        Func<DemaConsulting.PdfKit.PdfInterpreterOptions, DemaConsulting.PdfKit.PdfInterpreterOptions> adjust)
    {
        using var stream = new MemoryStream(bytes);
        using var document = PdfDocument.Open(stream);
        document.RenderLimits = adjust(document.RenderLimits);
        return document.Render(0, 100, 100, Transparent);
    }

    /// <summary>Builds a page that fills with a tiling pattern <paramref name="fills"/> times (the page content is about 37 bytes and 18 value units per fill, the cell about 46 bytes and 26 value units).</summary>
    private static byte[] BuildManyTilingFillsPdf(int fills) =>
        BuildSinglePagePdfWithResources(
            100,
            100,
            string.Concat(Enumerable.Repeat("/Pattern cs /P1 scn 0 0 100 100 re f ", fills)),
            "/Pattern << /P1 5 0 R >>",
            [BuildCheckerboardTilingPatternStream()]);

    /// <summary>
    ///     Proves that the decoded-content limit bounds the whole render rather than each interpreter run: many
    ///     pattern cells that each decode far less than the limit (as does the page) together exceed it, and the render
    ///     fails with the documented <see cref="InvalidDataException"/>.
    /// </summary>
    [Fact]
    public void PdfDocument_Patterns_ManyTilingCells_CombinedContentBytesExceedLimit_ThrowsInvalidDataException()
    {
        // Arrange: 30 fills - the page content is about 1,100 bytes, and each of the 30 cell runs decodes about 46 more
        var bytes = BuildManyTilingFillsPdf(30);

        // Act and assert: neither the page nor any cell reaches the limit of 2,000 bytes, their sum (about 2,500) does
        var exception = Assert.Throws<InvalidDataException>(
            () => RenderPdfBytesWithLimits(bytes, limits => limits with { MaxContentBytes = 2_000 }));
        Assert.Contains("MaxContentBytes", exception.Message);
        using var surface = RenderPdfBytesWithLimits(bytes, limits => limits with { MaxContentBytes = 100_000 });
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[2, 50]);
    }

    /// <summary>
    ///     Proves that the statistics of a render are the totals over the page run and every tiling cell run (the
    ///     shared PdfKit budget), so they exceed what the page alone consumes: each cell adds its own content and
    ///     operations to the render's totals instead of starting them again.
    /// </summary>
    [Fact]
    public void PdfDocument_Patterns_ManyTilingCells_StatisticsCountPageAndEveryCell()
    {
        // Arrange: the page content is about 1,100 bytes and 540 value units, each of the 30 cells 46 bytes and 26 units
        var bytes = BuildManyTilingFillsPdf(30);
        using var stream = new MemoryStream(bytes);
        using var document = PdfDocument.Open(stream);

        // Act
        using var surface = document.Render(0, 100, 100, Transparent);
        var statistics = document.LastRenderStatistics;

        // Assert: more than the page alone, which the limits of the tests around this one (2,000 bytes, 1,000 units) allow
        Assert.True(statistics.ContentBytes > 2_000, $"ContentBytes was {statistics.ContentBytes}");
        Assert.True(statistics.ContentValues > 1_000, $"ContentValues was {statistics.ContentValues}");
        Assert.True(statistics.Operations > 150, $"Operations was {statistics.Operations}");
    }

    /// <summary>
    ///     Proves that the parsed-content limit bounds the whole render rather than each interpreter run: many
    ///     pattern cells that each parse far less than the limit (as does the page) together exceed it.
    /// </summary>
    [Fact]
    public void PdfDocument_Patterns_ManyTilingCells_CombinedContentValuesExceedLimit_ThrowsInvalidDataException()
    {
        // Arrange: 30 fills - the page content is about 540 value units, and each of the 30 cell runs parses 26 more
        var bytes = BuildManyTilingFillsPdf(30);

        // Act and assert: neither the page nor any cell reaches the limit of 1,000 units, their sum (about 1,320) does
        var exception = Assert.Throws<InvalidDataException>(
            () => RenderPdfBytesWithLimits(bytes, limits => limits with { MaxContentValues = 1_000 }));
        Assert.Contains("MaxContentValues", exception.Message);
        using var surface = RenderPdfBytesWithLimits(bytes, limits => limits with { MaxContentValues = 100_000 });
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[2, 50]);
    }

    /// <summary>
    ///     Proves that the font limit bounds the whole render rather than each interpreter run: many pattern cells
    ///     that each load one small font together exceed it, while one such cell is far under it.
    /// </summary>
    [Fact]
    public void PdfDocument_Patterns_ManyTilingCellsWithFonts_CombinedFontBytesExceedLimit_ThrowsInvalidDataException()
    {
        // Arrange: 20 distinct fonts, each with a 200-byte /ToUnicode CMap, each shown by a cell of its own pattern
        var many = BuildTilingCellsWithFontsPdf(20);
        var one = BuildTilingCellsWithFontsPdf(1);

        // Act and assert: every cell loads 200 bytes of font streams, far under the limit of 1,500; the 20 together do not
        using (var surface = RenderPdfBytesWithLimits(one, limits => limits with { MaxFontBytes = 1_500 }))
        {
            Assert.True(HasInk(surface));
        }

        var exception = Assert.Throws<InvalidDataException>(
            () => RenderPdfBytesWithLimits(many, limits => limits with { MaxFontBytes = 1_500 }));
        Assert.Contains("MaxFontBytes", exception.Message);
        using var all = RenderPdfBytesWithLimits(many, limits => limits with { MaxFontBytes = 100_000 });
        Assert.True(HasInk(all));
    }

    /// <summary>
    ///     Proves that the font limit is charged to every render, not once per document: two pages that each show a
    ///     font of their own are rendered with the limit exactly at what one font costs (each render succeeds alone, and
    ///     rendering a page again costs the same again), and a page rendered again after it was rendered before still
    ///     fails when its font is over the limit, because the font cache lives only as long as one render.
    /// </summary>
    [Fact]
    public void PdfDocument_Fonts_MultiPageFontBytes_AreChargedToEveryRender()
    {
        // Arrange: page 0 shows font 7 and page 1 font 8, each with a 1,000-byte /ToUnicode CMap
        using var stream = new MemoryStream(BuildTwoPagesWithOwnFontsPdf());
        using var document = PdfDocument.Open(stream);
        using (var unrestricted = document.Render(0, 100, 100, Transparent))
        {
            Assert.True(HasInk(unrestricted));
        }

        var oneFont = document.LastRenderStatistics.FontBytes;
        Assert.InRange(oneFont, 1_000, 1_500);

        // Act and assert: with the limit at the cost of one font every render succeeds, whatever was rendered before
        document.RenderLimits = document.RenderLimits with { MaxFontBytes = oneFont };
        foreach (var page in new[] { 0, 1, 0, 1 })
        {
            using var surface = document.Render(page, 100, 100, Transparent);
            Assert.True(HasInk(surface));
            Assert.Equal(oneFont, document.LastRenderStatistics.FontBytes);
        }

        // A page rendered before still fails under a limit its font does not fit (a cache kept across renders would charge nothing)
        document.RenderLimits = document.RenderLimits with { MaxFontBytes = oneFont - 1 };
        Assert.Throws<InvalidDataException>(() => document.Render(0, 100, 100, Transparent));
    }

    /// <summary>Builds a two-page PDF whose pages each show one glyph in a font of their own (objects: fonts 7 and 8, their 1,000-byte <c>/ToUnicode</c> CMaps 9 and 10).</summary>
    private static byte[] BuildTwoPagesWithOwnFontsPdf()
    {
        var content = System.Text.Encoding.ASCII.GetBytes("0 g BT /F1 80 Tf 10 10 Td (I) Tj ET");
        var cmap = System.Text.Encoding.ASCII.GetBytes(new string(' ', 1_000));
        var bodies = new List<byte[]>
        {
            "<< /Type /Catalog /Pages 2 0 R >>"u8.ToArray(),
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 100 100] >>"u8.ToArray(),
            "<< /Type /Page /Parent 2 0 R /Contents 5 0 R /Resources << /Font << /F1 7 0 R >> >> >>"u8.ToArray(),
            "<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << /Font << /F1 8 0 R >> >> >>"u8.ToArray(),
            BuildStreamObjectBody(string.Empty, content),
            BuildStreamObjectBody(string.Empty, content),
            "<< /Type /Font /Subtype /TrueType /BaseFont /Helvetica /FirstChar 73 /LastChar 73 /Widths [278] /ToUnicode 9 0 R >>"u8.ToArray(),
            "<< /Type /Font /Subtype /TrueType /BaseFont /Helvetica /FirstChar 73 /LastChar 73 /Widths [278] /ToUnicode 10 0 R >>"u8.ToArray(),
            BuildStreamObjectBody(string.Empty, cmap),
            BuildStreamObjectBody(string.Empty, cmap),
        };

        var buffer = new List<byte>("%PDF-1.7\n"u8.ToArray());
        var offsets = new List<int>();
        for (var i = 0; i < bodies.Count; i++)
        {
            offsets.Add(buffer.Count);
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{i + 1} 0 obj\n"));
            buffer.AddRange(bodies[i]);
            buffer.AddRange("\nendobj\n"u8.ToArray());
        }

        var xref = buffer.Count;
        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"xref\n0 {bodies.Count + 1}\n0000000000 65535 f \n"));
        foreach (var offset in offsets)
        {
            buffer.AddRange(System.Text.Encoding.ASCII.GetBytes($"{offset:D10} 00000 n \n"));
        }

        buffer.AddRange(System.Text.Encoding.ASCII.GetBytes(
            $"trailer\n<< /Size {bodies.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n"));
        return [.. buffer];
    }

    /// <summary>
    ///     Builds a page that fills with <paramref name="count"/> tiling patterns, each of whose cells shows one glyph
    ///     in a font of its own that has a 200-byte <c>/ToUnicode</c> CMap stream (objects: font 5+3i, CMap 6+3i,
    ///     pattern 7+3i).
    /// </summary>
    private static byte[] BuildTilingCellsWithFontsPdf(int count)
    {
        var bodies = new List<byte[]>();
        var patterns = new System.Text.StringBuilder();
        var content = new System.Text.StringBuilder();
        for (var i = 0; i < count; i++)
        {
            var font = 5 + (3 * i);
            bodies.Add(System.Text.Encoding.ASCII.GetBytes(
                $"<< /Type /Font /Subtype /TrueType /BaseFont /Helvetica /FirstChar 73 /LastChar 73 /Widths [278] /ToUnicode {font + 1} 0 R >>"));
            bodies.Add(BuildStreamObjectBody(string.Empty, System.Text.Encoding.ASCII.GetBytes(new string(' ', 200))));
            bodies.Add(BuildStreamObjectBody(
                $"/PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 100 100] /XStep 100 /YStep 100 /Resources << /Font << /F1 {font} 0 R >> >>",
                "0 g BT /F1 80 Tf 10 10 Td (I) Tj ET"u8.ToArray()));
            patterns.Append($"/P{i} {font + 2} 0 R ");
            content.Append($"/Pattern cs /P{i} scn 0 0 100 100 re f ");
        }

        return BuildSinglePagePdfWithResources(100, 100, content.ToString(), $"/Pattern << {patterns} >>", bodies);
    }

    /// <summary>Proves that a tiling pattern with a malformed (zero) <c>/XStep</c> paints nothing and is noted as a malformed pattern, rather than being treated merely as unsupported or failing the page.</summary>
    [Fact]
    public void PdfDocument_Patterns_TilingPattern_ZeroXStep_SkipsFillAndNotesMalformedPattern()
    {
        // Arrange
        var patternStream = BuildStreamObjectBody(
            "/PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 10 10] /XStep 0 /YStep 10",
            "1 0 0 rg 0 0 10 10 re f"u8.ToArray());
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/Pattern cs /P1 scn 0 0 100 100 re f",
            "/Pattern << /P1 5 0 R >>",
            [patternStream]);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-pattern-malformed", outcome.FirstCode);
        Assert.Equal(ImageSources.ImageDiagnosticSeverity.Warning, outcome.FirstSeverity);
    }

    /// <summary>Proves that a tiling pattern with a <c>/PaintType</c> other than 1 or 2 paints nothing and is noted as a malformed pattern, rather than failing the page.</summary>
    [Fact]
    public void PdfDocument_Patterns_TilingPattern_InvalidPaintType_SkipsFillAndNotesMalformedPattern()
    {
        // Arrange
        var patternStream = BuildStreamObjectBody(
            "/PatternType 1 /PaintType 3 /TilingType 1 /BBox [0 0 10 10] /XStep 10 /YStep 10",
            "1 0 0 rg 0 0 10 10 re f"u8.ToArray());
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/Pattern cs /P1 scn 0 0 100 100 re f",
            "/Pattern << /P1 5 0 R >>",
            [patternStream]);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-pattern-malformed", outcome.FirstCode);
        Assert.Equal(ImageSources.ImageDiagnosticSeverity.Warning, outcome.FirstSeverity);
    }

    /// <summary>
    ///     Proves that when a tiling pattern cell's own content stream execution fails partway
    ///     through (here, graphics states nested beyond the interpreter's limit inside the cell
    ///     content), the exception still propagates cleanly (the already-allocated tile surface
    ///     is disposed along that path inside <c>RenderTilingPatternCell</c>, rather than leaked).
    /// </summary>
    /// <remarks>
    ///     <c>DemaConsulting.CanvasNet.Canvas.Surface</c> currently holds only managed memory (no finalizer, no
    ///     unmanaged handle) - it is forward-compatible <see cref="IDisposable"/> scaffolding per
    ///     its own doc comments, so there is presently no CLR-observable native/unmanaged
    ///     resource for a dedicated leak-detection test to assert against; the GC would reclaim
    ///     an undisposed instance regardless. This test instead confirms there is no regression
    ///     in the exception-propagation behavior itself (no secondary exception, no hang, no
    ///     corrupted shared state) when the fix's new <c>try</c>/<c>catch</c>/<c>Dispose</c> path
    ///     is exercised.
    /// </remarks>
    [Fact]
    public void PdfDocument_Patterns_TilingPattern_CellExecutionThrows_PropagatesCleanly()
    {
        // Arrange: pattern /P1's own content stream nests graphics states beyond the limit, which
        // fails partway through RenderTilingPatternCell's nested ExecuteTilingCell call.
        var patternStream = BuildStreamObjectBody(
            "/PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 10 10] /XStep 10 /YStep 10",
            System.Text.Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("q ", 300))));
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/Pattern cs /P1 scn 0 0 100 100 re f",
            "/Pattern << /P1 5 0 R >>",
            [patternStream]);

        // Act & Assert: propagates cleanly as InvalidDataException, with no secondary/different
        // exception obscuring it (which an unhandled Dispose-path failure could otherwise cause).
        Assert.Throws<InvalidDataException>(() => RenderPdfBytes(bytes));
    }

    /// <summary>
    ///     Proves that a tiling pattern whose own content stream cannot be decoded (PdfKit tolerates it and reports
    ///     unreadable content) is still reported: the fill paints nothing, as before, and the render notes carry the
    ///     <c>pdf-pattern-malformed</c> warning with PdfKit's code.
    /// </summary>
    [Fact]
    public void PdfDocument_Patterns_TilingPattern_UndecodableContentStream_SkipsFillAndNotesMalformedPattern()
    {
        // Arrange: the cell's content declares ASCII85Decode but holds a character that is not ASCII85
        var patternStream = BuildStreamObjectBody(
            "/PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 10 10] /XStep 10 /YStep 10 /Filter /ASCII85Decode",
            "{{{~>"u8.ToArray());
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/Pattern cs /P1 scn 0 0 100 100 re f",
            "/Pattern << /P1 5 0 R >>",
            [patternStream]);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert: nothing is painted and the note names the pattern and the PdfKit code of the stream
        Assert.True(outcome.IsBlank);
        Assert.Equal("pdf-pattern-malformed", outcome.FirstCode);
        Assert.Equal(ImageSources.ImageDiagnosticSeverity.Warning, outcome.FirstSeverity);
        Assert.Contains("[content.unreadable]", outcome.Notes[0].Message, StringComparison.Ordinal);
    }

    /// <summary>Proves that a tiling pattern whose own content stream cannot be decoded but whose resources are fine still lets the rest of the page paint.</summary>
    [Fact]
    public void PdfDocument_Patterns_TilingPattern_UndecodableContentStream_DoesNotStopTheRestOfThePage()
    {
        // Arrange: a good red rectangle after the failing pattern fill
        var patternStream = BuildStreamObjectBody(
            "/PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 10 10] /XStep 10 /YStep 10 /Filter /ASCII85Decode",
            "{{{~>"u8.ToArray());
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/Pattern cs /P1 scn 0 0 50 100 re f 1 0 0 rg 50 0 50 100 re f",
            "/Pattern << /P1 5 0 R >>",
            [patternStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert
        Assert.Equal(default, surface[25, 50]);
        Assert.Equal(new Canvas.Rgba32(255, 0, 0, 255), surface[75, 50]);
    }

    /// <summary>Proves that a tiling pattern whose own content stream selects/paints with another tiling pattern, nested deeply enough, still triggers the existing <c>MaxFormNestingDepth</c> guard (shared, not a new counter) - confirming the guard fires through this new call path, without any dedicated correctness test of deep nested rendering itself (out of scope).</summary>
    [Fact]
    public void PdfDocument_Patterns_TilingPattern_NestingDepthExceeded_ThrowsInvalidDataException()
    {
        // Arrange: pattern /P1's own content stream fills using itself (/P1) again, recursing
        // indefinitely until the shared Form/tiling-pattern nesting-depth guard fires.
        var patternStream = BuildStreamObjectBody(
            "/PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 10 10] /XStep 10 /YStep 10 " +
            "/Resources << /Pattern << /P1 5 0 R >> >>",
            "/Pattern cs /P1 scn 0 0 10 10 re f"u8.ToArray());
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/Pattern cs /P1 scn 0 0 100 100 re f",
            "/Pattern << /P1 5 0 R >>",
            [patternStream]);

        // Act & Assert
        Assert.Throws<InvalidDataException>(() => RenderPdfBytes(bytes));
    }

    #endregion

    #region Shading Operator (sh)

    /// <summary>
    ///     Proves that <c>sh</c> paints an axial (<c>/ShadingType 2</c>) shading's gradient
    ///     directly onto the surface, with no preceding path/fill operator and no <c>/Pattern</c>
    ///     color-space selection at all - the mechanism PDF 32000-1 &#xA7;8.7.4.2 documents as
    ///     distinct from the <c>scn</c>/<c>SCN</c> + <c>/Pattern</c> + <c>/PatternType 2</c> path.
    /// </summary>
    [Fact]
    public void PdfDocument_ShadingOperator_Axial_NoPrecedingPath_PaintsGradientAcrossFullPage()
    {
        // Arrange: content stream is just '/Sh1 sh' - no 'm'/'l'/'re'/'f'/'scn' at all. Object
        // numbering: 5 = shadingDict, 6 = functionStream.
        var shadingDict = "<< /ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 100 0] /Function 6 0 R >>"u8.ToArray();
        var functionStream = BuildStreamObjectBody(
            "/FunctionType 2 /Domain [0 1] /C0 [0 0 0] /C1 [1 1 1] /N 1", []);
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/Sh1 sh",
            "/Shading << /Sh1 5 0 R >>",
            [shadingDict, functionStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: near-black at the start of the axis, near-white at the end.
        Assert.True(surface[2, 50].R < 50);
        Assert.True(surface[97, 50].R > 200);
    }

    /// <summary>
    ///     Proves that <c>sh</c> paints a radial (<c>/ShadingType 3</c>) shading's gradient
    ///     directly onto the surface (center color differs from edge color), mirroring
    ///     <see cref="PdfDocument_Patterns_ShadingPattern_RadialFunctionType2_FillsVisiblyVaryingGradient"/>'s
    ///     own assertion style.
    /// </summary>
    [Fact]
    public void PdfDocument_ShadingOperator_Radial_NoPrecedingPath_PaintsGradientAcrossFullPage()
    {
        // Arrange: two concentric circles centered at (50,50), inner radius 0, outer radius 50,
        // black -> white.
        var shadingDict = "<< /ShadingType 3 /ColorSpace /DeviceRGB /Coords [50 50 0 50 50 50] /Function 6 0 R >>"u8.ToArray();
        var functionStream = BuildStreamObjectBody(
            "/FunctionType 2 /Domain [0 1] /C0 [0 0 0] /C1 [1 1 1] /N 1", []);
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/Sh1 sh",
            "/Shading << /Sh1 5 0 R >>",
            [shadingDict, functionStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: the center is darker than near the outer edge.
        Assert.True(surface[50, 50].R < surface[95, 50].R);
    }

    /// <summary>
    ///     Proves that <c>sh</c> composes with a preceding <c>W</c>/<c>W* n</c> clip exactly like
    ///     an ordinary fill already does (PDF 32000-1 &#xA7;8.7.4.2: "within the bounds of the
    ///     current clipping path"), reusing the existing clip-mask mechanism with zero new
    ///     clip-related source code: the gradient (spanning the full page's own coordinate range)
    ///     only appears within the clipped region.
    /// </summary>
    [Fact]
    public void PdfDocument_ShadingOperator_WithPrecedingClip_RestrictsGradientToClipRegion()
    {
        // Arrange: clip to pdf (10,10)-(60,60) -> device x [10, 60], device y [40, 90] (y
        // flipped), then 'sh' an axial gradient spanning the full page's x range.
        var shadingDict = "<< /ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 100 0] /Function 6 0 R >>"u8.ToArray();
        var functionStream = BuildStreamObjectBody(
            "/FunctionType 2 /Domain [0 1] /C0 [0 0 0] /C1 [1 1 1] /N 1", []);
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "10 10 50 50 re W n /Sh1 sh",
            "/Shading << /Sh1 5 0 R >>",
            [shadingDict, functionStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: a pixel inside the clip rectangle shows gradient-varied (non-background) color.
        Assert.NotEqual(default, surface[30, 70]);

        // Assert: a pixel outside the clip rectangle remains the Transparent background
        // sentinel, even though the gradient's own /Coords span the full page.
        Assert.Equal(default, surface[80, 80]);
    }

    /// <summary>
    ///     Proves that <c>sh</c>, issued with no active clip at all, falls back to bounding the
    ///     painted region to the shading's own <c>/BBox</c> (PDF 32000-1 &#xA7;8.7.4.3) rather
    ///     than ever painting unboundedly across the whole page/surface.
    /// </summary>
    [Fact]
    public void PdfDocument_ShadingOperator_BBoxNarrowerThanPage_RestrictsGradientToBBox()
    {
        // Arrange: no clip at all; the shading declares /BBox [20 20 80 80], narrower than the
        // full 100x100 page -> device x [20, 80], device y [20, 80] (y flipped).
        var shadingDict =
            "<< /ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 100 0] /BBox [20 20 80 80] /Function 6 0 R >>"u8
                .ToArray();
        var functionStream = BuildStreamObjectBody(
            "/FunctionType 2 /Domain [0 1] /C0 [0 0 0] /C1 [1 1 1] /N 1", []);
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/Sh1 sh",
            "/Shading << /Sh1 5 0 R >>",
            [shadingDict, functionStream]);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert: a pixel outside the /BBox remains background (never painted unboundedly).
        Assert.Equal(default, surface[5, 5]);

        // Assert: a pixel inside the /BBox shows gradient-varied (non-background) color.
        Assert.NotEqual(default, surface[50, 50]);
    }

    /// <summary>
    ///     Proves that <c>sh</c> naming a shading dictionary with an unsupported
    ///     <c>/ShadingType</c> paints nothing and notes the unsupported feature
    ///     <c>pdf-shading-type-{n}</c> - the same code the <c>scn</c>/<c>SCN</c> + <c>/Pattern</c> path
    ///     notes (not a second implementation) - while the page is still rendered.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(8)]
    public void PdfDocument_ShadingOperator_UnsupportedShadingType_SkipsShadingAndNotesUnsupportedFeature(int shadingType)
    {
        // Arrange: 5 = shadingDict.
        var shadingDict = System.Text.Encoding.ASCII.GetBytes($"<< /ShadingType {shadingType} >>");
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/Sh1 sh",
            "/Shading << /Sh1 5 0 R >>",
            [shadingDict]);

        // Act
        using var outcome = PdfRenderOutcome.Render(bytes);

        // Assert
        Assert.True(outcome.IsBlank);
        Assert.Equal($"pdf-shading-type-{shadingType}", outcome.FirstCode);
        Assert.Equal(ImageSources.ImageDiagnosticSeverity.Unsupported, outcome.FirstSeverity);
    }

    /// <summary>
    ///     Proves that <c>sh</c> naming a shading not declared in the current page's
    ///     <c>/Resources/Shading</c> dictionary is tolerated (PdfKit reports a missing resource):
    ///     the page renders without throwing and paints nothing.
    /// </summary>
    [Fact]
    public void PdfDocument_ShadingOperator_UndeclaredShadingName_IsTolerated()
    {
        // Arrange: no /Resources/Shading dictionary at all declares /Sh1.
        var bytes = BuildSinglePagePdfWithResources(
            100,
            100,
            "/Sh1 sh",
            "",
            []);

        // Act
        using var surface = RenderPdfBytes(bytes);

        // Assert
        Assert.Equal(default, surface[50, 50]);
    }

    #endregion

    #region Functions

    /// <summary>
    ///     Resolves a single-input <c>/FunctionType 0</c> sampled function whose stream is a
    ///     new indirect object (number 5, matching <see cref="BuildSinglePagePdfWithResources"/>'s
    ///     own extra-object numbering) referenced by <paramref name="dictionaryEntries"/>'s own
    ///     dictionary - mirroring the <c>ResolveToUnicodeMap</c> tests' own "build a minimal
    ///     document, open it, resolve a reference into it" convention.
    /// </summary>
    private static PdfDocument.SampledFunction ResolveTestFunction(string dictionaryEntries, byte[] sampleBytes)
    {
        var functionStream = BuildStreamObjectBody(dictionaryEntries, sampleBytes);
        var bytes = BuildSinglePagePdfWithResources(100, 100, "BT ET", string.Empty, [functionStream]);
        using var stream = new MemoryStream(bytes);
        using var document = PdfDocument.Open(stream);
        return document.ResolveFunction(PdfDocument.PdfObject.FromReference(5, 0));
    }

    /// <summary>Packs <paramref name="values"/> (each in <c>[0, 65535]</c>) as 16-bit big-endian sample bytes.</summary>
    private static byte[] BuildUInt16SampleBytes(params int[] values)
    {
        var bytes = new byte[values.Length * 2];
        for (var i = 0; i < values.Length; i++)
        {
            bytes[i * 2] = (byte)(values[i] >> 8);
            bytes[(i * 2) + 1] = (byte)values[i];
        }

        return bytes;
    }

    /// <summary>Proves that an input outside <c>/Domain</c> is clamped to the nearest domain boundary before being mapped to a sample index.</summary>
    [Fact]
    public void PdfDocument_Functions_Type0_InputOutsideDomain_ClampsToBoundary()
    {
        // Arrange: Domain [0, 1], 2 samples (0, 255), Range [0, 255] so Decode is an identity
        // pass-through and the result directly reflects the clamped-then-selected raw sample.
        var function = ResolveTestFunction(
            "/FunctionType 0 /Domain [0 1] /Range [0 255] /Size [2] /BitsPerSample 8",
            [0, 255]);

        // Act
        var belowDomain = function.Evaluate(-5);
        var aboveDomain = function.Evaluate(5);

        // Assert: -5 clamps to 0 (selects sample 0); 5 clamps to 1 (selects sample 1).
        Assert.Equal(0.0, belowDomain[0]);
        Assert.Equal(255.0, aboveDomain[0]);
    }

    /// <summary>Proves that an absent <c>/Encode</c> defaults to <c>[0, Size - 1]</c>, mapping the full <c>/Domain</c> onto the full sample-index range.</summary>
    [Fact]
    public void PdfDocument_Functions_Type0_EncodeAbsent_DefaultsToZeroToSizeMinusOne()
    {
        // Arrange: Domain [0, 10], 6 samples evenly spaced 0..255, no /Encode - the default
        // [0, Size - 1] = [0, 5] maps input 5 (domain midpoint) to sample index 2.5.
        var function = ResolveTestFunction(
            "/FunctionType 0 /Domain [0 10] /Range [0 255] /Size [6] /BitsPerSample 8",
            [0, 51, 102, 153, 204, 255]);

        // Act
        var result = function.Evaluate(5);

        // Assert: interpolates halfway between sample 2 (102) and sample 3 (153) -> 127.5.
        Assert.Equal(127.5, result[0]);
    }

    /// <summary>Proves that an explicit <c>/Encode</c> overrides the default, mapping <c>/Domain</c> onto a custom sample-index sub-range.</summary>
    [Fact]
    public void PdfDocument_Functions_Type0_ExplicitEncode_MapsDomainToCustomSampleIndexRange()
    {
        // Arrange: Domain [0, 1], 10 samples, /Encode [2, 5] - without this override, the default
        // encode ([0, 9]) would select sample 0 at input 0 and sample 9 at input 1, both 0; the
        // explicit override instead selects samples 2 and 5, which alone carry non-zero values.
        var function = ResolveTestFunction(
            "/FunctionType 0 /Domain [0 1] /Range [0 255] /Size [10] /BitsPerSample 8 /Encode [2 5]",
            [0, 0, 50, 0, 0, 200, 0, 0, 0, 0]);

        // Act
        var atDomainMin = function.Evaluate(0);
        var atDomainMax = function.Evaluate(1);

        // Assert: domain 0 -> sample index 2 (50); domain 1 -> sample index 5 (200).
        Assert.Equal(50.0, atDomainMin[0]);
        Assert.Equal(200.0, atDomainMax[0]);
    }

    /// <summary>Proves that <c>/Decode</c> linearly remaps a raw sample value into its own declared range, independent of (though still clipped to) <c>/Range</c>.</summary>
    [Fact]
    public void PdfDocument_Functions_Type0_Decode_MapsRawSampleToCustomOutputRange()
    {
        // Arrange: Domain [0, 1], 2 samples (0, 255), /Decode [10, 20] (distinct from the wider
        // /Range [0, 100], so the assertions below isolate /Decode's own mapping, not /Range's
        // clipping).
        var function = ResolveTestFunction(
            "/FunctionType 0 /Domain [0 1] /Range [0 100] /Decode [10 20] /Size [2] /BitsPerSample 8",
            [0, 255]);

        // Act
        var atDomainMin = function.Evaluate(0);
        var atDomainMax = function.Evaluate(1);

        // Assert: raw sample 0 decodes to 10; raw sample 255 decodes to 20.
        Assert.Equal(10.0, atDomainMin[0]);
        Assert.Equal(20.0, atDomainMax[0]);
    }

    /// <summary>Proves that a sample-index position that falls between two samples linearly interpolates between them.</summary>
    [Fact]
    public void PdfDocument_Functions_Type0_NonIntegerSampleIndex_InterpolatesBetweenAdjacentSamples()
    {
        // Arrange: Domain [0, 1], 3 samples (0, 100, 200), Range [0, 255] (identity Decode).
        // Default /Encode [0, 2] maps input 0.25 to sample index 0.5 - exactly halfway between
        // sample 0 and sample 1.
        var function = ResolveTestFunction(
            "/FunctionType 0 /Domain [0 1] /Range [0 255] /Size [3] /BitsPerSample 8",
            [0, 100, 200]);

        // Act
        var result = function.Evaluate(0.25);

        // Assert
        Assert.Equal(50.0, result[0]);
    }

    /// <summary>Proves that 8-bit samples are read and evaluated correctly.</summary>
    [Fact]
    public void PdfDocument_Functions_Type0_EightBitSamples_EvaluatesCorrectly()
    {
        // Arrange
        var function = ResolveTestFunction(
            "/FunctionType 0 /Domain [0 1] /Range [0 255] /Size [2] /BitsPerSample 8",
            [10, 250]);

        // Act
        var atDomainMin = function.Evaluate(0);
        var atDomainMax = function.Evaluate(1);

        // Assert
        Assert.Equal(10.0, atDomainMin[0]);
        Assert.Equal(250.0, atDomainMax[0]);
    }

    /// <summary>Proves that 16-bit samples (big-endian, 2 bytes per sample) are read and evaluated correctly.</summary>
    [Fact]
    public void PdfDocument_Functions_Type0_SixteenBitSamples_EvaluatesCorrectly()
    {
        // Arrange: Range [0, 65535] matches the 16-bit maximum raw sample value exactly, so
        // Decode (defaulted to Range) is an identity pass-through.
        var function = ResolveTestFunction(
            "/FunctionType 0 /Domain [0 1] /Range [0 65535] /Size [2] /BitsPerSample 16",
            BuildUInt16SampleBytes(1000, 60000));

        // Act
        var atDomainMin = function.Evaluate(0);
        var atDomainMax = function.Evaluate(1);

        // Assert
        Assert.Equal(1000.0, atDomainMin[0]);
        Assert.Equal(60000.0, atDomainMax[0]);
    }

    /// <summary>Proves that a <c>/FunctionType</c> other than <c>0</c> (<c>2</c> exponential, <c>3</c> stitching, <c>4</c> PostScript calculator) throws <see cref="UnsupportedImageFeatureException"/> rather than being evaluated.</summary>
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void PdfDocument_Functions_Type0_UnsupportedFunctionType_ThrowsUnsupportedImageFeatureException(int functionType)
    {
        // Act & Assert
        var exception = Assert.Throws<UnsupportedImageFeatureException>(
            () => ResolveTestFunction($"/FunctionType {functionType}", []));
        Assert.Equal($"pdf-functiontype-{functionType}", exception.Feature);
    }

    /// <summary>Proves that a multi-input <c>/FunctionType 0</c> function (a <c>/Domain</c> with more than 2 elements - the <c>/DeviceN</c>/<c>/Separation</c> tint-transform shape) throws <see cref="UnsupportedImageFeatureException"/>.</summary>
    [Fact]
    public void PdfDocument_Functions_Type0_MultiInputDomain_ThrowsUnsupportedImageFeatureException()
    {
        // Act & Assert: a 2-input function's /Domain has 4 elements (a [min, max] pair per input).
        var exception = Assert.Throws<UnsupportedImageFeatureException>(
            () => ResolveTestFunction("/FunctionType 0 /Domain [0 1 0 1]", []));
        Assert.Equal("pdf-function-multiinput", exception.Feature);
    }

    /// <summary>Proves that a sample-table whose <c>/Size</c> and output count would overflow <c>int32</c> arithmetic in the bit-offset computation (silently wrapping to a negative offset, which previously bypassed <see cref="PdfDocument.SampledFunction"/>'s own truncation guard and raised a raw <see cref="IndexOutOfRangeException"/>) now throws <see cref="InvalidDataException"/> instead.</summary>
    [Fact]
    public void PdfDocument_Functions_Type0_SampleTableDimensionsOverflowBitOffset_ThrowsInvalidDataException()
    {
        // Arrange: /Size [2000000000] with 2 outputs makes (sampleGroupIndex * outputCount)
        // exceed int32.MaxValue when evaluated at the sample index nearest the domain maximum -
        // silently wrapping negative under unchecked int arithmetic before this phase's fix.
        var function = ResolveTestFunction(
            "/FunctionType 0 /Domain [0 1] /Range [0 255 0 255] /Size [2000000000] /BitsPerSample 8",
            []);

        // Act & Assert
        Assert.Throws<InvalidDataException>(() => function.Evaluate(1));
    }

    /// <summary>
    ///     Proves that a <c>/Size</c> element too large for a <see langword="double"/> to
    ///     represent (a run of 310 <c>9</c> digits, which overflows to
    ///     <see cref="double.PositiveInfinity"/> during PDF numeric-token parsing - PDF's own
    ///     numeric syntax has no exponent form, so this is the only way a non-finite value can
    ///     reach <c>/Size</c> from PDF text) throws <see cref="InvalidDataException"/> instead of
    ///     reaching the unchecked <c>(int)</c> cast that previously followed.
    /// </summary>
    [Fact]
    public void PdfDocument_Functions_Type0_SizeElementNonFinite_ThrowsInvalidDataException()
    {
        // Arrange: a 310-digit literal exceeds double.MaxValue (~1.8e308) and parses to
        // positive infinity.
        var oversizedDigits = new string('9', 310);

        // Act & Assert
        var exception = Assert.Throws<InvalidDataException>(
            () => ResolveTestFunction(
                $"/FunctionType 0 /Domain [0 1] /Range [0 255] /Size [{oversizedDigits}] /BitsPerSample 8",
                []));
        Assert.Contains("too large", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves that a fractional <c>/Size</c> entry (<c>1.5</c>) is rejected as malformed in the single-input sampled-function parser instead of being truncated to <c>1</c>.</summary>
    [Fact]
    public void PdfDocument_Functions_Type0_FractionalSize_ThrowsInvalidDataException()
    {
        // Act & Assert
        var single = Assert.Throws<InvalidDataException>(
            () => ResolveTestFunction(
                "/FunctionType 0 /Domain [0 1] /Range [0 255] /Size [1.5] /BitsPerSample 8",
                [10, 250]));
        Assert.Contains("/Size", single.Message, StringComparison.Ordinal);

    }

    /// <summary>Proves that an integral real <c>/Size</c> (<c>2.0</c>) is still accepted and evaluates normally.</summary>
    [Fact]
    public void PdfDocument_Functions_Type0_IntegralRealSize_StillAccepted()
    {
        // Arrange
        var function = ResolveTestFunction(
            "/FunctionType 0 /Domain [0 1] /Range [0 255] /Size [2.0] /BitsPerSample 8",
            [10, 250]);

        // Act
        var atDomainMax = function.Evaluate(1);

        // Assert
        Assert.Equal(250.0, atDomainMax[0]);
    }

    /// <summary>Proves that a fractional <c>/BitsPerSample</c> (<c>8.5</c>) is rejected instead of being truncated to a supported width.</summary>
    [Fact]
    public void PdfDocument_Functions_Type0_FractionalBitsPerSample_ThrowsInvalidDataException()
    {
        // Act & Assert
        var exception = Assert.Throws<InvalidDataException>(
            () => ResolveTestFunction(
                "/FunctionType 0 /Domain [0 1] /Range [0 255] /Size [2] /BitsPerSample 8.5",
                [10, 250]));
        Assert.Contains("/BitsPerSample", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Resolves a <c>/Function</c> entry (any of the 3 supported <c>/FunctionType</c>s) whose
    ///     dictionary is a new indirect object (number 5, matching
    ///     <see cref="BuildSinglePagePdfWithResources"/>'s own extra-object numbering) via
    ///     <see cref="PdfDocument.ResolveFunctionGeneric"/>.
    /// </summary>
    private static PdfDocument.IPdfFunction ResolveTestFunctionGeneric(string dictionaryEntries, byte[] streamBytes)
    {
        var functionStream = BuildStreamObjectBody(dictionaryEntries, streamBytes);
        var bytes = BuildSinglePagePdfWithResources(100, 100, "BT ET", string.Empty, [functionStream]);
        using var stream = new MemoryStream(bytes);
        using var document = PdfDocument.Open(stream);
        return document.ResolveFunctionGeneric(PdfDocument.PdfObject.FromReference(5, 0));
    }

    /// <summary>Proves that <c>ExponentialFunction.Evaluate</c> computes the expected interpolated output at known input/output points, for both a linear (<c>N=1</c>) and a quadratic (<c>N=2</c>) exponent.</summary>
    [Theory]
    [InlineData(1, 0.5, 0.5)]
    [InlineData(2, 0.5, 0.25)]
    public void PdfDocument_Functions_Type2_Exponential_EvaluatesExpectedInterpolatedOutput(double n, double input, double expected)
    {
        // Arrange: C0=0, C1=1 -> output = input^N.
        var function = ResolveTestFunctionGeneric($"/FunctionType 2 /Domain [0 1] /C0 [0] /C1 [1] /N {n}", []);

        // Act
        var result = function.Evaluate(input);

        // Assert
        Assert.Equal(1, function.OutputCount);
        Assert.Equal(expected, result[0], 5);
    }

    /// <summary>Proves that <c>StitchingFunction.Evaluate</c> selects the correct sub-function for inputs falling in each of 2 partitions, applying each sub-function's own <c>/Encode</c> remap.</summary>
    [Theory]
    [InlineData(0.25, 0.0)]
    [InlineData(0.75, 1.0)]
    public void PdfDocument_Functions_Type3_Stitching_EvaluatesExpectedSubFunctionOutput(double input, double expected)
    {
        // Arrange: Domain [0, 1], Bounds [0.5] splits into 2 sub-domains; sub-function 0 (flat 0)
        // covers [0, 0.5), sub-function 1 (flat 1) covers [0.5, 1]; /Encode [0 1 0 1] is an
        // identity remap for each sub-domain.
        var fn0 = BuildStreamObjectBody("/FunctionType 2 /Domain [0 1] /C0 [0] /C1 [0] /N 1", []);
        var fn1 = BuildStreamObjectBody("/FunctionType 2 /Domain [0 1] /C0 [1] /C1 [1] /N 1", []);
        var stitchingStream = BuildStreamObjectBody(
            "/FunctionType 3 /Domain [0 1] /Functions [6 0 R 7 0 R] /Bounds [0.5] /Encode [0 1 0 1]", []);
        var bytes = BuildSinglePagePdfWithResources(100, 100, "BT ET", string.Empty, [stitchingStream, fn0, fn1]);
        using var stream = new MemoryStream(bytes);
        using var document = PdfDocument.Open(stream);
        var function = document.ResolveFunctionGeneric(PdfDocument.PdfObject.FromReference(5, 0));

        // Act
        var result = function.Evaluate(input);

        // Assert
        Assert.Equal(expected, result[0], 5);
    }

    /// <summary>Proves that an unknown <c>/FunctionType</c> (5) throws <see cref="UnsupportedImageFeatureException"/> with feature <c>pdf-functiontype-5</c> through the generic resolver (regression guard; type 4 is now supported).</summary>
    [Fact]
    public void PdfDocument_Functions_UnknownFunctionType_ThrowsUnsupportedImageFeatureException()
    {
        // Act & Assert
        var exception = Assert.Throws<UnsupportedImageFeatureException>(
            () => ResolveTestFunctionGeneric("/FunctionType 5", "{ }"u8.ToArray()));
        Assert.Equal("pdf-functiontype-5", exception.Feature);
    }

    /// <summary>Proves that a <c>/FunctionType 3</c> stitching function whose own <c>/Functions</c> array references itself triggers the new <c>MaxFunctionRecursionDepth</c> guard with <see cref="InvalidDataException"/>, rather than exhausting the process' call stack with a <see cref="StackOverflowException"/>, which cannot be caught.</summary>
    [Fact]
    public void PdfDocument_Functions_Type3_Stitching_NestingDepthExceeded_ThrowsInvalidDataException()
    {
        // Arrange: object 5's own /Functions array references itself (5 0 R), recursing
        // indefinitely until the new function-resolution nesting-depth guard fires. A single
        // sub-function (k = 1) requires 0 /Bounds elements and 2 /Encode elements.
        var stitchingStream = BuildStreamObjectBody(
            "/FunctionType 3 /Domain [0 1] /Functions [5 0 R] /Bounds [] /Encode [0 1]", []);
        var bytes = BuildSinglePagePdfWithResources(100, 100, "BT ET", string.Empty, [stitchingStream]);
        using var stream = new MemoryStream(bytes);
        using var document = PdfDocument.Open(stream);

        // Act & Assert
        Assert.Throws<InvalidDataException>(
            () => document.ResolveFunctionGeneric(PdfDocument.PdfObject.FromReference(5, 0)));
    }

    /// <summary>Proves that a <c>/FunctionType 3</c> stitching function with malformed <c>/Bounds</c> or <c>/Domain</c> (non-finite, decreasing, outside the domain, or a reversed domain) is rejected with <see cref="InvalidDataException"/>.</summary>
    [Theory]
    [InlineData("/Domain [0 1] /Bounds [0.7 0.3]")]
    [InlineData("/Domain [0 1] /Bounds [0.5 1.5]")]
    [InlineData("/Domain [0 1] /Bounds [-0.5 0.5]")]
    [InlineData("/Domain [1 0] /Bounds [0.5 0.5]")]
    public void PdfDocument_Functions_Type3_Stitching_InvalidBoundsOrDomain_ThrowsInvalidDataException(string domainAndBounds)
    {
        // Arrange: three flat sub-functions need two /Bounds elements.
        var fn = BuildStreamObjectBody("/FunctionType 2 /Domain [0 1] /C0 [0] /C1 [0] /N 1", []);
        var stitchingStream = BuildStreamObjectBody(
            $"/FunctionType 3 /Functions [6 0 R 6 0 R 6 0 R] {domainAndBounds} /Encode [0 1 0 1 0 1]", []);
        var bytes = BuildSinglePagePdfWithResources(100, 100, "BT ET", string.Empty, [stitchingStream, fn]);
        using var stream = new MemoryStream(bytes);
        using var document = PdfDocument.Open(stream);

        // Act & Assert
        Assert.Throws<InvalidDataException>(
            () => document.ResolveFunctionGeneric(PdfDocument.PdfObject.FromReference(5, 0)));
    }

    /// <summary>Proves that a <c>/FunctionType 3</c> stitching function with a non-finite (overflowing) <c>/Bounds</c> element is rejected with <see cref="InvalidDataException"/>.</summary>
    [Fact]
    public void PdfDocument_Functions_Type3_Stitching_NonFiniteBound_ThrowsInvalidDataException()
    {
        // Arrange: a 400-digit integer overflows double to infinity when parsed.
        var huge = new string('9', 400);
        var fn = BuildStreamObjectBody("/FunctionType 2 /Domain [0 1] /C0 [0] /C1 [0] /N 1", []);
        var stitchingStream = BuildStreamObjectBody(
            $"/FunctionType 3 /Domain [0 1] /Functions [6 0 R 6 0 R] /Bounds [{huge}] /Encode [0 1 0 1]", []);
        var bytes = BuildSinglePagePdfWithResources(100, 100, "BT ET", string.Empty, [stitchingStream, fn]);
        using var stream = new MemoryStream(bytes);
        using var document = PdfDocument.Open(stream);

        // Act & Assert
        var exception = Assert.Throws<InvalidDataException>(
            () => document.ResolveFunctionGeneric(PdfDocument.PdfObject.FromReference(5, 0)));
        Assert.Contains("too large", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves that equal consecutive <c>/Bounds</c> (a hard color stop) are accepted and evaluate to the sub-function that starts at the shared bound.</summary>
    [Theory]
    [InlineData(0.25, 0.0)]
    [InlineData(0.5, 1.0)]
    [InlineData(0.75, 1.0)]
    public void PdfDocument_Functions_Type3_Stitching_EqualBounds_AreAcceptedAndEvaluateAsHardStop(double input, double expected)
    {
        // Arrange: bounds [0.5 0.5] make the middle sub-function (flat 5) unreachable; the input
        // jumps from sub-function 0 (flat 0) to sub-function 2 (flat 1) at 0.5.
        var fn0 = BuildStreamObjectBody("/FunctionType 2 /Domain [0 1] /C0 [0] /C1 [0] /N 1", []);
        var fn1 = BuildStreamObjectBody("/FunctionType 2 /Domain [0 1] /C0 [5] /C1 [5] /N 1", []);
        var fn2 = BuildStreamObjectBody("/FunctionType 2 /Domain [0 1] /C0 [1] /C1 [1] /N 1", []);
        var stitchingStream = BuildStreamObjectBody(
            "/FunctionType 3 /Domain [0 1] /Functions [6 0 R 7 0 R 8 0 R] /Bounds [0.5 0.5] /Encode [0 1 0 1 0 1]", []);
        var bytes = BuildSinglePagePdfWithResources(100, 100, "BT ET", string.Empty, [stitchingStream, fn0, fn1, fn2]);
        using var stream = new MemoryStream(bytes);
        using var document = PdfDocument.Open(stream);
        var function = document.ResolveFunctionGeneric(PdfDocument.PdfObject.FromReference(5, 0));

        // Act
        var result = function.Evaluate(input);

        // Assert
        Assert.Equal(expected, result[0], 5);
    }

    /// <summary>Proves that a stitching function whose sub-functions have differing output counts is rejected with <see cref="InvalidDataException"/> mentioning the output count.</summary>
    [Fact]
    public void PdfDocument_Functions_Type3_Stitching_MismatchedOutputCounts_ThrowsInvalidDataException()
    {
        // Arrange: sub-function 0 has 1 output, sub-function 1 has 3.
        var fn0 = BuildStreamObjectBody("/FunctionType 2 /Domain [0 1] /C0 [0] /C1 [0] /N 1", []);
        var fn1 = BuildStreamObjectBody("/FunctionType 2 /Domain [0 1] /C0 [0 0 0] /C1 [1 1 1] /N 1", []);
        var stitchingStream = BuildStreamObjectBody(
            "/FunctionType 3 /Domain [0 1] /Functions [6 0 R 7 0 R] /Bounds [0.5] /Encode [0 1 0 1]", []);
        var bytes = BuildSinglePagePdfWithResources(100, 100, "BT ET", string.Empty, [stitchingStream, fn0, fn1]);
        using var stream = new MemoryStream(bytes);
        using var document = PdfDocument.Open(stream);

        // Act & Assert
        var exception = Assert.Throws<InvalidDataException>(
            () => document.ResolveFunctionGeneric(PdfDocument.PdfObject.FromReference(5, 0)));
        Assert.Contains("output count", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves that a stitching function whose sub-functions all have the same multi-component output count is accepted and returns that many components from every branch.</summary>
    [Theory]
    [InlineData(0.25, 0.0)]
    [InlineData(0.75, 1.0)]
    public void PdfDocument_Functions_Type3_Stitching_MatchingOutputCounts_AreAccepted(double input, double expected)
    {
        // Arrange: both sub-functions have 3 outputs.
        var fn0 = BuildStreamObjectBody("/FunctionType 2 /Domain [0 1] /C0 [0 0 0] /C1 [0 0 0] /N 1", []);
        var fn1 = BuildStreamObjectBody("/FunctionType 2 /Domain [0 1] /C0 [1 1 1] /C1 [1 1 1] /N 1", []);
        var stitchingStream = BuildStreamObjectBody(
            "/FunctionType 3 /Domain [0 1] /Functions [6 0 R 7 0 R] /Bounds [0.5] /Encode [0 1 0 1]", []);
        var bytes = BuildSinglePagePdfWithResources(100, 100, "BT ET", string.Empty, [stitchingStream, fn0, fn1]);
        using var stream = new MemoryStream(bytes);
        using var document = PdfDocument.Open(stream);
        var function = document.ResolveFunctionGeneric(PdfDocument.PdfObject.FromReference(5, 0));

        // Act
        var result = function.Evaluate(input);

        // Assert
        Assert.Equal(3, function.OutputCount);
        Assert.Equal([expected, expected, expected], result);
    }

    /// <summary>Proves that a stitching function with a non-finite (overflowing) <c>/Encode</c> element is rejected with <see cref="InvalidDataException"/> (PdfKit rejects the number that does not fit a double).</summary>
    [Fact]
    public void PdfDocument_Functions_Type3_Stitching_NonFiniteEncode_ThrowsInvalidDataException()
    {
        // Arrange: a 400-digit integer overflows double to infinity when parsed.
        var huge = new string('9', 400);
        var fn = BuildStreamObjectBody("/FunctionType 2 /Domain [0 1] /C0 [0] /C1 [0] /N 1", []);
        var stitchingStream = BuildStreamObjectBody(
            $"/FunctionType 3 /Domain [0 1] /Functions [6 0 R 6 0 R] /Bounds [0.5] /Encode [0 1 0 {huge}]", []);
        var bytes = BuildSinglePagePdfWithResources(100, 100, "BT ET", string.Empty, [stitchingStream, fn]);
        using var stream = new MemoryStream(bytes);
        using var document = PdfDocument.Open(stream);

        // Act & Assert
        var exception = Assert.Throws<InvalidDataException>(
            () => document.ResolveFunctionGeneric(PdfDocument.PdfObject.FromReference(5, 0)));
        Assert.Contains("too large", exception.Message, StringComparison.Ordinal);
    }

    #endregion
}
