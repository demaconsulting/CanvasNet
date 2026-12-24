using System.Globalization;
using System.Text.Json;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Positions;
using DemaConsulting.CanvasNet.Viewer;
using DemaConsulting.CanvasNet.Viewer.Imaging;

namespace DemaConsulting.CanvasNet.Tool.Commands;

/// <summary>
///     The <c>render</c> command (alias <c>convert</c>): loads an image or drawing, and writes it as PNG, JPEG, BMP, or
///     TIFF, or as SVG (for a MathML equation, a Mermaid or PlantUML diagram, a Vega-Lite chart, or an SVG drawing).
/// </summary>
/// <remarks>
///     <para>
///         The command parses the command line, checks the options against the kind of the input, and prints the
///         result; the work - one pass of load, transform, and write - is <see cref="ImageRenderer"/> of the Viewer
///         library. Loading is <see cref="SourceLoader"/>: a vector
///         source (SVG, a Vega-Lite chart, a Mermaid or PlantUML diagram, a MathML equation, or a page of a PDF, PPTX, or VSDX document) is rendered directly at the requested size, over
///         white unless a background is given; a raster source is decoded, turned upright by its EXIF orientation
///         (unless <c>--no-auto-orient</c>), and resized when a size is requested. Writing is
///         <see cref="ImageWriter"/>: the format comes from the extension or <c>--format</c>, JPEG is flattened over
///         the background, an existing output is overwritten unless <c>--no-clobber</c>, and the output may not be the
///         input. The result is one text line per output, or one JSON document with <c>--json</c>.
///     </para>
///     <para>
///         A document renders the page chosen with <c>--page</c> (the first by default), or every page with
///         <c>--all-pages</c>; with <c>--all-pages</c> the output names a directory or contains <c>{page}</c>, which
///         is replaced by the page number. Everything that can be checked before pixels are decoded (the input, the
///         pages, the format, and every output path) is checked first, and the document is opened once for all pages.
///     </para>
///     <para>
///         The image pipeline (<see cref="ImagePipeline"/>, read from the command line by
///         <see cref="ImagePipelineParser"/>) runs between the load and the write: the operations
///         <c>--crop</c>, <c>--resize</c>, <c>--fit</c>, <c>--rotate</c>, <c>--flip</c>, <c>--pad</c>, and the photo tools
///         <c>--grayscale</c>, <c>--invert</c>, <c>--threshold</c>, <c>--levels</c>, <c>--brightness</c>,
///         <c>--contrast</c>, <c>--auto-levels</c>, <c>--deskew</c>, <c>--trim</c>, and <c>--grid</c> are applied to
///         the loaded pixels in the order they were written, so one decode and one encode serve the whole chain. The
///         verbs <c>crop</c>, <c>resize</c>, <c>rotate</c>, <c>flip</c>, and <c>pad</c> are this same class constructed
///         with a verb: the verb's positional operand becomes the first operation. The size options of the source
///         (<c>--scale</c>, <c>--width</c>, <c>--height</c>, <c>--size</c>) are handled by the loader, so they act
///         before the first operation.
///     </para>
///     <para>
///         The class is split into <c>RenderCommand.Options.cs</c> (the option declarations and the reading of the
///         settings), <c>RenderCommand.FileAccess.cs</c> (the file-access options shared by every reading command),
///         <c>RenderCommand.Verbs.cs</c> (the verbs), and this file (the run).
///     </para>
/// </remarks>
internal sealed partial class RenderCommand : ICommand
{
    /// <inheritdoc />
    public string Name => _verb ?? "render";

    /// <inheritdoc />
    public IReadOnlyList<string> Aliases => _verb == null ? ["convert"] : [];

    /// <inheritdoc />
    public string Summary => _verb == null
        ? "Render or convert an image, drawing, or document page to PNG, JPEG, BMP, or TIFF (or a MathML equation, Mermaid or PlantUML diagram, Vega-Lite chart, or SVG drawing to SVG), with optional transformations"
        : VerbTexts[_verb].Summary;

    /// <inheritdoc />
    public IReadOnlyList<OptionSpec> Options => OptionTable;

    /// <inheritdoc />
    public string Usage => _verb == null ? RenderUsage : VerbUsage(_verb);

    /// <summary>
    ///     Gets the usage text of the <c>render</c> command.
    /// </summary>
    private static string RenderUsage =>
        "canvasnet render <input> -o <output> [options]" + Environment.NewLine
        + Environment.NewLine
        + "Reads PNG, JPEG, BMP, TIFF, GIF, JPEG 2000, SVG, PDF, PPTX, VSDX, SCAD, Vega-Lite (.vl.json, .vl), Mermaid" + Environment.NewLine
        + "(.mmd, .mermaid), PlantUML (.puml, .plantuml, .pu), MathML (.mml), or TeX math (.tex) and writes the format of the output" + Environment.NewLine
        + "extension. Vector sources are flattened over white; a JPEG is turned upright by its EXIF orientation." + Environment.NewLine
        + "A PDF page, PPTX slide, or VSDX page is 96 dpi by default; choose it with --page and the size with --dpi." + Environment.NewLine
        + "An OpenSCAD model is drawn from one viewpoint (--view, --azimuth, --elevation, --projection) at 800x800" + Environment.NewLine
        + "pixels unless a size is given (a model that is entirely 2D is drawn from the top unless a view is chosen);" + Environment.NewLine
        + "-D sets its variables. Its include and use directives are read relative to the file that names them, and one" + Environment.NewLine
        + "that names a missing file is an error." + Environment.NewLine
        + "A Vega-Lite chart is drawn at the size its specification lays out (--scale, --width, and --height resize it" + Environment.NewLine
        + "sharply) over its own background, white by default, with UTC dates and the fonts of DemaConsulting.Fonts. Its local data" + Environment.NewLine
        + "files (CSV, TSV, DSV with format.delimiter, or JSON named by a url) are read relative to" + Environment.NewLine
        + "the folder of the specification, and one that is missing is an error; there is" + Environment.NewLine
        + "no data-folder option, and nothing is read from the network. Delimited text is not type-inferred" + Environment.NewLine
        + "unless its format.parse is \"auto\". --param name=value sets a parameter of the chart (a number, true, false, text," + Environment.NewLine
        + "or a JSON array or object such as brush={\"x\":[2,6]}; repeatable). A feature that is not supported yet is reported" + Environment.NewLine
        + "(an error with --strict)." + Environment.NewLine
        + "A Mermaid diagram (flowchart, sequence, class, state, or entity relationship diagram, pie chart, gantt chart," + Environment.NewLine
        + "mindmap, packet diagram, or git graph) is drawn at the size Mermaid lays it out at, with the fonts of DemaConsulting.Fonts; --theme" + Environment.NewLine
        + "sets its theme (default, base, dark, forest, or neutral) unless the text sets one. A gantt chart has no today line" + Environment.NewLine
        + "(the tool sets no clock). A diagram type that is not drawn (journey, timeline, and so on) is an empty picture with" + Environment.NewLine
        + "the note mermaid-diagram-unsupported; run 'canvasnet help mermaid' for what is supported." + Environment.NewLine
        + "A PlantUML sequence, activity, class, object, state, use case, component, or deployment diagram is drawn at the size PlantUML lays it out at," + Environment.NewLine
        + "with its default look and the fonts of DemaConsulting.Fonts; its !include files are read relative to the file that names them. Another" + Environment.NewLine
        + "diagram type (timing, a mindmap, and so on) is an empty picture with the note plantuml-diagram-unsupported; --theme and --positions do" + Environment.NewLine
        + "not apply; run 'canvasnet help plantuml' for what is supported." + Environment.NewLine
        + "A MathML equation (.mml, MathML Core) is drawn at its natural size at a 16 px font size (--scale, --width, and" + Environment.NewLine
        + "--height draw it sharply at another size) over white, with the Noto Sans Math font of DemaConsulting.Fonts; eq.mml#display=inline lays it" + Environment.NewLine
        + "out inline instead of in its own display. --theme and --positions do not apply; run 'canvasnet help mathml'." + Environment.NewLine
        + "A TeX math file (.tex) holds the text of one equation, as written between $ signs ($..$, $$..$$, \\(..\\), and \\[..\\] around it" + Environment.NewLine
        + "are optional); it is a display equation unless the delimiters or eq.tex#display=inline say inline, and is drawn like a MathML equation;" + Environment.NewLine
        + "run 'canvasnet help mathml/tex' for the commands that are supported." + Environment.NewLine
        + "An output that ends in .svg writes SVG instead of pixels, for a MathML or TeX equation (drawn as text, paths, and rectangles at the size" + Environment.NewLine
        + "its picture would have, transparent unless --background is given), for a Mermaid diagram (drawn as paths, text, and its pictures at" + Environment.NewLine
        + "the size its picture would have, transparent unless --background is given; --theme applies and --positions does not)," + Environment.NewLine
        + "for a PlantUML diagram (drawn as paths and text at the size" + Environment.NewLine
        + "its picture would have, over its own background unless --background is given), for a Vega-Lite chart (drawn as rectangles, lines," + Environment.NewLine
        + "paths, text, and its pictures at the size its picture would have, over its own background unless --background is given;" + Environment.NewLine
        + "--param applies and --positions does not), and for an SVG drawing (read and written back as" + Environment.NewLine
        + "clean SVG; unknown and foreign elements are dropped and reported). Any other input is an unsupported-format error, and the image" + Environment.NewLine
        + "operations below are a usage-error." + Environment.NewLine
        + "An SVG drawing can embed a picture, model, chart, Mermaid or PlantUML diagram, MathML equation, SVG file, or document page that sits" + Environment.NewLine
        + "beside it with <image href=\"part.scad\" .../> (report.pdf#page=2 chooses a page; part.scad#def.width=20" + Environment.NewLine
        + "and chart.vl.json#param.cutoff=50 set a variable or a parameter); run 'canvasnet help svg' for the file" + Environment.NewLine
        + "types, the link rule, the fragment, and an example." + Environment.NewLine
        + "An input path takes the same fragment: report.pdf#page=3, part.scad#view=top&def.width=20 (quote it in a shell:" + Environment.NewLine
        + "& ends a command), chart.vl.json#param.cutoff=50, flow.mmd#theme=dark. It overrides --page, --view, --azimuth," + Environment.NewLine
        + "--elevation, --projection, --theme, -D, and --param for that input; a '#' is a fragment only when no file has that" + Environment.NewLine
        + "exact name. 'canvasnet help svg' lists the parameters." + Environment.NewLine
        + "Every file a document references (an image, a picture, an include, a data file) is read as Pandoc reads it;" + Environment.NewLine
        + "--file-access roots (or --allow-root <folder>) confines them and no-symlinks refuses links: 'canvasnet help files'." + Environment.NewLine
        + "The operations --crop, --resize, --fit, --rotate, --flip, --pad, and the photo tools --grayscale, --invert," + Environment.NewLine
        + "--threshold, --levels, --brightness, --contrast, --auto-levels, --deskew, --trim, and --grid (repeatable) are" + Environment.NewLine
        + "applied in the order written, after the source is loaded and sized; crop, resize, rotate, flip, and pad are" + Environment.NewLine
        + "commands of their own. --rotate takes any angle; --deskew and --json report the tilt that was found." + Environment.NewLine
        + "--positions <selector> (a diagram or a chart, with --json; repeatable) reports the box and attach pixel of the" + Environment.NewLine
        + "features it matches - all, node:send, edge:@from=A, mark:x=Nov - in the written image: 'canvasnet help positions'." + Environment.NewLine
        + "An option with a value may be given once, unless it is marked repeatable (-o and --output count as one); an option name" + Environment.NewLine
        + "is never read as a value (write --output=--scale for such a value), but a value may start with a dash (--rotate -90)." + Environment.NewLine
        + Environment.NewLine
        + "Examples:" + Environment.NewLine
        + "  canvasnet render drawing.svg -o drawing.png" + Environment.NewLine
        + "  canvasnet render drawing.svg --width 1200 -o drawing.png" + Environment.NewLine
        + "  canvasnet render report.pdf --page 2 --dpi 150 -o page2.png" + Environment.NewLine
        + "  canvasnet render slides.pptx --all-pages -o out/slide-{page}.png" + Environment.NewLine
        + "  canvasnet render part.scad --view top -D width=30 -o part-top.png" + Environment.NewLine
        + "  canvasnet render \"part.scad#view=top&def.width=30\" -o part-top.png" + Environment.NewLine
        + "  canvasnet render \"report.pdf#page=3\" -o page3.png" + Environment.NewLine
        + "  canvasnet render part.scad --azimuth 30 --elevation 20 --projection perspective -o part.png" + Environment.NewLine
        + "  canvasnet render chart.vl.json --scale 2 -o chart.png" + Environment.NewLine
        + "  canvasnet render chart.vl.json --param cutoff=50 -o chart.png" + Environment.NewLine
        + "  canvasnet render flow.mmd --theme dark --scale 2 -o flow.png" + Environment.NewLine
        + "  canvasnet render flow.mmd --positions node:send --positions edge -o flow.png --json" + Environment.NewLine
        + "  canvasnet render seq.puml --scale 2 -o seq.png" + Environment.NewLine
        + "  canvasnet render quadratic.mml --scale 3 -o quadratic.png" + Environment.NewLine
        + "  canvasnet render quadratic.mml -o quadratic.svg" + Environment.NewLine
        + "  canvasnet render euler.tex --scale 3 -o euler.png" + Environment.NewLine
        + "  canvasnet render flow.mmd -o flow.svg" + Environment.NewLine
        + "  canvasnet render seq.puml -o seq.svg" + Environment.NewLine
        + "  canvasnet render chart.vl.json -o chart.svg" + Environment.NewLine
        + "  canvasnet render diagram.svg --file-access roots,no-symlinks -o diagram.png" + Environment.NewLine
        + "  canvasnet render photo.jpg --crop 10%,10%,80%,80% --resize 800x600 -o small.png" + Environment.NewLine
        + "  canvasnet render logo.png --fit 256x256 --pad 8 --pad-color white -o icon.png" + Environment.NewLine
        + "  canvasnet render napkin.jpg --fit 2048x2048 --auto-levels --deskew --trim -o sketch.png --json" + Environment.NewLine
        + "  canvasnet render sketch.png --grayscale --threshold auto -o bw.png" + Environment.NewLine
        + "  canvasnet render sketch.png --grid 100 -o sketch-grid.png" + Environment.NewLine
        + "  canvasnet render shot.png -o shot.jpg --quality 85 --json" + Environment.NewLine
        + "  canvasnet convert scan.tif -o scan.png --no-clobber";

    /// <inheritdoc />
    public void Run(Context context, IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(args);

        // The work is shared with the pandoc-filter command; everything below only formats what it returns
        var (settings, info, result) = Execute(args, _verb, context.Json);
        var outputs = result.Pages;

        if (context.Json)
        {
            context.WriteJson(ResultWriter.Success(Name, writer => WriteJsonFields(writer, info, settings, outputs)));
        }
        else
        {
            foreach (var output in outputs)
            {
                context.WriteLine(RenderText(output));
                foreach (var warning in RenderWarnings(output))
                {
                    context.WriteWarning(warning);
                }
            }

            // What the loader left out of the picture is not silent: it goes to standard error after the result line
            context.WriteDiagnostics(
                outputs.SelectMany(o => o.Diagnostics).Select(d => ((string?)settings.Input, d)),
                outputs.SelectMany(o => o.Echo));
        }
    }

    /// <summary>
    ///     Parses the arguments of <c>render</c> (or of a verb), checks them against the input, and renders: the whole work
    ///     of the command without any output.
    /// </summary>
    /// <param name="args">The command arguments: everything after the command name except the global options.</param>
    /// <param name="verb">The verb being run (<c>crop</c>, <c>resize</c>, ...), or <see langword="null"/> for <c>render</c>.</param>
    /// <param name="json">Whether <c>--json</c> was given; <c>--positions</c> needs it, since the positions are a field of the JSON result.</param>
    /// <returns>The settings that were read, the facts about the input, and what was rendered.</returns>
    /// <exception cref="ToolException">
    ///     Thrown with code <c>usage-error</c> for a malformed command line or an option that does not apply to the input,
    ///     and with the codes of <see cref="ReadSettings"/>.
    /// </exception>
    /// <exception cref="ViewerException">Thrown with the library's code when the input cannot be loaded, drawn, or written.</exception>
    /// <remarks>
    ///     <see cref="Run"/> formats what this returns; the <c>pandoc-filter</c> command calls it directly with the argument
    ///     list the Pandoc filter used to pass to <c>canvasnet render ... --json</c>, so a picture is drawn exactly as that
    ///     command draws it. Stateless and safe to call from several threads at once: every input is a parameter.
    /// </remarks>
    internal static (Settings Settings, SourceInfo Info, RenderResult Result) Execute(IReadOnlyList<string> args, string? verb = null, bool json = true)
    {
        ArgumentNullException.ThrowIfNull(args);

        var reader = ArgumentReader.Parse(verb ?? "render", args, OptionTable);
        var settings = ReadSettings(reader, verb);

        // The positions are a field of the JSON result: without it there is nowhere to report them
        if (settings.Source.Positions != null && !json)
        {
            throw new ToolException(
                ErrorCodes.UsageError,
                $"The option {PositionsOption} reports its positions in the JSON result, but --json was not given.",
                "Add --json.");
        }

        // Report every mistake about the input, the pages, and the outputs before any pixels are decoded; a '#' fragment
        // of the input (part.scad#def.width=20) is read and checked here too
        var info = SourceLoader.Probe(InputReference.Parse(settings.Input), settings.Source.FileAccess);
        if (settings.Source.Scad != null && !info.Format.IsModel())
        {
            throw new ToolException(
                ErrorCodes.UsageError,
                $"The options {string.Join(", ", ScadOptionNames)} only apply to an OpenSCAD model, but '{settings.Input}' is a {info.Format.ToFormatName()} file.",
                "Remove them, or render a .scad file.");
        }

        if (settings.Source.VegaLite != null && !info.Format.IsChart())
        {
            throw new ToolException(
                ErrorCodes.UsageError,
                $"The option {string.Join(", ", ChartOptionNames)} only applies to a Vega-Lite chart, but '{settings.Input}' is a {info.Format.ToFormatName()} file.",
                "Remove it, or render a .vl.json file.");
        }

        // A PlantUML diagram is a diagram too, and a MathML equation a vector source, but neither has a theme or reports positions
        if (settings.Source.Mermaid != null && info.Format != SourceKind.Mermaid)
        {
            throw new ToolException(
                ErrorCodes.UsageError,
                $"The option {string.Join(", ", DiagramOptionNames)} only applies to a Mermaid diagram, but '{settings.Input}' is a {info.Format.ToFormatName()} file.",
                "Remove it, or render a .mmd file.");
        }

        if (settings.Source.Positions != null && info.Format != SourceKind.Mermaid && !info.Format.IsChart())
        {
            throw new ToolException(
                ErrorCodes.UsageError,
                $"The option {PositionsOption} only applies to a Mermaid diagram or a Vega-Lite chart, but '{settings.Input}' is a {info.Format.ToFormatName()} file.",
                "Remove it, or render a .mmd or .vl.json file; an OpenSCAD model reports its anchors instead ('canvasnet help scad anchors').");
        }

        // The operation reports the mistakes about the pages and the outputs before any pixels are decoded, then
        // loads, transforms, and writes every page
        var result = ImageRenderer.Execute(
            info,
            new RenderRequest(settings.Output)
            {
                AllPages = settings.AllPages,
                Source = settings.Source,
                Write = settings.Write,
                Operations = settings.Operations
            });
        return (settings, info, result);
    }

    /// <summary>
    ///     Renders the one-line text result of one page.
    /// </summary>
    /// <param name="output">The page that was written.</param>
    /// <returns>
    ///     The text, for example <c>wrote out.png (816x1056 png, 41208 bytes) from in.svg</c>; a page of a document
    ///     adds <c>page N</c>.
    /// </returns>
    private static string RenderText(RenderedPage output)
    {
        var result = output.Result;
        var page = output.Info.Format.IsDocument() ? $" page {output.Page}" : string.Empty;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"wrote {result.Path} ({result.Width}x{result.Height} {result.Format.ToFormatName()}, {result.Bytes} bytes) from {output.Info.Specifier}{page}");
    }

    /// <summary>
    ///     Renders non-fatal warnings recorded by image operations.
    /// </summary>
    /// <param name="output">The rendered page.</param>
    /// <returns>Warning lines for operation reports that explain a skipped best-effort operation.</returns>
    private static IEnumerable<string> RenderWarnings(RenderedPage output)
    {
        foreach (var operation in output.Operations.Where(o => o.Op == "deskew"))
        {
            var reason = operation.Fields.FirstOrDefault(f => f.Key == "reason").Value;
            if (reason is string text)
            {
                yield return $"warning: deskew was not applied: {text}";
            }
        }
    }

    /// <summary>
    ///     Writes the command's fields of the JSON document.
    /// </summary>
    /// <param name="writer">The writer positioned inside the document's top-level object.</param>
    /// <param name="source">The facts about the input file.</param>
    /// <param name="settings">The settings.</param>
    /// <param name="outputs">The pages that were written, in order.</param>
    /// <remarks>
    ///     The <c>input</c> object has <c>page</c> and <c>pageCount</c> for a document (<c>page</c> only when one page
    ///     was rendered), and <c>natural</c> is the size of the first page rendered. <c>operations</c>,
    ///     <c>outputs</c>, and <c>diagnostics</c> list every page; each output and each note of a document names its
    ///     page. For an OpenSCAD model (and only for one) <c>anchors</c> follows <c>echo</c> (see <see cref="WriteAnchors"/>).
    /// </remarks>
    private static void WriteJsonFields(Utf8JsonWriter writer, SourceInfo source, Settings settings, IReadOnlyList<RenderedPage> outputs)
    {
        var isDocument = source.Format.IsDocument();

        writer.WriteStartObject("tool");
        writer.WriteString("name", "canvasnet");
        writer.WriteString("version", Program.Version);
        writer.WriteEndObject();

        writer.WriteStartObject("input");
        writer.WriteString("path", source.Path);
        if (source.Selection is { } selection)
        {
            writer.WriteString("fragment", selection.Fragment);
        }

        writer.WriteString("format", source.Format.ToFormatName());
        if (isDocument)
        {
            // A page named by the fragment of the input is the one page rendered, whatever --all-pages says
            if (!settings.AllPages || source.Selection?.Page is not null)
            {
                writer.WriteNumber("page", outputs[0].Page);
            }

            writer.WriteNumber("pageCount", source.PageCount);
        }

        writer.WriteStartObject("natural");
        writer.WriteNumber("width", outputs[0].Info.Width);
        writer.WriteNumber("height", outputs[0].Info.Height);
        writer.WriteEndObject();
        writer.WriteEndObject();

        writer.WriteStartArray("operations");
        foreach (var operation in outputs.SelectMany(o => o.Operations))
        {
            writer.WriteStartObject();
            writer.WriteString("op", operation.Op);
            foreach (var (name, value) in operation.Fields)
            {
                WriteField(writer, name, value);
            }

            writer.WriteEndObject();
        }

        writer.WriteEndArray();

        writer.WriteStartArray("outputs");
        foreach (var output in outputs)
        {
            var result = output.Result;
            writer.WriteStartObject();
            writer.WriteString("path", result.Path);
            writer.WriteString("format", result.Format.ToFormatName());
            writer.WriteNumber("width", result.Width);
            writer.WriteNumber("height", result.Height);
            writer.WriteNumber("bytes", result.Bytes);
            if (isDocument)
            {
                writer.WriteNumber("page", output.Page);
            }

            writer.WriteEndObject();
        }

        writer.WriteEndArray();

        writer.WriteStartArray("diagnostics");
        foreach (var diagnostic in outputs.SelectMany(o => o.Diagnostics))
        {
            writer.WriteStartObject();
            writer.WriteString("source", diagnostic.Source);
            writer.WriteString("severity", diagnostic.Severity);
            writer.WriteString("code", diagnostic.Code);
            writer.WriteString("message", diagnostic.Message);
            if (diagnostic.Page is { } page)
            {
                writer.WriteNumber("page", page);
            }

            ResultWriter.WriteDiagnosticExtras(writer, diagnostic);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();

        writer.WriteStartArray("echo");
        foreach (var line in outputs.SelectMany(o => o.Echo))
        {
            writer.WriteStringValue(line);
        }

        writer.WriteEndArray();

        // Only a model declares anchors, so every other kind keeps its document exactly as it was
        if (source.Format.IsModel())
        {
            WriteAnchors(writer, outputs);
        }

        // The positions are written only when they were asked for, so a document without --positions is unchanged
        if (settings.Source.Positions != null)
        {
            WritePositions(writer, outputs);
        }
    }

    /// <summary>
    ///     Writes the <c>positions</c> array and <c>positionsTruncated</c>: the features the selectors matched, with their
    ///     boxes and attachment pixels in the written image.
    /// </summary>
    /// <param name="writer">The writer positioned inside the document's top-level object.</param>
    /// <param name="outputs">The pages that were written; a diagram or a chart has one.</param>
    /// <remarks>
    ///     Each position has <c>kind</c> and <c>id</c>, then the facts it has: <c>text</c>, <c>line</c>, <c>view</c> (always
    ///     for a chart), <c>name</c> (the view's name), <c>mark</c>, <c>from</c>, <c>to</c>, <c>index</c>, <c>values</c> (an
    ///     object of channel values, numbers not rounded), <c>data</c> (an object of the data fields of the source row, numbers
    ///     not rounded); then <c>box</c> (<c>x</c>, <c>y</c>, <c>width</c>, <c>height</c>)
    ///     and <c>pixel</c> (<c>[x, y]</c>) rounded to three decimals, or <see langword="null"/> when a pipeline step lost
    ///     them, and <c>inside</c>: whether the pixel lies within the written image (not whether the feature is visible).
    /// </remarks>
    private static void WritePositions(Utf8JsonWriter writer, IReadOnlyList<RenderedPage> outputs)
    {
        writer.WriteStartArray("positions");
        foreach (var output in outputs)
        {
            foreach (var position in output.Positions)
            {
                writer.WriteStartObject();
                writer.WriteString("kind", position.Kind);
                writer.WriteString("id", position.Id);
                WriteOptional(writer, "text", position.Text);
                if (position.Line is { } line)
                {
                    writer.WriteNumber("line", line);
                }

                WriteOptional(writer, "view", position.View);
                WriteOptional(writer, "name", position.ViewName);
                WriteOptional(writer, "mark", position.Mark);
                WriteOptional(writer, "from", position.From);
                WriteOptional(writer, "to", position.To);
                if (position.Index is { } index)
                {
                    writer.WriteNumber("index", index);
                }

                WriteValues(writer, "values", position.Values);
                WriteValues(writer, "data", position.Data);
                WriteGeometry(writer, position, output.Result.Width, output.Result.Height);
                writer.WriteEndObject();
            }
        }

        writer.WriteEndArray();
        writer.WriteBoolean("positionsTruncated", outputs.Any(o => o.PositionsTruncated));
    }

    /// <summary>
    ///     Writes the <c>box</c>, <c>pixel</c>, and <c>inside</c> of a position.
    /// </summary>
    /// <param name="writer">The writer positioned inside the position object.</param>
    /// <param name="position">The position.</param>
    /// <param name="width">The width of the written image.</param>
    /// <param name="height">The height of the written image.</param>
    private static void WriteGeometry(Utf8JsonWriter writer, ImagePosition position, int width, int height)
    {
        if (position.Box is { } box)
        {
            writer.WriteStartObject("box");
            writer.WriteNumber("x", Math.Round(box.X, 3));
            writer.WriteNumber("y", Math.Round(box.Y, 3));
            writer.WriteNumber("width", Math.Round(box.Width, 3));
            writer.WriteNumber("height", Math.Round(box.Height, 3));
            writer.WriteEndObject();
        }
        else
        {
            writer.WriteNull("box");
        }

        if (position.Pixel is { } pixel)
        {
            writer.WriteStartArray("pixel");
            writer.WriteNumberValue(Math.Round(pixel.X, 3));
            writer.WriteNumberValue(Math.Round(pixel.Y, 3));
            writer.WriteEndArray();
            writer.WriteBoolean("inside", pixel.X >= 0 && pixel.X < width && pixel.Y >= 0 && pixel.Y < height);
        }
        else
        {
            writer.WriteNull("pixel");
            writer.WriteBoolean("inside", false);
        }
    }

    /// <summary>
    ///     Writes a text member when it has a value.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="name">The member name.</param>
    /// <param name="value">The value, or <see langword="null"/> to write nothing.</param>
    private static void WriteOptional(Utf8JsonWriter writer, string name, string? value)
    {
        if (value is not null)
        {
            writer.WriteString(name, value);
        }
    }

    /// <summary>
    ///     Writes the <c>values</c> or <c>data</c> object of a position, when it has members.
    /// </summary>
    /// <param name="writer">The writer positioned inside the position object.</param>
    /// <param name="member">The member name.</param>
    /// <param name="values">The values, sorted by name; nothing is written when there are none.</param>
    private static void WriteValues(Utf8JsonWriter writer, string member, IReadOnlyList<KeyValuePair<string, PositionValue>> values)
    {
        if (values.Count == 0)
        {
            return;
        }

        writer.WriteStartObject(member);
        foreach (var (name, value) in values)
        {
            WriteValue(writer, name, value);
        }

        writer.WriteEndObject();
    }

    /// <summary>
    ///     Writes one channel value or data field of a position with its JSON type.
    /// </summary>
    /// <param name="writer">The writer positioned inside the <c>values</c> or <c>data</c> object.</param>
    /// <param name="name">The channel or field name.</param>
    /// <param name="value">The value.</param>
    private static void WriteValue(Utf8JsonWriter writer, string name, PositionValue value)
    {
        switch (value.Kind)
        {
            case PositionValueKind.Number:
                writer.WriteNumber(name, value.NumberValue);
                break;
            case PositionValueKind.String:
                writer.WriteString(name, value.StringValue);
                break;
            case PositionValueKind.Boolean:
                writer.WriteBoolean(name, value.BooleanValue);
                break;
            default:
                writer.WriteNull(name);
                break;
        }
    }

    /// <summary>
    ///     Writes the <c>anchors</c> array: the anchors a model declared, with their positions in the written image.
    /// </summary>
    /// <param name="writer">The writer positioned inside the document's top-level object.</param>
    /// <param name="outputs">The pages that were written; a model has one.</param>
    /// <remarks>
    ///     Each anchor has <c>name</c>, <c>point</c> (the world <c>[x, y, z]</c>), <c>pixel</c> (the continuous
    ///     <c>[x, y]</c> in the written image, origin top-left, rounded to three decimals, or <see langword="null"/>
    ///     when the point cannot be located) and <c>inside</c> (whether the pixel lies within the written image). The
    ///     anchors are in echo order, duplicates included; the array is empty when the model declares none.
    /// </remarks>
    private static void WriteAnchors(Utf8JsonWriter writer, IReadOnlyList<RenderedPage> outputs)
    {
        writer.WriteStartArray("anchors");
        foreach (var output in outputs)
        {
            foreach (var anchor in output.Anchors)
            {
                writer.WriteStartObject();
                writer.WriteString("name", anchor.Name);
                writer.WriteStartArray("point");
                writer.WriteNumberValue(anchor.X);
                writer.WriteNumberValue(anchor.Y);
                writer.WriteNumberValue(anchor.Z);
                writer.WriteEndArray();
                if (anchor.PixelX is { } x && anchor.PixelY is { } y)
                {
                    writer.WriteStartArray("pixel");
                    writer.WriteNumberValue(Math.Round(x, 3));
                    writer.WriteNumberValue(Math.Round(y, 3));
                    writer.WriteEndArray();
                    writer.WriteBoolean("inside", x >= 0 && x < output.Result.Width && y >= 0 && y < output.Result.Height);
                }
                else
                {
                    writer.WriteNull("pixel");
                    writer.WriteBoolean("inside", false);
                }

                writer.WriteEndObject();
            }
        }

        writer.WriteEndArray();
    }

    /// <summary>
    ///     Writes one parameter of an operation.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="name">The parameter name.</param>
    /// <param name="value">The value: a string, an integer, a number, a flag, or a list of strings.</param>
    internal static void WriteField(Utf8JsonWriter writer, string name, object value)
    {
        switch (value)
        {
            case string text:
                writer.WriteString(name, text);
                break;
            case int number:
                writer.WriteNumber(name, number);
                break;
            case double real:
                writer.WriteNumber(name, real);
                break;
            case long big:
                writer.WriteNumber(name, big);
                break;
            case bool flag:
                writer.WriteBoolean(name, flag);
                break;
            case IReadOnlyList<string> list:
                writer.WriteStartArray(name);
                foreach (var item in list)
                {
                    writer.WriteStringValue(item);
                }

                writer.WriteEndArray();
                break;
            default:
                throw new InvalidOperationException($"The operation parameter '{name}' has an unsupported type {value.GetType().Name}.");
        }
    }
}
