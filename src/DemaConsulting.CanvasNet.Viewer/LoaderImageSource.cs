using System.Collections.ObjectModel;
using System.Globalization;
using System.Runtime.ExceptionServices;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.MathMl;
using DemaConsulting.CanvasNet.Mermaid;
using DemaConsulting.CanvasNet.Positions;
using DemaConsulting.CanvasNet.Scad;
using DemaConsulting.CanvasNet.VegaLite;
using DemaConsulting.CanvasNet.Viewer.Imaging;

namespace DemaConsulting.CanvasNet.Viewer;

/// <summary>
///     The options of a direct render by <see cref="CanvasNetViewer"/> that the built-in sources understand, and the
///     facts the source reports back.
/// </summary>
/// <remarks>
///     A direct render has no link, so the page and the other options of the caller reach the source through
///     <see cref="ImageSourceRequest.Options"/> (see <see cref="IImageSourceOptions"/>); the facts the render learned
///     (the page that was drawn, how many pages the file has, the anchors of a model) come back in the same object,
///     because <see cref="ImageSourceResult"/> has no place for them. One instance serves one render.
/// </remarks>
internal sealed class DirectRenderOptions : IImageSourceOptions
{
    /// <summary>
    ///     Gets the 1-based page to draw.
    /// </summary>
    public int Page { get; init; } = 1;

    /// <summary>
    ///     Gets the resolution of a document page in dots per inch, or <see langword="null"/> for 96.
    /// </summary>
    public double? Dpi { get; init; }

    /// <summary>
    ///     Gets the color transparent areas are flattened over, or <see langword="null"/> for the default of the loader,
    ///     the same as the command-line tool's: <see cref="SourceLoader.DefaultVectorBackground"/> for a vector source (a
    ///     PlantUML diagram and a Vega-Lite chart keep their own background) and no flattening for a raster.
    /// </summary>
    public Rgba32? Background { get; init; }

    /// <summary>
    ///     Gets how a model is evaluated and viewed, or <see langword="null"/> for the library's choice.
    /// </summary>
    public ScadViewOptions? Scad { get; init; }

    /// <summary>
    ///     Gets the values of the parameters of a chart, or <see langword="null"/> for the defaults of its specification.
    /// </summary>
    public ChartOptions? VegaLite { get; init; }

    /// <summary>
    ///     Gets the options of a Mermaid diagram (its theme), or <see langword="null"/> for the default.
    /// </summary>
    public DiagramOptions? Mermaid { get; init; }

    /// <summary>
    ///     Gets the options of a MathML equation (its display mode), or <see langword="null"/> for the document's own.
    /// </summary>
    public EquationOptions? MathMl { get; init; }

    /// <summary>
    ///     Gets the factor applied to the natural size of a vector source, or <see langword="null"/> for 1.
    /// </summary>
    public double? Scale { get; init; }

    /// <summary>
    ///     Gets the text of the fragment that names what to draw (the text after the <c>#</c> of a link), or an empty text. It
    ///     is read against the kind of the file once the file is opened, and what it chooses replaces the typed options above.
    /// </summary>
    public string FragmentText { get; init; } = string.Empty;

    /// <summary>
    ///     Gets or sets the page that was drawn (set by the source).
    /// </summary>
    public int DrawnPage { get; set; } = 1;

    /// <summary>
    ///     Gets or sets the number of pages the file has (set by the source).
    /// </summary>
    public int PageCount { get; set; } = 1;

    /// <summary>
    ///     Gets or sets a value indicating whether the file is a vector source (set by the source), so a fit of the viewer
    ///     gives its margin the same default background as the picture.
    /// </summary>
    public bool IsVector { get; set; }

    /// <summary>
    ///     Gets or sets the anchors a model declared (set by the source).
    /// </summary>
    public IReadOnlyList<SourceAnchor> Anchors { get; set; } = [];

    /// <summary>
    ///     Gets the selectors of the feature positions to report, or <see langword="null"/> for none.
    /// </summary>
    public PositionSelection? Positions { get; init; }

    /// <summary>
    ///     Gets or sets the feature positions a diagram or a chart reported (set by the source).
    /// </summary>
    public IReadOnlyList<ImagePosition> ReportedPositions { get; set; } = [];

    /// <summary>
    ///     Gets or sets a value indicating whether matching positions were left out because of the cap (set by the source).
    /// </summary>
    public bool PositionsTruncated { get; set; }
}

/// <summary>
///     The built-in <see cref="IImageSource"/> of <see cref="CanvasNetViewer"/>: it draws the bytes of a link with
///     <see cref="SourceLoader"/>, the same code the <c>canvasnet</c> tool uses for a file on the command line, so a
///     file embedded in an SVG document and a file rendered directly are drawn by one implementation.
/// </summary>
/// <remarks>
///     <para>
///         <b>Why an adapter.</b> The format packages cannot call <see cref="SourceLoader"/> (the viewer depends on
///         them), so their own <see cref="IImageSource"/> classes (<c>PdfImageSource</c>, ...) stay stand-alone
///         providers. This class claims exactly what the matching package source claims (name, extensions, schemes), so
///         the extension table, the precedence and the extension drift tests are unchanged.
///     </para>
///     <para>
///         <b>An embedded file</b> is drawn with the defaults of an embed: a transparent background (a chart keeps its
///         own), a page fitted inside the placement and returned at the fitted size, a raster at its natural size and
///         upright, <see cref="ImageSourceRequest.ThrowOnUnsupportedFeature"/> as <see cref="SourceOptions.Strict"/>,
///         and the page, slide or view the fragment of the link names (<c>#page=2</c>, <c>#slide=2</c>,
///         <c>#view=front</c>, and the angles of a model, <c>#azimuth=30&amp;elevation=20</c>, like <c>--azimuth</c> and
///         <c>--elevation</c>), the variables it sets for a model (<c>#def.width=20</c>, like <c>-D width=20</c>) and the
///         parameters it sets for a chart (<c>#param.threshold=5</c>, like <c>--param threshold=5</c>; a name the chart
///         does not declare is the warning <c>vl-param-unknown</c>, not an error) and the theme it names for a Mermaid
///         diagram (<c>#theme=dark</c>, like <c>--theme dark</c>). It never inherits the options of its
///         embedding file. <b>A direct render</b> gets its options
///         from <see cref="DirectRenderOptions"/>, and without a background color the default of the loader (opaque
///         white for a vector source, as the tool).
///     </para>
///     <para>
///         <b>Failures.</b> A page that does not exist or a fragment value that cannot be used is an
///         <see cref="ImageSourceRefusedException"/>. A failure of an <b>embedded</b> file that the loader mapped to a
///         <see cref="ViewerException"/> is thrown as the original library exception (so the documented
///         <see cref="Exception.InnerException"/> of an <see cref="ImageSourceException"/> types hold, and the embedding
///         render maps it again with the same mapping); a <see cref="ViewerException"/> that has no original (a size
///         limit, a model whose include is missing) is thrown as it is. The failure of the file of a <b>direct</b>
///         render (<see cref="DirectRenderOptions"/>) is always thrown as the mapped <see cref="ViewerException"/>, with
///         its code, location and detail code and the library exception as its inner exception. The class is immutable
///         and thread-safe.
///     </para>
///     <para>
///         <b>Limits.</b> The resource limits of a chart and a diagram (<see cref="SourceLoader.SourceLimits"/>) are
///         fixed when the source is created: <see cref="CanvasNetViewer"/> creates sources with the limits of
///         <see cref="ViewerRenderOptions"/> for one render (<see cref="WithLimits"/>), so the probe and the render of
///         the file and of every file it embeds, at any level, use them.
///     </para>
/// </remarks>
internal sealed class LoaderImageSource : IImageSource, IFragmentImageSource
{
    /// <summary>
    ///     The transparent color embedded pictures are drawn over, so the embedding document shows through.
    /// </summary>
    private static readonly Rgba32 Transparent = new(0, 0, 0, 0);

    /// <summary>
    ///     The number of bytes at the start of a file that decide whether it is a raster image.
    /// </summary>
    private const int HeaderLength = 4096;

    /// <summary>
    ///     The fragment parameter that turns the view of a model about the Z axis, like <c>--azimuth</c>.
    /// </summary>
    private const string AzimuthParameter = "azimuth";

    /// <summary>
    ///     The fragment parameter that raises the eye of the view of a model above the XY plane, like <c>--elevation</c>.
    /// </summary>
    private const string ElevationParameter = "elevation";

    /// <summary>
    ///     The fragment parameter that chooses the projection of the view of a model, like <c>--projection</c>.
    /// </summary>
    internal const string ProjectionParameter = "projection";

    /// <summary>
    ///     The source whose name, extensions and schemes this source claims.
    /// </summary>
    private readonly IImageSource _claims;

    /// <summary>
    ///     The kinds of file this source draws.
    /// </summary>
    private readonly SourceKind[] _kinds;

    /// <summary>
    ///     The fragment parameters that choose the page, for a document; empty for every other source.
    /// </summary>
    private readonly string[] _pageParameters;

    /// <summary>
    ///     Whether the fragment parameters <c>view</c>, <c>azimuth</c>, <c>elevation</c>, and <c>projection</c> choose and
    ///     turn the viewpoint of a model.
    /// </summary>
    private readonly bool _acceptsView;

    /// <summary>
    ///     The prefixes of the fragment parameters that are named by the author of the link: <c>def.</c> for a model,
    ///     <c>param.</c> for a chart, none for every other source.
    /// </summary>
    private readonly string[] _prefixes;

    /// <summary>
    ///     Whether the fragment parameter <c>theme</c> chooses the theme of a Mermaid diagram.
    /// </summary>
    private readonly bool _acceptsTheme;

    /// <summary>
    ///     Whether the fragment parameter <c>display</c> chooses the display mode of a MathML equation.
    /// </summary>
    private readonly bool _acceptsDisplay;

    /// <summary>
    ///     The resource limits of a chart and a diagram that this source draws with, at every level of nesting.
    /// </summary>
    private readonly SourceLoader.SourceLimits _limits;

    /// <summary>
    ///     The sink that takes the SVG of a link instead of its pixels when it is armed, or <see langword="null"/> when the
    ///     source always draws pixels (every source but those of an <see cref="SvgFlattener"/> flatten).
    /// </summary>
    private readonly VectorSink? _vectorSink;
    /// <summary>
    ///     Initializes a new instance of the <see cref="LoaderImageSource"/> class.
    /// </summary>
    /// <param name="claims">The package source whose name, extensions and schemes this source claims.</param>
    /// <param name="kinds">The kinds of file the source draws; one, or the raster kinds.</param>
    /// <param name="pageParameters">The fragment parameters that choose the page; empty when the source has no pages.</param>
    /// <param name="acceptsView">Whether the fragment parameters <c>view</c>, <c>azimuth</c>, <c>elevation</c>, and <c>projection</c> choose and turn a viewpoint.</param>
    /// <param name="limits">The resource limits of a chart and a diagram, or <see langword="null"/> for the library defaults.</param>
    /// <remarks>
    ///     The parameters that only one kind takes are added by the kind: <c>def.</c> for a model, <c>param.</c> for a chart,
    ///     <c>theme</c> for a Mermaid diagram, and <c>display</c> for a MathML equation; a PlantUML diagram takes no parameter
    ///     of its own.
    /// </remarks>
    public LoaderImageSource(IImageSource claims, SourceKind[] kinds, string[] pageParameters, bool acceptsView, SourceLoader.SourceLimits? limits = null)
        : this(claims, kinds, pageParameters, acceptsView, limits, null)
    {
    }

    /// <summary>
    ///     Initializes a new instance of the <see cref="LoaderImageSource"/> class that can hand the SVG of a picture to a
    ///     <see cref="VectorSink"/>.
    /// </summary>
    /// <param name="claims">The package source whose name, extensions and schemes this source claims.</param>
    /// <param name="kinds">The kinds of file the source draws; one, or the raster kinds.</param>
    /// <param name="pageParameters">The fragment parameters that choose the page; empty when the source has no pages.</param>
    /// <param name="acceptsView">Whether the fragment parameters <c>view</c>, <c>azimuth</c>, <c>elevation</c>, and <c>projection</c> choose and turn a viewpoint.</param>
    /// <param name="limits">The resource limits of a chart and a diagram, or <see langword="null"/> for the library defaults.</param>
    /// <param name="vectorSink">The sink that takes the SVG of the links it claims, or <see langword="null"/> to always draw pixels.</param>
    private LoaderImageSource(
        IImageSource claims,
        SourceKind[] kinds,
        string[] pageParameters,
        bool acceptsView,
        SourceLoader.SourceLimits? limits,
        VectorSink? vectorSink)
    {
        _vectorSink = vectorSink;
        _claims = claims;
        _kinds = kinds;
        _pageParameters = pageParameters;
        _acceptsView = acceptsView;
        _limits = limits ?? SourceLoader.SourceLimits.Default;
        _acceptsTheme = kinds is [SourceKind.Mermaid];
        _acceptsDisplay = kinds is [SourceKind.MathMl];
        FragmentParameters = new ReadOnlyCollection<string>(
            [
                .. pageParameters,
                .. acceptsView ? new[] { "view", AzimuthParameter, ElevationParameter, ProjectionParameter } : [],
                .. _acceptsTheme ? new[] { MermaidImageSource.ThemeParameter } : [],
                .. _acceptsDisplay ? new[] { MathMlImageSource.DisplayParameter } : []
            ]);
        if (kinds is [SourceKind.Scad])
        {
            _prefixes = [ScadImageSource.DefinePrefix];
        }
        else
        {
            _prefixes = kinds is [SourceKind.VegaLite] ? [VegaLiteImageSource.ParameterPrefix] : [];
        }
        FragmentParameterPrefixes = new ReadOnlyCollection<string>(_prefixes);
    }

    /// <inheritdoc />
    public string Name => _claims.Name;

    /// <inheritdoc />
    public IReadOnlyList<string> Extensions => _claims.Extensions;

    /// <inheritdoc />
    public IReadOnlyList<string> Schemes => _claims.Schemes;

    /// <inheritdoc />
    public IReadOnlyList<string> FragmentParameters { get; }

    /// <inheritdoc />
    public IReadOnlyList<string> FragmentParameterPrefixes { get; }

    /// <summary>
    ///     Creates a source that claims and draws what this one does, with other resource limits of a chart and a diagram.
    /// </summary>
    /// <param name="limits">The limits; they apply to the file of a direct render and to every file drawn through the same resolver.</param>
    /// <returns>The new source.</returns>
    internal LoaderImageSource WithLimits(SourceLoader.SourceLimits limits)
    {
        return new LoaderImageSource(_claims, _kinds, _pageParameters, _acceptsView, limits, _vectorSink);
    }

    /// <summary>
    ///     Creates a source that claims and draws what this one does, and writes the picture of a link as SVG into a sink
    ///     when the sink is armed and the kind of the file can be written as SVG.
    /// </summary>
    /// <param name="sink">The sink; <see cref="SvgFlattener"/> arms it for each link it keeps as vector.</param>
    /// <returns>The new source, with the same limits.</returns>
    internal LoaderImageSource WithVectorSink(VectorSink sink)
    {
        return new LoaderImageSource(_claims, _kinds, _pageParameters, _acceptsView, _limits, sink);
    }

    /// <summary>
    ///     Draws the page of the file of a request that the fragment (or the direct options) names.
    /// </summary>
    /// <param name="request">The request; it must carry the bytes of a file (<see cref="ImageSourceRequest.HasContent"/>).</param>
    /// <returns>The picture, its notes and its text, with the format name.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is null.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the request has no file content.</exception>
    /// <exception cref="ImageSourceRefusedException">Thrown when the page does not exist or a fragment value is not usable.</exception>
    /// <exception cref="ImageSourceBudgetException">Thrown, before drawing, when the picture does not fit in the pixel budget.</exception>
    /// <exception cref="OperationCanceledException">Thrown when the request is canceled.</exception>
    /// <exception cref="ViewerException">
    ///     Thrown for a failure that has no library exception behind it (a size limit, a missing include), and for every
    ///     failure of the file of a direct render, with the library exception as its inner exception.
    /// </exception>
    public ImageSourceResult Render(ImageSourceRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        request.CancellationToken.ThrowIfCancellationRequested();
        if (!request.HasContent)
        {
            throw new InvalidOperationException(
                $"The request for '{request.Href}' has no file content; a {Name} file is read from a file, not by URI scheme.");
        }

        try
        {
            return Draw(request);
        }
        catch (ViewerException ex) when (ex.InnerException is not null && request.Options is not DirectRenderOptions)
        {
            // An embedded picture fails with the library's own exception, which the resolver wraps for the documented
            // ImageSourceException contract; the embedding render maps it again with the same mapping. A direct render
            // keeps the mapped ViewerException, so the caller of CanvasNetViewer.Render gets its code and location
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
    }

    /// <summary>
    ///     Draws the file of a request with the loader.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The picture and what the loader reported.</returns>
    private ImageSourceResult Draw(ImageSourceRequest request)
    {
        // The file is read from memory, in the folder the resolver found it in, so its includes resolve beside it under the policy of the request
        var input = request.Resources is { } resources
            ? SourceLoader.SourceInput.FromResources(request.Content, request.FileName!, resources, request.Referrer)
            : SourceLoader.SourceInput.FromMemory(request.Content, request.FileName!, request.Directory);
        var kind = FindKind(request);
        var direct = request.Options as DirectRenderOptions;
        var options = CreateOptions(request, kind, direct);

        // A picture that cannot fit is refused from its header, before the header read below can allocate it (a GIF is
        // decoded to be described); the loader charges it for real later
        if (!kind.IsVector())
        {
            var (declaredWidth, declaredHeight) = SourceLoader.Read(input.Name, kind, () => SourceLoader.ReadDeclaredRasterSize(input, kind));
            var declared = (long)declaredWidth * declaredHeight;
            if (declared > request.RemainingPixels)
            {
                throw new ImageSourceBudgetException(declared, request.RemainingPixels);
            }
        }

        using var opened = SourceLoader.OpenInput(input, kind, request.FileAccess, _limits);
        var info = opened.Info;

        // The fragment of a direct render is read against the kind of the file now that its facts are known, so a file is
        // opened once; what it chooses replaces the typed options
        if (direct is { FragmentText.Length: > 0 })
        {
            var named = InputSelection.Create(direct.FragmentText, request.FileName!, request.FileName! + "#" + direct.FragmentText, info);
            info = info with { Selection = named };
            options = named.ApplyTo(options);
        }
        if (options.Page < 1 || options.Page > info.PageCount)
        {
            throw new ImageSourceRefusedException(FolderImageResolver.PageOutOfRangeCode, DescribeMissingPage(kind, options.Page, info.PageCount));
        }

        var context = new SourceLoader.LoadContext
        {
            CancellationToken = request.CancellationToken,
            Charge = request.EnsureWithinBudget,
            UseScopedResolver = true,
            ScopedResolver = request.Resolver,
            ReturnFittedPage = true,
            Limits = _limits,

            // An embedded picture asked for the positions of its bindings leaves "matched nothing" to the bindings
            WarnUnmatchedPositions = direct is not null
        };

        // A flatten keeps a picture that can be written as SVG as vector: the SVG is written with the options the pixels
        // would be drawn with, and handed over beside a one-pixel surface. A link whose positions are asked for is drawn
        // as pixels, because the positions are positions in pixels
        if (direct is null && request.Positions is null && _vectorSink is { } sink && SourceLoader.CanWriteSvg(kind) && kind != SourceKind.Svg
            && sink.TryClaim())
        {
            var page = SourceLoader.LoadSvgOutput(info, options, input, context);

            // The picture is charged as the pixels it stands for, as the loaders charge the surface of a raster picture, so
            // many or huge vector links reach the pixel budget of the resolver like any other picture
            context.ChargeSurface(page.Width, page.Height);
            sink.Store(new VectorPicture(
                page.Document ?? throw new InvalidOperationException("The SVG of a picture was not written from a typed model."),
                page.Width,
                page.Height,
                kind.ToFormatName(),
                System.Text.Encoding.UTF8.GetByteCount(page.Svg)));
            return new ImageSourceResult(new Surface(1, 1))
            {
                Format = kind.ToFormatName(),
                Diagnostics = [.. page.Diagnostics.Select(ToDiagnostic)]
            };
        }

        using var pages = SourceLoader.OpenInputPages(input, info, options, context, opened);
        var loaded = pages.ReadPage(options.Page);

        // The loaded source only owns the surface, which now belongs to the result
        if (direct is not null)
        {
            direct.DrawnPage = options.Page;
            direct.PageCount = info.PageCount;
            direct.IsVector = kind.IsVector();
            direct.Anchors = loaded.Anchors;
            direct.ReportedPositions = loaded.Positions;
            direct.PositionsTruncated = loaded.PositionsTruncated;
        }

        // The positions of an embedded picture, when its document asked for them: a diagram and a chart report their
        // features, a model its anchors; the other kinds report none
        var (positions, truncated) = request.Positions is not { } selection
            ? (null, false)
            : kind switch
            {
                SourceKind.Mermaid or SourceKind.VegaLite => (loaded.Positions, loaded.PositionsTruncated),
                SourceKind.Scad => AnchorPositions(loaded.Anchors, selection),
                _ => ((IReadOnlyList<ImagePosition>?)null, false)
            };
        return new ImageSourceResult(loaded.Surface)
        {
            Format = kind.ToFormatName(),
            Diagnostics = [.. loaded.Diagnostics.Select(ToDiagnostic)],
            Echo = loaded.Echo,
            Positions = positions,
            PositionsTruncated = truncated
        };
    }

    /// <summary>
    ///     Turns the anchors of a model into positions of the kind <c>anchor</c> (the id is the anchor name) and keeps the
    ///     ones a selection wants.
    /// </summary>
    /// <param name="anchors">The anchors the model declared, with their pixels in the render.</param>
    /// <param name="selection">The selection.</param>
    /// <returns>The kept positions, in declaration order, and whether matches were cut by the cap.</returns>
    /// <remarks>
    ///     An anchor that cannot be projected has no pixel; its position has none either. The box of a projected anchor is
    ///     the point itself (zero size).
    /// </remarks>
    internal static (IReadOnlyList<ImagePosition>? Positions, bool Truncated) AnchorPositions(IReadOnlyList<SourceAnchor> anchors, PositionSelection selection)
    {
        var collector = new PositionCollector(selection);
        foreach (var anchor in anchors)
        {
            var pixel = anchor.PixelX is { } x && anchor.PixelY is { } y ? new PositionPoint(x, y) : (PositionPoint?)null;
            collector.Offer(new ImagePosition("anchor", anchor.Name)
            {
                Pixel = pixel,
                Box = pixel is { } point ? new PositionBox(point.X, point.Y, 0, 0) : null
            });
        }

        return ([.. collector.Positions], collector.Truncated);
    }

    /// <summary>
    ///     Gets the only kind of file this source draws, or <see langword="null"/> for the raster source, whose kind the bytes say.
    /// </summary>
    internal SourceKind? SingleKind => _kinds.Length == 1 ? _kinds[0] : null;

    /// <summary>
    ///     Tells whether this source draws a kind of file.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns><see langword="true"/> when the kind is one of the kinds this source draws.</returns>
    internal bool Draws(SourceKind kind)
    {
        return _kinds.Contains(kind);
    }

    /// <summary>
    ///     Reads the page a fragment names.
    /// </summary>
    /// <param name="fragment">The fragment of the link or of the input.</param>
    /// <returns>The 1-based page, or <see langword="null"/> when the source has no pages or the fragment names none.</returns>
    /// <exception cref="ImageSourceRefusedException">Thrown with the invalid-fragment code when the value is not a whole number of 1 or more.</exception>
    internal int? ReadPage(ImageFragment fragment)
    {
        return fragment.GetPositiveInt32(_pageParameters);
    }

    /// <summary>
    ///     Finds the kind of the file of a request.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The only kind of this source, or for a raster the kind its signature bytes say (whatever the name says).</returns>
    /// <exception cref="InvalidDataException">Thrown when a raster source is given bytes that are not a raster image.</exception>
    private SourceKind FindKind(ImageSourceRequest request)
    {
        if (_kinds.Length == 1)
        {
            return _kinds[0];
        }

        var header = request.Content.Span[..Math.Min(request.Content.Length, HeaderLength)];
        return SourceLoader.DetectRasterSignature(header) ?? throw new InvalidDataException("The data is not a recognized image format.");
    }

    /// <summary>
    ///     Creates the loading options of a request.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="kind">The kind of the file.</param>
    /// <param name="direct">The options of a direct render, or <see langword="null"/> for a link in a document.</param>
    /// <returns>The options.</returns>
    /// <exception cref="ImageSourceRefusedException">Thrown when a fragment value cannot be used.</exception>
    private SourceOptions CreateOptions(ImageSourceRequest request, SourceKind kind, DirectRenderOptions? direct)
    {
        // A vector source is drawn at the placement; a raster comes back at its own size, and the caller fits it
        var vector = kind.IsVector();
        var page = direct?.Page ?? ReadPage(request.Fragment) ?? 1;
        var scad = direct?.Scad ?? ReadScad(request.Fragment);
        var chart = direct?.VegaLite ?? ReadChart(request.Fragment);
        return new SourceOptions
        {
            Page = page,
            Dpi = direct?.Dpi,
            Strict = request.ThrowOnUnsupportedFeature,
            FileAccess = request.FileAccess,
            Width = vector && request.PixelWidth is { } w ? Math.Clamp(w, 1, Surface.MaxDimension) : null,
            Height = vector && request.PixelHeight is { } h ? Math.Clamp(h, 1, Surface.MaxDimension) : null,
            // The file of a direct render gets the caller's color or the loader default (as the tool); an embedded picture
            // stays transparent, so the embedding document shows through
            Background = direct is not null ? direct.Background : DefaultBackground(kind),
            Scad = scad,
            VegaLite = chart,
            Mermaid = direct?.Mermaid ?? ReadDiagram(request.Fragment),
            MathMl = direct?.MathMl ?? ReadEquation(request.Fragment),
            Scale = vector ? direct?.Scale : null,

            // The file a caller renders directly reports what its --positions select; a picture a document embeds reports
            // only what the position bindings of that document select (ImageSourceRequest.Positions)
            Positions = direct?.Positions ?? request.Positions
        };
    }

    /// <summary>
    ///     Gets the color a picture that a document embeds is drawn over (a direct render uses the loader default instead).
    /// </summary>
    /// <param name="kind">The kind of the file.</param>
    /// <returns>Transparent for a vector source, so the embedding document shows through; <see langword="null"/> for a chart (it keeps its own background) and for a raster (it is not flattened).</returns>
    private static Rgba32? DefaultBackground(SourceKind kind)
    {
        return kind.IsVector() && kind != SourceKind.VegaLite ? Transparent : null;
    }

    /// <summary>
    ///     Reads how a model is viewed and evaluated from a fragment: the viewpoint of <c>view=</c>, the angles of
    ///     <c>azimuth=</c> and <c>elevation=</c> that turn it, the projection of <c>projection=</c>, and the variables of
    ///     every <c>def.&lt;name&gt;=&lt;value&gt;</c>.
    /// </summary>
    /// <param name="fragment">The fragment of the link.</param>
    /// <returns>The options, or <see langword="null"/> when the source takes none or the fragment sets none.</returns>
    /// <exception cref="ImageSourceRefusedException">Thrown with the invalid-fragment code when a value cannot be used.</exception>
    internal ScadViewOptions? ReadScad(ImageFragment fragment)
    {
        var view = ReadView(fragment);
        if (!_prefixes.Contains(ScadImageSource.DefinePrefix))
        {
            return view;
        }

        var defines = ImageParameterValues.ReadVariables(fragment, ScadImageSource.DefinePrefix);
        if (defines.Count == 0)
        {
            return view;
        }

        try
        {
            // The library says which variable names it accepts, so it is asked rather than guessed
            _ = new ScadEvaluationOptions { Variables = defines };
        }
        catch (ArgumentException ex)
        {
            throw new ImageSourceRefusedException(
                FolderImageResolver.FragmentInvalidCode,
                $"a '{ScadImageSource.DefinePrefix}' fragment parameter is not valid: {Shorten(ex.Message)}");
        }

        return (view ?? new ScadViewOptions()) with { Defines = defines };
    }

    /// <summary>
    ///     Reads the parameters of a chart from the <c>param.&lt;name&gt;=&lt;value&gt;</c> parameters of a fragment.
    /// </summary>
    /// <param name="fragment">The fragment of the link.</param>
    /// <returns>The options, or <see langword="null"/> when the source is not a chart or the fragment sets none.</returns>
    /// <exception cref="ImageSourceRefusedException">Thrown with the invalid-fragment code when a value cannot be used.</exception>
    internal ChartOptions? ReadChart(ImageFragment fragment)
    {
        if (!_prefixes.Contains(VegaLiteImageSource.ParameterPrefix))
        {
            return null;
        }

        var parameters = ImageParameterValues.ReadParameters(fragment, VegaLiteImageSource.ParameterPrefix);
        if (parameters.Count == 0)
        {
            return null;
        }

        try
        {
            // The library says which values it accepts, so it is asked rather than guessed
            _ = new VegaLiteRenderOptions { Parameters = parameters };
        }
        catch (ArgumentException ex)
        {
            throw new ImageSourceRefusedException(
                FolderImageResolver.FragmentInvalidCode,
                $"a '{VegaLiteImageSource.ParameterPrefix}' fragment parameter is not valid: {Shorten(ex.Message)}");
        }

        // A link is not a command line: a name the chart does not declare is a warning and the chart is drawn without it
        return new ChartOptions { Parameters = parameters, WarnOnUnknownParameters = true };
    }

    /// <summary>
    ///     Reads the theme of a Mermaid diagram from the <c>theme=</c> parameter of a fragment.
    /// </summary>
    /// <param name="fragment">The fragment of the link or of the input.</param>
    /// <returns>The options, or <see langword="null"/> when the source is not a diagram or the fragment names no theme.</returns>
    /// <exception cref="ImageSourceRefusedException">Thrown with the invalid-fragment code when the value is not a Mermaid theme.</exception>
    internal DiagramOptions? ReadDiagram(ImageFragment fragment)
    {
        if (!_acceptsTheme || fragment.GetValue(MermaidImageSource.ThemeParameter) is not { } name)
        {
            return null;
        }

        return SourceLoader.FindMermaidTheme(name) is { } theme
            ? new DiagramOptions { Theme = theme }
            : throw new ImageSourceRefusedException(
                FolderImageResolver.FragmentInvalidCode,
                $"the fragment parameter '{MermaidImageSource.ThemeParameter}' must be one of {string.Join(", ", MermaidRenderOptions.ThemeNames)}, not {Show(name)}");
    }

    /// <summary>
    ///     Reads the display mode of a MathML equation from the <c>display=</c> parameter of a fragment.
    /// </summary>
    /// <param name="fragment">The fragment of the link or of the input.</param>
    /// <returns>The options, or <see langword="null"/> when the source is not an equation or the fragment names no display mode.</returns>
    /// <exception cref="ImageSourceRefusedException">Thrown with the invalid-fragment code when the value is not <c>block</c> or <c>inline</c>.</exception>
    /// <remarks>The value is matched ASCII case-insensitively after trimming, as the library matches it.</remarks>
    internal EquationOptions? ReadEquation(ImageFragment fragment)
    {
        if (!_acceptsDisplay || fragment.GetValue(MathMlImageSource.DisplayParameter) is not { } value)
        {
            return null;
        }

        var text = value.Trim();
        if (text.Equals("block", StringComparison.OrdinalIgnoreCase))
        {
            return new EquationOptions { Display = MathMlDisplay.Block };
        }

        return text.Equals("inline", StringComparison.OrdinalIgnoreCase)
            ? new EquationOptions { Display = MathMlDisplay.Inline }
            : throw new ImageSourceRefusedException(
                FolderImageResolver.FragmentInvalidCode,
                $"the fragment parameter '{MathMlImageSource.DisplayParameter}' must be block or inline, not {Show(value)}");
    }

    /// <summary>
    ///     Puts a message of a library on one line and cuts it at 160 characters.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <returns>The shortened message.</returns>
    private static string Shorten(string message)
    {
        var line = string.Join(' ', message.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

        // The name of the argument that an ArgumentException appends means nothing to the author of a link
        var argument = line.LastIndexOf(" (Parameter '", StringComparison.Ordinal);
        line = argument > 0 ? line[..argument] : line;
        return line.Length > 160 ? line[..160] + "..." : line;
    }

    /// <summary>
    ///     Reads the viewpoint a fragment names, the angles that turn it, and the projection.
    /// </summary>
    /// <remarks>
    ///     As on the command line, <c>view=</c> chooses the named view (iso without one) and <c>azimuth=</c> and
    ///     <c>elevation=</c> replace its angles, as <c>--azimuth</c> and <c>--elevation</c> replace the angles of
    ///     <c>--view</c>; any of the three makes the view explicit, so it wins over the viewport variables of the model.
    ///     <c>projection=</c> takes the values of <c>--projection</c> (<c>ortho</c>, <c>orthographic</c>, or
    ///     <c>perspective</c>, in any case); it chooses only the projection, so alone it leaves the view to the model.
    /// </remarks>
    /// <param name="fragment">The fragment of the link.</param>
    /// <returns>The options that choose the viewpoint, or <see langword="null"/> when the source takes none or the fragment names none of the four.</returns>
    /// <exception cref="ImageSourceRefusedException">
    ///     Thrown with the invalid-fragment code when the name is not a viewpoint, an angle is not a number of degrees
    ///     (an elevation outside -90 to 90 included), or the projection is not one of the projections (an empty value
    ///     included).
    /// </exception>
    private ScadViewOptions? ReadView(ImageFragment fragment)
    {
        if (!_acceptsView)
        {
            return null;
        }

        // Read the four parameters, the view first; none of them leaves the view to the model
        var name = fragment.GetValue("view");
        if (name is not null && !SourceLoader.ScadViews.Any(v => string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ImageSourceRefusedException(
                FolderImageResolver.FragmentInvalidCode,
                $"the fragment parameter 'view' must be one of {string.Join(", ", SourceLoader.ScadViews.Select(v => v.Name))}, not {Show(name)}");
        }

        var azimuth = ReadDegrees(fragment, AzimuthParameter, double.NegativeInfinity, double.PositiveInfinity);
        var elevation = ReadDegrees(fragment, ElevationParameter, -90, 90);
        var perspective = ReadPerspective(fragment);
        if (name is null && azimuth is null && elevation is null && perspective is null)
        {
            return null;
        }

        // An azimuth is normalized to 0 up to 360, as --azimuth is, so the result reports the same angle
        if (azimuth is { } turn)
        {
            var normalized = turn % 360;
            azimuth = normalized < 0 ? normalized + 360 : normalized;
        }

        return new ScadViewOptions
        {
            View = name ?? SourceLoader.DefaultScadView,
            ViewGiven = name is not null,
            Azimuth = azimuth,
            Elevation = elevation,
            Perspective = perspective ?? false
        };
    }

    /// <summary>
    ///     Reads the projection a fragment names, with the words of <c>--projection</c>.
    /// </summary>
    /// <param name="fragment">The fragment of the link.</param>
    /// <returns>
    ///     <see langword="true"/> for <c>perspective</c>, <see langword="false"/> for <c>ortho</c> or <c>orthographic</c>
    ///     (any case), or <see langword="null"/> when the fragment does not have the parameter.
    /// </returns>
    /// <exception cref="ImageSourceRefusedException">Thrown with the invalid-fragment code when the value is any other word or empty.</exception>
    private static bool? ReadPerspective(ImageFragment fragment)
    {
        if (fragment.GetValue(ProjectionParameter) is not { } text)
        {
            return null;
        }

        if (string.Equals(text, "perspective", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.Equals(text, "ortho", StringComparison.OrdinalIgnoreCase) || string.Equals(text, "orthographic", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        throw new ImageSourceRefusedException(
            FolderImageResolver.FragmentInvalidCode,
            $"the fragment parameter '{ProjectionParameter}' must be one of ortho, orthographic, perspective, not {Show(text)}");
    }

    /// <summary>
    ///     Reads an angle of a fragment in degrees.
    /// </summary>
    /// <remarks>
    ///     The value is a finite number in the invariant culture (<c>30</c>, <c>-12.5</c>, <c>1e2</c>), without a unit,
    ///     like the number attributes of the Pandoc filter.
    /// </remarks>
    /// <param name="fragment">The fragment of the link.</param>
    /// <param name="name">The name of the parameter: <see cref="AzimuthParameter"/> or <see cref="ElevationParameter"/>.</param>
    /// <param name="minimum">The smallest angle allowed; negative infinity for none.</param>
    /// <param name="maximum">The largest angle allowed; positive infinity for none.</param>
    /// <returns>The angle as written, or <see langword="null"/> when the fragment does not have the parameter.</returns>
    /// <exception cref="ImageSourceRefusedException">
    ///     Thrown with the invalid-fragment code when the value is empty, not a number, not finite, or outside
    ///     <paramref name="minimum"/> to <paramref name="maximum"/>.
    /// </exception>
    private static double? ReadDegrees(ImageFragment fragment, string name, double minimum, double maximum)
    {
        if (fragment.GetValue(name) is not { } text)
        {
            return null;
        }

        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            && double.IsFinite(value) && value >= minimum && value <= maximum)
        {
            return value;
        }

        // Name the range only when the angle has one
        var range = double.IsFinite(minimum) ? string.Create(CultureInfo.InvariantCulture, $" from {minimum} to {maximum}") : string.Empty;
        throw new ImageSourceRefusedException(
            FolderImageResolver.FragmentInvalidCode,
            $"the fragment parameter '{name}' must be a number of degrees{range}, not {Show(text)}");
    }

    /// <summary>
    ///     Shows untrusted text in a message: quoted, without control characters, and cut at 40 characters.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The quoted text.</returns>
    private static string Show(string text)
    {
        var shown = new string([.. text.Take(40).Select(c => char.IsControl(c) ? '?' : c)]);
        return text.Length > 40 ? $"'{shown}...'" : $"'{shown}'";
    }

    /// <summary>
    ///     Describes a page that the file does not have.
    /// </summary>
    /// <param name="kind">The kind of the file.</param>
    /// <param name="page">The page that was asked for.</param>
    /// <param name="count">The number of pages the file has.</param>
    /// <returns>The sentence, in the words of the kind (a presentation has slides).</returns>
    private static string DescribeMissingPage(SourceKind kind, int page, int count)
    {
        var item = kind == SourceKind.Pptx ? "slide" : "page";
        var whole = "file";
        if (kind.IsDocument())
        {
            whole = kind == SourceKind.Pptx ? "presentation" : "document";
        }
        var plural = count == 1 ? item : item + "s";
        return $"{item} {page} does not exist: the {whole} has {count} {plural}";
    }

    /// <summary>
    ///     Converts a note of the loader to the shape of the image sources.
    /// </summary>
    /// <param name="note">The note.</param>
    /// <returns>The note with every member kept.</returns>
    internal static ImageSourceDiagnostic ToDiagnostic(ImageDiagnostic note)
    {
        var severity = note.Severity switch
        {
            "info" => ImageDiagnosticSeverity.Info,
            "unsupported" => ImageDiagnosticSeverity.Unsupported,
            _ => ImageDiagnosticSeverity.Warning
        };
        return new ImageSourceDiagnostic(note.Source, severity, note.Code, note.Message)
        {
            Detail = note.Detail,
            Location = note.Location,
            Page = note.Page,
            Origin = note.Origin
        };
    }
}

/// <summary>
///     The claim of <c>.tex</c> for the direct render of TeX math (<see cref="CanvasNetViewer"/> gives it to the resolver of
///     a render whose own file is TeX, and to no other): <see cref="LoaderImageSource"/> takes the name and the extension
///     from it and draws with the loader, so it never renders itself. It is not one of the built-in sources, so
///     <c>.tex</c> is not a linkable image extension.
/// </summary>
internal sealed class TexMathClaim : IImageSource
{
    /// <summary>The one extension, <c>.tex</c>.</summary>
    private static readonly string[] TexExtensions = [".tex"];

    /// <inheritdoc/>
    public string Name => "mathml";

    /// <inheritdoc/>
    public IReadOnlyList<string> Extensions => TexExtensions;

    /// <inheritdoc/>
    public IReadOnlyList<string> Schemes => [];

    /// <inheritdoc/>
    public ImageSourceResult Render(ImageSourceRequest request) =>
        throw new InvalidOperationException("The TeX claim is drawn by the loader, never by itself.");
}
