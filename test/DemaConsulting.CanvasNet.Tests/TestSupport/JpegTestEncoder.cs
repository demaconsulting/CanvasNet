namespace DemaConsulting.CanvasNet.Tests.TestSupport;

/// <summary>
///     A test-only JPEG encoder that writes baseline (SOF0) or progressive (SOF2) 8-bit Huffman files with any
///     number of components, any component identifiers and sampling factors, an optional Adobe <c>APP14</c>
///     segment and any color-transform byte, so tests can build CMYK, YCCK and RGB-component JPEGs that
///     <c>JpegCodec.Save</c> cannot write.
/// </summary>
/// <remarks>
///     <para>
///         The encoder does not transform colors: each component is written exactly as given. Every 8x8 block of a
///         component holds one flat value (only the DC coefficient is non-zero, with a quantization table of all ones), so
///         the decoded samples equal the given values exactly, and a test chooses the values it expects after the
///         decoder's own color handling (YCbCr to RGB, YCCK to CMYK, CMYK inversion).
///     </para>
///     <para>
///         The Huffman tables are small, fixed and deliberately not the Annex K ones: a 12-symbol, 4-bit DC table and a
///         one-symbol AC table that holds only the end-of-block code. The progressive form writes one interleaved DC scan
///         and then one AC scan per component (every block empty).
///     </para>
/// </remarks>
public static class JpegTestEncoder
{
    /// <summary>One component of the frame: its identifier, sampling factors and the flat value of each of its blocks.</summary>
    /// <param name="Id">The component identifier written to the frame header.</param>
    /// <param name="H">The horizontal sampling factor (1 or 2).</param>
    /// <param name="V">The vertical sampling factor (1 or 2).</param>
    /// <param name="BlockValue">The sample value, <c>0</c> to <c>255</c>, of the block at the given column and row of the component's own block grid.</param>
    public sealed record Component(int Id, int H, int V, Func<int, int, int> BlockValue)
    {
        /// <summary>Creates a component whose every block holds <paramref name="value"/>.</summary>
        /// <param name="id">The component identifier.</param>
        /// <param name="value">The flat sample value.</param>
        /// <param name="h">The horizontal sampling factor.</param>
        /// <param name="v">The vertical sampling factor.</param>
        /// <returns>The component.</returns>
        public static Component Solid(int id, int value, int h = 1, int v = 1) => new(id, h, v, (_, _) => value);
    }

    /// <summary>Builds the Adobe <c>APP14</c> segment (marker, length, <c>Adobe</c>, version, flags, transform byte).</summary>
    /// <param name="transform">The color transform byte: <c>0</c> none, <c>1</c> YCbCr, <c>2</c> YCCK.</param>
    /// <returns>The segment bytes, including the <c>FF EE</c> marker.</returns>
    public static byte[] AdobeSegment(byte transform) =>
        [0xFF, 0xEE, 0x00, 0x0E, .. "Adobe"u8.ToArray(), 0x00, 0x64, 0x00, 0x00, 0x00, 0x00, transform];

    /// <summary>Encodes a JPEG.</summary>
    /// <param name="width">The image width in pixels.</param>
    /// <param name="height">The image height in pixels.</param>
    /// <param name="components">The components, in frame order.</param>
    /// <param name="progressive"><see langword="true"/> for a progressive (SOF2) file, otherwise baseline (SOF0).</param>
    /// <param name="segmentsBeforeFrame">Marker segments (each including its marker and length) written after the start of image, for example <see cref="AdobeSegment"/>.</param>
    /// <returns>The JPEG file bytes.</returns>
    public static byte[] Encode(
        int width,
        int height,
        IReadOnlyList<Component> components,
        bool progressive = false,
        params byte[][] segmentsBeforeFrame)
    {
        using var output = new MemoryStream();
        output.Write([0xFF, 0xD8]);
        foreach (var segment in segmentsBeforeFrame)
        {
            output.Write(segment);
        }

        WriteQuantizationTable(output);
        WriteFrame(output, width, height, components, progressive);
        WriteHuffmanTables(output);

        var hMax = components.Max(c => c.H);
        var vMax = components.Max(c => c.V);
        if (progressive)
        {
            WriteDcScan(output, width, height, components, hMax, vMax, progressive: true);
            foreach (var component in components)
            {
                WriteEmptyAcScan(output, width, height, component, hMax, vMax);
            }
        }
        else
        {
            WriteDcScan(output, width, height, components, hMax, vMax, progressive: false);
        }

        output.Write([0xFF, 0xD9]);
        return output.ToArray();
    }

    private static void WriteQuantizationTable(MemoryStream output)
    {
        output.Write([0xFF, 0xDB, 0x00, 0x43, 0x00]);
        output.Write(Enumerable.Repeat((byte)1, 64).ToArray());
    }

    private static void WriteFrame(MemoryStream output, int width, int height, IReadOnlyList<Component> components, bool progressive)
    {
        var length = 8 + (3 * components.Count);
        output.Write([0xFF, progressive ? (byte)0xC2 : (byte)0xC0, (byte)(length >> 8), (byte)length, 8]);
        output.Write([(byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, (byte)components.Count]);
        foreach (var component in components)
        {
            output.Write([(byte)component.Id, (byte)((component.H << 4) | component.V), 0]);
        }
    }

    private static void WriteHuffmanTables(MemoryStream output)
    {
        // DC table 0: twelve 4-bit codes (0000 to 1011) for the size categories 0 to 11
        byte[] dcBits = [0, 0, 0, 12, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        var dcSymbols = Enumerable.Range(0, 12).Select(i => (byte)i).ToArray();
        WriteHuffmanTable(output, 0x00, dcBits, dcSymbols);

        // AC table 0: the end-of-block symbol only, as the one-bit code 0
        byte[] acBits = [1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        WriteHuffmanTable(output, 0x10, acBits, [0x00]);
    }

    private static void WriteHuffmanTable(MemoryStream output, byte classAndId, byte[] bits, byte[] symbols)
    {
        var length = 2 + 1 + 16 + symbols.Length;
        output.Write([0xFF, 0xC4, (byte)(length >> 8), (byte)length, classAndId]);
        output.Write(bits);
        output.Write(symbols);
    }

    private static void WriteScanHeader(MemoryStream output, IReadOnlyList<Component> scanComponents, int ss, int se)
    {
        var length = 6 + (2 * scanComponents.Count);
        output.Write([0xFF, 0xDA, (byte)(length >> 8), (byte)length, (byte)scanComponents.Count]);
        foreach (var component in scanComponents)
        {
            output.Write([(byte)component.Id, 0x00]);
        }

        output.Write([(byte)ss, (byte)se, 0x00]);
    }

    /// <summary>Writes the interleaved scan of every component: DC only (progressive) or DC plus an empty AC block (baseline).</summary>
    private static void WriteDcScan(
        MemoryStream output, int width, int height, IReadOnlyList<Component> components, int hMax, int vMax, bool progressive)
    {
        WriteScanHeader(output, components, 0, progressive ? 0 : 63);
        var mcusAcross = (width + (8 * hMax) - 1) / (8 * hMax);
        var mcusDown = (height + (8 * vMax) - 1) / (8 * vMax);
        var bits = new BitWriter();
        var predictors = new int[components.Count];
        for (var my = 0; my < mcusDown; my++)
        {
            for (var mx = 0; mx < mcusAcross; mx++)
            {
                for (var ci = 0; ci < components.Count; ci++)
                {
                    var component = components[ci];
                    for (var v = 0; v < component.V; v++)
                    {
                        for (var h = 0; h < component.H; h++)
                        {
                            var dc = (component.BlockValue((mx * component.H) + h, (my * component.V) + v) - 128) * 8;
                            WriteDc(bits, dc - predictors[ci]);
                            predictors[ci] = dc;
                            if (!progressive)
                            {
                                bits.Write(0, 1);
                            }
                        }
                    }
                }
            }
        }

        bits.Flush(output);
    }

    /// <summary>Writes the non-interleaved AC scan of one component, every block ending at once.</summary>
    private static void WriteEmptyAcScan(MemoryStream output, int width, int height, Component component, int hMax, int vMax)
    {
        WriteScanHeader(output, [component], 1, 63);
        var blocksAcross = ((((width * component.H) + hMax - 1) / hMax) + 7) / 8;
        var blocksDown = ((((height * component.V) + vMax - 1) / vMax) + 7) / 8;
        var bits = new BitWriter();
        for (var i = 0; i < blocksAcross * blocksDown; i++)
        {
            bits.Write(0, 1);
        }

        bits.Flush(output);
    }

    private static void WriteDc(BitWriter bits, int difference)
    {
        var magnitude = Math.Abs(difference);
        var size = 0;
        while ((magnitude >> size) != 0)
        {
            size++;
        }

        bits.Write(size, 4);
        if (size > 0)
        {
            bits.Write(difference >= 0 ? difference : difference + (1 << size) - 1, size);
        }
    }

    /// <summary>Accumulates bits most significant first and writes whole bytes with <c>FF 00</c> stuffing.</summary>
    private sealed class BitWriter
    {
        private readonly List<byte> _bytes = [];
        private int _accumulator;
        private int _count;

        public void Write(int value, int length)
        {
            for (var i = length - 1; i >= 0; i--)
            {
                _accumulator = (_accumulator << 1) | ((value >> i) & 1);
                if (++_count == 8)
                {
                    EmitByte();
                }
            }
        }

        public void Flush(MemoryStream output)
        {
            while (_count != 0)
            {
                Write(1, 1);
            }

            output.Write(_bytes.ToArray());
        }

        private void EmitByte()
        {
            _bytes.Add((byte)_accumulator);
            if (_accumulator == 0xFF)
            {
                _bytes.Add(0x00);
            }

            _accumulator = 0;
            _count = 0;
        }
    }
}
