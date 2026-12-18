using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.Serialization;

namespace DemaConsulting.CanvasNet.Viewer.Imaging;

/// <summary>
///     The size budgets of the SVG reader that a writer of the library keeps, so that every SVG it writes can be read back: the
///     characters that are not embedded image data (<see cref="SvgLimits.MaxDocumentCharacters"/>) and the characters of
///     embedded image data (<see cref="SvgLimits.MaxImageDataCharacters"/>), counted as the reader counts them.
/// </summary>
/// <remarks>
///     <para>
///         The reader charges the value of every attribute that is a <c>data:</c> URI (<see cref="SvgLimits.IsDataUri"/>) to
///         the image-data budget, and every other character of the document to the document budget. A model holds such a value
///         only as the <c>href</c> of an <c>image</c> (written as it was read) or an <c>feImage</c> (written trimmed), so a
///         writer counts those, and the rest of its text is what is left. The writer counts the characters of the text it
///         writes (UTF-16 units), which is never less than the characters the reader counts for the same text, so what passes
///         here passes there.
///     </para>
///     <para>The class is stateless and thread-safe.</para>
/// </remarks>
internal static class SvgReadBudget
{
    /// <summary>
    ///     Counts the characters of embedded image data a node writes.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The characters of its <c>href</c> as written when that is a <c>data:</c> URI; otherwise zero.</returns>
    public static long ImageDataCharacters(SvgNode node)
    {
        var written = node switch
        {
            SvgImage { Href: { } image } => image.Source,
            SvgFeImage { Href: { } filterImage } => filterImage.Raw,
            _ => null
        };
        return written is not null && SvgLimits.IsDataUri(written) ? written.Length : 0;
    }

    /// <summary>
    ///     Counts the characters of embedded image data in a document.
    /// </summary>
    /// <param name="document">The model.</param>
    /// <returns>The characters, as the reader would charge them to its image-data budget.</returns>
    public static long ImageDataCharacters(SvgDocument document)
    {
        long total = 0;
        var pending = new Stack<SvgNode>();
        pending.Push(document.Root);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            total += ImageDataCharacters(node);
            foreach (var child in node.GetChildren())
            {
                pending.Push(child);
            }
        }

        return total;
    }

    /// <summary>
    ///     Finds out whether a text with the given characters could be read back.
    /// </summary>
    /// <param name="textCharacters">The characters of the whole SVG text.</param>
    /// <param name="imageDataCharacters">The characters of it that are embedded image data.</param>
    /// <returns>
    ///     <see langword="null"/> when the reader accepts it; otherwise what is over, worded to follow "would have": more
    ///     characters than the document budget (not counting image data), or more image data than its budget.
    /// </returns>
    public static string? Violation(long textCharacters, long imageDataCharacters)
    {
        if (imageDataCharacters > SvgLimits.MaxImageDataCharacters)
        {
            return $"more than {SvgLimits.MaxImageDataCharacters} characters of embedded image data, which an SVG reader does not accept";
        }

        return textCharacters - imageDataCharacters > SvgLimits.MaxDocumentCharacters
            ? $"more than {SvgLimits.MaxDocumentCharacters} characters that are not embedded image data, which an SVG reader does not accept"
            : null;
    }
}
