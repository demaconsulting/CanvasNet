using System.Globalization;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Files;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.Positions;
using DemaConsulting.CanvasNet.VegaLite;

namespace DemaConsulting.CanvasNet.Viewer.Imaging;

/// <summary>
///     Vega-Lite sources of <see cref="SourceLoader"/>: a chart drawn from its specification.
/// </summary>
/// <remarks>
///     <para>
///         A chart has no pages. Its natural size is the size the library lays the chart out at (<c>Measure</c>), and
///         <c>--scale</c>, <c>--width</c>, and <c>--height</c> are applied to it like they are to any vector source: the
///         chart is drawn sharply at the target size, fitted inside it and centered when both sides are given. The
///         background is the one of the chart (white when it has none) unless <c>--background</c> replaces it.
///     </para>
///     <para>
///         A render is static and offline: the specification is the only thing read from the file system apart from
///         the data files the library itself resolves beside it, no network is used, dates are in UTC, and only the
///         fonts of DemaConsulting.Fonts are used, so the same chart gives the same pixels on every machine. A
///         construct the library does not draw (yet) is returned as a diagnostic (<c>vega-lite</c>, <c>unsupported</c>,
///         with its stable <c>vl-*</c> identifier as the code); with <see cref="SourceOptions.Strict"/> it is an
///         <c>unsupported-feature</c> error instead. A field without a <c>type</c> is drawn with the type Vega-Lite infers
///         and is returned as the note <c>vega-lite-info</c> (severity <c>info</c>, detail <c>vl-type-inferred</c>, located at the
///         channel), which never fails strict mode. A problem with the specification or with the chart is a
///         <c>vega-lite-error</c>; this includes a specification that nests deeper than the parser limit or has a
///         string longer than the string limit, as the SCAD parser's nesting limit is a <c>scad-error</c>.
///         A limit that the library applies while it lays out or draws the chart (rows, ticks, scene items, and so
///         on) is <c>budget-exceeded</c>; a specification file longer than the source limit is <c>corrupt-input</c>, in
///         parity with an overlong SCAD model; and a chart that lays out larger than the maximum image size is
///         <c>size-limit</c>.
///     </para>
///     <para>
///         <b>Files.</b> The data files of the chart are read by the library under <see cref="SourceOptions.FileAccess"/>,
///         relative to the folder of the chart; a data file the policy denies is the error <c>file-access-denied</c>.
///     </para>
///     <para>
///         <b>Pictures.</b> The <c>image</c> marks of a chart show files relative to it: the loader gives the library the same resolver as it gives an SVG file
///         (<see cref="SvgImages"/>, <see cref="CanvasNetViewer.CreateImageResolver(string, FolderImageResolverOptions?)"/>), based at the folder of the chart and under the same file-access policy, so a <c>url</c> may name a raster, an SVG
///         file, a model (<c>part.scad</c>), a page of a document (<c>report.pdf#page=2</c>) or another chart; a remote URL is never fetched. What
///         the resolver reports becomes the notes of the result (a link that cannot be drawn is the warning <c>svg-image-unresolved</c>, a denied one <c>image-access-denied</c>, and the library's own
///         <c>vl-mark-image-unresolved</c> for the same link is left out), the files that were drawn are <c>embed</c> operations, and with <see cref="SourceOptions.Strict"/> a link that was not
///         drawn is an <c>unsupported-feature</c> error, exactly as for the pictures of an SVG file. A chart that is itself embedded (<see cref="LoadContext.UseScopedResolver"/>) uses the resolver
///         of the embedding document and leaves the notes to it.
///     </para>
/// </remarks>
public static partial class SourceLoader
{
    /// <summary>
    ///     The code of a warning of the Vega-Lite library in the diagnostics of a result.
    /// </summary>
    private const string VegaLiteWarningCode = "vega-lite-warning";

    /// <summary>
    ///     The code of an informational note of the Vega-Lite library in the diagnostics of a result (severity <c>info</c>; the <c>vl-*</c> identifier,
    ///     such as <c>vl-type-inferred</c>, is the detail). A note never fails strict mode.
    /// </summary>
    private const string VegaLiteInfoCode = "vega-lite-info";

    /// <summary>
    ///     Reads what a chart declares and the size it is laid out at, by parsing and measuring it; the chart is not
    ///     drawn.
    /// </summary>
    /// <param name="input">Where the bytes of the file come from.</param>
    /// <param name="bytes">The size of the file in bytes.</param>
    /// <param name="fileAccess">The file-access policy of the files the source reads beside it.</param>
    /// <param name="limits">The resource limits of the chart, or <see langword="null"/> for <see cref="VegaLiteLimits.Default"/>.</param>
    /// <returns>
    ///     The facts about the file: the natural size of the chart, 4 channels, and the marks, data references,
    ///     parameters, title, and schema version of the specification.
    /// </returns>
    /// <exception cref="ViewerException">
    ///     Thrown with code <c>vega-lite-error</c> when the specification or the chart is not valid, <c>budget-exceeded</c>
    ///     when a limit is exceeded, and <c>size-limit</c> when the chart is larger than <see cref="Surface.MaxDimension"/>.
    /// </exception>
    private static SourceInfo ProbeVegaLite(SourceInput input, long bytes, FileAccessPolicy fileAccess, VegaLiteLimits? limits)
    {
        // The measure reads the data files, so it is judged by the policy of the caller like the render that follows
        var path = input.Name;
        var document = Read(path, SourceKind.VegaLite, () => OpenVegaLite(input, fileAccess, limits));
        var size = Read(path, SourceKind.VegaLite, () => MeasureChart(() => document.Measure(CreateVegaLiteOptions(new SourceOptions { FileAccess = fileAccess }, null, limits)), path));
        var chart = new ChartFacts(
            [.. document.MarkTypes],
            [.. document.DataReferences.Select(r => new ChartDataReference(r.Kind.ToString().ToLowerInvariant(), r.Url, r.RowCount, r.Location.Line))],
            [.. document.ParameterNames],
            document.Title,
            document.SchemaMajorVersion);
        return new SourceInfo(path, SourceKind.VegaLite, bytes, size.Width, size.Height, 4, true, true, 1, 1, null, [], [], [])
        {
            Chart = chart
        };
    }

    /// <summary>
    ///     Parses a chart from its source: the name of the source is the name of the library's messages, the folder of
    ///     the source is where the relative data files of the chart are looked up, and the policy decides which files
    ///     may be read.
    /// </summary>
    /// <param name="input">Where the bytes of the file come from.</param>
    /// <param name="fileAccess">The file-access policy of the data files.</param>
    /// <param name="limits">The resource limits of the chart, or <see langword="null"/> for <see cref="VegaLiteLimits.Default"/>.</param>
    /// <returns>The parsed chart.</returns>
    private static VegaLiteDocument OpenVegaLite(SourceInput input, FileAccessPolicy fileAccess, VegaLiteLimits? limits)
    {
        using var stream = input.Open();
        return VegaLiteDocument.Open(
            stream,
            new VegaLiteOpenOptions
            {
                BaseDirectory = input.Directory,
                SourceName = input.Name,
                FileAccess = fileAccess,
                Limits = limits,
                Resources = input.Resources,
                Referrer = input.Referrer,
            });
    }

    /// <summary>
    ///     Measures a chart.
    /// </summary>
    /// <param name="measure">The measure of the chart, which gives its natural size.</param>
    /// <param name="path">The path of the file, for messages.</param>
    /// <returns>The natural size of the chart.</returns>
    /// <exception cref="ViewerException">
    ///     Thrown with code <c>size-limit</c> when the chart lays out larger than the maximum image size, and
    ///     <c>vega-lite-error</c> when the library rejects the measure for any other argument failure.
    /// </exception>
    internal static VegaLiteSize MeasureChart(Func<VegaLiteSize> measure, string path)
    {
        try
        {
            return measure();
        }
        catch (ArgumentOutOfRangeException ex) when (ex.ParamName == "options")
        {
            // The library refuses a natural size outside 1 to Surface.MaxDimension on a side and reports it for the
            // options (their scale); this is the only argument failure that means "too large"
            throw new ViewerException(
                ErrorCodes.SizeLimit,
                $"'{path}' lays out larger than the maximum of {Surface.MaxDimension} pixels per side: {OneLine(ex.Message)}",
                "Reduce the width and height of the chart.",
                ex);
        }
        catch (ArgumentException ex)
        {
            // Any other argument failure is a chart the library cannot lay out, never a size problem
            throw new ViewerException(ErrorCodes.VegaLiteError, $"Vega-Lite measure error: {OneLine(ex.Message)}", null, ex);
        }
    }

    /// <summary>
    ///     Draws a chart, mapping the failures of the library to a <see cref="ViewerException"/>.
    /// </summary>
    /// <param name="render">The render of the chart.</param>
    /// <param name="path">The path of the file, for messages.</param>
    /// <returns>The surface; the caller owns it.</returns>
    /// <exception cref="ViewerException">
    ///     Thrown for the allow-listed failures of <see cref="Read{T}"/>, and with code <c>vega-lite-error</c> for an
    ///     argument failure of the library: the target size was validated before the render, so such a failure is a
    ///     chart the library cannot draw and never a usage error.
    /// </exception>
    internal static Surface RenderChart(Func<Surface> render, string path) => RenderChartCore(render, path);

    /// <summary>
    ///     Draws a chart, whatever it is drawn as, mapping the failures of the library to a <see cref="ViewerException"/>.
    /// </summary>
    /// <typeparam name="T">What the chart is drawn as: a surface, or the SVG picture of the export.</typeparam>
    /// <param name="render">The render of the chart.</param>
    /// <param name="path">The path of the file, for messages.</param>
    /// <returns>The result of the render.</returns>
    /// <exception cref="ViewerException">Thrown as for <see cref="RenderChart(Func{Surface}, string)"/>.</exception>
    private static T RenderChartCore<T>(Func<T> render, string path)
    {
        try
        {
            return Read(path, SourceKind.VegaLite, render);
        }
        catch (ArgumentException ex)
        {
            throw new ViewerException(ErrorCodes.VegaLiteError, $"Vega-Lite render error: {OneLine(ex.Message)}", null, ex);
        }
    }

    /// <summary>
    ///     Creates the options of one measure or render of a chart: the fixed, deterministic ones (UTC, the fonts of DemaConsulting.Fonts
    ///     only) and the ones the tool options say (background, strictness).
    /// </summary>
    /// <param name="options">The loading options.</param>
    /// <param name="notes">The list the warnings, informational notes and unsupported features are added to, or <see langword="null"/> to drop them.</param>
    /// <param name="limits">The resource limits of the chart, or <see langword="null"/> for <see cref="VegaLiteLimits.Default"/>.</param>
    /// <param name="resolver">
    ///     The resolver that loads the pictures of the chart's <c>image</c> marks, or <see langword="null"/> for none: the chart then draws
    ///     no picture and reports <c>vl-mark-image</c>, and a measure never needs one.
    /// </param>
    /// <param name="parameters">The values of the chart's parameters (all of them declared by the chart), or <see langword="null"/> for the defaults.</param>
    /// <param name="positions">The collector of the feature positions the load asks for, or <see langword="null"/> for none.</param>
    /// <param name="scale">The scale of a chart drawn at its natural size times a factor (the SVG output); 1 for a chart that is fitted into a size.</param>
    /// <returns>The options.</returns>
    private static VegaLiteRenderOptions CreateVegaLiteOptions(
        SourceOptions options,
        List<ImageDiagnostic>? notes,
        VegaLiteLimits? limits,
        IImageResolver? resolver = null,
        IReadOnlyDictionary<string, object?>? parameters = null,
        PositionCollector? positions = null,
        double scale = 1)
    {
        return new VegaLiteRenderOptions
        {
            Scale = scale,
            Limits = limits ?? VegaLiteLimits.Default,
            PositionHandler = positions is null ? null : position => positions.Offer(position),
            PositionKindFilter = positions is null ? null : positions.IncludesKind,
            Background = options.Background,
            TimeZone = TimeZoneInfo.Utc,
            Fonts = new VegaLiteFontOptions { UseSystemFonts = false },
            Parameters = parameters,
            ImageResolver = resolver,
            WarningHandler = notes == null
                ? null
                : warning => notes.Add(
                    new ImageDiagnostic("vega-lite", "warning", VegaLiteWarningCode, OneLine(warning.ToString()))
                    {
                        Detail = ReadVegaLiteDetail(warning.Message),
                        Location = ToVegaLiteLocation(warning.Location)
                    }),
            InfoHandler = notes == null
                ? null
                : note => notes.Add(
                    new ImageDiagnostic("vega-lite", "info", VegaLiteInfoCode, OneLine(note.ToString()))
                    {
                        Detail = ReadVegaLiteDetail(note.Message),
                        Location = ToVegaLiteLocation(note.Location)
                    }),
            UnsupportedFeatureHandler = notes == null
                ? null
                : unsupported => notes.Add(
                    new ImageDiagnostic(
                        "vega-lite",
                        "unsupported",
                        unsupported.Feature,
                        OneLine(unsupported.Location.IsKnown ? $"{unsupported.Location}: {unsupported.Message}" : unsupported.Message))
                    {
                        Location = ToVegaLiteLocation(unsupported.Location)
                    }),
            ThrowOnUnsupportedFeature = options.Strict
        };
    }

    /// <summary>
    ///     Reads the stable <c>vl-*</c> identifier a warning or an informational note of the Vega-Lite library starts its message with.
    /// </summary>
    /// <param name="message">The message of the warning or note.</param>
    /// <returns>The identifier (for example <c>vl-text-missing-glyph</c>), or <see langword="null"/> when the message has none.</returns>
    private static string? ReadVegaLiteDetail(string message)
    {
        var colon = message.IndexOf(':', StringComparison.Ordinal);
        if (colon <= 3 || !message.StartsWith("vl-", StringComparison.Ordinal))
        {
            return null;
        }

        var identifier = message[..colon];
        return identifier.All(static c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-') ? identifier : null;
    }

    /// <summary>
    ///     Converts the position the Vega-Lite library reports to the location of a note.
    /// </summary>
    /// <param name="location">The position in the specification.</param>
    /// <returns>The location, or <see langword="null"/> when the library does not know it.</returns>
    private static ImageDiagnosticLocation? ToVegaLiteLocation(VegaLiteLocation location)
    {
        if (!location.IsKnown)
        {
            return null;
        }

        int? line = location.Line > 0 ? location.Line : null;
        int? column = location.Column > 0 ? location.Column : null;
        var pointer = string.IsNullOrEmpty(location.Pointer) ? null : location.Pointer;
        return new ImageDiagnosticLocation(location.File, line, column, pointer);
    }

    /// <summary>
    ///     Maps a failure to render a chart that was read successfully to a <see cref="ViewerException"/>.
    /// </summary>
    /// <param name="exception">The failure.</param>
    /// <returns>
    ///     The exception to throw: <c>file-access-denied</c> when the file-access policy denied a data file,
    ///     <c>budget-exceeded</c> when the chart exceeded a limit of the library (rows, fields, ticks, scene items, and so
    ///     on), otherwise <c>vega-lite-error</c> (missing or invalid data, an invalid property value, and so on); the
    ///     location of the failure (with its JSON pointer) is the <see cref="ViewerException.Location"/>, and the library
    ///     gives such a failure no detail code.
    /// </returns>
    /// <remarks>
    ///     The library names every limit it enforces in the message, either as <c>the limit of N</c>, as
    ///     <c>the limit (MaxViews)</c>, or with the name of the limit (<c>VegaLiteLimits.MaxSceneItems</c>); a test pins
    ///     the texts, because the library gives no other way to tell a limit from another failure.
    /// </remarks>
    internal static ViewerException MapVegaLiteRender(VegaLiteRenderException exception)
    {
        var message = OneLine(exception.Message);
        if (IsFileAccessDenial(exception))
        {
            return SourceFailure(ErrorCodes.FileAccessDenied, $"Vega-Lite data file denied: {message}", FileAccessDeniedHint, exception);
        }

        if (!IsVegaLiteLimit(message))
        {
            return SourceFailure(ErrorCodes.VegaLiteError, $"Vega-Lite render error: {message}", null, exception);
        }

        return SourceFailure(
            ErrorCodes.BudgetExceeded,
            $"The Vega-Lite chart exceeds a limit: {message}",
            "Simplify the chart or reduce its data.",
            exception);
    }

    /// <summary>
    ///     Determines whether a message of the Vega-Lite library reports that a limit was exceeded.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <returns><see langword="true"/> when the message names a limit.</returns>
    private static bool IsVegaLiteLimit(string message)
    {
        return message.Contains("the limit of ", StringComparison.Ordinal)
               || message.Contains("the limit (Max", StringComparison.Ordinal)
               || message.Contains("VegaLiteLimits.", StringComparison.Ordinal);
    }

    /// <summary>
    ///     A chart opened for drawing.
    /// </summary>
    private sealed class VegaLitePageSource : PageSource
    {
        /// <summary>
        ///     The parsed chart.
        /// </summary>
        private readonly VegaLiteDocument _document;

        /// <summary>
        ///     Initializes a new instance of the <see cref="VegaLitePageSource"/> class.
        /// </summary>
        /// <param name="document">The parsed chart.</param>
        /// <param name="info">The facts about the file.</param>
        /// <param name="options">The loading options.</param>
        /// <param name="input">Where the bytes of the file come from.</param>
        /// <param name="context">The hooks of the caller.</param>
        private VegaLitePageSource(VegaLiteDocument document, SourceInfo info, SourceOptions options, SourceInput input, LoadContext context)
            : base(info, options, input, context)
        {
            _document = document;
        }

        /// <summary>
        ///     Opens a chart.
        /// </summary>
        /// <param name="input">Where the bytes of the file come from.</param>
        /// <param name="info">The facts about the file.</param>
        /// <param name="options">The loading options.</param>
        /// <param name="context">The hooks of the caller.</param>
        /// <returns>The page source.</returns>
        /// <exception cref="ViewerException">Thrown when the file cannot be read or is not a valid specification.</exception>
        public static VegaLitePageSource Open(SourceInput input, SourceInfo info, SourceOptions options, LoadContext context)
        {
            var document = Read(info.Path, SourceKind.VegaLite, () => OpenVegaLite(input, options.FileAccess, context.Limits.VegaLite));
            return new VegaLitePageSource(document, info, options, input, context);
        }

        /// <inheritdoc />
        protected override LoadedSource LoadPageCore(int page)
        {
            var notes = new List<ImageDiagnostic>();
            var parameters = SelectVegaLiteParameters(_document, Info, Options, notes);

            // A parameter can change the layout (a filter that changes a band scale's step), and the probe measured the chart with
            // the defaults, so a parameterized chart is measured again before the target size is worked out from its natural size
            var info = Info;
            if (parameters is not null)
            {
                var measured = Read(
                    Info.Path,
                    SourceKind.VegaLite,
                    () => MeasureChart(() => _document.Measure(CreateVegaLiteOptions(Options, null, Context.Limits.VegaLite, null, parameters)), Info.Path));
                info = Info with { Width = measured.Width, Height = measured.Height };
            }

            var (width, height) = ComputeTargetSize(info.Path, info.Width, info.Height, Options);

            // The pictures of the chart's image marks: through the resolver of the embedding document when there is one, else through a resolver
            // based at the folder of the chart, which is where the relative data files of the chart are looked up too
            var scoped = Context.UseScopedResolver;
            var images = scoped ? null : new SvgImages(Info.Path, Options);
            var positions = CreatePositionCollector(Options);
            var renderOptions = CreateVegaLiteOptions(Options, notes, Context.Limits.VegaLite, scoped ? Context.ScopedResolver : images!.Resolver, parameters, positions);

            // The surface is charged before the chart is drawn, so a chart that cannot be paid for costs nothing
            Context.ChargeSurface(width, height);
            Surface surface;
            try
            {
                surface = RenderChart(() => _document.Render(width, height, renderOptions, Context.CancellationToken), Info.Path);
            }
            catch (ImageSourceException ex) when (images is not null)
            {
                throw images.Map(ex);
            }

            // A selector that matched nothing refuses a strict load before anything is returned
            ThrowForUnmatchedPositions(positions, Options.Strict && Context.WarnUnmatchedPositions, surface);
            var fields = new List<(string Name, object Value)>
            {
                ("width", width),
                ("height", height),
                ("timeZone", "UTC")
            };
            if (Options.Background is { } background)
            {
                fields.Add(("background", FormatColor(background)));
            }

            if (parameters is not null)
            {
                fields.Add(("params", parameters.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}={FormatParameterValue(p.Value)}").ToList()));
            }

            var operations = new List<AppliedOperation> { Operation("render", [.. fields]) };
            if (images is null)
            {
                return WithPositions(new LoadedSource(surface, info, 1, true, notes, [], operations), positions, "vega-lite", Context.WarnUnmatchedPositions);
            }

            try
            {
                // A reference that was not drawn is an error in strict mode, as it is for the pictures of an SVG file
                if (Options.Strict)
                {
                    images.ThrowForUnresolved();
                }

                operations.AddRange(images.Operations());
                notes.AddRange(images.Notes());
                return WithPositions(
                    new LoadedSource(surface, info, 1, true, DropDuplicateUnresolved(notes, images.Resolver.Diagnostics, "vl-mark-image-unresolved"), [.. images.Resolver.Echo], operations),
                    positions,
                    "vega-lite", Context.WarnUnmatchedPositions);
            }
            catch
            {
                surface.Dispose();
                throw;
            }
        }

    }

    /// <summary>
    ///     Chooses the parameters to draw a chart with: the ones the options set that the chart declares.
    /// </summary>
    /// <param name="document">The chart.</param>
    /// <param name="info">The facts about the file, for messages.</param>
    /// <param name="options">The loading options.</param>
    /// <param name="notes">The list the warning for each parameter the chart does not declare is added to.</param>
    /// <returns>The values by name, or <see langword="null"/> when the chart is drawn with the defaults of its specification.</returns>
    /// <exception cref="ViewerException">
    ///     Thrown with code <c>vega-lite-error</c> when the options name a parameter the chart does not declare and
    ///     <see cref="ChartOptions.WarnOnUnknownParameters"/> is not set; the message lists the declared names.
    /// </exception>
    private static IReadOnlyDictionary<string, object?>? SelectVegaLiteParameters(VegaLiteDocument document, SourceInfo info, SourceOptions options, List<ImageDiagnostic> notes)
    {
        if (options.VegaLite is not { Parameters.Count: > 0 } chart)
        {
            return null;
        }

        var declared = new HashSet<string>(document.ParameterNames, StringComparer.Ordinal);
        var unknown = chart.Parameters.Keys.Where(name => !declared.Contains(name)).Order(StringComparer.Ordinal).ToList();
        if (unknown.Count == 0)
        {
            return chart.Parameters;
        }

        var known = DescribeDeclaredParameters(declared);
        if (!chart.WarnOnUnknownParameters)
        {
            throw new ViewerException(
                ErrorCodes.VegaLiteError,
                $"The chart '{info.Path}' declares no parameter named {ShowName(unknown[0])} ({known}).",
                declared.Count == 0 ? "Add a params entry to the specification, or remove the parameter." : "Check the spelling of the parameter name.");
        }

        // A link is not a command line: the chart is drawn without the parameters it does not declare, and says so
        notes.AddRange(unknown.Select(name => UnknownParameterNote(name, known)));

        var kept = chart.Parameters.Where(p => declared.Contains(p.Key)).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        return kept.Count == 0 ? null : kept;
    }

    /// <summary>
    ///     Lists the parameters a chart declares for a message.
    /// </summary>
    /// <param name="declared">The names the chart declares.</param>
    /// <returns><c>the chart declares no parameters</c>, or <c>declared:</c> and the names in order.</returns>
    private static string DescribeDeclaredParameters(IReadOnlyCollection<string> declared)
    {
        return declared.Count == 0 ? "the chart declares no parameters" : $"declared: {string.Join(", ", declared.Order(StringComparer.Ordinal))}";
    }

    /// <summary>
    ///     Creates the warning for a fragment parameter that names no parameter of the chart.
    /// </summary>
    /// <param name="name">The name that follows the <c>param.</c> prefix.</param>
    /// <param name="known">What the chart declares, from <see cref="DescribeDeclaredParameters"/>.</param>
    /// <returns>The warning <c>vl-param-unknown</c>.</returns>
    private static ImageDiagnostic UnknownParameterNote(string name, string known)
    {
        return new ImageDiagnostic(
            "vega-lite",
            "warning",
            VegaLiteImageSource.UnknownParameterCode,
            $"the fragment parameter {ShowName(VegaLiteImageSource.ParameterPrefix + name)} names no parameter of the chart and is ignored ({known})");
    }

    /// <summary>
    ///     Creates the warnings for the <c>param.</c> parameters of the fragment of an input that name no parameter of the chart.
    /// </summary>
    /// <param name="names">The names that follow the <c>param.</c> prefix, in the order they are reported.</param>
    /// <param name="declared">The names the chart declares.</param>
    /// <returns>One warning <c>vl-param-unknown</c> for each name.</returns>
    internal static IEnumerable<ImageDiagnostic> UnknownParameterNotes(IEnumerable<string> names, IReadOnlyCollection<string> declared)
    {
        var known = DescribeDeclaredParameters(declared);
        return names.Select(name => UnknownParameterNote(name, known));
    }

    /// <summary>
    ///     Shows the name of a parameter in a message: quoted, without control characters, and cut at 40 characters.
    /// </summary>
    /// <param name="name">The name, which can come from the fragment of a link.</param>
    /// <returns>The quoted name.</returns>
    private static string ShowName(string name)
    {
        var shown = new string([.. name.Take(40).Select(c => char.IsControl(c) ? '?' : c)]);
        return name.Length > 40 ? $"'{shown}...'" : $"'{shown}'";
    }

    /// <summary>
    ///     Writes the value of a chart parameter for the <c>params</c> field of the render operation: JSON for a structured value.
    /// </summary>
    /// <param name="value">The value: <see langword="null"/>, a boolean, a number, a string, a list or a dictionary.</param>
    /// <returns>The text, for example <c>5</c>, <c>"EU"</c> or <c>{"x":[2,6]}</c>.</returns>
    private static string FormatParameterValue(object? value)
    {
        return value switch
        {
            null => "null",
            bool flag => flag ? "true" : "false",
            string text => System.Text.Json.JsonSerializer.Serialize(text, ParameterTextOptions),
            IEnumerable<KeyValuePair<string, object?>> map => "{" + string.Join(
                ",",
                map.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                    .Select(pair => System.Text.Json.JsonSerializer.Serialize(pair.Key, ParameterTextOptions) + ":" + FormatParameterValue(pair.Value))) + "}",
            System.Collections.IEnumerable list => "[" + string.Join(",", list.Cast<object?>().Select(FormatParameterValue)) + "]",
            IFormattable number => number.ToString("R", CultureInfo.InvariantCulture),
            _ => value.ToString() ?? string.Empty
        };
    }

    /// <summary>
    ///     The JSON options that write the text of a parameter without escaping what need not be escaped.
    /// </summary>
    private static readonly System.Text.Json.JsonSerializerOptions ParameterTextOptions = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>
    ///     Removes the warning of a library (a Vega-Lite chart, a Mermaid diagram) about a picture that the resolver did not give when the resolver has reported
    ///     the same link itself.
    /// </summary>
    /// <param name="notes">The notes of the render: the library's, then the resolver's.</param>
    /// <param name="reported">The notes of the folder resolver.</param>
    /// <param name="libraryDetail">The <see cref="ImageDiagnostic.Detail"/> of the library's warning: <c>vl-mark-image-unresolved</c> or <c>mermaid-image-unresolved</c>.</param>
    /// <returns>The notes without the library's duplicates.</returns>
    /// <remarks>
    ///     The folder resolver says why it could not draw a link (<c>svg-image-unresolved</c> names the reason: a missing file, a remote URL; <c>image-access-denied</c> the policy that denied it); the
    ///     library's warning only says that nothing came back. When both exist for the same link the resolver's is the one that helps the user.
    ///     A library warning for a link that the resolver did not report (a resolver that returns nothing without a note) stays.
    /// </remarks>
    private static List<ImageDiagnostic> DropDuplicateUnresolved(List<ImageDiagnostic> notes, IReadOnlyList<ImageSourceDiagnostic> reported, string libraryDetail)
    {
        var unresolvedLinks = reported
            .Where(d => d.Code is FolderImageResolver.UnresolvedCode or FolderImageResolver.AccessDeniedCode or FolderImageResolver.TooLargeCode
                or FolderImageResolver.FragmentInvalidCode or FolderImageResolver.PageOutOfRangeCode)
            .Select(d => UnresolvedMessage.Match(d.Message))
            .Where(m => m.Success)
            .Select(m => m.Groups["href"].Value)
            .ToHashSet(StringComparer.Ordinal);
        return [.. notes.Where(n => !(n.Detail == libraryDetail && unresolvedLinks.Any(link => n.Message.Contains($"'{link}'", StringComparison.Ordinal))))];
    }
}
