namespace DemaConsulting.CanvasNet.Codecs;

/// <summary>
///     The line definitions of the fifteen standard Huffman tables B.1 to B.15 of ITU-T T.88 Annex B.5.
/// </summary>
/// <remarks>
///     Only the prefix length, the range bits and the range's low value of each line are stored; the prefix codes
///     follow from the canonical assignment of T.88 section B.3 (see <see cref="Jbig2HuffmanTable"/>), so no code
///     value is typed in here. Lines are in the order of the standard: the normal lines in ascending range order,
///     then the lower range line, the upper range line and the out-of-band line, which fixes the order in which
///     equal-length codes are assigned.
/// </remarks>
internal static class Jbig2StandardTables
{
    /// <summary>Gets the lines of one standard table.</summary>
    /// <param name="number">The table number, 1 to 15.</param>
    /// <returns>The lines in table order.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="number"/> is not 1 to 15.</exception>
    internal static Jbig2HuffmanTable.Line[] Lines(int number) => number switch
    {
        1 => [N(0, 1, 4), N(16, 2, 8), N(272, 3, 16), Up(65808, 3)],
        2 => [N(0, 1, 0), N(1, 2, 0), N(2, 3, 0), N(3, 4, 3), N(11, 5, 6), Up(75, 6), Oob(6)],
        3 => [N(-256, 8, 8), N(0, 1, 0), N(1, 2, 0), N(2, 3, 0), N(3, 4, 3), N(11, 5, 6), Lo(-257, 8), Up(75, 7), Oob(6)],
        4 => [N(1, 1, 0), N(2, 2, 0), N(3, 3, 0), N(4, 4, 3), N(12, 5, 6), Up(76, 5)],
        5 => [N(-255, 7, 8), N(1, 1, 0), N(2, 2, 0), N(3, 3, 0), N(4, 4, 3), N(12, 5, 6), Lo(-256, 7), Up(76, 6)],
        6 =>
        [
            N(-2048, 5, 10), N(-1024, 4, 9), N(-512, 4, 8), N(-256, 4, 7), N(-128, 5, 6), N(-64, 5, 5), N(-32, 4, 5), N(0, 2, 7),
            N(128, 3, 7), N(256, 3, 8), N(512, 4, 9), N(1024, 4, 10), Lo(-2049, 6), Up(2048, 6),
        ],
        7 =>
        [
            N(-1024, 4, 9), N(-512, 3, 8), N(-256, 4, 7), N(-128, 5, 6), N(-64, 5, 5), N(-32, 4, 5), N(0, 4, 5), N(32, 5, 5),
            N(64, 5, 6), N(128, 4, 7), N(256, 3, 8), N(512, 3, 9), N(1024, 3, 10), Lo(-1025, 5), Up(2048, 5),
        ],
        8 =>
        [
            N(-15, 8, 3), N(-7, 9, 1), N(-5, 8, 1), N(-3, 9, 0), N(-2, 7, 0), N(-1, 4, 0), N(0, 2, 1), N(2, 5, 0), N(3, 6, 0),
            N(4, 3, 4), N(20, 6, 1), N(22, 4, 4), N(38, 4, 5), N(70, 5, 6), N(134, 5, 7), N(262, 6, 7), N(390, 7, 8),
            N(646, 6, 10), Lo(-16, 9), Up(1670, 9), Oob(2),
        ],
        9 =>
        [
            N(-31, 8, 4), N(-15, 9, 2), N(-11, 8, 2), N(-7, 9, 1), N(-5, 7, 1), N(-3, 4, 1), N(-1, 3, 1), N(1, 3, 1), N(3, 5, 1),
            N(5, 6, 1), N(7, 3, 5), N(39, 6, 2), N(43, 4, 5), N(75, 4, 6), N(139, 5, 7), N(267, 5, 8), N(523, 6, 8),
            N(779, 7, 9), N(1291, 6, 11), Lo(-32, 9), Up(3339, 9), Oob(2),
        ],
        10 =>
        [
            N(-21, 7, 4), N(-5, 8, 0), N(-4, 7, 0), N(-3, 5, 0), N(-2, 2, 2), N(2, 5, 0), N(3, 6, 0), N(4, 7, 0), N(5, 8, 0),
            N(6, 2, 6), N(70, 5, 5), N(102, 6, 5), N(134, 6, 6), N(198, 6, 7), N(326, 6, 8), N(582, 6, 9), N(1094, 6, 10),
            N(2118, 7, 11), Lo(-22, 8), Up(4166, 8), Oob(2),
        ],
        11 =>
        [
            N(1, 1, 0), N(2, 2, 1), N(4, 4, 0), N(5, 4, 1), N(7, 5, 1), N(9, 5, 2), N(13, 6, 2), N(17, 7, 2), N(21, 7, 3),
            N(29, 7, 4), N(45, 7, 5), N(77, 7, 6), Up(141, 7),
        ],
        12 =>
        [
            N(1, 1, 0), N(2, 2, 0), N(3, 3, 1), N(5, 5, 0), N(6, 5, 1), N(8, 6, 1), N(10, 7, 0), N(11, 7, 1), N(13, 7, 2),
            N(17, 7, 3), N(25, 7, 4), N(41, 8, 5), Up(73, 8),
        ],
        13 =>
        [
            N(1, 1, 0), N(2, 3, 0), N(3, 4, 0), N(4, 5, 0), N(5, 4, 1), N(7, 3, 3), N(15, 6, 1), N(17, 6, 2), N(21, 6, 3),
            N(29, 6, 4), N(45, 6, 5), N(77, 7, 6), Up(141, 7),
        ],
        14 => [N(-2, 3, 0), N(-1, 3, 0), N(0, 1, 0), N(1, 3, 0), N(2, 3, 0)],
        15 =>
        [
            N(-24, 7, 4), N(-8, 6, 2), N(-4, 5, 1), N(-2, 4, 0), N(-1, 3, 0), N(0, 1, 0), N(1, 3, 0), N(2, 4, 0), N(3, 5, 1),
            N(5, 6, 2), N(9, 7, 4), Lo(-25, 7), Up(25, 7),
        ],
        _ => throw new ArgumentOutOfRangeException(nameof(number), number, "The standard Huffman tables are B.1 to B.15."),
    };

    /// <summary>A normal line: a range of <c>2^rangeLength</c> values starting at <paramref name="low"/>.</summary>
    private static Jbig2HuffmanTable.Line N(long low, int prefixLength, int rangeLength) =>
        new(low, prefixLength, rangeLength, Jbig2HuffmanTable.LineKind.Normal);

    /// <summary>The lower range line: the values at or below <paramref name="low"/>, counted downward with 32 range bits.</summary>
    private static Jbig2HuffmanTable.Line Lo(long low, int prefixLength) =>
        new(low, prefixLength, 32, Jbig2HuffmanTable.LineKind.Lower);

    /// <summary>The upper range line: the values from <paramref name="low"/> up, with 32 range bits.</summary>
    private static Jbig2HuffmanTable.Line Up(long low, int prefixLength) =>
        new(low, prefixLength, 32, Jbig2HuffmanTable.LineKind.Upper);

    /// <summary>The out-of-band line: no value and no range bits.</summary>
    private static Jbig2HuffmanTable.Line Oob(int prefixLength) =>
        new(0, prefixLength, 0, Jbig2HuffmanTable.LineKind.OutOfBand);
}
