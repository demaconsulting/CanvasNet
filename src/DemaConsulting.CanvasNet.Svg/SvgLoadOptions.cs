using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.ImageSources;

namespace DemaConsulting.CanvasNet.Svg;

/// <summary>
///     Optional, additive load settings for <see cref="SvgCodec"/>'s <c>Load</c>/
///     <c>LoadWithFontFaces</c> overloads that accept an options argument.
/// </summary>
/// <remarks>
///     Every property's default value reproduces the behavior of the overloads that take no
///     options argument, so passing <c>new SvgLoadOptions()</c> is always equivalent to omitting
///     the argument.
/// </remarks>
public sealed record SvgLoadOptions
{
    /// <summary>
    ///     Gets a value indicating whether <c>text</c> rendering may use fonts installed on the
    ///     host operating system (found by <c>DemaConsulting.Fonts</c>) when a
    ///     <c>font-family</c> name is not satisfied by a caller-registered font.
    /// </summary>
    /// <remarks>
    ///     Defaults to <see langword="true"/>. Installed fonts differ from host to host, so the same
    ///     document can rasterize differently on different machines. Set this to
    ///     <see langword="false"/> for reproducible output: every <c>text</c> element that no
    ///     caller-registered font satisfies is then drawn with the standard <c>DemaConsulting.Fonts</c>
    ///     chain (Liberation Sans/Serif/Mono, with Noto Sans and the other Noto packages as the glyph
    ///     fallback), and the host's installed fonts
    ///     are never consulted.
    /// </remarks>
    public bool UseSystemFonts { get; init; } = true;

    /// <summary>
    ///     Gets an optional resolver that loads the picture an <c>image</c> element's <c>href</c>
    ///     refers to, or <see langword="null"/> (the default) to keep the codec's data-URI-only
    ///     behavior.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///     By default the codec draws an <c>image</c> only when its <c>href</c> is a base64
    ///     <c>data:</c> URI, and it never reads a file or the network for any other <c>href</c>. Set
    ///     this resolver to opt in to loading other references. The codec itself still performs no
    ///     I/O: the only I/O is whatever the resolver you supply does, and what it is allowed to
    ///     reach (a folder, a file-access policy, a network allow-list) is entirely your decision.
    ///     <see cref="FolderImageResolver"/> resolves links relative to the document under
    ///     <see cref="FolderImageResolverOptions.FileAccess"/> (every regular local file by default,
    ///     never the network); for an untrusted document, confine it with
    ///     <see cref="DemaConsulting.CanvasNet.Files.FileAccessPolicy.UnderRoots(string[])"/> (and
    ///     <see cref="DemaConsulting.CanvasNet.Files.FileAccessPolicy.NoSymlinks"/>). It also
    ///     loads models, charts, nested SVG files, documents and rasters through pluggable
    ///     <see cref="IImageSource"/> implementations.
    ///     </para>
    ///     <para>
    ///     The resolver receives the raw <c>href</c> and the device-pixel size of the placement
    ///     rectangle through <see cref="IImageResolver.Resolve(string, int, int)"/>: the placement's
    ///     own <c>width</c> x <c>height</c> scaled by the largest stretch of the element's transform,
    ///     so the requested box keeps the placement's aspect under a skew or a non-uniform scale
    ///     (the transform then maps the drawn picture onto the device). It returns a
    ///     <see cref="Surface"/> or <see langword="null"/>. A <see langword="null"/> result is a
    ///     tolerant no-op: the element draws nothing. A returned surface is fitted into the
    ///     placement rectangle per the element's <c>preserveAspectRatio</c> and drawn through the
    ///     same <c>image-rendering</c>, <c>opacity</c>, <c>clip-path</c>, <c>mask</c> and
    ///     <c>filter</c> pipeline as a decoded <c>data:</c> raster. The codec takes ownership of
    ///     the returned surface and disposes it; the resolver must not keep or reuse it, and must
    ///     return a fresh surface on every call (the codec does not cache results, so a resolver
    ///     backed by a live source, such as a video frame, is asked again for every
    ///     <c>image</c> element and every render).
    ///     </para>
    ///     <para>
    ///     The resolver is never called for an empty <c>href</c>, a <c>data:</c> URI (valid or
    ///     not), or a same-document <c>#fragment</c> reference; so a nested SVG given as a
    ///     <c>data:image/svg+xml</c> URI is not supported (it draws nothing), also when a resolver is
    ///     set, and only an external SVG file can be nested, through the resolver. The codec charges the placement's
    ///     pixel area plus a fixed per-call overhead against its shared work budget before each
    ///     call and skips the call when the budget is exhausted, which bounds the number of calls a
    ///     hostile document (for example a <c>use</c> fan-out) can cause. A surface larger than the
    ///     requested size is charged for the difference and dropped when that exceeds the budget.
    ///     </para>
    ///     <para>
    ///     An exception thrown by the resolver propagates to the caller of <c>Load</c> unchanged:
    ///     the resolver is trusted host code, so its failures are not hidden. The one exception is
    ///     <see cref="FormatException"/>, which is wrapped in an <see cref="InvalidOperationException"/>
    ///     so that a host error is not reported as invalid SVG numeric data. The resolver is not
    ///     used by <c>feImage</c>, whose external references stay unsupported.
    ///     </para>
    /// </remarks>
    public IImageResolver? ImageResolver { get; init; }

    /// <summary>
    ///     Gets an optional callback that receives the outcome of every position binding of the document, or
    ///     <see langword="null"/> (the default) for none.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         A position binding is an attribute in the namespace <see cref="SvgPositionBinding.Namespace"/> that places a
    ///         coordinate pair on a feature of an embedded picture: <c>cn:x1y1</c> and <c>cn:x2y2</c> on a <c>line</c>,
    ///         <c>cn:center</c> on a <c>circle</c> or <c>ellipse</c>, and <c>cn:xy</c> on a <c>text</c> (its first
    ///         <c>x</c>/<c>y</c>). The value is <c>#imageId selector</c>: the id of an <c>image</c> of the same document
    ///         and a position selector (the grammar of <c>--positions</c>). The codec resolves the bindings before it
    ///         paints, through <see cref="IImagePositionResolver.ResolveWithPositions"/> of
    ///         <see cref="ImageResolver"/>, and draws the very surface it got the positions from. Bindings are resolved
    ///         whether or not a handler is set; the handler only observes them.
    ///     </para>
    ///     <para>
    ///         The callback is called on the rendering thread, once per binding attribute, in document order, before
    ///         anything is painted. An exception it throws propagates to the caller of <c>Load</c>. A binding that fails
    ///         keeps the numbers written in the document and never fails the render; failing is the host's choice.
    ///     </para>
    /// </remarks>
    public Action<SvgPositionBinding>? BindingHandler { get; init; }

    /// <summary>
    ///     Gets an optional callback that receives the authoring hints of the document (see <see cref="SvgHint"/>), or
    ///     <see langword="null"/> (the default) for none.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         A hint points at something that draws but is likely not what the author meant, such as a filled triangle
    ///         drawn by hand at the end of a connector (<see cref="SvgHint.ArrowheadShapeCode"/>) instead of a
    ///         <c>marker</c> that follows the connector's direction. Hints never change the pixels and never fail the
    ///         render; failing is the host's choice.
    ///     </para>
    ///     <para>
    ///         The callback is called on the rendering thread, after the document is painted, at most once per hint code.
    ///         An exception it throws propagates to the caller of <c>Load</c>. Only the rendered document is analyzed:
    ///         content inside <c>defs</c>, <c>marker</c>, <c>symbol</c>, <c>pattern</c>, <c>mask</c> and
    ///         <c>clipPath</c>, content drawn through <c>use</c>, and nested SVG files drawn through
    ///         <see cref="ImageResolver"/> report nothing. When no handler is set the analysis is skipped.
    ///     </para>
    /// </remarks>
    public Action<SvgHint>? HintHandler { get; init; }

    /// <summary>
    ///     Gets an optional callback that receives the reports of features the codec cannot draw (see
    ///     <see cref="SvgUnsupportedFeature"/>), or <see langword="null"/> (the default) for none.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Two codes are reported: <see cref="SvgUnsupportedFeature.TextNotDrawnCode"/> for text that is not drawn
    ///         at all (for example <c>textPath</c> content, or text inside <c>foreignObject</c>) and
    ///         <see cref="SvgUnsupportedFeature.TextUnsupportedCode"/> for text drawn without a feature it uses (for
    ///         example <c>rotate</c>, <c>textLength</c>, or a character no font covers). A report never changes the
    ///         pixels and never fails the render; failing is the host's choice.
    ///     </para>
    ///     <para>
    ///         The callback is called on the rendering thread, after the document is painted, at most once per code, in
    ///         the order of the two codes above. An exception it throws propagates to the caller of <c>Load</c>. Unlike
    ///         hints, every drawn content reports, including content drawn through <c>use</c>, <c>marker</c>,
    ///         <c>pattern</c>, <c>mask</c> and <c>clipPath</c>; content that is never drawn (inside <c>defs</c>, or a
    ///         <c>switch</c> child that is not chosen) does not. A nested SVG file drawn through
    ///         <see cref="ImageResolver"/> reports through its own render. When no handler is set nothing is collected.
    ///     </para>
    /// </remarks>
    public Action<SvgUnsupportedFeature>? UnsupportedFeatureHandler { get; init; }

    /// <summary>
    ///     Gets the budgets of reading the document (elements, depth, attribute length, embedded image data, path and polygon
    ///     work), or <see langword="null"/> (the default) for the safe ceilings.
    /// </summary>
    /// <remarks>
    ///     Reading never resolves a link of the document, so the policy for the pictures it links to is
    ///     <see cref="ImageResolver"/> and the font lookup is <see cref="UseSystemFonts"/>, both applied when the document is drawn.
    ///     A host that loads an untrusted document sets tighter budgets here; see <see cref="SvgReadOptions"/>.
    /// </remarks>
    public SvgReadOptions? ReadOptions { get; init; }
}
