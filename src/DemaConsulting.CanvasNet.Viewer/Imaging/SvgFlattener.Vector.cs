using DemaConsulting.CanvasNet.Files;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.Packaging;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.FileScope;

namespace DemaConsulting.CanvasNet.Viewer.Imaging;

/// <summary>
///     The vector composition of <see cref="SvgFlattener"/>: a picture that can be written as SVG is spliced into the
///     drawing in place of its <c>image</c> element instead of being embedded as a PNG picture.
/// </summary>
public static partial class SvgFlattener
{
    /// <summary>
    ///     The code of the warning for a picture that was meant to be kept as vector but could not be spliced, so it was
    ///     embedded as a PNG picture instead (or, when no PNG picture was made either, left as a link).
    /// </summary>
    public const string VectorFallbackCode = "svg-flatten-vector-fallback";

    /// <summary>
    ///     The mode of a picture that was spliced into the copy as SVG: <see cref="FlattenedImage.Mode"/>.
    /// </summary>
    public const string VectorMode = "vector";

    /// <summary>
    ///     The mode of a picture that was embedded in the copy as a PNG picture: <see cref="FlattenedImage.Mode"/>.
    /// </summary>
    public const string RasterMode = "raster";

    /// <summary>
    ///     The mode of a picture some of whose <c>image</c> elements were spliced as SVG and some embedded as PNG:
    ///     <see cref="FlattenedImage.Mode"/>.
    /// </summary>
    public const string MixedMode = "mixed";

    /// <summary>
    ///     Tells whether a kind of picture is kept as vector: it can be written as SVG, and is not itself an SVG file (an SVG
    ///     file is spliced after its own links are flattened, see <see cref="SourceLoader"/>).
    /// </summary>
    /// <param name="kind">The kind of the linked file.</param>
    /// <returns><see langword="true"/> for a MathML equation, a Mermaid diagram, a PlantUML diagram, and every kind that gains an SVG producer.</returns>
    internal static bool IsVectorKind(SourceKind kind)
    {
        return kind != SourceKind.Svg && SourceLoader.CanWriteSvg(kind);
    }

    /// <summary>
    ///     Makes the note of a picture that was meant to be vector but was not spliced.
    /// </summary>
    /// <param name="href">The link.</param>
    /// <param name="reason">Why it was not spliced.</param>
    /// <param name="outcome">What became of the link.</param>
    /// <returns>The warning <see cref="VectorFallbackCode"/>.</returns>
    private static ImageDiagnostic FallbackNote(string href, string reason, string outcome)
    {
        return new ImageDiagnostic("svg", "warning", VectorFallbackCode, $"image '{href}' was not kept as vector: {reason}; {outcome}");
    }

    /// <summary>
    ///     The chain of SVG files a drawing is spliced through, which bounds and orders the flatten of linked SVG files.
    /// </summary>
    /// <param name="Depth">How many SVG files deep the drawing is: 0 for the drawing the caller named.</param>
    /// <param name="Chain">The full paths of the files from the drawing the caller named down to this one, for the cycle check.</param>
    /// <param name="Counter">The number of linked SVG files flattened so far, shared by the whole flatten (a one-element array).</param>
    private sealed record NestedContext(int Depth, IReadOnlyList<string> Chain, int[] Counter);

    /// <summary>
    ///     What the flatten of a linked SVG file came to.
    /// </summary>
    /// <param name="Picture">The file as one SVG picture, or <see langword="null"/> when it could not be flattened as vector.</param>
    /// <param name="Notes">The notes of the flatten of the file (the findings of the typed SVG model, and what the file's own links reported).</param>
    /// <param name="Echo">The text the models the file links printed.</param>
    /// <param name="Failure">Why the file could not be flattened as vector, when it could not.</param>
    /// <param name="Reported">Whether the embedding of the file that follows a failure reports the reason itself (a cycle, a limit, a broken file), so no note is added for it.</param>
    internal sealed record NestedOutcome(VectorPicture? Picture, IReadOnlyList<ImageDiagnostic> Notes, IReadOnlyList<string> Echo, string? Failure, bool Reported = false);

    /// <summary>
    ///     Flattens a linked SVG file so it can be spliced into the drawing that links it: every picture only CanvasNet draws
    ///     that it links is flattened (as vector where it can be), its other local links are embedded (it has no folder once
    ///     it is part of the drawing), and the model that results is the picture, which drops what the model does not carry
    ///     (scripts, event handlers, and the like) as it was read.
    /// </summary>
    /// <param name="path">The full path of the SVG file.</param>
    /// <param name="width">The width in pixels of its largest placement.</param>
    /// <param name="height">The height in pixels of its largest placement.</param>
    /// <param name="request">The request of the drawing that links it.</param>
    /// <param name="context">The chain of files it is linked through.</param>
    /// <param name="parent">The drawing that links the file when it is flattened in memory (the path is then a logical location, read through its resolver), or <see langword="null"/> for files.</param>
    /// <returns>The picture, or the reason the file is not spliced (the drawing then keeps today's embedding of it).</returns>
    /// <exception cref="ViewerException">Thrown with code <c>unsupported-feature</c> or <c>file-access-denied</c> under <see cref="FlattenRequest.Strict"/> when the file loses content or a link of it is refused.</exception>
    /// <remarks>
    ///     The file is flattened at the scale of its placement, so the pictures it links that cannot be vector are as sharp
    ///     as they would be in the placement. A file that is found but broken, a cycle, a chain deeper than the resolver
    ///     allows, and more than the resolver's number of files are reasons not to splice, not errors: the embedding of
    ///     today then reports them as <c>canvasnet render</c> does.
    /// </remarks>
    private static NestedOutcome FlattenNested(
        string path,
        int width,
        int height,
        FlattenRequest request,
        NestedContext context,
        MemoryRun? parent = null)
    {
        FolderImageResolverOptions limits = new();
        var full = parent is null ? Path.GetFullPath(path) : path;
        var comparer = parent is null && (OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()) ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        if (context.Depth >= limits.MaxDepth)
        {
            return Failed($"files are embedded in each other more than {limits.MaxDepth} levels deep", true);
        }

        if (context.Chain.Contains(full, comparer))
        {
            return Failed("the file embeds itself (a cycle)", true);
        }

        if (context.Counter[0] >= limits.MaxImages)
        {
            return Failed($"more than {limits.MaxImages} SVG files are embedded", true);
        }

        context.Counter[0]++;
        try
        {
            MemoryRun? memory = null;
            SourceInfo info;
            if (parent is null)
            {
                info = SourceLoader.Probe(full, request.FileAccess);
            }
            else
            {
                // A file of the resolver is read as its own drawing: its links start at its own location
                var bytes = ReadLinkedBytes(parent.Resources, path, parent.CancellationToken);
                var location = ContentLocation.TryParse(path, out var parsed, out _) ? parsed : ContentLocation.Root;
                memory = parent with { Location = location, Bytes = bytes };
                info = SourceLoader.ProbeInput(
                    SourceLoader.SourceInput.FromResources(bytes, path, parent.Resources, location),
                    SourceKind.Svg,
                    FileAccessPolicy.AllowAll);
            }

            if (info.Format != SourceKind.Svg)
            {
                return Failed("the file is not an SVG file", true);
            }

            // The pictures the file links are drawn as large as its placement makes them
            var scale = Math.Clamp(Math.Max(width / (double)Math.Max(1, info.Width), height / (double)Math.Max(1, info.Height)), 0.001, 8192);
            var nestedRequest = new FlattenRequest(request.Output)
            {
                Scale = scale,
                Strict = request.Strict,
                FileAccess = request.FileAccess,
                MaxOutputBytes = request.MaxOutputBytes,
                SelfContained = true
            };
            var run = Run(info, nestedRequest, new NestedContext(context.Depth + 1, [.. context.Chain, full], context.Counter), memory);

            // The typed model drops what a picture may not carry; under --strict that loss is an error, as it is for render
            var notes = run.ModelNotes;
            if (request.Strict && notes.Count > 0)
            {
                throw DroppedContent(full, notes);
            }

            // The notes the resolver gave while it drew the file (the links that were not found, or are over a limit, at any
            // depth) and the links it never showed are the notes of the drawing that links the file; what the flatten of the
            // file adds are the findings of the typed model and the pictures that were not kept as vector
            SvgPictureSplicer.ValidateSize(run.Document);
            var fallbacks = run.Result.Diagnostics.Where(note => note.Code == VectorFallbackCode);
            var picture = new VectorPicture(run.Document, width, height, SourceKind.Svg.ToFormatName(), CountBytes(run.Document));
            return new NestedOutcome(picture, [.. notes, .. fallbacks], run.Result.Echo, null);
        }
        catch (ViewerException ex) when (request.Strict && ex.Code is ErrorCodes.UnsupportedFeature or ErrorCodes.FileAccessDenied)
        {
            // Under --strict a file that loses content, or whose own link is refused, fails the flatten instead of becoming a fallback
            throw;
        }
        catch (ViewerException ex)
        {
            return Failed(ex.Message, true);
        }
        catch (Exception ex) when (ex is InvalidDataException or FormatException)
        {
            return Failed(ex.Message, false);
        }

        static NestedOutcome Failed(string reason, bool reported) => new(null, [], [], reason, reported);
    }

    /// <summary>
    ///     Flattens an SVG file into one self-contained SVG picture for a composition other than a flatten (the SVG contact
    ///     sheet of <see cref="MontageBuilder"/>): the file is the top of the chain, its links are embedded as for a
    ///     self-contained copy, and the pictures it links that only CanvasNet draws are spliced as vector where they can be.
    /// </summary>
    /// <param name="path">The full path of the SVG file.</param>
    /// <param name="width">The width in pixels of the placement of the file.</param>
    /// <param name="height">The height in pixels of the placement of the file.</param>
    /// <param name="request">The request whose scale, strictness, file-access policy, and output limit apply; the file is flattened with <see cref="FlattenRequest.SelfContained"/> set.</param>
    /// <returns>The picture, or the reason the file cannot be spliced (see <see cref="FlattenNested"/>).</returns>
    internal static NestedOutcome FlattenFile(string path, int width, int height, FlattenRequest request)
    {
        return FlattenNested(path, width, height, request, new NestedContext(0, [], new int[1]));
    }

    /// <summary>
    ///     Makes the note of a picture that was meant to be vector but was not spliced, for a composition that has no link to
    ///     name (the input of a contact sheet).
    /// </summary>
    /// <param name="name">The name of the input.</param>
    /// <param name="reason">Why it was not spliced.</param>
    /// <param name="code">The code of the note.</param>
    /// <returns>The warning.</returns>
    internal static ImageDiagnostic InputFallbackNote(string name, string reason, string code)
    {
        return new ImageDiagnostic("svg", "warning", code, $"'{name}' was not kept as vector: {reason}; it was embedded as a PNG picture");
    }

    /// <summary>
    ///     Counts the bytes of the SVG text of a model, which a copy that holds it is charged, without keeping the text.
    /// </summary>
    /// <param name="document">The model.</param>
    /// <returns>The length of the text in UTF-8 bytes.</returns>
    /// <exception cref="ViewerException">Thrown with code <c>corrupt-input</c> when the model cannot be written.</exception>
    private static long CountBytes(SvgDocument document)
    {
        using var counter = new CountingStream();
        WriteModel(document, counter);
        return counter.Length;
    }

    /// <summary>
    ///     A write-only stream that keeps nothing and counts the bytes written.
    /// </summary>
    private sealed class CountingStream : Stream
    {
        /// <summary>
        ///     The bytes written.
        /// </summary>
        private long _length;

        /// <inheritdoc/>
        public override bool CanRead => false;

        /// <inheritdoc/>
        public override bool CanSeek => false;

        /// <inheritdoc/>
        public override bool CanWrite => true;

        /// <inheritdoc/>
        public override long Length => _length;

        /// <inheritdoc/>
        public override long Position
        {
            get => _length;
            set => throw new NotSupportedException();
        }

        /// <inheritdoc/>
        public override void Flush()
        {
        }

        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void Write(byte[] buffer, int offset, int count) => _length += count;

        /// <inheritdoc/>
        public override void Write(ReadOnlySpan<byte> buffer) => _length += buffer.Length;
    }
}
