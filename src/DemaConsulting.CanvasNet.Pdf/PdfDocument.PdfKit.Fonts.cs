using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Fonts;
using Kit = DemaConsulting.PdfKit;
using KitObjects = DemaConsulting.PdfKit.Objects;

namespace DemaConsulting.CanvasNet.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>The outline fonts built from PdfKit fonts, by reference identity (one per font of the render in progress, shared by every run; cleared when the render ends).</summary>
    private readonly Dictionary<object, KitFont> _kitFonts = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    ///     A PdfKit font prepared for outline painting: either the embedded program loaded into the
    ///     rasterizer's font model, or the substitute fonts of a non-embedded font. A font with neither (a Type 3
    ///     font, or a font that could not be loaded) paints no outlines.
    /// </summary>
    private sealed class KitFont
    {
        /// <summary>Gets the embedded font program, or <see langword="null"/> when the font has none (or is a Type 3 font).</summary>
        internal TrueTypeFont? Embedded { get; init; }

        /// <summary>
        ///     Gets a value indicating whether a glyph is found through the font's own glyph-name table keyed by
        ///     character code (a simple Type 1 / Type 1C font, whose program has no glyph ids PdfKit could report)
        ///     rather than by the glyph id PdfKit reports.
        /// </summary>
        internal bool GlyphByCode { get; init; }

        /// <summary>Gets the substitute fonts of a non-embedded font, resolved by Unicode code point.</summary>
        internal SubstituteFont? Substitute { get; init; }
    }

    /// <summary>
    ///     Resolves the outline font and glyph index PdfKit's glyph event refers to: the embedded program with
    ///     PdfKit's glyph id (or name), or a substitute font by the glyph's Unicode value.
    /// </summary>
    /// <param name="glyph">The glyph event.</param>
    /// <returns>The font (<see langword="null"/> when the glyph has no outline or its font cannot be loaded) and the glyph index within it.</returns>
    private (TrueTypeFont? Font, int GlyphIndex) ResolveKitGlyph(in Kit.PdfGlyphEvent glyph)
    {
        if (glyph.Font is null)
        {
            return (null, 0);
        }

        // The font is built once per document font. A font whose program cannot be loaded (malformed, an unsupported
        // container, or a symbolic font that is not embedded) is remembered as unusable, so its text is left out
        // without trying again for every glyph, and the page carries on
        if (!_kitFonts.TryGetValue(glyph.Font, out var font))
        {
            try
            {
                font = BuildKitFont(glyph.Font);
            }
            catch (Exception ex) when (IsReaderFailure(ex))
            {
                RecordSkipped("font", $"text in font '{glyph.Font.BaseFontName}' was not drawn", ex);
                font = new KitFont();
            }

            _kitFonts[glyph.Font] = font;
        }

        if (font.Embedded is { } embedded)
        {
            // PdfKit's glyph id (TrueType) wins; a composite CFF font has none, so its CID selects the glyph (through the
            // charset of a CID-keyed program, or as the glyph index itself otherwise)
            var index = font.GlyphByCode
                ? embedded.GetGlyphIndex(glyph.CharacterCode)
                : glyph.GlyphId ?? embedded.GetGlyphIndexForCid(glyph.Cid ?? 0);
            return (embedded, index >= 0 && index < embedded.GlyphCount ? index : 0);
        }

        if (font.Substitute is { } substitute)
        {
            var codePoint = string.IsNullOrEmpty(glyph.Unicode) ? 0 : char.ConvertToUtf32(glyph.Unicode, 0);
            return substitute.Resolve(codePoint);
        }

        return (null, 0);
    }

    /// <summary>Builds the outline font for a PdfKit font: loads the embedded program, or resolves substitute fonts.</summary>
    /// <param name="font">The PdfKit font.</param>
    /// <exception cref="InvalidDataException">The embedded program is malformed, or the font has no usable name.</exception>
    /// <exception cref="UnsupportedImageFeatureException">The embedded program or the substitution is unsupported.</exception>
    private KitFont BuildKitFont(Kit.PdfDocumentFont font)
    {
        if (font.Kind == Kit.PdfDocumentFontKind.Type3)
        {
            return new KitFont();
        }

        if (font.Program is { } program)
        {
            byte[] bytes;
            try
            {
                bytes = program.GetData(_kit);
            }
            catch (Kit.PdfException ex)
            {
                throw MapKitRenderException(ex);
            }

            return LoadKitProgram(font, program, bytes);
        }

        var descriptor = font.Descriptor?.Dictionary is { } dictionary ? ToCn(dictionary) : PdfObject.NullValue;
        var baseFont = font.BaseFontName
            ?? throw new InvalidDataException("Font dictionary is missing required /BaseFont.");
        return new KitFont
        {
            Substitute = new SubstituteFont
            {
                Fonts = ResolveFallbackFont(baseFont, descriptor),
                UseGlyphFallbackChain = baseFont is not ("Symbol" or "ZapfDingbats"),
            },
        };
    }

    /// <summary>Loads an embedded font program into the rasterizer's font model.</summary>
    private KitFont LoadKitProgram(Kit.PdfDocumentFont font, Kit.PdfFontProgram program, byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        if (program.Kind == Kit.PdfFontProgramKind.TrueType)
        {
            return new KitFont { Embedded = TrueTypeFont.Load(stream) };
        }

        // A simple Type 1 / Type 1C font has no cmap: the glyph is found by name through the font's own encoding.
        var byCode = !font.IsComposite;
        var names = byCode ? BuildKitGlyphNames(font) : EmptyCodepointToGlyphName;
        if (program.Kind == Kit.PdfFontProgramKind.Type1)
        {
            var dictionary = program.Stream is { } source ? ToCn(source) : PdfObject.NullValue;
            return new KitFont
            {
                Embedded = TrueTypeFont.LoadType1(
                    stream, RequireKitLength(dictionary, "Length1"), RequireKitLength(dictionary, "Length2"), names),
                GlyphByCode = byCode,
            };
        }

        return SniffFontFile3Shape(bytes) switch
        {
            FontFile3Shape.Sfnt => new KitFont { Embedded = TrueTypeFont.Load(stream) },
            FontFile3Shape.BareCff => new KitFont { Embedded = TrueTypeFont.LoadType1C(stream, names), GlyphByCode = byCode },
            _ => throw new UnsupportedImageFeatureException(
                "pdf-font-fontfile3-unrecognized-shape",
                "The embedded font program is neither a recognized SFNT container nor a structurally plausible bare CFF program."),
        };
    }

    /// <summary>Reads a Type 1 program's <c>/Length1</c>/<c>/Length2</c> from its stream dictionary.</summary>
    private int RequireKitLength(PdfObject stream, string key) =>
        stream.Get(key) is { } entry && Resolve(entry) is { Kind: PdfKind.Number } number
            ? (int)number.Number
            : throw new InvalidDataException($"The Type 1 font program is missing required /{key}.");

    /// <summary>Builds the character-code to glyph-name map of a simple font from PdfKit's encoding.</summary>
    private static Dictionary<int, string> BuildKitGlyphNames(Kit.PdfDocumentFont font)
    {
        var names = new Dictionary<int, string>();
        for (var code = 0; code < 256; code++)
        {
            if (font.GetGlyphName(code) is { Length: > 0 } name && name != ".notdef")
            {
                names[code] = name;
            }
        }

        return names;
    }
}
