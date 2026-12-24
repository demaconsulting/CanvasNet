using System.Globalization;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Files;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.FileScope;

namespace DemaConsulting.CanvasNet.Viewer.Imaging;

/// <summary>
///     The picture entry of <see cref="SourceLoader"/> for a source that is rendered from memory: the mapper that turns the
///     fragment and the Pandoc attributes of a caller into one set of options, and the render of a source that can be
///     written as SVG into SVG text.
/// </summary>
/// <remarks>
///     <para>
///         <b>One mapper.</b> <see cref="ViewerRenderOptions.Attributes"/> and the brace form of
///         <see cref="ViewerRenderOptions.Fragment"/> (<c>{page=2 view=front define-width=20}</c>) are mapped by
///         <see cref="ResolvePictureSettings(ViewerRenderOptions)"/>: <c>page</c>, <c>slide</c>, <c>view</c>,
///         <c>azimuth</c>, <c>elevation</c>, <c>projection</c>, <c>theme</c>, <c>display</c>, <c>define-NAME</c> (as
///         <c>def.NAME</c>) and <c>param-NAME</c> (as <c>param.NAME</c>) become the text of a fragment, which is then read
///         by <see cref="ImageFragment.Parse(string?)"/> and the per-format readers of a link
///         (<see cref="InputSelection.Create(string, string, string, SourceInfo)"/>), so there is one grammar and one set of
///         values for a link, an input, and a caller's attributes; <c>dpi</c>, <c>scale</c>, <c>size</c> and
///         <c>background</c> set the typed options. A <c>#</c> fragment is never re-interpreted: its text is passed on as
///         written, after the attributes, so it wins.
///     </para>
///     <para>
///         <b>Precedence</b> (lowest to highest): the typed options, then the attributes, then the fragment. An attribute
///         that sets <c>scale</c> replaces a typed width and height, and one that sets <c>size</c> replaces a typed scale.
///     </para>
/// </remarks>
public static partial class SourceLoader
{
    /// <summary>
    ///     The most attributes the brace form of a fragment may hold.
    /// </summary>
    private const int MaxBraceAttributes = 64;

    /// <summary>
    ///     The fragment parameter names that an attribute passes on as they are.
    /// </summary>
    private static readonly HashSet<string> FragmentAttributeNames = new(StringComparer.Ordinal)
    {
        "page",
        "slide",
        "view",
        "azimuth",
        "elevation",
        "projection",
        "theme",
        "display",
    };

    /// <summary>
    ///     The options of a picture after the attributes and the fragment of the caller were mapped.
    /// </summary>
    /// <param name="Options">The render options, with the typed members that the attributes set.</param>
    /// <param name="Fragment">The text of the fragment to apply against the kind of the file (without a <c>#</c>); empty for none.</param>
    /// <param name="Notes">The warnings about attributes that are not used.</param>
    internal sealed record PictureSettings(ViewerRenderOptions Options, string Fragment, IReadOnlyList<ImageDiagnostic> Notes);

    /// <summary>
    ///     Maps the attributes and the fragment of the caller onto one set of options.
    /// </summary>
    /// <param name="options">The render options of the caller.</param>
    /// <returns>The effective options, the fragment text for the kind of the file, and the warnings.</returns>
    /// <exception cref="ViewerException">
    ///     Thrown with code <c>image-fragment-invalid</c> for a brace fragment that is not closed, and with code
    ///     <c>usage-error</c> for an attribute value that cannot be used or for <c>size</c> together with <c>scale</c>.
    /// </exception>
    internal static PictureSettings ResolvePictureSettings(ViewerRenderOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var notes = new List<ImageDiagnostic>();

        // The brace form is a list of attributes that wins over the caller's list; a '#' form is the text of a fragment
        var attributes = new List<KeyValuePair<string, string>>(options.Attributes ?? []);
        var hash = string.Empty;
        var written = options.Fragment?.Trim() ?? string.Empty;
        if (written.StartsWith('{'))
        {
            attributes.AddRange(ParseBraceAttributes(written));
        }
        else
        {
            hash = written.StartsWith('#') ? written[1..] : written;
        }

        // One entry per name, the last one winning, in the order the names first appeared
        var ordered = new List<(string Name, string Value)>();
        foreach (var attribute in attributes)
        {
            var name = CanonicalAttributeName(attribute.Key);
            var value = attribute.Value ?? string.Empty;
            var index = ordered.FindIndex(entry => entry.Name == name);
            if (index >= 0)
            {
                ordered[index] = (name, value);
            }
            else
            {
                ordered.Add((name, value));
            }
        }

        var effective = options;
        var parts = new List<(string Name, string Value)>();
        var scaleGiven = false;
        var sizeGiven = false;
        foreach (var (name, value) in ordered)
        {
            if (FragmentAttributeNames.Contains(name) || name.StartsWith("def.", StringComparison.Ordinal) || name.StartsWith("param.", StringComparison.Ordinal))
            {
                parts.Add((name, value));
                continue;
            }

            switch (name)
            {
                case "dpi":
                    effective = effective with { Dpi = ParseAttributeNumber(name, value) };
                    break;
                case "scale":
                    scaleGiven = true;
                    effective = effective with { Scale = ParseAttributeNumber(name, value), Width = null, Height = null };
                    break;
                case "size":
                    sizeGiven = true;
                    var (width, height) = ParseAttributeSize(value);
                    effective = effective with { Width = width, Height = height, Scale = null };
                    break;
                case "background":
                    effective = effective with { Background = ParseAttributeColor(value) };
                    break;
                default:
                    notes.Add(new ImageDiagnostic(
                        "image",
                        "warning",
                        FolderImageResolver.FragmentUnknownParameterCode,
                        $"the attribute '{ShowAttribute(name)}' is not used for a picture"));
                    break;
            }
        }

        if (scaleGiven && sizeGiven)
        {
            throw new ViewerException(
                ErrorCodes.UsageError,
                "The attributes 'size' and 'scale' cannot be given together.",
                "Give either a size in pixels (size=WxH) or a factor of the natural size (scale=N).");
        }

        // A parameter the '#' fragment sets itself is dropped from the attributes, so it is not reported as a duplicate and the
        // fragment wins
        if (hash.Length > 0)
        {
            var set = ImageFragment.Parse(hash).Parameters.Select(parameter => parameter.Name.ToLowerInvariant()).ToHashSet(StringComparer.Ordinal);
            parts.RemoveAll(part => set.Contains(part.Name));
        }

        var text = string.Join('&', parts.Select(part => Uri.EscapeDataString(part.Name) + "=" + Uri.EscapeDataString(part.Value)));
        if (hash.Length > 0)
        {
            text = text.Length == 0 ? hash : text + "&" + hash;
        }

        return new PictureSettings(effective, text, notes);
    }

    /// <summary>
    ///     Maps an attribute name onto the name of the fragment parameter or of the typed option it sets.
    /// </summary>
    /// <param name="name">The name as given; names are case-insensitive.</param>
    /// <returns>The lower-case name; <c>define-X</c> is <c>def.X</c> and <c>param-X</c> is <c>param.X</c>.</returns>
    private static string CanonicalAttributeName(string name)
    {
        var lower = (name ?? string.Empty).Trim().ToLowerInvariant();
        if (lower.StartsWith("define-", StringComparison.Ordinal))
        {
            return "def." + lower["define-".Length..];
        }

        return lower.StartsWith("param-", StringComparison.Ordinal) ? "param." + lower["param-".Length..] : lower;
    }

    /// <summary>
    ///     Reads the Pandoc attribute form of a fragment: <c>{page=2 view="front" define-width=20}</c>.
    /// </summary>
    /// <param name="text">The text, starting with <c>{</c>.</param>
    /// <returns>The attributes in order; a class (<c>.name</c>) and an identifier (<c>#name</c>) are skipped.</returns>
    /// <exception cref="ViewerException">Thrown with code <c>image-fragment-invalid</c> when the braces are not closed, a quote is not closed, or there are too many attributes.</exception>
    private static List<KeyValuePair<string, string>> ParseBraceAttributes(string text)
    {
        if (!text.EndsWith('}'))
        {
            throw BraceFragmentInvalid("the closing brace is missing");
        }

        var body = text[1..^1];
        var result = new List<KeyValuePair<string, string>>();
        var position = 0;
        while (position < body.Length)
        {
            if (char.IsWhiteSpace(body[position]))
            {
                position++;
                continue;
            }

            var nameEnd = position;
            while (nameEnd < body.Length && !char.IsWhiteSpace(body[nameEnd]) && body[nameEnd] != '=')
            {
                nameEnd++;
            }

            var name = body[position..nameEnd];
            var value = string.Empty;
            position = nameEnd;
            if (position < body.Length && body[position] == '=')
            {
                position++;
                (value, position) = ReadBraceValue(body, position);
            }

            // A Pandoc class or identifier is not an attribute
            if (name.Length > 0 && name[0] is not ('.' or '#'))
            {
                result.Add(new KeyValuePair<string, string>(name, value));
                if (result.Count > MaxBraceAttributes)
                {
                    throw BraceFragmentInvalid($"it has more than {MaxBraceAttributes} attributes");
                }
            }
        }

        return result;
    }

    /// <summary>
    ///     Reads the value of an attribute of the brace form: a quoted text or a run of characters up to a space.
    /// </summary>
    /// <param name="body">The text between the braces.</param>
    /// <param name="start">The position after the <c>=</c>.</param>
    /// <returns>The value and the position after it.</returns>
    /// <exception cref="ViewerException">Thrown when a quote is not closed.</exception>
    private static (string Value, int Position) ReadBraceValue(string body, int start)
    {
        if (start < body.Length && body[start] is '"' or '\'')
        {
            var quote = body[start];
            var close = body.IndexOf(quote, start + 1);
            return close < 0
                ? throw BraceFragmentInvalid("a quote is not closed")
                : (body[(start + 1)..close], close + 1);
        }

        var end = start;
        while (end < body.Length && !char.IsWhiteSpace(body[end]))
        {
            end++;
        }

        return (body[start..end], end);
    }

    /// <summary>
    ///     Creates the error of a brace fragment that cannot be read.
    /// </summary>
    /// <param name="reason">Why it cannot be read.</param>
    /// <returns>The exception to throw.</returns>
    private static ViewerException BraceFragmentInvalid(string reason) =>
        new(
            ErrorCodes.ImageFragmentInvalid,
            $"The attribute fragment cannot be used: {reason}.",
            "Write the attributes in braces separated by spaces, as in {page=2 view=front}.");

    /// <summary>
    ///     Reads the number of an attribute (<c>dpi</c>, <c>scale</c>).
    /// </summary>
    /// <param name="name">The name of the attribute.</param>
    /// <param name="value">The value as written.</param>
    /// <returns>The number.</returns>
    /// <exception cref="ViewerException">Thrown with code <c>usage-error</c> when the value is not a finite number.</exception>
    private static double ParseAttributeNumber(string name, string value)
    {
        return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number)
            ? number
            : throw new ViewerException(
                ErrorCodes.UsageError,
                $"The attribute '{name}' must be a number, not '{ShowAttribute(value)}'.",
                "Write the number with a dot, as in scale=1.5.");
    }

    /// <summary>
    ///     Reads the size of the <c>size</c> attribute, <c>WxH</c> in pixels.
    /// </summary>
    /// <param name="value">The value as written.</param>
    /// <returns>The width and the height.</returns>
    /// <exception cref="ViewerException">Thrown with code <c>usage-error</c> when the value is not two whole numbers joined by <c>x</c>.</exception>
    private static (int Width, int Height) ParseAttributeSize(string value)
    {
        var separator = value.IndexOfAny(['x', 'X']);
        if (separator > 0
            && int.TryParse(value[..separator], NumberStyles.None, CultureInfo.InvariantCulture, out var width)
            && int.TryParse(value[(separator + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var height))
        {
            return (width, height);
        }

        throw new ViewerException(
            ErrorCodes.UsageError,
            $"The attribute 'size' must be a width and a height in pixels such as 640x480, not '{ShowAttribute(value)}'.",
            "Write the size as WxH.");
    }

    /// <summary>
    ///     Reads the color of the <c>background</c> attribute.
    /// </summary>
    /// <param name="value">The value as written.</param>
    /// <returns>The color.</returns>
    /// <exception cref="ViewerException">Thrown with code <c>usage-error</c> when the value is not a CSS color.</exception>
    private static Rgba32 ParseAttributeColor(string value)
    {
        return CssColor.TryParse(value, out var color)
            ? color
            : throw new ViewerException(
                ErrorCodes.UsageError,
                $"The attribute 'background' must be a CSS color, not '{ShowAttribute(value)}'.",
                "Write a color such as white, #ffffff or rgba(255,255,255,0.5).");
    }

    /// <summary>
    ///     Shows untrusted text in a message: control characters replaced and the length capped.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The text to show.</returns>
    private static string ShowAttribute(string text)
    {
        var shown = new string([.. text.Take(40).Select(c => char.IsControl(c) ? '?' : c)]);
        return text.Length > 40 ? shown + "..." : shown;
    }

    /// <summary>
    ///     The SVG of a source that was rendered from memory.
    /// </summary>
    /// <param name="Svg">The SVG text.</param>
    /// <param name="Width">The width of the picture in pixels.</param>
    /// <param name="Height">The height of the picture in pixels.</param>
    /// <param name="Format">The format name of the source.</param>
    /// <param name="Notes">What was reported while the SVG was produced.</param>
    internal sealed record VectorPictureOutput(string Svg, int Width, int Height, string Format, IReadOnlyList<ImageDiagnostic> Notes);

    /// <summary>
    ///     Renders a source that can be written as SVG (Mermaid, PlantUML, Vega-Lite, MathML) into SVG text, reading every
    ///     file the source names through a FileScope resolver.
    /// </summary>
    /// <param name="content">The bytes of the source.</param>
    /// <param name="name">The name of the source, which names it in messages.</param>
    /// <param name="location">The logical location of the source: its folder is the referrer of its links.</param>
    /// <param name="kind">The kind of the source; it must be one that <see cref="CanWriteSvg(SourceKind)"/> accepts.</param>
    /// <param name="settings">The options after <see cref="ResolvePictureSettings(ViewerRenderOptions)"/>.</param>
    /// <param name="fragment">The text of the fragment to apply against the kind of the file; empty for none.</param>
    /// <param name="resolver">The resolver of the render, in resolver mode, through which the pictures the source links are drawn.</param>
    /// <returns>The SVG, its size, and the notes: those of the fragment, of the source, and of the links it drew.</returns>
    /// <exception cref="ViewerException">Thrown with the codes of the loader for a source that cannot be read or drawn, and for a fragment or a page that cannot be used.</exception>
    internal static VectorPictureOutput RenderVectorFromMemory(
        ReadOnlyMemory<byte> content,
        string name,
        ContentLocation location,
        SourceKind kind,
        ViewerRenderOptions settings,
        string fragment,
        FolderImageResolver resolver)
    {
        var limits = new SourceLimits(settings.VegaLiteLimits, settings.MermaidLimits, settings.PlantUmlLimits, settings.MathMlLimits);
        var policy = FileAccessPolicy.AllowAll;
        var input = SourceInput.FromResources(content, name, settings.Resources!, location);

        // The facts come first: the fragment is read against them, as for a link
        using var opened = OpenInput(input, kind, policy, limits);
        var info = opened.Info;
        var options = new SourceOptions
        {
            Page = settings.Page,
            Dpi = settings.Dpi,
            Strict = settings.ThrowOnUnsupportedFeature,
            FileAccess = policy,
            Width = settings.Width,
            Height = settings.Height,
            Scale = settings.Scale,
            Background = settings.Background,
            Scad = settings.Scad,
            VegaLite = settings.VegaLite,
            Mermaid = settings.Mermaid,
            MathMl = settings.MathMl,
        };
        var notes = new List<ImageDiagnostic>();
        if (fragment.Length > 0)
        {
            var selection = InputSelection.Create(fragment, name, name + "#" + fragment, info);
            info = info with { Selection = selection };
            options = selection.ApplyTo(options);
            notes.AddRange(selection.Diagnostics);

            // An equation is laid out again in the display mode the fragment names, so its size is that of the render
            if (selection.MathMl?.Display is { } display)
            {
                info = ReprobeMathMl(info, display, input, limits.MathMl);
            }
        }

        CheckPage(info, options.Page);
        var context = new LoadContext
        {
            CancellationToken = settings.CancellationToken,
            UseScopedResolver = true,
            ScopedResolver = resolver,
            Limits = limits,
        };
        var page = LoadSvgOutput(info, options, input, context);
        notes.AddRange(page.Diagnostics);
        return new VectorPictureOutput(page.Svg, page.Width, page.Height, kind.ToFormatName(), notes);
    }

    /// <summary>
    ///     The SVG of a drawing that was flattened from memory.
    /// </summary>
    /// <param name="Svg">The SVG text of the copy, with the pictures its links name spliced in or embedded.</param>
    /// <param name="Width">The width of the drawing in pixels at the size that was asked for (its natural width without one).</param>
    /// <param name="Height">The height of the drawing in pixels at the size that was asked for.</param>
    /// <param name="Format">The format name, <c>svg</c>.</param>
    /// <param name="Notes">What was reported: the notes of the fragment, of the drawing, and of the files it links.</param>
    /// <param name="Echo">The text the linked models printed.</param>
    internal sealed record CompositionOutput(string Svg, int Width, int Height, string Format, IReadOnlyList<ImageDiagnostic> Notes, IReadOnlyList<string> Echo);

    /// <summary>
    ///     Flattens an SVG drawing from memory: every file it links is read through the resolver of the options, relative to the
    ///     location of the drawing (a nested drawing relative to itself), and spliced in as vector graphics or embedded.
    /// </summary>
    /// <param name="content">The bytes of the drawing.</param>
    /// <param name="name">The name of the drawing, which names it in messages.</param>
    /// <param name="location">The logical location of the drawing.</param>
    /// <param name="settings">The options after <see cref="ResolvePictureSettings(ViewerRenderOptions)"/>; <see cref="ViewerRenderOptions.Resources"/> is set.</param>
    /// <param name="fragment">The text of the fragment to apply against the drawing; empty for none.</param>
    /// <returns>The copy as SVG, its natural size and the notes.</returns>
    /// <exception cref="ViewerException">Thrown with the codes of <see cref="SvgFlattener.Execute"/> for a drawing or a linked file that cannot be read or drawn, and for a fragment or a page that cannot be used.</exception>
    /// <remarks>
    ///     The copy has the size of the pixel render of the same options (<see cref="ComputeTargetSize"/>): the natural size
    ///     of the drawing without a size, scale or one dimension asked for, otherwise the scaled size, the aspect-preserving
    ///     size, or the box; the <c>viewBox</c> of the drawing (its natural size when it has none) maps its content into that
    ///     size, so the text and <see cref="CompositionOutput.Width"/> and <see cref="CompositionOutput.Height"/> agree with
    ///     <c>Render</c>. The background of the options applies to the pixels of a render, not to the SVG text of a drawing.
    ///     The pictures that stay pixels inside it are drawn at <see cref="ViewerRenderOptions.RasterScale"/> times their
    ///     placement.
    /// </remarks>
    internal static CompositionOutput RenderCompositionFromMemory(
        byte[] content,
        string name,
        ContentLocation location,
        ViewerRenderOptions settings,
        string fragment)
    {
        var notes = new List<ImageDiagnostic>();
        var limits = new SourceLimits(settings.VegaLiteLimits, settings.MermaidLimits, settings.PlantUmlLimits, settings.MathMlLimits);
        var input = SourceInput.FromResources(content, name, settings.Resources!, location);
        var info = ProbeInput(input, SourceKind.Svg, FileAccessPolicy.AllowAll);
        var page = settings.Page;
        if (fragment.Length > 0)
        {
            var selection = InputSelection.Create(fragment, name, name + "#" + fragment, info);
            info = info with { Selection = selection };
            page = selection.ApplyTo(new SourceOptions { Page = page, FileAccess = FileAccessPolicy.AllowAll }).Page;
            notes.AddRange(selection.Diagnostics);
        }

        CheckPage(info, page);
        var flat = SvgFlattener.FlattenInMemory(
            content,
            name,
            location,
            settings.Resources!,
            settings.RasterScale,
            settings.ThrowOnUnsupportedFeature,
            settings.MaxDecodedPixels,
            limits,
            new SourceOptions { Width = settings.Width, Height = settings.Height, Scale = settings.Scale, FileAccess = FileAccessPolicy.AllowAll },
            settings.CancellationToken);
        notes.AddRange(flat.Diagnostics);
        return new CompositionOutput(flat.Svg, flat.Width, flat.Height, SourceKind.Svg.ToFormatName(), notes, flat.Echo);
    }
}
