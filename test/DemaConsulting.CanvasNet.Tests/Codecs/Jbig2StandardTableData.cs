namespace DemaConsulting.CanvasNet.Tests.Codecs;

/// <summary>
///     The standard Huffman tables B.1 to B.15 of ITU-T T.88 Annex B with their prefix codes written out as the
///     standard tabulates them, so that the test-only encoder codes numbers with codes that do not come from the decoder's
///     canonical code assignment, and so that the decoder's assignment is checked against them line by line.
/// </summary>
/// <remarks>
///     The values were taken from the standard tables as implemented by pdf.js (Apache-2.0), a decoder independent of
///     <see cref="DemaConsulting.CanvasNet.Codecs.Jbig2Codec"/>; the line order is the standard's (normal lines, lower range,
///     upper range, out-of-band). Each line is (range low value, prefix length, range bits, prefix code, kind) with the kind
///     <c>N</c> normal, <c>L</c> lower range, <c>U</c> upper range, <c>O</c> out of band.
/// </remarks>
internal static class Jbig2StandardTableData
{
    /// <summary>Gets the lines of the standard table B.<paramref name="number"/>.</summary>
    /// <param name="number">The table number, 1 to 15.</param>
    /// <returns>The lines.</returns>
    internal static (long Low, int Prefix, int Range, int Code, char Kind)[] Table(int number) => Tables[number - 1];

    /// <summary>The tables, B.1 first.</summary>
    private static readonly (long Low, int Prefix, int Range, int Code, char Kind)[][] Tables =
    [
        // B.1
        [(0, 1, 4, 0x0, 'N'), (16, 2, 8, 0x2, 'N'), (272, 3, 16, 0x6, 'N'), (65808, 3, 32, 0x7, 'U')],
        // B.2
        [(0, 1, 0, 0x0, 'N'), (1, 2, 0, 0x2, 'N'), (2, 3, 0, 0x6, 'N'), (3, 4, 3, 0xe, 'N'), (11, 5, 6, 0x1e, 'N'), (75, 6, 32, 0x3e, 'U'), (0, 6, 0, 0x3f, 'O')],
        // B.3
        [(-256, 8, 8, 0xfe, 'N'), (0, 1, 0, 0x0, 'N'), (1, 2, 0, 0x2, 'N'), (2, 3, 0, 0x6, 'N'), (3, 4, 3, 0xe, 'N'), (11, 5, 6, 0x1e, 'N'), (-257, 8, 32, 0xff, 'L'), (75, 7, 32, 0x7e, 'U'), (0, 6, 0, 0x3e, 'O')],
        // B.4
        [(1, 1, 0, 0x0, 'N'), (2, 2, 0, 0x2, 'N'), (3, 3, 0, 0x6, 'N'), (4, 4, 3, 0xe, 'N'), (12, 5, 6, 0x1e, 'N'), (76, 5, 32, 0x1f, 'U')],
        // B.5
        [(-255, 7, 8, 0x7e, 'N'), (1, 1, 0, 0x0, 'N'), (2, 2, 0, 0x2, 'N'), (3, 3, 0, 0x6, 'N'), (4, 4, 3, 0xe, 'N'), (12, 5, 6, 0x1e, 'N'), (-256, 7, 32, 0x7f, 'L'), (76, 6, 32, 0x3e, 'U')],
        // B.6
        [(-2048, 5, 10, 0x1c, 'N'), (-1024, 4, 9, 0x8, 'N'), (-512, 4, 8, 0x9, 'N'), (-256, 4, 7, 0xa, 'N'), (-128, 5, 6, 0x1d, 'N'), (-64, 5, 5, 0x1e, 'N'), (-32, 4, 5, 0xb, 'N'), (0, 2, 7, 0x0, 'N'), (128, 3, 7, 0x2, 'N'), (256, 3, 8, 0x3, 'N'), (512, 4, 9, 0xc, 'N'), (1024, 4, 10, 0xd, 'N'), (-2049, 6, 32, 0x3e, 'L'), (2048, 6, 32, 0x3f, 'U')],
        // B.7
        [(-1024, 4, 9, 0x8, 'N'), (-512, 3, 8, 0x0, 'N'), (-256, 4, 7, 0x9, 'N'), (-128, 5, 6, 0x1a, 'N'), (-64, 5, 5, 0x1b, 'N'), (-32, 4, 5, 0xa, 'N'), (0, 4, 5, 0xb, 'N'), (32, 5, 5, 0x1c, 'N'), (64, 5, 6, 0x1d, 'N'), (128, 4, 7, 0xc, 'N'), (256, 3, 8, 0x1, 'N'), (512, 3, 9, 0x2, 'N'), (1024, 3, 10, 0x3, 'N'), (-1025, 5, 32, 0x1e, 'L'), (2048, 5, 32, 0x1f, 'U')],
        // B.8
        [(-15, 8, 3, 0xfc, 'N'), (-7, 9, 1, 0x1fc, 'N'), (-5, 8, 1, 0xfd, 'N'), (-3, 9, 0, 0x1fd, 'N'), (-2, 7, 0, 0x7c, 'N'), (-1, 4, 0, 0xa, 'N'), (0, 2, 1, 0x0, 'N'), (2, 5, 0, 0x1a, 'N'), (3, 6, 0, 0x3a, 'N'), (4, 3, 4, 0x4, 'N'), (20, 6, 1, 0x3b, 'N'), (22, 4, 4, 0xb, 'N'), (38, 4, 5, 0xc, 'N'), (70, 5, 6, 0x1b, 'N'), (134, 5, 7, 0x1c, 'N'), (262, 6, 7, 0x3c, 'N'), (390, 7, 8, 0x7d, 'N'), (646, 6, 10, 0x3d, 'N'), (-16, 9, 32, 0x1fe, 'L'), (1670, 9, 32, 0x1ff, 'U'), (0, 2, 0, 0x1, 'O')],
        // B.9
        [(-31, 8, 4, 0xfc, 'N'), (-15, 9, 2, 0x1fc, 'N'), (-11, 8, 2, 0xfd, 'N'), (-7, 9, 1, 0x1fd, 'N'), (-5, 7, 1, 0x7c, 'N'), (-3, 4, 1, 0xa, 'N'), (-1, 3, 1, 0x2, 'N'), (1, 3, 1, 0x3, 'N'), (3, 5, 1, 0x1a, 'N'), (5, 6, 1, 0x3a, 'N'), (7, 3, 5, 0x4, 'N'), (39, 6, 2, 0x3b, 'N'), (43, 4, 5, 0xb, 'N'), (75, 4, 6, 0xc, 'N'), (139, 5, 7, 0x1b, 'N'), (267, 5, 8, 0x1c, 'N'), (523, 6, 8, 0x3c, 'N'), (779, 7, 9, 0x7d, 'N'), (1291, 6, 11, 0x3d, 'N'), (-32, 9, 32, 0x1fe, 'L'), (3339, 9, 32, 0x1ff, 'U'), (0, 2, 0, 0x0, 'O')],
        // B.10
        [(-21, 7, 4, 0x7a, 'N'), (-5, 8, 0, 0xfc, 'N'), (-4, 7, 0, 0x7b, 'N'), (-3, 5, 0, 0x18, 'N'), (-2, 2, 2, 0x0, 'N'), (2, 5, 0, 0x19, 'N'), (3, 6, 0, 0x36, 'N'), (4, 7, 0, 0x7c, 'N'), (5, 8, 0, 0xfd, 'N'), (6, 2, 6, 0x1, 'N'), (70, 5, 5, 0x1a, 'N'), (102, 6, 5, 0x37, 'N'), (134, 6, 6, 0x38, 'N'), (198, 6, 7, 0x39, 'N'), (326, 6, 8, 0x3a, 'N'), (582, 6, 9, 0x3b, 'N'), (1094, 6, 10, 0x3c, 'N'), (2118, 7, 11, 0x7d, 'N'), (-22, 8, 32, 0xfe, 'L'), (4166, 8, 32, 0xff, 'U'), (0, 2, 0, 0x2, 'O')],
        // B.11
        [(1, 1, 0, 0x0, 'N'), (2, 2, 1, 0x2, 'N'), (4, 4, 0, 0xc, 'N'), (5, 4, 1, 0xd, 'N'), (7, 5, 1, 0x1c, 'N'), (9, 5, 2, 0x1d, 'N'), (13, 6, 2, 0x3c, 'N'), (17, 7, 2, 0x7a, 'N'), (21, 7, 3, 0x7b, 'N'), (29, 7, 4, 0x7c, 'N'), (45, 7, 5, 0x7d, 'N'), (77, 7, 6, 0x7e, 'N'), (141, 7, 32, 0x7f, 'U')],
        // B.12
        [(1, 1, 0, 0x0, 'N'), (2, 2, 0, 0x2, 'N'), (3, 3, 1, 0x6, 'N'), (5, 5, 0, 0x1c, 'N'), (6, 5, 1, 0x1d, 'N'), (8, 6, 1, 0x3c, 'N'), (10, 7, 0, 0x7a, 'N'), (11, 7, 1, 0x7b, 'N'), (13, 7, 2, 0x7c, 'N'), (17, 7, 3, 0x7d, 'N'), (25, 7, 4, 0x7e, 'N'), (41, 8, 5, 0xfe, 'N'), (73, 8, 32, 0xff, 'U')],
        // B.13
        [(1, 1, 0, 0x0, 'N'), (2, 3, 0, 0x4, 'N'), (3, 4, 0, 0xc, 'N'), (4, 5, 0, 0x1c, 'N'), (5, 4, 1, 0xd, 'N'), (7, 3, 3, 0x5, 'N'), (15, 6, 1, 0x3a, 'N'), (17, 6, 2, 0x3b, 'N'), (21, 6, 3, 0x3c, 'N'), (29, 6, 4, 0x3d, 'N'), (45, 6, 5, 0x3e, 'N'), (77, 7, 6, 0x7e, 'N'), (141, 7, 32, 0x7f, 'U')],
        // B.14
        [(-2, 3, 0, 0x4, 'N'), (-1, 3, 0, 0x5, 'N'), (0, 1, 0, 0x0, 'N'), (1, 3, 0, 0x6, 'N'), (2, 3, 0, 0x7, 'N')],
        // B.15
        [(-24, 7, 4, 0x7c, 'N'), (-8, 6, 2, 0x3c, 'N'), (-4, 5, 1, 0x1c, 'N'), (-2, 4, 0, 0xc, 'N'), (-1, 3, 0, 0x4, 'N'), (0, 1, 0, 0x0, 'N'), (1, 3, 0, 0x5, 'N'), (2, 4, 0, 0xd, 'N'), (3, 5, 1, 0x1d, 'N'), (5, 6, 2, 0x3d, 'N'), (9, 7, 4, 0x7d, 'N'), (-25, 7, 32, 0x7e, 'L'), (25, 7, 32, 0x7f, 'U')],
    ];
}
