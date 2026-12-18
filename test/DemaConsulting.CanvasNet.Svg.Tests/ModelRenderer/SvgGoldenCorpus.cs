using System.Globalization;

namespace DemaConsulting.CanvasNet.Svg.Tests.ModelRenderer;

/// <summary>One document of the golden corpus with the raster size it is rendered at.</summary>
/// <param name="Name">The unique name of the document.</param>
/// <param name="Svg">The document text.</param>
/// <param name="Width">The raster width.</param>
/// <param name="Height">The raster height.</param>
/// <param name="UseResolver">Whether the document is rendered with the <see cref="GoldenImageResolver"/> of the golden test.</param>
internal sealed record GoldenDocument(
    string Name,
    string Svg,
    int Width = SvgGoldenCorpus.DefaultWidth,
    int Height = SvgGoldenCorpus.DefaultHeight,
    bool UseResolver = false);

/// <summary>
///     The documents of the golden tests: the fixture files of the Svg test project, the inline documents
///     of the model round-trip corpus, focused documents for each ported feature area, documents for the compliance cases
///     of the verification document, and a generated matrix that crosses shapes, strokes, transforms, and viewports.
/// </summary>
/// <remarks>
///     The inline documents of <c>SvgCodecTests</c> are string literals inside test methods and cannot be enumerated at
///     run time; the focused and generated documents here exercise the same ported features directly instead.
/// </remarks>
internal static class SvgGoldenCorpus
{
    /// <summary>The raster width used when a document does not ask for another.</summary>
    public const int DefaultWidth = 128;

    /// <summary>The raster height used when a document does not ask for another.</summary>
    public const int DefaultHeight = 96;

    /// <summary>The SVG namespace declaration every inline document carries.</summary>
    private const string Ns = "xmlns=\"http://www.w3.org/2000/svg\"";

    /// <summary>Wraps a body in a root element with the given attributes.</summary>
    /// <param name="attributes">The attributes of the root, without the namespace.</param>
    /// <param name="body">The markup inside the root.</param>
    /// <returns>The document text.</returns>
    private static string Wrap(string attributes, string body) => $"<svg {Ns} {attributes}>{body}</svg>";

    /// <summary>Wraps a body in the standard 100 by 100 root.</summary>
    /// <param name="body">The markup inside the root.</param>
    /// <returns>The document text.</returns>
    private static string Std(string body) => Wrap("viewBox=\"0 0 100 100\" width=\"100\" height=\"100\"", body);

    /// <summary>Gets every document of the corpus: the baseline documents, fixtures, round-trip documents, focused documents, and the generated matrix.</summary>
    /// <returns>The documents in a stable order.</returns>
    public static IReadOnlyList<GoldenDocument> All()
    {
        var all = new List<GoldenDocument>();
        all.AddRange(SvgGoldenBaselineCorpus.Documents());
        all.AddRange(Fixtures());
        all.AddRange(RoundTripDocuments());
        all.AddRange(Focused());
        all.AddRange(SvgGoldenEffectsCorpus.Documents());
        all.AddRange(SvgGoldenTextCorpus.Documents());
        all.AddRange(SvgGoldenFilterCorpus.Documents());
        all.AddRange(Generated());
        return all;
    }

    /// <summary>Gets the fixture files of the test project.</summary>
    /// <returns>One document per fixture file.</returns>
    public static IEnumerable<GoldenDocument> Fixtures() =>
        Serialization.SvgModelTestSupport.FixtureNames()
            .Select(file => new GoldenDocument(
                "fixture:" + file,
                File.ReadAllText(Path.Join(Serialization.SvgModelTestSupport.FixtureDirectory, file))));

    /// <summary>Gets the inline documents of the model round-trip corpus.</summary>
    /// <returns>One document per entry.</returns>
    public static IEnumerable<GoldenDocument> RoundTripDocuments() =>
        Serialization.SvgModelCorpus.Documents.Select(pair => new GoldenDocument("roundtrip:" + pair.Key, pair.Value));

    /// <summary>Gets the documents that exercise one ported feature each, including the ones the renderer must reject.</summary>
    /// <returns>The focused documents.</returns>
    public static IEnumerable<GoldenDocument> Focused()
    {
        // ---- Viewport ----
        yield return Doc("viewport-no-size", $"<svg {Ns}><rect x=\"10\" y=\"10\" width=\"50\" height=\"30\" fill=\"teal\"/></svg>");
        yield return Doc("viewport-width-height-only", Wrap("width=\"80\" height=\"40\"", "<circle cx=\"40\" cy=\"20\" r=\"18\" fill=\"crimson\"/>"));
        yield return Doc("viewport-units-mm", Wrap("width=\"50mm\" height=\"30mm\"", "<rect width=\"100\" height=\"60\" fill=\"navy\"/>"));
        yield return Doc("viewport-percent-size-ignored", Wrap("width=\"100%\" height=\"100%\"", "<rect width=\"200\" height=\"100\" fill=\"gold\"/>"));
        yield return Doc("viewport-view-box-offset", Wrap("viewBox=\"-10 -10 60 60\"", "<rect x=\"-5\" y=\"-5\" width=\"30\" height=\"30\" fill=\"orange\"/>"));
        yield return Doc("viewport-root-fill-inherited", Wrap("viewBox=\"0 0 100 100\" fill=\"seagreen\" stroke=\"black\" stroke-width=\"3\"", "<rect x=\"20\" y=\"20\" width=\"60\" height=\"60\"/>"));
        yield return Doc("viewport-root-transform-ignored", Wrap("viewBox=\"0 0 100 100\" transform=\"translate(50 50)\"", "<rect width=\"40\" height=\"40\" fill=\"red\"/>"));
        yield return Doc("viewport-malformed-view-box-throws", Wrap("viewBox=\"0 0 100\"", "<rect width=\"10\" height=\"10\"/>"));
        yield return Doc("viewport-zero-view-box-throws", Wrap("viewBox=\"0 0 0 100\"", "<rect width=\"10\" height=\"10\"/>"));
        yield return Doc("viewport-empty-document", Std(string.Empty));

        // ---- Structure ----
        yield return Doc("structure-nested-groups", Std("<g fill=\"red\" opacity=\"0.5\"><g stroke=\"blue\" stroke-width=\"4\"><rect x=\"10\" y=\"10\" width=\"50\" height=\"50\"/><g opacity=\"0.5\"><circle cx=\"60\" cy=\"60\" r=\"25\"/></g></g></g>"));
        yield return Doc("structure-anchor-group", Std("<a href=\"https://example.com\" fill=\"purple\"><rect width=\"40\" height=\"40\"/></a>"));
        yield return Doc("structure-defs-not-drawn", Std("<defs><rect width=\"100\" height=\"100\" fill=\"red\"/></defs><circle cx=\"50\" cy=\"50\" r=\"20\"/>"));
        yield return Doc("structure-use-group", Std("<defs><g id=\"g\"><rect width=\"20\" height=\"20\" fill=\"red\"/><circle cx=\"30\" cy=\"10\" r=\"8\" fill=\"blue\"/></g></defs><use href=\"#g\" x=\"10\" y=\"10\"/><use href=\"#g\" x=\"40\" y=\"50\" fill=\"green\"/>"));
        yield return Doc("structure-use-transform-chain", Std("<defs><rect id=\"r\" width=\"20\" height=\"10\"/><use id=\"u\" href=\"#r\" x=\"5\"/></defs><use href=\"#u\" transform=\"rotate(30 50 50) translate(30 30)\" fill=\"maroon\"/>"));
        yield return Doc("structure-use-symbol-view-box", Std("<defs><symbol id=\"s\" viewBox=\"0 0 10 10\" width=\"30\" height=\"30\"><rect width=\"10\" height=\"10\" fill=\"red\"/><circle cx=\"5\" cy=\"5\" r=\"3\" fill=\"white\"/></symbol></defs><use href=\"#s\" x=\"10\" y=\"10\"/><use href=\"#s\" x=\"50\" y=\"50\" width=\"40\" height=\"20\"/>"));
        yield return Doc("structure-use-symbol-slice", Std("<defs><symbol id=\"s\" viewBox=\"0 0 10 20\" preserveAspectRatio=\"xMaxYMax slice\"><rect width=\"10\" height=\"20\" fill=\"teal\"/></symbol></defs><use href=\"#s\" width=\"50\" height=\"50\"/>"));
        yield return Doc("structure-use-symbol-no-view-box", Std("<defs><symbol id=\"s\"><rect width=\"10%\" height=\"10%\" fill=\"red\"/></symbol></defs><use href=\"#s\" width=\"50\" height=\"50\" x=\"20\" y=\"20\"/>"));
        yield return Doc("structure-use-symbol-bad-size", Std("<defs><symbol id=\"s\" viewBox=\"0 0 10 10\" width=\"0\" height=\"10\"><rect width=\"10\" height=\"10\"/></symbol></defs><use href=\"#s\" width=\"0\"/>"));
        yield return Doc("structure-symbol-in-place", Std("<symbol id=\"s\"><rect width=\"30\" height=\"30\" fill=\"orange\"/></symbol>"));
        yield return Doc("structure-use-dangling", Std("<use href=\"#nothing\"/><use/><use href=\"other.svg#x\"/>"));
        yield return Doc("structure-use-cycle-throws", Std("<g id=\"a\"><use href=\"#a\"/></g>"));
        yield return Doc("structure-use-xlink", $"<svg {Ns} xmlns:xlink=\"http://www.w3.org/1999/xlink\" viewBox=\"0 0 100 100\"><rect id=\"r\" width=\"10\" height=\"10\" fill=\"red\"/><use xlink:href=\"#r\" x=\"30\" y=\"30\"/></svg>");
        yield return Doc("structure-switch-fallback", Std("<switch><foreignObject width=\"10\" height=\"10\"/><g requiredExtensions=\"x\"><rect width=\"90\" height=\"90\" fill=\"red\"/></g><rect width=\"20\" height=\"20\" fill=\"lime\"/></switch>"));
        yield return Doc("structure-switch-empty", Std("<switch><foreignObject/></switch><rect width=\"10\" height=\"10\"/>"));
        yield return Doc("structure-switch-extensibility", Std("<switch><g requiredFeatures=\"http://www.w3.org/TR/SVG11/feature#Extensibility\"><rect width=\"90\" height=\"90\" fill=\"red\"/></g><circle cx=\"50\" cy=\"50\" r=\"30\" fill=\"blue\"/></switch>"));
        yield return Doc("structure-switch-skips-title", Std("<switch><title/><rect width=\"60\" height=\"60\" fill=\"red\"/></switch>"));
        yield return Doc("structure-switch-skips-title-desc-metadata", Std("<switch><title/><desc/><metadata/><rect width=\"60\" height=\"60\" fill=\"red\"/></switch>"));
        yield return Doc("structure-switch-skips-title-with-text", Std("<switch><title>Name</title><rect width=\"60\" height=\"60\" fill=\"red\"/></switch>"));
        yield return Doc("structure-switch-unknown-requires-extension", Std("<switch><mystery requiredExtensions=\"x\"/><rect width=\"60\" height=\"60\" fill=\"red\"/></switch>"));
        yield return Doc("structure-switch-unknown-extensibility", Std("<switch><mystery requiredFeatures=\"http://www.w3.org/TR/SVG11/feature#Extensibility\"/><rect width=\"60\" height=\"60\" fill=\"red\"/></switch>"));
        yield return Doc("structure-switch-unknown-without-condition-wins", Std("<switch><mystery/><rect width=\"60\" height=\"60\" fill=\"red\"/></switch>"));
        yield return Doc("structure-switch-unknown-system-language", Std("<switch><mystery systemLanguage=\"zz\"/><rect width=\"60\" height=\"60\" fill=\"red\"/></switch>"));
        yield return Doc("structure-switch-no-children", Std("<switch/><rect width=\"10\" height=\"10\" fill=\"red\"/>"));
        yield return Doc("structure-switch-all-children-fail", Std("<switch><foreignObject/><title/><rect requiredExtensions=\"x\" width=\"60\" height=\"60\" fill=\"red\"/><mystery requiredExtensions=\"y\"/></switch><circle cx=\"80\" cy=\"80\" r=\"10\" fill=\"blue\"/>"));
        yield return Doc("structure-switch-system-language-match", Std("<switch><rect systemLanguage=\"en\" width=\"60\" height=\"60\" fill=\"red\"/><rect width=\"60\" height=\"60\" fill=\"blue\"/></switch>"));
        yield return Doc("structure-switch-system-language-mismatch", Std("<switch><rect systemLanguage=\"zz\" width=\"60\" height=\"60\" fill=\"red\"/><rect width=\"60\" height=\"60\" fill=\"blue\"/></switch>"));
        yield return Doc("structure-switch-nested", Std("<switch><title/><switch><mystery requiredExtensions=\"x\"/><g requiredExtensions=\"y\"><rect width=\"90\" height=\"90\" fill=\"blue\"/></g><rect width=\"60\" height=\"60\" fill=\"red\"/></switch><rect width=\"90\" height=\"90\" fill=\"lime\"/></switch>"));
        yield return Doc("structure-switch-with-defs-first", Std("<switch><defs><rect id=\"r\" width=\"5\" height=\"5\"/></defs><title/><rect width=\"60\" height=\"60\" fill=\"red\"/></switch>"));
        yield return Doc("structure-unknown-element-no-text", Std("<mystery><rect width=\"50\" height=\"50\"/></mystery><rect x=\"60\" width=\"20\" height=\"20\"/>"));
        yield return Doc("structure-defs-malformed-unreferenced", Std("<defs><rect id=\"bad\" x=\"oops\" width=\"5\" height=\"5\"/><path id=\"p\" d=\"X\"/></defs><rect width=\"10\" height=\"10\"/>"));
        yield return Doc("structure-defs-malformed-referenced-throws", Std("<defs><rect id=\"bad\" x=\"oops\" width=\"5\" height=\"5\"/></defs><use href=\"#bad\"/>"));

        // ---- Transforms ----
        yield return Doc("transform-translate-scale", Std("<rect width=\"20\" height=\"20\" transform=\"translate(10 20) scale(2 1.5)\" fill=\"red\"/>"));
        yield return Doc("transform-rotate-center", Std("<rect x=\"30\" y=\"30\" width=\"40\" height=\"20\" transform=\"rotate(45 50 40)\" fill=\"red\"/>"));
        yield return Doc("transform-rotate-origin", Std("<rect x=\"20\" y=\"0\" width=\"40\" height=\"20\" transform=\"rotate(30)\" fill=\"red\"/>"));
        yield return Doc("transform-skew", Std("<rect x=\"10\" y=\"10\" width=\"30\" height=\"30\" transform=\"skewX(20) skewY(10)\" fill=\"red\"/>"));
        yield return Doc("transform-matrix", Std("<rect width=\"20\" height=\"20\" transform=\"matrix(1 0.2 -0.3 1 30 20)\" fill=\"red\"/>"));
        yield return Doc("transform-nested", Std("<g transform=\"translate(50 50)\"><g transform=\"rotate(90)\"><g transform=\"scale(0.5)\"><rect width=\"60\" height=\"30\" fill=\"blue\"/></g></g></g>"));
        yield return Doc("transform-list-comma", Std("<rect width=\"10\" height=\"10\" transform=\"translate(10,10),scale(3)\" fill=\"red\"/>"));
        yield return Doc("transform-malformed-throws", Std("<rect width=\"10\" height=\"10\" transform=\"translate(10\"/>"));
        yield return Doc("transform-unknown-function-throws", Std("<g transform=\"zoom(2)\"><rect width=\"10\" height=\"10\"/></g>"));
        yield return Doc("transform-huge-scale-skipped", Std("<rect width=\"10\" height=\"10\" transform=\"scale(1000000)\"/><rect width=\"10\" height=\"10\" fill=\"red\"/>"));
        yield return Doc("transform-overflow-nested-skipped", Std("<g transform=\"scale(1e6)\"><g transform=\"scale(1e6)\"><g transform=\"scale(1e6)\"><g transform=\"scale(1e6)\"><g transform=\"scale(1e6)\"><g transform=\"scale(1e6)\"><g transform=\"scale(1e6)\"><g transform=\"scale(1e6)\"><g transform=\"scale(1e6)\"><rect width=\"1\" height=\"1\"/></g></g></g></g></g></g></g></g></g>"));

        // ---- Shapes ----
        yield return Doc("shape-rect-rounded", Std("<rect x=\"10\" y=\"10\" width=\"80\" height=\"50\" rx=\"15\" ry=\"8\" fill=\"tomato\"/><rect x=\"10\" y=\"70\" width=\"80\" height=\"20\" rx=\"5\" fill=\"gold\"/><rect x=\"50\" y=\"70\" width=\"40\" height=\"20\" ry=\"50\" fill=\"blue\"/>"));
        yield return Doc("shape-rect-radius-edge", Std("<rect width=\"40\" height=\"40\" rx=\"-1\" fill=\"red\"/><rect x=\"50\" width=\"40\" height=\"40\" rx=\"auto\" ry=\"10\" fill=\"blue\"/><rect y=\"50\" width=\"0\" height=\"10\"/>"));
        yield return Doc("shape-rect-empty", Std("<rect width=\"0\" height=\"10\" fill=\"red\"/><rect width=\"10\" height=\"-5\" fill=\"red\"/><rect fill=\"red\"/>"));
        yield return Doc("shape-rect-percent", Std("<rect x=\"10%\" y=\"20%\" width=\"50%\" height=\"25%\" rx=\"5%\" fill=\"violet\"/>"));
        yield return Doc("shape-circle-ellipse", Std("<circle cx=\"30\" cy=\"30\" r=\"20\" fill=\"red\"/><ellipse cx=\"60\" cy=\"70\" rx=\"30\" ry=\"15\" fill=\"blue\"/><circle cx=\"90\" cy=\"10\" r=\"0\" fill=\"black\"/><ellipse cx=\"10\" cy=\"90\" rx=\"5\" fill=\"black\"/>"));
        yield return Doc("shape-circle-percent", Std("<circle cx=\"50%\" cy=\"50%\" r=\"25%\" fill=\"navy\"/>"));
        yield return Doc("shape-line-stroke", Std("<line x1=\"10\" y1=\"10\" x2=\"90\" y2=\"60\" stroke=\"red\" stroke-width=\"5\"/><line x1=\"10\" y1=\"80\" x2=\"90\" y2=\"80\" stroke=\"blue\"/>"));
        yield return Doc("shape-polyline-polygon", Std("<polyline points=\"10,10 40,40 10,70\" fill=\"none\" stroke=\"red\" stroke-width=\"3\"/><polygon points=\"60 10 90 40 75 80 55 60\" fill=\"lime\" stroke=\"black\"/><polygon points=\"5 5\"/><polyline points=\"1 2 3\" stroke=\"red\"/>"));
        yield return Doc("shape-points-malformed-throws", Std("<polygon points=\"10,10 abc\"/>"));
        yield return Doc("shape-polyline-many-points", Std($"<polyline points=\"{string.Join(' ', Enumerable.Range(0, 6_000).Select(i => string.Create(CultureInfo.InvariantCulture, $"{i * 100f / 6_000f},{50 + (i % 7)}")))}\" fill=\"none\" stroke=\"black\" stroke-width=\"0.5\"/>"));
        yield return Doc("shape-circle-bad-radius-throws", Std("<circle r=\"oops\"/>"));
        yield return Doc("shape-coordinate-too-large-throws", Std("<rect width=\"2000000\" height=\"10\"/>"));
        yield return Doc("shape-unit-length-at-limit", Std("<rect width=\"10416.6666in\" height=\"10\" fill=\"red\"/>"));
        yield return Doc("shape-unit-length-over-limit-throws", Std("<rect width=\"10416.6667in\" height=\"10\" fill=\"red\"/>"));
        yield return Doc("shape-units", Std("<rect width=\"1in\" height=\"10mm\" fill=\"red\"/><rect y=\"50\" width=\"2cm\" height=\"12pt\" fill=\"green\"/><rect x=\"60\" y=\"50\" width=\"3pc\" height=\"20Q\" fill=\"blue\"/>"));
        yield return Doc("shape-units-decimals", Std("<rect width=\"1.1in\" height=\"0.35cm\" fill=\"red\"/><rect y=\"40\" width=\"2.54cm\" height=\"7.7mm\" fill=\"green\"/><rect x=\"60\" y=\"40\" width=\"33.3px\" height=\"13.37pt\" fill=\"blue\"/>"));
        yield return Doc("shape-units-viewport-and-root-em", Std("<rect width=\"10vw\" height=\"5vh\" fill=\"red\"/><rect y=\"30\" width=\"50vmin\" height=\"10vmax\" fill=\"green\"/><rect y=\"60\" width=\"2em\" height=\"3rem\" fill=\"blue\"/>"));
        yield return Doc("shape-calc", Std("<rect width=\"calc(10px + 20%)\" height=\"min(10px, 5%)\" fill=\"red\"/><rect y=\"30\" width=\"max(10, 20)\" height=\"clamp(5px, 10%, 20px)\" fill=\"green\"/>"));

        // ---- Path data ----
        yield return Doc("path-all-commands", Std("<path d=\"M10 10 h 20 v 20 H 10 z m 40 0 l 20 0 20 20 -20 0 Z M10 50 C 20 40 30 60 40 50 S 60 40 70 50 Q 80 40 90 50 T 90 70 A 10 10 0 0 1 70 80 a 5 8 30 1 0 -10 -5\" fill=\"coral\" stroke=\"black\" stroke-width=\"1.5\"/>"));
        yield return Doc("path-arcs-flags", Std("<path d=\"M10 50 A 20 20 0 1 1 50 50 A 20 20 0 0 1 90 50\" fill=\"none\" stroke=\"red\" stroke-width=\"3\"/><path d=\"M10 90a10 10 0 1010 -10\" fill=\"blue\"/>"));
        yield return Doc("path-arc-degenerate", Std("<path d=\"M10 10 A 0 0 0 0 1 50 50 A 10 10 0 0 1 50 50 L 80 80\" stroke=\"black\" fill=\"none\"/>"));
        yield return Doc("path-implicit-lineto-and-close", Std("<path d=\"M10 10 50 10 50 50 z 20 70 60 70 40 90 z\" fill=\"lime\" stroke=\"black\"/>"));
        yield return Doc("path-fill-rule", Std("<path d=\"M10 10 H90 V90 H10 Z M30 30 H70 V70 H30 Z\" fill=\"red\" fill-rule=\"evenodd\"/><path d=\"M10 10 H90 V90 H10 Z M30 30 H70 V70 H30 Z\" fill=\"blue\" transform=\"translate(0 0) scale(0.3)\" fill-rule=\"nonzero\"/>"));
        yield return Doc("path-empty-and-blank", Std("<path/><path d=\"\"/><path d=\"   \"/><path d=\"M10 10\" stroke=\"red\"/>"));
        yield return Doc("path-malformed-throws", Std("<path d=\"M10 10 L\"/>"));
        yield return Doc("path-no-initial-move-throws", Std("<path d=\"L 10 10\"/>"));
        yield return Doc("path-curves-stroke-dash", Std("<path d=\"M5 50 C 20 0 40 100 60 50 S 90 0 95 50\" fill=\"none\" stroke=\"purple\" stroke-width=\"4\" stroke-dasharray=\"8 4\" stroke-linecap=\"round\"/>"));

        // ---- Fill and stroke ----
        yield return Doc("paint-color-forms", Std("<rect width=\"20\" height=\"20\" fill=\"#f00\"/><rect x=\"25\" width=\"20\" height=\"20\" fill=\"#00ff0080\"/><rect x=\"50\" width=\"20\" height=\"20\" fill=\"rgb(10,20,200)\"/><rect x=\"75\" width=\"20\" height=\"20\" fill=\"hsl(200,80%,50%)\"/><rect y=\"30\" width=\"20\" height=\"20\" fill=\"transparent\"/><rect x=\"25\" y=\"30\" width=\"20\" height=\"20\" fill=\"Tomato\"/>"));
        yield return Doc("paint-opacities", Std("<rect width=\"60\" height=\"60\" fill=\"red\" fill-opacity=\"0.5\" stroke=\"blue\" stroke-width=\"10\" stroke-opacity=\"25%\" opacity=\"0.8\"/><g opacity=\"0.5\"><rect x=\"30\" y=\"30\" width=\"60\" height=\"60\" fill=\"green\"/><rect x=\"50\" y=\"50\" width=\"40\" height=\"40\" fill=\"blue\" opacity=\"0.5\"/></g>"));
        yield return Doc("paint-none-and-defaults", Std("<rect width=\"30\" height=\"30\"/><rect x=\"40\" width=\"30\" height=\"30\" fill=\"none\" stroke=\"black\"/><rect y=\"40\" width=\"30\" height=\"30\" fill=\"none\"/>"));
        yield return Doc("stroke-caps", Std("<g stroke=\"black\" stroke-width=\"10\"><line x1=\"10\" y1=\"20\" x2=\"90\" y2=\"20\" stroke-linecap=\"butt\"/><line x1=\"10\" y1=\"50\" x2=\"90\" y2=\"50\" stroke-linecap=\"round\"/><line x1=\"10\" y1=\"80\" x2=\"90\" y2=\"80\" stroke-linecap=\"square\"/></g>"));
        yield return Doc("stroke-joins", Std("<g fill=\"none\" stroke=\"black\" stroke-width=\"8\"><polyline points=\"10,40 30,10 50,40\" stroke-linejoin=\"miter\"/><polyline points=\"10,80 30,50 50,80\" stroke-linejoin=\"round\"/><polyline points=\"55,40 75,10 95,40\" stroke-linejoin=\"bevel\"/><polyline points=\"55,80 75,50 95,80\" stroke-linejoin=\"miter\" stroke-miterlimit=\"1.5\"/></g>"));
        yield return Doc("stroke-join-unknown-inherits", Std("<g stroke-linejoin=\"round\" stroke=\"black\" stroke-width=\"10\" fill=\"none\"><polyline points=\"10,50 40,10 70,50\" stroke-linejoin=\"miter-clip\"/></g>"));
        yield return Doc("stroke-dashes", Std("<g stroke=\"black\" stroke-width=\"3\" fill=\"none\"><line x1=\"5\" y1=\"10\" x2=\"95\" y2=\"10\" stroke-dasharray=\"10\"/><line x1=\"5\" y1=\"25\" x2=\"95\" y2=\"25\" stroke-dasharray=\"10 5 2\" stroke-dashoffset=\"3\"/><line x1=\"5\" y1=\"40\" x2=\"95\" y2=\"40\" stroke-dasharray=\"1mm 2mm\" stroke-dashoffset=\"-4\"/><line x1=\"5\" y1=\"55\" x2=\"95\" y2=\"55\" stroke-dasharray=\"5%\"/><line x1=\"5\" y1=\"70\" x2=\"95\" y2=\"70\" stroke-dasharray=\"0 0\"/><line x1=\"5\" y1=\"85\" x2=\"95\" y2=\"85\" stroke-dasharray=\"none\"/></g>"));
        yield return Doc("stroke-dash-inherited-and-reset", Std("<g stroke=\"red\" stroke-width=\"4\" stroke-dasharray=\"6 3\"><line x1=\"5\" y1=\"20\" x2=\"95\" y2=\"20\"/><line x1=\"5\" y1=\"40\" x2=\"95\" y2=\"40\" stroke-dasharray=\"none\"/></g>"));
        yield return Doc("stroke-width-percent-and-zero", Std("<rect x=\"10\" y=\"10\" width=\"60\" height=\"60\" fill=\"none\" stroke=\"red\" stroke-width=\"5%\"/><rect x=\"20\" y=\"20\" width=\"20\" height=\"20\" fill=\"none\" stroke=\"red\" stroke-width=\"0\"/><rect x=\"50\" y=\"50\" width=\"30\" height=\"30\" fill=\"none\" stroke=\"green\" stroke-width=\"-3\"/>"));
        yield return Doc("stroke-non-uniform-scale", Std("<g transform=\"scale(2 0.5)\"><circle cx=\"25\" cy=\"50\" r=\"20\" fill=\"none\" stroke=\"blue\" stroke-width=\"6\" stroke-dasharray=\"5 2\"/></g>"));
        yield return Doc("stroke-extreme-miter-skipped", Std("<polyline points=\"10,50 50,10 90,50.0001\" fill=\"none\" stroke=\"black\" stroke-width=\"900000\" stroke-miterlimit=\"1e30\"/><rect width=\"10\" height=\"10\" fill=\"red\"/>"));
        yield return Doc("stroke-width-too-large-throws", Std("<rect width=\"10\" height=\"10\" stroke=\"black\" stroke-width=\"5000000\"/>"));

        // ---- CSS resolved at load ----
        yield return Doc("css-stylesheet-and-inline", Std("<style>rect { fill: red } .a { fill: green; stroke: black; stroke-width: 3 } #b { fill: blue }</style><rect width=\"30\" height=\"30\"/><rect class=\"a\" x=\"35\" width=\"30\" height=\"30\"/><rect id=\"b\" class=\"a\" y=\"35\" width=\"30\" height=\"30\" style=\"stroke: yellow\"/>"));
        yield return Doc("css-presentation-vs-stylesheet", Std("<style>g > rect { opacity: 0.5 }</style><g fill=\"red\"><rect width=\"50\" height=\"50\" fill=\"green\"/></g>"));

        // ---- Gradients ----
        yield return Doc("gradient-linear-default", Std("<defs><linearGradient id=\"g\"><stop offset=\"0\" stop-color=\"red\"/><stop offset=\"1\" stop-color=\"blue\"/></linearGradient></defs><rect width=\"100\" height=\"100\" fill=\"url(#g)\"/>"));
        yield return Doc("gradient-linear-userspace-transform", Std("<defs><linearGradient id=\"g\" gradientUnits=\"userSpaceOnUse\" x1=\"20\" y1=\"20\" x2=\"80\" y2=\"60\" gradientTransform=\"rotate(10 50 50)\"><stop offset=\"0\" stop-color=\"yellow\"/><stop offset=\"0.5\" stop-color=\"lime\" stop-opacity=\"0.5\"/><stop offset=\"100%\" stop-color=\"navy\"/></linearGradient></defs><rect width=\"100\" height=\"100\" fill=\"url(#g)\"/>"));
        yield return Doc("gradient-spread-methods", Std("<defs><linearGradient id=\"p\" x1=\"0.4\" x2=\"0.6\"><stop offset=\"0\" stop-color=\"red\"/><stop offset=\"1\" stop-color=\"blue\"/></linearGradient><linearGradient id=\"r\" href=\"#p\" spreadMethod=\"reflect\" x1=\"0.4\" x2=\"0.6\"/><linearGradient id=\"t\" href=\"#p\" spreadMethod=\"repeat\" x1=\"0.4\" x2=\"0.6\"/></defs><rect width=\"100\" height=\"30\" fill=\"url(#p)\"/><rect y=\"35\" width=\"100\" height=\"30\" fill=\"url(#r)\"/><rect y=\"70\" width=\"100\" height=\"30\" fill=\"url(#t)\"/>"));
        yield return Doc("gradient-radial", Std("<defs><radialGradient id=\"g\" cx=\"0.5\" cy=\"0.5\" r=\"0.5\" fx=\"0.3\" fy=\"0.3\"><stop offset=\"0\" stop-color=\"white\"/><stop offset=\"1\" stop-color=\"purple\"/></radialGradient></defs><circle cx=\"50\" cy=\"50\" r=\"45\" fill=\"url(#g)\"/>"));
        yield return Doc("gradient-radial-focal-radius-percent", Std("<defs><radialGradient id=\"g\" gradientUnits=\"userSpaceOnUse\" cx=\"50%\" cy=\"50%\" r=\"40%\" fr=\"5%\"><stop offset=\"0\" stop-color=\"yellow\"/><stop offset=\"1\" stop-color=\"red\"/></radialGradient></defs><rect width=\"100\" height=\"100\" fill=\"url(#g)\"/>"));
        yield return Doc("gradient-radial-default-attributes", Std("<defs><radialGradient id=\"g\"><stop offset=\"0\" stop-color=\"cyan\"/><stop offset=\"1\" stop-color=\"blue\"/></radialGradient></defs><rect x=\"10\" y=\"10\" width=\"80\" height=\"50\" fill=\"url(#g)\"/>"));
        yield return Doc("gradient-negative-radius-falls-back", Std("<defs><radialGradient id=\"g\" r=\"-1\" fr=\"-2\"><stop offset=\"0\" stop-color=\"cyan\"/><stop offset=\"1\" stop-color=\"blue\"/></radialGradient></defs><rect width=\"100\" height=\"100\" fill=\"url(#g)\"/>"));
        yield return Doc("gradient-stroke", Std("<defs><linearGradient id=\"g\"><stop offset=\"0\" stop-color=\"red\"/><stop offset=\"1\" stop-color=\"blue\"/></linearGradient></defs><rect x=\"15\" y=\"15\" width=\"70\" height=\"70\" fill=\"none\" stroke=\"url(#g)\" stroke-width=\"12\" opacity=\"0.7\"/>"));
        yield return Doc("gradient-stops-from-template-chain", Std("<defs><linearGradient id=\"a\" href=\"#b\"/><linearGradient id=\"b\" href=\"#c\"/><linearGradient id=\"c\"><stop offset=\"0\" stop-color=\"orange\"/><stop offset=\"1\" stop-color=\"green\"/></linearGradient></defs><rect width=\"100\" height=\"100\" fill=\"url(#a)\"/>"));
        yield return Doc("gradient-template-cycle-throws", Std("<defs><linearGradient id=\"a\" href=\"#b\"/><linearGradient id=\"b\" href=\"#a\"/></defs><rect width=\"100\" height=\"100\" fill=\"url(#a)\"/>"));
        yield return Doc("gradient-no-stops-paints-nothing", Std("<defs><linearGradient id=\"g\"/></defs><rect width=\"100\" height=\"100\" fill=\"url(#g) red\"/>"));
        yield return Doc("gradient-dangling-uses-fallback", Std("<rect width=\"40\" height=\"40\" fill=\"url(#missing) orange\"/><rect x=\"50\" width=\"40\" height=\"40\" fill=\"url(#missing)\"/>"));
        yield return Doc("gradient-wrong-element-uses-fallback", Std("<rect id=\"r\" width=\"1\" height=\"1\"/><rect x=\"10\" y=\"10\" width=\"40\" height=\"40\" fill=\"url(#r) green\"/>"));
        yield return Doc("gradient-bbox-on-empty-box", Std("<defs><linearGradient id=\"g\"><stop offset=\"0\" stop-color=\"red\"/><stop offset=\"1\" stop-color=\"blue\"/></linearGradient></defs><line x1=\"10\" y1=\"50\" x2=\"90\" y2=\"50\" stroke=\"url(#g) green\" stroke-width=\"8\"/><line x1=\"10\" y1=\"80\" x2=\"90\" y2=\"80\" stroke=\"url(#g)\" stroke-width=\"8\"/>"));
        yield return Doc("gradient-stop-offsets-clamped", Std("<defs><linearGradient id=\"g\"><stop offset=\"0.6\" stop-color=\"red\"/><stop offset=\"0.2\" stop-color=\"blue\"/><stop offset=\"2\" stop-color=\"lime\"/><stop offset=\"-1\" stop-color=\"black\"/></linearGradient></defs><rect width=\"100\" height=\"100\" fill=\"url(#g)\"/>"));
        yield return Doc("gradient-stop-style", Std("<style>stop { stop-opacity: 0.5 }</style><defs><linearGradient id=\"g\"><stop offset=\"0\" style=\"stop-color: red\"/><stop offset=\"1\" stop-color=\"blue\"/></linearGradient></defs><rect width=\"100\" height=\"100\" fill=\"url(#g)\"/>"));
        yield return Doc("gradient-shared-by-many", Std("<defs><linearGradient id=\"g\"><stop offset=\"0\" stop-color=\"red\"/><stop offset=\"1\" stop-color=\"blue\"/></linearGradient></defs><rect width=\"30\" height=\"30\" fill=\"url(#g)\"/><circle cx=\"60\" cy=\"20\" r=\"15\" fill=\"url(#g)\"/><use href=\"#g\"/><rect y=\"50\" width=\"90\" height=\"30\" fill=\"url(#g)\" stroke=\"url(#g)\"/>"));

        // ---- Arrowhead hints ----
        yield return Doc("hint-hand-drawn-arrowhead", Std("<line x1=\"10\" y1=\"50\" x2=\"70\" y2=\"50\" stroke=\"black\" stroke-width=\"2\"/><polygon points=\"70,44 86,50 70,56\" fill=\"black\" id=\"head\"/>"));
        yield return Doc("hint-path-connector", Std("<path d=\"M10 20 L 70 20\" stroke=\"black\" stroke-width=\"2\" fill=\"none\"/><path d=\"M70 14 L 86 20 L 70 26 z\" fill=\"red\"/><circle cx=\"20\" cy=\"80\" r=\"3\"/>"));
        yield return Doc("hint-none-for-symbol-and-use", Std("<defs><g id=\"a\"><line x1=\"10\" y1=\"50\" x2=\"70\" y2=\"50\" stroke=\"black\" stroke-width=\"2\"/><polygon points=\"70,44 86,50 70,56\" fill=\"black\"/></g></defs><use href=\"#a\"/><symbol><line x1=\"10\" y1=\"10\" x2=\"70\" y2=\"10\" stroke=\"black\" stroke-width=\"2\"/><polygon points=\"70,4 86,10 70,16\" fill=\"black\"/></symbol>"));
        yield return Doc("hint-transparent-head-is-not-a-head", Std("<line x1=\"10\" y1=\"50\" x2=\"70\" y2=\"50\" stroke=\"black\" stroke-width=\"2\"/><polygon points=\"70,44 86,50 70,56\" fill=\"black\" fill-opacity=\"0\"/>"));
        yield return Doc("hint-gradient-head", Std("<defs><linearGradient id=\"g\"><stop offset=\"0\" stop-color=\"red\"/><stop offset=\"1\" stop-color=\"blue\"/></linearGradient></defs><line x1=\"10\" y1=\"50\" x2=\"70\" y2=\"50\" stroke=\"black\" stroke-width=\"2\"/><polygon points=\"70,44 86,50 70,56\" fill=\"url(#g)\"/>"));
        yield return Doc("hint-notched-head", Std("<polyline points=\"10,70 60,70\" stroke=\"black\" stroke-width=\"3\" fill=\"none\"/><path d=\"M60 62 L 76 70 L 60 78 L 64 70 Z\" fill=\"black\"/>"));

        // ---- Areas ported in the last part, and the documents that differ by design ----
        yield return Doc("ported-text", Std("<text x=\"10\" y=\"50\">Hello</text>"));
        yield return Doc("ported-filter", Std("<defs><filter id=\"f\"><feGaussianBlur stdDeviation=\"2\"/></filter></defs><rect x=\"20\" y=\"20\" width=\"60\" height=\"60\" filter=\"url(#f)\"/>"));
        yield return Doc("ported-filter-on-clip-child", Std("<defs><filter id=\"f\"><feGaussianBlur stdDeviation=\"2\"/></filter><clipPath id=\"c\"><circle cx=\"50\" cy=\"50\" r=\"30\" filter=\"url(#f)\"/></clipPath></defs><rect width=\"100\" height=\"100\" clip-path=\"url(#c)\"/>"));
        yield return Doc("ported-foreign-object-text", Std("<switch><foreignObject width=\"10\" height=\"10\"><p>Words</p></foreignObject><rect width=\"5\" height=\"5\"/></switch>"));
        yield return Doc("ported-font-relative-length", Std("<g font-size=\"20\"><rect width=\"2em\" height=\"2em\"/></g>"));
        yield return Doc("ported-ex-unit", Std("<rect width=\"4ex\" height=\"4ch\"/>"));
        yield return Doc("by-design-css-wide-keyword", Std("<g fill=\"red\"><rect width=\"20\" height=\"20\" fill=\"inherit\"/></g>"));
        yield return Doc("by-design-invalid-value", Std("<rect width=\"20\" height=\"20\" fill=\"not-a-paint\"/>"));
        yield return Doc("ported-position-binding", $"<svg {Ns} xmlns:cn=\"https://demaconsulting.com/canvasnet\" viewBox=\"0 0 100 100\"><circle r=\"3\" cn:center=\"#img node:c\"/></svg>");
        yield return Doc("ported-marker-overflow-inherit", Std("<defs><marker id=\"m\" markerWidth=\"4\" markerHeight=\"4\" overflow=\"inherit\"><path d=\"M0 0 L4 2 L0 4z\"/></marker></defs><line x1=\"10\" y1=\"10\" x2=\"80\" y2=\"10\" stroke=\"black\" marker-end=\"url(#m)\"/>"));
        yield return Doc("ported-marker-overflow-inherit-from-hidden-parent", Std("<defs overflow=\"hidden\"><marker id=\"m\" markerWidth=\"4\" markerHeight=\"4\" overflow=\"inherit\"><path d=\"M0 0 L10 5 L0 10z\"/></marker></defs><line x1=\"10\" y1=\"10\" x2=\"80\" y2=\"10\" stroke=\"black\" marker-end=\"url(#m)\"/>"));
        yield return Doc("by-design-marker-reference-inherit", Std("<defs><marker id=\"m\" markerWidth=\"4\" markerHeight=\"4\"><path d=\"M0 0 L4 2 L0 4z\"/></marker></defs><g marker-end=\"url(#m)\"><line x1=\"10\" y1=\"10\" x2=\"80\" y2=\"10\" stroke=\"black\" marker-end=\"inherit\"/></g>"));
        yield return Doc("by-design-pattern-template-chain-to-group", Std("<defs><g id=\"g\"><rect width=\"4\" height=\"4\"/></g><pattern id=\"p\" width=\"10\" height=\"10\" patternUnits=\"userSpaceOnUse\" href=\"#g\"/></defs><rect width=\"100\" height=\"100\" fill=\"url(#p)\"/>"));

        // ---- Compliance cases: the renderer follows the specifications (see the compliance table of the verification document) ----
        yield return Doc("compliance-current-color", Std("<g color=\"red\" fill=\"currentColor\"><rect width=\"20\" height=\"20\"/><rect x=\"40\" width=\"20\" height=\"20\" color=\"blue\"/></g><rect y=\"50\" width=\"20\" height=\"20\"/>"));
        yield return Doc("compliance-current-color-stop-and-flood", Std("<defs><linearGradient id=\"g\" color=\"lime\"><stop offset=\"0\" stop-color=\"currentColor\"/><stop offset=\"1\" stop-color=\"red\"/></linearGradient><filter id=\"f\" color=\"blue\"><feFlood flood-color=\"currentColor\"/></filter></defs><rect width=\"40\" height=\"40\" fill=\"url(#g)\"/><rect x=\"50\" width=\"40\" height=\"40\" filter=\"url(#f)\"/>"));
        yield return Doc("compliance-display-none", Std("<rect width=\"20\" height=\"20\" display=\"none\"/><g style=\"display: none\"><circle cx=\"60\" cy=\"60\" r=\"10\"/></g><circle cx=\"30\" cy=\"70\" r=\"10\" display=\"inline\"/>"));
        yield return Doc("compliance-revert", Std("<g fill=\"green\"><rect width=\"20\" height=\"20\" fill=\"red\" style=\"fill: revert\"/><rect x=\"40\" width=\"20\" height=\"20\" fill=\"red\" opacity=\"0.2\" style=\"fill: revert-layer; opacity: revert\"/></g>"));
        yield return Doc("unsupported-visibility-paint-order-nested-svg", Std("<rect width=\"20\" height=\"20\" visibility=\"hidden\"/><path d=\"M40 10 H80\" stroke=\"blue\" stroke-width=\"10\" paint-order=\"stroke\"/><svg x=\"10\" y=\"50\" width=\"30\" height=\"30\"><rect width=\"20\" height=\"20\" fill=\"red\"/></svg>"));
        yield return Doc("compliance-content-inheritance-marker", $"<svg {Ns} viewBox=\"0 0 100 100\" fill=\"green\" stroke=\"red\"><defs><marker id=\"m\" markerWidth=\"6\" markerHeight=\"6\" refX=\"3\" refY=\"3\"><rect width=\"6\" height=\"6\"/></marker></defs><path d=\"M10 50 L60 50\" marker-end=\"url(#m)\" fill=\"none\"/></svg>");
        yield return Doc("compliance-content-inheritance-pattern", Std("<defs><pattern id=\"p\" width=\"10\" height=\"10\" patternUnits=\"userSpaceOnUse\" fill=\"blue\"><rect width=\"5\" height=\"5\"/></pattern></defs><rect width=\"100\" height=\"100\" fill=\"url(#p)\"/>"));
        yield return Doc("compliance-clip-rule-inheritance", Std("<defs><clipPath id=\"c\" clip-rule=\"evenodd\"><path d=\"M10 10 H90 V90 H10 Z M30 30 V70 H70 V30 Z\"/></clipPath></defs><rect width=\"100\" height=\"100\" fill=\"red\" clip-path=\"url(#c)\"/>"));
        yield return Doc("compliance-orient-units", Std("<defs><marker id=\"m\" markerWidth=\"6\" markerHeight=\"6\" refX=\"0\" refY=\"3\" orient=\"0.25turn\" overflow=\"visible\"><path d=\"M0 0 L6 3 L0 6z\"/></marker></defs><path d=\"M20 20 L20 60\" stroke=\"black\" marker-end=\"url(#m)\"/>"));
        yield return Doc("compliance-image-href-url", Std("<image href=\" \n data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAQAAAAECAYAAACp8Z5+AAAAHUlEQVR42mP4z8DwH4SRIJoAlA8EDGCMIgDkMAAAXh4g4JEMckAAAAAASUVORK5CYII=\" width=\"40\" height=\"40\"/>"));
        yield return Doc("compliance-image-rendering-keyword", Std("<g image-rendering=\"pixelated\"><image href=\"data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAQAAAAECAYAAACp8Z5+AAAAHUlEQVR42mP4z8DwH4SRIJoAlA8EDGCMIgDkMAAAXh4g4JEMckAAAAAASUVORK5CYII=\" width=\"40\" height=\"40\" image-rendering=\"smooth\"/></g>"));
        yield return Doc("compliance-external-paint-fallback", Std("<rect width=\"40\" height=\"40\" fill=\"url(other.svg#g) orange\"/><rect x=\"50\" width=\"40\" height=\"40\" fill=\"url(other.svg#g)\"/>"));
        yield return Doc("compliance-font-style-oblique-angle", Std("<text x=\"10\" y=\"50\" font-style=\"oblique 10deg\">Hello</text>"));
        yield return Doc("compliance-line-height-attribute-ignored", Std("<text x=\"10\" y=\"50\" line-height=\"5\">Hello</text>"));
    }

    /// <summary>Creates a document at the default raster size.</summary>
    /// <param name="name">The name.</param>
    /// <param name="svg">The text.</param>
    /// <returns>The document.</returns>
    private static GoldenDocument Doc(string name, string svg) => new("focused:" + name, svg);

    /// <summary>
    ///     Gets the generated matrix: every basic shape against the stroke options, every viewport against the aspect
    ///     ratios and raster shapes, and a spread of transforms.
    /// </summary>
    /// <returns>The generated documents; deterministic, with no randomness.</returns>
    public static IEnumerable<GoldenDocument> Generated()
    {
        // Shapes against stroke caps, joins, dashes, and widths
        string[] shapes =
        [
            "<rect x=\"15\" y=\"20\" width=\"70\" height=\"45\" rx=\"{r}\" fill=\"{f}\" {s}/>",
            "<circle cx=\"50\" cy=\"50\" r=\"33\" fill=\"{f}\" {s}/>",
            "<ellipse cx=\"50\" cy=\"45\" rx=\"40\" ry=\"22\" fill=\"{f}\" {s}/>",
            "<polygon points=\"15,80 50,12 85,80 50,62\" fill=\"{f}\" {s}/>",
            "<polyline points=\"10,80 30,20 55,70 90,15\" fill=\"{f}\" {s}/>",
            "<path d=\"M10 60 C 20 10 45 10 55 55 S 85 95 92 30\" fill=\"{f}\" {s}/>",
            "<path d=\"M20 20 H80 V80 H20 Z M35 35 V65 H65 V35 Z\" fill=\"{f}\" fill-rule=\"evenodd\" {s}/>",
            "<line x1=\"12\" y1=\"88\" x2=\"88\" y2=\"14\" fill=\"{f}\" {s}/>"
        ];
        string[] strokes =
        [
            "stroke=\"black\" stroke-width=\"1\"",
            "stroke=\"crimson\" stroke-width=\"9\" stroke-linecap=\"round\" stroke-linejoin=\"round\"",
            "stroke=\"navy\" stroke-width=\"6\" stroke-linecap=\"square\" stroke-linejoin=\"bevel\"",
            "stroke=\"teal\" stroke-width=\"7\" stroke-linejoin=\"miter\" stroke-miterlimit=\"2\"",
            "stroke=\"black\" stroke-width=\"3\" stroke-dasharray=\"7 3\" stroke-dashoffset=\"2\"",
            "stroke=\"purple\" stroke-width=\"5\" stroke-dasharray=\"1 6\" stroke-linecap=\"round\" stroke-opacity=\"0.6\"",
            "stroke=\"none\""
        ];
        string[] fills = ["none", "#4682b4", "rgba(255,140,0,0.5)"];
        var index = 0;
        foreach (var shape in shapes)
        {
            foreach (var stroke in strokes)
            {
                var fill = fills[index % fills.Length];
                var radius = index % 3 == 0 ? "8" : "0";
                index++;
                var body = shape.Replace("{r}", radius, StringComparison.Ordinal).Replace("{f}", fill, StringComparison.Ordinal).Replace("{s}", stroke, StringComparison.Ordinal);
                yield return new GoldenDocument($"generated:shape-{index:D2}", Std(body));
            }
        }

        // Viewports: root sizes and viewBoxes against every alignment, meet and slice, on three raster shapes
        string[] aligns = ["none", "xMinYMin", "xMidYMin", "xMaxYMin", "xMinYMid", "xMidYMid", "xMaxYMid", "xMinYMax", "xMidYMax", "xMaxYMax"];
        (int W, int H)[] rasters = [(128, 96), (60, 120), (200, 100)];
        foreach (var align in aligns)
        {
            foreach (var mode in new[] { "meet", "slice" })
            {
                foreach (var (w, h) in rasters)
                {
                    var svg = Wrap(
                        $"viewBox=\"10 20 80 50\" preserveAspectRatio=\"{align} {mode}\" width=\"80\" height=\"50\"",
                        "<rect x=\"10\" y=\"20\" width=\"80\" height=\"50\" fill=\"#eee\"/><circle cx=\"50\" cy=\"45\" r=\"20\" fill=\"tomato\" stroke=\"black\" stroke-width=\"2\"/><path d=\"M10 20 L90 70\" stroke=\"blue\"/>");
                    yield return new GoldenDocument($"generated:viewport-{align}-{mode}-{w}x{h}", svg, w, h);
                }
            }
        }

        // The same for a symbol instance, which has its own viewBox fit
        foreach (var align in aligns)
        {
            var svg = Std($"<defs><symbol id=\"s\" viewBox=\"0 0 20 10\" preserveAspectRatio=\"{align} meet\"><rect width=\"20\" height=\"10\" fill=\"#ddd\"/><circle cx=\"10\" cy=\"5\" r=\"4\" fill=\"crimson\"/></symbol></defs><use href=\"#s\" x=\"5\" y=\"5\" width=\"40\" height=\"70\"/>");
            yield return new GoldenDocument($"generated:symbol-{align}", svg);
        }

        // Transform spreads
        var angles = new[] { 0, 15, 45, 90, 135, 180, 270, -30 };
        var transformIndex = 0;
        foreach (var angle in angles)
        {
            var skew = (angle / 100f).ToString(CultureInfo.InvariantCulture);
            foreach (var transform in new[]
            {
                $"rotate({angle})",
                $"rotate({angle} 50 50)",
                $"translate(20 10) rotate({angle}) scale(0.5 0.75)",
                $"skewX({angle % 60}) translate(5 5)",
                $"matrix(0.9 {skew} -0.2 1 10 5)"
            })
            {
                transformIndex++;
                var svg = Std($"<g transform=\"{transform}\"><rect x=\"20\" y=\"20\" width=\"40\" height=\"25\" fill=\"seagreen\" stroke=\"black\" stroke-width=\"2\"/><circle cx=\"60\" cy=\"60\" r=\"12\" fill=\"gold\"/></g>");
                yield return new GoldenDocument($"generated:transform-{transformIndex:D2}", svg);
            }
        }
    }
}
