using System.Text;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.Svg;
using DemaConsulting.CanvasNet.Tests.TestSupport;
using DemaConsulting.Fonts;
using DemaConsulting.Fonts.Liberation;

namespace DemaConsulting.CanvasNet.Svg.Tests;

/// <summary>
///     System-level integration tests for SVG rasterization via the CanvasNet.Svg package.
///     Each test proves one <c>CanvasNetSvg-Lib-*</c> top-level requirement end-to-end through the
///     public <see cref="SvgCodec"/> API, complementing (never replacing) the unit-level
///     <c>SvgCodec_*</c> coverage in <see cref="SvgCodecTests"/>/<see cref="SvgFixtureTests"/>,
///     which exercises each feature's finer-grained behavioral variations.
/// </summary>
public class SvgSystemIntegrationTests
{
    /// <summary>
    ///     An <see cref="IImageResolver"/> that calls a delegate with what it was asked for.
    /// </summary>
    /// <param name="Handler">The delegate, given the link and the placement size in device pixels.</param>
    private sealed record RecordingResolver(Func<string, int, int, Surface?> Handler) : IImageResolver
    {
        /// <inheritdoc />
        public Surface? Resolve(string href, int pixelWidth, int pixelHeight)
        {
            return Handler(href, pixelWidth, pixelHeight);
        }
    }

    /// <summary>Wraps <paramref name="svg"/> as a UTF-8 stream for <see cref="SvgCodec"/> to read.</summary>
    private static MemoryStream ToStream(string svg) => new(Encoding.UTF8.GetBytes(svg));

    /// <summary>
    ///     Builds a minimal, well-formed synthetic font with a single mapped 50x50-unit square
    ///     glyph ('A' at codepoint 65, glyph index 1), a 100-unit advance width, and a 100-unit
    ///     em-square, for controlled, predictable text-layout assertions.
    /// </summary>
    private static TrueTypeFont BuildTestFont()
    {
        var square = SyntheticFontBuilder.SimpleGlyph(
        [
            [(0, 0, true), (50, 0, true), (50, 50, true), (0, 50, true)]
        ]);

        var cmap = SyntheticFontBuilder.CmapFormat4(3, 1, [(65, 1)]);

        var data = new SyntheticFontBuilder()
            .AddTable("head", SyntheticFontBuilder.Head(100, 0))
            .AddTable("maxp", SyntheticFontBuilder.Maxp(2))
            .AddTable("hhea", SyntheticFontBuilder.Hhea(100, 0, 0, 2))
            .AddTable("hmtx", SyntheticFontBuilder.Hmtx([0, 100]))
            .AddTable("loca", SyntheticFontBuilder.Loca([0, square.Length], longFormat: false))
            .AddTable("glyf", square)
            .AddTable("cmap", cmap)
            .Build();

        using var stream = new MemoryStream(data);
        return TrueTypeFont.Load(stream);
    }

    /// <summary>
    ///     Builds a synthetic font identical in structure to <see cref="BuildTestFont"/> except the
    ///     'A' glyph is a wider 80x50-unit square (x equals 0 to 80, rather than 0 to 50), giving
    ///     font-weight face-selection tests a distinguishable "which face actually rendered" pixel
    ///     signature - a wide-glyph-only region between local x equals 50 and 80 - representing a
    ///     registered "bold" face.
    /// </summary>
    private static TrueTypeFont BuildBoldTestFont()
    {
        var square = SyntheticFontBuilder.SimpleGlyph(
        [
            [(0, 0, true), (80, 0, true), (80, 50, true), (0, 50, true)]
        ]);

        var cmap = SyntheticFontBuilder.CmapFormat4(3, 1, [(65, 1)]);

        var data = new SyntheticFontBuilder()
            .AddTable("head", SyntheticFontBuilder.Head(100, 0))
            .AddTable("maxp", SyntheticFontBuilder.Maxp(2))
            .AddTable("hhea", SyntheticFontBuilder.Hhea(100, 0, 0, 2))
            .AddTable("hmtx", SyntheticFontBuilder.Hmtx([0, 100]))
            .AddTable("loca", SyntheticFontBuilder.Loca([0, square.Length], longFormat: false))
            .AddTable("glyf", square)
            .AddTable("cmap", cmap)
            .Build();

        using var stream = new MemoryStream(data);
        return TrueTypeFont.Load(stream);
    }

    /// <summary>Builds a solid-color <paramref name="width"/>x<paramref name="height"/> surface.</summary>
    private static Surface BuildSolidSurface(int width, int height, Rgba32 color)
    {
        var surface = new Surface(width, height);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                surface[x, y] = color;
            }
        }

        return surface;
    }

    /// <summary>Encodes <paramref name="surface"/> as a <c>data:image/png;base64,...</c> URI.</summary>
    private static string BuildPngDataUri(Surface surface)
    {
        using var pngStream = new MemoryStream();
        PngCodec.Save(surface, pngStream);
        return "data:image/png;base64," + Convert.ToBase64String(pngStream.ToArray());
    }

    /// <summary>
    ///     Proves that the system can rasterize an SVG document into a Surface through the public
    ///     API, producing the expected integrated pixel result for a shape filled with a solid
    ///     color. Unlike the BMP/PNG/TIFF/JPEG system-integration tests above, there is no "Save"
    ///     half to this round-trip: SvgCodec is decode/rasterize-only (see <c>SvgCodecTests</c>/
    ///     <c>SvgFixtureTests</c> for the full unit test coverage).
    /// </summary>
    [Fact]
    [Trait("Category", "Platform")]
    public void CanvasNetSvg_SystemIntegration_SvgLoad_ReturnsExpectedPixel()
    {
        // Arrange: a minimal SVG document with a viewBox matching the requested raster exactly,
        // containing one rectangle filled with a distinct, fully opaque color
        const string svg = "<svg viewBox='0 0 10 10'><rect x='0' y='0' width='10' height='10' fill='rgb(11,22,33)'/></svg>";
        using var stream = ToStream(svg);

        // Act: rasterize the document onto a new Surface through the public API
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert: the system produces the expected integrated rasterized pixel value
        Assert.Equal(new Rgba32(11, 22, 33, 255), surface[5, 5]);
    }

    /// <summary>
    ///     Proves that the system can rasterize an SVG document whose color comes entirely from a
    ///     <c>&lt;style&gt;</c> element's CSS class selector - rather than a plain presentation
    ///     attribute - through the public API, integrating the whole CSS engine (style-element
    ///     parsing, selector matching, and the cascade chokepoint) with the rest of the rendering
    ///     pipeline. See <c>SvgCodecTests</c>/<c>SvgFixtureTests</c> for the full unit test
    ///     coverage of individual selectors/combinators/precedence tiers.
    /// </summary>
    [Fact]
    public void CanvasNetSvg_SystemIntegration_SvgLoadWithCssStyleElement_ReturnsExpectedPixel()
    {
        // Arrange: a minimal SVG document whose only source of color is a stylesheet class rule -
        // the rect itself carries no fill attribute at all
        const string svg = "<svg viewBox='0 0 10 10'><style>.solid { fill: rgb(11,22,33); }</style>" +
                            "<rect x='0' y='0' width='10' height='10' class='solid'/></svg>";
        using var stream = ToStream(svg);

        // Act: rasterize the document onto a new Surface through the public API
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert: the system produces the expected integrated rasterized pixel value
        Assert.Equal(new Rgba32(11, 22, 33, 255), surface[5, 5]);
    }

    /// <summary>
    ///     Proves that the system rasterizes a marker referenced from a line element's
    ///     <c>marker-end</c> attribute, placing it at the line's end vertex, through the public
    ///     API. See <c>SvgCodecTests</c> for the full unit test coverage of marker orientation,
    ///     scale, and reference-cycle rejection.
    /// </summary>
    [Fact]
    public void CanvasNetSvg_SystemIntegration_SvgMarkerRendering_RendersMarkerAtLineEnd()
    {
        // Arrange: a horizontal line from (0,5) to (8,5); its marker-end places a 4x4
        // "userSpaceOnUse" red square anchored at (2,2) (refX/refY), so at the (8,5) end vertex
        // the square occupies (6,3)-(10,7)
        const string svg = """
            <svg viewBox='0 0 10 10'>
              <defs>
                <marker id='m' markerWidth='4' markerHeight='4' refX='2' refY='2' markerUnits='userSpaceOnUse'>
                  <rect x='0' y='0' width='4' height='4' fill='red'/>
                </marker>
              </defs>
              <line x1='0' y1='5' x2='8' y2='5' stroke='black' stroke-width='1' marker-end='url(#m)'/>
            </svg>
            """;

        // Act: rasterize the document onto a new Surface through the public API
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 10, 10);

        // Assert: the marker's red square is visible past the line's own x2=8 end point
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[9, 5]);
    }

    /// <summary>
    ///     Proves that the system rasterizes a filter chain (feFlood/feComposite/feGaussianBlur/
    ///     feMerge) referenced from a shape's <c>filter</c> attribute, through the public API. See
    ///     <c>SvgCodecTests</c> for the full unit test coverage of the individual filter
    ///     primitives.
    /// </summary>
    [Fact]
    public void CanvasNetSvg_SystemIntegration_SvgFilterRendering_AppliesFilterChainToShape()
    {
        // Arrange
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <filter id='f'>
                  <feFlood flood-color='orange' result='flood'/>
                  <feComposite in='flood' in2='SourceGraphic' operator='out' result='haloBase'/>
                  <feGaussianBlur in='haloBase' stdDeviation='2' result='halo'/>
                  <feMerge>
                    <feMergeNode in='halo'/>
                    <feMergeNode in='SourceGraphic'/>
                  </feMerge>
                </filter>
              </defs>
              <rect x='40' y='40' width='20' height='20' fill='green' filter='url(#f)'/>
            </svg>
            """;

        // Act: rasterize the document onto a new Surface through the public API
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the rect's own fill remains fully opaque and unaffected at its center
        Assert.Equal(new Rgba32(0, 128, 0, 255), surface[50, 50]);

        // Assert: just outside the rect's own edge (which a fill-only render would leave fully
        // transparent), a softened orange halo pixel is visible - proving the filter chain
        // actually ran end-to-end through the public API rather than being silently ignored
        Assert.Equal(new Rgba32(255, 161, 0, 19), surface[61, 50]);
    }

    /// <summary>
    ///     Proves that the system rasterizes a <c>clipPath</c> element referenced from a shape's
    ///     <c>clip-path</c> attribute, hard-clipping to the referenced shape, through the public
    ///     API. See <c>SvgCodecTests</c> for the full unit test coverage of clip/mask unit systems
    ///     and effect ordering.
    /// </summary>
    [Fact]
    public void CanvasNetSvg_SystemIntegration_SvgClipPathRendering_ClipsContentToReferencedShape()
    {
        // Arrange: a 60x60 red rect at (20,20)-(80,80), clipped by a circle centered at (50,50)
        // with radius 20 (i.e. covering (30,30)-(70,70))
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <clipPath id='c'>
                  <circle cx='50' cy='50' r='20'/>
                </clipPath>
              </defs>
              <rect x='20' y='20' width='60' height='60' fill='red' clip-path='url(#c)'/>
            </svg>
            """;

        // Act: rasterize the document onto a new Surface through the public API
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: inside the clip circle, the rect's own red fill is visible
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[50, 50]);
        // Assert: outside the clip circle but inside the rect's own bounds, nothing was painted
        Assert.Equal(0, surface[22, 22].A);
    }

    /// <summary>
    ///     Proves that the system tiles a <c>pattern</c> element referenced from a shape's
    ///     <c>fill</c> attribute across the shape's own bounding box, through the public API. See
    ///     <c>SvgCodecTests</c> for the full unit test coverage of pattern unit systems, href
    ///     inheritance, and resource safety.
    /// </summary>
    [Fact]
    public void CanvasNetSvg_SystemIntegration_SvgPatternRendering_TilesPatternAcrossShape()
    {
        // Arrange: a 60x60 bounding box (20,20)-(80,80); the pattern's own width/height (1,1) are
        // objectBoundingBox-interpreted (the default patternUnits), so exactly one tile spans the
        // whole bounding box; the content (44,44)-(56,56) is relative to the tile origin, the box corner, so it is at (64,64)
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <defs>
                <pattern id='p' width='1' height='1'>
                  <rect x='44' y='44' width='12' height='12' fill='rgb(0,255,0)'/>
                </pattern>
              </defs>
              <rect x='0' y='0' width='100' height='100' fill='rgb(255,0,0)'/>
              <rect x='20' y='20' width='60' height='60' fill='url(#p)'/>
            </svg>
            """;

        // Act: rasterize the document onto a new Surface through the public API
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the pattern's own tile content is visible inside the filled shape's bounding box
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[70, 70]);
    }

    /// <summary>
    ///     Proves that the system decodes and rasterizes an <c>image</c> element's base64-encoded
    ///     PNG data URI at the element's own placement rect, through the public API. See
    ///     <c>SvgCodecTests</c> for the full unit test coverage of other raster formats,
    ///     preserveAspectRatio, effects integration, and resource safety.
    /// </summary>
    [Fact]
    public void CanvasNetSvg_SystemIntegration_SvgImageRendering_RendersEmbeddedRasterImage()
    {
        // Arrange: a 2x2 solid blue PNG, placed at (20,20) with a 60x60 placement rect
        using var source = BuildSolidSurface(2, 2, new Rgba32(0, 0, 255, 255));
        var dataUri = BuildPngDataUri(source);
        var svg = $"""
            <svg viewBox='0 0 100 100'>
              <image href='{dataUri}' x='20' y='20' width='60' height='60' preserveAspectRatio='none'/>
            </svg>
            """;

        // Act: rasterize the document onto a new Surface through the public API
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the decoded blue pixel is visible inside the placement rect
        Assert.Equal(new Rgba32(0, 0, 255, 255), surface[50, 50]);
        // Assert: outside the placement rect, nothing was painted
        Assert.Equal(0, surface[10, 10].A);
    }

    /// <summary>
    ///     Proves that the system draws an external <c>image</c> reference through the opt-in
    ///     <see cref="SvgLoadOptions.ImageResolver"/> resolver of the public API, with the placement
    ///     size in device pixels, and that the resolver is the only way a reference is resolved.
    /// </summary>
    [Fact]
    public void CanvasNetSvg_SystemIntegration_SvgImageResolver_RendersResolvedImage()
    {
        // Arrange: an external reference placed at (20,20) with a 60x60 placement rect, drawn at twice the size
        const string svg = "<svg viewBox='0 0 100 100'><image href='diagram/part.png' x='20' y='20' width='60' height='60'/></svg>";
        (string Href, int Width, int Height)? seen = null;
        var options = new SvgLoadOptions
        {
            ImageResolver = new RecordingResolver((href, width, height) =>
            {
                seen = (href, width, height);
                return BuildSolidSurface(2, 2, new Rgba32(0, 0, 255, 255));
            })
        };

        // Act: once with the resolver and once without options
        using var stream = ToStream(svg);
        var resolved = SvgCodec.LoadWithFontFaces(stream, 200, 200, null, options);
        using var plainStream = ToStream(svg);
        var plain = SvgCodec.Load(plainStream, 200, 200);

        // Assert: the resolver saw the raw href and the device size, the picture is drawn, and without the
        // resolver the same document draws nothing
        Assert.Equal(("diagram/part.png", 120, 120), seen);
        Assert.Equal(new Rgba32(0, 0, 255, 255), resolved[100, 100]);
        Assert.Equal(0, plain[100, 100].A);
    }

    /// <summary>
    ///     Proves that the system fits a wide (landscape) <c>viewBox</c> into a square raster,
    ///     letterboxing with transparent bars above and below the centered content, through the
    ///     public API. See <c>SvgCodecTests</c> for the full unit test coverage of other
    ///     preserveAspectRatio align/meet-or-slice combinations.
    /// </summary>
    [Fact]
    public void CanvasNetSvg_SystemIntegration_SvgViewBoxFitting_LetterboxesWideViewBox()
    {
        // Arrange: 200x100 viewBox (2:1) into a 100x100 raster; scale equals 0.5, content
        // occupies y equals 25 to 75, leaving transparent bars above/below
        const string svg = "<svg viewBox='0 0 200 100'><rect x='0' y='0' width='200' height='100' fill='blue'/></svg>";

        // Act: rasterize the document onto a new Surface through the public API
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: content band is filled
        Assert.Equal(255, surface[50, 50].A);
        // Assert: top and bottom letterbox bars are transparent
        Assert.Equal(0, surface[50, 5].A);
        Assert.Equal(0, surface[50, 95].A);
    }

    /// <summary>
    ///     Proves that the system resolves a <c>rect</c>'s <c>width</c> percentage against the
    ///     current viewport width rather than rejecting it, through the public API. See
    ///     <c>SvgCodecTests</c> for the full per-attribute-family basis matrix coverage.
    /// </summary>
    [Fact]
    public void CanvasNetSvg_SystemIntegration_SvgPercentageGeometryResolution_ResolvesWidthPercentage()
    {
        // Arrange: width="50%" of a 100-wide viewBox resolves to width=50; the rect spans x=[0,50)
        const string svg = "<svg viewBox='0 0 100 100'><rect x='0' y='0' width='50%' height='10' fill='red'/></svg>";

        // Act: rasterize the document onto a new Surface through the public API
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the percentage-resolved width is honored
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[25, 5]);
        Assert.Equal(0, surface[75, 5].A);
    }

    /// <summary>
    ///     Proves that the system accepts CSS length units end to end through the public API - the
    ///     reported defect, a <c>font-size="10px"</c> text that used to be rejected as invalid
    ///     numeric data, now loads - and converts a unit-bearing length to user units
    ///     (<c>1in</c> is 96), including the root size reported by <see cref="SvgCodec.GetInfo(Stream)"/>.
    ///     See <c>SvgLengthUnitTests</c>/<c>SvgFontSizeTests</c> for the full unit matrix.
    /// </summary>
    [Fact]
    public void CanvasNetSvg_SystemIntegration_SvgLengthUnits_AcceptsFontSizePxAndConvertsInches()
    {
        // Arrange: a px font-size text (the reported case) and a 1in x 1in rect, in a 120x120 viewBox
        const string svg = "<svg viewBox='0 0 120 120'>" +
                            "<rect x='0' y='0' width='1in' height='1in' fill='red'/>" +
                            "<text x='100' y='118' font-family='TestFont' font-size='10px' fill='black'>A</text></svg>";
        var fonts = new Dictionary<string, TrueTypeFont> { ["TestFont"] = BuildTestFont() };

        // Act: rasterize through the public API (this threw "invalid numeric data" before)
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 120, 120, fonts);

        // Assert: the inch rect fills exactly 96x96 user units
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[95, 95]);
        Assert.Equal(0, surface[96, 50].A);
        Assert.Equal(0, surface[50, 96].A);

        // Assert: the 10px text rendered as a 5x5 square (half the font size) above the baseline
        Assert.Equal(255, surface[102, 115].A);
        Assert.Equal(0, surface[106, 115].A);

        // Assert: GetInfo converts a unit-bearing root size too
        using var infoStream = ToStream("<svg width='2in' height='1in'></svg>");
        var info = SvgCodec.GetInfo(infoStream);
        Assert.Equal(192, info.Width);
        Assert.Equal(96, info.Height);
    }

    /// <summary>
    ///     Proves that the system reports an SVG document's resolved <c>viewBox</c> dimensions via
    ///     the public <see cref="SvgCodec.GetInfo(Stream)"/> entry point. See <c>SvgCodecTests</c>
    ///     for the full unit test coverage of the width/height/CSS-default fallback chain.
    /// </summary>
    [Fact]
    public void CanvasNetSvg_SystemIntegration_SvgGetInfo_ReturnsViewBoxDimensions()
    {
        // Arrange
        const string svg = "<svg viewBox='0 0 40 20' width='999' height='999'></svg>";

        // Act: query the document's intrinsic size through the public API
        using var stream = ToStream(svg);
        var info = SvgCodec.GetInfo(stream);

        // Assert: the viewBox dimensions win over the width/height attributes
        Assert.Equal(40, info.Width);
        Assert.Equal(20, info.Height);
        Assert.Equal(4, info.Channels);
        Assert.True(info.HasAlpha);
    }

    /// <summary>
    ///     Proves that the system renders an SVG <c>text</c> element's characters as glyph
    ///     outlines from a caller-supplied font, through the public API. See
    ///     <c>SvgCodecTests</c>/<c>SvgFixtureTests</c> for the full unit test coverage of
    ///     text-anchor, kerning, and font-family fallback.
    /// </summary>
    [Fact]
    public void CanvasNetSvg_SystemIntegration_SvgTextRendering_RendersGlyphAtExpectedPosition()
    {
        // Arrange: font-size equals the font's em-square (100), so scale is 1:1; the square glyph
        // for 'A' should render spanning x equals 10 to 60, y equals 10 to 60 (baseline at y=60)
        const string svg = "<svg viewBox='0 0 100 100'><text x='10' y='60' font-family='TestFont' " +
                            "font-size='100' fill='black'>A</text></svg>";
        var fonts = new Dictionary<string, TrueTypeFont> { ["TestFont"] = BuildTestFont() };

        // Act: rasterize the document onto a new Surface through the public API
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100, fonts);

        // Assert: inside the glyph square
        Assert.Equal(255, surface[35, 35].A);
        // Assert: outside the glyph square (above baseline extent and off to the side)
        Assert.Equal(0, surface[5, 5].A);
    }

    /// <summary>
    ///     Proves that the system renders an SVG <c>text</c> element with a default font - never
    ///     silently dropping it - when the caller registers no font, and that
    ///     <see cref="SvgLoadOptions.UseSystemFonts"/> set to <see langword="false"/> renders the
    ///     bundled Liberation Sans, through the public API. See <c>SvgDefaultFontTests</c> for the full
    ///     unit test coverage of the resolution order.
    /// </summary>
    [Fact]
    public void CanvasNetSvg_SystemIntegration_SvgTextDefaultFonts_RendersTextWithoutRegisteredFonts()
    {
        // Arrange: generic and unknown families, and no caller-registered font at all
        const string svg = "<svg viewBox='0 0 200 60'><text x='5' y='45' font-size='40' fill='black' " +
                            "font-family='No Such Family 7f3a, sans-serif'>Hamburg</text></svg>";

        // Act: rasterize with the defaults and with installed-font lookup disabled
        using var defaultStream = ToStream(svg);
        var defaulted = SvgCodec.Load(defaultStream, 200, 60);
        using var deterministicStream = ToStream(svg);
        var deterministic = SvgCodec.Load(deterministicStream, 200, 60, null, new SvgLoadOptions { UseSystemFonts = false });

        // Assert: both rendered ink, and the deterministic rendering equals the one that registers
        // bundled Liberation Sans explicitly
        var fonts = new Dictionary<string, TrueTypeFont> { ["No Such Family 7f3a"] = TrueTypeFont.Load(LiberationFonts.SansRegular) };
        using var expectedStream = ToStream(svg);
        var expected = SvgCodec.Load(expectedStream, 200, 60, fonts);
        var inked = false;
        for (var y = 0; y < defaulted.Height && !inked; y++)
        {
            for (var x = 0; x < defaulted.Width; x++)
            {
                if (defaulted[x, y].A > 0)
                {
                    inked = true;
                    break;
                }
            }
        }

        Assert.True(inked);
        for (var y = 0; y < expected.Height; y++)
        {
            for (var x = 0; x < expected.Width; x++)
            {
                Assert.Equal(expected[x, y], deterministic[x, y]);
            }
        }
    }

    /// <summary>
    ///     Proves that the system selects the face of an SVG <c>text</c> by its <c>font-weight</c>, through the public API and
    ///     with no installed font: Montserrat at 300 and at 800 draws its Light and ExtraBold faces (the faces that the same
    ///     text draws when they are registered by the caller), <c>bolder</c> of 400 draws Bold, and 400 and 700 in the
    ///     bundled Liberation Sans draw its Regular and Bold faces. See <c>SvgFontWeightTests</c> for the unit coverage.
    /// </summary>
    [Fact]
    public void CanvasNetSvg_SystemIntegration_SvgFontWeight_SelectsFaceByWeight()
    {
        // Arrange: the text at the weights, the options that never consult installed fonts, and the oracle of a registered face
        var options = new SvgLoadOptions { UseSystemFonts = false };
        static string Svg(string family, string weight) =>
            $"<svg viewBox='0 0 200 60'><text x='5' y='45' font-size='40' fill='black' font-family='{family}' font-weight='{weight}'>Hamburg</text></svg>";

        Surface Draw(string family, string weight, IReadOnlyDictionary<string, IReadOnlyList<SvgFontFace>>? fonts = null)
        {
            using var stream = ToStream(Svg(family, weight));
            return SvgCodec.LoadWithFontFaces(stream, 200, 60, fonts, options);
        }

        Surface Registered(FontFace face) =>
            Draw("Ref", "400", new Dictionary<string, IReadOnlyList<SvgFontFace>> { ["Ref"] = [new SvgFontFace(TrueTypeFont.Load(face))] });

        static bool Same(Surface a, Surface b)
        {
            for (var y = 0; y < a.Height; y++)
            {
                for (var x = 0; x < a.Width; x++)
                {
                    if (a[x, y] != b[x, y])
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        // Act
        var light = Draw("Montserrat", "300");
        var extraBold = Draw("Montserrat", "800");
        var regular = Draw("Montserrat", "400");

        // Assert: the Light and ExtraBold faces of Montserrat, distinct from Regular
        Assert.True(Same(Registered(DemaConsulting.Fonts.Montserrat.MontserratFonts.Light), light));
        Assert.True(Same(Registered(DemaConsulting.Fonts.Montserrat.MontserratFonts.ExtraBold), extraBold));
        Assert.True(Same(Registered(DemaConsulting.Fonts.Montserrat.MontserratFonts.Regular), regular));
        Assert.False(Same(light, regular));
        Assert.False(Same(extraBold, regular));

        // Assert: 400 and 700 in Liberation Sans are its Regular and Bold faces, as before
        Assert.True(Same(Registered(LiberationFonts.SansRegular), Draw("sans-serif", "400")));
        Assert.True(Same(Registered(LiberationFonts.SansBold), Draw("sans-serif", "700")));
    }

    /// <summary>
    ///     Proves that the system selects a registered bold face over a registered normal face for
    ///     a text element with <c>font-weight="bold"</c>, through the public
    ///     <see cref="SvgCodec.LoadWithFontFaces(Stream, int, int, IReadOnlyDictionary{string, IReadOnlyList{SvgFontFace}}?)"/>
    ///     entry point. See <c>SvgCodecTests</c> for the full unit test coverage of font-style
    ///     matching and legacy single-font-per-family compatibility.
    /// </summary>
    [Fact]
    public void CanvasNetSvg_SystemIntegration_SvgFontWeightStyleMatching_SelectsBoldFaceOverNormalFace()
    {
        // Arrange: font-size equals the shared 100-unit em-square, so scale is 1:1. The narrow
        // face fills canvas x equals 10 to 60; the wide face fills canvas x equals 10 to 90 - x
        // equals 75 is filled only by the wide (bold) face.
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <text x='10' y='60' font-family='TestFont' font-size='100' font-weight='bold' fill='black'>A</text>
              <text x='10' y='95' font-family='TestFont' font-size='100' fill='black'>A</text>
            </svg>
            """;
        var faces = new Dictionary<string, IReadOnlyList<SvgFontFace>>
        {
            ["TestFont"] =
            [
                new SvgFontFace(BuildTestFont(), Weight: 400),
                new SvgFontFace(BuildBoldTestFont(), Weight: 700)
            ]
        };

        // Act: rasterize the document onto a new Surface through the public API
        using var stream = ToStream(svg);
        var surface = SvgCodec.LoadWithFontFaces(stream, 100, 100, faces);

        // Assert: the font-weight="bold" text selected the wide face
        Assert.Equal(255, surface[75, 35].A);
        // Assert: the sibling text with no font-weight still selected the narrow face
        Assert.Equal(0, surface[75, 70].A);
    }

    /// <summary>
    ///     Proves that the system rejects a null stream argument to
    ///     <see cref="SvgCodec.Load(Stream, int, int, IReadOnlyDictionary{string, TrueTypeFont}?)"/>
    ///     with <see cref="ArgumentNullException"/> through the public API. See
    ///     <c>SvgCodecTests</c> for the full unit test coverage of the other null-argument
    ///     variants (null path, GetInfo overloads).
    /// </summary>
    [Fact]
    public void CanvasNetSvg_SystemIntegration_SvgValidationNull_NullStreamThrowsArgumentNullException()
    {
        // Arrange, Act & Assert: passing a null stream through the public API is rejected
        Assert.Throws<ArgumentNullException>(() => SvgCodec.Load((Stream)null!, 10, 10));
    }

    /// <summary>
    ///     Proves that the system rejects an empty path argument to
    ///     <see cref="SvgCodec.Load(string, int, int, IReadOnlyDictionary{string, TrueTypeFont}?)"/>
    ///     with <see cref="ArgumentException"/> through the public API. See
    ///     <c>SvgCodecTests</c> for the full unit test coverage of the whitespace-only variant.
    /// </summary>
    [Fact]
    public void CanvasNetSvg_SystemIntegration_SvgValidationEmptyPath_EmptyPathThrowsArgumentException()
    {
        // Arrange, Act & Assert: passing an empty path through the public API is rejected
        Assert.Throws<ArgumentException>(() => SvgCodec.Load(string.Empty, 10, 10));
    }

    /// <summary>
    ///     Proves that the system rejects malformed (non-well-formed) SVG XML with
    ///     <see cref="InvalidDataException"/> through the public API. See <c>SvgCodecTests</c> for
    ///     the full unit test coverage of the other malformed-input variants (viewBox, transform,
    ///     path data).
    /// </summary>
    [Fact]
    public void CanvasNetSvg_SystemIntegration_SvgUnsupportedFormatValidation_MalformedXmlThrowsInvalidDataException()
    {
        // Arrange: an unclosed root element - not well-formed XML
        const string svg = "<svg viewBox='0 0 100 100'";

        // Act & Assert: the malformed document is rejected through the public API
        using var stream = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream, 100, 100));
    }

    /// <summary>
    ///     Proves that the system rejects an SVG document containing a DOCTYPE declaration with
    ///     <see cref="InvalidDataException"/> through the public API, defending against XXE
    ///     injection. See <c>SvgCodecTests</c> for the full unit test coverage of the external
    ///     entity variant and the <c>GetInfo</c> path.
    /// </summary>
    [Fact]
    public void CanvasNetSvg_SystemIntegration_SvgXxeHardening_DoctypeDeclarationThrowsInvalidDataException()
    {
        // Arrange: a well-formed document that is otherwise entirely valid, except for a DOCTYPE
        // declaration
        const string svg = "<!DOCTYPE svg [<!ENTITY foo \"bar\">]><svg viewBox='0 0 100 100'></svg>";

        // Act & Assert: the DOCTYPE-bearing document is rejected through the public API
        using var stream = ToStream(svg);
        Assert.Throws<InvalidDataException>(() => SvgCodec.Load(stream, 100, 100));
    }

    /// <summary>
    ///     Proves that the system silently skips well-formed but out-of-scope SVG constructs,
    ///     continuing to render the rest of the document, through the public API. See
    ///     <c>SvgCodecTests</c> for the full unit test coverage of individual unsupported
    ///     construct kinds.
    /// </summary>
    [Fact]
    public void CanvasNetSvg_SystemIntegration_SvgTolerateUnsupportedConstructs_StillRendersRestOfDocument()
    {
        // Arrange: a nested inner <svg> element is drawn in its viewport; the plain rect after it
        // should still render
        const string svg = """
            <svg viewBox='0 0 100 100'>
              <svg x='0' y='0' width='10' height='10'><rect width='10' height='10' fill='yellow'/></svg>
              <rect x='10' y='10' width='30' height='30' fill='black'/>
            </svg>
            """;

        // Act: rasterize the document onto a new Surface through the public API
        using var stream = ToStream(svg);
        var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: the plain rect after the unsupported construct still rendered
        Assert.Equal(255, surface[20, 20].A);
    }

    /// <summary>
    ///     Proves that the system rejects a null stream argument to <see cref="SvgCodec.GetInfo(Stream)"/>
    ///     with the same <see cref="ArgumentNullException"/> contract as
    ///     <see cref="SvgCodec.Load(Stream, int, int, IReadOnlyDictionary{string, TrueTypeFont}?)"/>,
    ///     through the public API. See <c>SvgCodecTests</c> for the full unit test coverage of the
    ///     other GetInfo validation variants.
    /// </summary>
    [Fact]
    public void CanvasNetSvg_SystemIntegration_SvgGetInfoValidation_NullStreamThrowsArgumentNullException()
    {
        // Arrange, Act & Assert: passing a null stream to GetInfo through the public API is
        // rejected exactly as Load rejects one
        Assert.Throws<ArgumentNullException>(() => SvgCodec.GetInfo((Stream)null!));
    }

    /// <summary>
    ///     Proves <c>CanvasNetSvg-Lib-SvgMarkerRendering</c> for a closed path end-to-end: the <c>marker-end</c> of a closed
    ///     triangle is drawn at its closing vertex (its first point), as browsers draw it, not at its last explicit point.
    /// </summary>
    [Fact]
    public void CanvasNetSvg_SystemIntegration_SvgMarkerRendering_ClosedPathEndsAtClosingVertex()
    {
        // Arrange: a closed triangle whose end marker is a red square centered on the vertex
        const string svg = """
            <svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 100 100'>
              <defs>
                <marker id='dot' markerWidth='8' markerHeight='8' refX='4' refY='4' markerUnits='userSpaceOnUse'>
                  <rect width='8' height='8' fill='#ff0000'/>
                </marker>
              </defs>
              <path d='M10,10 L90,10 L50,90 Z' fill='none' stroke='none' marker-end='url(#dot)'/>
            </svg>
            """;

        // Act
        using var stream = ToStream(svg);
        using var surface = SvgCodec.Load(stream, 100, 100);

        // Assert: red at the first point, nothing at the last explicit point
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[10, 10]);
        Assert.Equal(0, surface[50, 88].A);
    }

    /// <summary>
    ///     Proves <c>CanvasNetSvg-Lib-AuthoringHints</c> end-to-end: a filled triangle drawn by hand on the end of a
    ///     connector is reported once through <see cref="SvgLoadOptions.HintHandler"/> with the code
    ///     <see cref="SvgHint.ArrowheadShapeCode"/>, and the document still renders.
    /// </summary>
    [Fact]
    public void CanvasNetSvg_SystemIntegration_HintHandler_ReportsHandDrawnArrowhead()
    {
        // Arrange: a line with a hand-drawn head
        const string svg = """
            <svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 120 40'>
              <line x1='10' y1='20' x2='100' y2='20' stroke='#000000' stroke-width='2'/>
              <polygon points='100,20 90,15 90,25' fill='#000000'/>
            </svg>
            """;
        var hints = new List<SvgHint>();

        // Act
        using var stream = ToStream(svg);
        using var surface = SvgCodec.LoadWithFontFaces(stream, 120, 40, null, new SvgLoadOptions { HintHandler = hints.Add });

        // Assert: one hint, and the head is drawn
        var hint = Assert.Single(hints);
        Assert.Equal(SvgHint.ArrowheadShapeCode, hint.Code);
        Assert.Equal(1, hint.Count);
        Assert.Equal(255, surface[93, 20].A);
    }

    /// <summary>
    ///     Proves <c>CanvasNetSvg-Lib-SvgTextRendering</c> for styled text end-to-end: a <c>tspan</c> run is drawn in its
    ///     own color and size from where the run before it ends, and a <c>tspan</c> with an absolute position starts a
    ///     new chunk there.
    /// </summary>
    [Fact]
    public void CanvasNetSvg_SystemIntegration_TspanRuns_DrawStyledAndPositionedText()
    {
        // Arrange: the square test font (a glyph is a S/2 square that advances S)
        const string svg = """
            <svg xmlns='http://www.w3.org/2000/svg' width='200' height='100' font-family='TestFont' font-size='20'>
              <text x='10' y='50'>A<tspan fill='#ff0000' font-size='40'>A</tspan><tspan x='150' y='90'>A</tspan></text>
            </svg>
            """;

        // Act
        using var surface = SvgLengthTestSupport.Render(svg, 200, 100);

        // Assert: black 10 px glyph at 10, red 20 px glyph at 30, the third chunk at 150 on the lower baseline, and no
        // glyph at 50, where one flat run would have put the third one
        Assert.Equal(new Rgba32(0, 0, 0, 255), surface[15, 45]);
        Assert.Equal(new Rgba32(255, 0, 0, 255), surface[40, 35]);
        Assert.Equal(255, surface[155, 85].A);
        Assert.Equal(0, surface[55, 45].A);
    }

    /// <summary>
    ///     Proves <c>CanvasNetSvg-Lib-UnsupportedFeatureReports</c> end-to-end: a text on a <c>textPath</c> is reported
    ///     once through <see cref="SvgLoadOptions.UnsupportedFeatureHandler"/> as
    ///     <see cref="SvgUnsupportedFeature.TextNotDrawnCode"/>, and the rest of the document still renders.
    /// </summary>
    [Fact]
    public void CanvasNetSvg_SystemIntegration_UnsupportedFeatureHandler_ReportsTextThatIsNotDrawn()
    {
        // Arrange
        const string svg = """
            <svg xmlns='http://www.w3.org/2000/svg' width='100' height='40'>
              <rect x='60' y='10' width='20' height='20' fill='#00ff00'/>
              <path id='p' d='M0 20 L100 20'/>
              <text><textPath href='#p'>On a path</textPath></text>
            </svg>
            """;
        var reports = new List<SvgUnsupportedFeature>();

        // Act
        using var stream = ToStream(svg);
        using var surface = SvgCodec.LoadWithFontFaces(stream, 100, 40, null, new SvgLoadOptions { UnsupportedFeatureHandler = reports.Add });

        // Assert
        var report = Assert.Single(reports);
        Assert.Equal(SvgUnsupportedFeature.TextNotDrawnCode, report.Code);
        Assert.Equal(1, report.Count);
        Assert.Equal(new Rgba32(0, 255, 0, 255), surface[70, 15]);
    }
}
