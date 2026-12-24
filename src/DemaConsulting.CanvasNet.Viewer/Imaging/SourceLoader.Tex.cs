using System.Text;
using DemaConsulting.CanvasNet.MathMl;

namespace DemaConsulting.CanvasNet.Viewer.Imaging;

/// <summary>
///     TeX math sources of <see cref="SourceLoader"/>: an equation written in TeX, in a file named <c>.tex</c>.
/// </summary>
/// <remarks>
///     <para>
///         A <c>.tex</c> file is an equation like a <c>.mml</c> file (the same kind, <see cref="SourceKind.MathMl"/>, and
///         the same size, display, scale, background, SVG, and error rules): its text is TeX math, read by
///         <see cref="MathMlDocument.ParseTex"/> into the same equation tree. The text may be wrapped in one pair of math
///         delimiters, which are not part of the equation: <c>$...$</c> and <c>\(...\)</c> give an inline equation,
///         <c>$$...$$</c> and <c>\[...\]</c> a block (display) equation. A text without delimiters is a block equation,
///         because a file of its own is a display equation; the <c>display=</c> fragment of the input overrides the
///         display mode of either.
///     </para>
///     <para>
///         The delimiters are replaced by spaces and not removed, so the line and the column of a syntax error are the
///         position in the file.
///     </para>
/// </remarks>
public static partial class SourceLoader
{
    /// <summary>
    ///     The file name extension of a TeX math source.
    /// </summary>
    private const string TexExtension = ".tex";

    /// <summary>
    ///     The bytes of a byte-order mark, which a file may start with and which is not part of its text.
    /// </summary>
    private const int ByteOrderMarkLength = 3;

    /// <summary>
    ///     The UTF-8 decoding of a TeX file: a byte that is not valid is an error, never the replacement character.
    /// </summary>
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>
    ///     Determines whether a source is a TeX math file by its name.
    /// </summary>
    /// <param name="name">The name of the source.</param>
    /// <returns><see langword="true"/> when the extension is <c>.tex</c> (any case).</returns>
    private static bool IsTexName(string name)
    {
        return name.EndsWith(TexExtension, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Parses an equation from the TeX math text of a source; the name of the source is the file name of the library's
    ///     locations.
    /// </summary>
    /// <param name="input">Where the bytes of the file come from.</param>
    /// <param name="limits">The resource limits of the equation, or <see langword="null"/> for <see cref="MathMlLimits.Default"/>.</param>
    /// <returns>The parsed equation.</returns>
    /// <exception cref="InvalidDataException">Thrown when the text is longer than the text limit of <paramref name="limits"/>.</exception>
    /// <exception cref="MathMlSyntaxException">Thrown when the text is not valid TeX math or exceeds a structural limit.</exception>
    private static MathMlDocument OpenTex(SourceInput input, MathMlLimits? limits)
    {
        var effective = limits ?? MathMlLimits.Default;
        var text = ReadBounded(input, effective.MaxTextSize);
        var (display, body) = StripMathDelimiters(text);
        return MathMlDocument.ParseTex(body, display, new MathMlOpenOptions { SourceName = input.Name, Limits = limits });
    }

    /// <summary>
    ///     Reads the text of a source as strict UTF-8, at most one character more than a limit, so that a larger file is
    ///     refused by the library without being read whole.
    /// </summary>
    /// <param name="input">Where the bytes of the file come from.</param>
    /// <param name="maxCharacters">The text limit.</param>
    /// <returns>The text without a byte-order mark; longer than <paramref name="maxCharacters"/> when the file is.</returns>
    /// <exception cref="MathMlSyntaxException">
    ///     Thrown, located at the first byte that is not valid UTF-8 (as the MathML reader reports it), when the file is
    ///     not valid UTF-8: a malformed byte is an error and never the replacement character.
    /// </exception>
    private static string ReadBounded(SourceInput input, int maxCharacters)
    {
        // A UTF-16 unit takes at most three bytes, so this many bytes hold more than the limit whatever the content
        var maxBytes = (3L * (maxCharacters + 1L)) + ByteOrderMarkLength;
        using var stream = input.Open();
        using var bytes = new MemoryStream();
        var buffer = new byte[4096];
        int count;
        while (bytes.Length < maxBytes
               && (count = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, maxBytes - bytes.Length))) > 0)
        {
            bytes.Write(buffer, 0, count);
        }

        // A file that was cut at the bound may end inside a character, which is no error; a whole file must not
        var cut = bytes.Length >= maxBytes;
        var data = bytes.GetBuffer().AsSpan(0, (int)bytes.Length);
        if (data.StartsWith<byte>([0xEF, 0xBB, 0xBF]))
        {
            data = data[3..];
        }

        var characters = new char[data.Length];
        try
        {
            var length = StrictUtf8.GetDecoder().GetChars(data, characters, flush: !cut);
            return new string(characters, 0, Math.Min(length, maxCharacters + 1));
        }
        catch (DecoderFallbackException ex)
        {
            // The position is the first byte that is not valid, counted in lines and in characters
            var before = data[..Math.Min(ex.Index, data.Length)];
            var lineStart = before.LastIndexOf((byte)'\n') + 1;
            var line = 1 + before.Count((byte)'\n');
            var column = 1 + Encoding.UTF8.GetCharCount(before[lineStart..]);
            throw new MathMlSyntaxException(
                MathMlDiagnosticCodes.SyntaxError,
                "the text is not valid UTF-8",
                new MathMlLocation(input.Name, line, column),
                "save the file with UTF-8 encoding");
        }
    }

    /// <summary>
    ///     Takes the math delimiters off a TeX math text and tells the display mode they stand for.
    /// </summary>
    /// <param name="text">The text of the file.</param>
    /// <returns>
    ///     The display mode (block when there are no delimiters, or <c>$$</c> or <c>\[</c>; inline for <c>$</c> or
    ///     <c>\(</c>) and the text with the delimiters replaced by spaces, so that every position stays where it was.
    /// </returns>
    internal static (MathMlDisplay Display, string Body) StripMathDelimiters(string text)
    {
        var start = 0;
        while (start < text.Length && char.IsWhiteSpace(text[start]))
        {
            start++;
        }

        var end = text.Length;
        while (end > start && char.IsWhiteSpace(text[end - 1]))
        {
            end--;
        }

        foreach (var (open, close, display) in Delimiters)
        {
            var length = end - start;
            if (length >= open.Length + close.Length
                && string.CompareOrdinal(text, start, open, 0, open.Length) == 0
                && string.CompareOrdinal(text, end - close.Length, close, 0, close.Length) == 0
                && !IsEscaped(text, end - close.Length, close))
            {
                var characters = text.ToCharArray();
                Array.Fill(characters, ' ', start, open.Length);
                Array.Fill(characters, ' ', end - close.Length, close.Length);
                return (display, new string(characters));
            }
        }

        return (MathMlDisplay.Block, text);
    }

    /// <summary>
    ///     The pairs of math delimiters, the longest first, with the display mode each stands for.
    /// </summary>
    private static readonly (string Open, string Close, MathMlDisplay Display)[] Delimiters =
    [
        ("$$", "$$", MathMlDisplay.Block),
        (@"\[", @"\]", MathMlDisplay.Block),
        (@"\(", @"\)", MathMlDisplay.Inline),
        ("$", "$", MathMlDisplay.Inline)
    ];

    /// <summary>
    ///     Determines whether a closing <c>$</c> is the escaped dollar sign <c>\$</c> and so no delimiter.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="position">The position of the closing delimiter.</param>
    /// <param name="close">The closing delimiter.</param>
    /// <returns><see langword="true"/> when an odd number of backslashes precedes a closing dollar sign.</returns>
    private static bool IsEscaped(string text, int position, string close)
    {
        if (close[0] != '$')
        {
            return false;
        }

        var slashes = 0;
        for (var i = position - 1; i >= 0 && text[i] == '\\'; i--)
        {
            slashes++;
        }

        return slashes % 2 == 1;
    }
}
