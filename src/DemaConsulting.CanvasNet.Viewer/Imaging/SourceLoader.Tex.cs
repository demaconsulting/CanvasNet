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
    ///     Reads the text of a source as UTF-8, at most one character more than a limit, so that a larger file is refused
    ///     by the library without being read whole.
    /// </summary>
    /// <param name="input">Where the bytes of the file come from.</param>
    /// <param name="maxCharacters">The text limit.</param>
    /// <returns>The text; longer than <paramref name="maxCharacters"/> when the file is.</returns>
    private static string ReadBounded(SourceInput input, int maxCharacters)
    {
        using var stream = input.Open();
        using var reader = new StreamReader(stream, new UTF8Encoding(false), true);
        var builder = new StringBuilder();
        var buffer = new char[4096];
        while (builder.Length <= maxCharacters)
        {
            var count = reader.Read(buffer, 0, (int)Math.Min(buffer.Length, (long)maxCharacters + 1 - builder.Length));
            if (count == 0)
            {
                break;
            }

            builder.Append(buffer, 0, count);
        }

        return builder.ToString();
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
