using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.Positions;

namespace DemaConsulting.CanvasNet.Viewer.Imaging;

/// <summary>
///     The recording resolver of <see cref="SvgFlattener"/>: it learns from the SVG library which links the drawing
///     shows and at what size, and draws each picture to replace.
/// </summary>
public static partial class SvgFlattener
{
    /// <summary>
    ///     The formats of the pictures every SVG reader shows: the rasters and SVG itself.
    /// </summary>
    private static readonly HashSet<string> PlainFormats = new(
        new[] { SourceKind.Png, SourceKind.Jpeg, SourceKind.Bmp, SourceKind.Tiff, SourceKind.Gif, SourceKind.Jpeg2000, SourceKind.Svg }
            .Select(kind => kind.ToFormatName()),
        StringComparer.Ordinal);

    /// <summary>
    ///     A picture that replaces a link.
    /// </summary>
    /// <param name="Format">The format of the linked file.</param>
    /// <param name="Width">The width in pixels of the picture.</param>
    /// <param name="Height">The height in pixels of the picture.</param>
    /// <param name="PngBytes">The size in bytes of the PNG picture.</param>
    /// <param name="DataUri">The <c>data:image/png;base64,...</c> URI of the picture.</param>
    internal sealed record Capture(string Format, int Width, int Height, long PngBytes, string DataUri)
    {
        /// <summary>
        ///     Gets the SVG of the picture, when it was kept as vector; <see langword="null"/> for a picture that is only a
        ///     PNG picture. A picture can have both (the elements whose placement cannot be read, and the positions of its
        ///     bindings, need the PNG picture).
        /// </summary>
        public VectorPicture? Vector { get; init; }
        /// <summary>
        ///     Gets the selector texts the position bindings of the drawing asked of this picture; empty when none did.
        /// </summary>
        public IReadOnlyCollection<string> Selectors { get; init; } = [];

        /// <summary>
        ///     Gets the positions the picture reported for <see cref="Selectors"/>, in its pixels, from the render that drew
        ///     it; <see langword="null"/> when none were asked for or its source reports none.
        /// </summary>
        public IReadOnlyList<ImagePosition>? Positions { get; init; }

        /// <summary>
        ///     Gets a value indicating whether matching positions were left out of <see cref="Positions"/> because of the cap.
        /// </summary>
        public bool PositionsTruncated { get; init; }
    }

    /// <summary>
    ///     The resolver the drawing is drawn with once: it records every link the SVG library asks for with its largest
    ///     placement, and afterwards (<see cref="DrawRecorded"/>) draws the links to replace through the resolver of
    ///     <c>canvasnet render</c>, keeping them as PNG pictures. It returns nothing to the SVG library, because the
    ///     drawing itself is not needed.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The SVG library asks for each link that is shown with the size of its placement in device pixels, through
    ///         every transform and the <c>viewBox</c> (and never for a <c>data:</c> URI or a <c>#</c> link). A link to a
    ///         file only CanvasNet draws is drawn at that size times the enlargement of the canvas; a link to an SVG
    ///         file is drawn the same way and kept only when the pictures drawn for it include such a file at any depth.
    ///         A raster or an unknown link is not drawn at all.
    ///     </para>
    ///     <para>
    ///         A link that is shown more than once is drawn once, at its largest placement (the most pixels; the first of
    ///         equal ones), so the image count and the pixel budget are charged once for it. The links are drawn in the
    ///         order the drawing first shows them. The resolver applies the file-access policy, its limits (64 pictures, 4 levels,
    ///         cycles, the pixel budget), and reports what it could not draw; the sum of the kept pictures is limited to
    ///         the output limit as they are drawn. Not thread-safe: one per flatten.
    ///     </para>
    /// </remarks>
    private sealed class Recorder : IImagePositionResolver
    {
        /// <summary>
        ///     The resolver of <c>canvasnet render</c> that draws the pictures.
        /// </summary>
        private readonly FolderImageResolver _resolver;

        /// <summary>
        ///     The factor that turns a placement on the canvas into the size to draw.
        /// </summary>
        private readonly double _enlarge;

        /// <summary>
        ///     The output limit, which the kept pictures may not exceed together.
        /// </summary>
        private readonly long _maxOutputBytes;

        /// <summary>
        ///     The kept pictures by link.
        /// </summary>
        private readonly Dictionary<string, Capture> _captures = [with(StringComparer.Ordinal)];

        /// <summary>
        ///     The links to draw, in the order the drawing first shows them, with the kind of the linked file.
        /// </summary>
        private readonly List<(string Href, SourceKind Kind)> _order = [];

        /// <summary>
        ///     The largest placement of each link to draw, as the size to draw.
        /// </summary>
        private readonly Dictionary<string, (int Width, int Height)> _largest = [with(StringComparer.Ordinal)];

        /// <summary>
        ///     Every link the SVG library asked for.
        /// </summary>
        private readonly HashSet<string> _requested = [with(StringComparer.Ordinal)];

        /// <summary>
        ///     The distinct selector texts the position bindings asked of each link, in first order, at most
        ///     <see cref="PositionSelection.MaxSelectors"/> per link.
        /// </summary>
        private readonly Dictionary<string, List<string>> _selectors = [with(StringComparer.Ordinal)];

        /// <summary>
        ///     The total length of the data URIs of the kept pictures.
        /// </summary>
        private long _dataBytes;

        /// <summary>
        ///     The sink that takes the SVG of the pictures kept as vector (the resolver's sources hand it over).
        /// </summary>
        private readonly VectorSink _sink;

        /// <summary>
        ///     Tells whether the picture of a link kept as vector is drawn as pixels too: a splice of it cannot be done.
        /// </summary>
        private readonly Func<string, SvgPictureSplicer.SpliceSize, bool> _needsPixels;

        /// <summary>
        ///     The notes of the pictures that were meant to be vector but fell back to pixels.
        /// </summary>
        private readonly List<ImageDiagnostic> _notes = [];

        /// <summary>
        ///     The links of SVG files that are drawn as pixels because the file refers to something outside itself.
        /// </summary>
        private readonly HashSet<string> _rasterFallbacks = [with(StringComparer.Ordinal)];

        /// <summary>
        ///     The text the linked models printed while the SVG files kept as vector were flattened.
        /// </summary>
        private readonly List<string> _echo = [];

        /// <summary>
        ///     The full path of the folder of the drawing, or <see langword="null"/> when the drawing is flattened in memory
        ///     and the names of the linked files are logical locations.
        /// </summary>
        private readonly string? _folder;

        /// <summary>
        ///     Whether the copy is self-contained.
        /// </summary>
        private readonly bool _selfContained;

        /// <summary>
        ///     Flattens a linked SVG file for splicing.
        /// </summary>
        private readonly Func<string, int, int, NestedOutcome> _nested;

        /// <summary>
        ///     Initializes a new instance of the <see cref="Recorder"/> class.
        /// </summary>
        /// <param name="resolver">The resolver of <c>canvasnet render</c> that draws the pictures.</param>
        /// <param name="sink">The sink the resolver's sources hand the SVG of a picture to when it is armed.</param>
        /// <param name="needsPixels">Tells whether the picture of a link is also drawn as pixels, because an element places it where a splice cannot or the copy could not hold the splice; called once the drawing has been drawn.</param>
        /// <param name="enlarge">The factor that turns a placement on the canvas into the size to draw.</param>
        /// <param name="maxOutputBytes">The output limit.</param>
        /// <param name="folder">The full path of the folder of the drawing, which the names of the linked files are relative to; <see langword="null"/> in memory, where the names are logical locations.</param>
        /// <param name="selfContained">Whether the copy is self-contained, so an SVG file the drawing shows is spliced too.</param>
        /// <param name="nested">Flattens a linked SVG file (its full path and the size of its placement) for splicing.</param>
        public Recorder(
            FolderImageResolver resolver,
            VectorSink sink,
            Func<string, SvgPictureSplicer.SpliceSize, bool> needsPixels,
            double enlarge,
            long maxOutputBytes,
            string? folder,
            bool selfContained,
            Func<string, int, int, NestedOutcome> nested)
        {
            _resolver = resolver;
            _sink = sink;
            _needsPixels = needsPixels;
            _enlarge = enlarge;
            _maxOutputBytes = maxOutputBytes;
            _folder = folder;
            _selfContained = selfContained;
            _nested = nested;
        }

        /// <summary>
        ///     Gets the notes of the pictures that were meant to be vector but fell back to pixels, in the order they were drawn.
        /// </summary>
        public IReadOnlyList<ImageDiagnostic> Notes => _notes;

        /// <summary>
        ///     Gets the text the linked models printed while the SVG files that were spliced as vector were flattened.
        /// </summary>
        public IReadOnlyList<string> Echo => _echo;

        /// <summary>
        ///     Gets every link the SVG library asked for, as it was written (trimmed).
        /// </summary>
        public IReadOnlySet<string> Requested => _requested;

        /// <summary>
        ///     Gets the kept pictures by link.
        /// </summary>
        public Dictionary<string, Capture> Captures => _captures;

        /// <summary>
        ///     Gets the total length of the data URIs of the kept pictures, from which a self-contained copy counts the
        ///     files it embeds against the output limit.
        /// </summary>
        public long DataBytes => _dataBytes;

        /// <summary>
        ///     Records a link the drawing shows, and the size of its placement when it is one to replace; nothing is drawn
        ///     yet (see <see cref="DrawRecorded"/>).
        /// </summary>
        /// <param name="href">The link, trimmed.</param>
        /// <param name="pixelWidth">The width of the placement on the canvas.</param>
        /// <param name="pixelHeight">The height of the placement on the canvas.</param>
        /// <returns>Always <see langword="null"/>: the drawing is not needed.</returns>
        public Surface? Resolve(string href, int pixelWidth, int pixelHeight)
        {
            ArgumentNullException.ThrowIfNull(href);
            _requested.Add(href);

            // Only a file only CanvasNet draws, or an SVG file that may link one, is drawn; a raster is left to the reader
            var kind = SourceLoader.SvgImages.KindOfName(href);
            if (kind is not { } known || (known != SourceKind.Svg && !IsCanvasNetOnly(known)))
            {
                return null;
            }

            // Only the largest placement of a link is kept (the first of equal ones)
            var width = Enlarge(pixelWidth);
            var height = Enlarge(pixelHeight);
            if (!_largest.TryGetValue(href, out var largest))
            {
                _order.Add((href, known));
                _largest[href] = (width, height);
            }
            else if ((long)width * height > (long)largest.Width * largest.Height)
            {
                _largest[href] = (width, height);
            }

            return null;
        }

        /// <summary>
        ///     Records a link that position bindings target, like <see cref="Resolve(string, int, int)"/>, and the selectors
        ///     they ask of it, so the picture is drawn once with its positions (see <see cref="DrawRecorded"/>).
        /// </summary>
        /// <param name="href">The link, trimmed.</param>
        /// <param name="pixelWidth">The width of the placement on the canvas.</param>
        /// <param name="pixelHeight">The height of the placement on the canvas.</param>
        /// <param name="positions">The selectors of the bindings of one <c>image</c> element.</param>
        /// <returns>Always <see langword="null"/>: the drawing is not needed.</returns>
        public ImageResolution? ResolveWithPositions(string href, int pixelWidth, int pixelHeight, PositionSelection positions)
        {
            ArgumentNullException.ThrowIfNull(positions);
            _ = Resolve(href, pixelWidth, pixelHeight);

            // The union of the selectors of every element that links it; beyond the cap a binding is left unresolved
            if (!_selectors.TryGetValue(href, out var texts))
            {
                texts = [];
                _selectors[href] = texts;
            }

            foreach (var text in positions.Selectors.Select(s => s.Text).Where(t => !texts.Contains(t, StringComparer.Ordinal)))
            {
                if (texts.Count < PositionSelection.MaxSelectors)
                {
                    texts.Add(text);
                }
            }

            return null;
        }

        /// <summary>
        ///     Draws each recorded link once, at its largest placement, in the order the drawing first showed them, and
        ///     keeps the pictures to replace.
        /// </summary>
        /// <exception cref="ImageSourceException">Thrown when a linked file is found but broken.</exception>
        /// <exception cref="ViewerException">Thrown with code <c>size-limit</c> when the kept pictures exceed the output limit.</exception>
        public void DrawRecorded()
        {
            foreach (var (href, kind) in _order)
            {
                var (width, height) = _largest[href];
                if (IsVectorKind(kind))
                {
                    DrawVector(href, kind, width, height);
                }
                else
                {
                    DrawPixels(href, kind, width, height);
                }
            }
        }

        /// <summary>
        ///     Draws a link of a kind that can be written as SVG, and keeps its SVG; also draws its pixels when a binding asks
        ///     for the positions in them, when an element places it where a splice cannot, or when its SVG cannot be placed.
        /// </summary>
        /// <param name="href">The link.</param>
        /// <param name="kind">The kind of the linked file.</param>
        /// <param name="width">The width to draw.</param>
        /// <param name="height">The height to draw.</param>
        /// <exception cref="ImageSourceException">Thrown when a linked file is found but broken.</exception>
        /// <exception cref="ViewerException">Thrown with code <c>size-limit</c> when the kept pictures exceed the output limit.</exception>
        private void DrawVector(string href, SourceKind kind, int width, int height)
        {
            // The link is drawn through the resolver, which applies the policy, the fragment, and the limits; the source
            // that draws it writes SVG with the options of the pixels and hands it to the sink
            _sink.Arm();
            Surface? drawn;
            try
            {
                drawn = _resolver.Resolve(href, width, height);
            }
            finally
            {
                _sink.Disarm();
            }

            var picture = _sink.Take();
            using (drawn)
            {
                // A link that was not drawn was reported by the resolver
                if (drawn is null)
                {
                    return;
                }

                // A source that did not write SVG drew the pixels
                if (picture is null)
                {
                    Keep(href, kind, drawn, null, null);
                    return;
                }
            }

            var usable = true;
            try
            {
                SvgPictureSplicer.Validate(picture.Document);
            }
            catch (SpliceException ex)
            {
                usable = false;
                _notes.Add(FallbackNote(href, ex.Message, "it was embedded as a PNG picture"));
            }

            if (usable)
            {
                KeepVector(href, kind, picture);
            }

            if (!usable || _selectors.GetValueOrDefault(href) is { Count: > 0 } || _needsPixels(href, SvgPictureSplicer.Measure(picture.Document)))
            {
                DrawPixels(href, kind, width, height);
            }
        }

        /// <summary>
        ///     Draws a link as pixels, at its largest placement, and keeps the PNG picture of it.
        /// </summary>
        /// <param name="href">The link.</param>
        /// <param name="kind">The kind of the linked file.</param>
        /// <param name="width">The width to draw.</param>
        /// <param name="height">The height to draw.</param>
        /// <exception cref="ImageSourceException">Thrown when a linked file is found but broken.</exception>
        /// <exception cref="ViewerException">Thrown with code <c>size-limit</c> when the kept pictures exceed the output limit.</exception>
        private void DrawPixels(string href, SourceKind kind, int width, int height)
        {
            // The resolver lists what it drew, nested pictures before the one that embeds them
            // A link that bindings target is drawn once with its positions, so they describe the very picture kept
            var before = _resolver.Embedded.Count;
            var texts = _selectors.GetValueOrDefault(href);
            var resolution = texts is { Count: > 0 }
                ? _resolver.ResolveWithPositions(href, width, height, PositionSelection.Parse(texts))
                : null;
            using var surface = texts is { Count: > 0 } ? resolution?.Surface : _resolver.Resolve(href, width, height);
            if (surface is null)
            {
                return;
            }

            // An SVG file is kept only when it links a file only CanvasNet draws at any depth, or, in a self-contained copy,
            // always; it is spliced as vector after its own links were flattened, and kept as a PNG picture when it cannot be
            var composite = _resolver.Embedded.Skip(before).Any(e => e.Depth > 0 && !PlainFormats.Contains(e.Format));
            if (kind == SourceKind.Svg)
            {
                if ((composite || _selfContained) && KeepNested(href, composite, width, height))
                {
                    // A file that is spliced as vector is also kept as pixels when the copy could not hold the splice
                    if (_captures[href].Vector is { } spliced && _needsPixels(href, SvgPictureSplicer.Measure(spliced.Document)))
                    {
                        Keep(href, kind, surface, texts, resolution);
                    }

                    return;
                }

                if (!composite && !_rasterFallbacks.Contains(href))
                {
                    return;
                }
            }

            Keep(href, kind, surface, texts, resolution);
        }

        /// <summary>
        ///     Flattens a linked SVG file and keeps the result as the vector picture of its link.
        /// </summary>
        /// <param name="href">The link.</param>
        /// <param name="composite">Whether the file links a file only CanvasNet draws (so, if it cannot be spliced, it is kept as a PNG picture).</param>
        /// <param name="width">The width of the placement to draw it at.</param>
        /// <param name="height">The height of the placement to draw it at.</param>
        /// <returns><see langword="true"/> when the picture was kept as vector; otherwise a note says why not.</returns>
        /// <exception cref="ViewerException">Thrown with code <c>size-limit</c> when the kept pictures exceed the output limit.</exception>
        private bool KeepNested(string href, bool composite, int width, int height)
        {
            // The resolver named the file it drew, relative to the folder of the drawing
            var name = _resolver.Requested.LastOrDefault(r => r.Origin.Count == 0 && r.Href == href && r.Name is not null)?.Name;
            if (name is null)
            {
                return false;
            }

            // The name is relative to the folder of the drawing by contract (RequestedImage.Name), so it is joined to it: a
            // rooted name is never given by the resolver, and one that was would stay below the folder instead of replacing it
            var outcome = _nested(_folder is null ? name : Path.Join(_folder, name), width, height);

            // The notes of the flatten of the file are added, with the file in front of their origin
            _notes.AddRange(outcome.Notes.Select(note => note with { Origin = [name, .. note.Origin] }));

            _echo.AddRange(outcome.Echo);
            if (outcome.Picture is null)
            {
                if (!outcome.Reported)
                {
                    _notes.Add(FallbackNote(href, outcome.Failure ?? "the file cannot be flattened", composite ? "it was embedded as a PNG picture" : "it is embedded as a data: URI"));
                }

                return false;
            }

            // A file that refers to something outside itself is not spliced: what it names would be loaded from the copy
            try
            {
                SvgPictureSplicer.CheckSelfContained(outcome.Picture.Document);
            }
            catch (SpliceException ex)
            {
                _notes.Add(FallbackNote(href, ex.Message, "it was embedded as a PNG picture"));
                _rasterFallbacks.Add(href);
                return false;
            }

            KeepVector(href, SourceKind.Svg, outcome.Picture);
            return true;
        }

        /// <summary>
        ///     Keeps the SVG of a picture, counting its length against the output limit.
        /// </summary>
        /// <param name="href">The link.</param>
        /// <param name="kind">The kind of the linked file.</param>
        /// <param name="picture">The picture.</param>
        /// <exception cref="ViewerException">Thrown with code <c>size-limit</c> when the kept pictures exceed the output limit.</exception>
        private void KeepVector(string href, SourceKind kind, VectorPicture picture)
        {
            var length = picture.Bytes;
            CheckSize(_dataBytes + length, _maxOutputBytes);
            _dataBytes += length;
            var capture = _captures.TryGetValue(href, out var prior)
                ? prior
                : new Capture(kind.ToFormatName(), picture.Width, picture.Height, 0, string.Empty);
            _captures[href] = capture with { Vector = picture };
        }

        /// <summary>
        ///     Turns a placement size on the canvas into the size to draw.
        /// </summary>
        /// <param name="pixels">The placement size on the canvas.</param>
        /// <returns>The size to draw, from 1 to <see cref="Surface.MaxDimension"/>.</returns>
        private int Enlarge(int pixels)
        {
            // A tolerance keeps a whole number of pixels up to rounding noise from gaining a pixel, as in the SVG library
            return (int)Math.Clamp(Math.Ceiling((pixels * _enlarge) - 1e-3), 1, Surface.MaxDimension);
        }

        /// <summary>
        ///     Keeps a picture as a PNG data URI.
        /// </summary>
        /// <param name="href">The link.</param>
        /// <param name="kind">The kind of the linked file.</param>
        /// <param name="surface">The picture.</param>
        /// <param name="selectors">The selector texts the bindings asked of it, or <see langword="null"/> for none.</param>
        /// <param name="resolution">What the resolver returned with the positions, or <see langword="null"/> when none were asked for.</param>
        /// <exception cref="ViewerException">Thrown with code <c>size-limit</c> when the kept pictures exceed the output limit.</exception>
        private void Keep(string href, SourceKind kind, Surface surface, List<string>? selectors, ImageResolution? resolution)
        {
            using var png = new MemoryStream();
            PngCodec.Save(surface, png);

            // The size is checked before the text of the URI is made
            var length = DataUriPrefix.Length + (4 * ((png.Length + 2) / 3));
            CheckSize(_dataBytes + length, _maxOutputBytes);
            _dataBytes += length;

            var dataUri = DataUriPrefix + Convert.ToBase64String(png.GetBuffer(), 0, (int)png.Length);
            _captures[href] = new Capture(kind.ToFormatName(), surface.Width, surface.Height, png.Length, dataUri)
            {
                Selectors = selectors ?? [],
                Positions = resolution?.Positions,
                PositionsTruncated = resolution?.PositionsTruncated ?? false,
                Vector = _captures.GetValueOrDefault(href)?.Vector
            };
        }
    }

    /// <summary>
    ///     The resolver of the binding pass of <see cref="SvgFlattener"/>: it serves each captured picture as a blank surface
    ///     of the size of the capture with the positions the capture recorded, so the SVG library maps every binding
    ///     through the placement of its own <c>image</c> element exactly as an SVG reader will place the PNG picture.
    /// </summary>
    /// <remarks>
    ///     Nothing is drawn or evaluated again: the positions are those of the render that produced the PNG picture. A
    ///     link that is not captured is not drawn (<see langword="null"/>), except that a link to a picture whose source
    ///     never reports positions (a raster or an SVG file) gets a one-pixel surface without positions, so its bindings
    ///     are reported as unsupported, as <c>canvasnet render</c> reports them. Not thread-safe: one per flatten.
    /// </remarks>
    private sealed class CaptureResolver : IImagePositionResolver
    {
        /// <summary>
        ///     The recorder whose captures are served.
        /// </summary>
        private readonly Recorder _recorder;

        /// <summary>
        ///     Initializes a new instance of the <see cref="CaptureResolver"/> class.
        /// </summary>
        /// <param name="recorder">The recorder whose captures are served.</param>
        public CaptureResolver(Recorder recorder)
        {
            _recorder = recorder;
        }

        /// <summary>
        ///     Draws nothing: only the pictures bindings target are needed in the binding pass.
        /// </summary>
        /// <param name="href">The link.</param>
        /// <param name="pixelWidth">The width of the placement.</param>
        /// <param name="pixelHeight">The height of the placement.</param>
        /// <returns>Always <see langword="null"/>.</returns>
        public Surface? Resolve(string href, int pixelWidth, int pixelHeight)
        {
            return null;
        }

        /// <summary>
        ///     Serves a captured picture as a blank surface of its size with its recorded positions.
        /// </summary>
        /// <param name="href">The link, trimmed.</param>
        /// <param name="pixelWidth">The width of the placement on the canvas (not used: the capture has its own size).</param>
        /// <param name="pixelHeight">The height of the placement on the canvas (not used).</param>
        /// <param name="positions">The selectors of the bindings of one <c>image</c> element.</param>
        /// <returns>
        ///     The blank surface and the recorded positions; <see langword="null"/> when the link was not captured or the
        ///     capture was not asked for every selector (the bindings are then unavailable).
        /// </returns>
        public ImageResolution? ResolveWithPositions(string href, int pixelWidth, int pixelHeight, PositionSelection positions)
        {
            ArgumentNullException.ThrowIfNull(positions);
            if (!_recorder.Captures.TryGetValue(href, out var capture))
            {
                var kind = SourceLoader.SvgImages.KindOfName(href);
                return kind is { } known && !IsCanvasNetOnly(known) ? new ImageResolution(new Surface(1, 1)) : null;
            }

            if (!positions.Selectors.All(s => capture.Selectors.Contains(s.Text, StringComparer.Ordinal)))
            {
                return null;
            }

            return new ImageResolution(new Surface(capture.Width, capture.Height))
            {
                Positions = capture.Positions,
                PositionsTruncated = capture.PositionsTruncated
            };
        }
    }
}
