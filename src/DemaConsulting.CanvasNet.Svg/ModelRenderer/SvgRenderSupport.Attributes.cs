using System.Globalization;
using System.Numerics;
using System.Xml;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.CanvasNet.Geometry;
using Path = DemaConsulting.CanvasNet.Geometry.Path;

namespace DemaConsulting.CanvasNet.Svg.ModelRenderer;

internal static partial class SvgRenderSupport
{
    // ================================================================================================
    // Numeric and attribute parsing helpers
    // ================================================================================================

    /// <summary>
    ///     Identifies which viewport dimension (or other basis) a geometry attribute's trailing
    ///     <c>%</c> suffix resolves against, per the SVG specification's per-attribute percentage
    ///     rules - the resolution basis a bare number literal never needs, since it already has an
    ///     unambiguous absolute meaning.
    /// </summary>
    internal enum PercentageAxis
    {
        /// <summary>Resolves against the current viewport width (for example <c>x</c>/<c>width</c>).</summary>
        Horizontal,

        /// <summary>Resolves against the current viewport height (for example <c>y</c>/<c>height</c>).</summary>
        Vertical,

        /// <summary>
        ///     Resolves against <c>sqrt(viewportWidth^2 + viewportHeight^2) / sqrt(2)</c> - the SVG
        ///     specification's defined basis for an axis-agnostic length (for example
        ///     <c>stroke-width</c>, a circle's <c>r</c>, or <c>stroke-dasharray</c> entries).
        /// </summary>
        Diagonal,

        /// <summary>
        ///     Resolves against the parent element's own already-cascaded <c>font-size</c> - the
        ///     CSS/SVG-defined basis for a <c>font-size</c> percentage, distinct from every
        ///     viewport-relative basis above.
        /// </summary>
        FontSize,

        /// <summary>
        ///     An objectBoundingBox fraction (gradient, pattern and mask coordinates in their default
        ///     units mode): a <c>%</c> is a fraction of <c>1</c> (<c>50%</c> is <c>0.5</c>), and, as
        ///     the SVG grammar for these attributes is <c>&lt;number&gt; | &lt;percentage&gt;</c>, a
        ///     math expression may resolve to either a number or a length/percentage.
        /// </summary>
        Fraction
    }

    /// <summary>
    ///     Computes the "diagonal" percentage basis - <c>sqrt(w^2 + h^2) / sqrt(2)</c> - the SVG
    ///     specification's defined resolution basis for an axis-agnostic length percentage (see
    ///     <see cref="PercentageAxis.Diagonal"/>), shared by every call site that needs it
    ///     (<see cref="ResolvePercentageBasis"/> and <c>ParseDashArray</c>) so the formula
    ///     is defined exactly once.
    /// </summary>
    /// <param name="viewportWidth">The current viewport width.</param>
    /// <param name="viewportHeight">The current viewport height.</param>
    /// <returns>The resolved diagonal basis.</returns>
    internal static float ComputeDiagonalBasis(float viewportWidth, float viewportHeight) =>
        MathF.Sqrt(viewportWidth * viewportWidth + viewportHeight * viewportHeight) / MathF.Sqrt(2f);

    /// <summary>
    ///     Resolves <paramref name="axis"/>'s concrete percentage basis against
    ///     <paramref name="state"/>'s currently-cascaded viewport size/font-size.
    /// </summary>
    /// <param name="state">The cascaded render state carrying the current viewport/font-size.</param>
    /// <param name="axis">Which basis to resolve.</param>
    /// <returns>The resolved basis a <c>100%</c> value would equal.</returns>
    internal static float ResolvePercentageBasis(RenderState state, PercentageAxis axis) => axis switch
    {
        PercentageAxis.Horizontal => state.ViewportWidth,
        PercentageAxis.Vertical => state.ViewportHeight,
        PercentageAxis.Diagonal => ComputeDiagonalBasis(state.ViewportWidth, state.ViewportHeight),
        PercentageAxis.FontSize => state.FontSize,
        PercentageAxis.Fraction => 1f,
        _ => throw new ArgumentOutOfRangeException(nameof(axis), axis, "Unrecognized percentage axis.")
    };

    /// <summary>
    ///     The maximum absolute magnitude a single coordinate/length value parsed by
    ///     <c>ParseCoordinate</c> or <c>TryReadNumber</c> may have. Both methods
    ///     already reject a non-finite (<c>NaN</c>/<c>Infinity</c>) parsed value, but an
    ///     extreme-but-individually-finite value (for example <c>3e38</c>) can still drive
    ///     downstream arithmetic - <see cref="Geometry.BezierFlattening"/>'s per-curve recursive
    ///     subdivision, and <see cref="Geometry.SvgArcConverter"/>'s ellipse-center calculation -
    ///     far out of proportion to the command-count-based <see cref="GeometryWorkBudget"/> that
    ///     is supposed to bound total parsing/rendering work, since that budget counts parsed
    ///     commands, not the real cost a single extreme coordinate can still cause downstream.
    ///     <c>1,000,000</c> is roughly 100 times the largest real-world coordinate magnitude any
    ///     fixture in this repository's test suite uses, the same "generous but bounded" order-of-
    ///     magnitude spirit as <c>MaxDocumentCharacters</c>/<c>MaxNumberListLength</c>,
    ///     while keeping every downstream consumer's worst-case cost small in practice.
    ///     <para>
    ///     This bound is now a <b>three-purpose</b> constant, enforced at three independent points:
    ///     (1) pre-transform, at parse time, on every source-literal coordinate/length value (this
    ///     constant's original purpose, described above); (2) post-transform, on every shape's
    ///     final pixel-space geometry (<see cref="IsWithinCoordinateMagnitudeBudget"/>, called from
    ///     <c>RenderShape</c>) and on the post-transform-scaled effective stroke width
    ///     (<c>RenderStroke</c>); and (3) post-stroke, on the fillable outline geometry
    ///     <see cref="Drawing.PathStroker.Stroke"/> synthesizes from an already in-bound
    ///     <c>pixelPath</c>/<c>strokeWidth</c> pair (<see cref="IsWithinCoordinateMagnitudeBudget"/>
    ///     again, called from <c>RenderStroke</c> a second time, after stroking). The
    ///     second enforcement point exists because a transform argument only needs to stay <i>at
    ///     or under</i> this same bound to pass its own parse-time check (see
    ///     <c>TryReadNumber</c>'s strict <c>&gt;</c> boundary), so an in-bound local
    ///     coordinate or stroke width composed with an in-bound-but-large transform (e.g.
    ///     <c>scale(1000000)</c>) can still produce a final value far beyond what the
    ///     flattening/stroking pipeline was ever meant to see, even though every individual literal
    ///     involved was itself compliant. The third enforcement point exists for a distinct
    ///     reason: <c>stroke-miterlimit</c> (see <c>ParseValidMiterLimit</c>) is only
    ///     bounded below (finite, <c>&gt;= 1</c>), never above, so an in-bound-but-large
    ///     <c>strokeWidth</c> combined with an in-bound-but-extreme <c>miterlimit</c> and a
    ///     near-straight ("spike") vertex can drive <see cref="Drawing.StrokeOutliner"/>'s miter-
    ///     join synthesis to a point many orders of magnitude beyond this bound, even though
    ///     every individual literal - each pixel-space coordinate, the stroke width, and the
    ///     miterlimit - independently passed its own check. Reusing one constant for all three
    ///     points keeps today's fix minimal; splitting it into distinct constants remains possible
    ///     later, without any structural change, if evidence emerges that the bounds should
    ///     diverge.
    ///     </para>
    /// </summary>
    internal const float MaxCoordinateMagnitude = 1_000_000f;

    /// <summary>
    ///     Consumes a trailing <c>e</c>/<c>E</c> exponent suffix (an optional sign and one or more
    ///     digits) starting at <paramref name="position"/>, if one is present and well-formed.
    /// </summary>
    /// <param name="text">The text to read from.</param>
    /// <param name="position">The position immediately after a number's digits/decimal point.</param>
    /// <returns>
    ///     The position after the exponent suffix, or the original <paramref name="position"/>
    ///     unchanged if no well-formed exponent suffix is present.
    /// </returns>
    private static int TryConsumeExponent(string text, int position)
    {
        if (position >= text.Length || (text[position] != 'e' && text[position] != 'E'))
        {
            return position;
        }

        var scan = position + 1;
        if (scan < text.Length && (text[scan] == '+' || text[scan] == '-'))
        {
            scan++;
        }

        var digitsStart = scan;
        while (scan < text.Length && char.IsDigit(text[scan]))
        {
            scan++;
        }

        return scan > digitsStart ? scan : position;
    }
}
