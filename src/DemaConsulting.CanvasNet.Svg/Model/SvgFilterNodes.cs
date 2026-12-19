namespace DemaConsulting.CanvasNet.Svg.Model;

/// <summary>How a filter primitive names its input.</summary>
/// <remarks>New members may be added in a later version, so a <c>switch</c> over it needs a default case.</remarks>
public enum SvgFilterInputKind
{
    /// <summary>The attribute is absent: the previous primitive's result (or the source graphic for the first).</summary>
    Previous,

    /// <summary><c>SourceGraphic</c>.</summary>
    SourceGraphic,

    /// <summary><c>SourceAlpha</c>.</summary>
    SourceAlpha,

    /// <summary>The <c>result</c> of an earlier primitive, by name.</summary>
    Named,
}

/// <summary>A filter primitive input (<c>in</c> or <c>in2</c>).</summary>
/// <param name="Kind">How the input is named.</param>
/// <param name="Name">The result name when <paramref name="Kind"/> is <see cref="SvgFilterInputKind.Named"/>.</param>
public readonly record struct SvgFilterInput(SvgFilterInputKind Kind, string? Name);

/// <summary>An <c>feComposite</c> operator.</summary>
/// <remarks>New members may be added if the Filter Effects specification adds operators, so a <c>switch</c> over it needs a default case.</remarks>
public enum SvgCompositeOperator
{
    /// <summary><c>over</c>.</summary>
    Over,

    /// <summary><c>in</c>.</summary>
    In,

    /// <summary><c>out</c>.</summary>
    Out,

    /// <summary><c>atop</c>.</summary>
    Atop,

    /// <summary><c>xor</c>.</summary>
    Xor,

    /// <summary><c>arithmetic</c>, using <c>k1</c> to <c>k4</c>.</summary>
    Arithmetic,
}

/// <summary>An <c>feBlend</c> mode.</summary>
/// <remarks>The keyword set follows CSS Compositing, which may grow: new members may be added, so a <c>switch</c> over it needs a default case.</remarks>
public enum SvgBlendMode
{
    /// <summary><c>normal</c>.</summary>
    Normal,

    /// <summary><c>multiply</c>.</summary>
    Multiply,

    /// <summary><c>screen</c>.</summary>
    Screen,

    /// <summary><c>darken</c>.</summary>
    Darken,

    /// <summary><c>lighten</c>.</summary>
    Lighten,

    /// <summary><c>overlay</c>.</summary>
    Overlay,

    /// <summary><c>color-dodge</c>.</summary>
    ColorDodge,

    /// <summary><c>color-burn</c>.</summary>
    ColorBurn,

    /// <summary><c>hard-light</c>.</summary>
    HardLight,

    /// <summary><c>soft-light</c>.</summary>
    SoftLight,

    /// <summary><c>difference</c>.</summary>
    Difference,

    /// <summary><c>exclusion</c>.</summary>
    Exclusion,

    /// <summary><c>hue</c>.</summary>
    Hue,

    /// <summary><c>saturation</c>.</summary>
    Saturation,

    /// <summary><c>color</c>.</summary>
    Color,

    /// <summary><c>luminosity</c>.</summary>
    Luminosity,
}

/// <summary>An <c>feColorMatrix</c> type.</summary>
/// <remarks>New members may be added in a later version, so a <c>switch</c> over it needs a default case.</remarks>
public enum SvgColorMatrixType
{
    /// <summary><c>matrix</c>, twenty values.</summary>
    Matrix,

    /// <summary><c>saturate</c>, one value.</summary>
    Saturate,

    /// <summary><c>hueRotate</c>, one value in degrees.</summary>
    HueRotate,

    /// <summary><c>luminanceToAlpha</c>, no values.</summary>
    LuminanceToAlpha,
}

/// <summary>A transfer function type of <c>feFuncR</c>, <c>feFuncG</c>, <c>feFuncB</c>, and <c>feFuncA</c>.</summary>
/// <remarks>New members may be added in a later version, so a <c>switch</c> over it needs a default case.</remarks>
public enum SvgFuncType
{
    /// <summary><c>identity</c>.</summary>
    Identity,

    /// <summary><c>table</c>.</summary>
    Table,

    /// <summary><c>discrete</c>.</summary>
    Discrete,

    /// <summary><c>linear</c>.</summary>
    Linear,

    /// <summary><c>gamma</c>.</summary>
    Gamma,
}

/// <summary>A color channel.</summary>
/// <remarks>New members may be added in a later version, so a <c>switch</c> over it needs a default case.</remarks>
public enum SvgChannel
{
    /// <summary>Red (<c>R</c>).</summary>
    R,

    /// <summary>Green (<c>G</c>).</summary>
    G,

    /// <summary>Blue (<c>B</c>).</summary>
    B,

    /// <summary>Alpha (<c>A</c>).</summary>
    A,
}

/// <summary>An <c>feMorphology</c> operator.</summary>
/// <remarks>New members may be added in a later version, so a <c>switch</c> over it needs a default case.</remarks>
public enum SvgMorphologyOperator
{
    /// <summary><c>erode</c>.</summary>
    Erode,

    /// <summary><c>dilate</c>.</summary>
    Dilate,
}

/// <summary>An <c>edgeMode</c> of <c>feConvolveMatrix</c>.</summary>
/// <remarks>New members may be added in a later version, so a <c>switch</c> over it needs a default case.</remarks>
public enum SvgEdgeMode
{
    /// <summary><c>duplicate</c>.</summary>
    Duplicate,

    /// <summary><c>wrap</c>.</summary>
    Wrap,

    /// <summary><c>none</c>.</summary>
    None,
}

/// <summary>The lighting model of an <c>feDiffuseLighting</c> or <c>feSpecularLighting</c>.</summary>
/// <remarks>New members may be added in a later version, so a <c>switch</c> over it needs a default case.</remarks>
public enum SvgLightingKind
{
    /// <summary><c>feDiffuseLighting</c>.</summary>
    Diffuse,

    /// <summary><c>feSpecularLighting</c>.</summary>
    Specular,
}

/// <summary>The <c>type</c> of an <c>feTurbulence</c>.</summary>
/// <remarks>New members may be added in a later version, so a <c>switch</c> over it needs a default case.</remarks>
public enum SvgTurbulenceType
{
    /// <summary><c>turbulence</c>.</summary>
    Turbulence,

    /// <summary><c>fractalNoise</c>.</summary>
    FractalNoise,
}

/// <summary>A light source child of a lighting primitive.</summary>
public abstract record SvgLightSource : SvgNode
{
    /// <summary>Prevents derivation outside the assembly, keeping the hierarchy closed.</summary>
    private protected SvgLightSource()
    {
    }
}

/// <summary>An <c>feDistantLight</c>.</summary>
/// <param name="Azimuth">The azimuth in degrees.</param>
/// <param name="Elevation">The elevation in degrees.</param>
public sealed record SvgDistantLight(float Azimuth, float Elevation) : SvgLightSource;

/// <summary>An <c>fePointLight</c>.</summary>
/// <param name="X">The x position.</param>
/// <param name="Y">The y position.</param>
/// <param name="Z">The z position.</param>
public sealed record SvgPointLight(float X, float Y, float Z) : SvgLightSource;

/// <summary>An <c>feSpotLight</c>.</summary>
/// <param name="X">The x position.</param>
/// <param name="Y">The y position.</param>
/// <param name="Z">The z position.</param>
/// <param name="PointsAtX">The x of the target point.</param>
/// <param name="PointsAtY">The y of the target point.</param>
/// <param name="PointsAtZ">The z of the target point.</param>
/// <param name="SpecularExponent">The focus exponent.</param>
/// <param name="LimitingConeAngle">The cone limit in degrees, or <see langword="null"/>.</param>
public sealed record SvgSpotLight(
    float X,
    float Y,
    float Z,
    float PointsAtX,
    float PointsAtY,
    float PointsAtZ,
    float SpecularExponent,
    float? LimitingConeAngle) : SvgLightSource;

/// <summary>The base of every filter primitive; each <c>fe*</c> element has its own sealed record.</summary>
public abstract record SvgFilterPrimitive : SvgElement
{
    /// <summary>Prevents derivation outside the assembly, keeping the hierarchy closed.</summary>
    private protected SvgFilterPrimitive()
    {
    }

    /// <summary>Gets the <c>in</c> input.</summary>
    public SvgFilterInput In { get; init; }

    /// <summary>Gets the <c>result</c> name, or <see langword="null"/>.</summary>
    public string? Result { get; init; }

    /// <summary>Gets the primitive subregion <c>x</c>, or <see langword="null"/>.</summary>
    public SvgLength? X { get; init; }

    /// <summary>Gets the primitive subregion <c>y</c>, or <see langword="null"/>.</summary>
    public SvgLength? Y { get; init; }

    /// <summary>Gets the primitive subregion <c>width</c>, or <see langword="null"/>.</summary>
    public SvgLength? Width { get; init; }

    /// <summary>Gets the primitive subregion <c>height</c>, or <see langword="null"/>.</summary>
    public SvgLength? Height { get; init; }
}

/// <summary>An <c>feFlood</c>; the color and opacity are the <c>flood-color</c> and <c>flood-opacity</c> style.</summary>
public sealed record SvgFeFlood : SvgFilterPrimitive;

/// <summary>An <c>feGaussianBlur</c>.</summary>
public sealed record SvgFeGaussianBlur : SvgFilterPrimitive
{
    /// <summary>Gets the horizontal standard deviation.</summary>
    public float StdDeviationX { get; init; }

    /// <summary>Gets the vertical standard deviation, or <see langword="null"/> when a single value was given.</summary>
    public float? StdDeviationY { get; init; }
}

/// <summary>An <c>feOffset</c>.</summary>
public sealed record SvgFeOffset : SvgFilterPrimitive
{
    /// <summary>Gets the horizontal offset.</summary>
    public float Dx { get; init; }

    /// <summary>Gets the vertical offset.</summary>
    public float Dy { get; init; }
}

/// <summary>An <c>feComposite</c>.</summary>
public sealed record SvgFeComposite : SvgFilterPrimitive
{
    /// <summary>Gets the <c>in2</c> input.</summary>
    public SvgFilterInput In2 { get; init; }

    /// <summary>Gets the <c>operator</c>.</summary>
    public SvgCompositeOperator Operator { get; init; }

    /// <summary>Gets <c>k1</c>.</summary>
    public float K1 { get; init; }

    /// <summary>Gets <c>k2</c>.</summary>
    public float K2 { get; init; }

    /// <summary>Gets <c>k3</c>.</summary>
    public float K3 { get; init; }

    /// <summary>Gets <c>k4</c>.</summary>
    public float K4 { get; init; }
}

/// <summary>An <c>feMergeNode</c>.</summary>
/// <param name="In">The merged input.</param>
public sealed record SvgFeMergeNode(SvgFilterInput In) : SvgNode;

/// <summary>An <c>feMerge</c>.</summary>
public sealed record SvgFeMerge : SvgFilterPrimitive
{
    /// <summary>Gets the merged inputs, bottom to top.</summary>
    public IReadOnlyList<SvgFeMergeNode> Nodes { get; init => field = SvgList<SvgFeMergeNode>.From(value); } = SvgList<SvgFeMergeNode>.Empty;

    /// <inheritdoc/>
    internal override IEnumerable<SvgNode> GetChildren() => Nodes;
}

/// <summary>An <c>feBlend</c>.</summary>
public sealed record SvgFeBlend : SvgFilterPrimitive
{
    /// <summary>Gets the <c>in2</c> input.</summary>
    public SvgFilterInput In2 { get; init; }

    /// <summary>Gets the blend <c>mode</c>.</summary>
    public SvgBlendMode Mode { get; init; }
}

/// <summary>An <c>feColorMatrix</c>.</summary>
public sealed record SvgFeColorMatrix : SvgFilterPrimitive
{
    /// <summary>Gets the <c>type</c>.</summary>
    public SvgColorMatrixType Type { get; init; }

    /// <summary>Gets the <c>values</c>.</summary>
    public IReadOnlyList<float> Values { get; init => field = SvgList<float>.From(value); } = SvgList<float>.Empty;
}

/// <summary>One <c>feFuncR</c>, <c>feFuncG</c>, <c>feFuncB</c>, or <c>feFuncA</c> transfer function.</summary>
public sealed record SvgFeFunc : SvgNode
{
    /// <summary>Gets the channel the function transfers.</summary>
    public SvgChannel Channel { get; init; }

    /// <summary>Gets the function <c>type</c>.</summary>
    public SvgFuncType Type { get; init; }

    /// <summary>Gets the <c>tableValues</c> list.</summary>
    public IReadOnlyList<float> TableValues { get; init => field = SvgList<float>.From(value); } = SvgList<float>.Empty;

    /// <summary>Gets the <c>slope</c>; the default is 1.</summary>
    public float Slope { get; init; } = 1;

    /// <summary>Gets the <c>intercept</c>; the default is 0.</summary>
    public float Intercept { get; init; }

    /// <summary>Gets the <c>amplitude</c>; the default is 1.</summary>
    public float Amplitude { get; init; } = 1;

    /// <summary>Gets the <c>exponent</c>; the default is 1.</summary>
    public float Exponent { get; init; } = 1;

    /// <summary>Gets the <c>offset</c>; the default is 0.</summary>
    public float Offset { get; init; }
}

/// <summary>An <c>feComponentTransfer</c>.</summary>
public sealed record SvgFeComponentTransfer : SvgFilterPrimitive
{
    /// <summary>Gets the red function, or <see langword="null"/>.</summary>
    public SvgFeFunc? FuncR { get; init; }

    /// <summary>Gets the green function, or <see langword="null"/>.</summary>
    public SvgFeFunc? FuncG { get; init; }

    /// <summary>Gets the blue function, or <see langword="null"/>.</summary>
    public SvgFeFunc? FuncB { get; init; }

    /// <summary>Gets the alpha function, or <see langword="null"/>.</summary>
    public SvgFeFunc? FuncA { get; init; }

    /// <inheritdoc/>
    internal override IEnumerable<SvgNode> GetChildren() =>
        new SvgNode?[] { FuncR, FuncG, FuncB, FuncA }.OfType<SvgNode>();
}

/// <summary>An <c>feMorphology</c>.</summary>
public sealed record SvgFeMorphology : SvgFilterPrimitive
{
    /// <summary>Gets the <c>operator</c>.</summary>
    public SvgMorphologyOperator Operator { get; init; }

    /// <summary>Gets the horizontal radius.</summary>
    public float RadiusX { get; init; }

    /// <summary>Gets the vertical radius, or <see langword="null"/> when a single value was given.</summary>
    public float? RadiusY { get; init; }
}

/// <summary>An <c>feConvolveMatrix</c>.</summary>
public sealed record SvgFeConvolveMatrix : SvgFilterPrimitive
{
    /// <summary>Gets the horizontal <c>order</c>.</summary>
    public int OrderX { get; init; } = 3;

    /// <summary>Gets the vertical <c>order</c>, or <see langword="null"/> when a single value was given.</summary>
    public int? OrderY { get; init; }

    /// <summary>Gets the <c>kernelMatrix</c>.</summary>
    public IReadOnlyList<float> KernelMatrix { get; init => field = SvgList<float>.From(value); } = SvgList<float>.Empty;

    /// <summary>Gets the <c>divisor</c>, or <see langword="null"/> for the sum of the kernel.</summary>
    public float? Divisor { get; init; }

    /// <summary>Gets the <c>bias</c>.</summary>
    public float Bias { get; init; }

    /// <summary>Gets the <c>targetX</c>, or <see langword="null"/>.</summary>
    public int? TargetX { get; init; }

    /// <summary>Gets the <c>targetY</c>, or <see langword="null"/>.</summary>
    public int? TargetY { get; init; }

    /// <summary>Gets the <c>edgeMode</c>.</summary>
    public SvgEdgeMode EdgeMode { get; init; }

    /// <summary>Gets a value indicating whether <c>preserveAlpha</c> is true.</summary>
    public bool PreserveAlpha { get; init; }
}

/// <summary>An <c>feDisplacementMap</c>.</summary>
public sealed record SvgFeDisplacementMap : SvgFilterPrimitive
{
    /// <summary>Gets the <c>in2</c> input.</summary>
    public SvgFilterInput In2 { get; init; }

    /// <summary>Gets the <c>scale</c>.</summary>
    public float Scale { get; init; }

    /// <summary>Gets the <c>xChannelSelector</c>.</summary>
    public SvgChannel XChannel { get; init; } = SvgChannel.A;

    /// <summary>Gets the <c>yChannelSelector</c>.</summary>
    public SvgChannel YChannel { get; init; } = SvgChannel.A;
}

/// <summary>An <c>feTile</c>.</summary>
public sealed record SvgFeTile : SvgFilterPrimitive;

/// <summary>An <c>feDropShadow</c>; the color and opacity are the <c>flood-color</c> and <c>flood-opacity</c> style.</summary>
public sealed record SvgFeDropShadow : SvgFilterPrimitive
{
    /// <summary>Gets the horizontal offset.</summary>
    public float Dx { get; init; } = 2;

    /// <summary>Gets the vertical offset.</summary>
    public float Dy { get; init; } = 2;

    /// <summary>Gets the horizontal standard deviation.</summary>
    public float StdDeviationX { get; init; } = 2;

    /// <summary>Gets the vertical standard deviation, or <see langword="null"/> when a single value was given.</summary>
    public float? StdDeviationY { get; init; }
}

/// <summary>An <c>feImage</c>.</summary>
public sealed record SvgFeImage : SvgFilterPrimitive
{
    /// <summary>Gets the <c>href</c>, or <see langword="null"/>.</summary>
    public SvgHref? Href { get; init; }

    /// <summary>Gets the <c>preserveAspectRatio</c>.</summary>
    public SvgAspectRatio AspectRatio { get; init; } = SvgAspectRatio.Default;
}

/// <summary>An <c>feDiffuseLighting</c> or <c>feSpecularLighting</c>; the color is the <c>lighting-color</c> style.</summary>
public sealed record SvgFeLighting : SvgFilterPrimitive
{
    /// <summary>Gets whether the lighting is diffuse or specular.</summary>
    public SvgLightingKind Kind { get; init; }

    /// <summary>Gets the <c>surfaceScale</c>.</summary>
    public float SurfaceScale { get; init; } = 1;

    /// <summary>Gets the <c>diffuseConstant</c> or <c>specularConstant</c>.</summary>
    public float Constant { get; init; } = 1;

    /// <summary>Gets the <c>specularExponent</c> (specular lighting only).</summary>
    public float SpecularExponent { get; init; } = 1;

    /// <summary>Gets the light source child, or <see langword="null"/>.</summary>
    public SvgLightSource? Light { get; init; }

    /// <inheritdoc/>
    internal override IEnumerable<SvgNode> GetChildren() => Light is null ? [] : [Light];
}

/// <summary>An <c>feTurbulence</c>.</summary>
public sealed record SvgFeTurbulence : SvgFilterPrimitive
{
    /// <summary>Gets the horizontal <c>baseFrequency</c>.</summary>
    public float BaseFrequencyX { get; init; }

    /// <summary>Gets the vertical <c>baseFrequency</c>, or <see langword="null"/> when a single value was given.</summary>
    public float? BaseFrequencyY { get; init; }

    /// <summary>Gets the <c>numOctaves</c>.</summary>
    public int NumOctaves { get; init; } = 1;

    /// <summary>Gets the <c>seed</c>.</summary>
    public float Seed { get; init; }

    /// <summary>Gets a value indicating whether <c>stitchTiles</c> is <c>stitch</c>.</summary>
    public bool StitchTiles { get; init; }

    /// <summary>Gets the <c>type</c>.</summary>
    public SvgTurbulenceType Type { get; init; }
}

/// <summary>A <c>filter</c> element.</summary>
public sealed record SvgFilter : SvgElement
{
    /// <summary>Gets the <c>filterUnits</c>, or <see langword="null"/>.</summary>
    public SvgUnits? Units { get; init; }

    /// <summary>Gets the <c>primitiveUnits</c>, or <see langword="null"/>.</summary>
    public SvgUnits? PrimitiveUnits { get; init; }

    /// <summary>Gets the filter region <c>x</c>, or <see langword="null"/>.</summary>
    public SvgLength? X { get; init; }

    /// <summary>Gets the filter region <c>y</c>, or <see langword="null"/>.</summary>
    public SvgLength? Y { get; init; }

    /// <summary>Gets the filter region <c>width</c>, or <see langword="null"/>.</summary>
    public SvgLength? Width { get; init; }

    /// <summary>Gets the filter region <c>height</c>, or <see langword="null"/>.</summary>
    public SvgLength? Height { get; init; }

    /// <summary>Gets the primitives in document order.</summary>
    public IReadOnlyList<SvgFilterPrimitive> Primitives { get; init => field = SvgList<SvgFilterPrimitive>.From(value); } = SvgList<SvgFilterPrimitive>.Empty;

    /// <inheritdoc/>
    internal override IEnumerable<SvgNode> GetChildren() => Primitives;
}
