using System.Runtime.ExceptionServices;
using System.Text.RegularExpressions;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.Svg;
using DemaConsulting.FileScope;

namespace DemaConsulting.CanvasNet.Viewer.Imaging;

/// <summary>
///     The pictures an SVG file embeds with <c>&lt;image href="..."&gt;</c> and the pictures the <c>image</c> marks of a Vega-Lite chart show (<c>"url"</c>): models, charts,
///     other SVG files, pages of documents, and rasters.
/// </summary>
/// <remarks>
///     <para>
///         The SVG library never reads a file for an <c>image</c> reference on its own; it asks the
///         <see cref="IImageResolver"/> that <see cref="SvgLoadOptions.ImageResolver"/> carries. The loader hands it the
///         resolver of <see cref="CanvasNetViewer.CreateImageResolver(string, FolderImageResolverOptions?)"/>, based at
///         the folder of the SVG file the user named and under <see cref="SourceOptions.FileAccess"/>, so the
///         file-access policy, the limits, the dispatch by file name
///         extension and the nesting of SVG files are the library's (see <c>CanvasNetViewer.Extensions</c> for the
///         linkable types). This file only wires that resolver into the loader: it maps what the resolver reports to
///         the loader's notes, text and operations, and applies the loader-only policy of <c>--strict</c> and of the
///         error codes.
///     </para>
///     <para>
///         A reference that cannot be resolved (missing, a network URL, an unknown format, a cycle, or over a limit) is a
///         warning <c>svg-image-unresolved</c> and draws nothing, a reference the file-access policy denies is the warning
///         <c>image-access-denied</c>, and a picture that is too large for the pixel budget is <c>svg-image-too-large</c>;
///         with <see cref="SourceOptions.Strict"/> a denied reference is the error <c>file-access-denied</c>, the others an
///         <c>unsupported-feature</c> error, and so is a link whose
///         fragment cannot be used (<c>image-fragment-invalid</c>) or that asks for a page the document does not have
///         (<c>image-page-out-of-range</c>), which are not drawn either; an unknown or repeated fragment parameter
///         (<c>image-fragment-unknown-parameter</c>, <c>image-fragment-duplicate-parameter</c>) is a warning only. A
///         file that is found but is
///         broken (corrupt, a model with a syntax error, a chart with a bad specification) is an error that names both
///         files.
///     </para>
/// </remarks>
public static partial class SourceLoader
{
    /// <summary>
    ///     The pattern of the message of an unresolved reference: the link and the reason.
    /// </summary>
    private static readonly Regex UnresolvedMessage = new(
        "^image '(?<href>.*)' was not drawn: (?<reason>.*)$",
        RegexOptions.CultureInvariant | RegexOptions.Singleline,
        TimeSpan.FromSeconds(1));

    /// <summary>
    ///     The embedded pictures of one SVG file that is rendered: the resolver that serves it and the mapping of what
    ///     the resolver reports.
    /// </summary>
    internal sealed class SvgImages
    {
        /// <summary>
        ///     The name of the SVG file being rendered, for messages.
        /// </summary>
        private readonly string _svgName;

        /// <summary>
        ///     Initializes a new instance of the <see cref="SvgImages"/> class.
        /// </summary>
        /// <param name="svgPath">The path of the SVG file being rendered; the folder of the file is the base of its links.</param>
        /// <param name="options">The loading options of the SVG file, whose file-access policy judges the links.</param>
        /// <param name="vectorSink">The sink that takes the SVG of the links the flatten keeps as vector, or <see langword="null"/> for pixels only.</param>
        public SvgImages(string svgPath, SourceOptions options, VectorSink? vectorSink = null)
        {
            var fullPath = Path.GetFullPath(svgPath);
            _svgName = Path.GetFileName(fullPath);
            var folder = Path.GetDirectoryName(fullPath) ?? Path.GetPathRoot(fullPath) ?? fullPath;
            var resolverOptions = new FolderImageResolverOptions { ThrowOnUnsupportedFeature = options.Strict, FileAccess = options.FileAccess };
            Resolver = vectorSink is null
                ? CanvasNetViewer.CreateImageResolver(folder, resolverOptions)
                : CanvasNetViewer.CreateImageResolver(folder, resolverOptions, vectorSink);
        }

        /// <summary>
        ///     Initializes a new instance of the <see cref="SvgImages"/> class for a drawing whose links are read through a
        ///     FileScope resolver.
        /// </summary>
        /// <param name="svgName">The name of the drawing, for messages (its logical location).</param>
        /// <param name="resources">The resolver that reads the linked files.</param>
        /// <param name="referrer">The logical location of the drawing: its folder is the base of its links.</param>
        /// <param name="strict">Whether a feature a linked file uses that cannot be drawn is an error.</param>
        /// <param name="cancellationToken">The token that stops the resolver.</param>
        /// <param name="vectorSink">The sink that takes the SVG of the links the flatten keeps as vector.</param>
        /// <param name="maxDecodedPixels">The pixel budget of the pictures the resolver draws, or <see langword="null"/> for its default.</param>
        /// <param name="limits">The resource limits of a chart or a diagram, or <see langword="null"/> for the library defaults.</param>
        public SvgImages(
            string svgName,
            IResourceResolver resources,
            ContentLocation referrer,
            bool strict,
            CancellationToken cancellationToken,
            long? maxDecodedPixels,
            SourceLimits? limits,
            VectorSink vectorSink)
        {
            _svgName = svgName;

            // The resolver reads every file, so the policy of the options is not used (it stays the default)
            var options = new FolderImageResolverOptions
            {
                ThrowOnUnsupportedFeature = strict,
                CancellationToken = cancellationToken,
                FileAccess = Files.FileAccessPolicy.AllowAll
            };
            if (maxDecodedPixels is { } pixels)
            {
                options = options with { MaxDecodedPixels = pixels };
            }

            Resolver = CanvasNetViewer.CreateImageResolver(resources, referrer, options, vectorSink, limits);
        }

        /// <summary>
        ///     Gets the resolver for <see cref="SvgLoadOptions.ImageResolver"/>.
        /// </summary>
        public FolderImageResolver Resolver { get; }

        /// <summary>
        ///     Gets the notes reported for the embedded files: unresolved references and the notes of the files themselves.
        /// </summary>
        /// <returns>The notes, in the order they were reported.</returns>
        public List<ImageDiagnostic> Notes()
        {
            return [.. Resolver.Diagnostics.Select(ToImageDiagnostic)];
        }

        /// <summary>
        ///     Converts a note of the resolver to the note shape of the loader, keeping every member.
        /// </summary>
        /// <param name="note">The note of the resolver.</param>
        /// <returns>The note with the same source, severity, code, message, page, detail, location and origin.</returns>
        internal static ImageDiagnostic ToImageDiagnostic(ImageSourceDiagnostic note)
        {
            return new ImageDiagnostic(note.Source, SeverityName(note.Severity), note.Code, note.Message, note.Page)
            {
                Detail = note.Detail,
                Location = note.Location,
                Origin = note.Origin
            };
        }

        /// <summary>
        ///     Gets one <c>embed</c> operation for every file the SVG file itself embedded and that was drawn.
        /// </summary>
        /// <returns>The operations; files embedded by embedded SVG files are not listed.</returns>
        public List<AppliedOperation> Operations()
        {
            return [.. Resolver.Embedded
                .Where(e => e.Depth == 0)
                .Select(e => Operation("embed", ("href", e.Href), ("format", e.Format), ("width", e.Width), ("height", e.Height)))];
        }

        /// <summary>
        ///     Applies the <c>--strict</c> policy: a reference that was not drawn, whose picture is too large for the
        ///     pixel budget, whose fragment cannot be used, or that names a page the document does not have, is an error;
        ///     a fragment parameter that is unknown or given twice is only a warning.
        /// </summary>
        /// <exception cref="ViewerException">
        ///     Thrown for the first such reference, with code <c>file-access-denied</c> when the file-access policy denied
        ///     it and <c>unsupported-feature</c> otherwise.
        /// </exception>
        public void ThrowForUnresolved()
        {
            ThrowForUnresolved(Resolver.Diagnostics, _svgName, false);
        }

        /// <summary>
        ///     Applies the <c>--strict</c> policy to the notes of a resolver that served a whole render, for a render that
        ///     does not own the resolver of its nested pictures (the embedding path of <c>CanvasNetViewer</c>).
        /// </summary>
        /// <param name="notes">The notes the shared resolver collected, from every level of the render.</param>
        /// <param name="svgName">The name of the file that was rendered.</param>
        /// <param name="nameHolder">
        ///     <see langword="true"/> to name the file that holds the link (the last file of the note's origin) instead of
        ///     <paramref name="svgName"/>.
        /// </param>
        /// <exception cref="ViewerException">
        ///     Thrown for the first reference that was not drawn, with code <c>file-access-denied</c> when the file-access
        ///     policy denied it and <c>unsupported-feature</c> otherwise; when every reference was drawn, thrown with
        ///     <c>svg-binding-failed</c> for the first position binding of a nested SVG file that was not resolved.
        /// </exception>
        internal static void ThrowForUnresolved(IEnumerable<ImageSourceDiagnostic> notes, string svgName, bool nameHolder = true)
        {
            var list = notes.ToList();
            var unresolved = list.FirstOrDefault(
                d => d.Code is FolderImageResolver.UnresolvedCode
                    or FolderImageResolver.AccessDeniedCode
                    or FolderImageResolver.TooLargeCode
                    or FolderImageResolver.FragmentInvalidCode
                    or FolderImageResolver.PageOutOfRangeCode);
            if (unresolved == null)
            {
                // A position binding of a nested SVG file that was not resolved is an error too, checked only after the
                // pictures that were not drawn, so a denied picture stays file-access-denied
                ThrowForFailedBindings(list.Select(ToImageDiagnostic), svgName);
                return;
            }

            // The file that holds the link is the last one of the chain the note came through
            var holder = nameHolder && unresolved.Origin.Count > 0 ? unresolved.Origin[^1] : svgName;
            var match = UnresolvedMessage.Match(unresolved.Message);
            var what = match.Success
                ? $"embeds '{match.Groups["href"].Value}', which was not drawn: {match.Groups["reason"].Value}"
                : $"embeds an image that was not drawn: {unresolved.Message}";
            var code = unresolved.Code == FolderImageResolver.AccessDeniedCode ? ErrorCodes.FileAccessDenied : ErrorCodes.UnsupportedFeature;
            throw new ViewerException(
                code,
                $"'{holder}' {what}.",
                $"Without strict mode the image is left out and reported as the warning {unresolved.Code}.");
        }

        /// <summary>
        ///     Maps the failure of a file that was found but could not be drawn to the library's errors.
        /// </summary>
        /// <param name="failure">The failure the resolver reported.</param>
        /// <returns>
        ///     The exception to throw: the code and hint the loader gives the underlying failure, with a message that
        ///     names both files. An underlying failure that is not an allow-listed one is a defect and is rethrown as itself.
        /// </returns>
        public ViewerException Map(ImageSourceException failure)
        {
            var mapped = MapPicture(failure, _svgName);
            if (mapped is null)
            {
                // A failure that is not an allow-listed one is a defect and escapes as itself
                ExceptionDispatchInfo.Capture(failure.InnerException ?? failure).Throw();
            }

            return mapped;
        }

        /// <summary>
        ///     Maps the failure of a picture that was found but could not be drawn with the shared mapping of the loader
        ///     (<see cref="MapFailure"/>), for every caller that draws pictures through a resolver.
        /// </summary>
        /// <param name="failure">The failure the resolver reported.</param>
        /// <param name="embedder">The name of the file that holds the link when the failure does not say.</param>
        /// <returns>
        ///     The exception to throw: the code, hint, location and detail code the loader gives the underlying failure (a
        ///     <see cref="ViewerException"/> of the loader is taken as it is), with a message that names both files and the
        ///     underlying <see cref="ViewerException"/> as the inner exception; or <see langword="null"/> when the underlying
        ///     failure is not an allow-listed one.
        /// </returns>
        internal static ViewerException? MapPicture(ImageSourceException failure, string embedder)
        {
            var inner = failure.InnerException ?? failure;
            var mapped = inner as ViewerException ?? MapFailure(inner, failure.Href, KindOfName(failure.Href));
            return mapped is null
                ? null
                : new ViewerException(mapped.Code, $"'{failure.Embedder ?? embedder}' embeds '{failure.Href}': {mapped.Message}", mapped.Hint, mapped)
                {
                    Location = mapped.Location,
                    DetailCode = mapped.DetailCode
                };
        }

        /// <summary>
        ///     Gets the name of a severity as the tool reports it.
        /// </summary>
        /// <param name="severity">The severity.</param>
        /// <returns>The name: <c>info</c>, <c>warning</c>, or <c>unsupported</c>.</returns>
        internal static string SeverityName(ImageDiagnosticSeverity severity)
        {
            return severity switch
            {
                ImageDiagnosticSeverity.Info => "info",
                ImageDiagnosticSeverity.Unsupported => "unsupported",
                _ => "warning"
            };
        }

        /// <summary>
        ///     Gets the kind of file a link names, as the resolver reads the link.
        /// </summary>
        /// <param name="href">The link as written.</param>
        /// <returns>The kind, or <see langword="null"/> when the name is not one of a known kind.</returns>
        /// <remarks>
        ///     The name is the path the resolver chooses its source by (<see cref="FolderImageResolver.DecodeReference"/>:
        ///     the query and the fragment cut off, then percent-decoded), so <c>flow%2Emmd</c> is a Mermaid diagram.
        ///     <see cref="SvgFlattener"/> uses the same rule to tell the links only CanvasNet can draw from the plain
        ///     pictures, so both agree on what a link is.
        /// </remarks>
        internal static SourceKind? KindOfName(string href)
        {
            return KindOfFile(FolderImageResolver.DecodeReference(href));
        }

        /// <summary>
        ///     Gets the kind of a file by its name, which is not a link: nothing is cut off or decoded.
        /// </summary>
        /// <param name="name">The file name or path.</param>
        /// <returns>The kind, or <see langword="null"/> when the name is not one of a known kind (a <c>.tex</c> equation is not: no link names it).</returns>
        internal static SourceKind? KindOfFile(string name)
        {
            if (name.EndsWith(VegaLiteJsonSuffix, StringComparison.OrdinalIgnoreCase))
            {
                return SourceKind.VegaLite;
            }

            // A TeX equation is an input of its own: no image source draws a link to it, so a link never names it
            var extension = Path.GetExtension(name);
            if (extension.Equals(TexExtension, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            return ExtensionKinds.TryGetValue(extension, out var kind) ? kind : null;
        }
    }
}
