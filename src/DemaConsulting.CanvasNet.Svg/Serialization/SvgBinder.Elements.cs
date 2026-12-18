using System.Numerics;
using DemaConsulting.CanvasNet.Svg.Model;

namespace DemaConsulting.CanvasNet.Svg.Serialization;

/// <summary>The element-binding half of <see cref="SvgBinder"/>: structure, shapes, text, images, and resources.</summary>
internal sealed partial class SvgBinder
{
    /// <summary>
    ///     Known SVG elements the model does not represent and drops without a finding because nothing is lost:
    ///     <c>title</c> and <c>desc</c> (the first of each is kept in <see cref="SvgExtras"/>) and <c>style</c> (its rules
    ///     are resolved into presentation attributes by the cascade).
    /// </summary>
    private static readonly HashSet<string> QuietElements = new(StringComparer.Ordinal)
    {
        "title", "desc", "style",
    };

    /// <summary>
    ///     Known SVG elements the model deliberately does not represent: metadata, scripts, animation, and the
    ///     <c>view</c>, <c>cursor</c>, and <c>discard</c> elements. They are dropped with an
    ///     <c>svg-unsupported-element</c> finding, so a caller that must not lose content (a strict write) can see them.
    /// </summary>
    private static readonly HashSet<string> UnsupportedElements = new(StringComparer.Ordinal)
    {
        "metadata", "script", "animate", "animateTransform", "animateMotion",
        "animateColor", "set", "mpath", "discard", "view", "cursor",
    };

    /// <summary>Tells whether a name is an element that is dropped without a model node, with or without a finding.</summary>
    /// <param name="name">The local name.</param>
    /// <returns><see langword="true"/> for a quiet or an unsupported element.</returns>
    private static bool IsIgnoredElement(string name) => QuietElements.Contains(name) || UnsupportedElements.Contains(name);

    /// <summary>Reports an element that the model does not represent, unless the element is a quiet one.</summary>
    /// <param name="index">The element.</param>
    private void DiagnoseIgnored(int index)
    {
        var name = _raw[index].Name;
        if (UnsupportedElements.Contains(name))
        {
            Diagnose("svg-unsupported-element", $"Dropped element <{name}>, which the model does not represent.", index);
        }
    }

    /// <summary>The elements that never have child elements of their own in the model.</summary>
    private static readonly HashSet<string> LeafElements = new(StringComparer.Ordinal)
    {
        "rect", "circle", "ellipse", "line", "polyline", "polygon", "path", "image", "use",
    };

    /// <summary>The data every <see cref="SvgElement"/> shares, read once per element.</summary>
    /// <param name="Id">The <c>id</c>.</param>
    /// <param name="Class">The class names.</param>
    /// <param name="Extras">The rarely used data, or <see langword="null"/>.</param>
    /// <param name="Style">The interned cascaded style.</param>
    /// <param name="Transform">The <c>transform</c>, or <see langword="null"/>.</param>
    /// <param name="Space">The <c>xml:space</c>, or <see langword="null"/>.</param>
    private readonly record struct Common(
        string? Id,
        EquatableArray<string> Class,
        SvgExtras? Extras,
        SvgStyle Style,
        Matrix3x2? Transform,
        SvgXmlSpace? Space);

    /// <summary>Binds the root <c>svg</c> element and, recursively, the whole document.</summary>
    /// <returns>The root.</returns>
    private SvgRoot BindRoot()
    {
        string? fault = null;
        var viewBox = (SvgViewBox?)null;
        if (Attr(0, "viewBox") is { } viewBoxText)
        {
            if (SvgValueParser.TryParseViewBox(viewBoxText, out var parsed))
            {
                viewBox = parsed;
            }
            else
            {
                Strict(0, "viewBox", viewBoxText, ref fault);
            }
        }

        var rootAspect = AspectRatioTolerant(0);
        var root = new SvgRoot
        {
            Width = LengthTolerant(0, "width"),
            Height = LengthTolerant(0, "height"),
            ViewBox = viewBox,
            AspectRatio = rootAspect ?? SvgAspectRatio.Default,
            AspectRatioSpecified = rootAspect is not null,
            Children = BindChildren(0),
        };

        // The outermost svg takes a transform too (SVG 2, Coordinate Systems)
        return WithCommon(root, ReadCommon(0, ref fault, transform: true));
    }

    /// <summary>Copies the shared data onto a freshly built element.</summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="element">The element without the shared data.</param>
    /// <param name="common">The shared data.</param>
    /// <returns>A copy of <paramref name="element"/> carrying <paramref name="common"/>.</returns>
    private static T WithCommon<T>(T element, Common common)
        where T : SvgElement =>
        (T)(((SvgElement)element) with
        {
            Id = common.Id,
            Class = common.Class,
            Extras = common.Extras,
            Style = common.Style,
            Transform = common.Transform,
            Space = common.Space,
        });

    /// <summary>Reads the data every element shares and completes its fault.</summary>
    /// <param name="index">The element.</param>
    /// <param name="fault">The element's first fault so far; a malformed <c>transform</c> is added.</param>
    /// <param name="transform"><see langword="true"/> when the element takes a <c>transform</c> attribute.</param>
    /// <returns>The shared data.</returns>
    private Common ReadCommon(int index, ref string? fault, bool transform)
    {
        // Every element the model represents is read here, which is how the attributes it did not use are known to be lost
        _raw.MarkBound(index);

        // The transform attribute composes into one matrix; a malformed one is a deferred fault
        Matrix3x2? matrix = null;
        if (transform && Attr(index, "transform") is { } text)
        {
            if (SvgValueParser.TryParseTransform(text, out var parsed))
            {
                matrix = parsed;
            }
            else
            {
                Strict(index, "transform", text, ref fault);
            }
        }

        // Class names, white space separated
        var classes = Attr(index, "class")?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) ?? [];
        var space = Attr(index, "xml:space") is { } spaceText && SvgKeywords.XmlSpace.TryParse(spaceText.Trim(), out var s)
            ? (SvgXmlSpace?)s
            : null;
        var id = Attr(index, "id");

        return new Common(
            string.IsNullOrEmpty(id) ? null : id,
            new EquatableArray<string>(classes),
            ReadExtras(index, fault),
            ComputeStyle(index),
            matrix,
            space);
    }

    /// <summary>Reads the rarely used data of an element.</summary>
    /// <param name="index">The element.</param>
    /// <param name="fault">The element's fault.</param>
    /// <returns>The extras, or <see langword="null"/> when there are none.</returns>
    private SvgExtras? ReadExtras(int index, string? fault)
    {
        // The first title and desc children carry the accessible name and description
        string? title = null;
        string? desc = null;
        for (var child = _raw[index].FirstChild; child >= 0; child = _raw[child].NextSibling)
        {
            var node = _raw[child];
            if (node.IsText || node.Foreign)
            {
                continue;
            }

            if (node.Name == "title")
            {
                title ??= _raw.GetText(child);
            }
            else if (node.Name == "desc")
            {
                desc ??= _raw.GetText(child);
            }
        }

        // Conditional processing and position bindings are kept raw
        var conditions = ReadConditions(index);
        var binding = ReadBinding(index);

        if (title is null && desc is null && conditions is null && binding is null && fault is null)
        {
            return null;
        }

        return new SvgExtras(title, desc, conditions, fault, default, binding);
    }

    /// <summary>Reads the conditional-processing attributes of an element.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The conditions, or <see langword="null"/> when the element has none.</returns>
    private SvgConditions? ReadConditions(int index) =>
        Attr(index, "requiredExtensions") is not null || Attr(index, "requiredFeatures") is not null ||
        Attr(index, "systemLanguage") is not null
            ? new SvgConditions(Attr(index, "requiredExtensions"), Attr(index, "requiredFeatures"), Attr(index, "systemLanguage"))
            : null;
    /// <summary>Creates the tombstone of an element the model does not represent, keeping what <c>switch</c> selection reads and what a report about its text needs.</summary>
    /// <param name="index">The element.</param>
    /// <param name="name">The element's local name.</param>
    /// <returns>The tombstone, carrying the element's conditional-processing attributes, the start of its text, and whether it holds a <c>text</c>.</returns>
    private SvgOpaqueElement Tombstone(int index, string name) =>
        new(name, _raw.CountTextCharacters(index), _raw.SampleText(index), _raw.HasDescendantNamed(index, "text"))
        {
            Extras = ReadConditions(index) is { } conditions ? new SvgExtras(Conditions: conditions) : null
        };

    /// <summary>Reads the position-binding attributes of an element, with where they were written.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The bindings, or <see langword="null"/> when the element has no attribute of the namespace.</returns>
    private SvgPositionBindings? ReadBinding(int index)
    {
        var attributes = _raw.TakeAttributes(index, a => a.Name.StartsWith("cn:", StringComparison.Ordinal));
        if (attributes.Count == 0)
        {
            return null;
        }

        var source = new SvgBindingSource(
            attributes[0].Prefix is { Length: > 0 } prefix ? prefix : "cn",
            _raw[index].Ordinal,
            [.. attributes.Select(a => (a.Name[3..], a.Value))]);
        return new SvgPositionBindings(Attr(index, "cn:x1y1"), Attr(index, "cn:x2y2"), Attr(index, "cn:center"), Attr(index, "cn:xy"), source);
    }    /// <summary>Binds the element children of an element in general content.</summary>
         /// <param name="index">The parent.</param>
         /// <returns>The bound children in document order.</returns>
    private EquatableArray<SvgNode> BindChildren(int index)
    {
        var children = new List<SvgNode>();
        for (var child = _raw[index].FirstChild; child >= 0; child = _raw[child].NextSibling)
        {
            if (!_raw[child].IsText && BindContent(child) is { } node)
            {
                children.Add(node);
            }
        }

        return new EquatableArray<SvgNode>([.. children]);
    }

    /// <summary>Binds one element of general content by name.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The node, or <see langword="null"/> when the element is dropped.</returns>
    private SvgNode? BindContent(int index)
    {
        var node = _raw[index];
        if (node.Foreign)
        {
            Diagnose("svg-foreign-namespace", $"Dropped element <{node.Name}> outside the SVG namespace.", index);
            return null;
        }

        var bound = node.Name switch
        {
            "g" => BindPlain(index, static c => new SvgGroup { Children = c }, true),
            "a" => BindPlain(index, static c => new SvgAnchor { Children = c }, true),
            "switch" => BindPlain(index, static c => new SvgSwitch { Children = c }, true),
            "defs" => BindPlain(index, static c => new SvgDefs { Children = c }, false),
            "symbol" => BindSymbol(index),
            "svg" => BindNestedSvg(index),
            "rect" => BindRect(index),
            "circle" => BindCircle(index),
            "ellipse" => BindEllipse(index),
            "line" => BindLine(index),
            "polyline" => BindPoints(index, false),
            "polygon" => BindPoints(index, true),
            "path" => BindPath(index),
            "text" => BindText(index),
            "image" => BindImage(index),
            "use" => BindUse(index),
            "linearGradient" or "radialGradient" => BindGradient(index),
            "pattern" => BindPattern(index),
            "clipPath" => BindClipPath(index),
            "mask" => BindMask(index),
            "marker" => BindMarker(index),
            "filter" => BindFilter(index),
            "foreignObject" => BindForeignObject(index),
            _ when IsIgnoredElement(node.Name) => IgnoreElement(index),
            _ => BindUnknown(index),
        };

        // An element that takes no children must not silently lose the ones it was given
        if (LeafElements.Contains(node.Name))
        {
            DiagnoseStrayChildren(index);
        }

        return bound;
    }

    /// <summary>Tells whether a child is an element the caller should consider, reporting the ones it drops.</summary>
    /// <param name="child">The child node.</param>
    /// <returns>
    ///     <see langword="false"/> for character data, an ignorable metadata or animation element, and an element
    ///     outside the SVG namespace (which is reported with <c>svg-foreign-namespace</c>); otherwise
    ///     <see langword="true"/>, and the caller binds it or reports it as unexpected.
    /// </returns>
    private bool IsCandidateChild(int child)
    {
        var node = _raw[child];
        if (node.IsText)
        {
            return false;
        }

        if (node.Foreign)
        {
            Diagnose("svg-foreign-namespace", $"Dropped element <{node.Name}> outside the SVG namespace.", child);
            return false;
        }

        return !IsIgnoredElement(node.Name) || IgnoreCandidate(child);
    }

    /// <summary>Drops an ignorable element of general content, reporting it unless it is a quiet one.</summary>
    /// <param name="index">The element.</param>
    /// <returns>Always <see langword="null"/>.</returns>
    private SvgNode? IgnoreElement(int index)
    {
        DiagnoseIgnored(index);
        return null;
    }

    /// <summary>Drops an ignorable child of a container, reporting it unless it is a quiet one.</summary>
    /// <param name="child">The child.</param>
    /// <returns>Always <see langword="false"/>, so the caller does not consider the child.</returns>
    private bool IgnoreCandidate(int child)
    {
        DiagnoseIgnored(child);
        return false;
    }

    /// <summary>
    ///     Handles a <c>foreignObject</c>: the model cannot carry embedded foreign content, so it leaves a tombstone that
    ///     counts its text and reports the element with <c>svg-unsupported-element</c>.
    /// </summary>
    /// <param name="index">The element.</param>
    /// <returns>The tombstone.</returns>
    private SvgNode BindForeignObject(int index)
    {
        Diagnose("svg-unsupported-element", "Dropped element <foreignObject>, which the model does not represent.", index);
        return Tombstone(index, "foreignObject");
    }

    /// <summary>Reports every element child of an element that takes none.</summary>
    /// <param name="index">The element.</param>
    private void DiagnoseStrayChildren(int index)
    {
        for (var child = _raw[index].FirstChild; child >= 0; child = _raw[child].NextSibling)
        {
            if (IsCandidateChild(child))
            {
                Diagnose("svg-unexpected-element", $"Dropped element <{_raw[child].Name}> inside <{_raw[index].Name}>, which takes no child elements.", child);
            }
        }
    }

    /// <summary>Handles an element the model does not know: a tombstone and a finding.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The tombstone, or <see langword="null"/> for a known element in the wrong place.</returns>
    private SvgNode? BindUnknown(int index)
    {
        var name = _raw[index].Name;
        if (IsMisplacedKnown(name))
        {
            Diagnose("svg-unexpected-element", $"Dropped element <{name}> that is not allowed here.", index);
            return null;
        }

        Diagnose("svg-unknown-element", $"Dropped unknown element <{name}>.", index);
        return Tombstone(index, name);
    }

    /// <summary>Tells whether a name is an SVG element the model knows but met outside its parent.</summary>
    /// <param name="name">The local name.</param>
    /// <returns><see langword="true"/> for stops, text parts, and filter parts.</returns>
    private static bool IsMisplacedKnown(string name) =>
        name is "stop" or "tspan" or "textPath" or "feMergeNode" or "feFuncR" or "feFuncG" or "feFuncB" or "feFuncA"
            or "feDistantLight" or "fePointLight" or "feSpotLight" ||
        IsFilterPrimitiveName(name);

    /// <summary>Binds a container that has no attributes of its own beyond the shared ones.</summary>
    /// <param name="index">The element.</param>
    /// <param name="create">Creates the element around the bound children.</param>
    /// <param name="transform"><see langword="true"/> when the element takes a <c>transform</c>.</param>
    /// <returns>The element.</returns>
    private SvgNode BindPlain(int index, Func<EquatableArray<SvgNode>, SvgContainer> create, bool transform)
    {
        string? fault = null;
        var element = create(BindChildren(index));
        return WithCommon(element, ReadCommon(index, ref fault, transform));
    }

    /// <summary>Binds a <c>symbol</c>.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The symbol.</returns>
    private SvgNode BindSymbol(int index)
    {
        string? fault = null;
        var symbol = new SvgSymbol
        {
            ViewBox = ViewBoxTolerant(index),
            AspectRatio = AspectRatioTolerant(index) ?? SvgAspectRatio.Default,
            X = LengthTolerant(index, "x"),
            Y = LengthTolerant(index, "y"),
            Width = LengthTolerant(index, "width"),
            Height = LengthTolerant(index, "height"),
            Children = BindChildren(index),
        };
        return WithCommon(symbol, ReadCommon(index, ref fault, transform: false));
    }

    /// <summary>Binds a nested <c>svg</c>.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The nested viewport.</returns>
    private SvgNode BindNestedSvg(int index)
    {
        string? fault = null;
        var nested = new SvgNestedSvg
        {
            X = LengthTolerant(index, "x") ?? default,
            Y = LengthTolerant(index, "y") ?? default,
            Width = LengthTolerant(index, "width"),
            Height = LengthTolerant(index, "height"),
            ViewBox = ViewBoxTolerant(index),
            AspectRatio = AspectRatioTolerant(index) ?? SvgAspectRatio.Default,
            Children = BindChildren(index),
        };
        return WithCommon(nested, ReadCommon(index, ref fault, transform: true));
    }

    /// <summary>Binds a <c>rect</c>.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The rectangle.</returns>
    private SvgNode BindRect(int index)
    {
        string? fault = null;
        var rect = new SvgRect
        {
            X = LengthStrict(index, "x", ref fault),
            Y = LengthStrict(index, "y", ref fault),
            Width = LengthStrict(index, "width", ref fault),
            Height = LengthStrict(index, "height", ref fault),
            Rx = LengthStrictOrNull(index, "rx", ref fault),
            Ry = LengthStrictOrNull(index, "ry", ref fault),
        };
        return WithCommon(rect, ReadCommon(index, ref fault, transform: true));
    }

    /// <summary>Binds a <c>circle</c>.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The circle.</returns>
    private SvgNode BindCircle(int index)
    {
        string? fault = null;
        var circle = new SvgCircle
        {
            Cx = LengthStrict(index, "cx", ref fault),
            Cy = LengthStrict(index, "cy", ref fault),
            R = LengthStrict(index, "r", ref fault),
        };
        return WithCommon(circle, ReadCommon(index, ref fault, transform: true));
    }

    /// <summary>Binds an <c>ellipse</c>.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The ellipse.</returns>
    private SvgNode BindEllipse(int index)
    {
        string? fault = null;
        var ellipse = new SvgEllipse
        {
            Cx = LengthStrict(index, "cx", ref fault),
            Cy = LengthStrict(index, "cy", ref fault),
            Rx = LengthStrictOrNull(index, "rx", ref fault),
            Ry = LengthStrictOrNull(index, "ry", ref fault),
        };
        return WithCommon(ellipse, ReadCommon(index, ref fault, transform: true));
    }

    /// <summary>Binds a <c>line</c>.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The line.</returns>
    private SvgNode BindLine(int index)
    {
        string? fault = null;
        var line = new SvgLine
        {
            X1 = LengthStrict(index, "x1", ref fault),
            Y1 = LengthStrict(index, "y1", ref fault),
            X2 = LengthStrict(index, "x2", ref fault),
            Y2 = LengthStrict(index, "y2", ref fault),
        };
        return WithCommon(line, ReadCommon(index, ref fault, transform: true));
    }

    /// <summary>Binds a <c>polyline</c> or <c>polygon</c>.</summary>
    /// <param name="index">The element.</param>
    /// <param name="closed"><see langword="true"/> for a polygon.</param>
    /// <returns>The shape.</returns>
    private SvgNode BindPoints(int index, bool closed)
    {
        string? fault = null;
        var points = default(EquatableArray<Vector2>);
        if (Attr(index, "points") is { } text)
        {
            // Count first and charge the document budget before anything is allocated for the points
            if (SvgValueParser.TryCountPoints(text, SvgLimits.MaxGeometryWork - _geometryWork, out var count, out var budgetExceeded))
            {
                ChargeGeometry(count);
                points = new EquatableArray<Vector2>(SvgValueParser.ReadPoints(text, count));
            }
            else if (budgetExceeded)
            {
                ThrowGeometryBudget();
            }
            else
            {
                Strict(index, "points", text, ref fault);
            }
        }

        var common = ReadCommon(index, ref fault, transform: true);
        var sourceLength = new SvgSourceLength(Attr(index, "points")?.Length ?? 0);
        return closed
            ? WithCommon(new SvgPolygon { Points = points, SourceLength = sourceLength }, common)
            : WithCommon(new SvgPolyline { Points = points, SourceLength = sourceLength }, common);
    }

    /// <summary>Binds a <c>path</c>.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The path.</returns>
    private SvgNode BindPath(int index)
    {
        string? fault = null;
        var data = SvgPathData.Empty;
        if (Attr(index, "d") is { } text)
        {
            // Text that draws nothing (blank or malformed) still counts its characters: the former element renderer charges the raw
            // length of the attribute to the bounds pre-pass whatever it holds
            data = new SvgPathData(SvgPathData.Empty.Path, 0, text.Length);
            if (string.IsNullOrWhiteSpace(text))
            {
                return WithCommon(new SvgPath { D = data }, ReadCommon(index, ref fault, transform: true));
            }

            if (SvgValueParser.TryParsePathData(text, SvgLimits.MaxGeometryWork - _geometryWork, out var path, out var work, out var budgetExceeded, out var error))
            {
                ChargeGeometry(work);
                data = new SvgPathData(path, work, text.Length);
            }
            else if (budgetExceeded)
            {
                // The parser stopped before building the over-budget geometry; fail the whole load
                ThrowGeometryBudget();
            }
            else
            {
                fault ??= $"Malformed d attribute on <path>: {error}";
                Diagnose("svg-deferred-error", error, index);
            }
        }

        return WithCommon(new SvgPath { D = data }, ReadCommon(index, ref fault, transform: true));
    }

    /// <summary>Binds an <c>image</c>.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The image.</returns>
    private SvgNode BindImage(int index)
    {
        string? fault = null;
        var href = HrefSource(index);
        var image = new SvgImage
        {
            X = LengthStrict(index, "x", ref fault),
            Y = LengthStrict(index, "y", ref fault),
            Width = LengthStrictOrNull(index, "width", ref fault),
            Height = LengthStrictOrNull(index, "height", ref fault),
            AspectRatio = AspectRatioTolerant(index) ?? SvgAspectRatio.Default,
            DeferAspect = Attr(index, "preserveAspectRatio") is { } aspect && IsDeferred(aspect),

            // The text is kept as written: the former element renderer classifies the trimmed reference but decodes the raw one
            Href = string.IsNullOrWhiteSpace(href) ? null : SvgHref.Parse(href),
            SourceLine = new SvgSourceLine(_raw[index].Line),
        };
        return WithCommon(image, ReadCommon(index, ref fault, transform: true));
    }

    /// <summary>Tells whether a <c>preserveAspectRatio</c> value begins with the <c>defer</c> keyword.</summary>
    /// <param name="text">The attribute value.</param>
    /// <returns><see langword="true"/> when its first token is <c>defer</c>.</returns>
    private static bool IsDeferred(string text) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) is [{ } first, ..] && first == "defer";

    /// <summary>Binds a <c>use</c>.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The use.</returns>
    private SvgNode BindUse(int index)
    {
        string? fault = null;
        var use = new SvgUse
        {
            Href = FragmentHref<SvgNode>(index),
            X = LengthStrict(index, "x", ref fault),
            Y = LengthStrict(index, "y", ref fault),
            Width = LengthStrictOrNull(index, "width", ref fault),
            Height = LengthStrictOrNull(index, "height", ref fault),
        };
        return WithCommon(use, ReadCommon(index, ref fault, transform: true));
    }

    /// <summary>Reads the position lists shared by <c>text</c>, <c>tspan</c>, and <c>textPath</c>.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The position, or the shared empty one when no list is present.</returns>
    private SvgTextPosition ReadTextPosition(int index)
    {
        var rotate = NumberListTolerant(index, "rotate");
        var position = new SvgTextPosition(
            LengthListTolerant(index, "x"),
            LengthListTolerant(index, "y"),
            LengthListTolerant(index, "dx"),
            LengthListTolerant(index, "dy"),
            new EquatableArray<float>(rotate),
            LengthTolerant(index, "textLength"));
        return position.Equals(SvgTextPosition.Empty) ? SvgTextPosition.Empty : position;
    }

    /// <summary>Binds the character data and inline elements of a text container.</summary>
    /// <param name="index">The <c>text</c>, <c>tspan</c>, or <c>textPath</c> element.</param>
    /// <returns>The content in document order.</returns>
    private EquatableArray<SvgNode> BindTextContent(int index)
    {
        var content = new List<SvgNode>();
        for (var child = _raw[index].FirstChild; child >= 0; child = _raw[child].NextSibling)
        {
            var node = _raw[child];
            if (node.IsText)
            {
                content.Add(new SvgTextRun(node.Text!));
            }
            else if (node.Foreign)
            {
                Diagnose("svg-foreign-namespace", $"Dropped element <{node.Name}> outside the SVG namespace.", child);
            }
            else if (node.Name is "tspan" or "a")
            {
                content.Add(BindTspan(child, node.Name == "a"));
            }
            else if (node.Name == "textPath")
            {
                content.Add(BindTextPath(child));
            }
            else if (IsIgnoredElement(node.Name))
            {
                DiagnoseIgnored(child);

                // A title, a description, and metadata are never reported as text that is not drawn; any other dropped
                // element leaves a tombstone, so the report can still name its text
                if (node.Name is not ("title" or "desc" or "metadata"))
                {
                    content.Add(Tombstone(child, node.Name));
                }
            }
            else
            {
                Diagnose("svg-unexpected-element", $"Dropped element <{node.Name}> inside text.", child);
                content.Add(Tombstone(child, node.Name));
            }
        }

        return new EquatableArray<SvgNode>([.. content]);
    }

    /// <summary>Binds a <c>text</c> element.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The text.</returns>
    private SvgNode BindText(int index)
    {
        string? fault = null;
        var text = new SvgText { Position = ReadTextPosition(index), Content = BindTextContent(index) };
        return WithCommon(text, ReadCommon(index, ref fault, transform: true));
    }

    /// <summary>Binds a <c>tspan</c>, or an <c>a</c> inside text, which the former element renderer lays out as a <c>tspan</c>.</summary>
    /// <param name="index">The element.</param>
    /// <param name="anchor"><see langword="true"/> for an <c>a</c>.</param>
    /// <returns>The span.</returns>
    private SvgNode BindTspan(int index, bool anchor = false)
    {
        string? fault = null;
        var span = new SvgTspan { Anchor = anchor, Position = ReadTextPosition(index), Content = BindTextContent(index) };
        return WithCommon(span, ReadCommon(index, ref fault, transform: false));
    }

    /// <summary>Binds a <c>textPath</c>.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The text path.</returns>
    private SvgNode BindTextPath(int index)
    {
        string? fault = null;
        var textPath = new SvgTextPath
        {
            Href = FragmentHref<SvgPath>(index),
            StartOffset = LengthTolerant(index, "startOffset"),
            Position = ReadTextPosition(index),
            Content = BindTextContent(index),
        };
        return WithCommon(textPath, ReadCommon(index, ref fault, transform: false));
    }

    /// <summary>Binds a <c>linearGradient</c> or <c>radialGradient</c>.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The gradient.</returns>
    private SvgNode BindGradient(int index)
    {
        string? fault = null;
        var stops = new List<SvgStop>();
        for (var child = _raw[index].FirstChild; child >= 0; child = _raw[child].NextSibling)
        {
            if (!IsCandidateChild(child))
            {
                continue;
            }

            if (_raw[child].Name == "stop")
            {
                stops.Add(BindStop(child));
            }
            else
            {
                Diagnose("svg-unexpected-element", $"Dropped element <{_raw[child].Name}> inside a gradient.", child);
            }
        }

        var common = ReadCommon(index, ref fault, transform: false);
        var units = Keyword(index, "gradientUnits", SvgKeywords.Units);
        var transform = TransformTolerant(index, "gradientTransform");
        var spread = Keyword(index, "spreadMethod", SvgKeywords.Spread);
        var template = FragmentHref<SvgGradient>(index);
        var allStops = new EquatableArray<SvgStop>([.. stops]);

        if (_raw[index].Name == "linearGradient")
        {
            return WithCommon(
                new SvgLinearGradient
                {
                    Units = units,
                    GradientTransform = transform,
                    Spread = spread,
                    Template = template,
                    Stops = allStops,
                    X1 = LengthTolerant(index, "x1"),
                    Y1 = LengthTolerant(index, "y1"),
                    X2 = LengthTolerant(index, "x2"),
                    Y2 = LengthTolerant(index, "y2"),
                },
                common);
        }

        return WithCommon(
            new SvgRadialGradient
            {
                Units = units,
                GradientTransform = transform,
                Spread = spread,
                Template = template,
                Stops = allStops,
                Cx = LengthTolerant(index, "cx"),
                Cy = LengthTolerant(index, "cy"),
                R = LengthTolerant(index, "r"),
                Fx = LengthTolerant(index, "fx"),
                Fy = LengthTolerant(index, "fy"),
                Fr = LengthTolerant(index, "fr"),
            },
            common);
    }

    /// <summary>Binds a gradient <c>stop</c>.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The stop.</returns>
    private SvgStop BindStop(int index)
    {
        string? fault = null;
        var offset = 0f;
        if (Attr(index, "offset") is { } text)
        {
            if (SvgValueParser.TryParseOpacity(text, out var parsed))
            {
                offset = parsed;
            }
            else
            {
                Invalid(index, "offset", text);
            }
        }

        DiagnoseStrayChildren(index);
        return WithCommon(new SvgStop { Offset = offset }, ReadCommon(index, ref fault, transform: false));
    }

    /// <summary>Binds a <c>pattern</c>.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The pattern.</returns>
    private SvgNode BindPattern(int index)
    {
        string? fault = null;
        var children = BindChildren(index);
        var pattern = new SvgPattern
        {
            X = LengthTolerant(index, "x"),
            Y = LengthTolerant(index, "y"),
            Width = LengthTolerant(index, "width"),
            Height = LengthTolerant(index, "height"),
            Units = Keyword(index, "patternUnits", SvgKeywords.Units),
            ContentUnits = Keyword(index, "patternContentUnits", SvgKeywords.Units),
            PatternTransform = TransformTolerant(index, "patternTransform"),
            ViewBox = ViewBoxTolerant(index),
            AspectRatio = AspectRatioTolerant(index),
            Template = FragmentHref<SvgPattern>(index),
            Children = children,
            Dropped = new SvgDroppedChildren(CountElementChildren(index) > children.Count),
        };
        return WithCommon(pattern, ReadCommon(index, ref fault, transform: false));
    }

    /// <summary>Counts the element children of an element other than a <c>title</c> or a <c>desc</c>, which the model keeps apart.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The number of child elements, whether the model represents them or not.</returns>
    private int CountElementChildren(int index)
    {
        var count = 0;
        for (var child = _raw[index].FirstChild; child >= 0; child = _raw[child].NextSibling)
        {
            if (!_raw[child].IsText && (_raw[child].Foreign || _raw[child].Name is not ("title" or "desc")))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Binds a <c>clipPath</c>.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The clip path.</returns>
    private SvgNode BindClipPath(int index)
    {
        string? fault = null;
        var clip = new SvgClipPath { Units = Keyword(index, "clipPathUnits", SvgKeywords.Units), Children = BindChildren(index) };
        return WithCommon(clip, ReadCommon(index, ref fault, transform: true));
    }

    /// <summary>Binds a <c>mask</c>.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The mask.</returns>
    private SvgNode BindMask(int index)
    {
        string? fault = null;
        var mask = new SvgMask
        {
            Units = Keyword(index, "maskUnits", SvgKeywords.Units),
            ContentUnits = Keyword(index, "maskContentUnits", SvgKeywords.Units),
            X = LengthTolerant(index, "x"),
            Y = LengthTolerant(index, "y"),
            Width = LengthTolerant(index, "width"),
            Height = LengthTolerant(index, "height"),
            Children = BindChildren(index),
        };
        return WithCommon(mask, ReadCommon(index, ref fault, transform: false));
    }

    /// <summary>Binds a <c>marker</c>.</summary>
    /// <param name="index">The element.</param>
    /// <returns>The marker.</returns>
    private SvgNode BindMarker(int index)
    {
        string? fault = null;
        SvgOrient? orient = null;
        if (Attr(index, "orient") is { } orientText)
        {
            if (SvgValueParser.TryParseOrient(orientText, out var parsed))
            {
                orient = parsed;
            }
            else
            {
                Invalid(index, "orient", orientText);
            }
        }

        var marker = new SvgMarker
        {
            RefX = LengthTolerant(index, "refX") ?? default,
            RefY = LengthTolerant(index, "refY") ?? default,
            MarkerWidth = LengthTolerant(index, "markerWidth"),
            MarkerHeight = LengthTolerant(index, "markerHeight"),
            MarkerUnits = Keyword(index, "markerUnits", SvgKeywords.MarkerUnits),
            Orient = orient,
            ViewBox = ViewBoxTolerant(index),
            AspectRatio = AspectRatioTolerant(index),
            Children = BindChildren(index),
        };
        return WithCommon(marker, ReadCommon(index, ref fault, transform: false));
    }
}
