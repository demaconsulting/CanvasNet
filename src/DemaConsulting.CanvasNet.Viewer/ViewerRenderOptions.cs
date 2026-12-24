using DemaConsulting.CanvasNet.Files;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.FileScope;

namespace DemaConsulting.CanvasNet.Viewer;

/// <summary>
///     What to render and how, for <see cref="CanvasNetViewer.Render(string, ViewerRenderOptions?)"/>.
/// </summary>
/// <remarks>
///     The record is immutable once built; the extra sources it references must be safe to use from the thread that
///     renders.
/// </remarks>
public sealed record ViewerRenderOptions
{
    /// <summary>
    ///     Gets the width in pixels of the picture, or <see langword="null"/> for the natural width (or, when only the
    ///     height is given, the width that keeps the aspect ratio). A vector source draws at the requested size; a raster
    ///     is returned by its source at its natural size, so the viewer resamples it: with both <see cref="Width"/> and
    ///     <see cref="Height"/> it fits the picture inside that box (keeping its aspect ratio, centered on the
    ///     <see cref="Background"/>, by default transparent for a raster) so the result is exactly that size, with one
    ///     dimension it scales to keep the aspect ratio. When
    ///     given, it must be from 1 to <see cref="DemaConsulting.CanvasNet.Canvas.Surface.MaxDimension"/> (8192);
    ///     <see cref="CanvasNetViewer"/> throws <see cref="ArgumentOutOfRangeException"/> for any other value before it
    ///     reads the file. For a raster this differs from <c>SourceOptions.Width</c> and <c>Height</c> of the Imaging
    ///     operations, which stretch it to exactly the size.
    /// </summary>
    public int? Width { get; init; }

    /// <summary>
    ///     Gets the height in pixels of the picture, or <see langword="null"/> for the natural height. See
    ///     <see cref="Width"/>; the same range, 1 to <see cref="DemaConsulting.CanvasNet.Canvas.Surface.MaxDimension"/>,
    ///     applies.
    /// </summary>
    public int? Height { get; init; }

    /// <summary>
    ///     Gets the 1-based page, slide or sheet of a document to draw: <c>1</c>, the first, by default. A PDF, a PPTX
    ///     presentation (a slide) and a VSDX drawing have pages; every other file has only page 1.
    /// </summary>
    /// <remarks>
    ///     A page the file does not have makes <see cref="CanvasNetViewer"/> throw a <see cref="ViewerException"/> with the
    ///     code <c>page-out-of-range</c>; a value below 1 throws <see cref="ArgumentOutOfRangeException"/> before the file
    ///     is read. A document embedded in the rendered file chooses its own page with the fragment of its link
    ///     (<c>report.pdf#page=3</c>); it never inherits this value. <see cref="ViewerImage.PageCount"/> tells how many
    ///     pages the file has.
    /// </remarks>
    public int Page { get; init; } = 1;

    /// <summary>
    ///     Gets the resolution, in dots per inch, a page of a document is sized at, or <see langword="null"/> for 96. It
    ///     sets the natural size of a PDF, PPTX or VSDX page (the size <see cref="Width"/> and <see cref="Height"/> act
    ///     on); every other kind ignores it.
    /// </summary>
    /// <remarks>
    ///     It must be finite, greater than 0 and at most <see cref="Imaging.SourceLoader.MaxDpi"/> (2400), otherwise
    ///     <see cref="CanvasNetViewer"/> throws <see cref="ArgumentOutOfRangeException"/> before the file is read; a
    ///     Visio drawing takes a whole number only (a fractional value is a <see cref="ViewerException"/> with the code
    ///     <c>usage-error</c>).
    /// </remarks>
    public double? Dpi { get; init; }

    /// <summary>
    ///     Gets the color that transparent areas are flattened over, or <see langword="null"/> (not set) for the default,
    ///     the same as the <c>canvasnet</c> tool's: a vector picture (an SVG file, a PDF, PPTX or VSDX page, an OpenSCAD
    ///     model, a Vega-Lite chart, a Mermaid or PlantUML diagram, a MathML equation) comes back over <b>opaque white</b>
    ///     (a PlantUML diagram and a Vega-Lite chart keep their own background, white unless the source sets another),
    ///     and a raster comes back unchanged, with its transparency. A color with alpha 0, such as
    ///     <c>new Rgba32(0, 0, 0, 0)</c>, is set explicitly and keeps a vector picture transparent; any other color
    ///     flattens the picture over it (a raster with transparency too). Pictures the file embeds (in an SVG file, a
    ///     Mermaid diagram or a chart) are always drawn transparent, so the file shows through them. When
    ///     <see cref="Width"/> and <see cref="Height"/> fit the picture into a box, the margin around it has this color
    ///     (when not set: white for a vector picture, transparent for a raster), and the pixel positions in
    ///     <see cref="ViewerImage.Anchors"/> follow the picture into the box.
    /// </summary>
    public DemaConsulting.CanvasNet.Canvas.Rgba32? Background { get; init; }

    /// <summary>
    ///     Gets how an OpenSCAD model is viewed and evaluated (the viewpoint, the angles, the projection, definitions of
    ///     variables, the time and the triangle limit), or <see langword="null"/> for the library's choice. Every other
    ///     kind ignores it.
    /// </summary>
    /// <remarks>
    ///     The options are checked before the file is read: an unknown view, an elevation outside -90 to 90, a time
    ///     outside the limit, a triangle limit below 1 or a definition the library rejects throws
    ///     <see cref="ArgumentOutOfRangeException"/>. The anchors a model declares come back in
    ///     <see cref="ViewerImage.Anchors"/>. A model embedded in the rendered file chooses its viewpoint with the
    ///     fragment of its link (<c>part.scad#view=front</c>) and never inherits this value. There is no <c>Scale</c>,
    ///     <c>Filter</c> or <c>AutoOrient</c> here: the size is <see cref="Width"/> and <see cref="Height"/> (or
    ///     <see cref="Dpi"/> for a document), and the resampling of a raster is the concern of
    ///     <c>ImageWriter</c> and <c>SourceLoader</c> of the <c>Imaging</c> namespace.
    /// </remarks>
    public Imaging.ScadViewOptions? Scad { get; init; }

    /// <summary>
    ///     Gets the values of the parameters (<c>params</c>) of a Vega-Lite chart, or <see langword="null"/> for the defaults of
    ///     its specification. Every other kind ignores it.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         <see cref="Imaging.ChartOptions.Parameters"/> takes what <c>VegaLiteRenderOptions.Parameters</c> takes: a
    ///         number, a string, a boolean, <see langword="null"/>, a list or a dictionary of values, and for a selection
    ///         parameter the shapes of its initial state (<c>{"x": [2, 6]}</c> for an interval selection). It is the option
    ///         behind <c>--param name=value</c> of the tool and behind the <c>param.&lt;name&gt;=&lt;value&gt;</c>
    ///         fragment of an SVG link, so the command line, the library and an embedded chart behave the same way. The
    ///         values are checked before the file is read: one that the library rejects (an empty name, a value nested too deeply)
    ///         throws <see cref="ArgumentOutOfRangeException"/>. A name the chart does not declare is a
    ///         <see cref="ViewerException"/> with the code <c>vega-lite-error</c> that lists the declared names (see
    ///         <see cref="Imaging.ChartOptions.WarnOnUnknownParameters"/> for the warning instead). A chart embedded in the
    ///         rendered file chooses its own parameters with the fragment of its link
    ///         (<c>chart.vl.json#param.threshold=5</c>) and never inherits this value; a chart that is parameterized changes
    ///         its natural size when its layout depends on the parameter, and the picture is sized from the parameterized layout.
    ///     </para>
    ///     <example>
    ///         <code language="csharp">
    ///         var options = new ViewerRenderOptions
    ///         {
    ///             VegaLite = new ChartOptions
    ///             {
    ///                 Parameters = new Dictionary&lt;string, object?&gt;
    ///                 {
    ///                     ["threshold"] = 5.0,
    ///                     ["brush"] = new Dictionary&lt;string, object?&gt; { ["x"] = new object[] { 2, 6 } },
    ///                 },
    ///             },
    ///         };
    ///         using var image = CanvasNetViewer.Render("chart.vl.json", options);
    ///         </code>
    ///     </example>
    /// </remarks>
    public Imaging.ChartOptions? VegaLite { get; init; }

    /// <summary>
    ///     Gets the selectors of the feature positions a Mermaid diagram or a Vega-Lite chart reports into
    ///     <see cref="ViewerImage.Positions"/>, or <see langword="null"/> (default) for none. Every other kind of file
    ///     ignores it, and a picture the rendered file embeds never reports positions.
    /// </summary>
    /// <remarks>
    ///     A selector that matches nothing is the note <c>positions-unmatched</c>; with
    ///     <see cref="ThrowOnUnsupportedFeature"/> it is a <see cref="ViewerException"/> with the code
    ///     <c>positions-unmatched</c>. At most <see cref="DemaConsulting.CanvasNet.Positions.PositionCollector.MaxPositions"/>
    ///     positions are returned (<see cref="ViewerImage.PositionsTruncated"/>).
    /// </remarks>
    public DemaConsulting.CanvasNet.Positions.PositionSelection? Positions { get; init; }

    /// <summary>
    ///     Gets the folder that relative references of the rendered file are resolved against (the pictures of an SVG
    ///     file named relative to the folder), or <see langword="null"/>. It is a base, not a boundary: which files may be
    ///     read is <see cref="FileAccess"/>. For a render by path the default is the folder of the file, and the file may
    ///     lie anywhere; for a render of a stream the default is none, so no file the document names is resolved.
    /// </summary>
    public string? Folder { get; init; }

    /// <summary>
    ///     Gets the policy that decides which files the rendered file may read: its pictures, a model's <c>include</c>, a
    ///     chart's data, and the files those read in turn, at every level. The default is
    ///     <see cref="FileAccessPolicy.AllowAll"/>: like Pandoc, any regular local file, also through <c>..</c>, an absolute
    ///     path, a local <c>file:</c> URI or a symbolic link. The rendered file itself is the caller's choice and is never
    ///     judged. Must not be null.
    /// </summary>
    /// <remarks>
    ///     A denied picture is the warning <c>image-access-denied</c> and is not drawn; with
    ///     <see cref="ThrowOnUnsupportedFeature"/> it is a <see cref="ViewerException"/> with the code
    ///     <c>file-access-denied</c>. A denied include or data file fails the picture: a direct render throws a
    ///     <see cref="ViewerException"/> with the code <c>file-access-denied</c> whose chain of inner exceptions holds the
    ///     <see cref="FileReferenceException"/>, at any level of nesting. To restore the confinement of earlier versions, use
    ///     <c>FileAccessPolicy.Combine(FileAccessPolicy.UnderRoots(folder), FileAccessPolicy.NoSymlinks)</c>.
    /// </remarks>
    /// <exception cref="ArgumentNullException">Thrown on initialization when the value is null.</exception>
    public FileAccessPolicy FileAccess
    {
        get => _fileAccess;
        init => _fileAccess = value ?? throw new ArgumentNullException(nameof(FileAccess));
    }

    /// <summary>The value of <see cref="FileAccess"/>.</summary>
    private readonly FileAccessPolicy _fileAccess = FileAccessPolicy.AllowAll;

    /// <summary>
    ///     Gets a value indicating whether a file that uses a feature its source does not draw fails (the source throws)
    ///     instead of being drawn without it with a note. The default is <see langword="false"/>. For an SVG file it also
    ///     covers its links, as <c>--strict</c> of the tool does: a link that is not drawn (a missing file, a picture too
    ///     large for the budget, an unusable fragment, a page that does not exist), at any level of nesting, is a
    ///     <see cref="ViewerException"/> with the code <c>unsupported-feature</c> that names the file that holds the link,
    ///     and a link the file-access policy denied one with the code <c>file-access-denied</c>; an unknown or repeated
    ///     fragment parameter stays a warning.
    /// </summary>
    public bool ThrowOnUnsupportedFeature { get; init; }

    /// <summary>
    ///     Gets your own image sources, or <see langword="null"/> for none. They are placed after the built-in sources,
    ///     so <b>one that claims the same extension or URI scheme as a built-in source wins</b>, and a file type that only
    ///     an extra source claims can be rendered and embedded.
    /// </summary>
    /// <remarks>
    ///     These sources are used by <see cref="CanvasNetViewer.Render(string, ViewerRenderOptions?)"/> (and its stream
    ///     overload), which builds its own resolver from the built-in sources plus these - you never create a resolver for
    ///     a <c>Render</c> call. To embed files in a render that <b>you</b> drive yourself (for example
    ///     <c>SvgCodec.Load</c> with <c>SvgLoadOptions.ImageResolver</c>), call
    ///     <see cref="CanvasNetViewer.CreateImageResolver(string, IEnumerable{IImageSource}, FolderImageResolverOptions?)"/>
    ///     with the same extra sources instead; the precedence is the same (later wins).
    /// </remarks>
    public IEnumerable<IImageSource>? ExtraSources { get; init; }

    /// <summary>
    ///     Gets the most pixels the render may decode and allocate in total (the file itself and every picture it embeds), or
    ///     <see langword="null"/> for the resolver default (<see cref="FolderImageResolverOptions.MaxDecodedPixels"/>,
    ///     64,000,000). The default refuses a single 8192 x 8192 picture; set this to render one large image. A render over
    ///     the budget throws a <see cref="ViewerException"/> with the code <c>budget-exceeded</c> (its inner
    ///     <see cref="ImageSourceBudgetException"/> has the pixel counts); an embedded picture over it is skipped with a
    ///     <c>svg-image-too-large</c> note. A negative value throws <see cref="ArgumentOutOfRangeException"/>. The
    ///     budget contract is described in the remarks of <see cref="ImageSourceRequest"/>.
    ///     When the render is post-processed to the requested <see cref="Width"/> and <see cref="Height"/> (a raster, or
    ///     any source that returns another size), the final picture is a second buffer that must fit in what is left of
    ///     this budget after the surface the source produced (peak memory is both): one that does not fit is
    ///     <c>budget-exceeded</c> as well.
    /// </summary>
    public long? MaxDecodedPixels { get; init; }

    /// <summary>
    ///     Gets the resource limits of a Vega-Lite chart (source length, JSON depth, data files, bytes and rows, fields,
    ///     views, scene items, ticks, expressions, pictures, painted pixels, and so on), or <see langword="null"/>
    ///     (default) for <see cref="DemaConsulting.CanvasNet.VegaLite.VegaLiteLimits.Default"/>. They apply to the
    ///     rendered chart and to every chart the rendered file embeds, at any level of nesting, from the first read of
    ///     the file to the last pixel.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Any value the type accepts may be set, lower or higher than the default. The type checks each value when
    ///         it is set (a value below 1 throws <see cref="ArgumentOutOfRangeException"/>) and caps the depths that
    ///         bound recursion: <c>MaxJsonDepth</c> and <c>MaxExpressionDepth</c> at 256, <c>MaxCompositionDepth</c> at
    ///         64. <b>Raise a limit only for content you trust</b>: the limits keep a hostile chart from exhausting
    ///         memory and time.
    ///     </para>
    ///     <para>
    ///         A chart over a limit fails the render with a <see cref="ViewerException"/> whose message names the
    ///         limit: <c>budget-exceeded</c> for a limit of the data, layout or painting, <c>vega-lite-error</c> for a
    ///         limit of the structure met while the specification is read (such as the JSON depth), and
    ///         <c>corrupt-input</c> for a source longer than <c>MaxSourceLength</c>.
    ///     </para>
    /// </remarks>
    public DemaConsulting.CanvasNet.VegaLite.VegaLiteLimits? VegaLiteLimits { get; init; }

    /// <summary>
    ///     Gets the resource limits of a Mermaid diagram (text size, nodes, edges, label length, nesting, layout work,
    ///     pictures, painted pixels, and so on), or <see langword="null"/> (default) for
    ///     <see cref="DemaConsulting.CanvasNet.Mermaid.MermaidLimits.Default"/>. They apply to the rendered diagram and
    ///     to every diagram the rendered file embeds, at any level of nesting.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Any value the type accepts may be set, lower or higher than the default. The type checks each value when
    ///         it is set (a value below 1 throws <see cref="ArgumentOutOfRangeException"/>) and caps the depths that
    ///         bound recursion: <c>MaxNestingDepth</c> and <c>MaxYamlDepth</c> at 256. <b>Raise a limit only for
    ///         content you trust</b>.
    ///     </para>
    ///     <para>
    ///         A diagram over a limit fails the render with a <see cref="ViewerException"/> whose message names the
    ///         limit: <c>budget-exceeded</c> with the detail code <c>mermaid-limit-exceeded</c>, or <c>corrupt-input</c>
    ///         for a text longer than <c>MaxTextSize</c>.
    ///     </para>
    /// </remarks>
    public DemaConsulting.CanvasNet.Mermaid.MermaidLimits? MermaidLimits { get; init; }

    /// <summary>
    ///     Gets the resource limits of a PlantUML diagram (text size, nodes, edges, label length, nesting, includes and
    ///     their depth, layout work, painted pixels, and so on), or <see langword="null"/> (default) for
    ///     <see cref="DemaConsulting.CanvasNet.PlantUml.PlantUmlLimits.Default"/>. They apply to the rendered diagram
    ///     and to every diagram the rendered file embeds, at any level of nesting.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Any value the type accepts may be set, lower or higher than the default. The type checks each value when
    ///         it is set (a value below 1 throws <see cref="ArgumentOutOfRangeException"/>) and caps the depths that
    ///         bound recursion: <c>MaxNestingDepth</c> at 256, <c>MaxIncludeDepth</c> at 64. <b>Raise a limit only for
    ///         content you trust</b>.
    ///     </para>
    ///     <para>
    ///         A diagram over a limit fails the render with a <see cref="ViewerException"/> whose message names the
    ///         limit: <c>budget-exceeded</c> with the detail code <c>plantuml-limit-exceeded</c>, or
    ///         <c>corrupt-input</c> for a text longer than <c>MaxTextSize</c>.
    ///     </para>
    /// </remarks>
    public DemaConsulting.CanvasNet.PlantUml.PlantUmlLimits? PlantUmlLimits { get; init; }

    /// <summary>
    ///     Gets the resource limits of a MathML equation (text size, elements, nesting, token length, table cells, layout
    ///     work, painted glyphs, and so on), or <see langword="null"/> (default) for
    ///     <see cref="DemaConsulting.CanvasNet.MathMl.MathMlLimits.Default"/>. They apply to the rendered equation and to
    ///     every equation the rendered file embeds, at any level of nesting.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Any value the type accepts may be set, lower or higher than the default. The type checks each value when
    ///         it is set (a value below 1 throws <see cref="ArgumentOutOfRangeException"/>) and caps the nesting depth
    ///         that bounds recursion at 1,024. <b>Raise a limit only for content you trust</b>.
    ///     </para>
    ///     <para>
    ///         An equation over a limit fails the render with a <see cref="ViewerException"/> whose message names the
    ///         limit: <c>budget-exceeded</c> with the detail code <c>mathml-limit-exceeded</c>, or <c>corrupt-input</c>
    ///         for a text longer than <c>MaxTextSize</c>.
    ///     </para>
    /// </remarks>
    public DemaConsulting.CanvasNet.MathMl.MathMlLimits? MathMlLimits { get; init; }

    /// <summary>
    ///     Gets the token that cancels the render. The default is <see cref="CancellationToken.None"/>.
    /// </summary>
    public CancellationToken CancellationToken { get; init; }

    /// <summary>
    ///     Gets the FileScope resolver that reads the files the rendered source names itself (the pictures of an SVG file, a
    ///     model's <c>include</c> and <c>use</c>, a chart's <c>data.url</c>, a diagram's <c>!include</c>, and the files
    ///     those read in turn), or <see langword="null"/> (the default) to read them from the file system under
    ///     <see cref="Folder"/> and <see cref="FileAccess"/>.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         With a resolver the file system is never touched: a relative reference is looked up in the folder of the
    ///         file that contains it, starting at the logical location of the rendered file (the
    ///         <see cref="ContentLocation"/> given to <see cref="CanvasNetViewer.Render(Stream, ContentLocation, ViewerRenderOptions?)"/>
    ///         and <see cref="CanvasNetViewer.RenderPicture(Stream, ContentLocation, ViewerRenderOptions?)"/>), and the
    ///         resolver decides what may be read (roots, links, remote references). A refusal is the same note or
    ///         <see cref="ViewerException"/> as under a policy.
    ///     </para>
    ///     <para>
    ///         Mutually exclusive with <see cref="Folder"/> and a <see cref="FileAccess"/> other than the default: the
    ///         render methods throw <see cref="ArgumentException"/> before anything is read. The render of a file by
    ///         path (<see cref="CanvasNetViewer.Render(string, ViewerRenderOptions?)"/>) reads the file itself from the file
    ///         system and does not accept a resolver.
    ///     </para>
    /// </remarks>
    public IResourceResolver? Resources { get; init; }

    /// <summary>
    ///     Gets the fragment of the link that names the rendered source: the parameters after the <c>#</c>
    ///     (<c>page=2</c>, <c>slide=3&amp;view=front</c>, <c>theme=dark</c>, <c>def.width=20</c>, <c>param.cutoff=5</c>,
    ///     <c>display=inline</c>), or the Pandoc attribute form in braces (<c>{page=2 view=front define-width=20}</c>).
    ///     <see langword="null"/> or empty for none.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The text of a <c>#</c> fragment (a leading <c>#</c> is allowed) is read by <see cref="ImageFragment.Parse(string?)"/>
    ///         and the per-format rules of a link: names are case-insensitive, <c>%XX</c> is decoded after the split, the
    ///         last duplicate wins with the warning <c>image-fragment-duplicate-parameter</c>, an unknown parameter is
    ///         the warning <c>image-fragment-unknown-parameter</c>, an unusable value is the error
    ///         <c>image-fragment-invalid</c>, and a page the file lacks is the error <c>page-out-of-range</c>. The brace
    ///         form is read as <see cref="Attributes"/> (and may also carry <c>size</c>, <c>scale</c> and
    ///         <c>background</c>).
    ///     </para>
    ///     <para>
    ///         <b>Precedence</b>, from lowest to highest: the typed options (<see cref="Page"/>, <see cref="Dpi"/>,
    ///         <see cref="Scad"/>, <see cref="VegaLite"/>, <see cref="Mermaid"/>, <see cref="MathMl"/>,
    ///         <see cref="Scale"/>, <see cref="Width"/>, <see cref="Height"/>, <see cref="Background"/>), then
    ///         <see cref="Attributes"/>, then the fragment.
    ///     </para>
    /// </remarks>
    public string? Fragment { get; init; }

    /// <summary>
    ///     Gets Pandoc-style attributes that choose what to render, already split into names and values, or
    ///     <see langword="null"/> for none: <c>page</c>, <c>slide</c>, <c>dpi</c>, <c>view</c>, <c>azimuth</c>,
    ///     <c>elevation</c>, <c>projection</c>, <c>theme</c>, <c>display</c>, <c>define-NAME</c> (a model variable),
    ///     <c>param-NAME</c> (a chart parameter), <c>scale</c> (a factor of the natural size), <c>size</c> (<c>WxH</c> in
    ///     pixels) and <c>background</c> (a CSS color).
    /// </summary>
    /// <remarks>
    ///     <c>page</c>, <c>slide</c>, <c>view</c>, <c>azimuth</c>, <c>elevation</c>, <c>projection</c>, <c>theme</c>,
    ///     <c>display</c>, <c>define-NAME</c> and <c>param-NAME</c> become one fragment text that is read like
    ///     <see cref="Fragment"/>; <c>dpi</c>, <c>scale</c>, <c>size</c> and <c>background</c> set <see cref="Dpi"/>,
    ///     <see cref="Scale"/>, <see cref="Width"/> with <see cref="Height"/>, and <see cref="Background"/>. Names are
    ///     case-insensitive. <c>size</c> together with <c>scale</c> is the error <c>usage-error</c>, as for the earlier
    ///     filter. An unknown name is the warning <c>image-fragment-unknown-parameter</c>. Values are raw text (not
    ///     percent-encoded).
    /// </remarks>
    public IReadOnlyList<KeyValuePair<string, string>>? Attributes { get; init; }

    /// <summary>
    ///     Gets the factor applied to the natural size of the picture (the <c>--scale</c> of the tool), or
    ///     <see langword="null"/> for 1. From 0.001 to 8192; <see cref="CanvasNetViewer"/> throws
    ///     <see cref="ArgumentOutOfRangeException"/> for any other value, and <see cref="ArgumentException"/> when it is
    ///     given together with <see cref="Width"/> or <see cref="Height"/>.
    /// </summary>
    /// <remarks>
    ///     A vector source (Mermaid, PlantUML, Vega-Lite, MathML, SVG) is drawn at the scaled size; a picture that is
    ///     pixels (PDF, PPTX, VSDX, OpenSCAD, a raster) is resampled by the factor after it is drawn, so for a sharper
    ///     result ask for <see cref="Dpi"/> or a <see cref="Width"/>.
    /// </remarks>
    public double? Scale { get; init; }

    /// <summary>
    ///     Gets the options of a Mermaid diagram (its theme), or <see langword="null"/> for the default; the typed form of
    ///     <c>theme=</c>.
    /// </summary>
    public Imaging.DiagramOptions? Mermaid { get; init; }

    /// <summary>
    ///     Gets the options of a MathML equation (its display mode), or <see langword="null"/> for the document's own; the
    ///     typed form of <c>display=</c>.
    /// </summary>
    public Imaging.EquationOptions? MathMl { get; init; }

    /// <summary>
    ///     Gets the pixels per placement unit for a picture that stays pixels inside a vector result (a PDF page linked
    ///     from an SVG composition), or 1 (the default). Must be greater than 0 and finite.
    /// </summary>
    public double RasterScale { get; init; } = 1;
}
