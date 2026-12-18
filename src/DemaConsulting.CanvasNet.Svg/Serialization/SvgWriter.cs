using System.Text;
using System.Xml;
using DemaConsulting.CanvasNet.Svg.Model;

namespace DemaConsulting.CanvasNet.Svg.Serialization;

/// <summary>Options of <see cref="SvgWriter"/>.</summary>
internal sealed record SvgWriterOptions
{
    /// <summary>Gets the options a call without options uses: compact output with <c>xlink:href</c>.</summary>
    public static SvgWriterOptions Default { get; } = new();

    /// <summary>
    ///     Gets a value indicating whether to indent the output with two spaces per level. Indentation is never
    ///     added inside <c>text</c>, whose white space is content. Default <see langword="false"/>.
    /// </summary>
    public bool Indent { get; init; }

    /// <summary>
    ///     Gets a value indicating whether <c>use</c>, <c>image</c>, and <c>feImage</c> write <c>xlink:href</c>
    ///     (widest consumer support) rather than the SVG 2 <c>href</c>. The reader accepts both. Default
    ///     <see langword="true"/>.
    /// </summary>
    public bool XlinkHref { get; init; } = true;
}

/// <summary>
///     Writes the typed model as standard SVG text with an <see cref="XmlWriter"/>.
/// </summary>
/// <remarks>
///     <para>
///         The output is deterministic: fixed attribute order per element (<c>id</c>, <c>class</c>, geometry,
///         <c>transform</c>, <c>xml:space</c>, presentation properties, conditions, position bindings), invariant
///         number formatting, canonical keyword and color spellings. The cascade is not written back: the
///         resolved style is emitted as presentation attributes, with no <c>style</c> attribute and no
///         <c>&lt;style&gt;</c> element. Round-trip fidelity is semantic, not textual: reading the output yields
///         an equal model, but not the original text. Omitted: the content of elements the model does not represent, and
///         deferred faults (the malformed attribute is not reproduced).
///     </para>
///     <para>
///         A document holding a non-finite number or a character XML cannot carry fails the write. The class is
///         stateless and thread-safe; a call writes to the stream it is given.
///     </para>
/// </remarks>
internal static class SvgWriter
{
    /// <summary>Writes <paramref name="document"/> as UTF-8 without a byte order mark or XML declaration.</summary>
    /// <param name="document">The document to write.</param>
    /// <param name="stream">The writable stream; it is left open.</param>
    /// <param name="options">The options, or <see langword="null"/> for <see cref="SvgWriterOptions.Default"/>.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="document"/> or <paramref name="stream"/> is null.</exception>
    /// <exception cref="InvalidOperationException">Thrown when a number in the document is not finite.</exception>
    /// <exception cref="ArgumentException">Thrown when a string holds a character that XML cannot represent.</exception>
    public static void Write(SvgDocument document, Stream stream, SvgWriterOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(stream);
        var settings = new XmlWriterSettings
        {
            OmitXmlDeclaration = true,
            Encoding = new UTF8Encoding(false),
            Indent = false,
            NewLineHandling = NewLineHandling.Replace,
            NewLineChars = "\n",
            CloseOutput = false,
        };
        using var xml = XmlWriter.Create(stream, settings);
        new SvgEmitter(xml, options ?? SvgWriterOptions.Default, document.Notes).WriteDocument(document.Root);
    }

    /// <summary>Writes <paramref name="document"/> to a string.</summary>
    /// <param name="document">The document to write.</param>
    /// <param name="options">The options, or <see langword="null"/> for <see cref="SvgWriterOptions.Default"/>.</param>
    /// <returns>The SVG text.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="document"/> is null.</exception>
    /// <exception cref="InvalidOperationException">Thrown when a number in the document is not finite.</exception>
    public static string WriteToString(SvgDocument document, SvgWriterOptions? options = null)
    {
        using var stream = new MemoryStream();
        Write(document, stream, options);
        return new UTF8Encoding(false).GetString(stream.ToArray());
    }
}
