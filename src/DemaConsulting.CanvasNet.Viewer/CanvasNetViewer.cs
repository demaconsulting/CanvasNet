using System.Collections.ObjectModel;
using System.Runtime.ExceptionServices;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Files;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.MathMl;
using DemaConsulting.CanvasNet.Mermaid;
using DemaConsulting.CanvasNet.Pdf;
using DemaConsulting.CanvasNet.PlantUml;
using DemaConsulting.CanvasNet.Pptx;
using DemaConsulting.CanvasNet.Scad;
using DemaConsulting.CanvasNet.Svg;
using DemaConsulting.CanvasNet.VegaLite;
using DemaConsulting.CanvasNet.Viewer.Imaging;
using DemaConsulting.CanvasNet.Vsdx;
using DemaConsulting.FileScope;

namespace DemaConsulting.CanvasNet.Viewer;

/// <summary>
///     Renders any file the CanvasNet format packages can read, and creates the image resolver that lets SVG documents
///     embed all of them.
/// </summary>
/// <remarks>
///     <para>
///         <b>The built-in sources.</b> The <see cref="ImageSources"/> property lists one <see cref="IImageSource"/> per format:
///         raster (PNG, JPEG, BMP, TIFF, GIF, JPEG 2000), SVG, PDF, PPTX, VSDX, OpenSCAD, Vega-Lite, Mermaid, PlantUML and MathML. The list is fixed
///         and explicit: there is no discovery, no reflection and no global registry that can be changed. To support
///         another format, or to replace how a built-in one is drawn, implement <see cref="IImageSource"/> and pass it
///         as an extra source; <b>an extra source that claims the same extension or URI scheme as a built-in one wins</b>
///         (the later source in the sequence takes precedence). The built-in sources draw with the same
///         <see cref="Imaging.SourceLoader"/> as the <c>canvasnet</c> tool, so a file embedded in an SVG document and a file
///         passed to <see cref="Render(string, ViewerRenderOptions?)"/> are drawn by one implementation; the instances in
///         <see cref="ImageSources"/> are internal adapters (their names, extensions and URI schemes are those of the
///         sources of the format packages, which remain available stand-alone).
///     </para>
///     <para>
///         <b>Pages and views.</b> A link inside an SVG document chooses the page of a document, or the viewpoint of a
///         model, with the fragment of the link: <c>report.pdf#page=3</c>, <c>deck.pptx#slide=2</c> (or <c>#page=2</c>),
///         <c>drawing.vsdx#page=2</c>, <c>part.scad#view=front</c>, and a Mermaid diagram takes its theme the same way
///         (<c>flow.mmd#theme=dark</c>). Pages and slides count from 1 and are page 1 without a
///         fragment. A parameter that the source does not use is the warning
///         <see cref="FolderImageResolver.FragmentUnknownParameterCode"/>, a page that does not exist is the unsupported
///         note <see cref="FolderImageResolver.PageOutOfRangeCode"/>, and an unusable value is
///         <see cref="FolderImageResolver.FragmentInvalidCode"/>. In an XML attribute write <c>&amp;</c> as
///         <c>&amp;amp;</c> to give more than one parameter. <see cref="ViewerRenderOptions.Page"/> is the same choice for
///         the file passed to <c>Render</c> itself.
///     </para>
///     <para>
///         <b>Embedding.</b> The overload <see cref="CreateImageResolver(string, FolderImageResolverOptions?)"/> returns a
///         <see cref="FolderImageResolver"/> for <c>SvgLoadOptions.ImageResolver</c>, for a render that you drive
///         yourself. Create one for <b>every</b> top-level render (it is cheap): it counts the images of one render,
///         accumulates the diagnostics, and never caches a picture, so a live source is asked again every time. Your
///         own sources go in the overload with <c>extraSources</c>; the <c>Render</c> methods below need no resolver
///         from you and take your sources from <see cref="ViewerRenderOptions.ExtraSources"/>.
///     </para>
///     <para>
///         <b>Rendering.</b> The methods <see cref="Render(string, ViewerRenderOptions?)"/> and
///         <see cref="Render(Stream, string, ViewerRenderOptions?)"/> draw one file with the same sources, the same
///         file-access policy (<see cref="ViewerRenderOptions.FileAccess"/>) and the same limits as embedding does. The
///         file passed to <c>Render</c> is the caller's choice and is used as given, never judged by the policy (the
///         policy confines the files a document references, not the file you name or an output); every file it
///         references is, at every level. Every failure of the input is a <see cref="ViewerException"/> with the stable
///         code of the <c>canvasnet</c> tool and, for an error in the source, its location and the code of the format
///         library. The class is static and stateless: the shared source
///         instances are stateless and thread-safe, and every call builds its own resolver, so the methods are safe to
///         call concurrently.
///     </para>
/// </remarks>
public static class CanvasNetViewer
{
    /// <summary>
    ///     The built-in sources, in a fixed order. Their extensions do not overlap.
    /// </summary>
    /// <remarks>
    ///     Each one claims what the source of the matching format package claims, and draws with
    ///     <see cref="Imaging.SourceLoader"/> (see <see cref="LoaderImageSource"/>), so that an embedded file and a file
    ///     rendered by the <c>canvasnet</c> tool are drawn by the same code.
    /// </remarks>
    private static readonly ReadOnlyCollection<IImageSource> BuiltInSources = new(
    [
        new LoaderImageSource(
            new RasterImageSource(),
            [SourceKind.Png, SourceKind.Jpeg, SourceKind.Bmp, SourceKind.Tiff, SourceKind.Gif, SourceKind.Jpeg2000],
            [],
            false),
        new LoaderImageSource(new SvgImageSource(), [SourceKind.Svg], [], false),
        new LoaderImageSource(new PdfImageSource(), [SourceKind.Pdf], ["page"], false),
        new LoaderImageSource(new PptxImageSource(), [SourceKind.Pptx], ["page", "slide"], false),
        new LoaderImageSource(new VsdxImageSource(), [SourceKind.Vsdx], ["page"], false),
        new LoaderImageSource(new ScadImageSource(), [SourceKind.Scad], [], true),
        new LoaderImageSource(new VegaLiteImageSource(), [SourceKind.VegaLite], [], false),
        new LoaderImageSource(new MermaidImageSource(), [SourceKind.Mermaid], [], false),
        new LoaderImageSource(new PlantUmlImageSource(), [SourceKind.PlantUml], [], false),
        new LoaderImageSource(new MathMlImageSource(), [SourceKind.MathMl], [], false)
    ]);

    /// <summary>
    ///     The extensions of the built-in sources, sorted.
    /// </summary>
    private static readonly IReadOnlyList<string> BuiltInExtensions = new ImageSourceSet(BuiltInSources).Extensions;

    /// <summary>
    ///     The source of a TeX math file (<c>.tex</c>) that a direct render draws. It is not one of the built-in sources: a
    ///     <c>.tex</c> file is not a linkable image extension (<see cref="Extensions"/>), and TeX in a document is written
    ///     as math, so only the file that a caller names to <c>Render</c>, <c>RenderPicture</c> or <c>RenderSvg</c> reaches it.
    /// </summary>
    private static readonly LoaderImageSource DirectTexSource = new(new TexMathClaim(), [SourceKind.MathMl], [], false);

    /// <summary>
    ///     Finds the built-in source that draws a kind of file.
    /// </summary>
    /// <param name="kind">The kind of the file.</param>
    /// <returns>The source; its fragment declaration says which parameters the kind understands.</returns>
    /// <exception cref="InvalidOperationException">Thrown when no built-in source draws the kind (a defect: every kind has one).</exception>
    internal static LoaderImageSource FindBuiltIn(SourceKind kind)
    {
        return BuiltInSources.OfType<LoaderImageSource>().FirstOrDefault(source => source.Draws(kind))
               ?? throw new InvalidOperationException($"No built-in image source draws the kind {kind}.");
    }

    /// <summary>
    ///     Gets the built-in image sources: raster, SVG, PDF, PPTX, VSDX, OpenSCAD, Vega-Lite, Mermaid, PlantUML and MathML. The instances are shared,
    ///     stateless and thread-safe; the list cannot be changed. To add your own, compose a new sequence:
    ///     <c>new ImageSourceSet(CanvasNetViewer.ImageSources).Add(mySource)</c> (later sources win).
    /// </summary>
    public static IReadOnlyList<IImageSource> ImageSources => BuiltInSources;

    /// <summary>
    ///     Gets every file name extension the built-in sources claim (lower case, with the dot), sorted: the file types a
    ///     document can embed and <see cref="Render(string, ViewerRenderOptions?)"/> can draw.
    /// </summary>
    public static IReadOnlyList<string> Extensions => BuiltInExtensions;

    /// <summary>
    ///     Creates a resolver that embeds every built-in format from a folder.
    /// </summary>
    /// <param name="folder">
    ///     The folder relative links are resolved against, normally the folder of the document that is rendered (the
    ///     base, not a boundary: <see cref="FolderImageResolverOptions.FileAccess"/> decides which files may be read).
    ///     Must not be null, empty or only white space; it may be relative.
    /// </param>
    /// <param name="options">The limits and switches, or <see langword="null"/> for the defaults.</param>
    /// <returns>
    ///     A new resolver. It serves one top-level render and is not thread-safe; create a new one for the next render.
    ///     Read its <see cref="FolderImageResolver.Diagnostics"/>, <see cref="FolderImageResolver.Echo"/> and
    ///     <see cref="FolderImageResolver.Embedded"/> after the render. It is not <see cref="IDisposable"/> and holds no
    ///     open files; there is nothing to dispose.
    /// </returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="folder"/> is null, empty or only white space.</exception>
    public static FolderImageResolver CreateImageResolver(string folder, FolderImageResolverOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        return new FolderImageResolver(folder, BuiltInSources, options);
    }

    /// <summary>
    ///     Creates a resolver whose built-in sources hand the SVG of the links of a kind that can be written as SVG to a
    ///     sink when it is armed (see <see cref="VectorSink"/>), for <see cref="SvgFlattener"/>.
    /// </summary>
    /// <param name="folder">The folder relative links are resolved against.</param>
    /// <param name="options">The limits and switches.</param>
    /// <param name="sink">The sink.</param>
    /// <returns>A new resolver; it serves one flatten and is not thread-safe.</returns>
    internal static FolderImageResolver CreateImageResolver(string folder, FolderImageResolverOptions options, VectorSink sink)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        return new FolderImageResolver(folder, BuiltInSources.Cast<LoaderImageSource>().Select(source => source.WithVectorSink(sink)), options);
    }

    /// <summary>
    ///     Creates a resolver in resolver mode whose built-in sources hand the SVG of the links of a kind that can be written
    ///     as SVG to a sink when it is armed, for the flatten of a drawing in memory.
    /// </summary>
    /// <param name="resources">The resolver that supplies the linked files.</param>
    /// <param name="referrer">The logical location of the drawing.</param>
    /// <param name="options">The limits and switches.</param>
    /// <param name="sink">The sink.</param>
    /// <param name="limits">The resource limits of a chart or a diagram the sources draw, or <see langword="null"/> for the library defaults.</param>
    /// <returns>A new resolver; it serves one flatten and is not thread-safe.</returns>
    internal static FolderImageResolver CreateImageResolver(
        IResourceResolver resources,
        ContentLocation referrer,
        FolderImageResolverOptions options,
        VectorSink sink,
        SourceLoader.SourceLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(resources);
        return new FolderImageResolver(
            resources,
            referrer,
            BuiltInSources.Cast<LoaderImageSource>().Select(source => (limits is null ? source : source.WithLimits(limits)).WithVectorSink(sink)),
            options);
    }

    /// <summary>
    ///     Creates a resolver that embeds every built-in format and your own sources from a folder.
    /// </summary>
    /// <remarks>
    ///     Use this for a render that you drive yourself (for example <c>SvgCodec.Load</c> with
    ///     <c>SvgLoadOptions.ImageResolver</c>). <see cref="Render(string, ViewerRenderOptions?)"/> does not need it: it
    ///     builds its own resolver from the built-in sources plus <see cref="ViewerRenderOptions.ExtraSources"/>, so pass
    ///     your sources there instead. The precedence is the same in both: a later source wins.
    /// </remarks>
    /// <param name="folder">The folder relative links are resolved against. Must not be null, empty or only white space.</param>
    /// <param name="extraSources">
    ///     Your own sources. They are placed <b>after</b> the built-in ones, so one that claims the same extension or URI
    ///     scheme as a built-in source (or as an earlier extra source) wins. Must not be null.
    /// </param>
    /// <param name="options">The limits and switches, or <see langword="null"/> for the defaults.</param>
    /// <returns>
    ///     A new resolver, as for <see cref="CreateImageResolver(string, FolderImageResolverOptions?)"/>; it is not
    ///     <see cref="IDisposable"/> and holds no open files, so there is nothing to dispose.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="extraSources"/> is null.</exception>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="folder"/> is null, empty or only white space, or a source makes an invalid claim (see
    ///     <see cref="ImageSourceSet"/>).
    /// </exception>
    public static FolderImageResolver CreateImageResolver(
        string folder,
        IEnumerable<IImageSource> extraSources,
        FolderImageResolverOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentNullException.ThrowIfNull(extraSources);
        return new FolderImageResolver(folder, [.. BuiltInSources, .. extraSources], options);
    }

    /// <summary>
    ///     Creates a resolver that embeds every built-in format, reading each linked file through a FileScope resolver.
    /// </summary>
    /// <remarks>
    ///     The resolver never touches the file system: a link is resolved relative to the folder of the file that contains
    ///     it, starting at <paramref name="referrer"/>, and <paramref name="resources"/> decides what may be read (roots,
    ///     links, remote references, size). A refusal is a warning of the resolver, never a read. Like the folder overloads
    ///     it serves one top-level render, is not thread-safe and holds nothing to dispose.
    /// </remarks>
    /// <param name="resources">The resolver that supplies the linked files. Must not be null.</param>
    /// <param name="referrer">The logical location of the document being rendered (a file, not its folder).</param>
    /// <param name="extraSources">Your own sources, placed after the built-in ones (a later source wins), or <see langword="null"/> for none.</param>
    /// <param name="options">The limits and switches, or <see langword="null"/> for the defaults.</param>
    /// <returns>A new resolver.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="resources"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when a source makes an invalid claim (see <see cref="ImageSourceSet"/>).</exception>
    public static FolderImageResolver CreateImageResolver(
        IResourceResolver resources,
        ContentLocation referrer,
        IEnumerable<IImageSource>? extraSources = null,
        FolderImageResolverOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(resources);
        return new FolderImageResolver(resources, referrer, [.. BuiltInSources, .. extraSources ?? []], options);
    }

    /// <summary>
    ///     Renders a file, whatever its format, as a picture.
    /// </summary>
    /// <param name="path">The path of the file; it must exist and its extension must be one of <see cref="Extensions"/> (or claimed by an extra source).</param>
    /// <param name="options">What to render and how, or <see langword="null"/> for the natural size.</param>
    /// <returns>
    ///     The picture with its notes, text, format and embedded images; the caller disposes it. A vector picture comes back
    ///     over opaque white unless <see cref="ViewerRenderOptions.Background"/> sets another color (alpha 0 keeps it
    ///     transparent), as the <c>canvasnet</c> tool draws it; a raster keeps its transparency. It writes no file; to
    ///     save the picture with a format or quality use <c>ImageWriter.Write</c> of the
    ///     <c>DemaConsulting.CanvasNet.Viewer.Imaging</c> namespace. A document that embeds
    ///     other files (an SVG file, a model with includes) finds them relative to its folder (the links of the file
    ///     itself relative to <see cref="ViewerRenderOptions.Folder"/>, by default the folder of the file), under
    ///     <see cref="ViewerRenderOptions.FileAccess"/>. The file itself may lie anywhere, also outside the folder and
    ///     behind a link: it is the caller's choice and is not judged by the policy.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown, before the file is read, when <see cref="ViewerRenderOptions.Width"/> or
    ///     <see cref="ViewerRenderOptions.Height"/> is given and is not from 1 to <see cref="Surface.MaxDimension"/>, when
    ///     <see cref="ViewerRenderOptions.Page"/> is less than 1, when <see cref="ViewerRenderOptions.Dpi"/> is not a
    ///     finite number greater than 0 and at most <see cref="SourceLoader.MaxDpi"/>, or when
    ///     <see cref="ViewerRenderOptions.Scad"/> is not usable (an unknown view, an elevation outside -90 to 90, a time
    ///     outside the limit, a triangle limit below 1, a definition the library rejects), or when
    ///     <see cref="ViewerRenderOptions.VegaLite"/> is not usable (a parameter value that the library rejects).
    /// </exception>
    /// <exception cref="ViewerException">
    ///     Thrown for every failure of the file and of the files it references, with a stable <see cref="ViewerException.Code"/>
    ///     (one of <see cref="ErrorCodes"/>, the same code the <c>canvasnet</c> tool reports for the same file):
    ///     <c>input-not-found</c> when the file does not exist; <c>unsupported-format</c> when no source claims the
    ///     extension (the message lists the extensions); <c>input-unreadable</c> when the file is not a regular file, is
    ///     larger than 16 MiB, or cannot be read; <c>corrupt-input</c> for a damaged file (malformed SVG markup with its
    ///     line and column in <see cref="ViewerException.Location"/>); <c>scad-error</c>, <c>vega-lite-error</c>,
    ///     <c>mermaid-error</c>, <c>plantuml-error</c> and <c>mathml-error</c> for an error in the source of a model, chart,
    ///     diagram or equation, with
    ///     <see cref="ViewerException.Location"/> (file, line, column, and for a chart the JSON pointer) and
    ///     <see cref="ViewerException.DetailCode"/> (the code of the library, such as <c>mermaid-syntax-error</c>; none for
    ///     a Vega-Lite specification or render error);
    ///     <c>file-access-denied</c> when <see cref="ViewerRenderOptions.FileAccess"/> denied an include or a data file
    ///     (and, with <see cref="ViewerRenderOptions.ThrowOnUnsupportedFeature"/>, a picture); <c>budget-exceeded</c> when
    ///     a limit of a format library is exceeded (see <see cref="ViewerRenderOptions.VegaLiteLimits"/>,
    ///     <see cref="ViewerRenderOptions.MermaidLimits"/>, <see cref="ViewerRenderOptions.PlantUmlLimits"/> and
    ///     <see cref="ViewerRenderOptions.MathMlLimits"/>) or the
    ///     picture, or the final picture of a render that is resized to the
    ///     requested size, does not fit in <see cref="ViewerRenderOptions.MaxDecodedPixels"/>; <c>page-out-of-range</c>
    ///     when <see cref="ViewerRenderOptions.Page"/> is not a page of the file (a single-image file has only page 1);
    ///     <c>size-limit</c> or <c>usage-error</c> for a size or option the source cannot use; with
    ///     <see cref="ViewerRenderOptions.ThrowOnUnsupportedFeature"/>, <c>unsupported-feature</c> for a feature that is
    ///     not drawn or a link of an SVG file that is not drawn, <c>positions-unmatched</c> for a selector of
    ///     <see cref="ViewerRenderOptions.Positions"/> that matched nothing, and <c>svg-binding-failed</c> for a position
    ///     binding of an SVG file that is not resolved; and <c>operation-failed</c> for any other failure of a
    ///     source. The original exception (the library exception, or the <see cref="ImageSourceBudgetException"/> with its
    ///     pixel counts) is the <see cref="Exception.InnerException"/>. Neither the message nor the
    ///     <see cref="ViewerException.Hint"/> names an option of the command-line tool.
    /// </exception>
    /// <exception cref="OperationCanceledException">Thrown when <see cref="ViewerRenderOptions.CancellationToken"/> is canceled.</exception>
    public static ViewerImage Render(string path, ViewerRenderOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(path);
        var requested = options ?? new ViewerRenderOptions();
        ValidateOptions(requested);
        if (requested.Resources is not null)
        {
            throw new ArgumentException("A file that is rendered by path is read from the file system; use a Render overload of a stream and a location to read through ViewerRenderOptions.Resources.", nameof(options));
        }

        var mapped = SourceLoader.ResolvePictureSettings(requested);
        var settings = mapped.Options;
        ValidateEffectiveOptions(settings);

        // The file is the caller's choice: it is read wherever it lies, through the same engine (size limit, regular
        // file), and only the files it references are judged by the policy, from its own folder
        var fullPath = Path.GetFullPath(path);
        var folder = settings.Folder is null
            ? Path.GetDirectoryName(fullPath) ?? Path.GetPathRoot(fullPath) ?? fullPath
            : Path.GetFullPath(settings.Folder);
        var resolver = CreateResolver(folder, settings, directFile: fullPath);
        var direct = CreateDirectOptions(settings, mapped.Fragment);
        var result = RenderDirect(
            () => resolver.Render(fullPath, settings.Width, settings.Height, direct),
            path,
            resolver,
            readsStream: false);
        return CreateImage(resolver, result, settings, direct, Path.GetFileName(fullPath), [.. mapped.Notes.Select(LoaderImageSource.ToDiagnostic)]);
    }

    /// <summary>
    ///     Renders a file that is given as a stream, whatever its format, as a picture.
    /// </summary>
    /// <param name="content">The bytes of the file, read to the end (at most 16 MiB); not closed.</param>
    /// <param name="fileName">The name of the file; its extension chooses the source and it names the file in messages.</param>
    /// <param name="options">
    ///     What to render and how, or <see langword="null"/> for the natural size. <see cref="ViewerRenderOptions.Folder"/>
    ///     (optional) is the base of the files the document itself includes or embeds, read under
    ///     <see cref="ViewerRenderOptions.FileAccess"/>; without it none are resolved.
    /// </param>
    /// <returns>
    ///     The picture with its notes, text, format, page and embedded images, over the same default background as
    ///     <see cref="Render(string, ViewerRenderOptions?)"/>; the caller disposes it.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
    /// <exception cref="ArgumentException">Thrown, before anything is read, when <paramref name="content"/> cannot be read.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown, before the stream is read, for the options that <see cref="Render(string, ViewerRenderOptions?)"/>
    ///     refuses: a width or height outside 1 to <see cref="Surface.MaxDimension"/>, a page below 1, a resolution that
    ///     is not usable, or model options that are not usable.
    /// </exception>
    /// <exception cref="ViewerException">
    ///     See <see cref="Render(string, ViewerRenderOptions?)"/>; a stream longer than 16 MiB, or whose reading fails, is
    ///     <c>input-unreadable</c>, and an extension of <paramref name="fileName"/> that no source claims is
    ///     <c>unsupported-format</c> (the stream is not read and its content is not sniffed).
    /// </exception>
    /// <exception cref="OperationCanceledException">Thrown when <see cref="ViewerRenderOptions.CancellationToken"/> is canceled.</exception>
    public static ViewerImage Render(Stream content, string fileName, ViewerRenderOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(fileName);
        if (!content.CanRead)
        {
            throw new ArgumentException("The stream cannot be read.", nameof(content));
        }

        var settings = options ?? new ViewerRenderOptions();
        ValidateOptions(settings);

        // A name that is not a valid logical location (a path of the file system, say) only names the file: its links start at
        // the root of the resolver, when there is one
        var referrer = ContentLocation.TryParse(fileName, out var parsed, out _) ? parsed : ContentLocation.Root;
        return RenderStream(content, fileName, referrer, settings);
    }

    /// <summary>
    ///     Renders a file that is given as a stream and named by a logical location, whatever its format, as pixels.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The location is the name of the file in memory, not a path of the file system: its extension chooses the source
    ///         (no sniffing), its path names the file in every message and in <see cref="ViewerException.Location"/>, and its
    ///         folder is the referrer of the file's own links, which are read through
    ///         <see cref="ViewerRenderOptions.Resources"/> (an empty set of resources when none is given: no file of the file
    ///         system is ever read). <see cref="ViewerRenderOptions.Fragment"/> and <see cref="ViewerRenderOptions.Attributes"/>
    ///         choose the page, the view and the like, and <see cref="ViewerRenderOptions.Scale"/> scales the natural size.
    ///         A vector source is drawn as pixels here, over the same default background as <c>Render</c> of a file; use
    ///         <see cref="RenderPicture(Stream, ContentLocation, ViewerRenderOptions?)"/> for its SVG.
    ///     </para>
    /// </remarks>
    /// <param name="content">The bytes of the file, read to the end (at most 16 MiB); not closed.</param>
    /// <param name="location">The logical location of the file, such as <c>docs/figures/flow.mmd</c>.</param>
    /// <param name="options">What to render and how, or <see langword="null"/> for the natural size.</param>
    /// <returns>The picture with its notes, text, format, page and embedded images; the caller disposes it.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="content"/> is null.</exception>
    /// <exception cref="ArgumentException">
    ///     Thrown, before anything is read, when <paramref name="content"/> cannot be read, or when the options combine
    ///     <see cref="ViewerRenderOptions.Resources"/> (or the empty resources of this overload) with
    ///     <see cref="ViewerRenderOptions.Folder"/> or a <see cref="ViewerRenderOptions.FileAccess"/> other than the default.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">See <see cref="Render(Stream, string, ViewerRenderOptions?)"/>; also for a <see cref="ViewerRenderOptions.Scale"/> outside 0.001 to 8192.</exception>
    /// <exception cref="ViewerException">See <see cref="Render(string, ViewerRenderOptions?)"/>; also <c>image-fragment-invalid</c> and <c>usage-error</c> for a fragment or an attribute that cannot be used.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <see cref="ViewerRenderOptions.CancellationToken"/> is canceled.</exception>
    public static ViewerImage Render(Stream content, ContentLocation location, ViewerRenderOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (!content.CanRead)
        {
            throw new ArgumentException("The stream cannot be read.", nameof(content));
        }

        var settings = WithMemoryResources(options ?? new ViewerRenderOptions());
        ValidateOptions(settings);
        return RenderStream(content, location.Path, location, settings);
    }

    /// <summary>
    ///     Renders a file in memory, whatever its format, as SVG text for a vector source and as pixels for every other,
    ///     reading nothing from the file system.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         <b>Vector or pixels.</b> A Mermaid diagram, a PlantUML diagram, a Vega-Lite chart, a MathML equation and an SVG
    ///         drawing come back as <see cref="ViewerPictureKind.Vector"/> (deterministic SVG text, its text kept as text); a
    ///         PDF page, a slide, a Visio page, an OpenSCAD model and a raster file come back as
    ///         <see cref="ViewerPictureKind.Pixels"/>. The kind is decided by the extension of <paramref name="location"/>
    ///         alone, so a host can rely on it.
    ///     </para>
    ///     <para>
    ///         <b>An SVG drawing is flattened in memory.</b> Every <c>&lt;image href&gt;</c> of the drawing is read through
    ///         <see cref="ViewerRenderOptions.Resources"/> relative to the location of the file that holds it (a nested SVG
    ///         file relative to itself, at most four levels deep). A linked Mermaid, PlantUML, Vega-Lite, MathML or SVG file
    ///         is spliced in as vector graphics; a PDF page, a slide, a Visio page, an OpenSCAD model and a raster file are
    ///         embedded as a PNG picture at the size of the placement times <see cref="ViewerRenderOptions.RasterScale"/>, so
    ///         the result needs no other file. A link the resolver refuses or does not have is left as written and is a
    ///         note in <see cref="ViewerPicture.Diagnostics"/>, with the wording of the file route. The text has the size
    ///         of the pixel render of the same options: the natural size of the drawing without a size, a scale or one
    ///         dimension (<see cref="ViewerRenderOptions.Width"/> or <see cref="ViewerRenderOptions.Height"/> alone keeps the
    ///         aspect ratio), the scaled size with <see cref="ViewerRenderOptions.Scale"/>, and the box with both; the
    ///         <c>viewBox</c> of the drawing maps its content into that size, and
    ///         <see cref="ViewerPicture.Width"/> and <see cref="ViewerPicture.Height"/> are that size, as for
    ///         <see cref="Render(Stream, ContentLocation, ViewerRenderOptions?)"/>. The
    ///         <see cref="ViewerRenderOptions.Background"/> applies to the pixels of a render, not to the SVG text of a drawing.
    ///     </para>
    ///     <para>
    ///         <b>Inputs.</b> The extension of <paramref name="location"/> chooses the source (no sniffing), its path names the
    ///         file in every message, and its folder is the referrer of the file's own links (a picture of a drawing, a
    ///         model's <c>include</c>, a chart's <c>data.url</c>, a diagram's <c>!include</c>), which are read only through
    ///         <see cref="ViewerRenderOptions.Resources"/>: without it every link is a miss, and the file system is never
    ///         read. The bytes are bounded to 16 MiB before they are parsed. <see cref="ViewerRenderOptions.Fragment"/> and
    ///         <see cref="ViewerRenderOptions.Attributes"/> choose the page, view, theme and the like with the grammar of a
    ///         link, over the typed options; the notes of the fragment are in <see cref="ViewerPicture.Diagnostics"/>.
    ///     </para>
    /// </remarks>
    /// <param name="content">The bytes of the file, read to the end (at most 16 MiB); not closed.</param>
    /// <param name="location">The logical location of the file, such as <c>docs/figures/flow.mmd</c>.</param>
    /// <param name="options">What to render and how, or <see langword="null"/> for the natural size.</param>
    /// <returns>The picture; the caller disposes it.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="content"/> is null.</exception>
    /// <exception cref="ArgumentException">See <see cref="Render(Stream, ContentLocation, ViewerRenderOptions?)"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">See <see cref="Render(Stream, ContentLocation, ViewerRenderOptions?)"/>.</exception>
    /// <exception cref="ViewerException">See <see cref="Render(Stream, ContentLocation, ViewerRenderOptions?)"/>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <see cref="ViewerRenderOptions.CancellationToken"/> is canceled.</exception>
    public static ViewerPicture RenderPicture(Stream content, ContentLocation location, ViewerRenderOptions? options = null)
    {
        return RenderPictureCore(content, location.Path, location, options);
    }

    /// <summary>
    ///     Renders a file in memory, named by a file name, as SVG text for a vector source and as pixels for every other.
    /// </summary>
    /// <param name="content">The bytes of the file, read to the end (at most 16 MiB); not closed.</param>
    /// <param name="fileName">
    ///     The name of the file; its extension chooses the source and it names the file in messages. A name that is not a
    ///     valid logical location (a drive, a <c>..</c> above the root) names the file but gives it the root as referrer.
    /// </param>
    /// <param name="options">What to render and how, or <see langword="null"/> for the natural size.</param>
    /// <returns>The picture; the caller disposes it.</returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
    /// <exception cref="ArgumentException">See <see cref="Render(Stream, ContentLocation, ViewerRenderOptions?)"/>.</exception>
    /// <exception cref="ViewerException">See <see cref="RenderPicture(Stream, ContentLocation, ViewerRenderOptions?)"/>.</exception>
    public static ViewerPicture RenderPicture(Stream content, string fileName, ViewerRenderOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        return RenderPictureCore(content, fileName, ContentLocation.TryParse(fileName, out var parsed, out _) ? parsed : ContentLocation.Root, options);
    }

    /// <summary>
    ///     Renders a file in memory as SVG text, for a source that can be written as SVG, reading nothing from the file
    ///     system.
    /// </summary>
    /// <remarks>
    ///     The same rules as <see cref="RenderPicture(Stream, ContentLocation, ViewerRenderOptions?)"/>, for the vector sources
    ///     only: a Mermaid diagram, a PlantUML diagram, a Vega-Lite chart, a MathML equation and an SVG drawing (flattened in
    ///     memory). A source that is pixels is
    ///     <c>unsupported-format</c>, so a caller that wants either asks for the picture.
    /// </remarks>
    /// <param name="content">The bytes of the file, read to the end (at most 16 MiB); not closed.</param>
    /// <param name="location">The logical location of the file, such as <c>docs/figures/flow.mmd</c>.</param>
    /// <param name="options">What to render and how, or <see langword="null"/> for the natural size.</param>
    /// <returns>The SVG text, its size, its format and its notes.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="content"/> is null.</exception>
    /// <exception cref="ArgumentException">See <see cref="Render(Stream, ContentLocation, ViewerRenderOptions?)"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">See <see cref="Render(Stream, ContentLocation, ViewerRenderOptions?)"/>.</exception>
    /// <exception cref="ViewerException">
    ///     See <see cref="Render(Stream, ContentLocation, ViewerRenderOptions?)"/>; <c>unsupported-format</c> when the
    ///     source cannot be written as SVG.
    /// </exception>
    /// <exception cref="OperationCanceledException">Thrown when <see cref="ViewerRenderOptions.CancellationToken"/> is canceled.</exception>
    public static ViewerSvg RenderSvg(Stream content, ContentLocation location, ViewerRenderOptions? options = null)
    {
        return RenderSvgCore(content, location.Path, location, options);
    }

    /// <summary>
    ///     Renders a file in memory, named by a file name, as SVG text, for a source that can be written as SVG.
    /// </summary>
    /// <param name="content">The bytes of the file, read to the end (at most 16 MiB); not closed.</param>
    /// <param name="fileName">The name of the file; see <see cref="RenderPicture(Stream, string, ViewerRenderOptions?)"/>.</param>
    /// <param name="options">What to render and how, or <see langword="null"/> for the natural size.</param>
    /// <returns>The SVG text, its size, its format and its notes.</returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
    /// <exception cref="ArgumentException">See <see cref="Render(Stream, ContentLocation, ViewerRenderOptions?)"/>.</exception>
    /// <exception cref="ViewerException">See <see cref="RenderSvg(Stream, ContentLocation, ViewerRenderOptions?)"/>.</exception>
    public static ViewerSvg RenderSvg(Stream content, string fileName, ViewerRenderOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        return RenderSvgCore(content, fileName, ContentLocation.TryParse(fileName, out var parsed, out _) ? parsed : ContentLocation.Root, options);
    }

    /// <summary>
    ///     Renders a file in memory as a picture, given the name that chooses the source and the referrer of its links.
    /// </summary>
    /// <param name="content">The stream of the caller.</param>
    /// <param name="name">The name of the file: its extension chooses the source and it names the file in messages.</param>
    /// <param name="location">The logical location of the file, the referrer of its links.</param>
    /// <param name="options">The options of the caller.</param>
    /// <returns>The picture.</returns>
    private static ViewerPicture RenderPictureCore(Stream content, string name, ContentLocation location, ViewerRenderOptions? options)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (!content.CanRead)
        {
            throw new ArgumentException("The stream cannot be read.", nameof(content));
        }

        var settings = WithMemoryResources(options ?? new ViewerRenderOptions());
        ValidateOptions(settings);

        // The mapper turns the attributes and the fragment into one set of options before anything is read
        var mapped = SourceLoader.ResolvePictureSettings(settings);
        var effective = mapped.Options;
        ValidateEffectiveOptions(effective);
        if (FindVectorKind(name, effective) is not { } kind)
        {
            var image = RenderStream(content, name, location, settings);
            return new ViewerPicture(image);
        }

        return RenderVectorPicture(content, name, location, kind, effective, mapped);
    }

    /// <summary>
    ///     Renders a file in memory as SVG text, given the name that chooses the source and the referrer of its links.
    /// </summary>
    /// <param name="content">The stream of the caller.</param>
    /// <param name="name">The name of the file: its extension chooses the source and it names the file in messages.</param>
    /// <param name="location">The logical location of the file, the referrer of its links.</param>
    /// <param name="options">The options of the caller.</param>
    /// <returns>The SVG.</returns>
    private static ViewerSvg RenderSvgCore(Stream content, string name, ContentLocation location, ViewerRenderOptions? options)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (!content.CanRead)
        {
            throw new ArgumentException("The stream cannot be read.", nameof(content));
        }

        var settings = WithMemoryResources(options ?? new ViewerRenderOptions());
        ValidateOptions(settings);
        var mapped = SourceLoader.ResolvePictureSettings(settings);
        var effective = mapped.Options;
        ValidateEffectiveOptions(effective);
        if (FindVectorKind(name, effective) is not { } kind)
        {
            throw new ViewerException(
                ErrorCodes.UnsupportedFormat,
                $"'{name}' cannot be written as SVG: only a MathML equation (.mml) or TeX math (.tex), a Mermaid diagram (.mmd), a PlantUML diagram (.puml), a Vega-Lite chart (.vl.json or .vl) and an SVG drawing (.svg) can be.",
                "Ask for the picture (CanvasNetViewer.RenderPicture) to get pixels for any other source.");
        }

        using var picture = RenderVectorPicture(content, name, location, kind, effective, mapped);
        return new ViewerSvg(picture.Svg!, picture.Width, picture.Height, picture.Format, picture.Diagnostics);
    }

    /// <summary>
    ///     Renders a stream of the caller as pixels through a resolver of this render.
    /// </summary>
    /// <param name="content">The stream.</param>
    /// <param name="fileName">The name of the file; its extension chooses the source.</param>
    /// <param name="referrer">The logical location of the file, the referrer of its links in resolver mode.</param>
    /// <param name="settings">The validated options.</param>
    /// <returns>The image; the caller disposes it.</returns>
    private static ViewerImage RenderStream(Stream content, string fileName, ContentLocation referrer, ViewerRenderOptions settings)
    {
        // The attributes and the fragment of the caller become typed options and the text of a fragment for the kind of the file
        var mapped = SourceLoader.ResolvePictureSettings(settings);
        var effective = mapped.Options;
        ValidateEffectiveOptions(effective);

        var resolver = CreateResolver(effective.Folder, effective, referrer, fileName);
        var direct = CreateDirectOptions(effective, mapped.Fragment);
        var result = RenderDirect(
            () =>
            {
                // The viewer does not sniff a stream: a name no source claims is unsupported-format before anything is read
                if (!ClaimsExtension(resolver, fileName))
                {
                    throw new NotSupportedException(
                        $"No image source draws '{fileName}'. The file name extensions that are handled: {string.Join(' ', resolver.Extensions)}.");
                }

                return resolver.Render(content, fileName, effective.Width, effective.Height, direct);
            },
            fileName,
            resolver,
            readsStream: true);
        return CreateImage(resolver, result, effective, direct, fileName, [.. mapped.Notes.Select(LoaderImageSource.ToDiagnostic)]);
    }

    /// <summary>
    ///     Renders a source that can be written as SVG into a vector picture.
    /// </summary>
    /// <param name="content">The stream of the caller.</param>
    /// <param name="name">The name of the source, which names it in messages.</param>
    /// <param name="location">The logical location of the source, the referrer of its links.</param>
    /// <param name="kind">The kind of the source.</param>
    /// <param name="settings">The options after the mapping of the attributes and the fragment.</param>
    /// <param name="mapped">The mapped settings, holding the fragment text and the notes of the attributes.</param>
    /// <returns>The picture.</returns>
    private static ViewerPicture RenderVectorPicture(
        Stream content, string name, ContentLocation location, SourceKind kind, ViewerRenderOptions settings, SourceLoader.PictureSettings mapped)
    {
        settings.CancellationToken.ThrowIfCancellationRequested();
        var bytes = ReadContent(content, name);

        // A drawing is composed in memory: the pictures it links are drawn through the resolver and spliced into it
        if (kind == SourceKind.Svg)
        {
            try
            {
                var composition = SourceLoader.RenderCompositionFromMemory(bytes, name, location, settings, mapped.Fragment);
                ImageSourceDiagnostic[] notes =
                [
                    .. mapped.Notes.Select(LoaderImageSource.ToDiagnostic),
                    .. composition.Notes.Select(LoaderImageSource.ToDiagnostic),
                ];
                return new ViewerPicture(composition.Format, composition.Width, composition.Height, composition.Svg, notes, composition.Echo);
            }
            catch (ImageSourceBudgetException ex)
            {
                throw BudgetExceeded(ex);
            }
        }

        var resolver = CreateResolver(null, settings, location);
        SourceLoader.VectorPictureOutput output;
        try
        {
            output = SourceLoader.RenderVectorFromMemory(bytes, name, location, kind, settings, mapped.Fragment, resolver);
        }
        catch (ImageSourceBudgetException ex)
        {
            throw BudgetExceeded(ex);
        }

        // A strict render treats a link that was not drawn as an error, once, at the end, as the render of pixels does
        if (settings.ThrowOnUnsupportedFeature)
        {
            SourceLoader.SvgImages.ThrowForUnresolved(resolver.Diagnostics, name);
        }

        ImageSourceDiagnostic[] diagnostics =
        [
            .. mapped.Notes.Select(LoaderImageSource.ToDiagnostic),
            .. output.Notes.Select(LoaderImageSource.ToDiagnostic),
            .. resolver.Diagnostics,
        ];
        return new ViewerPicture(output.Format, output.Width, output.Height, output.Svg, diagnostics, resolver.Echo);
    }

    /// <summary>
    ///     Finds the kind of a source that is rendered as SVG text, by the extension of its name.
    /// </summary>
    /// <param name="name">The name of the file.</param>
    /// <param name="settings">The options, whose extra sources take precedence.</param>
    /// <returns>The kind, or <see langword="null"/> for a source that is pixels (or that an extra source draws).</returns>
    private static SourceKind? FindVectorKind(string name, ViewerRenderOptions settings)
    {
        var sources = new ImageSourceSet([.. BuiltInSources, .. settings.ExtraSources ?? []]);
        var found = sources.FindByExtension(name);

        // TeX math is a MathML equation, drawn directly unless a source of the caller claims the extension
        if (found is null && IsTexFile(name))
        {
            return SourceKind.MathMl;
        }

        return found is LoaderImageSource { SingleKind: { } kind } && SourceLoader.CanWriteSvg(kind)
            ? kind
            : null;
    }

    /// <summary>
    ///     Reads the whole stream of the caller, at most 16 MiB.
    /// </summary>
    /// <param name="content">The stream; it is not closed.</param>
    /// <param name="name">The name of the file, for the message.</param>
    /// <returns>The bytes.</returns>
    /// <exception cref="ViewerException">Thrown with code <c>input-unreadable</c> when the stream is longer than the limit or cannot be read.</exception>
    private static byte[] ReadContent(Stream content, string name)
    {
        try
        {
            using var bytes = new MemoryStream();
            var buffer = new byte[81920];
            int count;
            while ((count = content.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (bytes.Length + count > FileReferenceOptions.DefaultMaxFileBytes)
                {
                    throw new ViewerException(
                        ErrorCodes.InputUnreadable,
                        $"'{name}' is larger than the allowed {FileReferenceOptions.DefaultMaxFileBytes / (1024 * 1024)} MiB.",
                        null);
                }

                bytes.Write(buffer, 0, count);
            }

            return bytes.ToArray();
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException)
        {
            throw new ViewerException(ErrorCodes.InputUnreadable, $"'{name}' cannot be read: {ex.Message}", null, ex);
        }
    }

    /// <summary>
    ///     Gives options that name no resolver an empty one, so that a render of a file in memory never reads the file system.
    /// </summary>
    /// <param name="options">The options of the caller.</param>
    /// <returns>The options with a resolver.</returns>
    private static ViewerRenderOptions WithMemoryResources(ViewerRenderOptions options) =>
        options.Resources is null ? options with { Resources = new MemoryResources() } : options;

    /// <summary>
    ///     Creates the options of the built-in sources for a direct render.
    /// </summary>
    /// <param name="settings">The render options.</param>
    /// <param name="fragment">The text of the fragment to read against the kind of the file, or an empty text.</param>
    /// <returns>The options; the source fills in the page that was drawn and the page count.</returns>
    private static DirectRenderOptions CreateDirectOptions(ViewerRenderOptions settings, string fragment)
    {
        return new DirectRenderOptions
        {
            Page = settings.Page,
            Dpi = settings.Dpi,
            Background = settings.Background,
            Scad = settings.Scad,
            VegaLite = settings.VegaLite,
            Mermaid = settings.Mermaid,
            MathMl = settings.MathMl,
            Scale = settings.Scale,
            FragmentText = fragment,
            Positions = settings.Positions
        };
    }

    /// <summary>
    ///     Runs the direct render of a resolver and gives its failures the shape <c>Render</c> documents: every failure of
    ///     the input is a <see cref="ViewerException"/>.
    /// </summary>
    /// <param name="render">The render.</param>
    /// <param name="name">The path or file name the caller gave, for messages.</param>
    /// <param name="resolver">The resolver of the render, which knows the extensions its sources claim.</param>
    /// <param name="readsStream">Whether the render reads a stream the caller gave.</param>
    /// <returns>What the source returned.</returns>
    /// <exception cref="ViewerException">
    ///     Thrown for a page that does not exist (<c>page-out-of-range</c>), a file that does not exist
    ///     (<c>input-not-found</c>), an extension no source claims (<c>unsupported-format</c>), a file that is not a regular
    ///     file, is larger than 16 MiB or cannot be read, or a stream of the caller whose reading fails
    ///     (<c>input-unreadable</c>), a picture over the pixel budget (<c>budget-exceeded</c>), and a failure of a source:
    ///     the <see cref="ViewerException"/> of a built-in source as it is, the library exception of a nested picture or
    ///     an extra source mapped by the shared mapping of the loader (<see cref="SourceLoader.MapFailure"/>), and
    ///     anything else as <c>operation-failed</c>; the original exception is always the inner exception.
    /// </exception>
    /// <remarks>
    ///     The command-line tool reads its files through the same loader mapping; the resolver failures mapped here (the
    ///     budget, an extension no source claims, the top-level file reference, the read of the caller's stream) are those
    ///     of the resolver only the viewer uses. A failure inside a source reaches here wrapped in an
    ///     <see cref="ImageSourceException"/>, so a bare <see cref="NotSupportedException"/> is either the refusal of an
    ///     extension no source claims or, for a stream whose extension is claimed, the stream refusing to be read.
    ///     Cancellation passes through unchanged.
    /// </remarks>
    private static ImageSourceResult RenderDirect(
        Func<ImageSourceResult> render,
        string name,
        FolderImageResolver resolver,
        bool readsStream)
    {
        try
        {
            return render();
        }
        catch (ImageSourceRefusedException ex)
        {
            // Only a page that does not exist can be refused here (the options have no fragment)
            var code = ex.Code == FolderImageResolver.PageOutOfRangeCode ? ErrorCodes.PageOutOfRange : ErrorCodes.UsageError;
            throw new ViewerException(code, ex.Message, "Pages are numbered from 1.", ex);
        }
        catch (ImageSourceException ex) when (ex.InnerException is ViewerException loaderFailure)
        {
            // The built-in sources already mapped the failure: it keeps its code, location and detail code
            ExceptionDispatchInfo.Capture(loaderFailure).Throw();
            throw;
        }
        catch (ImageSourceException ex)
        {
            // A nested picture or an extra source failed with a library exception: the shared mapping gives it its code
            var inner = ex.InnerException ?? ex;
            var mapped = ex.Embedder is null
                ? SourceLoader.MapFailure(inner, name, null)
                : SourceLoader.SvgImages.MapPicture(ex, name);
            throw mapped ?? new ViewerException(ErrorCodes.OperationFailed, ex.Message, null, inner);
        }
        catch (ImageSourceBudgetException ex)
        {
            throw BudgetExceeded(ex);
        }
        catch (FileNotFoundException ex) when (SourceLoader.MapFailure(ex, name, null) is { } missing)
        {
            throw missing;
        }
        catch (NotSupportedException ex) when (!readsStream || !ClaimsExtension(resolver, name))
        {
            throw new ViewerException(
                ErrorCodes.UnsupportedFormat,
                ex.Message,
                "Render a file whose extension is one of CanvasNetViewer.Extensions, or add an image source that claims it.",
                ex);
        }
        catch (NotSupportedException ex)
        {
            // The extension is claimed, so the caller's stream refused to be read
            throw new ViewerException(ErrorCodes.InputUnreadable, $"'{name}' cannot be read: {ex.Message}", null, ex);
        }
        catch (FileReferenceException ex)
        {
            throw new ViewerException(ErrorCodes.InputUnreadable, ex.Message, null, ex);
        }
        catch (InvalidDataException ex)
        {
            // Only the stream of a render by stream is checked outside a source: it is longer than 16 MiB
            throw new ViewerException(ErrorCodes.InputUnreadable, ex.Message, null, ex);
        }
        catch (IOException ex) when (SourceLoader.MapFailure(ex, name, null) is { } unreadable)
        {
            // The read of the caller's stream failed
            throw unreadable;
        }
    }

    /// <summary>
    ///     Tells whether a source of a resolver claims the extension of a file name, by the rule the resolver uses.
    /// </summary>
    /// <param name="resolver">The resolver.</param>
    /// <param name="name">A file name or a path; only the part after the last slash or backslash is looked at.</param>
    /// <returns><see langword="true"/> when the name ends with a claimed extension (case-insensitively).</returns>
    private static bool ClaimsExtension(FolderImageResolver resolver, string name)
    {
        var fileName = name[(name.AsSpan().LastIndexOfAny('/', '\\') + 1)..];
        return resolver.Extensions.Any(extension => fileName.EndsWith(extension, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     Creates the failure of a render that does not fit in the pixel budget.
    /// </summary>
    /// <param name="refusal">The refusal of the budget, with the requested and the remaining pixels; it becomes the inner exception.</param>
    /// <returns>The <c>budget-exceeded</c> exception to throw.</returns>
    private static ViewerException BudgetExceeded(ImageSourceBudgetException refusal)
    {
        return new ViewerException(
            ErrorCodes.BudgetExceeded,
            refusal.Message,
            "Raise ViewerRenderOptions.MaxDecodedPixels to render a larger picture, or ask for a smaller size.",
            refusal);
    }

    /// <summary>
    ///     Creates the resolver of one render: the built-in sources, then the extra ones.
    /// </summary>
    /// <param name="folder">The base folder of the links, or <see langword="null"/> for none.</param>
    /// <param name="settings">The render options.</param>
    /// <param name="referrer">The logical location of the rendered file, the referrer of its links in resolver mode.</param>
    /// <param name="directFile">The name of the file a direct render draws, or <see langword="null"/> for a resolver that only embeds links.</param>
    /// <returns>A new resolver.</returns>
    /// <remarks>
    ///     When the options set a limit of a chart or a diagram, the built-in sources of this render are new instances that
    ///     carry the limits, so the file and every file drawn through the resolver use them; otherwise the shared sources
    ///     are used. With <see cref="ViewerRenderOptions.Resources"/> the resolver reads every linked file through it and
    ///     never touches the file system.
    /// </remarks>
    private static FolderImageResolver CreateResolver(string? folder, ViewerRenderOptions settings, ContentLocation referrer = default, string? directFile = null)
    {
        var limits = new FolderImageResolverOptions
        {
            ThrowOnUnsupportedFeature = settings.ThrowOnUnsupportedFeature,
            CancellationToken = settings.CancellationToken,
            FileAccess = settings.FileAccess
        };

        // Null keeps the resolver default; a value lets a direct render of one large image raise the cap
        if (settings.MaxDecodedPixels is { } maxDecodedPixels)
        {
            limits = limits with { MaxDecodedPixels = maxDecodedPixels };
        }

        IEnumerable<IImageSource> builtIn = BuiltInSources;
        var texSource = DirectTexSource;
        if (settings.VegaLiteLimits is not null || settings.MermaidLimits is not null || settings.PlantUmlLimits is not null
            || settings.MathMlLimits is not null)
        {
            var sourceLimits = new SourceLoader.SourceLimits(settings.VegaLiteLimits, settings.MermaidLimits, settings.PlantUmlLimits, settings.MathMlLimits);
            builtIn = BuiltInSources.Cast<LoaderImageSource>().Select(source => source.WithLimits(sourceLimits));
            texSource = texSource.WithLimits(sourceLimits);
        }

        // The file of a direct render that is TeX math is drawn by the source of its own, which is not one of the built-in
        // sources: a link to a .tex file is still not an image, and the extra sources of the caller go after it and win
        IEnumerable<IImageSource> direct = directFile is not null && IsTexFile(directFile) ? [texSource] : [];
        return settings.Resources is { } resources
            ? new FolderImageResolver(resources, referrer, [.. builtIn, .. direct, .. settings.ExtraSources ?? []], limits)
            : new FolderImageResolver(folder, [.. builtIn, .. direct, .. settings.ExtraSources ?? []], limits);
    }

    /// <summary>
    ///     Tells whether a file name is TeX math, which the memory and the path routes draw directly.
    /// </summary>
    /// <param name="name">A file name or a path.</param>
    /// <returns><see langword="true"/> when the name ends with <c>.tex</c> (any letter case).</returns>
    private static bool IsTexFile(string name) => name.EndsWith(".tex", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    ///     Builds the result of a render from what the resolver returned and collected.
    /// </summary>
    /// <param name="resolver">The resolver of the render.</param>
    /// <param name="result">What the source of the file returned.</param>
    /// <param name="settings">The render options.</param>
    /// <param name="direct">The options of the render, in which a built-in source reported the page and the anchors.</param>
    /// <param name="fileName">The name of the rendered file, for the message of a strict failure.</param>
    /// <param name="firstNotes">The notes that come before the others: those of the attributes the caller gave.</param>
    /// <returns>The viewer image; it owns the surface.</returns>
    /// <exception cref="ViewerException">
    ///     Thrown with code <c>unsupported-feature</c>, when <see cref="ViewerRenderOptions.ThrowOnUnsupportedFeature"/> is
    ///     set, for a link of the document (at any level) that was not drawn, whose picture did not fit in the budget,
    ///     whose fragment was not usable, or that named a page the file does not have; and with code
    ///     <c>svg-binding-failed</c>, after those, for an SVG position binding (at any level) that was not resolved.
    /// </exception>
    private static ViewerImage CreateImage(
        FolderImageResolver resolver,
        ImageSourceResult result,
        ViewerRenderOptions settings,
        DirectRenderOptions direct,
        string fileName,
        IReadOnlyList<ImageSourceDiagnostic> firstNotes)
    {
        // A nested SVG file is drawn through the resolver of this render, which only records the links it could not draw;
        // the strict policy of the tool (a link that was not drawn is an error) is applied here, once, to all of them
        var surface = result.Surface;
        var anchors = direct.Anchors;
        var positions = direct.ReportedPositions;
        try
        {
            if (settings.ThrowOnUnsupportedFeature)
            {
                SourceLoader.SvgImages.ThrowForUnresolved(resolver.Diagnostics, fileName);
                SourceLoader.ThrowForFailedBindings(result.Diagnostics.Select(SourceLoader.SvgImages.ToImageDiagnostic), fileName);
            }

            // A source may return another size than the one asked for (a raster is always natural); the caller gets the size it
            // asked for: the box when both dimensions are given (the picture fitted inside it), or the aspect-preserving size.
            // The final buffer exists next to the surface of the source (already charged), so it must fit in what is left of
            // the live budget; nothing is allocated after it, so it only needs checking, not charging. The anchors follow the
            // same scale and offset as the pixels, and the margin of a fit has the background the caller chose, else the
            // default of the picture (white for a vector source, as the picture itself; transparent for a raster)
            var steps = new List<AppliedOperation>();
            var (sourceWidth, sourceHeight) = (surface.Width, surface.Height);
            if (settings.Width is { } width && settings.Height is { } height)
            {
                if (surface.Width != width || surface.Height != height)
                {
                    EnsureFinalBufferFits(resolver, width, height);
                    var margin = settings.Background ?? (direct.IsVector ? SourceLoader.DefaultVectorBackground : new Rgba32(0, 0, 0, 0));
                    var fitted = FitIntoBox(surface, width, height, margin, steps);
                    surface.Dispose();
                    surface = fitted;
                }
            }
            else if (settings.Scale is { } factor && settings.Width is null && settings.Height is null && !direct.IsVector && Math.Abs(factor - 1) > 1e-9)
            {
                // A source that is pixels by nature is resampled by the factor (a vector source drew itself at the scaled size)
                var scaledWidth = Math.Clamp((int)Math.Round(surface.Width * factor), 1, Surface.MaxDimension);
                var scaledHeight = Math.Clamp((int)Math.Round(surface.Height * factor), 1, Surface.MaxDimension);
                EnsureFinalBufferFits(resolver, scaledWidth, scaledHeight);
                var scaled = surface.Resize(scaledWidth, scaledHeight);
                surface.Dispose();
                surface = scaled;
                steps.Add(SourceLoader.Operation("resize", ("width", scaledWidth), ("height", scaledHeight)));
            }
            else if (settings.Width is not null || settings.Height is not null)
            {
                var target = new ImageSourceRequest { Href = string.Empty, PixelWidth = settings.Width, PixelHeight = settings.Height }
                    .SizeFor(surface.Width, surface.Height);
                if (surface.Width != target.Width || surface.Height != target.Height)
                {
                    EnsureFinalBufferFits(resolver, target.Width, target.Height);
                    var resized = surface.Resize(target.Width, target.Height);
                    surface.Dispose();
                    surface = resized;
                    steps.Add(SourceLoader.Operation("resize", ("width", target.Width), ("height", target.Height)));
                }
            }

            if (steps.Count > 0 && anchors.Count > 0)
            {
                anchors = ImagePipeline.MapAnchors(anchors, sourceWidth, sourceHeight, steps);
            }

            // The feature positions of a diagram or a chart follow the same steps
            if (steps.Count > 0 && positions.Count > 0)
            {
                positions = ImagePipeline.MapPositions(positions, sourceWidth, sourceHeight, steps);
            }
        }
        catch
        {
            // Do not leak the surface the failed step was working on
            surface.Dispose();
            throw;
        }

        return new ViewerImage(
            surface,
            result.Format ?? "unknown",
            [.. firstNotes, .. result.Diagnostics, .. resolver.Diagnostics],
            [.. result.Echo, .. resolver.Echo],
            resolver.Embedded,
            direct.DrawnPage,
            direct.PageCount,
            anchors,
            positions,
            direct.PositionsTruncated);
    }

    /// <summary>
    ///     Fits a surface into a box, keeping its aspect ratio and centering it, and describes the change of scale and
    ///     offset so that positions in the surface can follow.
    /// </summary>
    /// <param name="surface">The surface; it is not disposed.</param>
    /// <param name="width">The width of the box.</param>
    /// <param name="height">The height of the box.</param>
    /// <param name="margin">The color of the margin that the fit leaves around the picture.</param>
    /// <param name="steps">Receives the <c>resize</c> and <c>pad</c> steps that were applied, as the imaging pipeline reports them.</param>
    /// <returns>A new surface of exactly the box size.</returns>
    internal static Surface FitIntoBox(Surface surface, int width, int height, Rgba32 margin, List<AppliedOperation> steps)
    {
        var (fittedWidth, fittedHeight) = Surface.FitInside(surface.Width, surface.Height, width, height);
        var fitted = surface.FitInto(width, height, FitMode.Contain, margin);
        if (fittedWidth != surface.Width || fittedHeight != surface.Height)
        {
            steps.Add(SourceLoader.Operation("resize", ("width", fittedWidth), ("height", fittedHeight)));
        }

        if (fittedWidth != width || fittedHeight != height)
        {
            steps.Add(SourceLoader.Operation(
                "pad",
                ("left", (width - fittedWidth) / 2),
                ("top", (height - fittedHeight) / 2),
                ("width", width),
                ("height", height)));
        }

        return fitted;
    }

    /// <summary>
    ///     Checks that the options are usable, before anything is read.
    /// </summary>
    /// <param name="options">The render options.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when the width or the height is given and is not from 1 to <see cref="Surface.MaxDimension"/>, when the
    ///     page is less than 1, or when the resolution or the model options are not usable (the same rules as
    ///     <see cref="SourceLoader.Load(string, SourceOptions)"/> applies).
    /// </exception>
    private static void ValidateOptions(ViewerRenderOptions options)
    {
        ValidateSize(options);
        if (options.Page < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.Page, "ViewerRenderOptions.Page must be at least 1.");
        }

        // A resolver is the source and the policy, so the folder and a policy of the options would contradict it
        if (options.Resources is not null && (options.Folder is not null || !ReferenceEquals(options.FileAccess, FileAccessPolicy.AllowAll)))
        {
            throw new ArgumentException(
                "ViewerRenderOptions.Resources cannot be combined with Folder or a FileAccess policy: the resolver is the source and the policy.",
                nameof(options));
        }

        if (options.Scale is { } scale && (!double.IsFinite(scale) || scale < 0.001 || scale > Surface.MaxDimension))
        {
            throw new ArgumentOutOfRangeException(nameof(options), scale, $"ViewerRenderOptions.Scale must be from 0.001 to {Surface.MaxDimension}.");
        }

        if (options.Scale is not null && (options.Width is not null || options.Height is not null))
        {
            throw new ArgumentException("ViewerRenderOptions.Scale cannot be combined with Width or Height.", nameof(options));
        }

        if (!double.IsFinite(options.RasterScale) || options.RasterScale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.RasterScale, "ViewerRenderOptions.RasterScale must be a finite number greater than 0.");
        }

        // The loader owns the ranges of the resolution and of the model options, so every route gives the same answer
        var problem = SourceLoader.FindOptionProblem(new SourceOptions { Dpi = options.Dpi, Scad = options.Scad, VegaLite = options.VegaLite, Mermaid = options.Mermaid, MathMl = options.MathMl });
        if (problem is not null)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options, problem.Value.Message);
        }
    }

    /// <summary>
    ///     Checks the options after the attributes and the fragment of the caller were mapped onto them.
    /// </summary>
    /// <param name="options">The effective options.</param>
    /// <exception cref="ViewerException">Thrown with code <c>usage-error</c> when an attribute made the options unusable (a size or scale out of range, a resolution above the limit).</exception>
    private static void ValidateEffectiveOptions(ViewerRenderOptions options)
    {
        try
        {
            ValidateOptions(options);
        }
        catch (ArgumentOutOfRangeException ex)
        {
            throw new ViewerException(ErrorCodes.UsageError, ex.Message, "Check the attributes of the picture: size, scale, dpi.", ex);
        }
    }

    /// <summary>
    ///     Checks that the options ask for a size the viewer can render.
    /// </summary>
    /// <param name="options">The render options.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the width or the height is given and is not from 1 to <see cref="Surface.MaxDimension"/>.</exception>
    private static void ValidateSize(ViewerRenderOptions options)
    {
        foreach (var (name, value) in new[] { (nameof(ViewerRenderOptions.Width), options.Width), (nameof(ViewerRenderOptions.Height), options.Height) })
        {
            if (value is { } size && (size < 1 || size > Surface.MaxDimension))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(options),
                    size,
                    $"ViewerRenderOptions.{name} must be from 1 to {Surface.MaxDimension} pixels.");
            }
        }
    }

    /// <summary>
    ///     Checks that the final buffer of a post-processed render fits in what is left of the live pixel budget.
    /// </summary>
    /// <param name="resolver">The resolver of the render, whose live budget already holds the surface of the source.</param>
    /// <param name="width">The width of the final picture.</param>
    /// <param name="height">The height of the final picture.</param>
    /// <exception cref="ViewerException">Thrown with code <c>budget-exceeded</c> when the final picture does not fit in the budget that is left.</exception>
    private static void EnsureFinalBufferFits(FolderImageResolver resolver, int width, int height)
    {
        var pixels = (long)width * height;
        if (pixels > resolver.RemainingPixels)
        {
            throw BudgetExceeded(new ImageSourceBudgetException(pixels, resolver.RemainingPixels));
        }
    }
}
