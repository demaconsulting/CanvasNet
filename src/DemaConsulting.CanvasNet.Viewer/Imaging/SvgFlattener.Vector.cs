using System.Globalization;
using System.Text;
using System.Xml;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.Packaging;
using DemaConsulting.CanvasNet.Svg.Serialization;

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
    ///     The attributes of an <c>image</c> element that are not carried over to the group that replaces it: they place
    ///     the picture, which the splice does, or only matter to an image.
    /// </summary>
    private static readonly HashSet<string> NotCarried = new(StringComparer.Ordinal)
    {
        "x", "y", "width", "height", "preserveAspectRatio", "image-rendering", "crossorigin", "decoding", "referrerpolicy"
    };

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
    ///     How an <c>image</c> element places its picture: the box, the aspect ratio, and the group that replaces it.
    /// </summary>
    /// <param name="Box">The box in user units.</param>
    /// <param name="Aspect">The <c>preserveAspectRatio</c> of the element, or <see langword="null"/>.</param>
    /// <param name="Host">The group that replaces the element.</param>
    internal sealed record Placement(SpliceBox Box, string? Aspect, SpliceHost Host);

    /// <summary>
    ///     Reads the placement of an <c>image</c> element from its start tag.
    /// </summary>
    /// <param name="element">The text of the element, from its <c>&lt;</c> (the end of the text is not read).</param>
    /// <param name="location">Where the element is in the drawing.</param>
    /// <returns>
    ///     The placement, or <see langword="null"/> when the element does not give its box as numbers: a missing or zero
    ///     <c>width</c> or <c>height</c>, a percentage, a length relative to the font, or a start tag this reader does not
    ///     understand. The lengths <c>x</c>, <c>y</c>, <c>width</c>, and <c>height</c> may have the absolute units of CSS.
    /// </returns>
    internal static Placement? ReadPlacement(string element, ImageElement location)
    {
        // name (S attribute)* S? /? >
        var index = 1;
        while (index < element.Length && !IsXmlSpace(element[index]) && element[index] is not ('/' or '>'))
        {
            index++;
        }

        var name = element[1..index];
        var attributes = new List<(string Name, string Value, char Quote)>();
        while (true)
        {
            while (index < element.Length && IsXmlSpace(element[index]))
            {
                index++;
            }

            if (index >= element.Length)
            {
                return null;
            }

            if (element[index] is '>' or '/')
            {
                break;
            }

            var nameStart = index;
            while (index < element.Length && !IsXmlSpace(element[index]) && element[index] != '=')
            {
                index++;
            }

            var attribute = element[nameStart..index];
            while (index < element.Length && IsXmlSpace(element[index]))
            {
                index++;
            }

            if (index >= element.Length || element[index] != '=')
            {
                return null;
            }

            index++;
            while (index < element.Length && IsXmlSpace(element[index]))
            {
                index++;
            }

            if (index >= element.Length || element[index] is not ('"' or '\''))
            {
                return null;
            }

            var quote = element[index];
            var close = element.IndexOf(quote, index + 1);
            if (close < 0)
            {
                return null;
            }

            attributes.Add((attribute, element[(index + 1)..close], quote));
            index = close + 1;
        }

        // The box: x and y default to zero, the size must be given and positive
        string? Find(string attribute) => attributes.Find(a => a.Name == attribute).Value;
        double x = 0, y = 0;
        if ((Find("x") is { } xText && !SvgPictureSplicer.TryParseLength(xText, out x))
            || (Find("y") is { } yText && !SvgPictureSplicer.TryParseLength(yText, out y)))
        {
            return null;
        }

        if (Find("width") is not { } widthText || !SvgPictureSplicer.TryParseLength(widthText, out var width)
            || Find("height") is not { } heightText || !SvgPictureSplicer.TryParseLength(heightText, out var height)
            || !(width > 0) || !(height > 0))
        {
            return null;
        }

        // The group carries over what is not about the picture itself, as written; the default namespace declaration of the
        // element is not carried when the group declares the SVG one (the unprefixed elements of the picture are SVG)
        var declareDefault = location.Prefixed || !location.InSvgNamespace;
        var carried = new StringBuilder();
        foreach (var (attribute, value, quote) in attributes)
        {
            var isHref = attribute == "href" || attribute.EndsWith(":href", StringComparison.Ordinal);
            if (!isHref && !NotCarried.Contains(attribute) && !(declareDefault && attribute == "xmlns"))
            {
                carried.Append(' ').Append(attribute).Append('=').Append(quote).Append(value).Append(quote);
            }
        }

        var prefix = name.IndexOf(':', StringComparison.Ordinal) is var colon and >= 0 ? name[..(colon + 1)] : string.Empty;
        return new Placement(
            new SpliceBox(x, y, width, height),
            Find("preserveAspectRatio"),
            new SpliceHost(prefix + "g", carried.ToString(), declareDefault));
    }

    /// <summary>
    ///     Tells whether a character is XML white space.
    /// </summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> for a space, a tab, a carriage return, and a line feed.</returns>
    private static bool IsXmlSpace(char c) => c is ' ' or '\t' or '\r' or '\n';

    /// <summary>
    ///     Gets the text of an <c>image</c> element with the edits that fall inside it applied (the baked position bindings
    ///     of the element itself), so its box is read after they changed it.
    /// </summary>
    /// <param name="text">The text of the drawing.</param>
    /// <param name="element">Where the element is.</param>
    /// <param name="edits">The edits of the drawing; those inside the element are applied.</param>
    /// <returns>The text of the element.</returns>
    private static string ElementText(string text, ImageElement element, IReadOnlyList<Splice> edits)
    {
        var inside = edits.Where(e => e.Start >= element.Start && e.Start + e.Length <= element.End).OrderBy(e => e.Start).ToList();
        if (inside.Count == 0)
        {
            return text[element.Start..element.End];
        }

        var builder = new StringBuilder();
        var copied = element.Start;
        foreach (var edit in inside)
        {
            if (edit.Start < copied)
            {
                continue;
            }

            builder.Append(text, copied, edit.Start - copied).Append(edit.Value);
            copied = edit.Start + edit.Length;
        }

        builder.Append(text, copied, element.End - copied);
        return builder.ToString();
    }

    /// <summary>
    ///     The ids of a drawing as an XML reader reads them (an entity or a character reference decoded), found once for each
    ///     drawing.
    /// </summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SvgText, HostIds> HostIdCache = new();

    /// <summary>
    ///     The effective ids of a drawing.
    /// </summary>
    /// <param name="Ids">The ids, or <see langword="null"/> when the drawing could not be read as XML.</param>
    private sealed record HostIds(string[]? Ids);

    /// <summary>
    ///     Reads the effective ids of a drawing: the values of its <c>id</c> and <c>xml:id</c> attributes after the XML reader
    ///     decoded entity and character references, so <c>cnv&amp;#49;-x</c> is <c>cnv1-x</c>.
    /// </summary>
    /// <param name="text">The text of the drawing.</param>
    /// <returns>The ids, or <see langword="null"/> when the text is not well-formed XML.</returns>
    private static string[]? ReadHostIds(string text)
    {
        try
        {
            var ids = new List<string>();
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text), false);
            using var reader = SafeXml.CreateReader(stream, MaxInputCharacters * 2);
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                for (var more = reader.MoveToFirstAttribute(); more; more = reader.MoveToNextAttribute())
                {
                    if (reader.LocalName == "id" && (reader.NamespaceURI.Length == 0 || reader.NamespaceURI == "http://www.w3.org/XML/1998/namespace"))
                    {
                        ids.Add(reader.Value);
                    }
                }

                reader.MoveToElement();
            }

            return [.. ids];
        }
        catch (Exception ex) when (ex is XmlException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    ///     Chooses the id prefix of the next spliced picture: one that no id of the drawing starts with.
    /// </summary>
    /// <param name="document">The drawing.</param>
    /// <param name="counter">The number of the last prefix used; advanced.</param>
    /// <returns>A prefix such as <c>cnv1-</c> that no effective id of the drawing starts with, so no id of the drawing can collide with an id of the picture.</returns>
    private static string NextIdPrefix(SvgText document, ref int counter)
    {
        var ids = HostIdCache.GetValue(document, d => new HostIds(ReadHostIds(d.Text))).Ids;
        while (true)
        {
            counter++;
            var prefix = string.Create(CultureInfo.InvariantCulture, $"cnv{counter}-");

            // A drawing that cannot be read as XML is checked as text
            var collides = ids is null
                ? document.Text.Contains(prefix, StringComparison.Ordinal)
                : Array.Exists(ids, id => id.StartsWith(prefix, StringComparison.Ordinal));
            if (!collides)
            {
                return prefix;
            }
        }
    }

    /// <summary>
    ///     Builds the group that replaces an <c>image</c> element with the SVG of its picture.
    /// </summary>
    /// <param name="document">The drawing.</param>
    /// <param name="link">The link of the element.</param>
    /// <param name="picture">The picture.</param>
    /// <param name="edits">The other edits of the drawing, of which those inside the element are applied first.</param>
    /// <param name="counter">The number of the last id prefix used; advanced.</param>
    /// <param name="failure">Why the element cannot be replaced, when it cannot.</param>
    /// <returns>The text of the group, or <see langword="null"/> when the element has no usable box or the picture cannot be placed.</returns>
    private static string? TrySplice(SvgText document, ImageLink link, VectorPicture picture, IReadOnlyList<Splice> edits, ref int counter, out string? failure)
    {
        failure = null;
        if (link.Element is not { } element)
        {
            failure = "the element could not be located in the text of the drawing";
            return null;
        }

        var placement = ReadPlacement(ElementText(document.Text, element, edits), element);
        if (placement is null)
        {
            failure = "the element does not give its x, y, width, and height as absolute numbers";
            return null;
        }

        try
        {
            return SvgPictureSplicer.Splice(picture.Svg, placement.Box, placement.Aspect, NextIdPrefix(document, ref counter), placement.Host,
                SvgPictureSplicer.FindHostProperties(document.Text));
        }
        catch (SpliceException ex)
        {
            failure = ex.Message;
            return null;
        }
    }

    /// <summary>
    ///     Finds the links that at least one <c>image</c> element places in a way a splice cannot read, so their pictures are
    ///     also drawn as pixels.
    /// </summary>
    /// <param name="document">The drawing.</param>
    /// <param name="links">The links of the drawing.</param>
    /// <returns>The links, as written.</returns>
    private static HashSet<string> UnplaceableLinks(SvgText document, List<ImageLink> links)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        foreach (var link in links)
        {
            if (link.Element is not { } element || ReadPlacement(document.Text[element.Start..element.End], element) is null)
            {
                result.Add(link.Href);
            }
        }

        return result;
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
    ///     it is part of the drawing), and the result is read into the typed SVG model and written back, which drops what the
    ///     model does not carry (scripts, event handlers, and the like).
    /// </summary>
    /// <param name="path">The full path of the SVG file.</param>
    /// <param name="width">The width in pixels of its largest placement.</param>
    /// <param name="height">The height in pixels of its largest placement.</param>
    /// <param name="request">The request of the drawing that links it.</param>
    /// <param name="context">The chain of files it is linked through.</param>
    /// <returns>The picture, or the reason the file is not spliced (the drawing then keeps today's embedding of it).</returns>
    /// <remarks>
    ///     The file is flattened at the scale of its placement, so the pictures it links that cannot be vector are as sharp
    ///     as they would be in the placement. A file that is found but broken, a cycle, a chain deeper than the resolver
    ///     allows, and more than the resolver's number of files are reasons not to splice, not errors: the embedding of
    ///     today then reports them as <c>canvasnet render</c> does.
    /// </remarks>
    private static NestedOutcome FlattenNested(string path, int width, int height, FlattenRequest request, NestedContext context)
    {
        FolderImageResolverOptions limits = new();
        var full = Path.GetFullPath(path);
        var comparer = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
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
            var info = SourceLoader.Probe(full, request.FileAccess);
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
            var run = Run(info, nestedRequest, new NestedContext(context.Depth + 1, [.. context.Chain, full], context.Counter));
            var text = run.Text?.Text ?? ReadDocument(full).Text;

            // The typed model drops what a picture may not carry; under --strict that loss is an error, as it is for render
            var model = SvgReader.Read(text);
            var notes = SourceLoader.SvgModelNotes(model.Diagnostics);
            if (request.Strict && notes.Count > 0)
            {
                return Failed($"writing it as SVG would drop {notes.Count} thing{(notes.Count == 1 ? string.Empty : "s")}: {notes[0].Message}", false);
            }

            // The notes the resolver gave while it drew the file (the links that were not found, or are over a limit, at any
            // depth) and the links it never showed are the notes of the drawing that links the file; what the flatten of the
            // file adds are the findings of the typed model and the pictures that were not kept as vector
            var svg = SvgWriter.WriteToString(model);
            SvgPictureSplicer.Validate(svg);
            var fallbacks = run.Result.Diagnostics.Where(note => note.Code == VectorFallbackCode);
            return new NestedOutcome(new VectorPicture(svg, width, height, SourceKind.Svg.ToFormatName()), [.. notes, .. fallbacks], run.Result.Echo, null);
        }
        catch (ViewerException ex)
        {
            return Failed(ex.Message, true);
        }
        catch (Exception ex) when (ex is InvalidDataException or FormatException or XmlException)
        {
            return Failed(ex.Message, false);
        }

        static NestedOutcome Failed(string reason, bool reported) => new(null, [], [], reason, reported);
    }
}
