using DemaConsulting.CanvasNet.Svg.Model;

namespace DemaConsulting.CanvasNet.Svg.Serialization;

/// <summary>The filter half of <see cref="SvgBinder"/>: binds <c>filter</c> and its primitives.</summary>
/// <remarks>All filter attributes are tolerant: a malformed value is dropped to its default with a diagnostic.</remarks>
internal sealed partial class SvgBinder
{
    /// <summary>The names of the filter primitive elements the model carries.</summary>
    private static readonly HashSet<string> FilterPrimitiveNames = new(StringComparer.Ordinal)
    {
        "feFlood", "feGaussianBlur", "feOffset", "feComposite", "feMerge", "feBlend", "feColorMatrix",
        "feComponentTransfer", "feMorphology", "feConvolveMatrix", "feDisplacementMap", "feTile", "feDropShadow",
        "feImage", "feDiffuseLighting", "feSpecularLighting", "feTurbulence",
    };

    /// <summary>Tells whether a name is a filter primitive element.</summary>
    /// <param name="name">The local name.</param>
    /// <returns><see langword="true"/> for one of the primitives the model carries.</returns>
    private static bool IsFilterPrimitiveName(string name) => FilterPrimitiveNames.Contains(name);

    /// <summary>Binds a <c>filter</c>.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The filter.</returns>
    private SvgNode BindFilter(int index)
    {
        string? fault = null;
        var primitives = new List<SvgFilterPrimitive>();
        for (var child = _raw[index].FirstChild; child >= 0; child = _raw[child].NextSibling)
        {
            if (!IsCandidateChild(child))
            {
                continue;
            }

            if (FilterPrimitiveNames.Contains(_raw[child].Name))
            {
                primitives.Add(BindPrimitive(child));
            }
            else
            {
                Diagnose("svg-unexpected-element", $"Dropped element <{_raw[child].Name}> inside a filter.", child);
            }
        }

        var filter = new SvgFilter
        {
            Units = Keyword(index, "filterUnits", SvgKeywords.Units),
            PrimitiveUnits = Keyword(index, "primitiveUnits", SvgKeywords.Units),
            X = LengthTolerant(index, "x"),
            Y = LengthTolerant(index, "y"),
            Width = LengthTolerant(index, "width"),
            Height = LengthTolerant(index, "height"),
            Primitives = new EquatableArray<SvgFilterPrimitive>([.. primitives]),
        };
        return WithCommon(filter, ReadCommon(index, ref fault, transform: false));
    }

    /// <summary>Binds one filter primitive and adds the attributes every primitive shares.</summary>
    /// <param name="index">The primitive element.</param>
    /// <returns>The primitive.</returns>
    private SvgFilterPrimitive BindPrimitive(int index)
    {
        SvgFilterPrimitive primitive = _raw[index].Name switch
        {
            "feFlood" => new SvgFeFlood(),
            "feGaussianBlur" => BindBlur(index),
            "feOffset" => new SvgFeOffset { Dx = Number(index, "dx", 0), Dy = Number(index, "dy", 0) },
            "feComposite" => BindComposite(index),
            "feMerge" => BindMerge(index),
            "feBlend" => new SvgFeBlend
            {
                In2 = Input(index, "in2"),
                Mode = Keyword(index, "mode", SvgKeywords.BlendMode) ?? SvgBlendMode.Normal,
            },
            "feColorMatrix" => new SvgFeColorMatrix
            {
                Type = Keyword(index, "type", SvgKeywords.ColorMatrixType) ?? SvgColorMatrixType.Matrix,
                Values = new EquatableArray<float>(NumberListTolerant(index, "values")),
            },
            "feComponentTransfer" => BindComponentTransfer(index),
            "feMorphology" => BindMorphology(index),
            "feConvolveMatrix" => BindConvolve(index),
            "feDisplacementMap" => new SvgFeDisplacementMap
            {
                In2 = Input(index, "in2"),
                Scale = Number(index, "scale", 0),
                XChannel = Keyword(index, "xChannelSelector", SvgKeywords.Channel) ?? SvgChannel.A,
                YChannel = Keyword(index, "yChannelSelector", SvgKeywords.Channel) ?? SvgChannel.A,
            },
            "feTile" => new SvgFeTile(),
            "feDropShadow" => BindDropShadow(index),
            "feImage" => BindFeImage(index),
            "feDiffuseLighting" or "feSpecularLighting" => BindLighting(index),
            _ => BindTurbulence(index),
        };

        // Only these primitives take children, which their binders have already walked
        if (_raw[index].Name is not ("feMerge" or "feComponentTransfer" or "feDiffuseLighting" or "feSpecularLighting"))
        {
            DiagnoseStrayChildren(index);
        }

        // Shared primitive attributes, then the shared element data
        string? fault = null;
        var shared = primitive with
        {
            In = Input(index, "in"),
            Result = Attr(index, "result") is { Length: > 0 } result ? result : null,
            X = LengthTolerant(index, "x"),
            Y = LengthTolerant(index, "y"),
            Width = LengthTolerant(index, "width"),
            Height = LengthTolerant(index, "height"),
        };
        return WithCommon(shared, ReadCommon(index, ref fault, transform: false));
    }

    /// <summary>Reads a primitive input attribute.</summary>
    /// <param name="index">The element.</param>
    /// <param name="name">The attribute, <c>in</c> or <c>in2</c>.</param>
    /// <returns>The input; <see cref="SvgFilterInputKind.Previous"/> when the attribute is absent or empty.</returns>
    private SvgFilterInput Input(int index, string name)
    {
        var text = Attr(index, name)?.Trim();
        return text switch
        {
            null or "" => default,
            "SourceGraphic" => new SvgFilterInput(SvgFilterInputKind.SourceGraphic, null),
            "SourceAlpha" => new SvgFilterInput(SvgFilterInputKind.SourceAlpha, null),
            _ => new SvgFilterInput(SvgFilterInputKind.Named, text),
        };
    }

    /// <summary>Reads a number attribute with a default.</summary>
    /// <param name="index">The element.</param>
    /// <param name="name">The attribute.</param>
    /// <param name="fallback">The value when absent or malformed.</param>
    /// <returns>The number.</returns>
    private float Number(int index, string name, float fallback) => NumberTolerant(index, name) ?? fallback;

    /// <summary>Reads an integer attribute.</summary>
    /// <param name="index">The element.</param>
    /// <param name="name">The attribute.</param>
    /// <returns>The integer, or <see langword="null"/> when absent, malformed, or not whole.</returns>
    private int? Integer(int index, string name)
    {
        if (NumberTolerant(index, name) is not { } number)
        {
            return null;
        }

        if (float.IsInteger(number) && Math.Abs(number) <= 1_000_000)
        {
            return (int)number;
        }

        Invalid(index, name, number.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return null;
    }

    /// <summary>Reads a one-or-two number attribute such as <c>stdDeviation</c>.</summary>
    /// <param name="index">The element.</param>
    /// <param name="name">The attribute.</param>
    /// <param name="fallback">The first value when absent or malformed.</param>
    /// <returns>The first number and the optional second.</returns>
    private (float First, float? Second) Pair(int index, string name, float fallback)
    {
        var numbers = NumberListTolerant(index, name);
        if (numbers.Length is 1 or 2)
        {
            return (numbers[0], numbers.Length == 2 ? numbers[1] : null);
        }

        if (numbers.Length > 2)
        {
            Invalid(index, name, "too many numbers");
        }

        return (fallback, null);
    }

    /// <summary>Binds an <c>feGaussianBlur</c>.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The primitive.</returns>
    private SvgFeGaussianBlur BindBlur(int index)
    {
        var (x, y) = Pair(index, "stdDeviation", 0);
        return new SvgFeGaussianBlur { StdDeviationX = x, StdDeviationY = y };
    }

    /// <summary>Binds an <c>feDropShadow</c>.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The primitive.</returns>
    private SvgFeDropShadow BindDropShadow(int index)
    {
        var (x, y) = Pair(index, "stdDeviation", 2);
        return new SvgFeDropShadow { Dx = Number(index, "dx", 2), Dy = Number(index, "dy", 2), StdDeviationX = x, StdDeviationY = y };
    }

    /// <summary>Binds an <c>feComposite</c>.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The primitive.</returns>
    private SvgFeComposite BindComposite(int index) =>
        new()
        {
            In2 = Input(index, "in2"),
            Operator = Keyword(index, "operator", SvgKeywords.CompositeOperator) ?? SvgCompositeOperator.Over,
            K1 = Number(index, "k1", 0),
            K2 = Number(index, "k2", 0),
            K3 = Number(index, "k3", 0),
            K4 = Number(index, "k4", 0),
        };

    /// <summary>Binds an <c>feMerge</c> and its <c>feMergeNode</c> children.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The primitive.</returns>
    private SvgFeMerge BindMerge(int index)
    {
        var nodes = new List<SvgFeMergeNode>();
        for (var child = _raw[index].FirstChild; child >= 0; child = _raw[child].NextSibling)
        {
            if (!IsCandidateChild(child))
            {
                continue;
            }

            if (_raw[child].Name == "feMergeNode")
            {
                nodes.Add(new SvgFeMergeNode(Input(child, "in")));
                DiagnoseStrayChildren(child);
            }
            else
            {
                Diagnose("svg-unexpected-element", $"Dropped element <{_raw[child].Name}> inside <feMerge>.", child);
            }
        }

        return new SvgFeMerge { Nodes = new EquatableArray<SvgFeMergeNode>([.. nodes]) };
    }

    /// <summary>Binds an <c>feComponentTransfer</c> and its transfer functions; the last of a channel wins.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The primitive.</returns>
    private SvgFeComponentTransfer BindComponentTransfer(int index)
    {
        SvgFeFunc?[] funcs = new SvgFeFunc?[4];
        for (var child = _raw[index].FirstChild; child >= 0; child = _raw[child].NextSibling)
        {
            if (!IsCandidateChild(child))
            {
                continue;
            }

            var name = _raw[child].Name;
            if (name.Length != 7 || !name.StartsWith("feFunc", StringComparison.Ordinal) ||
                !SvgKeywords.Channel.TryParse(name[6..], out var channel))
            {
                Diagnose("svg-unexpected-element", $"Dropped element <{name}> inside <feComponentTransfer>.", child);
                continue;
            }

            DiagnoseStrayChildren(child);
            funcs[(int)channel] = new SvgFeFunc(
                channel,
                Keyword(child, "type", SvgKeywords.FuncType) ?? SvgFuncType.Identity,
                new EquatableArray<float>(NumberListTolerant(child, "tableValues")),
                Number(child, "slope", 1),
                Number(child, "intercept", 0),
                Number(child, "amplitude", 1),
                Number(child, "exponent", 1),
                Number(child, "offset", 0));
        }

        return new SvgFeComponentTransfer { FuncR = funcs[0], FuncG = funcs[1], FuncB = funcs[2], FuncA = funcs[3] };
    }

    /// <summary>Binds an <c>feMorphology</c>.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The primitive.</returns>
    private SvgFeMorphology BindMorphology(int index)
    {
        var (x, y) = Pair(index, "radius", 0);
        return new SvgFeMorphology
        {
            Operator = Keyword(index, "operator", SvgKeywords.MorphologyOperator) ?? SvgMorphologyOperator.Erode,
            RadiusX = x,
            RadiusY = y,
        };
    }

    /// <summary>Binds an <c>feConvolveMatrix</c>.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The primitive.</returns>
    private SvgFeConvolveMatrix BindConvolve(int index)
    {
        var order = NumberListTolerant(index, "order");
        var orderX = 3;
        int? orderY = null;
        if (order.Length is 1 or 2 && order.All(n => float.IsInteger(n) && Math.Abs(n) <= 1_000_000))
        {
            orderX = (int)order[0];
            orderY = order.Length == 2 ? (int)order[1] : null;
        }
        else if (order.Length > 0)
        {
            Invalid(index, "order", "not one or two whole numbers");
        }

        return new SvgFeConvolveMatrix
        {
            OrderX = orderX,
            OrderY = orderY,
            KernelMatrix = new EquatableArray<float>(NumberListTolerant(index, "kernelMatrix")),
            Divisor = NumberTolerant(index, "divisor"),
            Bias = Number(index, "bias", 0),
            TargetX = Integer(index, "targetX"),
            TargetY = Integer(index, "targetY"),
            EdgeMode = Keyword(index, "edgeMode", SvgKeywords.EdgeMode) ?? SvgEdgeMode.Duplicate,
            PreserveAlpha = Attr(index, "preserveAlpha")?.Trim() == "true",
        };
    }

    /// <summary>Binds an <c>feImage</c>.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The primitive.</returns>
    private SvgFeImage BindFeImage(int index)
    {
        var href = HrefText(index);
        return new SvgFeImage
        {
            Href = string.IsNullOrEmpty(href) ? null : SvgHref.Parse(href),
            AspectRatio = AspectRatioTolerant(index) ?? SvgAspectRatio.Default,
        };
    }

    /// <summary>Binds an <c>feTurbulence</c>.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The primitive.</returns>
    private SvgFeTurbulence BindTurbulence(int index)
    {
        var (x, y) = Pair(index, "baseFrequency", 0);
        return new SvgFeTurbulence
        {
            BaseFrequencyX = x,
            BaseFrequencyY = y,
            NumOctaves = Integer(index, "numOctaves") ?? 1,
            Seed = Number(index, "seed", 0),
            StitchTiles = Attr(index, "stitchTiles")?.Trim() == "stitch",
            Type = Keyword(index, "type", SvgKeywords.TurbulenceType) ?? SvgTurbulenceType.Turbulence,
        };
    }

    /// <summary>Binds an <c>feDiffuseLighting</c> or <c>feSpecularLighting</c> and its light source child.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The primitive.</returns>
    private SvgFeLighting BindLighting(int index)
    {
        var specular = _raw[index].Name == "feSpecularLighting";
        SvgLightSource? light = null;
        for (var child = _raw[index].FirstChild; child >= 0; child = _raw[child].NextSibling)
        {
            if (!IsCandidateChild(child))
            {
                continue;
            }

            // Only the first light source is kept; a second one or another element is reported
            var bound = light is null ? BindLight(child) : null;
            if (bound is null)
            {
                Diagnose("svg-unexpected-element", $"Dropped element <{_raw[child].Name}> inside <{_raw[index].Name}>.", child);
                continue;
            }

            light = bound;
            DiagnoseStrayChildren(child);
        }

        return new SvgFeLighting
        {
            Kind = specular ? SvgLightingKind.Specular : SvgLightingKind.Diffuse,
            SurfaceScale = Number(index, "surfaceScale", 1),
            Constant = Number(index, specular ? "specularConstant" : "diffuseConstant", 1),
            SpecularExponent = Number(index, "specularExponent", 1),
            Light = light,
        };
    }

    /// <summary>Binds a light source element.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The light, or <see langword="null"/> when the element is not a light source.</returns>
    private SvgLightSource? BindLight(int index) =>
        _raw[index].Name switch
        {
            "feDistantLight" => new SvgDistantLight(Number(index, "azimuth", 0), Number(index, "elevation", 0)),
            "fePointLight" => new SvgPointLight(Number(index, "x", 0), Number(index, "y", 0), Number(index, "z", 0)),
            "feSpotLight" => new SvgSpotLight(
                Number(index, "x", 0),
                Number(index, "y", 0),
                Number(index, "z", 0),
                Number(index, "pointsAtX", 0),
                Number(index, "pointsAtY", 0),
                Number(index, "pointsAtZ", 0),
                Number(index, "specularExponent", 1),
                NumberTolerant(index, "limitingConeAngle")),
            _ => null,
        };
}
