using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using DemaConsulting.CanvasNet.Canvas;

namespace DemaConsulting.CanvasNet.Svg.Tests.ModelRenderer;

/// <summary>
///     Legacy golden baselines: a small set of documents rendered by <c>SvgCodec</c> (the element path) whose output
///     hashes were recorded from the code before the helpers were refactored for the model renderer, so a change that
///     alters both render paths identically (which the dual-path parity harness cannot see) is caught.
/// </summary>
/// <remarks>
///     Each hash covers the raster size, every pixel byte, the code and count of every hint, and every report of what is not
///     drawn. Each case also records the work counters of the render (work charged, budget rejections, effects surfaces and\n    ///     pixels allocated) as work:rejections:surfaces:pixels, recorded from <c>origin/main</c> (the pattern case from the review fix of the second part, which since then charges the tile and region surfaces of a pattern: 9638 units and no surface on <c>origin/main</c>), so that a refactor that changes the\n    ///     resource semantics of both paths identically is caught as well. The documents use no
///     system font (the text of the last cases uses the bundled fonts), so the hashes do not depend on the machine. The documents of the second part of the
///     port (patterns, clip paths and masks, markers, data URI images, and nested svg) were recorded from <c>origin/main</c>
///     before the effects, marker, pattern, and image helpers were refactored to take plain values. When a hash differs
///     after a deliberate change of the renderer's output, record the new value from the failure message and say why in
///     the commit.
/// </remarks>
public class SvgLegacyGoldenTests
{
    /// <summary>The SVG namespace declaration of an inline document.</summary>
    private const string Ns = "xmlns=\"http://www.w3.org/2000/svg\"";

    /// <summary>The documents, the recorded hash of the element path's output, and the recorded work counters for each.</summary>
    private static readonly (string Name, string Svg, string Hash, string Counters)[] Cases =
    [
        (
            "lengths-units",
            $"<svg {Ns} viewBox=\"0 0 100 100\"><rect x=\"1in\" y=\"0.5cm\" width=\"20mm\" height=\"12pt\" fill=\"teal\"/><rect x=\"5pc\" y=\"30\" width=\"10%\" height=\"15%\" fill=\"gold\" stroke=\"black\" stroke-width=\"2q\"/><circle cx=\"60\" cy=\"70\" r=\"10416.6666in\" fill=\"none\"/></svg>",
            "139B1D4EBE6550907B397F26721DBB3BB3416C99852DB0AE71F66548716AD6F9",
            "0:0:0:0"),
        (
            "strokes-dashes-caps-joins",
            $"<svg {Ns} viewBox=\"0 0 100 100\"><path d=\"M10 80 L40 20 L70 80 L90 30\" fill=\"none\" stroke=\"navy\" stroke-width=\"7\" stroke-linecap=\"round\" stroke-linejoin=\"bevel\" stroke-dasharray=\"9 4\" stroke-dashoffset=\"3\"/><polyline points=\"10,10 50,40 90,10\" fill=\"none\" stroke=\"crimson\" stroke-width=\"5\" stroke-miterlimit=\"2\" stroke-opacity=\"0.5\"/></svg>",
            "ADF8D45FBF08429874C1A4B99262B3E6672D201EB9D06459C21D4870C99B09ED",
            "0:0:0:0"),
        (
            "shapes-rounded-and-evenodd",
            $"<svg {Ns} viewBox=\"0 0 100 100\"><rect x=\"10\" y=\"10\" width=\"60\" height=\"40\" rx=\"8\" ry=\"4\" fill=\"#4682b4\" stroke=\"black\"/><ellipse cx=\"50\" cy=\"70\" rx=\"35\" ry=\"15\" fill=\"orange\" fill-opacity=\"0.6\"/><path d=\"M20 20 H80 V80 H20 Z M35 35 V65 H65 V35 Z\" fill=\"purple\" fill-rule=\"evenodd\" opacity=\"0.5\"/><path d=\"M10 90 A 30 20 30 1 1 60 90\" fill=\"none\" stroke=\"green\"/></svg>",
            "59DD392A68E6EFC1DE4259895F20F00D03AD2AB80E43E3EF3A1A4CA0FD9C93C0",
            "0:0:0:0"),
        (
            "gradients-linear-radial",
            $"<svg {Ns} viewBox=\"0 0 100 100\"><defs><linearGradient id=\"l\" x1=\"0\" y1=\"0\" x2=\"1\" y2=\"1\"><stop offset=\"0\" stop-color=\"red\"/><stop offset=\"1\" stop-color=\"blue\" stop-opacity=\"0.5\"/></linearGradient><radialGradient id=\"r\" cx=\"0.3\" cy=\"0.3\" r=\"0.6\" fx=\"0.2\" fy=\"0.2\" spreadMethod=\"reflect\" gradientTransform=\"rotate(20)\"><stop offset=\"0\" stop-color=\"yellow\"/><stop offset=\"1\" stop-color=\"green\"/></radialGradient></defs><rect width=\"60\" height=\"60\" fill=\"url(#l)\"/><circle cx=\"65\" cy=\"65\" r=\"30\" fill=\"url(#r)\" stroke=\"url(#l)\" stroke-width=\"4\"/></svg>",
            "1DA8869074861B10C54B546ED88A78E6565046C5D3DF688265CD23B786184F57",
            "0:0:0:0"),
        (
            "structure-use-symbol-transforms",
            $"<svg {Ns} viewBox=\"0 0 100 100\" preserveAspectRatio=\"xMaxYMin slice\" width=\"100\" height=\"60\"><defs><symbol id=\"s\" viewBox=\"0 0 20 10\"><rect width=\"20\" height=\"10\" fill=\"#ddd\"/><circle cx=\"10\" cy=\"5\" r=\"4\" fill=\"crimson\"/></symbol><g id=\"g\" fill=\"seagreen\"><rect width=\"10\" height=\"10\"/></g></defs><use href=\"#s\" x=\"5\" y=\"5\" width=\"60\" height=\"30\"/><use href=\"#g\" transform=\"translate(70 60) rotate(30) scale(2 1) skewX(10)\"/><g transform=\"matrix(1 0.2 -0.2 1 10 50)\" opacity=\"0.7\"><rect width=\"20\" height=\"20\" fill=\"blue\"/></g></svg>",
            "EDE870EE0846144E49CD399438906D4C110738736B801DF151EACEE9BF550F1A",
            "0:0:0:0"),
        (
            "hints-arrowhead",
            $"<svg {Ns} viewBox=\"0 0 100 100\"><line x1=\"10\" y1=\"50\" x2=\"80\" y2=\"50\" stroke=\"black\" stroke-width=\"2\"/><polygon points=\"80,44 92,50 80,56\" fill=\"black\"/></svg>",
            "A12C48A468421B5699B27C60C0632176C7A606D251AB7F140B67D0C872CDF8D9",
            "0:0:0:0"),
        (
            "patterns-units-transform-href",
            $"<svg {Ns} viewBox=\"0 0 100 100\"><defs><pattern id=\"a\" width=\"12\" height=\"12\" patternUnits=\"userSpaceOnUse\" patternTransform=\"rotate(20)\" href=\"#b\"/><pattern id=\"b\"><circle cx=\"5\" cy=\"5\" r=\"4\" fill=\"blue\"/><rect width=\"3\" height=\"3\" fill=\"red\"/></pattern><pattern id=\"c\" width=\"0.25\" height=\"0.25\" patternContentUnits=\"objectBoundingBox\" viewBox=\"0 0 10 10\" preserveAspectRatio=\"xMinYMin slice\"><rect width=\"6\" height=\"6\" fill=\"orange\"/></pattern></defs><rect width=\"100\" height=\"50\" fill=\"url(#a)\"/><circle cx=\"50\" cy=\"75\" r=\"22\" fill=\"url(#c)\" stroke=\"url(#a)\" stroke-width=\"6\"/></svg>",
            "167C6D0583E727A7C05A497F5AD085BDBF46D3E1DF92CE9113C8F92301F1A21A",
            "18682:0:9:18682"),
        (
            "clip-paths-and-masks-on-groups",
            $"<svg {Ns} viewBox=\"0 0 100 100\"><defs><clipPath id=\"c\"><circle cx=\"30\" cy=\"30\" r=\"25\"/><path clip-rule=\"evenodd\" d=\"M50 50 H95 V95 H50 Z M60 60 V85 H85 V60 Z\"/></clipPath><clipPath id=\"b\" clipPathUnits=\"objectBoundingBox\"><rect width=\"0.5\" height=\"1\"/></clipPath><linearGradient id=\"g\"><stop offset=\"0\" stop-color=\"white\"/><stop offset=\"1\" stop-color=\"black\"/></linearGradient><mask id=\"m\" maskUnits=\"userSpaceOnUse\" x=\"0\" y=\"0\" width=\"100\" height=\"100\"><rect width=\"100\" height=\"100\" fill=\"url(#g)\"/></mask></defs><g clip-path=\"url(#c)\" opacity=\"0.8\"><rect width=\"100\" height=\"100\" fill=\"tomato\"/></g><rect x=\"5\" y=\"60\" width=\"40\" height=\"30\" fill=\"navy\" clip-path=\"url(#b)\"/><g mask=\"url(#m)\"><rect x=\"50\" y=\"0\" width=\"50\" height=\"50\" fill=\"green\"/></g></svg>",
            "6863CEC2E88B0EE5E97C0A2E7535235DB1CA95F5084BAFFB7CD5D51D133AAD86",
            "39264:0:6:39264"),
        (
            "markers-orient-viewport-clip",
            $"<svg {Ns} viewBox=\"0 0 100 100\"><defs><marker id=\"a\" viewBox=\"0 0 10 10\" refX=\"9\" refY=\"5\" markerWidth=\"6\" markerHeight=\"6\" orient=\"auto-start-reverse\"><path d=\"M0 0 L10 5 L0 10 z\" fill=\"crimson\"/></marker><marker id=\"h\" markerUnits=\"userSpaceOnUse\" markerWidth=\"4\" markerHeight=\"4\" refX=\"2\" refY=\"2\" preserveAspectRatio=\"xMinYMin slice\" viewBox=\"0 0 8 4\"><rect x=\"-4\" y=\"-4\" width=\"16\" height=\"12\" fill=\"navy\"/></marker></defs><polyline points=\"10,80 30,20 60,70 90,15\" fill=\"none\" stroke=\"black\" stroke-width=\"2\" marker-start=\"url(#a)\" marker-mid=\"url(#h)\" marker-end=\"url(#a)\"/><polygon points=\"20,90 50,90 35,60\" fill=\"none\" stroke=\"black\" marker-end=\"url(#a)\"/></svg>",
            "D71A6F8C062EB20246A47E0CCD094E6AF2F14B174F110369DD091386787096CA",
            "100:0:4:100"),
        (
            "images-data-uri-placement",
            $"<svg {Ns} viewBox=\"0 0 100 100\"><image href=\"data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAQAAAAECAYAAACp8Z5+AAAAHUlEQVR42mP4z8DwH4SRIJoAlA8EDGCMIgDkMAAAXh4g4JEMckAAAAAASUVORK5CYII=\" x=\"10\" y=\"10\" width=\"40\" height=\"30\" preserveAspectRatio=\"xMaxYMid meet\"/><image href=\"data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAQAAAAECAYAAACp8Z5+AAAAHUlEQVR42mP4z8DwH4SRIJoAlA8EDGCMIgDkMAAAXh4g4JEMckAAAAAASUVORK5CYII=\" x=\"55\" y=\"10\" width=\"40\" height=\"40\" transform=\"rotate(15 75 30)\" image-rendering=\"pixelated\" opacity=\"0.8\"/></svg>",
            "86D16FF528AEAC151E95764D3E1EB032583D514DDD2DF439E8E45D58B93F4A8E",
            "3706:0:2:3474"),
        (
            "nested-svg-skipped-markers-hint",
            $"<svg {Ns} viewBox=\"0 0 100 100\"><defs><marker id=\"a\" markerWidth=\"4\" markerHeight=\"4\" refX=\"2\" refY=\"2\"><circle cx=\"2\" cy=\"2\" r=\"1\"/></marker></defs><svg x=\"0\" y=\"0\" width=\"50\" height=\"50\"><rect id=\"r\" width=\"50\" height=\"50\" fill=\"red\"/></svg><use href=\"#r\" x=\"50\" y=\"50\"/><line x1=\"10\" y1=\"50\" x2=\"40\" y2=\"50\" stroke=\"black\" stroke-width=\"2\" marker-start=\"url(#a)\"/><polygon points=\"40,44 52,50 40,56\" fill=\"black\"/></svg>",
            "ADDC876E186A030401BA13C24C4546750EE4716902ABEA3CDBF1FC9053595BF4",
            "0:0:0:0"),
        (
            "filters-blur-offset-flood-merge-region",
            $"<svg {Ns} viewBox=\"0 0 100 100\"><defs><filter id=\"a\" x=\"-0.2\" y=\"-0.2\" width=\"1.6\" height=\"1.6\"><feGaussianBlur stdDeviation=\"3 1.5\" in=\"SourceAlpha\" result=\"b\"/><feOffset in=\"b\" dx=\"6\" dy=\"5\" result=\"o\"/><feFlood flood-color=\"navy\" flood-opacity=\"0.5\" result=\"f\"/><feComposite in=\"f\" in2=\"o\" operator=\"in\" result=\"s\"/><feMerge><feMergeNode in=\"s\"/><feMergeNode in=\"SourceGraphic\"/></feMerge></filter></defs><g filter=\"url(#a)\"><rect x=\"15\" y=\"15\" width=\"40\" height=\"30\" fill=\"tomato\" stroke=\"black\" stroke-width=\"4\"/><circle cx=\"65\" cy=\"65\" r=\"18\" fill=\"lime\" fill-opacity=\"0.7\"/></g></svg>",
            "DFAE952567C37360D10595DE12FAFDC2710F42B7E3674078555A90F5B1BB9037",
            "88200:0:7:77175"),
        (
            "filters-composite-blend-color-matrix-transfer",
            $"<svg {Ns} viewBox=\"0 0 100 100\"><defs><filter id=\"a\"><feFlood flood-color=\"#3050ff\" result=\"b\"/><feBlend in=\"SourceGraphic\" in2=\"b\" mode=\"multiply\" result=\"m\"/><feColorMatrix in=\"m\" type=\"hueRotate\" values=\"60\" result=\"h\"/><feComponentTransfer in=\"h\"><feFuncR type=\"table\" tableValues=\"1 0.4 0\"/><feFuncG type=\"gamma\" amplitude=\"1\" exponent=\"1.5\" offset=\"0.05\"/><feFuncA type=\"linear\" slope=\"0.9\" intercept=\"0.05\"/></feComponentTransfer></filter><filter id=\"c\"><feFlood flood-color=\"yellow\" flood-opacity=\"0.6\" result=\"y\"/><feComposite in=\"SourceGraphic\" in2=\"y\" operator=\"arithmetic\" k1=\"0.3\" k2=\"0.7\" k3=\"0.4\" k4=\"0.02\"/></filter></defs><g filter=\"url(#a)\"><circle cx=\"30\" cy=\"30\" r=\"20\" fill=\"orange\"/></g><g filter=\"url(#c)\"><rect x=\"50\" y=\"50\" width=\"40\" height=\"40\" fill=\"crimson\"/></g></svg>",
            "39765ADB78C8418E79DD1CADACD81504EFB9861DBB7CF1C39962945BD6C0A0BF",
            "17672:0:8:17672"),
        (
            "filters-morphology-convolve-tile-subregion",
            $"<svg {Ns} viewBox=\"0 0 100 100\"><defs><filter id=\"m\"><feMorphology operator=\"dilate\" radius=\"2 1\"/></filter><filter id=\"k\"><feConvolveMatrix order=\"3\" kernelMatrix=\"0 -1 0 -1 5 -1 0 -1 0\" edgeMode=\"wrap\"/></filter><filter id=\"t\" primitiveUnits=\"userSpaceOnUse\"><feOffset x=\"10\" y=\"10\" width=\"20\" height=\"20\" result=\"r\"/><feTile in=\"r\"/></filter></defs><g filter=\"url(#m)\"><rect x=\"10\" y=\"10\" width=\"25\" height=\"25\"/></g><g filter=\"url(#k)\"><circle cx=\"70\" cy=\"25\" r=\"15\" fill=\"teal\"/></g><g filter=\"url(#t)\"><rect x=\"10\" y=\"60\" width=\"10\" height=\"10\" fill=\"red\"/><rect x=\"20\" y=\"70\" width=\"10\" height=\"10\" fill=\"blue\"/></g></svg>",
            "75E2FBB1B58C383B08BDDCDAC56A364B70559151D8FE9770C0A8AA9B407DAC02",
            "16946:0:8:6578"),
        (
            "filters-turbulence-displacement-lighting-drop-shadow",
            $"<svg {Ns} viewBox=\"0 0 100 100\"><defs><filter id=\"d\"><feTurbulence type=\"fractalNoise\" baseFrequency=\"0.05 0.08\" numOctaves=\"2\" seed=\"4\" result=\"n\"/><feDisplacementMap in=\"SourceGraphic\" in2=\"n\" scale=\"12\" xChannelSelector=\"R\" yChannelSelector=\"G\"/></filter><filter id=\"l\"><feDiffuseLighting surfaceScale=\"4\" diffuseConstant=\"1.1\" lighting-color=\"#ffd0a0\"><feSpotLight x=\"60\" y=\"20\" z=\"50\" pointsAtX=\"75\" pointsAtY=\"75\" pointsAtZ=\"0\" specularExponent=\"2\" limitingConeAngle=\"50\"/></feDiffuseLighting></filter><filter id=\"s\"><feDropShadow dx=\"3\" dy=\"3\" stdDeviation=\"2\" flood-color=\"gray\"/></filter></defs><g filter=\"url(#d)\"><rect x=\"5\" y=\"5\" width=\"40\" height=\"40\" fill=\"purple\"/></g><g filter=\"url(#l)\"><circle cx=\"75\" cy=\"30\" r=\"18\" fill=\"white\"/></g><g filter=\"url(#s)\"><rect x=\"15\" y=\"60\" width=\"30\" height=\"25\" fill=\"gold\"/></g></svg>",
            "D8E4F17607EE9D0BEBDA4F3B33C7664794ED32F6CC8A7C48444620207EA0F873",
            "14832:0:7:12528"),
        (
            "filters-image-clip-mask-nested-primitive-units",
            $"<svg {Ns} viewBox=\"0 0 100 100\"><defs><filter id=\"i\" primitiveUnits=\"objectBoundingBox\"><feImage href=\"data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAQAAAAECAYAAACp8Z5+AAAAHUlEQVR42mP4z8DwH4SRIJoAlA8EDGCMIgDkMAAAXh4g4JEMckAAAAAASUVORK5CYII=\" x=\"0.1\" y=\"0.1\" width=\"0.8\" height=\"0.8\"/><feGaussianBlur stdDeviation=\"0.02\"/></filter><filter id=\"b\"><feGaussianBlur stdDeviation=\"2\"/></filter><clipPath id=\"c\"><circle cx=\"70\" cy=\"70\" r=\"22\"/></clipPath></defs><rect x=\"5\" y=\"5\" width=\"40\" height=\"40\" filter=\"url(#i)\"/><g clip-path=\"url(#c)\" filter=\"url(#b)\"><rect x=\"45\" y=\"45\" width=\"50\" height=\"50\" fill=\"crimson\"/></g></svg>",
            "E761B344651B1E2786B87EC4834A98145D3E3F6CB5E9F5BAE859BFEAFF130354",
            "19424:0:7:19308"),
        (
            "text-layout-anchors-spans-spacing",
            $"<svg {Ns} viewBox=\"0 0 100 100\"><text x=\"50\" y=\"18\" font-size=\"12\" text-anchor=\"middle\" letter-spacing=\"1.5\">Centered <tspan fill=\"red\" font-weight=\"bold\">bold</tspan></text><text x=\"5\" y=\"40\" font-size=\"11\" dx=\"0 3 6\" dy=\"0 -2 2\">ABCDEF</text><text x=\"5\" y=\"62\" font-size=\"11\" word-spacing=\"6\" font-style=\"italic\" xml:space=\"preserve\">a   b c<tspan baseline-shift=\"super\" font-size=\"7\">2</tspan></text><text x=\"95\" y=\"85\" font-size=\"10\" text-anchor=\"end\" font-family=\"serif\" stroke=\"navy\" stroke-width=\"0.4\">Right</text></svg>",
            "564095600FF5BA5A81C0608922BA21738C63023B64866EAD819C8575B27FCBB0",
            "0:0:0:0"),
        (
            "text-fonts-sizes-and-font-relative-lengths",
            $"<svg {Ns} viewBox=\"0 0 100 100\" font-size=\"10\"><g font-family=\"monospace\" font-size=\"larger\"><text x=\"2\" y=\"15\">Mono</text><rect x=\"2em\" y=\"4ex\" width=\"3ch\" height=\"1em\" fill=\"teal\"/></g><text x=\"2\" y=\"60\" style=\"font: italic bold 14px serif\">Short</text><rect x=\"60\" y=\"60\" width=\"2rem\" height=\"1rem\" fill=\"orange\"/></svg>",
            "9642FCF163234CD3BDD8BE10C7679E64E08A5194F03BF50FEB75821DD0D6F233",
            "0:0:0:0"),
        (
            "text-reports-and-effects",
            $"<svg {Ns} viewBox=\"0 0 100 100\"><defs><clipPath id=\"c\"><text x=\"5\" y=\"40\" font-size=\"34\">AB</text></clipPath><filter id=\"f\"><feOffset dx=\"2\" dy=\"2\"/></filter><path id=\"p\" d=\"M5 90 L90 90\"/></defs><rect width=\"100\" height=\"50\" fill=\"red\" clip-path=\"url(#c)\"/><text x=\"5\" y=\"75\" font-size=\"14\" filter=\"url(#f)\" opacity=\"0.6\" rotate=\"5\" text-decoration=\"underline\">Fx<tspan fill=\"blue\">ts</tspan></text><text font-size=\"8\"><textPath href=\"#p\">Path</textPath></text></svg>",
            "B26B067DD6392EF690BD20835AA40126CD51A5DF003B08D09A697F6D222975DE",
            "9996:0:4:9996"),
        (
            "filters-cumulative-budget-declined",
            $"<svg {Ns} viewBox=\"0 0 100 100\"><defs><filter id=\"f\">{string.Concat(Enumerable.Repeat("<feOffset dx=\"1\"/>", 300))}</filter></defs>{string.Concat(Enumerable.Repeat("<rect width=\"100\" height=\"100\" fill=\"red\" filter=\"url(#f)\"/>", 15))}</svg>",
            "7F0A82F7AB1F3DDFB49373B832A8D3170114DCB8EEDC5278746DC10992897EE8",
            "48603072:3:3612:48603072")
    ];

    /// <summary>Gets the names of the golden cases, one test row each.</summary>
    /// <returns>The theory rows.</returns>
    public static TheoryData<string> CaseNames()
    {
        var data = new TheoryData<string>();
        foreach (var (name, _, _, _) in Cases)
        {
            data.Add(name);
        }

        return data;
    }

    /// <summary>
    ///     Proves that the element path still renders each baseline document to exactly the recorded output, which
    ///     pins the shared helpers (length, stroke, shape, gradient, structure, and hint code) to their behavior before
    ///     the model renderer was added; the filter and text cases were recorded from the code before the filter and text
    ///     helpers were refactored.
    /// </summary>
    /// <param name="name">The name of the baseline document.</param>
    [Theory]
    [MemberData(nameof(CaseNames))]
    public void SvgCodec_LegacyBaseline_RendersTheRecordedOutput(string name)
    {
        // Arrange
        var (_, svg, expected, expectedCounters) = Cases.Single(c => c.Name == name);
        var hints = new List<SvgHint>();
        var reports = new List<SvgUnsupportedFeature>();
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(svg));

        // Act
        var work = new SvgCodec.RenderDiagnostics();
        using var surface = SvgCodec.LoadWithDiagnostics(stream, 128, 96, new SvgLoadOptions { UseSystemFonts = false, HintHandler = hints.Add, UnsupportedFeatureHandler = reports.Add }, work);
        var actual = Hash(surface, hints, reports);
        var counters = string.Create(CultureInfo.InvariantCulture, $"{work.WorkCharged}:{work.BudgetRejections}:{work.EffectSurfacesAllocated}:{work.EffectPixelsAllocated}");

        // Assert
        Assert.True(expected == actual, $"{name}: recorded {expected} but rendered {actual}.");
        Assert.True(expectedCounters == counters, $"{name}: recorded work counters {expectedCounters} but rendered {counters}.");
        Assert.True(name != "hints-arrowhead" || hints.Count > 0, "The arrowhead baseline must report a hint.");
    }

    /// <summary>Hashes a render: the size, every pixel byte, and the code and count of every hint.</summary>
    /// <param name="surface">The rendered surface.</param>
    /// <param name="hints">The hints reported.</param>
    /// <param name="reports">The reports of what is not drawn; none for a document that has no such content.</param>
    /// <returns>The SHA-256 as upper-case hexadecimal.</returns>
    private static string Hash(Surface surface, List<SvgHint> hints, List<SvgUnsupportedFeature> reports)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{surface.Width}x{surface.Height}")));
        for (var y = 0; y < surface.Height; y++)
        {
            hash.AppendData(surface.GetRowSpanBytes(y));
        }

        foreach (var hint in hints)
        {
            hash.AppendData(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"|{hint.Code}:{hint.Count}")));
        }

        foreach (var report in reports)
        {
            hash.AppendData(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"|{report.Code}:{report.Count}:{report.Message}")));
        }

        return Convert.ToHexString(hash.GetHashAndReset());
    }
}
