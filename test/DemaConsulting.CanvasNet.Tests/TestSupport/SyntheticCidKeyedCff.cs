namespace DemaConsulting.CanvasNet.Tests.TestSupport;

/// <summary>
///     One Font DICT of a synthetic CID-keyed CFF font: its own Private DICT's local subroutines and
///     default/nominal widths (see <see cref="SyntheticCidKeyedCff.Build"/>).
/// </summary>
/// <param name="LocalSubrs">The raw bytecode of every local subroutine, index order (none when <see langword="null"/>).</param>
/// <param name="DefaultWidthX">The Private DICT's <c>defaultWidthX</c>, or <see langword="null"/> to leave it out.</param>
/// <param name="NominalWidthX">The Private DICT's <c>nominalWidthX</c>, or <see langword="null"/> to leave it out.</param>
internal sealed record SyntheticCidFontDict(
    IReadOnlyList<byte[]>? LocalSubrs = null,
    int? DefaultWidthX = null,
    int? NominalWidthX = null);

/// <summary>
///     Hand-rolled builder of minimal, well-formed synthetic CID-keyed CFF font programs (a bare CFF
///     program, as a PDF <c>/FontFile3</c> with <c>/Subtype /CIDFontType0C</c> embeds, or the table of an
///     <c>OTTO</c> font) with a <c>ROS</c> operator, an <c>FDArray</c> of Font DICTs each with its own
///     Private DICT, an <c>FDSelect</c> (format <c>0</c> or <c>3</c>) and a <c>charset</c> that maps each glyph
///     to a CID - used to exercise the CID-keyed paths of <c>CffTable</c> without any third-party font.
/// </summary>
internal static class SyntheticCidKeyedCff
{
    /// <summary>How the Top DICT's <c>charset</c> table is encoded.</summary>
    internal enum CharsetFormat
    {
        /// <summary>A flat array of 2-byte CIDs (format <c>0</c>).</summary>
        Array = 0,

        /// <summary>Ranges of consecutive CIDs with a 1-byte <c>nLeft</c> (format <c>1</c>).</summary>
        Ranges1 = 1,

        /// <summary>Ranges of consecutive CIDs with a 2-byte <c>nLeft</c> (format <c>2</c>).</summary>
        Ranges = 2,
    }

    /// <summary>
    ///     Builds a CID-keyed CFF program.
    /// </summary>
    /// <param name="charStrings">Every glyph's raw Type 2 charstring bytecode, glyph 0 first.</param>
    /// <param name="glyphCids">Every glyph's CID, glyph 0 first (glyph 0 is CID <c>0</c>).</param>
    /// <param name="fontDicts">The Font DICTs of the <c>FDArray</c>.</param>
    /// <param name="glyphFontDicts">The index of the Font DICT every glyph uses, glyph 0 first.</param>
    /// <param name="globalSubrs">The raw bytecode of every global subroutine, index order.</param>
    /// <param name="fdSelectFormat">The <c>FDSelect</c> format to write: <c>0</c> (one byte per glyph) or <c>3</c> (ranges).</param>
    /// <param name="charsetFormat">How to encode the <c>charset</c>.</param>
    /// <param name="includeFdArray">When <see langword="false"/>, the Top DICT has no <c>FDArray</c> operator (malformed).</param>
    /// <param name="includeFdSelect">When <see langword="false"/>, the Top DICT has no <c>FDSelect</c> operator.</param>
    /// <param name="fdSelectOverride">When set, these raw bytes replace the encoded <c>FDSelect</c> table (for malformed variants).</param>
    /// <param name="charsetOffsetOverride">When set, this value replaces the Top DICT's <c>charset</c> operand (for malformed variants).</param>
    /// <returns>The bytes of the CFF program.</returns>
    internal static byte[] Build(
        IReadOnlyList<byte[]> charStrings,
        IReadOnlyList<int> glyphCids,
        IReadOnlyList<SyntheticCidFontDict> fontDicts,
        IReadOnlyList<int> glyphFontDicts,
        IReadOnlyList<byte[]>? globalSubrs = null,
        int fdSelectFormat = 3,
        CharsetFormat charsetFormat = CharsetFormat.Array,
        bool includeFdArray = true,
        bool includeFdSelect = true,
        byte[]? fdSelectOverride = null,
        int? charsetOffsetOverride = null)
    {
        byte[] header = [1, 0, 4, 4];
        var nameIndex = SyntheticFontBuilder.WriteCffIndex([System.Text.Encoding.ASCII.GetBytes("SyntheticCid")]);
        var stringIndex = SyntheticFontBuilder.WriteCffIndex([]);
        var globalSubrIndex = SyntheticFontBuilder.WriteCffIndex(globalSubrs ?? []);
        var charStringsIndex = SyntheticFontBuilder.WriteCffIndex(charStrings);

        // The Top DICT uses only fixed-width operands, so a placeholder has the final length and every later
        // section's offset can be computed before the real Top DICT is written
        var topDictLength = BuildTopDict(0, 0, 0, 0, includeFdArray, includeFdSelect).Length;
        var topDictIndexLength = SyntheticFontBuilder.WriteCffIndex([new byte[topDictLength]]).Length;
        var cursor = header.Length + nameIndex.Length + topDictIndexLength + stringIndex.Length + globalSubrIndex.Length;
        var charStringsOffset = cursor;
        cursor += charStringsIndex.Length;

        // Each Private DICT is followed directly by its Local Subr INDEX
        var privateBlocks = new List<byte[]>();
        var fontDictBodies = new List<byte[]>();
        foreach (var fontDict in fontDicts)
        {
            var privateDict = BuildPrivateDict(fontDict);
            var localSubrIndex = SyntheticFontBuilder.WriteCffIndex(fontDict.LocalSubrs ?? []);
            fontDictBodies.Add(BuildFontDict(privateDict.Length, cursor));
            privateBlocks.Add([.. privateDict, .. localSubrIndex]);
            cursor += privateDict.Length + localSubrIndex.Length;
        }

        var fdArrayOffset = cursor;
        var fdArrayIndex = SyntheticFontBuilder.WriteCffIndex(fontDictBodies);
        cursor += fdArrayIndex.Length;

        var fdSelectOffset = cursor;
        var fdSelect = fdSelectOverride ?? BuildFdSelect(glyphFontDicts, fdSelectFormat);
        cursor += fdSelect.Length;

        var charsetOffset = cursor;
        var charset = BuildCharset(glyphCids, charsetFormat);

        var topDict = BuildTopDict(charsetOffsetOverride ?? charsetOffset, charStringsOffset, fdArrayOffset, fdSelectOffset, includeFdArray, includeFdSelect);
        var buf = new List<byte>();
        buf.AddRange(header);
        buf.AddRange(nameIndex);
        buf.AddRange(SyntheticFontBuilder.WriteCffIndex([topDict]));
        buf.AddRange(stringIndex);
        buf.AddRange(globalSubrIndex);
        buf.AddRange(charStringsIndex);
        foreach (var block in privateBlocks)
        {
            buf.AddRange(block);
        }

        buf.AddRange(fdArrayIndex);
        buf.AddRange(fdSelect);
        buf.AddRange(charset);
        return [.. buf];
    }

    /// <summary>Builds the Top DICT: <c>ROS</c>, <c>charset</c>, <c>CharStrings</c>, and optionally <c>FDArray</c>/<c>FDSelect</c>.</summary>
    private static byte[] BuildTopDict(
        int charsetOffset, int charStringsOffset, int fdArrayOffset, int fdSelectOffset, bool includeFdArray, bool includeFdSelect)
    {
        var buf = new List<byte>();
        WriteDictInt(buf, 391); // Registry (a SID; the font has no String INDEX entries, so it is never resolved)
        WriteDictInt(buf, 392); // Ordering
        WriteDictInt(buf, 0); // Supplement
        buf.AddRange([12, 30]); // ROS

        WriteDictInt(buf, charsetOffset);
        buf.Add(15); // charset
        WriteDictInt(buf, charStringsOffset);
        buf.Add(17); // CharStrings
        if (includeFdArray)
        {
            WriteDictInt(buf, fdArrayOffset);
            buf.AddRange([12, 36]); // FDArray
        }

        if (includeFdSelect)
        {
            WriteDictInt(buf, fdSelectOffset);
            buf.AddRange([12, 37]); // FDSelect
        }

        return [.. buf];
    }

    /// <summary>Builds a Font DICT that points at its Private DICT.</summary>
    private static byte[] BuildFontDict(int privateSize, int privateOffset)
    {
        var buf = new List<byte>();
        WriteDictInt(buf, privateSize);
        WriteDictInt(buf, privateOffset);
        buf.Add(18); // Private
        return [.. buf];
    }

    /// <summary>Builds a Private DICT; its <c>Subrs</c> offset is relative to its own start (the Local Subr INDEX follows it).</summary>
    private static byte[] BuildPrivateDict(SyntheticCidFontDict fontDict)
    {
        var buf = new List<byte>();
        if (fontDict.DefaultWidthX is { } defaultWidth)
        {
            WriteDictInt(buf, defaultWidth);
            buf.Add(20); // defaultWidthX
        }

        if (fontDict.NominalWidthX is { } nominalWidth)
        {
            WriteDictInt(buf, nominalWidth);
            buf.Add(21); // nominalWidthX
        }

        if (fontDict.LocalSubrs is { Count: > 0 })
        {
            WriteDictInt(buf, buf.Count + 6);
            buf.Add(19); // Subrs
        }

        return [.. buf];
    }

    /// <summary>Encodes an <c>FDSelect</c> table (format <c>0</c>, or format <c>3</c> with one range per run of equal Font DICT indexes).</summary>
    private static byte[] BuildFdSelect(IReadOnlyList<int> glyphFontDicts, int format)
    {
        var buf = new List<byte> { (byte)format };
        if (format == 0)
        {
            buf.AddRange(glyphFontDicts.Select(fd => (byte)fd));
            return [.. buf];
        }

        var ranges = new List<(int First, int Fd)>();
        for (var glyph = 0; glyph < glyphFontDicts.Count; glyph++)
        {
            if (glyph == 0 || glyphFontDicts[glyph] != glyphFontDicts[glyph - 1])
            {
                ranges.Add((glyph, glyphFontDicts[glyph]));
            }
        }

        SyntheticFontBuilder.WriteUInt16(buf, ranges.Count);
        foreach (var (first, fd) in ranges)
        {
            SyntheticFontBuilder.WriteUInt16(buf, first);
            buf.Add((byte)fd);
        }

        SyntheticFontBuilder.WriteUInt16(buf, glyphFontDicts.Count); // sentinel
        return [.. buf];
    }

    /// <summary>Encodes the <c>charset</c> of glyphs 1 onward (glyph 0, <c>.notdef</c>, is implicit).</summary>
    private static byte[] BuildCharset(IReadOnlyList<int> glyphCids, CharsetFormat format)
    {
        var buf = new List<byte> { (byte)format };
        if (format == CharsetFormat.Array)
        {
            for (var glyph = 1; glyph < glyphCids.Count; glyph++)
            {
                SyntheticFontBuilder.WriteUInt16(buf, glyphCids[glyph]);
            }

            return [.. buf];
        }

        // Format 1 has a one-byte nLeft, so a run is cut at 256 glyphs
        var maxLeft = format == CharsetFormat.Ranges1 ? byte.MaxValue : ushort.MaxValue;
        var glyphIndex = 1;
        while (glyphIndex < glyphCids.Count)
        {
            var runEnd = glyphIndex;
            while (runEnd + 1 < glyphCids.Count && glyphCids[runEnd + 1] == glyphCids[runEnd] + 1 && runEnd + 1 - glyphIndex <= maxLeft)
            {
                runEnd++;
            }

            SyntheticFontBuilder.WriteUInt16(buf, glyphCids[glyphIndex]);
            if (format == CharsetFormat.Ranges1)
            {
                buf.Add((byte)(runEnd - glyphIndex));
            }
            else
            {
                SyntheticFontBuilder.WriteUInt16(buf, runEnd - glyphIndex);
            }

            glyphIndex = runEnd + 1;
        }

        return [.. buf];
    }

    /// <summary>Appends a DICT integer operand in the fixed 5-byte form.</summary>
    private static void WriteDictInt(List<byte> buf, int value)
    {
        buf.Add(29);
        SyntheticFontBuilder.WriteUInt32(buf, unchecked((uint)value));
    }
}
