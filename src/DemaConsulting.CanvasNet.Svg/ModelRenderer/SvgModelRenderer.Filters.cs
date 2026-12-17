using System.Numerics;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Geometry;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.Serialization;
using static DemaConsulting.CanvasNet.Svg.SvgCodec;

namespace DemaConsulting.CanvasNet.Svg.ModelRenderer;

// The filters of the model renderer: the typed counterpart of EvaluateFilterChain and the filter parts of the effects
// pipeline of SvgCodec (issue #184, step 3). The evaluation state of a chain, the subregion arithmetic, the budgets, and
// every primitive are the helpers of the element renderer taking plain values; this file reads the typed primitives
// where that renderer reads XML attributes, in the same order, so the surfaces it allocates and charges are the same.
internal static partial class SvgModelRenderer
{
    /// <summary>The filter chain of the model renderer: the plain chain plus the environment <c>feImage</c> needs.</summary>
    private sealed class ModelFilterChain : FilterChain
    {
        /// <summary>Initializes a new instance of the <see cref="ModelFilterChain"/> class.</summary>
        /// <param name="primitiveUnitsObjectBoundingBox">Whether the filter's <c>primitiveUnits</c> is <c>objectBoundingBox</c>.</param>
        /// <param name="target">The already-rendered <c>SourceGraphic</c> buffer and its geometry.</param>
        /// <param name="state">The referencing element's own cascaded state.</param>
        /// <param name="context">The render context.</param>
        /// <param name="scope">The recursion depths and the budgets.</param>
        public ModelFilterChain(bool primitiveUnitsObjectBoundingBox, EffectsTarget target, ModelState state, Context context, Scope scope)
            : base(primitiveUnitsObjectBoundingBox, target.Content, target.ReferenceBounds, target.PixelX, target.PixelY, target.Transform, state.Basis, context.FilterBudget)
        {
            ModelState = state;
            Context = context;
            Scope = scope;
        }

        /// <summary>Gets the referencing element's cascaded state.</summary>
        public ModelState ModelState { get; }

        /// <summary>Gets the render context.</summary>
        public Context Context { get; }

        /// <summary>Gets the recursion depths and the budgets.</summary>
        public Scope Scope { get; }
    }

    /// <summary>
    ///     Computes the region of a filter in the local space of the bounds, honoring <c>filterUnits</c>, which defaults to
    ///     <c>objectBoundingBox</c> with the initial region -10%, -10%, 120%, and 120%.
    /// </summary>
    /// <param name="filter">The filter.</param>
    /// <param name="bounds">The referencing element's local-space object bounding box.</param>
    /// <param name="basis">The state that resolves a length written with units or as a percentage.</param>
    /// <returns>The region, or <see langword="null"/> when it has no area or the box cannot map it.</returns>
    private static Rect? ComputeFilterRegionLocalBounds(SvgFilter filter, Rect bounds, RenderState basis)
    {
        if (filter.Units == SvgUnits.UserSpaceOnUse)
        {
            // Absolute lengths, percentages of the viewport; the box is not used
            var x = RegionValue(filter.X, -0.10f, 0f, 0f, true, basis, PercentageAxis.Horizontal);
            var y = RegionValue(filter.Y, -0.10f, 0f, 0f, true, basis, PercentageAxis.Vertical);
            var width = RegionValue(filter.Width, 1.20f, 0f, 0f, true, basis, PercentageAxis.Horizontal);
            var height = RegionValue(filter.Height, 1.20f, 0f, 0f, true, basis, PercentageAxis.Vertical);
            return !float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(width) || !float.IsFinite(height) ||
                width <= 0f || height <= 0f
                ? null
                : new Rect(x, y, width, height);
        }

        if (bounds.IsEmpty || bounds.Width <= 0f || bounds.Height <= 0f)
        {
            return null;
        }

        // A fraction or a percentage of the box; anything else takes the initial value
        var xFraction = FilterRegionFraction(filter.X, -0.10f);
        var yFraction = FilterRegionFraction(filter.Y, -0.10f);
        var widthFraction = FilterRegionFraction(filter.Width, 1.20f);
        var heightFraction = FilterRegionFraction(filter.Height, 1.20f);
        var localRegion = new Rect(
            bounds.X + (xFraction * bounds.Width),
            bounds.Y + (yFraction * bounds.Height),
            widthFraction * bounds.Width,
            heightFraction * bounds.Height);
        return localRegion.Width <= 0f || localRegion.Height <= 0f ? null : localRegion;
    }

    /// <summary>Reads one <c>objectBoundingBox</c> region attribute of a filter: a number or a percentage, as a fraction.</summary>
    /// <param name="length">The specified length, or <see langword="null"/>.</param>
    /// <param name="defaultValue">The initial value.</param>
    /// <returns>The fraction; the initial value for an absent or unusable one.</returns>
    private static float FilterRegionFraction(SvgLength? length, float defaultValue)
    {
        if (length is not { } value || value.Expression is not null)
        {
            return defaultValue;
        }

        // A percentage is a fraction of 1 and a plain number is itself; a length with a unit is not a fraction
        var fraction = value.Unit switch
        {
            SvgUnit.None => value.Value,
            SvgUnit.Percent => value.Value / 100f * 1f,
            _ => float.NaN
        };
        return float.IsFinite(fraction) ? fraction : defaultValue;
    }

    /// <summary>Counts the work units of the primitives of a filter, which charge the budget before any surface is allocated.</summary>
    /// <param name="filter">The filter.</param>
    /// <returns>The sum of the units of every primitive, each at least 1, plus one for a declared subregion.</returns>
    /// <exception cref="InvalidDataException">Thrown when an <c>feConvolveMatrix</c> order or an <c>feTurbulence</c> octave count is out of range.</exception>
    private static int CountFilterPrimitiveWorkUnits(SvgFilter filter)
    {
        var total = 0;
        foreach (var primitive in filter.Primitives)
        {
            var units = primitive switch
            {
                SvgFeMerge merge => Math.Max(1, merge.Nodes.Count),
                SvgFeConvolveMatrix convolve => Math.Max(1, ConvolveOrder(convolve).X * ConvolveOrder(convolve).Y),
                SvgFeTurbulence turbulence => Math.Max(1, LimitTurbulenceOctaves(turbulence.NumOctaves)),
                _ => 1
            };

            // A primitive with an explicit subregion additionally allocates one region-sized clip copy
            total += units + (DeclaresSubregion(primitive) ? 1 : 0);
        }

        return total;
    }

    /// <summary>Tells whether a primitive declares an explicit <c>x</c>, <c>y</c>, <c>width</c>, or <c>height</c>.</summary>
    /// <param name="primitive">The primitive.</param>
    /// <returns><see langword="true"/> when any is present.</returns>
    private static bool DeclaresSubregion(SvgFilterPrimitive primitive) =>
        primitive.X is not null || primitive.Y is not null || primitive.Width is not null || primitive.Height is not null;

    /// <summary>Validates and returns the order of a convolution.</summary>
    /// <param name="convolve">The primitive.</param>
    /// <returns>The order.</returns>
    /// <exception cref="InvalidDataException">Thrown when either component is non-positive or too large.</exception>
    private static (int X, int Y) ConvolveOrder(SvgFeConvolveMatrix convolve) =>
        ValidateConvolveMatrixOrder(convolve.OrderX, convolve.OrderY ?? convolve.OrderX);

    /// <summary>Tells whether a filter reads <c>SourceAlpha</c>, which allocates one more region-sized buffer.</summary>
    /// <param name="filter">The filter.</param>
    /// <returns><see langword="true"/> when any primitive input names <c>SourceAlpha</c>.</returns>
    private static bool FilterUsesSourceAlpha(SvgFilter filter) =>
        filter.Primitives.Any(primitive =>
            primitive.In.Kind == SvgFilterInputKind.SourceAlpha ||
            (SecondInput(primitive) is { Kind: SvgFilterInputKind.SourceAlpha }) ||
            (primitive is SvgFeMerge merge && merge.Nodes.Any(node => node.In.Kind == SvgFilterInputKind.SourceAlpha)));

    /// <summary>Gets the <c>in2</c> input of the primitives that have one.</summary>
    /// <param name="primitive">The primitive.</param>
    /// <returns>The input, or <see langword="null"/> for any other primitive.</returns>
    private static SvgFilterInput? SecondInput(SvgFilterPrimitive primitive) => primitive switch
    {
        SvgFeComposite composite => composite.In2,
        SvgFeBlend blend => blend.In2,
        SvgFeDisplacementMap map => map.In2,
        _ => null
    };

    /// <summary>Writes an input the way a chain names it.</summary>
    /// <param name="input">The input.</param>
    /// <returns>The name, or <see langword="null"/> for the previous result.</returns>
    private static string? InputName(SvgFilterInput input) => input.Kind switch
    {
        SvgFilterInputKind.SourceGraphic => "SourceGraphic",
        SvgFilterInputKind.SourceAlpha => "SourceAlpha",
        SvgFilterInputKind.Named => input.Name,
        _ => null
    };

    /// <summary>Evaluates the primitives of a filter against an already painted buffer.</summary>
    /// <param name="filter">The filter.</param>
    /// <param name="target">The painted buffer and the geometry that maps it back to its element.</param>
    /// <param name="state">The referencing element's computed state.</param>
    /// <param name="context">The render context.</param>
    /// <param name="scope">The recursion depths and the budgets.</param>
    /// <returns>The last result, or the source graphic when no primitive produced one.</returns>
    private static Surface EvaluateFilterChain(SvgFilter filter, EffectsTarget target, ModelState state, Context context, Scope scope)
    {
        var chain = new ModelFilterChain(filter.PrimitiveUnits == SvgUnits.ObjectBoundingBox, target, state, context, scope);
        foreach (var primitive in filter.Primitives)
        {
            EvaluatePrimitive(primitive, chain);
        }

        return chain.PreviousResult ?? chain.SourceGraphic;
    }

    /// <summary>Evaluates one primitive against the chain, clips its output to its subregion, and records its named result.</summary>
    /// <param name="primitive">The primitive.</param>
    /// <param name="chain">The evaluation state of the enclosing filter.</param>
    private static void EvaluatePrimitive(SvgFilterPrimitive primitive, ModelFilterChain chain)
    {
        var defaultSubregion = ResolveDefaultPrimitiveSubregion(primitive, chain);
        var hasSubregion = DeclaresSubregion(primitive);
        var primitiveSubregion = hasSubregion
            ? ResolvePrimitiveSubregionPixelBounds(chain, defaultSubregion, (name, fallback) => ReadSubregionValue(primitive, name, fallback, chain))
            : defaultSubregion;

        var input = chain.ResolveInput(InputName(primitive.In), out var inputSubregion);
        var output = ApplyPrimitive(primitive, chain, input, inputSubregion, primitiveSubregion);
        FinishPrimitive(chain, input, output, hasSubregion, primitiveSubregion, primitive.Result);
    }

    /// <summary>Reads one of a primitive's <c>x</c>, <c>y</c>, <c>width</c>, or <c>height</c> in the filter's primitive units.</summary>
    /// <param name="primitive">The primitive.</param>
    /// <param name="name">The attribute name.</param>
    /// <param name="fallback">The value, in primitive units, when the attribute is absent or unusable.</param>
    /// <param name="chain">The evaluation state of the enclosing filter.</param>
    /// <returns>The value in primitive units.</returns>
    private static float ReadSubregionValue(SvgFilterPrimitive primitive, string name, float fallback, ModelFilterChain chain)
    {
        var length = name switch
        {
            "x" => primitive.X,
            "y" => primitive.Y,
            "width" => primitive.Width,
            _ => primitive.Height
        };
        if (length is not { } value)
        {
            return fallback;
        }

        if (chain.PrimitiveUnitsObjectBoundingBox)
        {
            return TryResolveSvgLength(value, chain.State, PercentageAxis.Fraction, out var fraction, out _, enforceMagnitude: false) ? fraction : fallback;
        }

        var axis = name is "x" or "width" ? PercentageAxis.Horizontal : PercentageAxis.Vertical;
        return TryResolveSvgLength(value, chain.State, axis, out var resolved, out _) ? resolved : fallback;
    }

    /// <summary>Resolves a primitive's default subregion: the union of its inputs' subregions, or the whole region for a generator.</summary>
    /// <param name="primitive">The primitive.</param>
    /// <param name="chain">The evaluation state of the enclosing filter.</param>
    /// <returns>The subregion in filter-buffer pixels.</returns>
    private static PixelRect ResolveDefaultPrimitiveSubregion(SvgFilterPrimitive primitive, ModelFilterChain chain)
    {
        switch (primitive)
        {
            case SvgFeFlood or SvgFeImage or SvgFeTurbulence or SvgFeTile:
                return chain.FullRegion;

            case SvgFeMerge merge:
                return merge.Nodes.Count == 0
                    ? chain.FullRegion
                    : merge.Nodes.Aggregate(new PixelRect(0, 0, 0, 0), (union, node) =>
                        UnionPrimitiveSubregions(union, chain.SubregionOf(InputName(node.In))));

            case SvgFeComposite or SvgFeBlend or SvgFeDisplacementMap:
                return UnionPrimitiveSubregions(
                    chain.SubregionOf(InputName(primitive.In)),
                    chain.SubregionOf(InputName(SecondInput(primitive)!.Value)));

            default:
                return chain.SubregionOf(InputName(primitive.In));
        }
    }

    /// <summary>Applies one primitive to its resolved input.</summary>
    /// <param name="primitive">The primitive.</param>
    /// <param name="chain">The evaluation state of the enclosing filter.</param>
    /// <param name="input">The resolved <c>in</c> buffer.</param>
    /// <param name="inputSubregion">The subregion of the <c>in</c> buffer.</param>
    /// <param name="primitiveSubregion">The primitive's own subregion.</param>
    /// <returns>The primitive's output; the input itself for a primitive that passes it through.</returns>
    private static Surface ApplyPrimitive(
        SvgFilterPrimitive primitive,
        ModelFilterChain chain,
        Surface input,
        PixelRect inputSubregion,
        PixelRect primitiveSubregion)
    {
        var width = chain.SourceGraphic.Width;
        var height = chain.SourceGraphic.Height;
        var scaleX = chain.ScaleX;
        var scaleY = chain.ScaleY;

        switch (primitive)
        {
            case SvgFeFlood:
                return ApplyFeFloodValues(FloodColor(primitive, chain.Context.Document), FloodOpacity(primitive), width, height);

            case SvgFeGaussianBlur blur:
                return ApplyFeGaussianBlurValues(blur.StdDeviationX, blur.StdDeviationY ?? blur.StdDeviationX, input, scaleX, scaleY);

            case SvgFeOffset offset:
                return ApplyFeOffsetValues(offset.Dx, offset.Dy, input, scaleX, scaleY);

            case SvgFeComposite composite:
                return ApplyFeCompositeValues(
                    CompositeOperatorText(composite.Operator),
                    composite.K1,
                    composite.K2,
                    composite.K3,
                    composite.K4,
                    input,
                    chain.ResolveInput(InputName(composite.In2), out _));

            case SvgFeBlend blend:
                return ApplyFeBlendValues(SvgKeywords.BlendMode.ToText(blend.Mode), input, chain.ResolveInput(InputName(blend.In2), out _));

            case SvgFeMerge merge:
                return ApplyFeMergeValues(merge.Nodes.Select(node => InputName(node.In)), width, height, name => chain.ResolveInput(name, out _));

            case SvgFeColorMatrix matrix:
                return ApplyFeColorMatrixValues(ColorMatrixTypeText(matrix.Type), matrix.Values.ToArray(), input);

            case SvgFeComponentTransfer transfer:
                return ApplyFeComponentTransferValues(
                    TransferFunction(transfer.FuncR),
                    TransferFunction(transfer.FuncG),
                    TransferFunction(transfer.FuncB),
                    TransferFunction(transfer.FuncA),
                    input);

            case SvgFeMorphology morphology:
                return ApplyFeMorphologyValues(
                    morphology.Operator == SvgMorphologyOperator.Dilate,
                    morphology.RadiusY is { } radiusY ? [morphology.RadiusX, radiusY] : [morphology.RadiusX],
                    input,
                    scaleX,
                    scaleY);

            case SvgFeConvolveMatrix convolve:
                return ApplyFeConvolveMatrixValues(
                    ConvolveOrder(convolve),
                    [.. convolve.KernelMatrix],
                    convolve.Divisor,
                    convolve.Bias,
                    convolve.TargetX,
                    convolve.TargetY,
                    convolve.EdgeMode switch
                    {
                        SvgEdgeMode.Wrap => ConvolveEdgeMode.Wrap,
                        SvgEdgeMode.None => ConvolveEdgeMode.None,
                        _ => ConvolveEdgeMode.Duplicate
                    },
                    convolve.PreserveAlpha,
                    input);

            case SvgFeDisplacementMap map:
                return ApplyFeDisplacementMapValues(
                    map.Scale,
                    ChannelLetter(map.XChannel),
                    ChannelLetter(map.YChannel),
                    input,
                    chain.ResolveInput(InputName(map.In2), out _),
                    scaleX,
                    scaleY);

            case SvgFeTile:
                return ApplyFeTile(input, inputSubregion);

            case SvgFeDropShadow shadow:
                return ApplyFeDropShadowValues(
                    shadow.StdDeviationX,
                    shadow.StdDeviationY ?? shadow.StdDeviationX,
                    shadow.Dx,
                    shadow.Dy,
                    FloodColor(primitive, chain.Context.Document),
                    FloodOpacity(primitive),
                    input,
                    scaleX,
                    scaleY);

            case SvgFeImage image:
                return ApplyFeImage(image, chain, primitiveSubregion);

            case SvgFeLighting { Kind: SvgLightingKind.Diffuse } diffuse:
                return ApplyFeDiffuseLightingValues(diffuse.SurfaceScale, diffuse.Constant, LightingColor(diffuse, chain.Context.Document), ToLightSpec(diffuse.Light), input, chain);

            case SvgFeLighting specular:
                return ApplyFeSpecularLightingValues(
                    specular.SurfaceScale,
                    specular.Constant,
                    specular.SpecularExponent,
                    LightingColor(specular, chain.Context.Document),
                    ToLightSpec(specular.Light),
                    input,
                    chain);

            case SvgFeTurbulence turbulence:
                return ApplyFeTurbulenceValues(
                    turbulence.Seed,
                    float.IsFinite(turbulence.BaseFrequencyX) ? turbulence.BaseFrequencyX : 0f,
                    float.IsFinite(turbulence.BaseFrequencyY ?? turbulence.BaseFrequencyX) ? turbulence.BaseFrequencyY ?? turbulence.BaseFrequencyX : 0f,
                    LimitTurbulenceOctaves(turbulence.NumOctaves),
                    turbulence.Type == SvgTurbulenceType.FractalNoise,
                    width,
                    height,
                    chain.Scale,
                    chain.RegionPixelX,
                    chain.RegionPixelY);

            default:
                return input;
        }
    }

    /// <summary>Paints the image of an <c>feImage</c> into a new buffer: a data URI into the subregion, a fragment as an element.</summary>
    /// <param name="image">The primitive.</param>
    /// <param name="chain">The evaluation state of the enclosing filter.</param>
    /// <param name="primitiveSubregion">The primitive's own resolved subregion.</param>
    /// <returns>The new buffer.</returns>
    private static Surface ApplyFeImage(SvgFeImage image, ModelFilterChain chain, PixelRect primitiveSubregion)
    {
        var output = new Surface(chain.SourceGraphic.Width, chain.SourceGraphic.Height);
        var href = image.Href?.Raw;
        if (string.IsNullOrEmpty(href))
        {
            return output;
        }

        if (TryParseDataUri(href, out var mimeType, out var base64Payload))
        {
            RenderFeImageDataUri(ToCodecAspectRatio(image.AspectRatio), mimeType, base64Payload, chain.Budget, primitiveSubregion, output);
            return output;
        }

        // Anything else is read as a reference to an element of the document
        var scope = chain.Scope;
        var hrefId = ExtractFragmentId(href);
        if (hrefId == null || chain.Context.Document.Find(hrefId) is not { } target || scope.UseDepth >= MaxUseDepth)
        {
            return output;
        }

        var regionArea = (long)output.Width * output.Height;
        if (!chain.Budget.TryCharge(regionArea))
        {
            return output;
        }

        var localToTemp = chain.Transform * Matrix3x2.CreateTranslation(-chain.RegionPixelX, -chain.RegionPixelY);
        RenderNode(target, ModelState.InitialWithin(chain.ModelState), localToTemp, chain.Context.WithSurface(output), scope.NestedUse());
        return output;
    }

    /// <summary>Reads the flood color of a primitive.</summary>
    /// <param name="primitive">The <c>feFlood</c> or <c>feDropShadow</c>.</param>
    /// <param name="document">The document, which resolves <c>currentColor</c> and <c>inherit</c> from the primitive's place in it.</param>
    /// <returns>The color; opaque black unless one is specified.</returns>
    private static Rgba32 FloodColor(SvgFilterPrimitive primitive, SvgDocument document) =>
        ResolveColorProperty(document, primitive, style => style.FloodColor, new Rgba32(0, 0, 0, 255));

    /// <summary>Reads the flood opacity of a primitive.</summary>
    /// <param name="primitive">The <c>feFlood</c> or <c>feDropShadow</c>.</param>
    /// <returns>The opacity; 1 unless one is specified.</returns>
    private static float FloodOpacity(SvgFilterPrimitive primitive) =>
        primitive.Style.FloodOpacity.Kind == SvgValueKind.Value ? primitive.Style.FloodOpacity.Value : 1f;

    /// <summary>Reads the lighting color of a primitive.</summary>
    /// <param name="primitive">The lighting primitive.</param>
    /// <param name="document">The document, which resolves <c>currentColor</c> and <c>inherit</c> from the primitive's place in it.</param>
    /// <returns>Each channel from 0 to 1; white unless a color is specified.</returns>
    private static Vector3 LightingColor(SvgFilterPrimitive primitive, SvgDocument document)
    {
        var color = ResolveColorProperty(document, primitive, style => style.LightingColor, new Rgba32(255, 255, 255, 255));
        return new Vector3(color.R / 255f, color.G / 255f, color.B / 255f);
    }

    /// <summary>Maps a typed light source to the plain values the lighting helpers take.</summary>
    /// <param name="light">The light, or <see langword="null"/>.</param>
    /// <returns>The plain light, or <see langword="null"/>.</returns>
    private static LightSpec? ToLightSpec(SvgLightSource? light) => light switch
    {
        SvgDistantLight distant => new LightSpec(LightKind.Distant, distant.Azimuth, distant.Elevation, 0f, 0f, 0f, 0f, 0f, 0f, 1f, null),
        SvgPointLight point => new LightSpec(LightKind.Point, 0f, 0f, point.X, point.Y, point.Z, 0f, 0f, 0f, 1f, null),
        SvgSpotLight spot => new LightSpec(
            LightKind.Spot,
            0f,
            0f,
            spot.X,
            spot.Y,
            spot.Z,
            spot.PointsAtX,
            spot.PointsAtY,
            spot.PointsAtZ,
            spot.SpecularExponent,
            spot.LimitingConeAngle),
        _ => null
    };

    /// <summary>Maps a typed transfer function to the plain one; an absent function is the identity.</summary>
    /// <param name="function">The function, or <see langword="null"/>.</param>
    /// <returns>The plain function.</returns>
    private static ComponentTransferFunction TransferFunction(SvgFeFunc? function) =>
        function is null
            ? new ComponentTransferFunction(ComponentTransferType.Identity, [], 1f, 0f, 1f, 1f, 0f)
            : new ComponentTransferFunction(
                function.Type switch
                {
                    SvgFuncType.Table => ComponentTransferType.Table,
                    SvgFuncType.Discrete => ComponentTransferType.Discrete,
                    SvgFuncType.Linear => ComponentTransferType.Linear,
                    SvgFuncType.Gamma => ComponentTransferType.Gamma,
                    _ => ComponentTransferType.Identity
                },
                [.. function.TableValues],
                function.Slope,
                function.Intercept,
                function.Amplitude,
                function.Exponent,
                function.Offset);

    /// <summary>Writes a composite operator as the element renderer reads it.</summary>
    /// <param name="op">The operator.</param>
    /// <returns>The lower-case keyword.</returns>
    private static string CompositeOperatorText(SvgCompositeOperator op) => op switch
    {
        SvgCompositeOperator.In => "in",
        SvgCompositeOperator.Out => "out",
        SvgCompositeOperator.Atop => "atop",
        SvgCompositeOperator.Xor => "xor",
        SvgCompositeOperator.Arithmetic => "arithmetic",
        _ => "over"
    };

    /// <summary>Writes a color matrix type as the element renderer reads it.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The keyword.</returns>
    private static string ColorMatrixTypeText(SvgColorMatrixType type) => type switch
    {
        SvgColorMatrixType.Saturate => "saturate",
        SvgColorMatrixType.HueRotate => "hueRotate",
        SvgColorMatrixType.LuminanceToAlpha => "luminanceToAlpha",
        _ => "matrix"
    };

    /// <summary>Writes a channel as the upper-case letter the displacement helper reads.</summary>
    /// <param name="channel">The channel.</param>
    /// <returns>The letter.</returns>
    private static char ChannelLetter(SvgChannel channel) => channel switch
    {
        SvgChannel.R => 'R',
        SvgChannel.G => 'G',
        SvgChannel.B => 'B',
        _ => 'A'
    };
}
