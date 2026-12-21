using System.Globalization;
using System.Xml;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Files;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.MathMl;
using DemaConsulting.CanvasNet.Mermaid;
using DemaConsulting.CanvasNet.PlantUml;
using DemaConsulting.CanvasNet.Pptx;
using DemaConsulting.CanvasNet.Scad;
using DemaConsulting.CanvasNet.VegaLite;
using DemaConsulting.CanvasNet.Vsdx;

namespace DemaConsulting.CanvasNet.Viewer.Imaging;

/// <summary>
///     Detects, probes, and loads the files the imaging operations read: it turns a path into a
///     <see cref="SourceInfo"/> or into pixels.
/// </summary>
/// <remarks>
///     <para>
///         The class is split into partial files by concern: this file holds the public operations and the
///         shared helpers (size policy, error mapping); <c>SourceLoader.Detect.cs</c> recognizes the format;
///         <c>SourceLoader.Raster.cs</c> and <c>SourceLoader.Svg.cs</c> handle the single-image sources;
///         <c>SourceLoader.Documents.cs</c> holds what the page-based sources share, and <c>SourceLoader.Pdf.cs</c>,
///         <c>SourceLoader.Pptx.cs</c>, and <c>SourceLoader.Vsdx.cs</c> handle the documents; <c>SourceLoader.Scad.cs</c>
///         handles an OpenSCAD model drawn from one viewpoint, <c>SourceLoader.VegaLite.cs</c> handles a Vega-Lite
///         chart, <c>SourceLoader.Mermaid.cs</c> handles a Mermaid diagram, <c>SourceLoader.PlantUml.cs</c> handles a
///         PlantUML diagram, and <c>SourceLoader.MathMl.cs</c> handles a MathML equation. A further source kind is
///         added by a new partial file with a probe method and a page source and one new case in each of
///         <see cref="Probe(string)"/> and <see cref="OpenPages"/>.
///     </para>
///     <para>
///         The loader never lets an expected failure escape as a library exception. The library exceptions that
///         mean "this file is missing, unreadable, corrupt, or uses something unsupported" are mapped, by an
///         explicit allow-list of types in <see cref="Read{T}"/>, to a <see cref="ViewerException"/> with a stable
///         code; every other exception is a defect and propagates so that the entry point re-throws it. An image
///         larger than <see cref="Surface.MaxDimension"/> is refused with <c>size-limit</c> before it is decoded
///         wherever the file header gives the size.
///     </para>
/// </remarks>
public static partial class SourceLoader
{
    /// <summary>
    ///     The key of <see cref="Exception.Data"/> under which a <c>size-limit</c> error of a size that follows the natural
    ///     size holds the scale that fits (the text <see cref="FitScale"/> writes), so a caller with options of its own (the
    ///     Pandoc filter's <c>scale</c> attribute) can name it in its own words.
    /// </summary>
    internal const string FitScaleDataKey = "DemaConsulting.CanvasNet.Viewer.FitScale";

    /// <summary>
    ///     The hint of a failure that strict mode caused: without it the render goes on and reports the feature.
    /// </summary>
    internal const string StrictModeHint = "Without strict mode the feature is left out and reported in the diagnostics.";

    /// <summary>
    ///     The color a vector picture (an SVG file, a document page, a model, a chart, a diagram) is drawn over when no
    ///     background is chosen: opaque white. The command-line tool and <c>CanvasNetViewer.Render</c> both use it, for the
    ///     picture and for the margin a pad or a fit adds around it; a raster keeps its transparency.
    /// </summary>
    internal static readonly Rgba32 DefaultVectorBackground = new(255, 255, 255, 255);

    /// <summary>
    ///     Reads the facts about a file without rendering it, under <see cref="FileAccessPolicy.AllowAll"/>.
    /// </summary>
    /// <remarks>
    ///     A probe may read the files a source references (the data files a chart is measured with), and the facts carry
    ///     the policy it read them under (<see cref="SourceInfo.FileAccess"/>). An operation given these facts refuses a
    ///     different policy, so probe with the same policy you will render with: use
    ///     <see cref="Probe(string, FileAccessPolicy)"/> for any policy other than <see cref="FileAccessPolicy.AllowAll"/>.
    /// </remarks>
    /// <param name="path">The path of the file.</param>
    /// <returns>The facts; for a document they include every page.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ViewerException">
    ///     Thrown for a missing, unreadable, unsupported, or corrupt file (see <see cref="Detect"/> and the mapping
    ///     table in <see cref="Read{T}"/>).
    /// </exception>
    public static SourceInfo Probe(string path)
    {
        return Probe(path, FileAccessPolicy.AllowAll);
    }

    /// <summary>
    ///     Reads the facts about a file without rendering it, reading the files it references (the data files a chart is
    ///     measured with) under a file-access policy.
    /// </summary>
    /// <param name="path">
    ///     The path of the file. The file itself is the caller's choice: it is used as given and is not judged or confined by
    ///     the policy, which applies to the files it references.
    /// </param>
    /// <param name="fileAccess">
    ///     The policy that decides which referenced files may be read; the facts carry it
    ///     (<see cref="SourceInfo.FileAccess"/>). Pass the same policy instance to the later render
    ///     (<c>RenderRequest.Source.FileAccess</c> and the same for every other operation given these facts): a render
    ///     given facts probed under another policy fails with code <c>usage-error</c>.
    /// </param>
    /// <returns>The facts; for a document they include every page.</returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
    /// <exception cref="ViewerException">
    ///     Thrown for the failures of <see cref="Probe(string)"/>, and with code <c>file-access-denied</c> when the
    ///     policy denies a file the probe has to read. The later render of these facts fails with code <c>usage-error</c>
    ///     when its <c>Source.FileAccess</c> is not the same policy.
    /// </exception>
    public static SourceInfo Probe(string path, FileAccessPolicy fileAccess)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(fileAccess);

        var kind = Detect(path);
        return ProbeInput(SourceInput.FromFile(path), kind, fileAccess);
    }

    /// <summary>
    ///     Reads the facts about the file of an input that may have a fragment (<c>part.scad#def.width=20</c>), and checks the
    ///     fragment against the kind of the file.
    /// </summary>
    /// <param name="input">The input, from <see cref="InputReference.Parse(string)"/>.</param>
    /// <returns>
    ///     The facts about the file, as <see cref="Probe(string)"/> gives them (under <see cref="FileAccessPolicy.AllowAll"/>;
    ///     use <see cref="Probe(InputReference, FileAccessPolicy)"/> for another policy), with <see cref="SourceInfo.Selection"/> set
    ///     when the input has a fragment; every operation of this namespace that is given the facts applies the selection to
    ///     the options it loads the source with.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="input"/> is <see langword="null"/>.</exception>
    /// <exception cref="ViewerException">
    ///     Thrown for the failures of <see cref="Probe(string)"/>, with code <c>image-fragment-invalid</c> when the
    ///     fragment or a value in it cannot be used, and with code <c>page-out-of-range</c> when it names a page the file does
    ///     not have. When the file is missing and the input has a fragment, the message says that a <c>#</c> starts a fragment
    ///     unless a file with that exact name exists.
    /// </exception>
    public static SourceInfo Probe(InputReference input)
    {
        return Probe(input, FileAccessPolicy.AllowAll);
    }

    /// <summary>
    ///     Reads the facts about the file of an input that may have a fragment, reading the files it references under a
    ///     file-access policy, and checks the fragment against the kind of the file.
    /// </summary>
    /// <param name="input">The input, from <see cref="InputReference.Parse(string)"/>.</param>
    /// <param name="fileAccess">The policy that decides which referenced files may be read.</param>
    /// <returns>The facts, as <see cref="Probe(InputReference)"/> gives them.</returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
    /// <exception cref="ViewerException">
    ///     Thrown for the failures of <see cref="Probe(InputReference)"/>, and with code <c>file-access-denied</c> when
    ///     the policy denies a file the probe has to read.
    /// </exception>
    public static SourceInfo Probe(InputReference input, FileAccessPolicy fileAccess)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(fileAccess);

        SourceInfo info;
        try
        {
            info = Probe(input.Path, fileAccess);
        }
        catch (ViewerException ex) when (ex.Code == ErrorCodes.InputNotFound && input.Fragment.Length > 0)
        {
            throw new ViewerException(
                ErrorCodes.InputNotFound,
                $"'{input.Path}' does not exist (and neither does a file named '{input.Text}').",
                "A '#' in an input starts a fragment (page=3, def.width=20) unless a file with that exact name exists. Check the path.",
                ex);
        }

        if (input.Fragment.Length == 0)
        {
            return info;
        }

        // An equation is laid out again in the display mode the fragment names, so its facts and size are those of the render
        var selected = info with { Selection = InputSelection.Create(input, info) };
        return selected.Selection?.MathMl?.Display is { } display ? ReprobeMathMl(selected, display) : selected;
    }

    /// <summary>
    ///     Reads the facts about a source of a known kind without rendering it.
    /// </summary>
    /// <param name="input">Where the bytes come from.</param>
    /// <param name="kind">The kind of the source, already recognized by the caller.</param>
    /// <param name="fileAccess">The policy of the files the probe reads beside the source (the data of a chart).</param>
    /// <param name="limits">The resource limits of a chart or a diagram, or <see langword="null"/> for the library defaults.</param>
    /// <returns>The facts; for a document they include every page.</returns>
    /// <exception cref="ViewerException">Thrown for an unreadable or corrupt source (see <see cref="Read{T}"/>).</exception>
    internal static SourceInfo ProbeInput(SourceInput input, SourceKind kind, FileAccessPolicy fileAccess, SourceLimits? limits = null)
    {
        limits ??= SourceLimits.Default;
        var bytes = Read(input.Name, null, () => input.Length);
        var info = kind switch
        {
            SourceKind.Png or SourceKind.Jpeg or SourceKind.Bmp or SourceKind.Tiff or SourceKind.Gif or SourceKind.Jpeg2000
                => ProbeRaster(input, kind, bytes),
            SourceKind.Svg => ProbeSvg(input, bytes),
            SourceKind.Pdf => ProbePdf(input, bytes),
            SourceKind.Pptx => ProbePptx(input, bytes),
            SourceKind.Vsdx => ProbeVsdx(input, bytes),
            SourceKind.Scad => ProbeScad(input, bytes, fileAccess),
            SourceKind.VegaLite => ProbeVegaLite(input, bytes, fileAccess, limits.VegaLite),
            SourceKind.Mermaid => ProbeMermaid(input, bytes, limits.Mermaid),
            SourceKind.PlantUml => ProbePlantUml(input, bytes, fileAccess, limits.PlantUml),
            SourceKind.MathMl => ProbeMathMl(input, bytes, null, limits.MathMl),
            _ => throw UnhandledKind(kind)
        };
        return info with { FileAccess = fileAccess };
    }

    /// <summary>
    ///     Refuses an operation whose file-access policy is not the one the source was probed with: the probe may already
    ///     have read referenced files under its policy, which a different policy of the operation cannot undo.
    /// </summary>
    /// <param name="info">The facts about the source.</param>
    /// <param name="fileAccess">The policy of the operation.</param>
    /// <exception cref="ViewerException">Thrown with code <c>usage-error</c> when the policies are not the same instance.</exception>
    internal static void RequireProbePolicy(SourceInfo info, FileAccessPolicy fileAccess)
    {
        if (!ReferenceEquals(info.FileAccess, fileAccess))
        {
            throw new ViewerException(
                ErrorCodes.UsageError,
                $"'{info.Path}' was probed under the file-access policy '{info.FileAccess.Name}' but the operation uses '{fileAccess.Name}'.",
                "Probe the source with the policy the operation uses: SourceLoader.Probe(path, policy).");
        }
    }

    /// <summary>
    ///     Loads a file into pixels.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="options">The loading options.</param>
    /// <returns>
    ///     The pixels and the facts about the source. A vector source is rendered directly at its final size; a raster
    ///     source is decoded at its own size and then oriented, resized, and flattened as the options say. The caller
    ///     disposes the <see cref="LoadedSource"/> (it owns the surface).
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
    /// <exception cref="ViewerException">
    ///     Thrown for a missing, unreadable, unsupported, or corrupt file, with code <c>page-out-of-range</c> when
    ///     <see cref="SourceOptions.Page"/> is not a page of the source, with code <c>size-limit</c> when the
    ///     source or the requested size is larger than <see cref="Surface.MaxDimension"/> pixels per side, and with
    ///     code <c>usage-error</c>, before the file is touched, when <paramref name="options"/> is not usable (a size or
    ///     scale out of range, a resolution above <see cref="MaxDpi"/>, an undefined filter, a model view, angle, time,
    ///     triangle limit, or definition that is not valid, or a Mermaid theme that does not exist).
    /// </exception>
    public static LoadedSource Load(string path, SourceOptions options)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(options);

        // The options are checked first, so a mistake is reported the same way whatever the file is; the probe reads the
        // files of the source under the same policy as the load
        ValidateOptions(options);
        return Load(Probe(path, options.FileAccess), options);
    }

    /// <summary>
    ///     Loads a file into pixels, given the facts that <see cref="Probe(string)"/> already read.
    /// </summary>
    /// <param name="info">The facts about the file.</param>
    /// <param name="options">The loading options.</param>
    /// <returns>
    ///     The pixels and the facts about the source; see <see cref="Load(string, SourceOptions)"/>. The caller disposes
    ///     the <see cref="LoadedSource"/> (it owns the surface).
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
    /// <exception cref="ViewerException">See <see cref="Load(string, SourceOptions)"/>.</exception>
    public static LoadedSource Load(SourceInfo info, SourceOptions options)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(options);

        // The page may be the one the fragment of the input names
        options = ApplySelection(info, options);
        using var pages = OpenPages(info, options);
        return pages.ReadPage(options.Page);
    }

    /// <summary>
    ///     Lays what the fragment of an input chose over the options of a command.
    /// </summary>
    /// <param name="info">The facts about the file.</param>
    /// <param name="options">The options of the command.</param>
    /// <returns>The options with the selection applied, or <paramref name="options"/> when the input had no fragment.</returns>
    internal static SourceOptions ApplySelection(SourceInfo info, SourceOptions options)
    {
        return info.Selection is { } selection ? selection.ApplyTo(options) : options;
    }

    /// <summary>
    ///     Opens a source so that one or more of its pages can be loaded.
    /// </summary>
    /// <param name="info">The facts about the file, from <see cref="Probe(string)"/>.</param>
    /// <param name="options">The loading options; <see cref="SourceOptions.Page"/> is not used, the page is passed to <see cref="PageSource.ReadPage"/>.</param>
    /// <returns>
    ///     The page source, which the caller disposes. A document is parsed once when it is opened, so loading every
    ///     page of it does not parse it again for each page.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
    /// <exception cref="ViewerException">
    ///     Thrown when the file cannot be opened (see <see cref="Read{T}"/>), with code <c>usage-error</c> when
    ///     <paramref name="options"/> is not usable (see <see cref="Load(string, SourceOptions)"/>) or
    ///     <see cref="SourceOptions.Dpi"/> does not suit the source.
    /// </exception>
    public static PageSource OpenPages(SourceInfo info, SourceOptions options)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(options);

        return OpenInputPages(SourceInput.FromFile(info.Path), info, ApplySelection(info, options), LoadContext.Default);
    }

    /// <summary>
    ///     Reads the facts about a source of a known kind and keeps a document open, so a render of it does not parse it again.
    /// </summary>
    /// <param name="input">Where the bytes come from.</param>
    /// <param name="kind">The kind of the source, already recognized by the caller.</param>
    /// <param name="fileAccess">The policy of the files the probe reads beside the source (the data of a chart).</param>
    /// <param name="limits">
    ///     The resource limits of a chart or a diagram, or <see langword="null"/> for the library defaults; the render of
    ///     the source must use the same ones (<see cref="LoadContext.Limits"/>).
    /// </param>
    /// <returns>The facts and, for a PDF, presentation or drawing, the parsed document; the caller disposes it.</returns>
    /// <exception cref="ViewerException">Thrown for an unreadable or corrupt source (see <see cref="Read{T}"/>).</exception>
    internal static OpenedSource OpenInput(SourceInput input, SourceKind kind, FileAccessPolicy fileAccess, SourceLimits? limits = null)
    {
        switch (kind)
        {
            case SourceKind.Pdf:
                return KeepOpen(Read(input.Name, SourceKind.Pdf, () => OpenPdf(input)), (d, bytes) => DescribePdf(input.Name, d, bytes) with { FileAccess = fileAccess }, input);
            case SourceKind.Pptx:
                return KeepOpen(Read(input.Name, SourceKind.Pptx, () => OpenPptx(input)), (d, bytes) => DescribePptx(input.Name, d, bytes) with { FileAccess = fileAccess }, input);
            case SourceKind.Vsdx:
                return KeepOpen(Read(input.Name, SourceKind.Vsdx, () => OpenVsdx(input)), (d, bytes) => DescribeVsdx(input.Name, d, bytes) with { FileAccess = fileAccess }, input);
            default:
                return new OpenedSource(ProbeInput(input, kind, fileAccess, limits), null);
        }
    }

    /// <summary>
    ///     Describes an opened document and keeps it open, disposing it when it cannot be described.
    /// </summary>
    /// <typeparam name="T">The type of the document.</typeparam>
    /// <param name="document">The opened document; ownership passes to the result.</param>
    /// <param name="describe">Reads the facts about the document, given the size of the file.</param>
    /// <param name="input">Where the bytes come from.</param>
    /// <returns>The opened source.</returns>
    private static OpenedSource KeepOpen<T>(T document, Func<T, long, SourceInfo> describe, SourceInput input)
        where T : IDisposable
    {
        try
        {
            var bytes = Read(input.Name, null, () => input.Length);
            return new OpenedSource(describe(document, bytes), document);
        }
        catch
        {
            document.Dispose();
            throw;
        }
    }

    /// <summary>
    ///     Opens a source, wherever its bytes come from, so that its pages can be loaded.
    /// </summary>
    /// <param name="input">Where the bytes come from.</param>
    /// <param name="info">The facts about the source, from <see cref="ProbeInput"/>.</param>
    /// <param name="options">The loading options.</param>
    /// <param name="context">The hooks of the caller.</param>
    /// <param name="opened">The source as <see cref="OpenInput"/> opened it, whose parsed document is reused, or <see langword="null"/> to parse it again.</param>
    /// <returns>The page source, which the caller disposes.</returns>
    /// <exception cref="ViewerException">See <see cref="OpenPages(SourceInfo, SourceOptions)"/>.</exception>
    internal static PageSource OpenInputPages(SourceInput input, SourceInfo info, SourceOptions options, LoadContext context, OpenedSource? opened = null)
    {
        // The options are checked before the source is opened, so a mistake costs no I/O; the policy must be the one the
        // source was probed with, so no referenced file is ever read under another policy than the operation's
        ValidateOptions(options);
        RequireProbePolicy(info, options.FileAccess);
        return info.Format switch
        {
            SourceKind.Png or SourceKind.Jpeg or SourceKind.Bmp or SourceKind.Tiff or SourceKind.Gif or SourceKind.Jpeg2000
                or SourceKind.Svg => new ImagePageSource(info, options, input, context),
            SourceKind.Pdf => PdfPageSource.Open(input, info, options, context, opened),
            SourceKind.Pptx => PptxPageSource.Open(input, info, options, context, opened),
            SourceKind.Vsdx => VsdxPageSource.Open(input, info, options, context, opened),
            SourceKind.Scad => ScadPageSource.Open(input, info, options, context),
            SourceKind.VegaLite => VegaLitePageSource.Open(input, info, options, context),
            SourceKind.Mermaid => MermaidPageSource.Open(input, info, options, context),
            SourceKind.PlantUml => PlantUmlPageSource.Open(input, info, options, context),
            SourceKind.MathMl => MathMlPageSource.Open(input, info, options, context),
            _ => throw UnhandledKind(info.Format)
        };
    }

    /// <summary>
    ///     A source opened for loading its pages, one at a time.
    /// </summary>
    /// <remarks>
    ///     The class cannot be derived from outside the library: the kinds of source are the ones the loader knows.
    ///     Dispose the page source when the pages are read. A page that <see cref="ReadPage"/> returned does not depend
    ///     on the source, so it stays valid after the source is disposed; dispose each page too.
    /// </remarks>
    public abstract class PageSource : IDisposable
    {
        /// <summary>
        ///     Whether the warnings about the fragment of the input were added to a page already.
        /// </summary>
        private bool _fragmentNotesReported;

        /// <summary>
        ///     Initializes a new instance of the <see cref="PageSource"/> class.
        /// </summary>
        /// <param name="info">The facts about the file.</param>
        /// <param name="options">The loading options.</param>
        /// <param name="input">Where the bytes of the source come from.</param>
        /// <param name="context">The hooks of the caller.</param>
        private protected PageSource(SourceInfo info, SourceOptions options, SourceInput input, LoadContext context)
        {
            Info = info;
            Options = options;
            Input = input;
            Context = context;
        }

        /// <summary>
        ///     Gets the facts about the file.
        /// </summary>
        public SourceInfo Info { get; }

        /// <summary>
        ///     Gets the loading options.
        /// </summary>
        protected SourceOptions Options { get; }

        /// <summary>
        ///     Gets where the bytes of the source come from.
        /// </summary>
        private protected SourceInput Input { get; }

        /// <summary>
        ///     Gets the hooks of the caller: cancellation, the pixel budget and the resolver of nested pictures.
        /// </summary>
        private protected LoadContext Context { get; }

        /// <summary>
        ///     Loads one page.
        /// </summary>
        /// <param name="page">The 1-based page number.</param>
        /// <returns>The loaded page; the caller disposes it.</returns>
        /// <exception cref="ViewerException">
        ///     Thrown with code <c>page-out-of-range</c> when <paramref name="page"/> is not a page of the source, and
        ///     for the failures described at <see cref="SourceLoader.Load(string, SourceOptions)"/>.
        /// </exception>
        /// <exception cref="OperationCanceledException">Thrown when the caller canceled the load.</exception>
        /// <exception cref="ImageSources.ImageSourceBudgetException">Thrown when the caller's pixel budget cannot hold the page.</exception>
        public LoadedSource ReadPage(int page)
        {
            CheckPage(Info, page);
            Context.CancellationToken.ThrowIfCancellationRequested();
            var loaded = LoadPageCore(page);

            // The warnings about the fragment of the input are reported once, with the first page that is loaded
            if (!_fragmentNotesReported && Info.Selection is { Diagnostics.Count: > 0 } selection)
            {
                _fragmentNotesReported = true;
                loaded = loaded with { Diagnostics = [.. selection.Diagnostics, .. loaded.Diagnostics] };
            }

            return loaded;
        }

        /// <inheritdoc />
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        /// <summary>
        ///     Loads a page that is known to exist.
        /// </summary>
        /// <param name="page">The 1-based page number.</param>
        /// <returns>The loaded page.</returns>
        protected abstract LoadedSource LoadPageCore(int page);

        /// <summary>
        ///     Releases what the source holds.
        /// </summary>
        /// <param name="disposing"><see langword="true"/> when called from <see cref="Dispose()"/>.</param>
        protected virtual void Dispose(bool disposing)
        {
        }
    }

    /// <summary>
    ///     A single-image source (a raster image or an SVG drawing), which has one page.
    /// </summary>
    private sealed class ImagePageSource : PageSource
    {
        /// <summary>
        ///     Initializes a new instance of the <see cref="ImagePageSource"/> class.
        /// </summary>
        /// <param name="info">The facts about the file.</param>
        /// <param name="options">The loading options.</param>
        /// <param name="input">Where the bytes of the source come from.</param>
        /// <param name="context">The hooks of the caller.</param>
        public ImagePageSource(SourceInfo info, SourceOptions options, SourceInput input, LoadContext context)
            : base(info, options, input, context)
        {
        }

        /// <inheritdoc />
        protected override LoadedSource LoadPageCore(int page)
        {
            return Info.Format == SourceKind.Svg ? LoadSvg(Info, Options, Input, Context) : LoadRaster(Info, Options, Input, Context);
        }
    }

    /// <summary>
    ///     Gets the options that load a source into a box of a given size.
    /// </summary>
    /// <param name="info">The facts about the source.</param>
    /// <param name="options">The loading options.</param>
    /// <param name="width">The width of the box in pixels.</param>
    /// <param name="height">The height of the box in pixels.</param>
    /// <returns>
    ///     For a vector source (see <see cref="SourceKindExtensions.IsVector"/>), a copy of <paramref name="options"/>
    ///     whose <see cref="SourceOptions.Width"/> and <see cref="SourceOptions.Height"/> are the box and whose
    ///     <see cref="SourceOptions.Scale"/> is cleared, so that the source is rendered sharply at the box (a document
    ///     page is fitted inside it and centered, an SVG follows its own aspect-ratio rule, and a model fills it).
    ///     For a raster source, <paramref name="options"/> unchanged: the caller fits the loaded pixels with
    ///     <see cref="Surface.FitInto"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="info"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    internal static SourceOptions BoxOptions(SourceInfo info, SourceOptions options, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(options);

        return info.Format.IsVector()
            ? options with { Width = width, Height = height, Scale = null }
            : options;
    }

    /// <summary>
    ///     Checks that a page exists in a source.
    /// </summary>
    /// <param name="info">The facts about the file.</param>
    /// <param name="page">The 1-based page number (the first page is 1).</param>
    /// <exception cref="ViewerException">Thrown with code <c>page-out-of-range</c> when the source has no such page.</exception>
    /// <remarks>
    ///     <see cref="Load(SourceInfo, SourceOptions)"/> and the operations of this namespace check the page themselves
    ///     before they decode anything; call this method first only to get the same <c>page-out-of-range</c> error earlier,
    ///     for example before you create an output folder.
    /// </remarks>
    public static void CheckPage(SourceInfo info, int page)
    {
        ArgumentNullException.ThrowIfNull(info);

        if (page < 1 || page > info.PageCount)
        {
            var pages = info.PageCount == 1 ? "has 1 page" : $"has {info.PageCount} pages";
            throw new ViewerException(
                ErrorCodes.PageOutOfRange,
                $"Page {page} does not exist: '{info.Path}' {pages}.",
                "Pages are numbered from 1.");
        }
    }

    /// <summary>
    ///     Creates the exception for a source kind that the loader has no case for: a defect, since every kind of
    ///     <see cref="SourceKind"/> is handled.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The exception to throw; it is not a <see cref="ViewerException"/>, so the entry point reports it as unexpected.</returns>
    private static InvalidOperationException UnhandledKind(SourceKind kind)
    {
        return new InvalidOperationException($"The source kind {kind} is not handled by the source loader.");
    }

    /// <summary>
    ///     Computes the size an image is produced at from its natural size and the sizing options.
    /// </summary>
    /// <param name="path">The path of the source, for messages.</param>
    /// <param name="naturalWidth">The natural width in pixels.</param>
    /// <param name="naturalHeight">The natural height in pixels.</param>
    /// <param name="options">The options: scale, width, and height.</param>
    /// <returns>The width and height in pixels, each at least 1.</returns>
    /// <exception cref="ViewerException">Thrown with code <c>size-limit</c> when a side would exceed <see cref="Surface.MaxDimension"/>.</exception>
    /// <remarks>
    ///     A scale multiplies both sides; a width alone keeps the aspect ratio; a height alone keeps the aspect
    ///     ratio; both together are exact; with no sizing option the natural size is kept. Results are rounded to
    ///     the nearest pixel (half away from zero).
    /// </remarks>
    internal static (int Width, int Height) ComputeTargetSize(string path, int naturalWidth, int naturalHeight, SourceOptions options)
    {
        double width = naturalWidth;
        double height = naturalHeight;
        if (options.Scale is { } scale)
        {
            width = naturalWidth * scale;
            height = naturalHeight * scale;
        }
        else if (options.Width is { } w && options.Height is { } h)
        {
            width = w;
            height = h;
        }
        else if (options.Width is { } onlyWidth)
        {
            width = onlyWidth;
            height = (double)naturalHeight * onlyWidth / naturalWidth;
        }
        else if (options.Height is { } onlyHeight)
        {
            height = onlyHeight;
            width = (double)naturalWidth * onlyHeight / naturalHeight;
        }

        width = Math.Max(1, Math.Round(width, MidpointRounding.AwayFromZero));
        height = Math.Max(1, Math.Round(height, MidpointRounding.AwayFromZero));
        if (width > Surface.MaxDimension || height > Surface.MaxDimension)
        {
            var size = string.Create(CultureInfo.InvariantCulture, $"{width:0.#}x{height:0.#}");
            if (options.Width != null || options.Height != null)
            {
                throw new ViewerException(
                    ErrorCodes.SizeLimit,
                    $"The requested size of {size} pixels is larger than the maximum of {Surface.MaxDimension} pixels per side.",
                    "Use a smaller scale, width, or height.");
            }

            // The size follows the natural size, so the scale that fits is suggested
            var fit = FitScale(naturalWidth, naturalHeight);
            var exception = new ViewerException(
                ErrorCodes.SizeLimit,
                options.Scale != null
                    ? $"The requested size of {size} pixels is larger than the maximum of {Surface.MaxDimension} pixels per side; a scale of {fit} or less fits."
                    : $"'{path}' is {size} pixels, which is larger than the maximum of {Surface.MaxDimension} pixels per side; a scale of {fit} or less fits.",
                $"Use a scale of {fit} or less, or a smaller width or height.");
            exception.Data[FitScaleDataKey] = fit;
            throw exception;
        }

        return ((int)width, (int)height);
    }


    /// <summary>
    ///     Computes the scale that fits a natural size into the maximum image size, for the message of a <c>size-limit</c> error.
    /// </summary>
    /// <param name="naturalWidth">The natural width in pixels, at least 1.</param>
    /// <param name="naturalHeight">The natural height in pixels, at least 1.</param>
    /// <returns>
    ///     <see cref="Surface.MaxDimension"/> divided by the larger side, rounded down to two significant digits (14374 pixels
    ///     gives <c>0.56</c>, 20000 pixels <c>0.4</c>), so the scaled size is never larger than the maximum; written with
    ///     invariant digits and without trailing zeros.
    /// </returns>
    internal static string FitScale(int naturalWidth, int naturalHeight)
    {
        var exact = (double)Surface.MaxDimension / Math.Max(1, Math.Max(naturalWidth, naturalHeight));
        var exponent = (int)Math.Floor(Math.Log10(exact));
        var step = Math.Pow(10, exponent - 1);
        var fit = Math.Floor(exact / step) * step;
        var decimals = Math.Max(0, 1 - exponent);
        var text = fit.ToString("F" + decimals.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        return decimals > 0 ? text.TrimEnd('0').TrimEnd('.') : text;
    }

    /// <summary>
    ///     Refuses an image whose stored size is larger than the maximum, before it is decoded.
    /// </summary>
    /// <param name="info">The facts about the source.</param>
    /// <exception cref="ViewerException">Thrown with code <c>size-limit</c> when a side exceeds <see cref="Surface.MaxDimension"/>.</exception>
    private static void EnsureStoredSizeSupported(SourceInfo info)
    {
        if (info.Width > Surface.MaxDimension || info.Height > Surface.MaxDimension)
        {
            throw new ViewerException(
                ErrorCodes.SizeLimit,
                $"'{info.Path}' is {info.Width}x{info.Height} pixels, which is larger than the maximum of {Surface.MaxDimension} pixels per side.");
        }
    }

    /// <summary>
    ///     Formats a color as <c>#RRGGBB</c>, or <c>#RRGGBBAA</c> when it is not opaque.
    /// </summary>
    /// <param name="color">The color.</param>
    /// <returns>The text.</returns>
    public static string FormatColor(Rgba32 color)
    {
        return color.A == 255
            ? $"#{color.R:X2}{color.G:X2}{color.B:X2}"
            : $"#{color.R:X2}{color.G:X2}{color.B:X2}{color.A:X2}";
    }

    /// <summary>
    ///     Creates an operation record from alternating names and values.
    /// </summary>
    /// <param name="op">The operation name.</param>
    /// <param name="fields">The parameters, in the order they are written.</param>
    /// <returns>The record.</returns>
    internal static AppliedOperation Operation(string op, params (string Name, object Value)[] fields)
    {
        return new AppliedOperation(op, fields.Select(f => new KeyValuePair<string, object>(f.Name, f.Value)).ToList());
    }

    /// <summary>
    ///     Runs a read of a source file, mapping the library exceptions that mean "bad input" to a
    ///     <see cref="ViewerException"/>.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="path">The path of the file, for messages.</param>
    /// <param name="kind">The kind being read, for messages, or <see langword="null"/> when it is not known yet.</param>
    /// <param name="action">The read.</param>
    /// <returns>The result of <paramref name="action"/>.</returns>
    /// <exception cref="ViewerException">Thrown for the allow-listed exceptions of <see cref="MapFailure"/>.</exception>
    /// <remarks>
    ///     This is deliberately not a catch-all: an exception that <see cref="MapFailure"/> does not map (a null reference,
    ///     an index out of range, an out-of-memory failure) is a defect and is re-thrown with its own stack to the entry
    ///     point, which reports and re-throws it.
    /// </remarks>
    internal static T Read<T>(string path, SourceKind? kind, Func<T> action)
    {
        try
        {
            return action();
        }
        catch (Exception ex)
        {
            // A failure the mapping does not know is a defect and keeps its own stack
            var mapped = MapFailure(ex, path, kind);
            if (mapped is null)
            {
                throw;
            }

            throw mapped;
        }
    }

    /// <summary>
    ///     Maps a library exception that means "bad input" to the <see cref="ViewerException"/> with its stable code: the one
    ///     mapping of the failures of a source that the command-line tool and <c>CanvasNetViewer.Render</c> share.
    /// </summary>
    /// <param name="exception">The failure.</param>
    /// <param name="path">The path or name of the file, for messages and for the location of malformed XML.</param>
    /// <param name="kind">The kind being read, for messages, or <see langword="null"/> when it is not known.</param>
    /// <returns>
    ///     The exception to throw, whose inner exception is <paramref name="exception"/> and whose
    ///     <see cref="ViewerException.Location"/> and <see cref="ViewerException.DetailCode"/> come from it (see
    ///     <see cref="DescribeSourceFailure"/>), or <see langword="null"/> when the failure is not an allow-listed one.
    ///     The allow-list, in order: a missing file or directory (<c>input-not-found</c>), an access failure
    ///     (<c>input-unreadable</c>), an unsupported feature - <see cref="UnsupportedImageFeatureException"/>,
    ///     <see cref="PptxUnsupportedFeatureException"/>, <see cref="VsdxUnsupportedFeatureException"/>, and
    ///     <see cref="ScadUnsupportedFeatureException"/> (<c>unsupported-feature</c>), a syntax error of a model -
    ///     <see cref="ScadSyntaxException"/> - or a failure of its evaluation - <see cref="ScadEvaluationException"/>
    ///     (<c>scad-error</c>, or <c>budget-exceeded</c> or <c>file-access-denied</c>; see <see cref="MapScadEvaluation"/>),
    ///     <see cref="VegaLiteUnsupportedFeatureException"/> (<c>unsupported-feature</c>), an invalid chart specification -
    ///     <see cref="VegaLiteSpecException"/> - or a chart that cannot be rendered - <see cref="VegaLiteRenderException"/>
    ///     (<c>vega-lite-error</c>, or <c>budget-exceeded</c> or <c>file-access-denied</c>; see
    ///     <see cref="MapVegaLiteRender"/>), <see cref="MermaidUnsupportedFeatureException"/> (<c>unsupported-feature</c>), a
    ///     diagram that is not valid - <see cref="MermaidSyntaxException"/> - or that cannot be laid out or drawn -
    ///     <see cref="MermaidRenderException"/> (<c>mermaid-error</c> with the hint of the library, or
    ///     <c>budget-exceeded</c>; see <see cref="MapMermaid"/>), <see cref="PlantUmlUnsupportedFeatureException"/>
    ///     (<c>unsupported-feature</c>), a PlantUML diagram that is not valid or whose include cannot be read -
    ///     <see cref="PlantUmlSyntaxException"/> - or that cannot be laid out or drawn - <see cref="PlantUmlRenderException"/>
    ///     (<c>plantuml-error</c> with the hint of the library, <c>budget-exceeded</c>, or <c>file-access-denied</c>; see
    ///     <see cref="MapPlantUml"/>), <see cref="MathMlUnsupportedFeatureException"/> (<c>unsupported-feature</c>), a MathML
    ///     equation that is not valid - <see cref="MathMlSyntaxException"/> - or that cannot be laid out or drawn -
    ///     <see cref="MathMlRenderException"/> (<c>mathml-error</c> with the hint of the library, or <c>budget-exceeded</c>;
    ///     see <see cref="MapMathMl"/>), invalid, truncated, or malformed data - <see cref="InvalidDataException"/>,
    ///     <see cref="XmlException"/>, <see cref="EndOfStreamException"/>, and <see cref="FormatException"/>
    ///     (<c>corrupt-input</c>), and any other I/O failure (<c>input-unreadable</c>).
    /// </returns>
    /// <remarks>
    ///     The order matters: the unsupported features of Mermaid, PlantUML, and MathML are <see cref="IOException"/>s and
    ///     their syntax errors are <see cref="FormatException"/>s, so they come before the general mappings. A truncated or
    ///     garbage file that produces an exception outside the list is a gap in the list and is fixed by extending it.
    ///     No hint names an option of the command-line tool, so the result fits every caller.
    /// </remarks>
    internal static ViewerException? MapFailure(Exception exception, string path, SourceKind? kind)
    {
        var what = kind?.ToFormatName() ?? "image";
        switch (exception)
        {
            case FileNotFoundException or DirectoryNotFoundException:
                return new ViewerException(ErrorCodes.InputNotFound, $"'{path}' does not exist.", "Check the path.", exception);

            case UnauthorizedAccessException:
                return new ViewerException(ErrorCodes.InputUnreadable, $"'{path}' cannot be read: {OneLine(exception.Message)}", null, exception);

            case UnsupportedImageFeatureException or PptxUnsupportedFeatureException or VsdxUnsupportedFeatureException:
                {
                    var feature = DescribeSourceFailure(exception, path).Detail ?? string.Empty;
                    var named = feature.Length > 0 ? $" ({feature})" : string.Empty;
                    return SourceFailure(
                        ErrorCodes.UnsupportedFeature,
                        $"'{path}' uses a {what} feature that is not supported{named}: {OneLine(exception.Message)}",
                        null,
                        exception,
                        path);
                }

            case ScadUnsupportedFeatureException scad:
                // The message of the library already names the file and the position
                return SourceFailure(
                    ErrorCodes.UnsupportedFeature,
                    $"The SCAD model uses a feature that is not supported ({scad.Feature}): {OneLine(scad.Message)}",
                    StrictModeHint,
                    scad,
                    path);

            case ScadSyntaxException scad:
                return SourceFailure(ErrorCodes.ScadError, $"SCAD syntax error: {OneLine(scad.Message)}", null, scad, path);

            case ScadEvaluationException scad:
                return MapScadEvaluation(scad);

            case VegaLiteUnsupportedFeatureException chart:
                // The message of the library already names the file, the position, and the pointer
                return SourceFailure(
                    ErrorCodes.UnsupportedFeature,
                    $"The Vega-Lite chart uses a feature that is not supported ({chart.Feature}): {OneLine(chart.Message)}",
                    StrictModeHint,
                    chart,
                    path);

            case VegaLiteSpecException chart:
                return SourceFailure(ErrorCodes.VegaLiteError, $"Vega-Lite specification error: {OneLine(chart.Message)}", null, chart, path);

            case VegaLiteRenderException chart:
                return MapVegaLiteRender(chart);

            case MermaidUnsupportedFeatureException diagram:
                // An IOException, so it comes before the input-unreadable mapping; the message already names the file and the position
                return SourceFailure(
                    ErrorCodes.UnsupportedFeature,
                    $"The Mermaid diagram uses a feature that is not supported ({diagram.Feature}): {OneLine(diagram.Message)}",
                    diagram.Hint is { } mermaidHint ? $"{mermaidHint}. {StrictModeHint}" : StrictModeHint,
                    diagram,
                    path);

            case MermaidSyntaxException diagram:
                // A FormatException, so it comes before the corrupt-input mapping
                return MapMermaid(diagram.Code, "syntax", Named(path, diagram.Message, diagram.Location.IsKnown), diagram.Hint, diagram);

            case MermaidRenderException diagram:
                return MapMermaid(diagram.Code, "render", Named(path, diagram.Message, diagram.Location.IsKnown), diagram.Hint, diagram);

            case PlantUmlUnsupportedFeatureException diagram:
                // An IOException, so it comes before the input-unreadable mapping; the message already names the file and the position
                return SourceFailure(
                    ErrorCodes.UnsupportedFeature,
                    $"The PlantUML diagram uses a feature that is not supported ({diagram.Feature}): {OneLine(diagram.Message)}",
                    diagram.Hint is { } plantUmlHint ? $"{plantUmlHint}. {StrictModeHint}" : StrictModeHint,
                    diagram,
                    path);

            case PlantUmlSyntaxException diagram:
                // A FormatException, so it comes before the corrupt-input mapping
                return MapPlantUml(diagram.Code, "syntax", Named(path, diagram.Message, diagram.Location.IsKnown), diagram.Hint, diagram);

            case PlantUmlRenderException diagram:
                return MapPlantUml(diagram.Code, "render", Named(path, diagram.Message, diagram.Location.IsKnown), diagram.Hint, diagram);

            case MathMlUnsupportedFeatureException equation:
                // An IOException, so it comes before the input-unreadable mapping; the message already names the file and the position
                return SourceFailure(
                    ErrorCodes.UnsupportedFeature,
                    $"The MathML equation uses a feature that is not supported ({equation.Feature}): {OneLine(equation.Message)}",
                    equation.Hint is { } mathMlHint ? $"{mathMlHint}. {StrictModeHint}" : StrictModeHint,
                    equation,
                    path);

            case MathMlSyntaxException equation:
                // A FormatException, so it comes before the corrupt-input mapping
                return MapMathMl(equation.Code, "syntax", Named(path, equation.Message, equation.Location.IsKnown), equation.Hint, equation);

            case MathMlRenderException equation:
                return MapMathMl(equation.Code, "render", Named(path, equation.Message, equation.Location.IsKnown), equation.Hint, equation);

            case InvalidDataException or XmlException or EndOfStreamException or FormatException:
                return SourceFailure(ErrorCodes.CorruptInput, $"'{path}' is not a valid {what} file: {OneLine(exception.Message)}", null, exception, path);

            case IOException:
                return new ViewerException(ErrorCodes.InputUnreadable, $"'{path}' cannot be read: {OneLine(exception.Message)}", null, exception);

            default:
                return null;
        }
    }

    /// <summary>
    ///     Creates the <see cref="ViewerException"/> of a failure of the source of a file, with the location and the detail
    ///     code the failure carries.
    /// </summary>
    /// <param name="code">The stable error code; one of the <see cref="ErrorCodes"/> constants.</param>
    /// <param name="message">The message.</param>
    /// <param name="hint">The hint, or <see langword="null"/>.</param>
    /// <param name="failure">The exception of the library; it becomes the inner exception.</param>
    /// <param name="path">The path or name of the file, the file of the location of malformed XML; or <see langword="null"/>.</param>
    /// <returns>The exception to throw.</returns>
    internal static ViewerException SourceFailure(string code, string message, string? hint, Exception failure, string? path = null)
    {
        var (location, detail) = DescribeSourceFailure(failure, path);
        return new ViewerException(code, message, hint, failure) { Location = location, DetailCode = detail };
    }

    /// <summary>
    ///     Reads where a failure of a format library is in the source and the code the library gave it.
    /// </summary>
    /// <param name="failure">The failure.</param>
    /// <param name="path">The path or name of the file, the file of the location of malformed XML; or <see langword="null"/>.</param>
    /// <returns>
    ///     The location and the detail code, each <see langword="null"/> when the failure has none: the location and the
    ///     <c>Code</c> of a Mermaid, PlantUML, MathML, or OpenSCAD failure; the location (with the JSON pointer) of a Vega-Lite
    ///     specification or render failure, which the library gives no code; the location and the feature of an unsupported
    ///     feature (the Office and raster libraries give no location); the line and the column of the
    ///     <see cref="XmlException"/> found in the chain of a failure of SVG markup (no detail code).
    /// </returns>
    internal static (ImageDiagnosticLocation? Location, string? Detail) DescribeSourceFailure(Exception failure, string? path)
    {
        switch (failure)
        {
            case MermaidSyntaxException ex: return (ToMermaidLocation(ex.Location), ex.Code);
            case MermaidRenderException ex: return (ToMermaidLocation(ex.Location), ex.Code);
            case MermaidUnsupportedFeatureException ex: return (ToMermaidLocation(ex.Location), ex.Feature);
            case PlantUmlSyntaxException ex: return (ToPlantUmlLocation(ex.Location), ex.Code);
            case PlantUmlRenderException ex: return (ToPlantUmlLocation(ex.Location), ex.Code);
            case PlantUmlUnsupportedFeatureException ex: return (ToPlantUmlLocation(ex.Location), ex.Feature);
            case MathMlSyntaxException ex: return (ToMathMlLocation(ex.Location), ex.Code);
            case MathMlRenderException ex: return (ToMathMlLocation(ex.Location), ex.Code);
            case MathMlUnsupportedFeatureException ex: return (ToMathMlLocation(ex.Location), ex.Feature);
            case ScadSyntaxException ex: return (ToScadLocation(ex.Location), ex.Code);
            case ScadEvaluationException ex: return (ToScadLocation(ex.Location), ex.Code);
            case ScadUnsupportedFeatureException ex: return (ToScadLocation(ex.Location), ex.Feature);
            case VegaLiteSpecException ex: return (ToVegaLiteLocation(ex.Location), null);
            case VegaLiteRenderException ex: return (ToVegaLiteLocation(ex.Location), null);
            case VegaLiteUnsupportedFeatureException ex: return (ToVegaLiteLocation(ex.Location), ex.Feature);
            case UnsupportedImageFeatureException ex: return (null, ex.Feature);
            case PptxUnsupportedFeatureException ex: return (null, ex.Feature);
            case VsdxUnsupportedFeatureException ex: return (null, ex.Feature);
        }

        // Malformed SVG markup: the codec keeps the XML failure, which knows the line and the column, in its chain
        for (var current = failure; current is not null; current = current.InnerException)
        {
            if (current is XmlException { LineNumber: > 0 } xml)
            {
                int? column = xml.LinePosition > 0 ? xml.LinePosition : null;
                return (new ImageDiagnosticLocation(path, xml.LineNumber, column, null), null);
            }
        }

        return (null, null);
    }

    /// <summary>
    ///     Reduces a library message to one line, so that an error stays a single concise line.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <returns>The first line of the message, without trailing whitespace.</returns>
    private static string OneLine(string message)
    {
        var end = message.IndexOfAny(['\r', '\n']);
        return (end < 0 ? message : message[..end]).TrimEnd();
    }
}
