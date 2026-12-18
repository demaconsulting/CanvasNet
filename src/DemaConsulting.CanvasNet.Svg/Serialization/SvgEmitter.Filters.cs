using DemaConsulting.CanvasNet.Svg.Model;

namespace DemaConsulting.CanvasNet.Svg.Serialization;

/// <summary>The filter half of <see cref="SvgEmitter"/>: writes <c>filter</c> and its primitives.</summary>
/// <remarks>An attribute is omitted when it equals the value a reader assumes for an absent attribute.</remarks>
internal sealed partial class SvgEmitter
{
    /// <summary>Writes a <c>filter</c> and its primitives.</summary>
    /// <param name="filter">The filter.</param>
    private void WriteFilter(SvgFilter filter)
    {
        Start("filter");
        Head(filter);
        Keyword("filterUnits", filter.Units, SvgKeywords.Units);
        Keyword("primitiveUnits", filter.PrimitiveUnits, SvgKeywords.Units);
        Length("x", filter.X);
        Length("y", filter.Y);
        Length("width", filter.Width);
        Length("height", filter.Height);
        Tail(filter);
        var hasContent = TitleAndDescription(filter);
        foreach (var primitive in filter.Primitives)
        {
            WriteNode(primitive);
            hasContent = true;
        }

        End(hasContent);
    }

    /// <summary>Writes one filter primitive and, for the composite ones, its children.</summary>
    /// <param name="p">The primitive.</param>
    private void WritePrimitive(SvgFilterPrimitive p)
    {
        Start(ElementName(p));
        Head(p);
        Input("in", p.In);
        Specific(p);
        Length("x", p.X);
        Length("y", p.Y);
        Length("width", p.Width);
        Length("height", p.Height);
        Attribute("result", p.Result);
        Tail(p);
        var hasContent = TitleAndDescription(p);
        foreach (var child in p.GetChildren())
        {
            WriteChild(child);
            hasContent = true;
        }

        End(hasContent);
    }

    /// <summary>Gets the element name of a primitive.</summary>
    /// <param name="p">The primitive.</param>
    /// <returns>The <c>fe*</c> element name.</returns>
    private static string ElementName(SvgFilterPrimitive p) =>
        p switch
        {
            SvgFeFlood => "feFlood",
            SvgFeGaussianBlur => "feGaussianBlur",
            SvgFeOffset => "feOffset",
            SvgFeComposite => "feComposite",
            SvgFeMerge => "feMerge",
            SvgFeBlend => "feBlend",
            SvgFeColorMatrix => "feColorMatrix",
            SvgFeComponentTransfer => "feComponentTransfer",
            SvgFeMorphology => "feMorphology",
            SvgFeConvolveMatrix => "feConvolveMatrix",
            SvgFeDisplacementMap => "feDisplacementMap",
            SvgFeTile => "feTile",
            SvgFeDropShadow => "feDropShadow",
            SvgFeImage => "feImage",
            SvgFeLighting { Kind: SvgLightingKind.Specular } => "feSpecularLighting",
            SvgFeLighting => "feDiffuseLighting",
            _ => "feTurbulence",
        };

    /// <summary>Writes the attributes particular to one primitive type.</summary>
    /// <param name="p">The primitive.</param>
    private void Specific(SvgFilterPrimitive p)
    {
        switch (p)
        {
            case SvgFeGaussianBlur blur:
                Pair("stdDeviation", blur.StdDeviationX, blur.StdDeviationY, 0);
                break;
            case SvgFeOffset offset:
                Number("dx", offset.Dx, 0);
                Number("dy", offset.Dy, 0);
                break;
            case SvgFeComposite composite:
                Input("in2", composite.In2);
                Keyword("operator", composite.Operator == SvgCompositeOperator.Over ? null : composite.Operator, SvgKeywords.CompositeOperator);
                Number("k1", composite.K1, 0);
                Number("k2", composite.K2, 0);
                Number("k3", composite.K3, 0);
                Number("k4", composite.K4, 0);
                break;
            case SvgFeBlend blend:
                Input("in2", blend.In2);
                Keyword("mode", blend.Mode == SvgBlendMode.Normal ? null : blend.Mode, SvgKeywords.BlendMode);
                break;
            case SvgFeColorMatrix matrix:
                Keyword("type", matrix.Type == SvgColorMatrixType.Matrix ? null : matrix.Type, SvgKeywords.ColorMatrixType);
                Attribute("values", matrix.Values.Count == 0 ? null : SvgValueFormatter.Numbers(matrix.Values));
                break;
            case SvgFeMorphology morphology:
                Keyword("operator", morphology.Operator == SvgMorphologyOperator.Erode ? null : morphology.Operator, SvgKeywords.MorphologyOperator);
                Pair("radius", morphology.RadiusX, morphology.RadiusY, 0);
                break;
            case SvgFeConvolveMatrix convolve:
                WriteConvolve(convolve);
                break;
            case SvgFeDisplacementMap displacement:
                Input("in2", displacement.In2);
                Number("scale", displacement.Scale, 0);
                Keyword("xChannelSelector", displacement.XChannel == SvgChannel.A ? null : displacement.XChannel, SvgKeywords.Channel);
                Keyword("yChannelSelector", displacement.YChannel == SvgChannel.A ? null : displacement.YChannel, SvgKeywords.Channel);
                break;
            case SvgFeDropShadow shadow:
                Number("dx", shadow.Dx, 2);
                Number("dy", shadow.Dy, 2);
                Pair("stdDeviation", shadow.StdDeviationX, shadow.StdDeviationY, 2);
                break;
            case SvgFeImage image:
                Href(image.Href?.Raw);
                AspectRatio(image.AspectRatio, SvgAspectRatio.Default);
                break;
            case SvgFeLighting lighting:
                Number("surfaceScale", lighting.SurfaceScale, 1);
                Number(lighting.Kind == SvgLightingKind.Specular ? "specularConstant" : "diffuseConstant", lighting.Constant, 1);
                if (lighting.Kind == SvgLightingKind.Specular)
                {
                    Number("specularExponent", lighting.SpecularExponent, 1);
                }

                break;
            case SvgFeTurbulence turbulence:
                Pair("baseFrequency", turbulence.BaseFrequencyX, turbulence.BaseFrequencyY, 0);
                Attribute("numOctaves", turbulence.NumOctaves == 1 ? null : turbulence.NumOctaves.ToString(System.Globalization.CultureInfo.InvariantCulture));
                Number("seed", turbulence.Seed, 0);
                Attribute("stitchTiles", turbulence.StitchTiles ? "stitch" : null);
                Keyword("type", turbulence.Type == SvgTurbulenceType.Turbulence ? null : turbulence.Type, SvgKeywords.TurbulenceType);
                break;
            default:
                break;
        }
    }

    /// <summary>Writes the attributes of an <c>feConvolveMatrix</c>.</summary>
    /// <param name="c">The primitive.</param>
    private void WriteConvolve(SvgFeConvolveMatrix c)
    {
        var order = c.OrderY is { } y
            ? c.OrderX.ToString(System.Globalization.CultureInfo.InvariantCulture) + " " + y.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : c.OrderX.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Attribute("order", c.OrderX == 3 && c.OrderY is null ? null : order);
        Attribute("kernelMatrix", c.KernelMatrix.Count == 0 ? null : SvgValueFormatter.Numbers(c.KernelMatrix));
        Attribute("divisor", c.Divisor is { } d ? SvgValueFormatter.Number(d) : null);
        Number("bias", c.Bias, 0);
        Attribute("targetX", c.TargetX?.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Attribute("targetY", c.TargetY?.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Keyword("edgeMode", c.EdgeMode == SvgEdgeMode.Duplicate ? null : c.EdgeMode, SvgKeywords.EdgeMode);
        Attribute("preserveAlpha", c.PreserveAlpha ? "true" : null);
    }

    /// <summary>Writes a child node of a composite primitive: a merge node, a transfer function, or a light.</summary>
    /// <param name="child">The child.</param>
    private void WriteChild(SvgNode child)
    {
        switch (child)
        {
            case SvgFeMergeNode merge:
                Start("feMergeNode");
                Input("in", merge.In);
                End(false);
                break;
            case SvgFeFunc func:
                WriteFunc(func);
                break;
            case SvgDistantLight distant:
                Start("feDistantLight");
                Number("azimuth", distant.Azimuth, 0);
                Number("elevation", distant.Elevation, 0);
                End(false);
                break;
            case SvgPointLight point:
                Start("fePointLight");
                Number("x", point.X, 0);
                Number("y", point.Y, 0);
                Number("z", point.Z, 0);
                End(false);
                break;
            case SvgSpotLight spot:
                WriteSpot(spot);
                break;
            default:
                break;
        }
    }

    /// <summary>Writes a transfer function element.</summary>
    /// <param name="f">The function.</param>
    private void WriteFunc(SvgFeFunc f)
    {
        Start("feFunc" + SvgKeywords.Channel.ToText(f.Channel));
        Keyword("type", f.Type == SvgFuncType.Identity ? null : f.Type, SvgKeywords.FuncType);
        Attribute("tableValues", f.TableValues.Count == 0 ? null : SvgValueFormatter.Numbers(f.TableValues));
        Number("slope", f.Slope, 1);
        Number("intercept", f.Intercept, 0);
        Number("amplitude", f.Amplitude, 1);
        Number("exponent", f.Exponent, 1);
        Number("offset", f.Offset, 0);
        End(false);
    }

    /// <summary>Writes an <c>feSpotLight</c>.</summary>
    /// <param name="s">The light.</param>
    private void WriteSpot(SvgSpotLight s)
    {
        Start("feSpotLight");
        Number("x", s.X, 0);
        Number("y", s.Y, 0);
        Number("z", s.Z, 0);
        Number("pointsAtX", s.PointsAtX, 0);
        Number("pointsAtY", s.PointsAtY, 0);
        Number("pointsAtZ", s.PointsAtZ, 0);
        Number("specularExponent", s.SpecularExponent, 1);
        Attribute("limitingConeAngle", s.LimitingConeAngle is { } angle ? SvgValueFormatter.Number(angle) : null);
        End(false);
    }

    /// <summary>Writes a filter input unless it is the implicit previous result.</summary>
    /// <param name="name">The attribute, <c>in</c> or <c>in2</c>.</param>
    /// <param name="input">The input.</param>
    private void Input(string name, SvgFilterInput input) =>
        Attribute(
            name,
            input.Kind switch
            {
                SvgFilterInputKind.SourceGraphic => "SourceGraphic",
                SvgFilterInputKind.SourceAlpha => "SourceAlpha",
                SvgFilterInputKind.Named => input.Name,
                _ => null,
            });

    /// <summary>Writes a number attribute unless it equals the value a reader assumes when absent.</summary>
    /// <param name="name">The attribute name.</param>
    /// <param name="value">The number.</param>
    /// <param name="fallback">The default.</param>
    private void Number(string name, float value, float fallback) =>
        Attribute(name, value.CompareTo(fallback) == 0 ? null : SvgValueFormatter.Number(value));

    /// <summary>Writes a one-or-two number attribute such as <c>stdDeviation</c>.</summary>
    /// <param name="name">The attribute name.</param>
    /// <param name="first">The first number.</param>
    /// <param name="second">The optional second number.</param>
    /// <param name="fallback">The default of the first number when there is no second.</param>
    private void Pair(string name, float first, float? second, float fallback)
    {
        if (second is { } y)
        {
            Attribute(name, SvgValueFormatter.Number(first) + " " + SvgValueFormatter.Number(y));
        }
        else
        {
            Number(name, first, fallback);
        }
    }
}
