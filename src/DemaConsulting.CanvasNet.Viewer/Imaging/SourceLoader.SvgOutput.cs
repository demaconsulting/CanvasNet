using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.MathMl;
using DemaConsulting.CanvasNet.Mermaid;
using DemaConsulting.CanvasNet.PlantUml;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.Serialization;
using DemaConsulting.CanvasNet.VegaLite;

namespace DemaConsulting.CanvasNet.Viewer.Imaging;

/// <summary>
///     What a source writes as SVG: the text, the size of its picture, and what was reported while it was produced.
/// </summary>
/// <param name="Svg">The SVG text (UTF-8 content, no XML declaration).</param>
/// <param name="Width">The width of the picture in pixels.</param>
/// <param name="Height">The height of the picture in pixels.</param>
/// <param name="Info">The facts about the source; the size is its natural size.</param>
/// <param name="Diagnostics">The notes reported while the SVG was produced.</param>
/// <param name="Operations">What was done to the source to produce the SVG.</param>
internal sealed record SvgOutputPage(
    string Svg,
    int Width,
    int Height,
    SourceInfo Info,
    IReadOnlyList<ImageDiagnostic> Diagnostics,
    IReadOnlyList<AppliedOperation> Operations)
{
    /// <summary>
    ///     Gets the typed SVG model the text was written from, which a flatten splices into the drawing that links the picture
    ///     without writing and reading it again; <see langword="null"/> for a page whose text was not written from a model.
    /// </summary>
    public SvgDocument? Document { get; init; }
}

/// <summary>
///     The SVG output of <see cref="SourceLoader"/>: the sources that can be written as SVG instead of pixels.
/// </summary>
/// <remarks>
///     <para>
///         <b>Which sources.</b> A MathML equation is exported by the MathML library through the typed SVG model: the same
///         layout as its raster picture, as text, paths, and rectangles (see <c>MathMlDocument.RenderSvg</c>), at the size
///         the raster picture would have (<c>--scale</c>, <c>--width</c>, <c>--height</c>, and the <c>display=</c>
///         fragment apply as for pixels); the picture is transparent unless a background is given, because an SVG is not
///         flattened over white. A Mermaid diagram is exported by the Mermaid library the same way: the scene it draws, as
///         paths, text, and the pictures of its nodes embedded as PNG (see <c>MermaidDocument.RenderSvg</c>), at the size
///         its raster picture would have (<c>--scale</c>, <c>--width</c>, <c>--height</c>, and <c>--theme</c> apply);
///         the picture is transparent, as Mermaid's own SVG is, unless a background is given, and feature positions (which
///         are positions in the pixels of a picture) are refused. A Vega-Lite chart is exported by the Vega-Lite library the same way: the
///         scene it draws, as rectangles, lines, paths, text, and the pictures of its image marks embedded as PNG, with its gradients and
///         clips (see <c>VegaLiteDocument.RenderSvg</c>), at the size its raster picture would have (<c>--scale</c>, <c>--width</c>,
///         <c>--height</c>, and the <c>param.</c> parameters apply), over the background of the chart (white unless it says otherwise)
///         unless a background is given, as for pixels; feature positions are refused. A PlantUML diagram is exported by the PlantUML library the same way: the scene it draws,
///         as paths and text (see <c>PlantUmlDocument.RenderSvg</c>), at the size its raster picture would have
///         (<c>--scale</c>, <c>--width</c>, <c>--height</c>), over the background of the diagram (white unless its
///         <c>skinparam backgroundColor</c> says otherwise) unless a background is given, as for pixels. An SVG drawing
///         is read into the typed model and written back, which drops what the model
///         does not carry: the style sheet, whose cascade the model resolves into presentation attributes, is not written
///         back as such, and each unknown or unsupported element it drops (<c>foreignObject</c>, scripts, metadata,
///         animation) is reported as an <c>svg-unsupported-element</c> or <c>svg-unknown-element</c> finding; <c>title</c> and
///         <c>desc</c> are kept and a link
///         to another file is kept as written, not embedded (a flatten splices a drawing into another only when it refers to
///         nothing outside itself; see <c>SvgPictureSplicer.CheckSelfContained</c>).
///         Every other kind has no SVG producer yet and fails with <c>unsupported-format</c>.
///     </para>
///     <para>
///         The pictures of the other kinds are drawn onto pixels, so there is nothing to write: image operations
///         (<c>--crop</c>, <c>--rotate</c>, and so on) are pixel operations and are refused for an SVG output.
///     </para>
/// </remarks>
public static partial class SourceLoader
{
    /// <summary>
    ///     Determines whether a kind of source can be written as SVG.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns><see langword="true"/> for a MathML equation, a Mermaid diagram, a PlantUML diagram, a Vega-Lite chart, and an SVG drawing.</returns>
    internal static bool CanWriteSvg(SourceKind kind) => kind is SourceKind.MathMl or SourceKind.Mermaid or SourceKind.PlantUml or SourceKind.VegaLite or SourceKind.Svg;

    /// <summary>
    ///     Creates the error of a source that cannot be written as SVG yet.
    /// </summary>
    /// <param name="info">The facts about the source.</param>
    /// <returns>The exception, with code <c>unsupported-format</c>.</returns>
    internal static ViewerException SvgOutputUnsupported(SourceInfo info) =>
        new(
            ErrorCodes.UnsupportedFormat,
            $"'{info.Path}' is a {info.Format.ToFormatName()} file, which cannot be written as SVG yet: only a MathML equation (.mml), a Mermaid diagram (.mmd), a PlantUML diagram (.puml), a Vega-Lite chart (.vl.json or .vl), and an SVG drawing can.",
            "Write a .png, .jpg, .bmp, or .tif, or render a .mml, .mmd, .puml, .vl.json, .vl, or .svg input.");

    /// <summary>
    ///     Produces the SVG of a source: a MathML equation, a Mermaid diagram, a PlantUML diagram, or a Vega-Lite chart drawn through
    ///     the typed SVG model, or an SVG drawing read and written back through it.
    /// </summary>
    /// <param name="info">The facts about the source, from <see cref="Probe(string)"/>.</param>
    /// <param name="options">The loading options; the fragment of the input is applied over them.</param>
    /// <returns>The SVG and what was reported.</returns>
    /// <exception cref="ViewerException">
    ///     Thrown with code <c>unsupported-format</c> for a kind that cannot be written as SVG, with the codes of the loader
    ///     for a source that cannot be read or drawn (<c>mathml-error</c>, <c>mermaid-error</c>, <c>plantuml-error</c>,
    ///     <c>vega-lite-error</c>, <c>file-access-denied</c>, <c>corrupt-input</c>, <c>budget-exceeded</c>), and with <c>unsupported-feature</c> under
    ///     <see cref="SourceOptions.Strict"/> when the
    ///     SVG of a drawing loses something or a diagram uses a feature that is not drawn.
    /// </exception>
    internal static SvgOutputPage LoadSvgOutput(SourceInfo info, SourceOptions options)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(options);

        // The kind is judged first, and the options may be those the fragment of the input chose
        if (!CanWriteSvg(info.Format))
        {
            throw SvgOutputUnsupported(info);
        }

        return LoadSvgOutput(info, ApplySelection(info, options), SourceInput.FromFile(info.Path), LoadContext.Default);
    }

    /// <summary>
    ///     Produces the SVG of a source whose bytes come from anywhere, with the hooks and limits of a caller: how a picture
    ///     a document links is written as SVG (<see cref="SvgFlattener"/>).
    /// </summary>
    /// <param name="info">The facts about the source.</param>
    /// <param name="options">The loading options; <see cref="ApplySelection"/> is applied by the caller of a file, not here.</param>
    /// <param name="input">Where the bytes of the source come from.</param>
    /// <param name="context">
    ///     The hooks and limits of the caller: the resource limits of a diagram, the cancellation token, and, for a diagram
    ///     whose nodes show pictures, the resolver of the embedding document (<see cref="LoadContext.UseScopedResolver"/>).
    /// </param>
    /// <returns>The SVG and what was reported.</returns>
    /// <exception cref="ViewerException">See <see cref="LoadSvgOutput(SourceInfo, SourceOptions)"/>.</exception>
    internal static SvgOutputPage LoadSvgOutput(SourceInfo info, SourceOptions options, SourceInput input, LoadContext context)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(context);

        if (!CanWriteSvg(info.Format))
        {
            throw SvgOutputUnsupported(info);
        }

        ValidateOptions(options);
        RequireProbePolicy(info, options.FileAccess);
        return info.Format switch
        {
            SourceKind.MathMl => ExportMathMl(info, options, input, context),
            SourceKind.PlantUml => ExportPlantUml(info, options, input, context),
            SourceKind.Mermaid => ExportMermaid(info, options, input, context),
            SourceKind.VegaLite => ExportVegaLite(info, options, input, context),
            _ => RewriteSvg(info, options, input),
        };
    }

    /// <summary>
    ///     Draws a PlantUML diagram as SVG at the size its raster picture would have.
    /// </summary>
    /// <param name="info">The facts about the file.</param>
    /// <param name="options">The loading options.</param>
    /// <param name="input">Where the bytes of the file come from.</param>
    /// <param name="context">The hooks and limits of the caller.</param>
    /// <returns>The SVG and what was reported.</returns>
    private static SvgOutputPage ExportPlantUml(SourceInfo info, SourceOptions options, SourceInput input, LoadContext context)
    {
        var notes = new List<ImageDiagnostic>();
        var limits = context.Limits.PlantUml;
        var document = Read(info.Path, SourceKind.PlantUml, () => OpenPlantUml(input, options.FileAccess, limits));

        // Without a width or a height the diagram is drawn at its natural size times the scale; a box is fitted
        var exact = options.Width is null && options.Height is null;
        var (width, height) = ComputeTargetSize(info.Path, info.Width, info.Height, options);

        // The diagram keeps its own background unless the options replace it, as for pixels
        var renderOptions = CreatePlantUmlOptions(options.Background, notes, options.Strict, exact ? options.Scale ?? 1 : 1, limits);
        PlantUmlSvgPicture picture;
        try
        {
            picture = Read(
                info.Path,
                SourceKind.PlantUml,
                () => exact
                    ? document.RenderSvg(renderOptions, context.CancellationToken)
                    : document.RenderSvg(width, height, renderOptions, context.CancellationToken));
        }
        catch (ArgumentException ex)
        {
            // The target size was validated before the export, so such a failure is a diagram the library cannot draw
            throw new ViewerException(ErrorCodes.PlantUmlError, $"PlantUML render error: {OneLine(ex.Message)}", null, ex);
        }

        var fields = new List<(string Name, object Value)> { ("width", picture.Width), ("height", picture.Height) };
        if (options.Background is { } background)
        {
            fields.Add(("background", FormatColor(background)));
        }

        fields.Add(("format", "svg"));
        return new SvgOutputPage(picture.ToSvgText(), picture.Width, picture.Height, info, notes, [Operation("render", [.. fields])]) { Document = picture.Document };
    }

    /// <summary>
    ///     Draws a Mermaid diagram as SVG at the size its raster picture would have.
    /// </summary>
    /// <param name="info">The facts about the file.</param>
    /// <param name="options">The loading options.</param>
    /// <param name="input">Where the bytes of the file come from.</param>
    /// <param name="context">The hooks and limits of the caller.</param>
    /// <returns>The SVG and what was reported.</returns>
    /// <exception cref="ViewerException">
    ///     Thrown with code <c>usage-error</c> when feature positions are asked for (they are positions in the pixels of a
    ///     picture), and with the codes of the loader for a diagram that cannot be read or drawn.
    /// </exception>
    private static SvgOutputPage ExportMermaid(SourceInfo info, SourceOptions options, SourceInput input, LoadContext context)
    {
        // Positions are positions in the pixels of a picture, which an SVG has not got; refuse them rather than drop them
        if (options.Positions is not null)
        {
            throw new ViewerException(
                ErrorCodes.UsageError,
                "Feature positions are positions in the pixels of a picture and cannot be reported for an SVG output.",
                "Remove --positions, or write a .png, .jpg, .bmp, or .tif.");
        }

        var notes = new List<ImageDiagnostic>();
        var limits = context.Limits.Mermaid;
        var document = Read(info.Path, SourceKind.Mermaid, () => OpenMermaid(input, limits));

        // A theme can change the layout (its font or spacing), and the probe measured the diagram with the default one
        var theme = options.Mermaid?.Theme;
        if (theme is not null)
        {
            var measured = Read(info.Path, SourceKind.Mermaid, () => MeasureDiagram(document, theme, limits, info.Path, context.CancellationToken));
            info = info with { Width = measured.Width, Height = measured.Height };
        }

        // Without a width or a height the diagram is drawn at its natural size times the scale; a box is fitted
        var exact = options.Width is null && options.Height is null;
        var (width, height) = ComputeTargetSize(info.Path, info.Width, info.Height, options);

        // The picture is transparent unless a background is chosen, as Mermaid's own SVG is: an SVG is not flattened over
        // white. The pictures of the nodes come through the resolver of the embedding document when there is one (the
        // caller owns its notes), else through a resolver based at the folder of the diagram
        var scoped = context.UseScopedResolver;
        var images = scoped ? null : new SvgImages(info.Path, options);
        var renderOptions = CreateMermaidOptions(
            theme,
            options.Background,
            notes,
            scoped ? context.ScopedResolver : images!.Resolver,
            options.Strict,
            exact ? options.Scale ?? 1 : 1,
            limits);
        MermaidSvgPicture picture;
        try
        {
            picture = RenderDiagramCore(
                () => exact
                    ? document.RenderSvg(renderOptions, context.CancellationToken)
                    : document.RenderSvg(width, height, renderOptions, context.CancellationToken),
                info.Path);
        }
        catch (ImageSourceException ex) when (images is not null)
        {
            throw images.Map(ex);
        }

        // The pictures of the nodes can change the layout of a diagram drawn at its natural size (a node without its w and
        // h takes the size of its picture), which the probe measured without them: the facts report the size that was
        // drawn, as for pixels
        if (exact && (picture.Width != width || picture.Height != height))
        {
            var scale = options.Scale ?? 1;
            info = info with { Width = Unscale(picture.Width, scale), Height = Unscale(picture.Height, scale) };
        }

        // A reference that was not drawn is an error in strict mode, as it is for the pictures of an SVG file
        if (options.Strict)
        {
            images?.ThrowForUnresolved();
        }

        var fields = new List<(string Name, object Value)> { ("width", picture.Width), ("height", picture.Height) };
        if (options.Background is { } background)
        {
            fields.Add(("background", FormatColor(background)));
        }

        if (theme is not null)
        {
            fields.Add(("theme", theme));
        }

        fields.Add(("format", "svg"));
        var operations = new List<AppliedOperation> { Operation("render", [.. fields]) };

        // As for pixels: an embed operation is listed once per link, at the size it was drawn, and a note of a picture once;
        // with the resolver of an embedding document that document reports them
        if (images is null)
        {
            return new SvgOutputPage(picture.ToSvgText(), picture.Width, picture.Height, info, notes, operations) { Document = picture.Document };
        }

        operations.AddRange(LastPerLink(images.Operations()));
        notes.AddRange(images.Notes().Distinct());
        var reported = DropDuplicateUnresolved(notes, images.Resolver.Diagnostics, MermaidImageUnresolved);
        return new SvgOutputPage(picture.ToSvgText(), picture.Width, picture.Height, info, reported, operations) { Document = picture.Document };
    }

    /// <summary>
    ///     Draws a Vega-Lite chart as SVG at the size its raster picture would have.
    /// </summary>
    /// <param name="info">The facts about the file.</param>
    /// <param name="options">The loading options.</param>
    /// <param name="input">Where the bytes of the file come from.</param>
    /// <param name="context">The hooks and limits of the caller.</param>
    /// <returns>The SVG and what was reported.</returns>
    /// <exception cref="ViewerException">
    ///     Thrown with code <c>usage-error</c> when feature positions are asked for (they are positions in the pixels of a
    ///     picture), and with the codes of the loader for a chart that cannot be read or drawn (a parameter the chart does not declare is
    ///     <c>vega-lite-error</c> as for pixels).
    /// </exception>
    private static SvgOutputPage ExportVegaLite(SourceInfo info, SourceOptions options, SourceInput input, LoadContext context)
    {
        // Positions are positions in the pixels of a picture, which an SVG has not got; refuse them rather than drop them
        if (options.Positions is not null)
        {
            throw new ViewerException(
                ErrorCodes.UsageError,
                "Feature positions are positions in the pixels of a picture and cannot be reported for an SVG output.",
                "Remove --positions, or write a .png, .jpg, .bmp, or .tif.");
        }

        var notes = new List<ImageDiagnostic>();
        var limits = context.Limits.VegaLite;
        var document = Read(info.Path, SourceKind.VegaLite, () => OpenVegaLite(input, options.FileAccess, limits));
        var parameters = SelectVegaLiteParameters(document, info, options, notes);

        // A parameter can change the layout (a filter that changes a band scale's step), and the probe measured the chart with the defaults
        if (parameters is not null)
        {
            var measured = Read(
                info.Path,
                SourceKind.VegaLite,
                () => MeasureChart(() => document.Measure(CreateVegaLiteOptions(options, null, limits, null, parameters), context.CancellationToken), info.Path));
            info = info with { Width = measured.Width, Height = measured.Height };
        }

        // Without a width or a height the chart is drawn at its natural size times the scale; a box is fitted
        var exact = options.Width is null && options.Height is null;
        var (width, height) = ComputeTargetSize(info.Path, info.Width, info.Height, options);

        // The chart keeps its own background (white unless it says otherwise) unless the options replace it, as for pixels. The pictures of
        // its image marks come through the resolver based at the folder of the chart
        var scoped = context.UseScopedResolver;
        var images = scoped ? null : new SvgImages(info.Path, options);
        var renderOptions = CreateVegaLiteOptions(options, notes, limits, scoped ? context.ScopedResolver : images!.Resolver, parameters, null, exact ? options.Scale ?? 1 : 1);
        VegaLiteSvgPicture picture;
        try
        {
            picture = RenderChartCore(
                () => exact
                    ? document.RenderSvg(renderOptions, context.CancellationToken)
                    : document.RenderSvg(width, height, renderOptions, context.CancellationToken),
                info.Path);
        }
        catch (ImageSourceException ex) when (images is not null)
        {
            throw images.Map(ex);
        }

        // A reference that was not drawn is an error in strict mode, as it is for the pictures of an SVG file
        if (options.Strict)
        {
            images?.ThrowForUnresolved();
        }

        var fields = new List<(string Name, object Value)> { ("width", picture.Width), ("height", picture.Height), ("timeZone", "UTC") };
        if (options.Background is { } background)
        {
            fields.Add(("background", FormatColor(background)));
        }

        if (parameters is not null)
        {
            fields.Add(("params", parameters.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}={FormatParameterValue(p.Value)}").ToList()));
        }

        fields.Add(("format", "svg"));
        var operations = new List<AppliedOperation> { Operation("render", [.. fields]) };

        // As for pixels: the files that were drawn are embed operations, and the library's note of a link the resolver reported itself is left out;
        // with the resolver of an embedding document that document reports them
        var text = RenderChartCore(picture.ToSvgText, info.Path);
        if (images is null)
        {
            return new SvgOutputPage(text, picture.Width, picture.Height, info, notes, operations) { Document = picture.Document };
        }

        operations.AddRange(images.Operations());
        notes.AddRange(images.Notes());
        return new SvgOutputPage(text, picture.Width, picture.Height, info, DropDuplicateUnresolved(notes, images.Resolver.Diagnostics, "vl-mark-image-unresolved"), operations) { Document = picture.Document };
    }

    /// <summary>
    ///     Draws a MathML equation as SVG at the size its raster picture would have.
    /// </summary>
    /// <param name="info">The facts about the file.</param>
    /// <param name="options">The loading options.</param>
    /// <param name="input">Where the bytes of the file come from.</param>
    /// <param name="context">The hooks and limits of the caller.</param>
    /// <returns>The SVG and what was reported.</returns>
    private static SvgOutputPage ExportMathMl(SourceInfo info, SourceOptions options, SourceInput input, LoadContext context)
    {
        var notes = new List<ImageDiagnostic>();
        var limits = context.Limits.MathMl;
        var document = Read(info.Path, SourceKind.MathMl, () => OpenMathMl(input, limits));
        var display = options.MathMl?.Display;

        // The display mode changes the layout: the natural size is that of the mode the equation is drawn in
        if (display is { } chosen && info.Equation?.Display != DisplayName(chosen))
        {
            var measured = MeasureMathMl(document, chosen, 1, limits, info.Path, context.CancellationToken);
            var facts = info.Equation is { } probed ? probed with { Display = DisplayName(chosen), Baseline = measured.Baseline } : null;
            info = info with { Width = measured.Width, Height = measured.Height, Equation = facts };
        }

        // Without a width or a height the equation is laid out at its natural size times the scale; a box is fitted
        var exact = options.Width is null && options.Height is null;
        var scale = exact ? options.Scale ?? 1 : 1;
        var (width, height) = ComputeTargetSize(info.Path, info.Width, info.Height, options);

        // The picture is transparent unless a background is chosen: an SVG is not flattened over white
        var background = options.Background ?? new Rgba32(0, 0, 0, 0);
        var renderOptions = CreateMathMlOptions(display, background, notes, options.Strict, scale, limits);
        var picture = Read(
            info.Path,
            SourceKind.MathMl,
            () => exact
                ? document.RenderSvg(renderOptions, context.CancellationToken)
                : document.RenderSvg(width, height, renderOptions, context.CancellationToken));
        var text = picture.ToSvgText();

        var fields = new List<(string Name, object Value)> { ("width", picture.Width), ("height", picture.Height) };
        if (display is { } mode)
        {
            fields.Add(("display", DisplayName(mode)));
        }

        if (options.Background is { } chosenBackground)
        {
            fields.Add(("background", FormatColor(chosenBackground)));
        }

        fields.Add(("format", "svg"));
        return new SvgOutputPage(text, picture.Width, picture.Height, info, notes, [Operation("render", [.. fields])]) { Document = picture.Document };
    }

    /// <summary>
    ///     Reads an SVG drawing into the typed model and writes it back as SVG.
    /// </summary>
    /// <param name="info">The facts about the file.</param>
    /// <param name="options">The loading options.</param>
    /// <param name="input">Where the bytes of the file come from.</param>
    /// <returns>The SVG and what was reported: one <c>unsupported</c> note for each thing the model dropped.</returns>
    private static SvgOutputPage RewriteSvg(SourceInfo info, SourceOptions options, SourceInput input)
    {
        var document = Read(
            info.Path,
            SourceKind.Svg,
            () =>
            {
                using var stream = input.Open();
                return SvgReader.Read(stream);
            });
        var notes = SvgModelNotes(document.Diagnostics);
        if (options.Strict && notes.Count > 0)
        {
            throw new ViewerException(
                ErrorCodes.UnsupportedFeature,
                $"Writing '{info.Path}' as SVG would drop {notes.Count} thing{(notes.Count == 1 ? string.Empty : "s")}: {notes[0].Message}",
                StrictModeHint);
        }

        var text = Read(info.Path, SourceKind.Svg, () => SvgWriter.WriteToString(document));
        return new SvgOutputPage(text, info.Width, info.Height, info, notes, [Operation("sanitize", ("format", "svg"))]) { Document = document };
    }

    /// <summary>
    ///     Turns everything the typed SVG model dropped while it read a drawing that a flatten rewrites into warnings: the
    ///     elements, and the attributes, so that nothing is lost without a note.
    /// </summary>
    /// <param name="document">The drawing as read.</param>
    /// <param name="file">The name of the file that was read.</param>
    /// <returns>
    ///     The notes of <see cref="SvgModelNotes"/>, then one <c>svg-dropped-attributes</c> warning for each namespace whose
    ///     attributes were dropped and for each kind of element that lost attributes of no namespace, with the count, some
    ///     of the names, and the line of the first.
    /// </returns>
    internal static List<ImageDiagnostic> SvgFlattenNotes(SvgDocument document, string file)
    {
        var notes = SvgModelNotes(document.Diagnostics, file);
        foreach (var group in document.Diagnostics.DroppedAttributes)
        {
            var count = group.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var noun = group.Count == 1 ? "attribute" : "attributes";
            var where = group.Element is null ? "on other elements" : $"on <{group.Element}>";
            if (group.Namespace is not null)
            {
                where = $"in namespace {group.Namespace}";
            }

            notes.Add(new ImageDiagnostic("svg", "warning", SvgDroppedAttributes.NoteCode, OneLine($"dropped {count} {noun} {where} ({group.Names})"))
            {
                Location = group.Line > 0 ? new ImageDiagnosticLocation(file, group.Line, null, null) : null
            });
        }

        return notes;
    }
    /// <summary>
    ///     Turns what the typed SVG model dropped while it read a drawing into notes.
    /// </summary>
    /// <param name="diagnostics">The findings of the load.</param>
    /// <param name="file">
    ///     The name of the file that was read, for a note about a drawing that is rewritten (a flatten): the notes then have
    ///     the severity <c>warning</c> and the line in their location, and the message without the line; <see langword="null"/>
    ///     (the default) for the notes of an SVG output, which have the severity <c>unsupported</c> and the line in the message.
    /// </param>
    /// <returns>One note for each finding, and one more when further findings were discarded.</returns>
    internal static List<ImageDiagnostic> SvgModelNotes(SvgDiagnostics diagnostics, string? file = null)
    {
        var severity = file is null ? "unsupported" : "warning";
        var notes = new List<ImageDiagnostic>();
        foreach (var item in diagnostics.Items)
        {
            var where = file is null && item.Line > 0 ? $"line {item.Line}: " : string.Empty;
            notes.Add(new ImageDiagnostic("svg", severity, item.Code, OneLine($"{where}{item.Message}"))
            {
                Location = file is not null && item.Line > 0 ? new ImageDiagnosticLocation(file, item.Line, null, null) : null
            });
        }

        if (diagnostics.Truncated)
        {
            notes.Add(new ImageDiagnostic("svg", severity, "svg-more-findings", $"more than {SvgDiagnostics.MaxItems} findings; the rest are not listed"));
        }

        return notes;
    }
}
