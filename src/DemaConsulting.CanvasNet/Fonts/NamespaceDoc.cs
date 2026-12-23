namespace DemaConsulting.CanvasNet.Fonts;

/// <summary>
///     The <see cref="DemaConsulting.CanvasNet.Fonts"/> namespace provides SFNT font parsing
///     through <see cref="TrueTypeFont"/>: container/table-directory parsing, <c>cmap</c>
///     character-to-glyph mapping, glyph outline extraction into
///     <see cref="DemaConsulting.CanvasNet.Geometry.Path"/> from either TrueType
///     <c>glyf</c>/<c>loca</c> outlines (including composite glyphs) or CFF/OpenType (<c>CFF </c>,
///     <c>OTTO</c>-tagged) Type 2 charstring outlines, <c>hmtx</c>/<c>hhea</c> horizontal metrics,
///     and basic (<c>kern</c> format 0) pairwise kerning. TrueType Collection (<c>ttcf</c>)
///     containers holding one or more faces are also supported, with explicit face selection and
///     face-count querying, including the flex shortcuts (<c>hflex</c>/<c>flex</c>/
///     <c>hflex1</c>/<c>flex1</c>) and the deprecated 4-operand <c>seac</c>-style accent
///     composition form of <c>endchar</c>. CID-keyed CFF fonts (a Top DICT declaring the
///     <c>ROS</c> operator), a doubly-nested <c>seac</c>-style composition, and any Type 2
///     charstring operator outside the supported set are out of scope and are rejected with a
///     clear <see cref="System.IO.InvalidDataException"/> rather than silently mis-parsed.
///     <see cref="TrueTypeFont"/> depends only on the
///     <see cref="DemaConsulting.CanvasNet.Geometry"/> namespace: it produces vector geometry and
///     metrics, and has no notion of pixels, surfaces, or rasterization - callers combine its
///     output with their own point size and orientation before feeding it to
///     <see cref="DemaConsulting.CanvasNet.Drawing.PathFiller"/> or
///     <see cref="DemaConsulting.CanvasNet.Drawing.PathStroker"/>. CanvasNet only renders text: it does not
///     discover, select, or bundle fonts. Font files, font selection by CSS <c>font-family</c> list, installed-font
///     discovery, and the per-character fallback chain are provided by the DemaConsulting.Fonts packages
///     (<c>FontFace</c>, <c>FontFallbackChain</c>, <c>GlyphFallback</c>, <c>FontResolver</c>, and the Liberation and
///     Noto data packages), and <see cref="TrueTypeFont.Load(DemaConsulting.Fonts.FontFace)"/> turns one of their
///     faces into a <see cref="TrueTypeFont"/>. For math layout, the internal <see cref="MathTable"/> reader parses a
///     font's OpenType <c>MATH</c> table lazily, through the internal <see cref="TrueTypeFont.TryGetMathTable"/>, for
///     the MathML package.
/// </summary>
/// <remarks>
///     See <see cref="TrueTypeFont"/> for glyph outlines and metrics. To draw text, see
///     <see cref="DemaConsulting.CanvasNet.Rendering.TextRenderer"/> (it measures and draws with a
///     <see cref="TrueTypeFont"/>, taking a character the font lacks from the standard fallback chain of
///     DemaConsulting.Fonts) or fill <see cref="TrueTypeFont.GetGlyphOutline(int)"/> yourself with
///     <see cref="DemaConsulting.CanvasNet.Drawing.PathFiller"/>. A <see cref="TrueTypeFont"/> is not disposable and is
///     immutable; <see cref="TrueTypeFont.Load(DemaConsulting.Fonts.FontFace)"/> returns a shared instance while the
///     face stays in its bounded cache.
/// </remarks>
/// <example>
///     Load one of the Liberation faces of DemaConsulting.Fonts.Liberation:
///     <code language="csharp">
///     using DemaConsulting.CanvasNet.Fonts;
///     using DemaConsulting.Fonts.Liberation;
///
///     var font = TrueTypeFont.Load(LiberationFonts.SansBold);
///     Console.WriteLine(font.IsBold);
///     </code>
/// </example>
internal static class NamespaceDoc
{
}
