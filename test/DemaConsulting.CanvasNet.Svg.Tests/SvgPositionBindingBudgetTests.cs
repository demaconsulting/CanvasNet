using System.Text;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.Positions;
using DemaConsulting.CanvasNet.Svg.ModelRenderer;

namespace DemaConsulting.CanvasNet.Svg.Tests;

/// <summary>
///     Tests of the order in which position bindings charge the shared work budget (issue #182): the budget is charged where
///     paint order reaches an image, so under an exhausted budget a document gets the same images, the same effects, and the
///     same requests of the resolver with and without its bindings, and a binding never resolves against an image that is
///     not drawn. The budget is exhausted with the deterministic work counters of the renderer (every external image costs
///     its requested pixels, its effects region, and a fixed 100,000 units against 50,000,000), never with elapsed time.
/// </summary>
public class SvgPositionBindingBudgetTests
{
    /// <summary>The cumulative effects work budget of one render, as the renderer documents it.</summary>
    private const long CumulativeBudget = 50_000_000L;

    /// <summary>The units every external image is charged on top of its requested pixels.</summary>
    private const long ResolverCallOverhead = 100_000L;

    /// <summary>The side of every image of the documents, in user units.</summary>
    private const int Side = 300;

    /// <summary>The red of the pictures of <c>p.png</c>.</summary>
    private static readonly Rgba32 Red = new(255, 0, 0, 255);

    /// <summary>The green of the pictures of <c>q.png</c>.</summary>
    private static readonly Rgba32 Green = new(0, 255, 0, 255);

    /// <summary>The black of the lines.</summary>
    private static readonly Rgba32 Black = new(0, 0, 0, 255);

    /// <summary>
    ///     A resolver that reports positions: a 4 by 4 picture (red for <c>p.png</c>, green for <c>q.png</c>, blue for any other
    ///     link) with <c>node:a</c> at pixel 1,2; every request is recorded whichever method it came through.
    /// </summary>
    private sealed class BudgetResolver : IImagePositionResolver
    {
        /// <summary>Gets the requests in order: the link and the requested size, whichever method asked.</summary>
        public List<string> Requests { get; } = [];

        /// <inheritdoc />
        public Surface? Resolve(string href, int pixelWidth, int pixelHeight)
        {
            Requests.Add($"{href} {pixelWidth}x{pixelHeight}");
            return Draw(href);
        }

        /// <inheritdoc />
        public ImageResolution? ResolveWithPositions(string href, int pixelWidth, int pixelHeight, PositionSelection positions)
        {
            Requests.Add($"{href} {pixelWidth}x{pixelHeight}");
            return new ImageResolution(Draw(href)) { Positions = [new("node", "a") { Pixel = new PositionPoint(1, 2) }] };
        }

        /// <summary>Draws the picture of a link.</summary>
        /// <param name="href">The link.</param>
        /// <returns>The picture.</returns>
        private static Surface Draw(string href)
        {
            var surface = new Surface(4, 4);
            var color = new Rgba32(0, 0, 255, 255);
            if (href.StartsWith('p'))
            {
                color = Red;
            }
            else if (href.StartsWith('q'))
            {
                color = Green;
            }

            surface.Clear(color);
            return surface;
        }
    }

    /// <summary>What one render of a document left behind.</summary>
    private sealed class Rendered : IDisposable
    {
        /// <summary>Gets the surface.</summary>
        public required Surface Surface { get; init; }

        /// <summary>Gets the requests of the resolver.</summary>
        public required List<string> Requests { get; init; }

        /// <summary>Gets the binding reports.</summary>
        public required List<SvgPositionBinding> Reports { get; init; }

        /// <summary>Gets the work counters: charged units, rejected charges, effect surfaces, effect pixels.</summary>
        public required (long Work, int Rejections, int Surfaces, long Pixels) Counters { get; init; }

        /// <inheritdoc />
        public void Dispose() => Surface.Dispose();
    }

    /// <summary>Wraps markup in a 100 by 100 document that declares the CanvasNet namespace as <c>cn</c>.</summary>
    /// <param name="body">The markup.</param>
    /// <returns>The document.</returns>
    private static string Doc(string body) =>
        $"<svg xmlns='http://www.w3.org/2000/svg' xmlns:cn='https://demaconsulting.com/canvasnet' viewBox='0 0 100 100'>{body}</svg>";

    /// <summary>Makes an image of the documents: a square of <see cref="Side"/> units whose picture is of the link.</summary>
    /// <param name="href">The link.</param>
    /// <param name="x">The left edge.</param>
    /// <param name="y">The top edge.</param>
    /// <param name="attributes">More attributes.</param>
    /// <returns>The markup.</returns>
    private static string Picture(string href, int x, int y, string attributes = "") =>
        $"<image id='{href[..1]}' href='{href}' x='{x}' y='{y}' width='{Side}' height='{Side}' {attributes}/>";

    /// <summary>Makes images that are off the canvas, each with its own link, one after the other.</summary>
    /// <param name="count">The number of images.</param>
    /// <returns>The markup.</returns>
    private static string Fillers(int count) =>
        string.Concat(Enumerable.Range(0, count).Select(i => $"<image href='f{i}.png' x='1000' y='0' width='{Side}' height='{Side}'/>"));

    /// <summary>Renders a document with the work counters.</summary>
    /// <param name="svg">The document.</param>
    /// <returns>What the render left behind.</returns>
    private static Rendered Render(string svg)
    {
        var diagnostics = new SvgRenderSupport.RenderDiagnostics();
        var resolver = new BudgetResolver();
        var reports = new List<SvgPositionBinding>();
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(svg));
        var surface = SvgCodec.LoadWithDiagnostics(
            stream, 100, 100, new SvgLoadOptions { ImageResolver = resolver, BindingHandler = reports.Add, UseSystemFonts = false }, diagnostics);
        return new Rendered
        {
            Surface = surface,
            Requests = resolver.Requests,
            Reports = reports,
            Counters = (diagnostics.WorkCharged, diagnostics.BudgetRejections, diagnostics.EffectSurfacesAllocated, diagnostics.EffectPixelsAllocated)
        };
    }

    /// <summary>Tells whether two surfaces hold the same pixels.</summary>
    /// <param name="a">The first surface.</param>
    /// <param name="b">The second surface.</param>
    /// <returns><see langword="true"/> when every pixel is the same.</returns>
    private static bool SamePixels(Surface a, Surface b) =>
        a.Width == b.Width && a.Height == b.Height &&
        Enumerable.Range(0, a.Height).All(y => Enumerable.Range(0, a.Width).All(x => a[x, y] == b[x, y]));

    /// <summary>
    ///     Gets the number of unbound filler images that leave room for exactly one more image of the same cost: one less than
    ///     the number that fit.
    /// </summary>
    /// <returns>The number of fillers.</returns>
    private static int FillersLeavingRoomForOne()
    {
        // Every image of this size costs the same, which the baseline asserts through the request counts below
        using var one = Render(Doc(Fillers(1)));
        return (int)(CumulativeBudget / one.Counters.Work) - 1;
    }

    /// <summary>
    ///     Test that a binding to the last of the images that compete for the budget changes nothing: the first of two images
    ///     that could be admitted is, the bound one is not (as without the binding), the resolver is asked the same, and the
    ///     binding is unavailable. Before the fix the bound image was charged first, was admitted, and took the place of the
    ///     unbound one.
    /// </summary>
    [Fact]
    public void SvgCodec_Binding_ExhaustedBudget_BoundImageThatPaintOrderDoesNotAdmit_ChangesNothing()
    {
        // Arrange: the fillers leave room for one image; p.png comes first in paint order, q.png (bound) after it
        var fillers = Fillers(FillersLeavingRoomForOne());
        var line = "<line x1='0' y1='90' x2='10' y2='90' stroke='black' stroke-width='2'{0}/>";
        var images = Picture("p.png", -250, 0) + Picture("q.png", 50, 0);
        using var unbound = Render(Doc(fillers + images + string.Format(line, string.Empty)));

        // Act
        using var bound = Render(Doc(fillers + images + string.Format(line, " cn:x2y2='#q node:a'")));

        // Assert: the baseline admitted p and rejected q exactly once; the binding changed neither, nor the pixels
        Assert.Equal(1, unbound.Counters.Rejections);
        Assert.Equal(Red, unbound.Surface[25, 50]);
        Assert.Equal(0, unbound.Surface[75, 50].A);
        Assert.Equal(unbound.Requests, bound.Requests);
        Assert.DoesNotContain(bound.Requests, request => request.StartsWith("q.png", StringComparison.Ordinal));
        Assert.Equal(unbound.Counters, bound.Counters);
        Assert.True(SamePixels(unbound.Surface, bound.Surface));
        Assert.Equal(Black, bound.Surface[5, 90]);
        var report = Assert.Single(bound.Reports);
        Assert.Equal(SvgPositionBinding.UnavailableCode, report.Code);
        Assert.Null(report.X);
    }

    /// <summary>
    ///     Test that a binding placed before its image, bound to the image that paint order admits, resolves, and that the
    ///     images, the requests, and the work are the same as without the binding.
    /// </summary>
    [Fact]
    public void SvgCodec_Binding_ExhaustedBudget_BoundImageThatPaintOrderAdmits_ResolvesWithTheSameWork()
    {
        // Arrange: the fillers leave room for one image; the binding is a forward reference to p.png, which comes first
        var fillers = Fillers(FillersLeavingRoomForOne());
        var images = Picture("p.png", -250, 0) + Picture("q.png", 50, 0);
        var line = "<line x1='10' y1='90' x2='20' y2='90' stroke='black'{0}/>";
        using var unbound = Render(Doc(string.Format(line, string.Empty) + fillers + images));

        // Act
        using var bound = Render(Doc(string.Format(line, " cn:x2y2='#p node:a'") + fillers + images));

        // Assert: node:a is at 1,2 of the 4 by 4 picture fitted into the 300 by 300 square at -250,0
        Assert.Equal(1, unbound.Counters.Rejections);
        Assert.Equal(unbound.Requests, bound.Requests);
        Assert.Equal(1, bound.Requests.Count(request => request.StartsWith("p.png", StringComparison.Ordinal)));
        Assert.True(SamePixels(unbound.Surface, bound.Surface));
        var report = Assert.Single(bound.Reports);
        Assert.True(report.IsResolved, report.Message);
        Assert.Equal(-175, report.X!.Value, 3);
        Assert.Equal(150, report.Y!.Value, 3);
    }

    /// <summary>
    ///     Test that an image whose load fits the budget but whose effects do not is not drawn, and a binding to it is
    ///     unavailable. Before the fix the load was charged first, the binding resolved, and the effects then failed.
    /// </summary>
    [Fact]
    public void SvgCodec_Binding_ExhaustedBudget_ImageWhoseEffectsAreDeclined_IsUnavailable()
    {
        // Arrange: q.png has a filter, so it costs its load and its effects; the fillers leave room for its load only
        var filter = "<defs><filter id='f'>" + string.Concat(Enumerable.Repeat("<feOffset dx='1'/>", 6)) + "</filter></defs>";
        var q = Picture("q.png", 50, 0, "filter='url(#f)'");
        using var alone = Render(Doc(filter + q));
        using var filler = Render(Doc(Fillers(1)));
        var qCost = alone.Counters.Work;
        var fillerCost = filler.Counters.Work;
        var load = ((long)Side * Side) + ResolverCallOverhead;
        var count = (int)((CumulativeBudget - qCost) / fillerCost) + 1;
        var line = "<line x1='0' y1='90' x2='10' y2='90' stroke='black'{0}/>";
        using var unbound = Render(Doc(filter + Fillers(count) + q + string.Format(line, string.Empty)));

        // Act
        using var bound = Render(Doc(filter + Fillers(count) + q + string.Format(line, " cn:x2y2='#q node:a'")));

        // Assert: the room left is enough for the load but not for the whole image, which is declined once
        var room = CumulativeBudget - (count * fillerCost);
        Assert.True(room >= load && room < qCost, $"room {room}, load {load}, image {qCost}");
        Assert.Equal(1, unbound.Counters.Rejections);
        Assert.DoesNotContain(unbound.Requests, request => request.StartsWith("q.png", StringComparison.Ordinal));
        Assert.Equal(unbound.Requests, bound.Requests);
        Assert.Equal(unbound.Counters, bound.Counters);
        Assert.True(SamePixels(unbound.Surface, bound.Surface));
        var report = Assert.Single(bound.Reports);
        Assert.Equal(SvgPositionBinding.UnavailableCode, report.Code);
    }

    /// <summary>
    ///     Test that a binding is not reported resolved when the bound element's own effects, which charge more at the bound
    ///     coordinates than at the written ones, leave the image without budget in the final walk.
    /// </summary>
    [Fact]
    public void SvgCodec_Binding_ExhaustedBudget_BoundElementsOwnEffectsTakeTheImagesBudget_IsUnavailable()
    {
        // Arrange: a filtered line is tiny where it is written and large where q.png's node:a is, so it charges more once
        // it is bound; the fillers leave q.png exactly the budget the written line leaves it
        var filter = "<defs><filter id='f'>" + string.Concat(Enumerable.Repeat("<feOffset dx='1'/>", 6)) + "</filter></defs>";
        var q = Picture("q.png", 500, 500);
        var line = "<line x1='0' y1='0' x2='1' y2='1' stroke='black' filter='url(#f)'{0}/>";
        using var fixedCost = Render(Doc(filter + string.Format(line, string.Empty) + q));
        using var fillerOnly = Render(Doc(Fillers(1)));
        var fillerCost = fillerOnly.Counters.Work;
        var count = (int)((CumulativeBudget - fixedCost.Counters.Work) / fillerCost);
        var document = Doc(filter + string.Format(line, " cn:x2y2='#q node:a'") + Fillers(count) + q);
        using var unbound = Render(Doc(filter + string.Format(line, string.Empty) + Fillers(count) + q));

        // Act
        using var bound = Render(document);

        // Assert: q.png is drawn without the binding (the dry run's walk), so the binding resolved against it, but not in
        // the walk that paints the rewritten line, so the report says it is not available
        Assert.Equal(0, unbound.Counters.Rejections);
        Assert.Contains(bound.Requests, request => request.StartsWith("q.png", StringComparison.Ordinal));
        Assert.Equal(1, bound.Requests.Count(request => request.StartsWith("q.png", StringComparison.Ordinal)));
        var report = Assert.Single(bound.Reports);
        Assert.Equal(SvgPositionBinding.UnavailableCode, report.Code);
        Assert.Null(report.X);
        Assert.True(bound.Counters.Rejections > 0);
    }

    /// <summary>
    ///     Test that an image the dry run declined stays declined, and is not even charged, when the bound coordinates make an
    ///     earlier filtered element cheaper in the final walk: the bindings must not change which images are admitted.
    /// </summary>
    [Fact]
    public void SvgCodec_Binding_ExhaustedBudget_ImageDeclinedInTheDryRun_StaysDeclinedWhenBoundElementsGetCheaper()
    {
        // Arrange: a filtered line is large where it is written and small where p.png's node:a is, so it is cheaper once it is
        // bound; the fillers exceed the budget by less than that saving, so q.png (last) is declined in the dry run only
        var filter = "<defs><filter id='f'>" + string.Concat(Enumerable.Repeat("<feOffset dx='1'/>", 6)) + "</filter></defs>";
        var p = Picture("p.png", -250, 0);
        var q = Picture("q.png", 50, 0);
        var line = "<line x1='0' y1='0' x2='575' y2='650' stroke='black' filter='url(#f)'{0}/>";
        using var fixedCost = Render(Doc(filter + string.Format(line, string.Empty) + p + q));
        using var fillerOnly = Render(Doc(Fillers(1)));
        var fillerCost = fillerOnly.Counters.Work;
        var count = (int)((CumulativeBudget - fixedCost.Counters.Work) / fillerCost) + 1;
        using var unbound = Render(Doc(filter + string.Format(line, string.Empty) + p + Fillers(count) + q));

        // Act
        using var bound = Render(Doc(filter + string.Format(line, " cn:x2y2='#p node:a'") + p + Fillers(count) + q));

        // Assert: the baseline declines q.png once; with the binding the line is cheaper by more than the excess, yet q.png is
        // still not asked for, not charged (the rejection is only counted), and not drawn
        Assert.Equal(1, unbound.Counters.Rejections);
        Assert.Equal(unbound.Requests, bound.Requests);
        Assert.DoesNotContain(bound.Requests, request => request.StartsWith("q.png", StringComparison.Ordinal));
        Assert.True(bound.Counters.Work < unbound.Counters.Work);
        Assert.Equal(1, bound.Counters.Rejections);
        Assert.Equal(0, bound.Surface[75, 50].A);
        Assert.Equal(Red, bound.Surface[25, 50]);
        Assert.True(Assert.Single(bound.Reports).IsResolved);
    }

    /// <summary>
    ///     Test that a hidden image, which the painter never loads, is not loaded for a binding either, and that the
    ///     binding is unavailable.
    /// </summary>
    [Fact]
    public void SvgCodec_Binding_HiddenImage_IsNotLoadedAndIsUnavailable()
    {
        // Arrange
        var svg = Doc(Picture("p.png", 0, 0, "visibility='hidden'") + "<circle r='2' cn:center='#p node:a'/>");

        // Act
        using var rendered = Render(svg);

        // Assert
        Assert.Empty(rendered.Requests);
        var report = Assert.Single(rendered.Reports);
        Assert.Equal(SvgPositionBinding.UnavailableCode, report.Code);
    }

    /// <summary>
    ///     Test that the dry run reports nothing to the host: a feature that is not drawn is reported once, with the count of
    ///     a render without bindings, and every binding is reported once.
    /// </summary>
    [Fact]
    public void SvgCodec_Binding_DryRun_ReportsNothingToTheHost()
    {
        // Arrange: a text on a path is reported once as not drawn
        var textPath = "<path id='path' d='M0 50 L100 50'/><text id='t'><textPath href='#path'>AAA</textPath></text>";
        var reports = new List<SvgUnsupportedFeature>();
        var bindings = new List<SvgPositionBinding>();
        var svg = Doc("<image id='p' href='p.png' width='20' height='20'/>" + textPath + "<circle r='2' cn:center='#p node:a'/>");
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(svg));

        // Act
        using var surface = SvgCodec.Load(
            stream,
            100,
            100,
            null,
            new SvgLoadOptions
            {
                ImageResolver = new BudgetResolver(),
                UnsupportedFeatureHandler = reports.Add,
                BindingHandler = bindings.Add,
                UseSystemFonts = false
            });

        // Assert
        var report = Assert.Single(reports);
        Assert.Equal(SvgUnsupportedFeature.TextNotDrawnCode, report.Code);
        Assert.Equal(1, report.Count);
        Assert.Single(bindings);
    }
}
