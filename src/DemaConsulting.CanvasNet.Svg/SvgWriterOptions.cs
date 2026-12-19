namespace DemaConsulting.CanvasNet.Svg;

/// <summary>Options for writing an SVG document: <c>SvgDocument.ToSvgString</c> and <c>SvgDocument.Save</c>.</summary>
/// <remarks>
///     The record is immutable and thread-safe; a call without options uses <see cref="Default"/>.
/// </remarks>
public sealed record SvgWriterOptions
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
