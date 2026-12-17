using System.Globalization;
using System.Text.Json;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Viewer;
using DemaConsulting.CanvasNet.Viewer.Imaging;

namespace DemaConsulting.CanvasNet.Tool.Commands;

/// <summary>
///     The <c>flatten</c> command: writes a copy of an SVG drawing in which every picture that only CanvasNet can draw is
///     spliced in as vector graphics (a diagram, a chart, or an equation) or is a PNG picture (every other kind), so that any SVG
///     reader shows it.
/// </summary>
/// <remarks>
///     The command is a thin front end of <see cref="SvgFlattener"/>: it reads the options, probes the input, and formats
///     what the operation returns as one text line (and the notes on standard error) or as the JSON document. When there
///     is nothing to flatten nothing is written and the exit code is still 0, so a caller can tell the two cases apart by
///     the text or by <c>flattened</c> in the JSON document.
/// </remarks>
internal sealed class FlattenCommand : ICommand
{
    /// <summary>
    ///     The option that makes the copy self-contained (<see cref="FlattenRequest.SelfContained"/>); the Pandoc filter
    ///     passes the same text for every SVG picture.
    /// </summary>
    internal const string SelfContainedOption = "--self-contained";

    /// <summary>
    ///     The options of the command, in the order they are listed in the help.
    /// </summary>
    /// <remarks>
    ///     <c>--strict</c>, <c>--file-access</c>, <c>--allow-root</c>, and <c>--no-clobber</c> are the declarations of
    ///     <see cref="RenderCommand.OptionTable"/>, so the grammar and the help text cannot drift.
    /// </remarks>
    internal static readonly IReadOnlyList<OptionSpec> OptionTable =
    [
        new("--output", ["-o"], true, "The SVG file the flattened copy is written to", "file"),
        new("--scale", [], true, "Multiply the size of each replaced picture, for example 2 for sharper pictures in print", "factor"),
        new(SelfContainedOption, [], false, "Also embed the local rasters and SVG files the drawing links as data: URIs, so the copy needs no other file"),
        .. RenderCommand.SpecsFor("--strict", RenderCommand.FileAccessOption, RenderCommand.AllowRootOption, "--no-clobber")
    ];

    /// <inheritdoc />
    public string Name => "flatten";

    /// <inheritdoc />
    public IReadOnlyList<string> Aliases => [];

    /// <inheritdoc />
    public string Summary => "Replace the pictures of an SVG drawing that only CanvasNet can draw with vector graphics (or PNG pictures), so any SVG reader shows them";

    /// <inheritdoc />
    public IReadOnlyList<OptionSpec> Options => OptionTable;

    /// <inheritdoc />
    public string Usage =>
        "canvasnet flatten <input.svg> -o <output.svg> [--scale <factor>] [--self-contained] [--strict] [--file-access <mode>] [--allow-root <folder>] [--no-clobber]" + Environment.NewLine
        + Environment.NewLine
        + "Writes a copy of an SVG drawing in which every <image> link to a file only CanvasNet draws (a Mermaid or PlantUML" + Environment.NewLine
        + "diagram, a MathML equation, an OpenSCAD model, a Vega-Lite chart, a PDF, PowerPoint, or Visio page, with or without a fragment, and a" + Environment.NewLine
        + "nested SVG file that links one) is replaced by the picture: a diagram, a chart, or an equation (and with --self-contained every linked SVG" + Environment.NewLine
        + "file) is spliced in as vector graphics, text staying text, so the copy is one SVG; every other kind is a PNG picture of its" + Environment.NewLine
        + "placement size, as a data: URI. Nothing else in the file changes; relative links that are left are rewritten when the copy" + Environment.NewLine
        + "is in another folder. When the drawing links no such picture, nothing is written and the exit code is 0. With --self-contained" + Environment.NewLine
        + "the copy also embeds the local PNG, JPEG, GIF, WebP, BMP, TIFF, and JPEG 2000 files the drawing links, so it needs no other" + Environment.NewLine
        + "file; then nothing is written only when the drawing links no local file. See 'canvasnet help svg' for the rules." + Environment.NewLine
        + Environment.NewLine
        + "Examples:" + Environment.NewLine
        + "  canvasnet flatten dashboard.svg -o dashboard-flat.svg" + Environment.NewLine
        + "  canvasnet flatten dashboard.svg -o print/dashboard.svg --scale 2" + Environment.NewLine
        + "  canvasnet flatten board.svg -o board-standalone.svg --self-contained" + Environment.NewLine
        + "  canvasnet flatten dashboard.svg -o dashboard-flat.svg --strict --json";

    /// <inheritdoc />
    public void Run(Context context, IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(args);

        // The work is shared with the pandoc-filter command; everything below only formats what it returns
        var (info, result, scale, output, selfContained) = Execute(args);

        if (context.Json)
        {
            context.WriteJson(ResultWriter.Success(Name, writer => WriteJsonFields(writer, result, scale, output, selfContained)));
            return;
        }

        context.WriteLine(RenderText(result, output, selfContained));
        context.WriteDiagnostics(result.Diagnostics.Select(d => ((string?)info.Path, d)), result.Echo);
    }

    /// <summary>
    ///     Parses the arguments of <c>flatten</c>, probes the input, and flattens: the whole work of the command without any
    ///     output.
    /// </summary>
    /// <param name="args">The command arguments: everything after the command name except the global options.</param>
    /// <returns>
    ///     The facts about the input, what the operation returned, the scale, the output path as given, and whether the
    ///     copy is self-contained (<c>--self-contained</c>).
    /// </returns>
    /// <exception cref="ToolException">
    ///     Thrown with code <c>usage-error</c> for a malformed command line, a missing output, or a scale out of range.
    /// </exception>
    /// <exception cref="ViewerException">Thrown with the library's code when the drawing cannot be read, drawn, or written.</exception>
    /// <remarks>
    ///     <see cref="Run"/> formats what this returns; the <c>pandoc-filter</c> command calls it directly with the argument
    ///     list the Pandoc filter used to pass to <c>canvasnet flatten ... --json</c>. Stateless and safe to call from
    ///     several threads at once: every input is a parameter.
    /// </remarks>
    internal static (SourceInfo Info, FlattenResult Result, double Scale, string Output, bool SelfContained) Execute(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);

        // Read the options; the operation checks the input, the scale, and the output before anything is drawn
        var reader = ArgumentReader.Parse("flatten", args, OptionTable);
        reader.RequirePositionals(1, 1, "one SVG file");
        var output = reader.Get("--output")
                     ?? throw new ToolException(
                         ErrorCodes.UsageError,
                         "No output file was given.",
                         "Add -o <file>, for example: canvasnet flatten dashboard.svg -o dashboard-flat.svg");
        var scale = reader.GetDouble("--scale", 0.001, Surface.MaxDimension) ?? 1;
        var selfContained = reader.Has(SelfContainedOption);
        var fileAccess = RenderCommand.ReadFileAccess(reader, [reader.Positionals[0]]);
        var info = SourceLoader.Probe(reader.Positionals[0], fileAccess);
        var result = SvgFlattener.Execute(
            info,
            new FlattenRequest(output)
            {
                Scale = scale,
                SelfContained = selfContained,
                Strict = reader.Has("--strict"),
                NoClobber = reader.Has("--no-clobber"),
                FileAccess = fileAccess
            });
        return (info, result, scale, output, selfContained);
    }

    /// <summary>
    ///     Renders the one-line text result.
    /// </summary>
    /// <param name="result">What the operation returned.</param>
    /// <param name="output">The output path as given.</param>
    /// <param name="selfContained">Whether the copy is self-contained (<c>--self-contained</c>).</param>
    /// <returns>
    ///     For example <c>wrote flat.svg (61234 bytes): 2 pictures replaced (flow.mmd 640x360 mermaid vector, part.scad 400x400 scad raster)</c>
    ///     (followed by <c>, 3 bindings resolved</c> when position bindings were baked),
    ///     or <c>nothing to flatten: a.svg links no picture that only CanvasNet draws; flat.svg was not written</c>. A
    ///     self-contained copy lists the parts that are not empty, for example
    ///     <c>wrote flat.svg (9120 bytes): 1 picture replaced (panel.svg 80x80 svg vector), 1 file embedded (logo.png png)</c>,
    ///     and has nothing to flatten only as <c>nothing to flatten: a.svg links no local file; flat.svg was not written</c>.
    /// </returns>
    internal static string RenderText(FlattenResult result, string output, bool selfContained = false)
    {
        if (!result.Flattened)
        {
            return selfContained
                ? $"nothing to flatten: {result.Info.Path} links no local file; {output} was not written"
                : $"nothing to flatten: {result.Info.Path} links no picture that only CanvasNet draws; {output} was not written";
        }

        var count = result.Replaced.Count == 1 ? "1 picture" : $"{result.Replaced.Count} pictures";
        var list = string.Join(", ", result.Replaced.Select(r => $"{r.Href} {r.Width}x{r.Height} {r.Format} {r.Mode}"));
        var replaced = $"{count} replaced ({list})";
        var bindings = result.ResolvedBindings switch
        {
            0 => string.Empty,
            1 => "1 binding resolved",
            _ => $"{result.ResolvedBindings} bindings resolved"
        };
        if (!selfContained)
        {
            // Without --self-contained only the replaced pictures are listed
            return string.Create(
                CultureInfo.InvariantCulture,
                $"wrote {output} ({result.Bytes} bytes): {replaced}{(bindings.Length > 0 ? ", " + bindings : string.Empty)}");
        }

        // A self-contained copy may replace nothing or embed nothing, so only the parts that are not empty are listed
        var files = result.Inlined.Count == 1 ? "1 file" : $"{result.Inlined.Count} files";
        var embedded = $"{files} embedded ({string.Join(", ", result.Inlined.Select(i => $"{i.Href} {i.Format}"))})";
        var parts = new[] { result.Replaced.Count > 0 ? replaced : string.Empty, result.Inlined.Count > 0 ? embedded : string.Empty, bindings }
            .Where(part => part.Length > 0)
            .DefaultIfEmpty("nothing embedded");
        return string.Create(CultureInfo.InvariantCulture, $"wrote {output} ({result.Bytes} bytes): {string.Join(", ", parts)}");
    }

    /// <summary>
    ///     Writes the command's fields of the JSON document.
    /// </summary>
    /// <param name="writer">The writer positioned inside the document's top-level object.</param>
    /// <param name="result">What the operation returned.</param>
    /// <param name="scale">The scale.</param>
    /// <param name="output">The output path as given.</param>
    /// <param name="selfContained">Whether the copy is self-contained (<c>--self-contained</c>).</param>
    /// <remarks>
    ///     The keys are always written, in this order; <c>outputs</c>, <c>replaced</c>, and <c>rebased</c> are empty when
    ///     nothing was flattened. Each <c>replaced</c> entry ends with <c>mode</c> (<c>vector</c>, <c>raster</c>, or
    ///     <c>mixed</c>): whether the picture was spliced in as SVG or embedded as a PNG picture. The array <c>inlined</c>
    ///     follows <c>rebased</c> only with <c>--self-contained</c>, and the
    ///     object <c>bindings</c> (<c>resolved</c>, <c>unresolved</c>) follows them only when the drawing has position
    ///     bindings, so the result of a flatten of a drawing without them has no other key.
    /// </remarks>
    private static void WriteJsonFields(Utf8JsonWriter writer, FlattenResult result, double scale, string output, bool selfContained)
    {
        writer.WriteStartObject("tool");
        writer.WriteString("name", "canvasnet");
        writer.WriteString("version", Program.Version);
        writer.WriteEndObject();

        writer.WriteStartObject("input");
        writer.WriteString("path", result.Info.Path);
        writer.WriteString("format", result.Info.Format.ToFormatName());
        writer.WriteStartObject("natural");
        writer.WriteNumber("width", result.Info.Width);
        writer.WriteNumber("height", result.Info.Height);
        writer.WriteEndObject();
        writer.WriteEndObject();

        writer.WriteNumber("scale", scale);
        writer.WriteBoolean("flattened", result.Flattened);

        writer.WriteStartArray("replaced");
        foreach (var image in result.Replaced)
        {
            writer.WriteStartObject();
            writer.WriteString("href", image.Href);
            writer.WriteString("format", image.Format);
            writer.WriteNumber("width", image.Width);
            writer.WriteNumber("height", image.Height);
            writer.WriteNumber("elements", image.Elements);
            writer.WriteNumber("bytes", image.Bytes);
            writer.WriteString("mode", image.Mode);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();

        writer.WriteStartArray("rebased");
        foreach (var link in result.Rebased)
        {
            writer.WriteStartObject();
            writer.WriteString("href", link.Href);
            writer.WriteString("newHref", link.NewHref);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();

        if (selfContained)
        {
            writer.WriteStartArray("inlined");
            foreach (var file in result.Inlined)
            {
                writer.WriteStartObject();
                writer.WriteString("href", file.Href);
                writer.WriteString("format", file.Format);
                writer.WriteString("mediaType", file.MediaType);
                writer.WriteNumber("elements", file.Elements);
                writer.WriteNumber("bytes", file.Bytes);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }

        if (result.ResolvedBindings + result.UnresolvedBindings > 0)
        {
            writer.WriteStartObject("bindings");
            writer.WriteNumber("resolved", result.ResolvedBindings);
            writer.WriteNumber("unresolved", result.UnresolvedBindings);
            writer.WriteEndObject();
        }

        writer.WriteStartArray("outputs");
        if (result.Flattened)
        {
            writer.WriteStartObject();
            writer.WriteString("path", output);
            writer.WriteString("format", "svg");
            writer.WriteNumber("bytes", result.Bytes);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();

        writer.WriteStartArray("diagnostics");
        foreach (var diagnostic in result.Diagnostics)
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
        foreach (var line in result.Echo)
        {
            writer.WriteStringValue(line);
        }

        writer.WriteEndArray();
    }
}
