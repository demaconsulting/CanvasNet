using System.Globalization;
using System.Numerics;
using System.Xml;
using System.Xml.Linq;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.CanvasNet.Geometry;
using DemaConsulting.CanvasNet.Packaging;
using Path = DemaConsulting.CanvasNet.Geometry.Path;

namespace DemaConsulting.CanvasNet.Svg;

public static partial class SvgCodec
{
    // ================================================================================================
    // XML document parsing and id-index construction
    // ================================================================================================

    /// <summary>
    ///     Parses <paramref name="stream"/> as XML and returns its validated <c>svg</c> root
    ///     element, including its full descendant tree. Used by <c>Load</c> only, which needs the
    ///     complete document to render shape content - see <c>SvgReader.ReadRoot</c>
    ///     for the bounded, header-only parse <c>GetInfo</c> uses instead.
    /// </summary>
    /// <param name="stream">The stream to parse.</param>
    /// <returns>The document's root <c>svg</c> element.</returns>
    /// <exception cref="InvalidDataException">
    ///     Thrown when <paramref name="stream"/> is not well-formed XML (the message names the line
    ///     and column of the error, see <see cref="MalformedXml"/>), or its root element is
    ///     not named <c>svg</c>.
    /// </exception>
    private static XElement LoadRootElement(Stream stream)
    {
        XDocument document;
        try
        {
            // SafeXml bounds the reader's total character count (MaxDocumentCharacters) before the
            // DOM tree is ever materialized - see MaxDocumentCharacters' own remarks for why this
            // is a raw-size bound, not a full streaming parse - and never processes a DOCTYPE
            // declaration or resolves an external entity/DTD, hardening against XML External
            // Entity (XXE) injection.
            document = SafeXml.Load(stream, MaxDocumentCharacters);
        }
        catch (XmlException ex)
        {
            throw MalformedXml(ex);
        }

        var root = document.Root;
        if (root == null || root.Name.LocalName != "svg")
        {
            throw new InvalidDataException("The document's root element is not an <svg> element.");
        }

        return root;
    }

    /// <summary>
    ///     Builds a root-size state whose font size and line height are both <paramref name="size"/>, with no viewport,
    ///     for <c>SvgModelRenderer.RootSizeDependsOnFont</c>.
    /// </summary>
    /// <param name="size">The font size and line height, in user units.</param>
    /// <returns>The probe state.</returns>
    internal static RenderState CreateRootFontProbe(float size)
    {
        var lineHeight = new LineHeightSpec(size, IsMultiplier: false);
        return RenderState.Initial with
        {
            FontSize = size,
            RootFontSize = size,
            LineHeight = lineHeight,
            RootLineHeight = lineHeight,
            ViewportWidth = float.NaN,
            ViewportHeight = float.NaN,
            RootViewportWidth = float.NaN,
            RootViewportHeight = float.NaN
        };
    }

    /// <summary>
    ///     Builds the <see cref="InvalidDataException"/> for a stream that is not well-formed XML,
    ///     naming where the reader found the first error.
    /// </summary>
    /// <remarks>
    ///     <see cref="LoadRootElement"/> (the element walker's load, used by the parity tests only) uses
    ///     this, and the reader's own copy reports the same message, so <c>Load</c> and <c>GetInfo</c> agree. The message names the
    ///     line and column of the error so a user can find the fault in a large drawing, and it says
    ///     that <c>--</c> is not allowed inside an XML comment when that is the error, since that
    ///     rule is easy to break and the reader's own message does not explain it. The hint is found
    ///     in the reader's English message, so on a runtime with localized messages only the
    ///     location is added. Pure and thread-safe.
    /// </remarks>
    /// <param name="ex">The reader's exception; must not be null.</param>
    /// <returns>
    ///     An exception whose message is <c>The stream does not contain well-formed XML</c>, then
    ///     <c>(line L, column C)</c> when the reader reports a line, then
    ///     <c>: '--' is not allowed inside an XML comment</c> for that error, ending with a period.
    ///     <paramref name="ex"/> is kept as the inner exception.
    /// </returns>
    private static InvalidDataException MalformedXml(XmlException ex)
    {
        // Name the location only when the reader knows it (an empty stream reports line 0)
        var message = "The stream does not contain well-formed XML";
        if (ex.LineNumber > 0)
        {
            message += string.Create(CultureInfo.InvariantCulture, $" (line {ex.LineNumber}, column {ex.LinePosition})");
        }

        // Explain the double hyphen in a comment, which the reader's message only quotes
        if (ex.Message.Contains("'--'", StringComparison.Ordinal))
        {
            message += ": '--' is not allowed inside an XML comment";
        }

        return new InvalidDataException(message + ".", ex);
    }

    /// <summary>
    ///     Builds a lookup from every <c>id</c> attribute value appearing anywhere in the document
    ///     (including <paramref name="root"/> itself) to its element, so that <c>use</c>/<c>href</c>/
    ///     gradient-template references resolve regardless of where the referenced element appears
    ///     relative to the reference (document order is irrelevant to id resolution in SVG).
    /// </summary>
    /// <param name="root">The document's root element.</param>
    /// <returns>
    ///     The id index. When two elements share the same <c>id</c> (invalid, but tolerated), the
    ///     first one encountered in document order wins.
    /// </returns>
    /// <exception cref="InvalidDataException">
    ///     Thrown once this walk visits more than <see cref="MaxTotalRenderedElements"/> elements.
    ///     This walk runs before rendering and covers every element in the document - including
    ///     elements <see cref="RenderElement"/> would never itself visit, such as unreferenced
    ///     <c>defs</c> content and a gradient's own <c>stop</c> children - so charging it against
    ///     the same budget also transitively bounds <see cref="ParseStops"/>'s later, otherwise-
    ///     unbounded enumeration of a single gradient's <c>stop</c> children.
    /// </exception>
    private static Dictionary<string, XElement> BuildIdIndex(XElement root)
    {
        var index = new Dictionary<string, XElement>(StringComparer.Ordinal);
        var totalElements = 0;
        foreach (var element in root.DescendantsAndSelf())
        {
            // Check before incrementing (rather than incrementing then checking) - see
            // GeometryWorkBudget.Charge's identical rationale. Each visit increments by exactly
            // 1, so this specific site can never itself overflow int in practice, but the
            // check-before-add ordering is the strictly more correct pattern regardless, applied
            // here for systemic consistency across every accumulation site in this class.
            if (totalElements >= MaxTotalRenderedElements)
            {
                throw new InvalidDataException($"The document contains more than {MaxTotalRenderedElements} elements.");
            }

            totalElements++;

            var id = (string?)element.Attribute("id");
            if (id != null)
            {
                index.TryAdd(id, element);
            }
        }

        return index;
    }

    /// <summary>
    ///     Looks up an element's <c>href</c> attribute, accepting both the unprefixed SVG 2 form
    ///     and the legacy SVG 1.1 <c>xlink:href</c> form (preferring the unprefixed form when both
    ///     are present).
    /// </summary>
    /// <param name="element">The element to inspect.</param>
    /// <returns>The href attribute's raw value, or <see langword="null"/> if neither form is present.</returns>
    private static string? GetHrefAttribute(XElement element) =>
        (string?)element.Attribute("href") ?? (string?)element.Attribute(XlinkNamespace + "href");

    // ================================================================================================
    // Root sizing and viewBox fitting
    // ================================================================================================

    /// <summary>
    ///     Resolves the root <c>svg</c> element's intrinsic origin/size per this class's three-tier
    ///     GetInfo fallback policy (<c>viewBox</c>, then <c>width</c>/<c>height</c>, then the
    ///     300x150 CSS/UA default).
    /// </summary>
    /// <param name="root">The document's root element.</param>
    /// <param name="stylesheet">
    ///     The document's stylesheet, whose root <c>font-size</c> and <c>line-height</c> rules size a font-relative
    ///     <c>width</c>/<c>height</c> (see <see cref="CreateRootSizeState"/>); CSS <c>width</c>/<c>height</c> are not
    ///     read, as browsers ignore them for the natural size of an SVG image.
    /// </param>
    /// <returns>The resolved origin (viewBox top-left, or the zero vector) and size.</returns>
    /// <exception cref="InvalidDataException">
    ///     Thrown when a <c>viewBox</c> attribute is present but malformed (not exactly four
    ///     numbers, or a non-positive width/height), or matching the stylesheet against the root exceeds the CSS
    ///     matching budget.
    /// </exception>
    private static (Vector2 Origin, Vector2 Size) ResolveViewBoxOrSize(XElement root, CssStylesheet stylesheet)
    {
        var viewBox = ParseViewBox((string?)root.Attribute("viewBox"));
        if (viewBox.HasValue)
        {
            return viewBox.Value;
        }

        var rootSizeState = CreateRootSizeState(root, stylesheet);
        var width = ParseLength((string?)root.Attribute("width"), rootSizeState);
        var height = ParseLength((string?)root.Attribute("height"), rootSizeState);
        if (width is > 0f && height is > 0f)
        {
            return (Vector2.Zero, new Vector2(width.Value, height.Value));
        }

        // Neither a viewBox nor a valid width/height pair is present - fall back to the CSS/UA
        // default replaced-element intrinsic size for an SVG document with no size at all
        return (Vector2.Zero, new Vector2(300f, 150f));
    }

    /// <summary>
    ///     Parses a <c>viewBox</c> attribute's raw value ("<c>min-x min-y width height</c>").
    /// </summary>
    /// <param name="raw">The attribute's raw value, or <see langword="null"/> if absent.</param>
    /// <returns>
    ///     The parsed origin/size, or <see langword="null"/> when <paramref name="raw"/> is
    ///     <see langword="null"/> or blank (meaning the attribute is simply absent, not an error).
    /// </returns>
    /// <exception cref="InvalidDataException">
    ///     Thrown when <paramref name="raw"/> is present but does not contain exactly four
    ///     numbers, or its width/height are not both greater than zero.
    /// </exception>
    private static (Vector2 Origin, Vector2 Size)? ParseViewBox(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var numbers = ParseNumberList(raw);
        if (numbers.Count != 4)
        {
            throw new InvalidDataException("Malformed viewBox attribute: expected exactly four numbers.");
        }

        var width = numbers[2];
        var height = numbers[3];
        if (width <= 0f || height <= 0f)
        {
            throw new InvalidDataException("Malformed viewBox attribute: width and height must be greater than zero.");
        }

        return (new Vector2(numbers[0], numbers[1]), new Vector2(width, height));
    }

    /// <summary>
    ///     Leniently parses a root <c>width</c>/<c>height</c> attribute to user units (class T in
    ///     this class's remarks): any CSS length with a unit (<c>in</c>, <c>mm</c>, <c>pt</c>,
    ///     <c>em</c>, <c>rem</c>...) is converted to user units rather than having its suffix
    ///     stripped, and a percentage, a viewport unit (no containing block exists yet), an
    ///     unrecognized unit, or otherwise-unparseable value (including a non-finite result such as
    ///     <c>NaN</c>/<c>Infinity</c>) is treated as "absent" rather than an error - see this
    ///     class's GetInfo fallback policy remarks.
    /// </summary>
    /// <param name="raw">The attribute's raw value, or <see langword="null"/> if absent.</param>
    /// <param name="rootSizeState">The root-size resolution state (see <see cref="CreateRootSizeState"/>).</param>
    /// <returns>
    ///     The parsed value in user units, or <see langword="null"/> if <paramref name="raw"/> is
    ///     absent, blank, a percentage, not a recognizable length, or non-finite.
    /// </returns>
    private static float? ParseLength(string? raw, RenderState rootSizeState)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        // A percentage or viewport unit has no basis here (the state carries NaN for it), so
        // the resolver reports it as non-finite and the attribute falls through to the next tier
        return TryResolveLength(raw, rootSizeState, PercentageAxis.Horizontal, out var value, out _, enforceMagnitude: false) ? value : null;
    }

    /// <summary>
    ///     Computes the root <c>svg</c> element's own viewBox-fit transform - fitting its intrinsic
    ///     viewBox origin/size into a raster of the requested pixel dimensions per the root's own
    ///     <c>preserveAspectRatio</c> attribute (default <c>xMidYMid meet</c>, CSS <c>object-fit:
    ///     contain</c> equivalent) - see this class's viewBox-fitting policy remarks.
    /// </summary>
    /// <param name="root">The document's root <c>svg</c> element, whose own <c>preserveAspectRatio</c> attribute is read.</param>
    /// <param name="origin">The intrinsic viewBox origin.</param>
    /// <param name="size">The intrinsic viewBox size.</param>
    /// <param name="rasterWidth">The requested raster width, in pixels.</param>
    /// <param name="rasterHeight">The requested raster height, in pixels.</param>
    /// <returns>
    ///     A transform mapping viewBox user-space coordinates directly into raster pixel-space
    ///     coordinates. Can be non-finite when <paramref name="size"/> is extremely small but
    ///     still positive (for example a subnormal float) - dividing the requested raster
    ///     dimensions by such a value overflows the resulting scale to <c>Infinity</c>. This
    ///     method does not itself validate its result; <c>Load</c> is responsible for checking
    ///     the returned transform with <see cref="IsFiniteTransform"/> immediately after calling
    ///     this method, before using it to render anything.
    /// </returns>
    /// <remarks>
    ///     A thin wrapper around the shared <see cref="ComputePreserveAspectRatioFit"/> helper
    ///     (also reused by an explicit <c>marker</c> <c>preserveAspectRatio</c> and a <c>symbol</c>
    ///     referenced via <c>use</c>): with no <c>preserveAspectRatio</c> attribute present, this
    ///     resolves to <see cref="PreserveAspectRatio.Default"/> (<c>xMidYMid meet</c>), reproducing
    ///     this codec's original "meet, centered" root-fit math bit-for-bit - no default-behavior
    ///     change, and no existing fixture/test churn, for the common undecorated case. Only an
    ///     explicit non-default <c>align</c>/<c>meetOrSlice</c> value is new behavior.
    /// </remarks>
    private static Matrix3x2 ComputeFitTransform(XElement root, Vector2 origin, Vector2 size, int rasterWidth, int rasterHeight) =>
        ComputePreserveAspectRatioFit(origin, size, rasterWidth, rasterHeight, GetPreserveAspectRatio(root));
}
