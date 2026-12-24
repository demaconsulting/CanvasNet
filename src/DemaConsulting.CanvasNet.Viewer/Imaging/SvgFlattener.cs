using System.Text;
using System.Text.RegularExpressions;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Files;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.Svg;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.ModelRenderer;
using DemaConsulting.CanvasNet.Svg.Serialization;
using DemaConsulting.FileScope;

namespace DemaConsulting.CanvasNet.Viewer.Imaging;

/// <summary>
///     What to flatten: where to write the copy, and how the replaced pictures are drawn.
/// </summary>
/// <remarks>
///     The output path is the only required member; every other member is an optional init property whose default is
///     what the <c>canvasnet flatten</c> command uses when the option is not given.
/// </remarks>
/// <example>
///     Flatten a drawing that embeds a Mermaid diagram, with pictures twice the placement size for print:
///     <code language="csharp">
///     using DemaConsulting.CanvasNet.Viewer.Imaging;
///
///     var info = SourceLoader.Probe("dashboard.svg");
///     var result = SvgFlattener.Execute(info, new FlattenRequest("dashboard-flat.svg") { Scale = 2 });
///     Console.WriteLine(result.Flattened
///         ? $"{result.Replaced.Count} pictures replaced in {result.Output}"
///         : "nothing to flatten; no file was written");
///     </code>
/// </example>
/// <param name="Output">
///     The path of the flattened copy. It may not be the input; a missing folder is created. Nothing is written when
///     there is nothing to flatten.
/// </param>
public sealed record FlattenRequest(string Output)
{
    /// <summary>
    ///     The default of <see cref="MaxOutputBytes"/>: 64 MiB.
    /// </summary>
    public const long DefaultMaxOutputBytes = 64L * 1024 * 1024;

    /// <summary>
    ///     Gets the factor every replaced picture is drawn at, relative to its placement size in the drawing at its
    ///     natural size; from 0.001 to 8192, <c>1</c> by default. Use 2 for sharper pictures in print. A value out of range
    ///     is refused with the code <c>usage-error</c>.
    /// </summary>
    public double Scale { get; init; } = 1;

    /// <summary>
    ///     Gets a value indicating whether a link that cannot be drawn, or a feature a linked file uses that the library
    ///     cannot draw, is an error (<c>unsupported-feature</c>, or <c>file-access-denied</c> for a link the file-access
    ///     policy denied) instead of a warning; <see langword="false"/> by default.
    /// </summary>
    public bool Strict { get; init; }

    /// <summary>
    ///     Gets the policy that decides which files the links of the drawing (and the files they read in turn) may read;
    ///     <see cref="FileAccessPolicy.AllowAll"/> by default, like <c>canvasnet render</c>. A denied link is not flattened
    ///     and is reported as <c>image-access-denied</c>. Must not be null.
    /// </summary>
    /// <exception cref="ArgumentNullException">Thrown on initialization when the value is null.</exception>
    public FileAccessPolicy FileAccess
    {
        get => _fileAccess;
        init => _fileAccess = value ?? throw new ArgumentNullException(nameof(FileAccess));
    }

    /// <summary>The value of <see cref="FileAccess"/>.</summary>
    private readonly FileAccessPolicy _fileAccess = FileAccessPolicy.AllowAll;

    /// <summary>
    ///     Gets a value indicating whether an existing output is refused with the code <c>output-exists</c> instead of
    ///     being replaced; <see langword="false"/> by default.
    /// </summary>
    public bool NoClobber { get; init; }

    /// <summary>
    ///     Gets the largest size in bytes the flattened copy may have; more than zero, <see cref="DefaultMaxOutputBytes"/>
    ///     by default. A copy that would be larger is refused with the code <c>size-limit</c> and nothing is written. A copy
    ///     must also be readable by the library, so it is refused too when it has more characters that are not embedded image
    ///     data than the SVG reader accepts (5,000,000) or more characters of embedded image data than its image budget
    ///     (64 MiB of characters, the default of this limit), so a written copy can always be read back.
    /// </summary>
    public long MaxOutputBytes { get; init; } = DefaultMaxOutputBytes;

    /// <summary>
    ///     Gets a value indicating whether the copy also embeds the local files the drawing links, so that it needs no
    ///     other file (for example when it is itself embedded as a <c>data:</c> URI, where a relative link finds nothing);
    ///     <see langword="false"/> by default, which flattens only the pictures only CanvasNet draws.
    /// </summary>
    /// <remarks>
    ///     A linked PNG, JPEG, GIF, or WebP file becomes a <c>data:</c> URI of its own bytes, unchanged (a PNG, JPEG, or GIF
    ///     file is first decoded as <c>canvasnet render</c> decodes it; a WebP file only has its signature checked); a BMP,
    ///     TIFF, or JPEG 2000 file a <c>data:image/png</c> URI of its first picture at its own size; an SVG file a
    ///     <c>data:image/svg+xml;base64</c> URI of a copy that embeds its own links the same way, at any depth. A file of
    ///     another kind, a file that cannot be read, and a file over a limit stay as written with the notes of
    ///     <c>canvasnet render</c>; a file that is found but broken is an error naming both files. The query and fragment
    ///     of an embedded link are not kept. <c>data:</c> URIs,
    ///     same-document <c>#</c> links, and network links are never changed. A drawing without any local link has nothing
    ///     to flatten and nothing is written.
    /// </remarks>
    public bool SelfContained { get; init; }
}

/// <summary>
///     One link of the drawing that was replaced by a picture: spliced into the copy as SVG, or embedded as a PNG picture.
/// </summary>
/// <param name="Href">The link as written in the drawing (the attribute value, with entities decoded and trimmed).</param>
/// <param name="Format">The format of the linked file, for example <c>mermaid</c>, <c>scad</c>, <c>pdf</c>, or <c>svg</c> for a nested SVG file that links such a file.</param>
/// <param name="Width">The width in pixels of the picture: of the PNG picture, or the size the SVG picture was written at.</param>
/// <param name="Height">The height in pixels of the picture: of the PNG picture, or the size the SVG picture was written at.</param>
/// <param name="Elements">How many <c>image</c> elements link it and were rewritten (a link used twice is drawn once, at the larger placement).</param>
/// <param name="Bytes">The size in bytes of the picture before it was put in the copy: the PNG picture before base64 encoding, or the SVG text of the picture.</param>
/// <remarks>
///     A picture of a kind that can be written as SVG (<see cref="SvgFlattener.VectorMode"/>) is spliced into the copy
///     as vector graphics in place of its <c>image</c> element, once for each element that links it; every other kind is a
///     PNG picture (<see cref="SvgFlattener.RasterMode"/>), as are the elements whose placement cannot be read as numbers.
/// </remarks>
public sealed record FlattenedImage(string Href, string Format, int Width, int Height, int Elements, long Bytes)
{
    /// <summary>
    ///     Gets how the picture is in the copy: <see cref="SvgFlattener.VectorMode"/> when every element that links it was
    ///     replaced by the SVG of the picture, <see cref="SvgFlattener.RasterMode"/> when every one holds a PNG picture,
    ///     and <see cref="SvgFlattener.MixedMode"/> for both; <see cref="SvgFlattener.RasterMode"/> by default.
    /// </summary>
    public string Mode { get; init; } = SvgFlattener.RasterMode;
}

/// <summary>
///     One relative link of the drawing that was rewritten so it still finds its file from the folder of the copy.
/// </summary>
/// <param name="Href">The link as written in the drawing.</param>
/// <param name="NewHref">The link as written in the copy: a relative path from the folder of the copy, or a <c>file:</c> URI when no relative path exists (another drive).</param>
public sealed record RebasedLink(string Href, string NewHref);

/// <summary>
///     One local link of the drawing whose file was embedded in the copy as a <c>data:</c> URI, with
///     <see cref="FlattenRequest.SelfContained"/>.
/// </summary>
/// <param name="Href">The link as written in the drawing.</param>
/// <param name="Format">The format of the linked file: <c>png</c>, <c>jpeg</c>, <c>gif</c>, <c>webp</c>, <c>bmp</c>, <c>tiff</c>, <c>jpeg2000</c>, or <c>svg</c>.</param>
/// <param name="MediaType">The media type of the <c>data:</c> URI: <c>image/png</c>, <c>image/jpeg</c>, <c>image/gif</c>, <c>image/webp</c>, or <c>image/svg+xml</c> (a BMP, TIFF, or JPEG 2000 file is embedded as PNG).</param>
/// <param name="Elements">How many <c>image</c> elements link it and were rewritten.</param>
/// <param name="Bytes">The size in bytes of what was embedded, before base64 encoding: the file itself, its PNG picture, or its self-contained copy.</param>
public sealed record InlinedImage(string Href, string Format, string MediaType, int Elements, long Bytes);

/// <summary>
///     What a flatten produced.
/// </summary>
/// <remarks>
///     The result holds no pixels and has nothing to dispose. When <see cref="Flattened"/> is <see langword="false"/>
///     nothing was written: the drawing links no picture that only CanvasNet draws (or none that it shows), so any SVG
///     reader can show it as it is; with <see cref="FlattenRequest.SelfContained"/>, the drawing links no local file at all.
/// </remarks>
/// <param name="Info">The facts about the input.</param>
/// <param name="Output">The path of the copy as it was given, or <see langword="null"/> when nothing was replaced and nothing was written.</param>
/// <param name="Bytes">The size in bytes of the copy; <c>0</c> when nothing was written.</param>
/// <param name="Replaced">The links that were replaced by pictures, in the order they first appear in the drawing.</param>
/// <param name="Rebased">The relative links that were rewritten for the folder of the copy, in the order they first appear; empty when the copy is in the folder of the input.</param>
/// <param name="Diagnostics">The notes: those of the linked files and of links that were not drawn, as <c>canvasnet render</c> reports them, and <see cref="SvgFlattener.ImageNotDrawnCode"/> for a link the drawing never shows.</param>
/// <param name="Echo">The text the linked models printed while they were evaluated.</param>
public sealed record FlattenResult(
    SourceInfo Info,
    string? Output,
    long Bytes,
    IReadOnlyList<FlattenedImage> Replaced,
    IReadOnlyList<RebasedLink> Rebased,
    IReadOnlyList<ImageDiagnostic> Diagnostics,
    IReadOnlyList<string> Echo)
{
    /// <summary>
    ///     Gets the number of position bindings (<c>cn:x2y2="#image selector"</c>, ...) of the drawing whose numbers were
    ///     baked into the copy and whose <c>cn:</c> attribute was removed; <c>0</c> by default.
    /// </summary>
    public int ResolvedBindings { get; init; }

    /// <summary>
    ///     Gets the number of position bindings of the drawing that were not resolved: they keep their numbers and their
    ///     attribute, and each is a warning in <see cref="Diagnostics"/>; <c>0</c> by default.
    /// </summary>
    public int UnresolvedBindings { get; init; }

    /// <summary>
    ///     Gets the local links whose files were embedded as <c>data:</c> URIs, in the order they first appear in the
    ///     drawing; always empty unless <see cref="FlattenRequest.SelfContained"/> was set. The files the embedded SVG
    ///     files link are inside their copies and are not listed.
    /// </summary>
    public IReadOnlyList<InlinedImage> Inlined { get; init; } = [];

    /// <summary>
    ///     Gets a value indicating whether the copy was written: at least one link was replaced or one binding was baked,
    ///     or, with <see cref="FlattenRequest.SelfContained"/>, the drawing links at least one local file.
    /// </summary>
    public bool Flattened => Output is not null;
}

/// <summary>
///     The flatten operation: writes a copy of an SVG drawing in which every picture that only CanvasNet can draw is
///     replaced by a PNG picture, so that any SVG reader shows the drawing as CanvasNet does - the library form of
///     <c>canvasnet flatten</c>.
/// </summary>
/// <remarks>
///     <para>
///         <b>What is replaced.</b> An <c>image</c> element whose link (<c>href</c>, or <c>xlink:href</c> when there is no
///         <c>href</c>, as the SVG library reads it) names a Mermaid or PlantUML diagram, a MathML equation, an OpenSCAD model, a Vega-Lite chart, a PDF
///         document, a PowerPoint presentation, or a Visio drawing, with or without a fragment (<c>#page=2</c>,
///         <c>#def.width=20</c>), and a nested SVG file that links such a file at any depth. Raster pictures, SVG files
///         that link only rasters and SVG files, <c>data:</c> URIs, same-document <c>#</c> links, and network links are
///         left alone (unless the copy is self-contained, see below). The drawing is read into the typed SVG model, edited as a
///         model (the link of an <c>image</c> element becomes <c>data:image/png;base64,...</c>, or the element becomes the
///         vector graphics of its picture), and written back by the SVG writer: the one in-memory SVG representation of the
///         library reads, composes, renders, and writes the drawing, and no XML tree is edited. What the model represents
///         is kept (shapes, text, styles with the cascade resolved into presentation attributes, gradients, patterns,
///         clip paths, masks, filters, markers, <c>use</c>, <c>title</c>, <c>desc</c>, position bindings that were not
///         baked), as standard SVG; what it does not represent is dropped, and each dropped element is a warning of the
///         copy (<c>svg-unsupported-element</c>, <c>svg-unknown-element</c>, or <c>svg-foreign-namespace</c> for an
///         editor's private elements such as <c>sodipodi:namedview</c>, a <c>metadata</c>, a script, or a
///         <c>foreignObject</c>) and an error with <see cref="FlattenRequest.Strict"/>. Comments, the formatting, the
///         style sheet (its resolved values are on the elements), the attributes of other namespaces, and the properties
///         the model does not carry are not kept either. When the copy is written to
///         another folder, the relative links that remain are rewritten to find their files from there
///         (<see cref="FlattenResult.Rebased"/>); links of other elements (an external <c>use</c>, a CSS <c>url()</c>) are
///         not.
///     </para>
///     <para>
///         <b>How it is drawn.</b> The drawing is drawn once by the SVG library with the resolver of
///         <c>canvasnet render</c> (links relative to the folder of the drawing, under <see cref="FlattenRequest.FileAccess"/>; the image count, depth, cycle, fragment, and
///         pixel budget limits apply), and each picture to replace is drawn at the size of its placement through every
///         transform and the <c>viewBox</c>, times <see cref="FlattenRequest.Scale"/>; the SVG reader then fits it per
///         <c>preserveAspectRatio</c> as before. A link the drawing never shows (hidden, an unused definition, outside
///         the canvas) is left as a link and reported as <see cref="ImageNotDrawnCode"/>.
///     </para>
///     <para>
///         <b>Position bindings.</b> A binding of the drawing (<c>cn:x2y2="#flow node:send"</c>, see
///         <see cref="SvgPositionBinding"/>) is baked into the copy with the numbers of the PNG picture that replaces its
///         link (the positions recorded when that picture was drawn, placed by the binding's own <c>image</c> element; no
///         linked file is drawn twice), its attribute is removed, and the namespace declaration too when nothing uses it.
///         A binding that is not resolved keeps its attribute and numbers and is a warning; with
///         <see cref="FlattenRequest.Strict"/> it is the error <c>svg-binding-failed</c> and nothing is written.
///     </para>
///     <para>
///         <b>Self-contained copies.</b> With <see cref="FlattenRequest.SelfContained"/> every other local link of the
///         drawing (a relative path, an absolute path, or a <c>file:</c> URI without a host) is embedded too, so the copy
///         needs no other file: a PNG, JPEG, or GIF file as a <c>data:</c> URI of its original bytes (not resampled; its
///         signature is checked and it is decoded as <c>canvasnet render</c> decodes it, so a file broken after its
///         signature fails with the code render gives it, naming both files), a WebP file as a <c>data:</c> URI of its own
///         bytes (its signature alone is checked: CanvasNet has no WebP decoder), a BMP, TIFF, or JPEG 2000 file as a
///         <c>data:image/png</c> URI of its
///         first picture at its own size (SVG readers seldom draw those formats), and an SVG file as a
///         <c>data:image/svg+xml;base64</c> URI of a copy in which its own links are embedded the same way
///         (<see cref="FlattenResult.Inlined"/>). A picture that is replaced stays a PNG picture. CanvasNet cannot draw a
///         WebP file, but the readers the copy is made for (browsers, WeasyPrint) can, so it is embedded rather than left
///         as a link that finds nothing. The query and fragment of an embedded link are not kept (<c>sprite.svg#icon</c>
///         embeds the whole file). A file that cannot be embedded (missing, denied, over a
///         limit) is left as written with the note <c>canvasnet render</c> gives it; with
///         <see cref="FlattenRequest.Strict"/> it is an error. The embedded files are read through the file-access policy;
///         at most 64 different files are embedded, at most 4 levels deep, a cycle is stopped, the pictures it decodes
///         (to check them or to turn them into PNG) share a budget of 64,000,000 pixels (a picture over it keeps its link
///         with the note <c>svg-image-too-large</c>), and a linked file that is found but broken is an error naming both
///         files. A drawing with no local link at all has nothing to flatten.
///     </para>
///     <para>
///         <b>Limits.</b> At most 64 pictures are drawn (nested ones count); the copy is at most
///         <see cref="FlattenRequest.MaxOutputBytes"/>; the drawing is read as UTF-8 text of at most 5,000,000
///         characters (a file that declares another encoding is accepted only when it is plain ASCII).
///     </para>
///     <para>
///         The input is probed by the caller (<see cref="SourceLoader.Probe(string)"/>). Probe with the file-access policy the operation uses (<see cref="SourceLoader.Probe(string, DemaConsulting.CanvasNet.Files.FileAccessPolicy)"/>); facts probed under another policy are refused with <c>usage-error</c>, because the probe may already have read referenced files. The operation reads files, writes
///         at most one file (staged next to the output and moved into place when complete), holds no state, and is safe to
///         call from several threads for different outputs.
///     </para>
/// </remarks>
public static partial class SvgFlattener
{
    /// <summary>
    ///     The code of the warning for a link to a file only CanvasNet draws that the drawing never shows (hidden, an
    ///     unused definition, outside the canvas, or over a limit of the SVG library), so it was left as a link.
    /// </summary>
    public const string ImageNotDrawnCode = "svg-flatten-image-not-drawn";

    /// <summary>
    ///     The most characters a drawing may have: the limit of the SVG library.
    /// </summary>
    internal const int MaxInputCharacters = 5_000_000;

    /// <summary>
    ///     The largest file that is read: four bytes for each of <see cref="MaxInputCharacters"/>, the most UTF-8 needs, and one for
    ///     each character of embedded image data the reader accepts besides (<see cref="SvgLimits.MaxImageDataCharacters"/>).
    /// </summary>
    private const long MaxInputBytes = (4L * MaxInputCharacters) + SvgLimits.MaxImageDataCharacters;

    /// <summary>
    ///     The most pixels of the canvas the drawing is drawn on to find the placements (2048 by 2048); a larger drawing
    ///     is drawn smaller and the placement sizes are enlarged by the same factor.
    /// </summary>
    internal const long DetectionMaxPixels = 2048L * 2048;

    /// <summary>
    ///     The UTF-8 encoding that refuses invalid bytes instead of replacing them, so that the text written back is the
    ///     text that was read.
    /// </summary>
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    /// <summary>
    ///     The byte order mark of UTF-8.
    /// </summary>
    private static readonly byte[] Utf8Bom = [0xEF, 0xBB, 0xBF];

    /// <summary>
    ///     The pattern of the encoding an XML declaration names.
    /// </summary>
    private static readonly Regex DeclaredEncoding = new(
        "^<\\?xml\\s[^>]*?\\bencoding\\s*=\\s*([\"'])(?<name>[^\"']*)\\1",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    /// <summary>
    ///     A drawing that was read: its typed model, and whether its file started with a byte order mark.
    /// </summary>
    /// <param name="HasBom">Whether the file starts with a UTF-8 byte order mark, which the copy gets too.</param>
    /// <param name="Model">The typed SVG model of the drawing, with the findings of the read.</param>
    private sealed record Drawing(bool HasBom, SvgDocument Model);

    /// <summary>
    ///     Writes a copy of an SVG drawing whose pictures that only CanvasNet can draw are PNG pictures.
    /// </summary>
    /// <param name="info">The facts about the drawing, from <see cref="SourceLoader.Probe(string)"/>.</param>
    /// <param name="request">Where to write the copy, and how.</param>
    /// <returns>
    ///     What was replaced, embedded, rebased, and reported. When there is nothing to flatten,
    ///     <see cref="FlattenResult.Flattened"/> is <see langword="false"/> and no file was written (an existing output is
    ///     left as it is).
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument or <see cref="FlattenRequest.Output"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <see cref="FlattenRequest.MaxOutputBytes"/> is not more than zero.</exception>
    /// <exception cref="ViewerException">
    ///     Thrown with code <c>usage-error</c> when the scale is out of range; <c>unsupported-format</c> when the input is
    ///     not an SVG file; <c>same-input-output</c>, <c>output-exists</c>, or <c>output-write-failed</c> when the copy
    ///     cannot be written; <c>corrupt-input</c> when the drawing is not well-formed UTF-8 XML, declares a DTD, or is
    ///     too large; <c>unsupported-feature</c> when it declares an encoding other than UTF-8 and is not plain ASCII, or,
    ///     with <see cref="FlattenRequest.Strict"/>, when a link cannot be drawn (or, self-contained, embedded);
    ///     <c>file-access-denied</c> with <see cref="FlattenRequest.Strict"/> for a link the policy denied;
    ///     <c>size-limit</c> when the copy would exceed <see cref="FlattenRequest.MaxOutputBytes"/>; and with the codes of
    ///     <c>canvasnet render</c> (<c>scad-error</c>, <c>vega-lite-error</c>, <c>mermaid-error</c>, <c>plantuml-error</c>,
    ///     <c>mathml-error</c>, <c>corrupt-input</c>, ...) naming both files when a linked file is found but broken.
    /// </exception>
    public static FlattenResult Execute(SourceInfo info, FlattenRequest request)
    {
        // Refuse a request that cannot be carried out before anything is read
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Output);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.MaxOutputBytes);
        if (SourceLoader.FindOptionProblem(new SourceOptions { Scale = request.Scale }) is { } problem)
        {
            throw new ViewerException(ErrorCodes.UsageError, problem.Message, problem.Hint);
        }

        if (info.Format != SourceKind.Svg)
        {
            throw new ViewerException(
                ErrorCodes.UnsupportedFormat,
                $"flatten reads SVG drawings; '{info.Path}' is {info.Format.ToFormatName()}.",
                "Give an .svg file; draw other files with 'canvasnet render'.");
        }

        // The drawing must have been probed under the policy its links are read with
        SourceLoader.RequireProbePolicy(info, request.FileAccess);
        ImageWriter.CheckTarget(request.Output, info.Path, request.NoClobber);
        var run = Run(info, request, null);
        if (!run.Written)
        {
            return run.Result;
        }

        var content = Encode(run.Document, run.HasBom, request.MaxOutputBytes);
        Publish(content, request.Output, request.NoClobber);
        return run.Result with { Output = request.Output, Bytes = content.LongLength };
    }

    /// <summary>
    ///     What a run of the flatten produced: the result, and the model of the copy that was not written yet.
    /// </summary>
    /// <param name="Result">The result, without the output path and size when the copy is not written yet.</param>
    /// <param name="Document">The model of the copy (the sanitized drawing itself when nothing was replaced).</param>
    /// <param name="HasBom">Whether the drawing started with a byte order mark.</param>
    /// <param name="Written">Whether there is something to write: a picture was replaced, a binding baked, or a local file embedded.</param>
    /// <param name="ModelNotes">The warnings for what the model dropped while it read the drawing.</param>
    private sealed record RunOutput(FlattenResult Result, SvgDocument Document, bool HasBom, bool Written, IReadOnlyList<ImageDiagnostic> ModelNotes);

    /// <summary>
    ///     Flattens one drawing: the work of <see cref="Execute"/> and of the flatten of a linked SVG file that is spliced.
    /// </summary>
    /// <param name="info">The facts about the drawing, probed under the policy of the request.</param>
    /// <param name="request">The request; the output path is only used to rebase the relative links that are left.</param>
    /// <param name="nested">The chain of files this drawing is linked through, or <see langword="null"/> for the drawing the caller named.</param>
    /// <param name="memory">Where the drawing and its links come from when it is flattened in memory, or <see langword="null"/> for a file.</param>
    /// <returns>The result and the model of the copy; <see cref="RunOutput.Written"/> is <see langword="false"/> when nothing was replaced.</returns>
    /// <exception cref="ViewerException">See <see cref="Execute"/>.</exception>
    private static RunOutput Run(SourceInfo info, FlattenRequest request, NestedContext? nested, MemoryRun? memory = null)
    {
        // Read the drawing into the typed model, draw it once to learn which links are shown and draw each picture to
        // replace, and apply the --strict policy of render to what the resolver reported (a self-contained copy embeds a
        // WebP file itself, so the resolver's note that it cannot draw one does not apply)
        var context = nested ?? new NestedContext(0, [memory is null ? Path.GetFullPath(info.Path) : memory.Location.Path], new int[1]);
        var drawing = memory is null ? ReadDrawing(info.Path) : ReadDrawing(memory.Bytes, info.Path);
        var fileName = memory is null ? Path.GetFileName(info.Path) : info.Path;
        var modelNotes = SourceLoader.SvgFlattenNotes(drawing.Model, fileName);
        if (nested is null && request.Strict && modelNotes.Count > 0)
        {
            throw DroppedContent(info.Path, modelNotes);
        }

        var sink = new VectorSink();
        var images = memory is null
            ? new SourceLoader.SvgImages(info.Path, new SourceOptions { Strict = request.Strict, FileAccess = request.FileAccess }, sink)
            : new SourceLoader.SvgImages(info.Path, memory.Resources, memory.Location, request.Strict, memory.CancellationToken, memory.MaxDecodedPixels, memory.Limits, sink);
        var links = FindImageLinks(drawing.Model);
        var recorder = Detect(
            info,
            request,
            drawing.Model,
            images,
            sink,
            NeedsPixels(drawing.Model),
            (path, width, height) => FlattenNested(path, width, height, request, context, memory),
            memory is not null);
        var resolverNotes = ResolverNotes(images, request.SelfContained);
        if (request.Strict)
        {
            SourceLoader.SvgImages.ThrowForUnresolved(resolverNotes, memory is null ? Path.GetFileName(Path.GetFullPath(info.Path)) : info.Path, nameHolder: false);
        }

        // Resolve the position bindings from the captured pictures (their sizes and the positions recorded when they were
        // drawn); a binding that was not resolved is an error under --strict, after the links that were not drawn
        var bindings = HasBindings(drawing.Model) ? BindCaptures(info, request, drawing.Model, recorder) : [];
        var bindingNotes = SourceLoader.BindingNotes(bindings);
        if (request.Strict)
        {
            SourceLoader.ThrowForFailedBindings(bindingNotes, fileName);
        }

        // Report the links only CanvasNet draws that were never drawn
        var diagnostics = resolverNotes.ConvertAll(SourceLoader.SvgImages.ToImageDiagnostic);
        diagnostics.AddRange(recorder.Notes);
        diagnostics.AddRange(NotDrawn(fileName, links, recorder.Requested));
        diagnostics.AddRange(NotDrawnNested(info.Path, images.Resolver.Requested, memory));
        diagnostics.AddRange(bindingNotes);
        diagnostics.AddRange(modelNotes);
        var echo = images.Resolver.Echo.ToList();
        echo.AddRange(recorder.Echo);
        var resolved = bindings.Count(b => b.IsResolved);
        var unresolved = bindings.Count - resolved;

        // A self-contained copy also embeds the local files the drawing links (the pictures replaced above stay PNG
        // pictures); a file that cannot be embedded is a note, and an error under --strict after the checks above
        IReadOnlyDictionary<string, EmbeddedLink>? embedded = null;
        var linksLocalFile = false;
        if (request.SelfContained)
        {
            var inliner = new Inliner(info, request, images, recorder.DataBytes, memory);
            embedded = inliner.EmbedTopLevel(links, recorder.Captures);
            linksLocalFile = links.Exists(link => IsLocalLink(link.Href));
            inliner.AddNotesTo(diagnostics);
            if (request.Strict)
            {
                SourceLoader.SvgImages.ThrowForUnresolved(inliner.SourceNotes, fileName, nameHolder: true);
                if (inliner.ModelNotes.Count > 0)
                {
                    throw DroppedContent(info.Path, inliner.ModelNotes);
                }
            }
        }

        // Edit the model: replace the pictures, embed the files, rebase the links, and bake the bindings; nothing is written
        // when nothing changed (a self-contained copy is written whenever the drawing links a local file)
        var composed = memory is null
            ? Compose(drawing.Model, info.Path, request, recorder, embedded, bindings, new FileInfo(info.Path).Length)
            : Compose(drawing.Model, null, request, recorder, embedded, bindings, memory.Bytes.Length);
        diagnostics.AddRange(composed.Notes);
        if (composed.Replaced.Count == 0 && resolved == 0 && !linksLocalFile)
        {
            var nothing = new FlattenResult(info, null, 0, [], [], diagnostics, echo) { UnresolvedBindings = unresolved };
            return new RunOutput(nothing, composed.Document, drawing.HasBom, false, modelNotes);
        }

        // The size of the copy is checked as it is composed and again as it is written; a nested copy is checked with the drawing it joins
        var result = new FlattenResult(info, null, 0, composed.Replaced, composed.Rebased, diagnostics, echo)
        {
            ResolvedBindings = resolved,
            UnresolvedBindings = unresolved,
            Inlined = composed.Inlined
        };
        return new RunOutput(result, composed.Document, drawing.HasBom, true, modelNotes);
    }

    /// <summary>
    ///     Makes the error of a drawing whose copy would lose what the typed model does not carry, under
    ///     <see cref="FlattenRequest.Strict"/>.
    /// </summary>
    /// <param name="path">The path of the drawing.</param>
    /// <param name="notes">What was dropped.</param>
    /// <returns>The exception, with code <c>unsupported-feature</c>.</returns>
    private static ViewerException DroppedContent(string path, IReadOnlyList<ImageDiagnostic> notes)
    {
        return new ViewerException(
            ErrorCodes.UnsupportedFeature,
            $"Flattening '{path}' would drop {notes.Count} thing{(notes.Count == 1 ? string.Empty : "s")} the SVG model does not carry: {notes[0].Message}",
            SourceLoader.StrictModeHint);
    }

    /// <summary>
    ///     Resolves the position bindings of the drawing against the captured pictures, without drawing or evaluating any
    ///     linked file again.
    /// </summary>
    /// <param name="info">The facts about the drawing.</param>
    /// <param name="request">The request.</param>
    /// <param name="model">The drawing.</param>
    /// <param name="recorder">The recorder, with the captured pictures and their positions.</param>
    /// <returns>The outcome of every binding of the drawing, in document order.</returns>
    /// <exception cref="ViewerException">Thrown with the codes of <c>canvasnet render</c> when the drawing is broken.</exception>
    /// <remarks>
    ///     The SVG renderer draws the drawing on the detection canvas with <see cref="CaptureResolver"/>, which serves each
    ///     captured picture as a blank surface of its size with its recorded positions; the renderer then maps every
    ///     binding through the placement of its own <c>image</c> element, as an SVG reader places the PNG picture.
    /// </remarks>
    private static List<SvgPositionBinding> BindCaptures(SourceInfo info, FlattenRequest request, SvgDocument model, Recorder recorder)
    {
        var (width, height, _) = DetectionCanvas(info.Width, info.Height, request.Scale);
        var bindings = new List<SvgPositionBinding>();
        SourceLoader.Read(info.Path, SourceKind.Svg, () =>
        {
            using var surface = new Surface(width, height);
            SvgModelRenderer.RenderOnto(
                model,
                surface,
                new SvgLoadOptions { ImageResolver = new CaptureResolver(recorder), BindingHandler = bindings.Add },
                null,
                null);
            return surface.Width;
        });
        return bindings;
    }

    /// <summary>
    ///     Reads a drawing into the typed model, after the checks of its encoding.
    /// </summary>
    /// <param name="path">The path of the drawing.</param>
    /// <returns>The drawing.</returns>
    /// <exception cref="ViewerException">
    ///     Thrown with code <c>input-not-found</c> or <c>input-unreadable</c> when the file cannot be read,
    ///     <c>corrupt-input</c> when it is too large, is not UTF-8, contains a null character, or is not well-formed SVG
    ///     (a DTD, a budget of the reader), and <c>unsupported-feature</c> when it declares another encoding and is not
    ///     plain ASCII.
    /// </exception>
    private static Drawing ReadDrawing(string path)
    {
        var bytes = SourceLoader.Read(path, SourceKind.Svg, () =>
        {
            if (new FileInfo(path).Length > MaxInputBytes)
            {
                throw new InvalidDataException($"the file is larger than {MaxInputBytes} bytes");
            }

            return File.ReadAllBytes(path);
        });

        return ReadDrawing(bytes, path);
    }

    /// <summary>
    ///     Reads the bytes of a drawing into the typed model, by the rules of <see cref="ReadDrawing(string)"/>.
    /// </summary>
    /// <param name="bytes">The bytes of the drawing (a file already read, for example an SVG file a self-contained copy embeds).</param>
    /// <param name="path">The path or name of the drawing, for messages.</param>
    /// <returns>The drawing.</returns>
    /// <exception cref="ViewerException">See <see cref="ReadDrawing(string)"/>.</exception>
    /// <remarks>
    ///     A drawing is read as UTF-8, which the XML reader reads as it is; a file in any other encoding is refused unless it
    ///     is plain ASCII (which every ASCII-compatible declaration reads the same), so the copy is the drawing the author
    ///     meant and not the bytes of another encoding read as UTF-8.
    /// </remarks>
    private static Drawing ReadDrawing(byte[] bytes, string path)
    {
        // A byte order mark is kept for the copy
        var hasBom = bytes.AsSpan().StartsWith(Utf8Bom);
        var offset = hasBom ? Utf8Bom.Length : 0;
        string text;
        try
        {
            text = StrictUtf8.GetString(bytes, offset, bytes.Length - offset);
        }
        catch (DecoderFallbackException ex)
        {
            throw new ViewerException(
                ErrorCodes.CorruptInput,
                $"'{path}' is not a valid svg file: it is not UTF-8 text.",
                "Save the drawing as UTF-8.",
                ex);
        }

        // A null character is not allowed in XML, and is how UTF-16 text without a byte order mark looks as UTF-8
        if (text.Contains('\0', StringComparison.Ordinal))
        {
            throw new ViewerException(
                ErrorCodes.CorruptInput,
                $"'{path}' is not a valid svg file: it contains a null character (UTF-16 text is not read).",
                "Save the drawing as UTF-8.");
        }

        var declared = DeclaredEncoding.Match(text);
        if (declared.Success && !IsUtf8Name(declared.Groups["name"].Value) && bytes.Any(b => b >= 0x80))
        {
            throw new ViewerException(
                ErrorCodes.UnsupportedFeature,
                $"'{path}' declares the encoding '{declared.Groups["name"].Value}'; flatten reads UTF-8 drawings only.",
                "Save the drawing as UTF-8.");
        }

        var model = SourceLoader.Read(path, SourceKind.Svg, () =>
        {
            using var stream = new MemoryStream(bytes, offset, bytes.Length - offset, false);
            return SvgReader.Read(stream);
        });
        return new Drawing(hasBom, model);
    }

    /// <summary>
    ///     Tells whether an encoding name of an XML declaration reads the same as UTF-8.
    /// </summary>
    /// <param name="name">The name as declared.</param>
    /// <returns><see langword="true"/> for <c>UTF-8</c> and <c>US-ASCII</c> in any case.</returns>
    private static bool IsUtf8Name(string name)
    {
        return name.Equals("utf-8", StringComparison.OrdinalIgnoreCase)
               || name.Equals("us-ascii", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Draws the drawing once with the recording resolver, which records the largest placement of each link, and then
    ///     draws and keeps each picture to replace once, at that placement.
    /// </summary>
    /// <param name="info">The facts about the drawing.</param>
    /// <param name="request">The request.</param>
    /// <param name="model">The drawing.</param>
    /// <param name="images">The embedded pictures of the drawing: the resolver of <c>canvasnet render</c> and its error mapping.</param>
    /// <param name="sink">The sink the sources of the resolver hand the picture to.</param>
    /// <param name="needsPixels">Tells whether the picture of a link that is kept as vector is also drawn as pixels, for the size of the picture.</param>
    /// <param name="nested">Flattens a linked SVG file for splicing.</param>
    /// <param name="inMemory">Whether the drawing is flattened in memory, so its links are logical locations and no folder is involved.</param>
    /// <returns>The recorder, with what the drawing asked for and the pictures it kept.</returns>
    /// <exception cref="ViewerException">Thrown with the codes of <c>canvasnet render</c> for a broken drawing or linked file, and <c>size-limit</c> for pictures over the output limit.</exception>
    private static Recorder Detect(
        SourceInfo info,
        FlattenRequest request,
        SvgDocument model,
        SourceLoader.SvgImages images,
        VectorSink sink,
        Func<string, SvgPictureSplicer.SpliceSize, bool> needsPixels,
        Func<string, int, int, NestedOutcome> nested,
        bool inMemory)
    {
        var (width, height, enlarge) = DetectionCanvas(info.Width, info.Height, request.Scale);
        var recorder = new Recorder(images.Resolver, sink, needsPixels, enlarge, request.MaxOutputBytes, inMemory ? null : FolderOf(info.Path), request.SelfContained, nested);
        try
        {
            SourceLoader.Read(info.Path, SourceKind.Svg, () =>
            {
                using var surface = new Surface(width, height);
                SvgModelRenderer.RenderOnto(model, surface, new SvgLoadOptions { ImageResolver = recorder }, null, null);
                recorder.DrawRecorded();
                return surface.Width;
            });
        }
        catch (ImageSourceException ex)
        {
            throw images.Map(ex);
        }

        return recorder;
    }

    /// <summary>
    ///     Chooses the canvas the drawing is drawn on to find the placements.
    /// </summary>
    /// <param name="naturalWidth">The natural width of the drawing.</param>
    /// <param name="naturalHeight">The natural height of the drawing.</param>
    /// <param name="scale">The scale of the request.</param>
    /// <returns>
    ///     The canvas: the natural size times <paramref name="scale"/>, shrunk evenly to at most
    ///     <see cref="DetectionMaxPixels"/>; and the factor that turns a placement on that canvas into the size to draw.
    /// </returns>
    internal static (int Width, int Height, double Enlarge) DetectionCanvas(int naturalWidth, int naturalHeight, double scale)
    {
        var width = Math.Max(1, naturalWidth) * scale;
        var height = Math.Max(1, naturalHeight) * scale;
        var shrink = Math.Min(1, Math.Sqrt(DetectionMaxPixels / (width * height)));
        var canvasWidth = (int)Math.Clamp(Math.Round(width * shrink), 1, Surface.MaxDimension);
        var canvasHeight = (int)Math.Clamp(Math.Round(height * shrink), 1, Surface.MaxDimension);
        return (canvasWidth, canvasHeight, 1 / shrink);
    }

    /// <summary>
    ///     Reports the links to files only CanvasNet draws that the drawing never asked for.
    /// </summary>
    /// <param name="fileName">The name of the drawing for the location of a note.</param>
    /// <param name="links">The links of the drawing.</param>
    /// <param name="requested">The links the drawing asked the resolver for.</param>
    /// <returns>One <see cref="ImageNotDrawnCode"/> warning for each such link, with its line and column.</returns>
    private static IEnumerable<ImageDiagnostic> NotDrawn(string fileName, IReadOnlyList<ImageLink> links, IReadOnlySet<string> requested)
    {
        return NotShown(links, requested, fileName, [], "the drawing", "it was left as a link");
    }

    /// <summary>
    ///     Reports the links to files only CanvasNet draws that an SVG file the drawing shows (at any depth) never asked
    ///     for.
    /// </summary>
    /// <param name="path">The path of the drawing; its folder is the folder of the resolver.</param>
    /// <param name="requested">Every link the resolver was asked for, at every level (<see cref="FolderImageResolver.Requested"/>).</param>
    /// <param name="memory">Where the files come from when the drawing is flattened in memory, or <see langword="null"/> for the folder of the drawing.</param>
    /// <returns>
    ///     One <see cref="ImageNotDrawnCode"/> warning for each such link, with the folder-relative name of the file, the
    ///     line and column, and the files that contain the link as its <see cref="ImageDiagnostic.Origin"/>; each nested
    ///     file is checked once for each chain of files it is shown through.
    /// </returns>
    /// <remarks>
    ///     A nested file is read again only to find its links; one that cannot be read or is not well-formed (which the
    ///     SVG library, having drawn it, already accepted) is skipped.
    /// </remarks>
    private static List<ImageDiagnostic> NotDrawnNested(string path, IReadOnlyList<RequestedImage> requested, MemoryRun? memory)
    {
        var folder = memory is null ? FolderOf(path) : string.Empty;
        var checkedFiles = new List<IReadOnlyList<string>>();
        var diagnostics = new List<ImageDiagnostic>();
        foreach (var shown in requested)
        {
            // Only an SVG file that was drawn, by a file link, has links of its own to check
            if (shown.Name is not { } name || HasScheme(name) || SourceLoader.SvgImages.KindOfFile(name) != SourceKind.Svg)
            {
                continue;
            }

            IReadOnlyList<string> origin = [.. shown.Origin, name];
            if (checkedFiles.Exists(o => o.SequenceEqual(origin)))
            {
                continue;
            }

            checkedFiles.Add(origin);
            // The name is relative to the folder of the drawing by contract (RequestedImage.Name), so it is joined to it
            List<ImageLink> links;
            try
            {
                links = FindImageLinks((memory is null ? ReadDrawing(Path.Join(folder, name)) : ReadDrawing(ReadLinkedBytes(memory.Resources, name, memory.CancellationToken), name)).Model);
            }
            catch (ViewerException)
            {
                continue;
            }

            var asked = requested
                .Where(r => r.Origin.SequenceEqual(origin))
                .Select(r => r.Href)
                .ToHashSet(StringComparer.Ordinal);
            diagnostics.AddRange(NotShown(links, asked, name, origin, $"'{name}'", "it was not drawn"));
        }

        return diagnostics;
    }

    /// <summary>
    ///     Makes one <see cref="ImageNotDrawnCode"/> warning for each link of a file to a file only CanvasNet draws that was
    ///     never asked for.
    /// </summary>
    /// <param name="links">The links of the file.</param>
    /// <param name="requested">The links the file asked the resolver for.</param>
    /// <param name="file">The name of the file for the location.</param>
    /// <param name="origin">The files that contain the links, outermost first; empty for the drawing itself.</param>
    /// <param name="shownBy">What does not show the link, for the message.</param>
    /// <param name="outcome">What became of the link, for the message.</param>
    /// <returns>The warnings, in document order.</returns>
    private static IEnumerable<ImageDiagnostic> NotShown(
        IReadOnlyList<ImageLink> links,
        IReadOnlySet<string> requested,
        string file,
        IReadOnlyList<string> origin,
        string shownBy,
        string outcome)
    {
        return links
            .Where(link => !requested.Contains(link.Href)
                           && !link.Href.StartsWith("data:", StringComparison.OrdinalIgnoreCase)
                           && IsCanvasNetOnly(SourceLoader.SvgImages.KindOfName(link.Href)))
            .Select(link => new ImageDiagnostic(
                "svg",
                "warning",
                ImageNotDrawnCode,
                $"image '{link.Href}' is not shown by {shownBy} (hidden, unused, outside the canvas, or over a limit), so {outcome}")
            {
                Location = new ImageDiagnosticLocation(file, link.Line > 0 ? link.Line : null, null, null),
                Origin = origin
            });
    }

    /// <summary>
    ///     Tells whether a kind of file is one that only CanvasNet draws (a plain SVG reader shows nothing for it).
    /// </summary>
    /// <param name="kind">The kind of the linked file, or <see langword="null"/> when unknown.</param>
    /// <returns><see langword="true"/> for documents, models, charts, diagrams, and equations; <see langword="false"/> for rasters, SVG files, and unknown kinds.</returns>
    internal static bool IsCanvasNetOnly(SourceKind? kind)
    {
        return kind is SourceKind.Pdf or SourceKind.Pptx or SourceKind.Vsdx or SourceKind.Scad or SourceKind.VegaLite or SourceKind.Mermaid
            or SourceKind.PlantUml or SourceKind.MathMl;
    }

    /// <summary>
    ///     Writes the model of the copy as SVG, with the byte order mark of the input when it had one.
    /// </summary>
    /// <param name="document">The model of the copy.</param>
    /// <param name="hasBom">Whether the input started with a byte order mark.</param>
    /// <param name="maxBytes">The output limit.</param>
    /// <returns>The bytes of the copy.</returns>
    /// <exception cref="ViewerException">Thrown with code <c>size-limit</c> when the copy is larger than <paramref name="maxBytes"/>, and <c>corrupt-input</c> when the model cannot be written.</exception>
    private static byte[] Encode(SvgDocument document, bool hasBom, long maxBytes)
    {
        using var buffer = new MemoryStream();
        if (hasBom)
        {
            buffer.Write(Utf8Bom);
        }

        WriteModel(document, buffer);
        CheckSize(buffer.Length, maxBytes);
        CheckReadable(document, buffer);
        return buffer.ToArray();
    }

    /// <summary>
    ///     Writes a model as SVG with the SVG writer.
    /// </summary>
    /// <param name="document">The model.</param>
    /// <param name="stream">The stream the SVG is written to.</param>
    /// <exception cref="ViewerException">Thrown with code <c>corrupt-input</c> when the model holds a number or a character the SVG cannot carry.</exception>
    private static void WriteModel(SvgDocument document, Stream stream)
    {
        try
        {
            SvgWriter.Write(document, stream);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            throw new ViewerException(ErrorCodes.CorruptInput, $"The copy cannot be written as SVG: {ex.Message}", null, ex);
        }
    }

    /// <summary>
    ///     Refuses a copy that the SVG reader would not read back: more characters that are not embedded image data than its
    ///     document budget, or more embedded image data than its image budget (<see cref="SvgReadBudget"/>).
    /// </summary>
    /// <param name="document">The model that was written.</param>
    /// <param name="written">The UTF-8 text that was written.</param>
    /// <exception cref="ViewerException">Thrown with code <c>size-limit</c> when the copy is not readable.</exception>
    internal static void CheckReadable(SvgDocument document, MemoryStream written)
    {
        var characters = Encoding.UTF8.GetCharCount(written.GetBuffer(), 0, (int)written.Length);
        if (SvgReadBudget.Violation(characters, SvgReadBudget.ImageDataCharacters(document)) is { } violation)
        {
            throw new ViewerException(
                ErrorCodes.SizeLimit,
                $"The flattened copy would have {violation}.",
                "Link fewer or smaller pictures, or use a smaller scale.");
        }
    }

    /// <summary>
    ///     Refuses a copy that is larger than the limit.
    /// </summary>
    /// <param name="bytes">The size of the copy, or a lower bound of it.</param>
    /// <param name="maxBytes">The limit.</param>
    /// <exception cref="ViewerException">Thrown with code <c>size-limit</c> when <paramref name="bytes"/> exceeds <paramref name="maxBytes"/>.</exception>
    internal static void CheckSize(long bytes, long maxBytes)
    {
        if (bytes > maxBytes)
        {
            throw new ViewerException(
                ErrorCodes.SizeLimit,
                $"The flattened copy would be larger than {maxBytes} bytes.",
                "Use a smaller scale, or link fewer or smaller pictures.");
        }
    }

    /// <summary>
    ///     Writes the copy: staged next to the output and moved into place, all or nothing.
    /// </summary>
    /// <param name="content">The bytes of the copy.</param>
    /// <param name="outputPath">The output path.</param>
    /// <param name="noClobber"><see langword="true"/> to refuse an existing output.</param>
    /// <exception cref="ViewerException">Thrown with code <c>output-exists</c> or <c>output-write-failed</c>.</exception>
    private static void Publish(byte[] content, string outputPath, bool noClobber)
    {
        var fullPath = Path.GetFullPath(outputPath);
        var directory = Path.GetDirectoryName(fullPath)!;

        // A short fixed name, as the image outputs use: a name made from the target could be too long
        var temporary = Path.Join(directory, $".canvasnet-{Guid.NewGuid():N}.tmp");
        using var staged = new ImageWriter.StagedOutput(temporary, fullPath, outputPath, noClobber);
        try
        {
            // FileScope creates the temporary file exclusively (and its missing folders) without following a link
            using var scope = Scope.Trusted();
            using var stream = scope.CreateNew(temporary);
            stream.Write(content);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or PathException
            or PathAccessException)
        {
            throw new ViewerException(
                ErrorCodes.OutputWriteFailed,
                $"The output '{outputPath}' cannot be written: {ex.Message}",
                null,
                ex);
        }

        ImageWriter.PublishAll([staged]);
    }
}
