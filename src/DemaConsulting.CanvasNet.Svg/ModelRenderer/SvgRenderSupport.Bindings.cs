using System.Globalization;
using System.Numerics;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.Positions;

namespace DemaConsulting.CanvasNet.Svg.ModelRenderer;

internal static partial class SvgRenderSupport
{
    // ================================================================================================
    // Position bindings (cn:x1y1, cn:x2y2, cn:center, cn:xy)
    // ================================================================================================
    //
    // A position binding is an attribute in the namespace SvgPositionBinding.Namespace whose value
    // "#imageId selector" names an <image> of the same document and a position selector (the grammar
    // of --positions). Before anything is painted, a pre-pass resolves them:
    //
    //   1. walks the elements the painter reaches directly (the same cascade and transforms as
    //      RenderNode, descending only into g/symbol), so every element's local-to-device
    //      transform is known up front and a forward reference resolves;
    //   2. checks every binding (the element and attribute pair, the value, the image, the exclusions);
    //   3. dry-runs the whole paint walk onto a scratch surface (own budgets, nothing reported to the
    //      host), in which each bound image is asked ONCE through IImagePositionResolver.ResolveWithPositions
    //      where paint order reaches it, charged exactly as the painter charges an unbound image, so which
    //      images are admitted does not depend on the bindings (issue #182); every resolver result of the
    //      dry run is kept (ImageReplay) and the final walk takes it back instead of asking the host again,
    //      so the painter draws the very surface the positions come from; an image the painter would not
    //      paint (PlanImagePaint, shared with the painter), would not load (hidden), or declines for the
    //      budget is not loaded and its bindings are unavailable;
    //   4. maps the single matching position's pixel through the painter's placement transform
    //      (preserveAspectRatio fit of the actual surface size, translate(x, y), the image's
    //      transform) and the inverse of the receiving element's transform, and writes both
    //      coordinates of the pair into the element before the final walk paints it.
    //
    // A failed binding keeps the numbers written in the document and is reported through
    // SvgLoadOptions.BindingHandler; it never fails the render. Not supported (reported as
    // svg-binding-unsupported): an element or image inside defs, a pattern, marker, mask, clip path,
    // nested svg or other non-painted content, one referenced (itself or an ancestor) by a use or
    // feImage, a text with a list of coordinates, paths and polylines (follow-ups).

    /// <summary>
    ///     The elements and binding attributes that receive a coordinate pair, by element local name and attribute
    ///     local name, with the names of the attributes that receive the x and y coordinates.
    /// </summary>
    internal static readonly Dictionary<(string Element, string Attribute), (string X, string Y)> BindingTargets = new()
    {
        [("line", "x1y1")] = ("x1", "y1"),
        [("line", "x2y2")] = ("x2", "y2"),
        [("circle", "center")] = ("cx", "cy"),
        [("ellipse", "center")] = ("cx", "cy"),
        [("text", "xy")] = ("x", "y"),
    };

    /// <summary>
    ///     Parses the value of a binding attribute: <c>#imageId selector</c>, split at the first white space after the id.
    /// </summary>
    /// <param name="value">The attribute value.</param>
    /// <param name="imageId">The image id, without the <c>#</c>.</param>
    /// <param name="selector">The parsed selector.</param>
    /// <param name="problem">Why the value is not valid.</param>
    /// <returns><see langword="true"/> when the value is valid.</returns>
    internal static bool TryParseBindingValue(string value, out string? imageId, out PositionSelector? selector, out string? problem)
    {
        imageId = null;
        selector = null;
        var text = value.Trim();
        if (text.Length < 2 || text[0] != '#' || char.IsWhiteSpace(text[1]))
        {
            problem = "the value must be '#imageId selector'";
            return false;
        }

        var split = text.AsSpan().IndexOfAny(" \t\r\n");
        if (split < 0)
        {
            problem = "the value has no selector after the image id";
            return false;
        }

        imageId = text[1..split];
        return PositionSelector.TryParse(text[(split + 1)..].Trim(), out selector, out problem);
    }

    /// <summary>
    ///     Matches one selector against the positions of a picture and maps the single match into the user space of the
    ///     receiving element, the plain-value core used by the model renderer.
    /// </summary>
    /// <param name="selector">The selector of the binding.</param>
    /// <param name="imageId">The id of the picture's <c>image</c>, for messages.</param>
    /// <param name="positions">The positions of the picture, in its pixels.</param>
    /// <param name="truncated">Whether matching positions were cut by the cap.</param>
    /// <param name="imageToDevice">The painter's transform from the picture's pixels to device pixels.</param>
    /// <param name="elementTransform">The receiving element's local-to-device transform.</param>
    /// <param name="code">The failure code when there is no point.</param>
    /// <param name="problem">The failure description when there is no point.</param>
    /// <returns>The rounded point in the element's user space, or <see langword="null"/> with <paramref name="code"/> set.</returns>
    internal static (double X, double Y)? MatchBindingPoint(
        PositionSelector selector,
        string? imageId,
        IReadOnlyList<ImagePosition> positions,
        bool truncated,
        Affine imageToDevice,
        Matrix3x2 elementTransform,
        out string? code,
        out string? problem)
    {
        code = null;
        problem = null;

        // Exactly one position must match
        var matches = positions.Where(selector.Matches).Take(2).ToList();
        if (matches.Count > 1)
        {
            code = SvgPositionBinding.AmbiguousCode;
            problem = $"the selector '{selector.Text}' matched more than one position; exactly one is needed";
            return null;
        }

        if (truncated)
        {
            code = SvgPositionBinding.AmbiguousCode;
            problem = $"more than {PositionCollector.MaxPositions} positions matched the selectors of the image, so the match is not known to be unique";
            return null;
        }

        if (matches.Count == 0)
        {
            code = SvgPositionBinding.UnmatchedCode;
            problem = $"the selector '{selector.Text}' matched no position of the image '{imageId}'";
            return null;
        }

        if (matches[0].Pixel is not { } pixel)
        {
            code = SvgPositionBinding.UnavailableCode;
            problem = $"the position matched by '{selector.Text}' has no pixel";
            return null;
        }

        // pixel x imageToDevice x inverse(elementToDevice), in double; both transforms must be invertible
        if (!imageToDevice.TryInvert(out _) || !Affine.From(elementTransform).TryInvert(out var deviceToElement))
        {
            code = SvgPositionBinding.SingularCode;
            problem = "the transform of the element or of the image cannot be inverted";
            return null;
        }

        var device = imageToDevice.Apply(pixel.X, pixel.Y);
        var local = deviceToElement.Apply(device.X, device.Y);
        if (!double.IsFinite(local.X) || !double.IsFinite(local.Y))
        {
            code = SvgPositionBinding.SingularCode;
            problem = "the transform of the element or of the image cannot be inverted";
            return null;
        }

        return (RoundCoordinate(local.X), RoundCoordinate(local.Y));
    }
    /// <summary>
    ///     Rounds a resolved coordinate to 3 decimals, without a negative zero.
    /// </summary>
    /// <param name="value">The coordinate.</param>
    /// <returns>The rounded coordinate.</returns>
    internal static double RoundCoordinate(double value)
    {
        var rounded = Math.Round(value, 3, MidpointRounding.AwayFromZero);
        return rounded == 0 ? 0 : rounded;
    }

    /// <summary>
    ///     Formats a rounded coordinate as the attribute text (invariant culture, at most 3 decimals).
    /// </summary>
    /// <param name="value">The rounded coordinate.</param>
    /// <returns>The text.</returns>
    internal static string FormatCoordinate(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>Builds the report of a binding from plain values, the core used by the model renderer.</summary>
    /// <param name="elementName">The local name of the element.</param>
    /// <param name="id">The element's <c>id</c>, or <see langword="null"/>.</param>
    /// <param name="prefix">The namespace prefix the attribute was written with.</param>
    /// <param name="index">The number of elements before the element in document order.</param>
    /// <param name="attributeName">The local name of the binding attribute.</param>
    /// <param name="attributeValue">The attribute value.</param>
    /// <param name="imageId">The id of the named image, or <see langword="null"/>.</param>
    /// <param name="selector">The selector text, or <see langword="null"/>.</param>
    /// <param name="target">The names of the attributes the point is written to, or <see langword="null"/>.</param>
    /// <param name="point">The resolved point, or <see langword="null"/> when the binding was not resolved.</param>
    /// <param name="code">The failure code, or <see langword="null"/>.</param>
    /// <param name="problem">The failure description, or <see langword="null"/>.</param>
    /// <returns>The report.</returns>
    internal static SvgPositionBinding BuildBindingReport(
        string elementName,
        string? id,
        string prefix,
        int index,
        string attributeName,
        string attributeValue,
        string? imageId,
        string? selector,
        (string X, string Y)? target,
        (double X, double Y)? point,
        string? code,
        string? problem)
    {
        var subject = $"<{elementName}{(id is null ? string.Empty : $" id=\"{id}\"")}> {prefix}:{attributeName}=\"{attributeValue}\"";
        var message = point is { } resolved
            ? $"{subject} is at {FormatCoordinate(resolved.X)},{FormatCoordinate(resolved.Y)}"
            : $"{subject} was not resolved, so the numbers in the file are kept: {problem}";
        return new SvgPositionBinding
        {
            Element = elementName,
            ElementId = id,
            ElementIndex = index,
            Attribute = attributeName,
            Value = attributeValue,
            ImageId = imageId,
            Selector = selector,
            XAttribute = target?.X,
            YAttribute = target?.Y,
            X = point?.X,
            Y = point?.Y,
            Code = point is null ? code ?? SvgPositionBinding.UnavailableCode : null,
            Message = message
        };
    }

    /// <summary>
    ///     A 2D affine transform in double precision, in the row-vector convention of <see cref="Matrix3x2"/>
    ///     (<c>point x A x B</c> applies A, then B), used so that composing and inverting the binding transforms adds no
    ///     single-precision error of its own.
    /// </summary>
    /// <param name="M11">The first element of the first row.</param>
    /// <param name="M12">The second element of the first row.</param>
    /// <param name="M21">The first element of the second row.</param>
    /// <param name="M22">The second element of the second row.</param>
    /// <param name="M31">The horizontal translation.</param>
    /// <param name="M32">The vertical translation.</param>
    internal readonly record struct Affine(double M11, double M12, double M21, double M22, double M31, double M32)
    {
        /// <summary>
        ///     Converts a single-precision transform.
        /// </summary>
        /// <param name="m">The transform.</param>
        /// <returns>The same transform in double precision.</returns>
        public static Affine From(Matrix3x2 m) => new(m.M11, m.M12, m.M21, m.M22, m.M31, m.M32);

        /// <summary>
        ///     Composes two transforms: the result applies <paramref name="a"/>, then <paramref name="b"/>.
        /// </summary>
        /// <param name="a">The transform applied first.</param>
        /// <param name="b">The transform applied second.</param>
        /// <returns>The composition.</returns>
        public static Affine operator *(Affine a, Affine b) => new(
            (a.M11 * b.M11) + (a.M12 * b.M21),
            (a.M11 * b.M12) + (a.M12 * b.M22),
            (a.M21 * b.M11) + (a.M22 * b.M21),
            (a.M21 * b.M12) + (a.M22 * b.M22),
            (a.M31 * b.M11) + (a.M32 * b.M21) + b.M31,
            (a.M31 * b.M12) + (a.M32 * b.M22) + b.M32);

        /// <summary>
        ///     Applies the transform to a point.
        /// </summary>
        /// <param name="x">The horizontal coordinate.</param>
        /// <param name="y">The vertical coordinate.</param>
        /// <returns>The transformed point.</returns>
        public (double X, double Y) Apply(double x, double y) =>
            ((x * M11) + (y * M21) + M31, (x * M12) + (y * M22) + M32);

        /// <summary>
        ///     Inverts the transform.
        /// </summary>
        /// <param name="inverse">The inverse, when the transform is invertible.</param>
        /// <returns><see langword="false"/> when the determinant is zero or a value is not finite.</returns>
        public bool TryInvert(out Affine inverse)
        {
            var determinant = (M11 * M22) - (M12 * M21);
            if (determinant == 0 || !double.IsFinite(determinant))
            {
                inverse = default;
                return false;
            }

            var reciprocal = 1 / determinant;
            inverse = new Affine(
                M22 * reciprocal,
                -M12 * reciprocal,
                -M21 * reciprocal,
                M11 * reciprocal,
                ((M21 * M32) - (M22 * M31)) * reciprocal,
                ((M12 * M31) - (M11 * M32)) * reciprocal);
            return double.IsFinite(inverse.M11) && double.IsFinite(inverse.M22) && double.IsFinite(inverse.M31) && double.IsFinite(inverse.M32);
        }
    }
}
