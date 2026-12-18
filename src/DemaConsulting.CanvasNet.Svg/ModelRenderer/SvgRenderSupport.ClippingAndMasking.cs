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
    // <clipPath>/<mask> resolution and application (Phase 2 of the SVG roadmap)
    // ================================================================================================
    //
    // Both effects are implemented as an offscreen-buffer alpha attenuation, applied directly to
    // the same "content" buffer RenderShapeEffectsPipeline/RenderGroupWithEffects already build for
    // filter evaluation (see SvgRenderSupport.Filters.cs) - there is no native hard-clip-region primitive
    // anywhere in the Canvas/Surface API this codec targets, so an offscreen alpha buffer is the
    // only mechanism available for either effect, exactly mirroring how a <filter> is already
    // implemented. clip-path is modeled as a hard, all-or-nothing coverage mask (each covered
    // pixel's alpha is left unchanged; each uncovered pixel's alpha is forced to zero), built by
    // rasterizing the union of the <clipPath> element's own direct child shapes as opaque white
    // fills into a fresh Surface; mask is modeled as a graduated coverage mask (each pixel's alpha
    // is scaled by the mask content's own per-pixel luminance*alpha), built by rendering the <mask>
    // element's own children into a fresh Surface exactly as an ordinary subtree.
    //
    // Explicitly out of scope, documented here as a single reference point (each rationale is
    // deliberately narrow so a future contributor can safely lift any one restriction in isolation):
    //
    //   - A nested clip-path/mask/filter applied to one of a <clipPath> element's own direct
    //     children is never resolved (see BuildClipChildPath below): clip-path children are
    //     rasterized directly via one-shot Build*Path + PathFiller.Fill calls, never through the
    //     ordinary recursive RenderNode walk, so honoring a clip child's own further clip-path
    //     would require re-implementing a second, parallel recursive effects pipeline solely for
    //     this rare combination. A <mask>'s own children, by contrast, DO render through the
    //     ordinary RenderNode walk (see ApplyMask), so a mask child's own nested clip-path/mask/
    //     filter already works with no special-casing at all.
    //   - A clip-path/mask/filter applied to the <clipPath>/<mask> element itself (as opposed to
    //     its children) has no effect: neither element is ever reached by the ordinary top-down
    //     RenderNode walk (both are listed in NonRenderingElements), and ResolveClipPathElement/
    //     ResolveMaskElement/ResolveFilterElement are only ever invoked against a referencing
    //     element, never against the <clipPath>/<mask> element resolved from it - so any such
    //     attribute is simply never read. This mirrors the identical pre-existing behavior for a
    //     <filter> element's own filter/clip-path/mask attributes.
    //   - <use>/<g> children of a <clipPath> element are not resolved by BuildClipChildPath (only
    //     rect/circle/ellipse/polyline/polygon/path/text are) - supporting a nested group or a
    //     further indirection through <use> would require this rasterization step to itself
    //     recurse, which is exactly the added complexity the first bullet above already declines
    //     for the identical reason. A <line> child is also excluded, matching the SVG specification
    //     itself (a zero-area centerline contributes no fillable clip region).
    //   - A <pattern> paint referenced from within clip-path/mask content is unaffected by this
    //     phase - it already renders exactly as it would anywhere else in the document, since
    //     clip-path/mask content rendering reuses the ordinary shape-fill/RenderNode machinery.
    //   - Only the default luminance mask mode is implemented; an explicit "mask-type: alpha" (or
    //     the equivalent CSS <c>mask-mode</c> property) is not recognized and is tolerantly ignored,
    //     always falling back to luminance - no test in this codec's suite exercises an alpha mask,
    //     and the luminance path already exercises every other part of the mask pipeline (region
    //     resolution, maskContentUnits, budget charging) identically.
    //   - A <clipPath>/<mask> element's own href/xlink:href-based template inheritance (mirroring
    //     the gradient <c>href</c> chain-walk in SvgRenderSupport.Gradients.cs) is not implemented: an
    //     empty <clipPath>/<mask> with only an href to another one resolves to "no children",
    //     rather than following the chain.

    /// <summary>
    ///     The maximum number of a <c>clipPath</c> element's own direct children rasterized as
    ///     clip shapes by <c>ApplyClipPath</c> - a resource-safety bound distinct from
    ///     <see cref="FilterWorkBudget"/> (which bounds the clip-path <em>application's</em> own
    ///     offscreen-buffer size), guarding instead against a single pathologically large
    ///     <c>clipPath</c> definition whose own per-child rasterization cost (independent of the
    ///     buffer it is rasterized into) could otherwise grow unbounded.
    /// </summary>
    internal const int MaxClipPathShapesPerClipPath = 256;

    /// <summary>A pre-built fully opaque white pixel, used to paint every clip-path child shape's own coverage.</summary>
    internal static readonly Rgba32 OpaqueWhite = new(255, 255, 255, 255);

    /// <summary>
    ///     Multiplies every pixel of <paramref name="content"/>'s own alpha channel by
    ///     <paramref name="coverage"/>'s own alpha channel at the same coordinate, in place - the
    ///     shared per-pixel core of <c>ApplyClipPath</c> (whose <paramref name="coverage"/>
    ///     is always either fully opaque white or fully transparent, per pixel, so this reduces to
    ///     a hard keep/discard) and reused verbatim by nothing else - kept as its own method purely
    ///     so <c>ApplyClipPath</c>'s own child-rasterization loop above is not interleaved
    ///     with per-pixel arithmetic.
    /// </summary>
    internal static void ApplyCoverageClip(Surface content, Surface coverage)
    {
        for (var y = 0; y < content.Height; y++)
        {
            var contentRow = content.GetRowSpan(y);
            var coverageRow = coverage.GetRowSpan(y);
            for (var x = 0; x < content.Width; x++)
            {
                var coverageAlpha = coverageRow[x].A;
                if (coverageAlpha == 255)
                {
                    continue;
                }

                var contentPixel = contentRow[x];
                var newAlpha = coverageAlpha == 0
                    ? (byte)0
                    : (byte)Math.Clamp(MathF.Round(contentPixel.A * (coverageAlpha / 255f)), 0, 255);
                contentRow[x] = new Rgba32(contentPixel.R, contentPixel.G, contentPixel.B, newAlpha);
            }
        }
    }

    /// <summary>
    ///     Multiplies every pixel of <paramref name="content"/>'s own alpha channel, in place, by
    ///     <paramref name="maskSource"/>'s own per-pixel luminance times alpha at the same
    ///     coordinate - the shared per-pixel core of <c>ApplyMask</c>.
    /// </summary>
    /// <param name="content">The buffer being masked, mutated in place.</param>
    /// <param name="maskSource">The already fully rendered mask content buffer.</param>
    /// <remarks>
    ///     Luminance is computed via the shared <see cref="ComputeLuminance(byte, byte, byte)"/>
    ///     helper so this mask path and <c>feColorMatrix type="luminanceToAlpha"</c> use the
    ///     exact same coefficients. An unpainted mask pixel (alpha zero, and so - since a freshly
    ///     allocated <see cref="Surface"/> is all-zero - also black) contributes zero mask value,
    ///     identical to a mask pixel explicitly painted fully transparent, matching the SVG
    ///     specification's own defined mask algorithm (both are "no coverage").
    /// </remarks>
    internal static void ApplyLuminanceMask(Surface content, Surface maskSource)
    {
        for (var y = 0; y < content.Height; y++)
        {
            var contentRow = content.GetRowSpan(y);
            var maskRow = maskSource.GetRowSpan(y);
            for (var x = 0; x < content.Width; x++)
            {
                var maskPixel = maskRow[x];
                var luminance = ComputeLuminance(maskPixel.R, maskPixel.G, maskPixel.B);
                var maskValue = luminance * (maskPixel.A / 255f);

                var contentPixel = contentRow[x];
                var newAlpha = (byte)Math.Clamp(MathF.Round(contentPixel.A * maskValue), 0, 255);
                contentRow[x] = new Rgba32(contentPixel.R, contentPixel.G, contentPixel.B, newAlpha);
            }
        }
    }

    /// <summary>
    ///     Places one resolved region attribute: the plain-value core used by the model
    ///     renderer.
    /// </summary>
    /// <param name="resolved">The attribute resolved in the mode's own way, or <see langword="null"/> when absent or unusable.</param>
    /// <param name="defaultFraction">The initial value as a fraction (<c>-0.1</c> or <c>1.2</c>).</param>
    /// <param name="origin">The bounds' origin on this axis for a coordinate, or <c>0</c> for an extent.</param>
    /// <param name="extent">The bounds' extent on this axis.</param>
    /// <param name="isUserSpaceOnUse">Whether the units are <c>userSpaceOnUse</c>.</param>
    /// <param name="state">The state supplying the viewport.</param>
    /// <param name="axis">The viewport axis a percentage default resolves against.</param>
    /// <returns>The local-space coordinate or extent.</returns>
    internal static float ComposeEffectRegionValue(
        float? resolved, float defaultFraction, float origin, float extent, bool isUserSpaceOnUse, RenderState state, PercentageAxis axis) =>
        isUserSpaceOnUse
            ? resolved ?? (defaultFraction * ResolvePercentageBasis(state, axis))
            : origin + ((resolved ?? defaultFraction) * extent);
}
