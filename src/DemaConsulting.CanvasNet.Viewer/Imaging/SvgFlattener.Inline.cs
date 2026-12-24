using System.Text.RegularExpressions;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Files;
using DemaConsulting.CanvasNet.ImageSources;

namespace DemaConsulting.CanvasNet.Viewer.Imaging;

/// <summary>
///     The self-contained copies of <see cref="SvgFlattener"/>: the local files a drawing links, embedded as <c>data:</c>
///     URIs so that the copy needs no other file.
/// </summary>
public static partial class SvgFlattener
{
    /// <summary>
    ///     The signature a PNG file starts with.
    /// </summary>
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>
    ///     The signature a JPEG file starts with (the start-of-image marker and the first byte of the next marker).
    /// </summary>
    private static readonly byte[] JpegSignature = [0xFF, 0xD8, 0xFF];

    /// <summary>
    ///     The format name of an embedded WebP file.
    /// </summary>
    private const string WebPFormat = "webp";

    /// <summary>
    ///     The media type of an embedded WebP file.
    /// </summary>
    private const string WebPMediaType = "image/webp";

    /// <summary>
    ///     The extension of a WebP file.
    /// </summary>
    private const string WebPExtension = ".webp";

    /// <summary>
    ///     The pattern of the message of a link that was not drawn: the link, as the resolver and the embedder write it.
    /// </summary>
    private static readonly Regex NotDrawnMessage = new(
        "^image '(?<href>.*)' was not drawn: ",
        RegexOptions.CultureInvariant | RegexOptions.Singleline,
        TimeSpan.FromSeconds(1));

    /// <summary>
    ///     A file a self-contained copy embeds for a link.
    /// </summary>
    /// <param name="DataUri">The <c>data:...;base64,...</c> URI that replaces the link.</param>
    /// <param name="Format">The format of the linked file (<c>png</c>, <c>jpeg</c>, <c>gif</c>, <c>webp</c>, <c>bmp</c>, <c>tiff</c>, <c>jpeg2000</c>, or <c>svg</c>).</param>
    /// <param name="MediaType">The media type of the URI.</param>
    /// <param name="Bytes">The size in bytes of what is embedded, before base64 encoding.</param>
    internal sealed record EmbeddedLink(string DataUri, string Format, string MediaType, long Bytes);

    /// <summary>
    ///     Tells whether a link names a WebP file, by the extension of its path (the query and fragment cut off, decoded),
    ///     as the resolver reads the kind of a link.
    /// </summary>
    /// <param name="href">The link as written.</param>
    /// <returns><see langword="true"/> for a <c>.webp</c> file, in any case.</returns>
    private static bool IsWebPName(string href)
    {
        return Path.GetExtension(FolderImageResolver.DecodeReference(href)).Equals(WebPExtension, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Tells whether bytes start with the signature of a WebP file: <c>RIFF</c>, four bytes of size, and <c>WEBP</c>.
    /// </summary>
    /// <param name="bytes">The bytes of the file.</param>
    /// <returns><see langword="true"/> when the signature matches.</returns>
    private static bool IsWebP(ReadOnlySpan<byte> bytes)
    {
        return bytes.Length >= 12 && bytes.StartsWith("RIFF"u8) && bytes[8..12].SequenceEqual("WEBP"u8);
    }

    /// <summary>
    ///     Tells whether a note of the resolver says that a local WebP link is not a format it can draw: a self-contained
    ///     copy embeds that file itself (or gives its own note when it cannot), so the note does not apply to the copy.
    /// </summary>
    /// <param name="note">A note of the resolver.</param>
    /// <param name="extensions">The extensions the resolver draws, which its note names.</param>
    /// <returns><see langword="true"/> for the resolver's unknown-format note of a local <c>.webp</c> link.</returns>
    private static bool IsWebPFormatNote(ImageSourceDiagnostic note, IEnumerable<string> extensions)
    {
        if (note.Code != FolderImageResolver.UnresolvedCode || NotDrawnMessage.Match(note.Message) is not { Success: true } match)
        {
            return false;
        }

        var href = match.Groups["href"].Value;
        return IsLocalLink(href)
            && IsWebPName(href)
            && note.Message == $"image '{href}' was not drawn: {FolderImageResolver.DescribeUnknownFormat(extensions)}";
    }

    /// <summary>
    ///     Gets the notes of the resolver that apply to the copy: all of them, but for a self-contained copy not the
    ///     unknown-format notes of local WebP links, whose files the copy embeds itself (<see cref="IsWebPFormatNote"/>).
    /// </summary>
    /// <param name="images">The embedded pictures of the drawing, with the notes the resolver gave.</param>
    /// <param name="selfContained">Whether the copy is self-contained.</param>
    /// <returns>The notes, in the order they were reported.</returns>
    private static List<ImageSourceDiagnostic> ResolverNotes(SourceLoader.SvgImages images, bool selfContained)
    {
        var extensions = images.Resolver.Extensions;
        return [.. images.Resolver.Diagnostics.Where(note => !selfContained || !IsWebPFormatNote(note, extensions))];
    }

    /// <summary>
    ///     Embeds the local files a drawing links, for a self-contained copy: one per flatten.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Every link is read the way the resolver of <c>canvasnet render</c> reads it
    ///         (<see cref="FolderImageResolver.ToReferencePath(string)"/>, the kind by
    ///         <see cref="SourceLoader.SvgImages.KindOfName(string)"/>), and every file through one file engine based at the
    ///         folder of the drawing, under <see cref="FlattenRequest.FileAccess"/>: a link in an embedded SVG file is
    ///         resolved from that file. The engine reads at most 64 different files (plus the drawing itself, which gives
    ///         its identity for the cycle check) of at most 16 MiB each; a link at depth 4 or more is refused, and a file
    ///         that embeds itself through the chain of files is a cycle.
    ///     </para>
    ///     <para>
    ///         A PNG, JPEG, or GIF file is embedded as its own bytes after its signature is checked and it is decoded the way
    ///         render decodes it, so a file broken after a valid signature fails as in render. A WebP file is embedded as its
    ///         own bytes after its signature alone is checked (CanvasNet has no WebP decoder, but the readers of the copy
    ///         can draw it, and the unknown-format note of the resolver is left out). A BMP, TIFF, or JPEG 2000 file is
    ///         decoded and saved as PNG at its own size. The declared sizes of all the files decoded share a budget of
    ///         <see cref="FolderImageResolverOptions.MaxDecodedPixels"/> pixels, charged before each decode. An SVG file is
    ///         embedded as a copy whose own local links are embedded the same way (links to files only CanvasNet draws
    ///         stay, reported as not drawn when the resolver never drew them there). Any other kind is not embedded. The
    ///         query and fragment of a link are not kept: the whole file (the first picture of a BMP, TIFF, or JPEG 2000
    ///         file) is embedded. A link that cannot be embedded is a note, with the code and the words of the resolver;
    ///         the notes the resolver already gave are not repeated. The length of every data URI is counted against the
    ///         output limit before it is made. Not thread-safe.
    ///     </para>
    /// </remarks>
    private sealed class Inliner
    {
        /// <summary>
        ///     The limits of the resolver of <c>canvasnet render</c>, whose defaults the embedder applies too.
        /// </summary>
        private readonly FolderImageResolverOptions _limits = new();

        /// <summary>
        ///     The file engine that finds, checks, and reads every embedded file.
        /// </summary>
        private readonly FileReferenceResolver _files;

        /// <summary>
        ///     The embedded pictures of the drawing: the resolver that drew the pictures, whose notes are not repeated.
        /// </summary>
        private readonly SourceLoader.SvgImages _images;

        /// <summary>
        ///     Where the drawing and its links come from when it is flattened in memory, or <see langword="null"/> for a file.
        /// </summary>
        private readonly MemoryRun? _memory;

        /// <summary>
        ///     The full path of the folder of the drawing, which the names of the files are relative to.
        /// </summary>
        private readonly string _root;

        /// <summary>
        ///     The file name of the drawing, for messages.
        /// </summary>
        private readonly string _drawingName;

        /// <summary>
        ///     The identity of the drawing for the cycle check: its real path, or its full path when the engine cannot read it.
        /// </summary>
        private readonly string _drawingIdentity;

        /// <summary>
        ///     The output limit.
        /// </summary>
        private readonly long _maxOutputBytes;

        /// <summary>
        ///     The files embedded so far: a raster by its identity, an SVG file by its identity and the chain it was reached
        ///     through (its copy depends on the chain, which decides the depth and the cycles).
        /// </summary>
        private readonly Dictionary<string, EmbeddedLink> _cache = [with(StringComparer.Ordinal)];

        /// <summary>
        ///     The notes of the links that could not be embedded, in the order they were found.
        /// </summary>
        private readonly List<ImageSourceDiagnostic> _sourceNotes = [];

        /// <summary>
        ///     The <see cref="ImageNotDrawnCode"/> warnings of the links of embedded SVG files to files only CanvasNet draws.
        /// </summary>
        private readonly List<ImageDiagnostic> _notDrawn = [];

        /// <summary>
        ///     The warnings for what the typed model dropped while it read the SVG files that are embedded.
        /// </summary>
        private readonly List<ImageDiagnostic> _modelNotes = [];

        /// <summary>
        ///     The total length of the data URIs made so far, with those of the pictures the recorder kept.
        /// </summary>
        private long _dataBytes;

        /// <summary>
        ///     The pixels left for the pictures decoded: those checked before they are embedded as they are and those converted
        ///     to PNG.
        /// </summary>
        private long _remainingPixels;

        /// <summary>
        ///     Initializes a new instance of the <see cref="Inliner"/> class.
        /// </summary>
        /// <param name="info">The facts about the drawing.</param>
        /// <param name="request">The request, whose policy and output limit apply.</param>
        /// <param name="images">The embedded pictures of the drawing, with the notes the resolver gave.</param>
        /// <param name="dataBytes">The total length of the data URIs of the pictures already kept.</param>
        /// <param name="memory">Where the drawing and its links come from when it is flattened in memory, or <see langword="null"/> for a file.</param>
        public Inliner(SourceInfo info, FlattenRequest request, SourceLoader.SvgImages images, long dataBytes, MemoryRun? memory = null)
        {
            _images = images;
            _memory = memory;
            _root = memory is null ? FolderOf(info.Path) : string.Empty;
            _drawingName = memory is null ? Path.GetFileName(info.Path) : info.Path;
            _maxOutputBytes = request.MaxOutputBytes;
            _dataBytes = dataBytes;
            _remainingPixels = _limits.MaxDecodedPixels;

            // One slot more than the files that may be embedded, for the drawing itself, as the resolver counts it when it
            // reads the drawing; a drawing in memory is given as bytes and is not opened, so it takes no slot
            _files = memory is null
                ? new FileReferenceResolver(
                    new FileReferenceOptions
                    {
                        BaseDirectory = _root,
                        FileAccess = request.FileAccess,
                        MaxFiles = _limits.MaxImages + 1
                    })
                : new FileReferenceResolver(
                    new FileReferenceOptions
                    {
                        Resources = memory.Resources,
                        Referrer = memory.Location,
                        MaxFiles = _limits.MaxImages
                    },
                    memory.CancellationToken);
            _drawingIdentity = memory is null ? IdentityOfDrawing(info.Path) : memory.Location.Path;
        }

        /// <summary>
        ///     Gets the notes of the links that could not be embedded, in the order they were found, as the resolver writes
        ///     them; <see cref="SourceLoader.SvgImages.ThrowForUnresolved(IEnumerable{ImageSourceDiagnostic}, string, bool)"/>
        ///     applies the strict policy to them.
        /// </summary>
        public IReadOnlyList<ImageSourceDiagnostic> SourceNotes => _sourceNotes;

        /// <summary>
        ///     Gets the warnings for what the typed model dropped while it read the SVG files that were embedded (their
        ///     <c>metadata</c>, scripts, and elements of other namespaces), in the order they were found; under
        ///     <see cref="FlattenRequest.Strict"/> they are an error.
        /// </summary>
        public IReadOnlyList<ImageDiagnostic> ModelNotes => _modelNotes;

        /// <summary>
        ///     Embeds the files the drawing's own links name.
        /// </summary>
        /// <param name="links">The links of the drawing, in document order.</param>
        /// <param name="captures">The pictures the recorder kept; their links are replaced by them and not embedded.</param>
        /// <returns>The embedded file of each link that was embedded, by the link as written.</returns>
        /// <exception cref="ViewerException">
        ///     Thrown with the codes of <c>canvasnet render</c>, naming both files, when a linked file is found but broken,
        ///     and with code <c>size-limit</c> when the embedded files exceed the output limit.
        /// </exception>
        public Dictionary<string, EmbeddedLink> EmbedTopLevel(List<ImageLink> links, IReadOnlyDictionary<string, Capture> captures)
        {
            var embedded = new Dictionary<string, EmbeddedLink>(StringComparer.Ordinal);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var href in links.Select(link => link.Href))
            {
                // A replaced picture wins, a link that is not local stays, and each link is embedded once
                if (captures.ContainsKey(href) || !IsLocalLink(href) || !seen.Add(href))
                {
                    continue;
                }

                // A file only CanvasNet draws that was not replaced was reported by the resolver or as not drawn
                if (IsCanvasNetOnly(SourceLoader.SvgImages.KindOfName(href)))
                {
                    continue;
                }

                if (Embed(href, null, [_drawingIdentity], 0, [], _drawingName) is { } file)
                {
                    embedded[href] = file;
                }
            }

            return embedded;
        }

        /// <summary>
        ///     Adds the notes of the embedding to the notes of the flatten, leaving out those already there.
        /// </summary>
        /// <param name="diagnostics">The notes of the flatten so far; the new ones are appended.</param>
        /// <remarks>
        ///     A note of a link that could not be embedded is left out when the resolver gave one with the same code for the
        ///     same link in the same file (it drew a nested SVG file that the copy embeds); a not-drawn warning is left out
        ///     when the same warning is already there.
        /// </remarks>
        public void AddNotesTo(List<ImageDiagnostic> diagnostics)
        {
            var reported = ResolverNotes(_images, selfContained: true);
            foreach (var note in _sourceNotes.Where(note => !IsReported(reported, note)))
            {
                diagnostics.Add(SourceLoader.SvgImages.ToImageDiagnostic(note));
            }

            // The predicate runs before each note is added, so two equal notes of the embedding are added once
            foreach (var note in _notDrawn.Where(note => !diagnostics.Exists(d => d.Code == note.Code && d.Message == note.Message && d.Origin.SequenceEqual(note.Origin))))
            {
                diagnostics.Add(note);
            }

            diagnostics.AddRange(_modelNotes);
        }

        /// <summary>
        ///     Tells whether the resolver already gave a note with the same code for the same link in the same file.
        /// </summary>
        /// <param name="reported">The notes of the resolver.</param>
        /// <param name="note">A note of the embedding.</param>
        /// <returns><see langword="true"/> when the note would repeat one of the resolver.</returns>
        private static bool IsReported(IEnumerable<ImageSourceDiagnostic> reported, ImageSourceDiagnostic note)
        {
            var href = HrefOf(note.Message);
            return reported.Any(r => r.Code == note.Code && r.Origin.SequenceEqual(note.Origin) && HrefOf(r.Message) == href);
        }

        /// <summary>
        ///     Gets the link a note of a link that was not drawn names.
        /// </summary>
        /// <param name="message">The message of the note.</param>
        /// <returns>The link, or <see langword="null"/> when the message names none.</returns>
        private static string? HrefOf(string message)
        {
            var match = NotDrawnMessage.Match(message);
            return match.Success ? match.Groups["href"].Value : null;
        }

        /// <summary>
        ///     Gets the identity of the drawing for the cycle check, as the engine names the files it reads.
        /// </summary>
        /// <param name="path">The path of the drawing.</param>
        /// <returns>Its real path, or its full path when the engine cannot read it (too large for an embedded file, for example).</returns>
        private string IdentityOfDrawing(string path)
        {
            try
            {
                return _files.ResolveTopLevel(path) is { } file ? Identity(file) : Path.GetFullPath(path);
            }
            catch (FileReferenceException)
            {
                return Path.GetFullPath(path);
            }
        }

        /// <summary>
        ///     Gets the identity of a file for the cycle check and the cache: its real path, or its full path when the real
        ///     path is unknown, as the resolver identifies it.
        /// </summary>
        /// <param name="file">The file.</param>
        /// <returns>The identity.</returns>
        private static string Identity(FileReference file) => file.Identity;

        /// <summary>
        ///     Gets the name of a file relative to the folder of the drawing, with forward slashes, as the resolver names it in
        ///     the origin of a note; in memory the name is the logical location of the file.
        /// </summary>
        /// <param name="file">The file.</param>
        /// <returns>The name.</returns>
        private string RelativeName(FileReference file)
        {
            return _memory is null ? Path.GetRelativePath(_root, file.Key).Replace('\\', '/') : file.Location.Path;
        }

        /// <summary>
        ///     Embeds the file one local link names, or notes why it cannot.
        /// </summary>
        /// <param name="href">The link as written.</param>
        /// <param name="relativeTo">The file that holds the link, or <see langword="null"/> for the drawing.</param>
        /// <param name="chain">The identities of the files that hold the link, outermost first.</param>
        /// <param name="depth">The depth of the link: 0 for the links of the drawing.</param>
        /// <param name="origin">The names of the embedded files that hold the link, outermost first; empty for the drawing.</param>
        /// <param name="holder">The name of the file that holds the link, for messages.</param>
        /// <returns>The embedded file, or <see langword="null"/> when the link stays as written (a note says why).</returns>
        /// <exception cref="ViewerException">Thrown when the file is found but broken, or the output limit is exceeded.</exception>
        private EmbeddedLink? Embed(string href, FileReference? relativeTo, IReadOnlyList<string> chain, int depth, IReadOnlyList<string> origin, string holder)
        {
            // The kind and the path come from the text of the link, before any file is touched, as in the resolver; a WebP
            // file has no kind CanvasNet reads, but its bytes are embedded as they are
            var kind = SourceLoader.SvgImages.KindOfName(href);
            var webP = kind is null && IsWebPName(href);
            if (kind is null && !webP)
            {
                return Unresolved(href, origin, FolderImageResolver.DescribeUnknownFormat(_images.Resolver.Extensions));
            }

            var (path, reason) = FolderImageResolver.ToReferencePath(href);
            if (path is null)
            {
                return Unresolved(href, origin, reason ?? "the reference cannot be resolved");
            }

            if (depth >= _limits.MaxDepth)
            {
                return Unresolved(href, origin, $"files are embedded in each other more than {_limits.MaxDepth} levels deep");
            }

            // The engine applies the policy and its own limits; a refusal is a note, never a read
            FileReference? file;
            try
            {
                file = _files.Resolve(path, relativeTo);
            }
            catch (FileReferenceException ex) when (ex.Kind is FileReferenceFailureKind.AccessDenied or FileReferenceFailureKind.RealPathUnavailable)
            {
                var (message, detail) = FolderImageResolver.DescribeDenial(href, ex);
                _sourceNotes.Add(
                    new ImageSourceDiagnostic("svg", ImageDiagnosticSeverity.Warning, FolderImageResolver.AccessDeniedCode, message)
                    {
                        Origin = origin,
                        Detail = detail
                    });
                return null;
            }
            catch (FileReferenceException ex)
            {
                return Unresolved(href, origin, FolderImageResolver.DescribeFailure(ex, _limits.MaxImages));
            }

            if (file is null)
            {
                return Unresolved(href, origin, "the file was not found");
            }

            // A file read from a network share (or a file system not known to be local) that the host allowed by naming its
            // root was read with reduced guarantees: say so
            if (file.ReducedGuarantees)
            {
                _sourceNotes.Add(FolderImageResolver.DescribeReducedGuarantees(href, file, origin));
            }

            var identity = Identity(file);
            if (chain.Contains(identity, _files.KeyComparer))
            {
                return Unresolved(href, origin, "the file embeds itself (a cycle)");
            }

            // A file is read and encoded once; a copy of an SVG file also depends on the chain it is reached through
            var cacheKey = kind == SourceKind.Svg ? identity + "\n" + string.Join('\n', chain) : identity;
            if (_cache.TryGetValue(cacheKey, out var cached))
            {
                return cached;
            }

            var name = RelativeName(file);
            var embedded = webP
                ? EmbedWebP(file, name, href, holder)
                : kind switch
                {
                    SourceKind.Png or SourceKind.Jpeg or SourceKind.Gif => EmbedOriginal(file, kind.Value, name, href, holder, origin),
                    SourceKind.Bmp or SourceKind.Tiff or SourceKind.Jpeg2000 => EmbedAsPng(file, kind.Value, name, href, holder, origin),
                    _ => EmbedSvg(file, name, href, holder, [.. chain, identity], depth, origin)
                };
            if (embedded is not null)
            {
                _cache[cacheKey] = embedded;
            }

            return embedded;
        }

        /// <summary>
        ///     Embeds a PNG, JPEG, or GIF file as its own bytes, which any SVG reader shows, after it is decoded the way
        ///     <c>canvasnet render</c> decodes it.
        /// </summary>
        /// <param name="file">The file.</param>
        /// <param name="kind">Its kind.</param>
        /// <param name="name">Its name, for messages.</param>
        /// <param name="href">The link, for messages.</param>
        /// <param name="holder">The file that holds the link, for messages.</param>
        /// <param name="origin">The names of the embedded files that hold the link, for a note.</param>
        /// <returns>The embedded file, or <see langword="null"/> when it does not fit in the pixel budget (a note says so).</returns>
        /// <exception cref="ViewerException">
        ///     Thrown with code <c>corrupt-input</c>, naming both files, when the file does not start with the signature of its
        ///     kind, with the codes of <c>canvasnet render</c>, naming both files, when it cannot be decoded (truncated or
        ///     broken after a valid signature), and with code <c>size-limit</c> when the output limit is exceeded.
        /// </exception>
        /// <remarks>
        ///     The decoded picture is only a check and is dropped at once: the original bytes are embedded unchanged. Its
        ///     declared size is charged to the pixel budget first, as render charges a linked picture before it decodes it.
        /// </remarks>
        private EmbeddedLink? EmbedOriginal(FileReference file, SourceKind kind, string name, string href, string holder, IReadOnlyList<string> origin)
        {
            // The signature tells a misnamed file in plain words, before any decoder reads it
            var content = file.Content;
            Linked(holder, href, name, kind, () =>
            {
                if (!HasSignature(content.Span, kind))
                {
                    throw new InvalidDataException($"it does not start with the {kind.ToFormatName()} signature");
                }

                return true;
            });

            // The bytes already read are decoded, as render decodes them, so a file broken after its signature fails here
            var input = SourceLoader.SourceInput.FromMemory(content, name, file.Directory);
            if (!TryCharge(input, kind, name, href, holder, origin))
            {
                return null;
            }

            Linked(holder, href, name, kind, () =>
            {
                using var surface = SourceLoader.DecodeRaster(input, kind);
                return true;
            });
            var mediaType = kind switch
            {
                SourceKind.Png => "image/png",
                SourceKind.Jpeg => "image/jpeg",
                _ => "image/gif"
            };
            return new EmbeddedLink(MakeDataUri(content.Span, mediaType), kind.ToFormatName(), mediaType, content.Length);
        }

        /// <summary>
        ///     Embeds a WebP file as its own bytes after its signature is checked: CanvasNet cannot draw it, but browsers and
        ///     WeasyPrint can, and without the copy its relative link would find nothing.
        /// </summary>
        /// <remarks>
        ///     CanvasNet has no WebP decoder, so the signature is the only check: a WebP file broken after its signature is
        ///     embedded as it is.
        /// </remarks>
        /// <param name="file">The file.</param>
        /// <param name="name">Its name, for messages.</param>
        /// <param name="href">The link, for messages.</param>
        /// <param name="holder">The file that holds the link, for messages.</param>
        /// <returns>The embedded file.</returns>
        /// <exception cref="ViewerException">
        ///     Thrown with code <c>corrupt-input</c>, naming both files, when the file does not start with the WebP signature
        ///     (<c>RIFF</c>, four bytes of size, <c>WEBP</c>), and with code <c>size-limit</c> when the output limit is
        ///     exceeded.
        /// </exception>
        private EmbeddedLink EmbedWebP(FileReference file, string name, string href, string holder)
        {
            var content = file.Content;
            Linked(holder, href, name, null, () =>
            {
                if (!IsWebP(content.Span))
                {
                    throw new InvalidDataException("it does not start with the WebP signature");
                }

                return true;
            });
            return new EmbeddedLink(MakeDataUri(content.Span, WebPMediaType), WebPFormat, WebPMediaType, content.Length);
        }

        /// <summary>
        ///     Embeds a BMP, TIFF, or JPEG 2000 file as a PNG picture of its first picture at its own size, because SVG
        ///     readers seldom draw those formats.
        /// </summary>
        /// <param name="file">The file.</param>
        /// <param name="kind">Its kind.</param>
        /// <param name="name">Its name, for messages.</param>
        /// <param name="href">The link, for messages.</param>
        /// <param name="holder">The file that holds the link, for messages.</param>
        /// <param name="origin">The names of the embedded files that hold the link, for a note.</param>
        /// <returns>The embedded picture, or <see langword="null"/> when it does not fit in the pixel budget (a note says so).</returns>
        /// <exception cref="ViewerException">
        ///     Thrown with the codes of <c>canvasnet render</c>, naming both files, when the file cannot be decoded, and with
        ///     code <c>size-limit</c> when the output limit is exceeded.
        /// </exception>
        private EmbeddedLink? EmbedAsPng(FileReference file, SourceKind kind, string name, string href, string holder, IReadOnlyList<string> origin)
        {
            // The declared size is checked against the budget before anything is decoded
            var input = SourceLoader.SourceInput.FromMemory(file.Content, name, file.Directory);
            if (!TryCharge(input, kind, name, href, holder, origin))
            {
                return null;
            }

            // The first picture at its own size: no resampling, no change of orientation
            var png = Linked(holder, href, name, kind, () =>
            {
                using var surface = SourceLoader.DecodeRaster(input, kind);
                using var buffer = new MemoryStream();
                PngCodec.Save(surface, buffer);
                return buffer.ToArray();
            });
            return new EmbeddedLink(MakeDataUri(png, "image/png"), kind.ToFormatName(), "image/png", png.Length);
        }

        /// <summary>
        ///     Charges the size a raster file declares in its header to the pixel budget, before anything is decoded, or notes
        ///     that it does not fit.
        /// </summary>
        /// <param name="input">The bytes of the file.</param>
        /// <param name="kind">Its kind.</param>
        /// <param name="name">Its name, for messages.</param>
        /// <param name="href">The link, for messages.</param>
        /// <param name="holder">The file that holds the link, for messages.</param>
        /// <param name="origin">The names of the embedded files that hold the link, for a note.</param>
        /// <returns>
        ///     <see langword="true"/> when the picture fits and was charged; <see langword="false"/> when it does not, with the
        ///     note <c>svg-image-too-large</c> in the words of the resolver.
        /// </returns>
        /// <exception cref="ViewerException">Thrown with the codes of <c>canvasnet render</c>, naming both files, when the header is malformed.</exception>
        private bool TryCharge(SourceLoader.SourceInput input, SourceKind kind, string name, string href, string holder, IReadOnlyList<string> origin)
        {
            var (width, height) = Linked(holder, href, name, kind, () => SourceLoader.ReadDeclaredRasterSize(input, kind));
            var pixels = (long)Math.Max(0, width) * Math.Max(0, height);
            if (width > Surface.MaxDimension || height > Surface.MaxDimension || pixels > _remainingPixels)
            {
                _sourceNotes.Add(
                    new ImageSourceDiagnostic(
                        "svg",
                        ImageDiagnosticSeverity.Warning,
                        FolderImageResolver.TooLargeCode,
                        $"image '{href}' was not drawn: it needs {pixels} pixels but only {_remainingPixels} of the budget of {_limits.MaxDecodedPixels} pixels remain")
                    {
                        Origin = origin
                    });
                return false;
            }

            _remainingPixels -= pixels;
            return true;
        }

        /// <summary>
        ///     Embeds an SVG file as a copy whose own local links are embedded the same way, so that it needs no other file.
        /// </summary>
        /// <param name="file">The file.</param>
        /// <param name="name">Its name, relative to the folder of the drawing.</param>
        /// <param name="href">The link, for messages.</param>
        /// <param name="holder">The file that holds the link, for messages.</param>
        /// <param name="chain">The identities of the files from the drawing down to this file.</param>
        /// <param name="depth">The depth of the link to this file.</param>
        /// <param name="origin">The names of the embedded files that hold the link to this file.</param>
        /// <returns>The embedded copy.</returns>
        /// <exception cref="ViewerException">
        ///     Thrown with code <c>corrupt-input</c> or <c>unsupported-feature</c>, naming both files, when the file is not
        ///     a well-formed UTF-8 drawing, with the codes of <c>canvasnet render</c> for a broken file it links, and with
        ///     code <c>size-limit</c> when the output limit is exceeded.
        /// </exception>
        /// <remarks>
        ///     Every byte of the file is kept but the values of the links that are embedded; nothing is rebased, because the
        ///     copy has no folder. A link to a file only CanvasNet draws stays as written; it is reported as not drawn when the
        ///     resolver never drew it in this file (the SVG file was hidden, or the link is hidden in it).
        /// </remarks>
        private EmbeddedLink EmbedSvg(FileReference file, string name, string href, string holder, IReadOnlyList<string> chain, int depth, IReadOnlyList<string> origin)
        {
            // The file is read into the typed model by the rules of the drawing itself
            var drawing = Linked(holder, href, name, SourceKind.Svg, () => ReadDrawing(file.Content.ToArray(), name));
            var links = FindImageLinks(drawing.Model);
            IReadOnlyList<string> inner = [.. origin, name];

            // Each local link is embedded once; its occurrences all get the same URI
            var uris = new Dictionary<string, string>(StringComparer.Ordinal);
            var done = new Dictionary<string, EmbeddedLink?>(StringComparer.Ordinal);
            foreach (var linked in links.Select(link => link.Href))
            {
                if (!IsLocalLink(linked) || IsCanvasNetOnly(SourceLoader.SvgImages.KindOfName(linked)))
                {
                    continue;
                }

                if (!done.TryGetValue(linked, out var embedded))
                {
                    embedded = Embed(linked, file, chain, depth + 1, inner, name);
                    done[linked] = embedded;
                }

                if (embedded is not null)
                {
                    uris[linked] = embedded.DataUri;
                }
            }

            // What the model dropped while it read the file is not in the copy
            _modelNotes.AddRange(SourceLoader.SvgFlattenNotes(drawing.Model, name).Select(note => note with { Origin = inner }));

            // The links to files only CanvasNet draws that the resolver never drew in this file are reported
            var asked = _images.Resolver.Requested
                .Where(r => r.Origin.SequenceEqual(inner))
                .Select(r => r.Href)
                .ToHashSet(StringComparer.Ordinal);
            _notDrawn.AddRange(NotShown(links, asked, name, inner, $"'{name}'", "it was not drawn"));

            using var buffer = new MemoryStream();
            var copy = ReplaceLinks(drawing.Model, uris, file.Content.Length, _maxOutputBytes);
            WriteModel(copy, buffer);
            CheckSize(buffer.Length, _maxOutputBytes);
            CheckReadable(copy, buffer);
            var content = buffer.ToArray();
            return new EmbeddedLink(MakeDataUri(content, "image/svg+xml"), SourceKind.Svg.ToFormatName(), "image/svg+xml", content.LongLength);
        }
        /// <summary>
        ///     Makes a base64 data URI, counting its length against the output limit first.
        /// </summary>
        /// <param name="bytes">The bytes to embed.</param>
        /// <param name="mediaType">The media type.</param>
        /// <returns>The URI.</returns>
        /// <exception cref="ViewerException">Thrown with code <c>size-limit</c> when the URIs made so far exceed the output limit.</exception>
        private string MakeDataUri(ReadOnlySpan<byte> bytes, string mediaType)
        {
            // The size is checked before the text of the URI is made, as for the pictures the recorder keeps
            var prefix = $"data:{mediaType};base64,";
            var length = prefix.Length + (4 * ((bytes.Length + 2L) / 3));
            CheckSize(_dataBytes + length, _maxOutputBytes);
            _dataBytes += length;
            return prefix + Convert.ToBase64String(bytes);
        }

        /// <summary>
        ///     Notes a link that could not be embedded, in the words of the resolver.
        /// </summary>
        /// <param name="href">The link as written.</param>
        /// <param name="origin">The names of the embedded files that hold the link.</param>
        /// <param name="reason">Why it could not be embedded.</param>
        /// <returns>Always <see langword="null"/>: nothing is embedded.</returns>
        private EmbeddedLink? Unresolved(string href, IReadOnlyList<string> origin, string reason)
        {
            _sourceNotes.Add(
                new ImageSourceDiagnostic("svg", ImageDiagnosticSeverity.Warning, FolderImageResolver.UnresolvedCode, $"image '{href}' was not drawn: {reason}")
                {
                    Origin = origin
                });
            return null;
        }

        /// <summary>
        ///     Tells whether bytes start with the signature of a raster kind that is embedded as it is.
        /// </summary>
        /// <param name="bytes">The bytes of the file.</param>
        /// <param name="kind">The kind: PNG, JPEG, or GIF.</param>
        /// <returns><see langword="true"/> when the signature matches (<c>GIF87a</c> or <c>GIF89a</c> for a GIF).</returns>
        private static bool HasSignature(ReadOnlySpan<byte> bytes, SourceKind kind)
        {
            return kind switch
            {
                SourceKind.Png => bytes.StartsWith(PngSignature),
                SourceKind.Jpeg => bytes.StartsWith(JpegSignature),
                _ => bytes.StartsWith("GIF87a"u8) || bytes.StartsWith("GIF89a"u8)
            };
        }

        /// <summary>
        ///     Reads a linked file and gives a failure the message of a broken linked file, which names both files.
        /// </summary>
        /// <typeparam name="T">The result type.</typeparam>
        /// <param name="holder">The file that holds the link.</param>
        /// <param name="href">The link.</param>
        /// <param name="name">The name of the linked file.</param>
        /// <param name="kind">The kind of the linked file.</param>
        /// <param name="read">The read.</param>
        /// <returns>What the read returned.</returns>
        /// <exception cref="ViewerException">
        ///     Thrown with the code <c>canvasnet render</c> gives the failure (<see cref="SourceLoader.MapFailure"/>), as
        ///     <c>'holder' embeds 'href': ...</c>.
        /// </exception>
        private static T Linked<T>(string holder, string href, string name, SourceKind? kind, Func<T> read)
        {
            try
            {
                return SourceLoader.Read(name, kind, read);
            }
            catch (ViewerException ex)
            {
                throw new ViewerException(ex.Code, $"'{holder}' embeds '{href}': {ex.Message}", ex.Hint, ex)
                {
                    Location = ex.Location,
                    DetailCode = ex.DetailCode
                };
            }
        }
    }
}
