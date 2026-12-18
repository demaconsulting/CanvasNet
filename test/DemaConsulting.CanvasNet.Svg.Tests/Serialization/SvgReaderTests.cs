using System.Numerics;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Geometry;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.Serialization;

namespace DemaConsulting.CanvasNet.Svg.Tests.Serialization;

/// <summary>
///     Unit tests for the SvgReader unit: loading documents into typed nodes, values, error classes, and the
///     dropped-content diagnostics. The load budgets and the malformed-input contract are in
///     <c>SvgReaderTests.Limits.cs</c>.
/// </summary>
public partial class SvgReaderTests
{
    /// <summary>Proves that the basic shapes load as typed nodes with typed lengths, paints, and root attributes.</summary>
    [Fact]
    public void SvgReader_Read_Shapes_ProducesTypedNodes()
    {
        // Arrange / Act
        var document = SvgReader.Read(SvgModelCorpus.Documents["shapes"]);
        var root = document.Root;

        // Assert: root viewport
        Assert.Equal(new SvgLength(200, SvgUnit.Mm), root.Width);
        Assert.Equal(new SvgViewBox(0, 0, 200, 100), root.ViewBox);
        Assert.Equal(new SvgAspectRatio(SvgAlign.XMinYMax, true), root.AspectRatio);

        // Assert: node types in document order
        Assert.Equal(
            [typeof(SvgRect), typeof(SvgRect), typeof(SvgCircle), typeof(SvgEllipse), typeof(SvgLine), typeof(SvgPolyline), typeof(SvgPolygon), typeof(SvgPath), typeof(SvgPath)],
            root.Children.Select(c => c.GetType()).ToArray());

        // Assert: typed values
        var rect = (SvgRect)root.Children[0];
        Assert.Equal("r", rect.Id);
        Assert.Equal(new SvgLength(1.5f), rect.X);
        Assert.Equal(new SvgLength(3), rect.Rx);
        Assert.Equal(SvgValue<SvgPaint>.Of(new SvgPaintColor(new Rgba32(255, 0, 0, 255))), rect.Style.Fill);
        Assert.Equal(SvgValue<SvgLength>.Of(new SvgLength(2)), rect.Style.StrokeWidth);
        var circle = (SvgCircle)root.Children[2];
        Assert.Equal(SvgValue<float>.Of(0.5f), circle.Style.Opacity);
        Assert.Equal(3, ((SvgPolygon)root.Children[6]).Points.Count - 1);
    }

    /// <summary>Proves that path data is parsed into absolute geometry with arcs kept.</summary>
    [Fact]
    public void SvgReader_Read_PathData_NormalizesRelativeAndShorthandCommands()
    {
        // Arrange / Act
        var document = SvgModelTestSupport.LoadBody("<path d=\"M10 10 h 20 v 20 H 10 z m 5 5 l 3 3\"/><path d=\"M0 0 a3 3 0 1010 10\"/><path d=\"M0 0 S 1 1 2 2 T 3 3\"/>");
        var paths = SvgModelTestSupport.All<SvgPath>(document.Root).ToList();

        // Assert: relative and horizontal/vertical commands become absolute lines; z closes the subpath
        var first = paths[0].D.Path.Subpaths;
        Assert.Equal(2, first.Count);
        Assert.Equal(new Vector2(10, 10), first[0].Start);
        Assert.True(first[0].IsClosed);
        Assert.Equal(
            [PathCommandType.LineTo, PathCommandType.LineTo, PathCommandType.LineTo, PathCommandType.Close],
            first[0].Commands.Select(c => c.Type).ToArray());
        Assert.Equal(new Vector2(30, 10), first[0].Commands[0].EndPoint);
        Assert.Equal(new Vector2(10, 30), first[0].Commands[2].EndPoint);

        // Assert: a relative move after z starts from the subpath start
        Assert.Equal(new Vector2(15, 15), first[1].Start);
        Assert.Equal(new Vector2(18, 18), first[1].Commands[0].EndPoint);

        // Assert: arc flags written without separators are read, the arc is kept as an arc
        var arc = paths[1].D.Path.Subpaths[0].Commands[0];
        Assert.Equal(PathCommandType.ArcTo, arc.Type);
        Assert.True(arc.LargeArc);
        Assert.False(arc.Sweep);
        Assert.Equal(new Vector2(10, 10), arc.EndPoint);

        // Assert: smooth curves become cubic and quadratic commands
        Assert.Equal(
            [PathCommandType.CubicBezierTo, PathCommandType.QuadraticBezierTo],
            paths[2].D.Path.Subpaths[0].Commands.Select(c => c.Type).ToArray());
    }

    /// <summary>Proves that a command after a close without a move starts a new subpath at the closed start.</summary>
    [Fact]
    public void SvgReader_Read_PathData_DrawingAfterCloseStartsNewSubpathAtStart()
    {
        // Arrange / Act
        var document = SvgModelTestSupport.LoadBody("<path d=\"M5 5 L10 5 Z L20 20\"/>");
        var subpaths = SvgModelTestSupport.First<SvgPath>(document.Root)!.D.Path.Subpaths;

        // Assert
        Assert.Equal(2, subpaths.Count);
        Assert.Equal(new Vector2(5, 5), subpaths[1].Start);
        Assert.Equal(new Vector2(20, 20), subpaths[1].Commands[0].EndPoint);
    }

    /// <summary>Proves that a transform list composes with the first function outermost.</summary>
    [Fact]
    public void SvgReader_Read_Transform_ComposesFunctionsOutermostFirst()
    {
        // Arrange / Act
        var document = SvgModelTestSupport.LoadBody("<g transform=\"translate(10 20) rotate(90) scale(2)\"/>");
        var matrix = SvgModelTestSupport.First<SvgGroup>(document.Root)!.Transform!.Value;

        // Assert: scale first, then rotate, then translate: (1,0) -> (2,0) -> (0,2) -> (10,22)
        var point = Vector2.Transform(new Vector2(1, 0), matrix);
        Assert.Equal(10, point.X, 3);
        Assert.Equal(22, point.Y, 3);
    }

    /// <summary>Proves that every transform function is understood and a lone rotate about a center works.</summary>
    [Fact]
    public void SvgReader_Read_Transform_AllFunctionsParse()
    {
        // Arrange
        var cases = new Dictionary<string, Vector2>
        {
            ["matrix(1 0 0 1 5 6)"] = new(6, 7),
            ["translate(5)"] = new(6, 1),
            ["scale(2)"] = new(2, 2),
            ["scale(2 3)"] = new(2, 3),
            ["rotate(90 1 1)"] = new(1, 1),
            ["skewX(45)"] = new(2, 1),
            ["skewY(45)"] = new(1, 2),
        };

        foreach (var (text, expected) in cases)
        {
            // Act
            var document = SvgModelTestSupport.LoadBody($"<g transform=\"{text}\"/>");
            var point = Vector2.Transform(new Vector2(1, 1), SvgModelTestSupport.First<SvgGroup>(document.Root)!.Transform!.Value);

            // Assert
            Assert.True(Math.Abs(point.X - expected.X) < 1e-4 && Math.Abs(point.Y - expected.Y) < 1e-4, $"transform '{text}' gave {point}");
        }
    }

    /// <summary>Proves that lengths keep their unit and symbolic expressions are kept verbatim.</summary>
    [Fact]
    public void SvgReader_Read_Lengths_KeepUnitsAndExpressions()
    {
        // Arrange / Act
        var document = SvgModelTestSupport.LoadBody(
            "<rect x=\"1em\" y=\"50%\" width=\"calc(10px + 5%)\" height=\"2.5e1\" rx=\"3Q\" ry=\"1vmin\"/>");
        var rect = SvgModelTestSupport.First<SvgRect>(document.Root)!;

        // Assert
        Assert.Equal(new SvgLength(1, SvgUnit.Em), rect.X);
        Assert.Equal(new SvgLength(50, SvgUnit.Percent), rect.Y);
        Assert.Equal("calc(10px + 5%)", rect.Width.Expression);
        Assert.Equal(new SvgLength(25), rect.Height);
        Assert.Equal(new SvgLength(3, SvgUnit.Q), rect.Rx);
        Assert.Equal(new SvgLength(1, SvgUnit.Vmin), rect.Ry);
        Assert.Null(rect.Extras);
    }

    /// <summary>Proves that structure elements load with their ids, classes, space, titles, and conditions.</summary>
    [Fact]
    public void SvgReader_Read_Structure_LoadsGroupsUsesAndMetadata()
    {
        // Arrange / Act
        var document = SvgReader.Read(SvgModelCorpus.Documents["structure"]);
        var outer = (SvgGroup)document.Find("outer")!;
        var uses = SvgModelTestSupport.All<SvgUse>(document.Root).ToList();
        var conditional = SvgModelTestSupport.All<SvgGroup>(document.Root).First(g => g.Extras?.Conditions is not null);

        // Assert
        Assert.Equal("Document title", document.Root.Extras!.Title);
        Assert.Equal("Document description", document.Root.Extras.Desc);
        Assert.Equal(["a", "b"], outer.Class.ToArray());
        Assert.Equal(SvgXmlSpace.Preserve, outer.Space);
        Assert.NotNull(outer.Transform);
        Assert.Equal("proto", uses[0].Href!.Value.Id);
        Assert.Equal("s", uses[1].Href!.Value.Id);
        Assert.Equal(new SvgLength(20), uses[1].Width);
        Assert.Equal("f", conditional.Extras!.Conditions!.RequiredFeatures);
        Assert.Equal("en", conditional.Extras.Conditions.SystemLanguage);
        Assert.IsType<SvgSymbol>(document.Find("s"));
        Assert.NotNull(SvgModelTestSupport.First<SvgNestedSvg>(document.Root));
        Assert.NotNull(SvgModelTestSupport.First<SvgAnchor>(document.Root));
        Assert.NotNull(SvgModelTestSupport.First<SvgSwitch>(document.Root));
        Assert.Equal(new SvgViewBox(0, 0, 10, 10), ((SvgSymbol)document.Find("s")!).ViewBox);
    }

    /// <summary>Proves that an href is read from either spelling, preferring the SVG 2 one.</summary>
    [Fact]
    public void SvgReader_Read_Href_PrefersPlainOverXlink()
    {
        // Arrange / Act
        var document = SvgReader.Read(
            "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\"><use href=\"#a\" xlink:href=\"#b\"/><use xlink:href=\"#c\"/></svg>");
        var uses = SvgModelTestSupport.All<SvgUse>(document.Root).ToList();

        // Assert
        Assert.Equal("a", uses[0].Href!.Value.Id);
        Assert.Equal("c", uses[1].Href!.Value.Id);
    }

    /// <summary>Proves that text keeps raw runs, tspans, and textPath, with position lists and untouched white space.</summary>
    [Fact]
    public void SvgReader_Read_Text_KeepsRunsSpansAndWhiteSpace()
    {
        // Arrange / Act
        var document = SvgReader.Read(SvgModelCorpus.Documents["text"]);
        var text = SvgModelTestSupport.First<SvgText>(document.Root)!;
        var preserved = SvgModelTestSupport.All<SvgText>(document.Root).ElementAt(1);
        var merged = SvgModelTestSupport.All<SvgText>(document.Root).ElementAt(2);

        // Assert: lists and style
        Assert.Equal(2, text.Position.X.Count);
        Assert.Equal(new SvgLength(30), text.Position.Y[0]);
        Assert.Equal(new float[] { 5, 10 }, text.Position.Rotate.ToArray());
        Assert.Equal(new SvgLength(50), text.Position.TextLength);
        Assert.Equal(["Open Sans", "serif"], text.Style.FontFamily.Value.ToArray());
        Assert.Equal(new SvgFontWeight(SvgFontWeightKind.Number, 700), text.Style.FontWeight.Value);
        Assert.Equal(SvgValueKind.Initial, text.Style.LetterSpacing.Kind);
        Assert.Equal("sub", text.Style.BaselineShift.Value.Expression);

        // Assert: content nodes in order, white space untouched
        Assert.Equal("Hello ", ((SvgTextRun)text.Content[0]).Raw);
        var span = (SvgTspan)text.Content[1];
        Assert.Equal("  big  ", ((SvgTextRun)span.Content[0]).Raw);
        Assert.Equal(" world", ((SvgTextRun)text.Content[2]).Raw);
        Assert.IsType<SvgTextPath>(text.Content[3]);
        Assert.Equal("  spaced   out  ", ((SvgTextRun)preserved.Content[0]).Raw);
        Assert.Equal(SvgXmlSpace.Preserve, preserved.Space);

        // Assert: adjacent character data and CDATA merge into one run
        Assert.Single(merged.Content);
        Assert.Equal("one two & <three>", ((SvgTextRun)merged.Content[0]).Raw);
    }

    /// <summary>Proves that textPath is modeled with its path reference, offset, and content.</summary>
    [Fact]
    public void SvgReader_Read_TextPath_IsModeledWithHrefAndOffset()
    {
        // Arrange / Act
        var document = SvgReader.Read(SvgModelCorpus.Documents["text"]);
        var textPath = SvgModelTestSupport.First<SvgTextPath>(document.Root)!;

        // Assert
        Assert.Equal("curve", textPath.Href!.Value.Id);
        Assert.Equal(new SvgLength(10, SvgUnit.Percent), textPath.StartOffset);
        Assert.Equal("along", ((SvgTextRun)textPath.Content[0]).Raw);
        Assert.IsType<SvgPath>(document.Resolve(textPath.Href.Value));
        Assert.Empty(document.Diagnostics.Items);
    }

    /// <summary>Proves that images keep a classified href and that position bindings are kept raw.</summary>
    [Fact]
    public void SvgReader_Read_ImageAndBindings_KeepHrefClassAndRawBindings()
    {
        // Arrange / Act
        var document = SvgReader.Read(SvgModelCorpus.Documents["image-and-bindings"]);
        var images = SvgModelTestSupport.All<SvgImage>(document.Root).ToList();
        var line = SvgModelTestSupport.First<SvgLine>(document.Root)!;
        var circle = SvgModelTestSupport.First<SvgCircle>(document.Root)!;
        var text = SvgModelTestSupport.First<SvgText>(document.Root)!;

        // Assert
        Assert.Equal(SvgHrefKind.Data, images[0].Href!.Value.Kind);
        Assert.Equal(SvgHrefKind.External, images[1].Href!.Value.Kind);
        Assert.Equal(new SvgAspectRatio(SvgAlign.XMaxYMax, true), images[0].AspectRatio);
        Assert.Equal("#img node:a", line.Extras!.Binding!.X1Y1);
        Assert.Equal("#img node:b", line.Extras.Binding.X2Y2);
        Assert.Equal("#img node:c", circle.Extras!.Binding!.Center);
        Assert.Equal("#img node:d", text.Extras!.Binding!.Xy);
    }

    /// <summary>Proves that gradients, patterns, clip paths, masks, and markers load with units and templates.</summary>
    [Fact]
    public void SvgReader_Read_PaintServersAndResources_LoadWithUnitsAndTemplates()
    {
        // Arrange / Act
        var document = SvgReader.Read(SvgModelCorpus.Documents["paint"]);
        var linear = (SvgLinearGradient)document.Find("base")!;
        var radial = (SvgRadialGradient)document.Find("derived")!;
        var pattern = (SvgPattern)document.Find("p")!;
        var marker = (SvgMarker)document.Find("mk")!;

        // Assert
        Assert.Equal(SvgUnits.ObjectBoundingBox, linear.Units);
        Assert.Equal(SvgSpread.Reflect, linear.Spread);
        Assert.NotNull(linear.GradientTransform);
        Assert.Equal([0f, 0.5f, 1f], linear.Stops.Select(s => s.Offset).ToArray());
        Assert.Equal(SvgValue<Rgba32>.Of(new Rgba32(0, 255, 0, 128)), linear.Stops[1].Style.StopColor);
        Assert.Equal(SvgValue<Rgba32>.Of(new Rgba32(0, 0, 255, 255)), linear.Stops[2].Style.StopColor);
        Assert.Equal("base", radial.Template!.Value.Id);
        Assert.Equal(new SvgLength(0.1f), radial.Fr);
        Assert.Equal(SvgUnits.UserSpaceOnUse, pattern.Units);
        Assert.Equal(SvgUnits.ObjectBoundingBox, pattern.ContentUnits);
        Assert.Equal("p2", pattern.Template!.Value.Id);
        Assert.Equal(SvgUnits.ObjectBoundingBox, ((SvgClipPath)document.Find("c")!).Units);
        Assert.Equal(SvgUnits.UserSpaceOnUse, ((SvgMask)document.Find("m")!).Units);
        Assert.Equal(new SvgOrient(SvgOrientKind.AutoStartReverse, 0), marker.Orient);
        Assert.Equal(new SvgOrient(SvgOrientKind.Angle, 45), ((SvgMarker)document.Find("mk2")!).Orient);
        Assert.Equal(SvgMarkerUnits.UserSpaceOnUse, marker.MarkerUnits);
        Assert.Equal(SvgValue<SvgOverflow>.Of(SvgOverflow.Visible), marker.Style.Overflow);
    }

    /// <summary>
    ///     Proves that a marker <c>orient</c> angle may carry a unit, that the unit is converted to degrees and remembered
    ///     (the element renderer reads such a value as 0), and that the keywords match without regard to case.
    /// </summary>
    [Fact]
    public void SvgReader_Read_MarkerOrient_ConvertsUnitsAndKeepsTheUnitFlag()
    {
        // Arrange / Act
        var document = SvgReader.Read(
            "<svg xmlns='http://www.w3.org/2000/svg'><marker id='a' orient='90deg'/><marker id='b' orient='0.25turn'/>" +
            "<marker id='c' orient='200grad'/><marker id='d' orient='3.14159265rad'/><marker id='e' orient='30'/>" +
            "<marker id='f' orient=' AUTO '/><marker id='g' orient='Auto-Start-Reverse'/><marker id='h' orient='90 deg'/></svg>");
        SvgOrient Orient(string id) => ((SvgMarker)document.Find(id)!).Orient!.Value;

        // Assert
        Assert.Equal(new SvgOrient(SvgOrientKind.Angle, 90, true), Orient("a"));
        Assert.Equal(new SvgOrient(SvgOrientKind.Angle, 90, true), Orient("b"));
        Assert.Equal(SvgOrientKind.Angle, Orient("c").Kind);
        Assert.Equal(180f, Orient("c").Degrees, 0.001f);
        Assert.Equal(180f, Orient("d").Degrees, 0.001f);
        Assert.True(Orient("d").HasUnit);
        Assert.Equal(new SvgOrient(SvgOrientKind.Angle, 30), Orient("e"));
        Assert.False(Orient("e").HasUnit);
        Assert.Equal(SvgOrientKind.Auto, Orient("f").Kind);
        Assert.Equal(SvgOrientKind.AutoStartReverse, Orient("g").Kind);
    }

    /// <summary>Proves that an image keeps its <c>href</c> as written beside the trimmed text its kind comes from.</summary>
    [Fact]
    public void SvgReader_Read_ImageHref_KeepsTheTextAsWritten()
    {
        // Arrange / Act
        var document = SvgReader.Read(
            "<svg xmlns='http://www.w3.org/2000/svg'><image id='a' href=' data:image/png;base64,AA '/><image id='b' href='   '/></svg>");
        var padded = ((SvgImage)document.Find("a")!).Href!.Value;

        // Assert
        Assert.Equal(SvgHrefKind.Data, padded.Kind);
        Assert.Equal("data:image/png;base64,AA", padded.Raw);
        Assert.Equal(" data:image/png;base64,AA ", padded.Source);
        Assert.Null(((SvgImage)document.Find("b")!).Href);
    }

    /// <summary>
    ///     Proves that the attributes the model does not use are listed, grouped by namespace and by element, with the first
    ///     line, and that the declarations, the version information of the root, the attributes of a dropped element, and what
    ///     the model reads are not.
    /// </summary>
    [Fact]
    public void SvgReader_Read_AttributesTheModelDoesNotUse_AreListedByNamespaceAndElement()
    {
        // Arrange / Act
        var document = SvgReader.Read(
            "<svg xmlns='http://www.w3.org/2000/svg' xmlns:i='urn:i' version='1.1' width='10' height='10' i:a='1'>\n"
            + "<metadata i:m='1' q='2'/><rect width='1' height='1' i:b='2' i:a='3' z='4' fill='red'/><circle r='1' z='5' y='6'/>"
            + "<g role='img' data-a='1' data-b='2' data-c='3' data-d='4' data-e='5' data-f='6' data-g='7'/></svg>");

        // Assert
        Assert.Equal(
            [
                new SvgDroppedAttributes("urn:i", null, 3, "a, b", 1),
                new SvgDroppedAttributes(null, "rect", 1, "z", 2),
                new SvgDroppedAttributes(null, "circle", 2, "z, y", 2),
                new SvgDroppedAttributes(null, "g", 8, "role, data-a, data-b, data-c, data-d, ...", 2),
            ],
            document.DroppedAttributes);
        Assert.Empty(SvgReader.Read("<svg xmlns='http://www.w3.org/2000/svg' xmlns:i='urn:i' version='1.1' baseProfile='full'><rect id='a' class='b' style='fill:red' width='1' height='1'/></svg>").DroppedAttributes);
    }
    /// <summary>
    ///     Proves that an image keeps the <c>defer</c> keyword of its <c>preserveAspectRatio</c> and the line it was read
    ///     from, that the writer gives the keyword back, and that the line is not part of what a document is.
    /// </summary>
    [Fact]
    public void SvgReader_Read_ImageDeferAndLine_AreKeptAndWritten()
    {
        // Arrange / Act
        var document = SvgReader.Read(
            "<svg xmlns='http://www.w3.org/2000/svg'>\n<image id='a' href='x.png' preserveAspectRatio='defer xMinYMid slice'/>\n\n"
            + "<image id='b' href='y.png' preserveAspectRatio='xMinYMid slice'/><image id='c' href='z.png' preserveAspectRatio='defer'/></svg>");
        var a = (SvgImage)document.Find("a")!;
        var b = (SvgImage)document.Find("b")!;
        var c = (SvgImage)document.Find("c")!;
        var text = SvgWriter.WriteToString(document);
        var reread = SvgReader.Read(text);

        // Assert: the keyword and the line are read, the writer gives the keyword back (also on its own), and the reread
        // model is equal although its elements are all on one line
        Assert.Equal((true, new SvgAspectRatio(SvgAlign.XMinYMid, true), 2), (a.DeferAspect, a.AspectRatio, a.SourceLine.Line));
        Assert.Equal((false, new SvgAspectRatio(SvgAlign.XMinYMid, true), 4), (b.DeferAspect, b.AspectRatio, b.SourceLine.Line));
        Assert.True(c.DeferAspect);
        Assert.Contains("preserveAspectRatio=\"defer xMinYMid slice\"", text, StringComparison.Ordinal);
        Assert.Contains("preserveAspectRatio=\"defer xMidYMid\"", text, StringComparison.Ordinal);
        Assert.Equal(document, reread);
        Assert.Equal(1, ((SvgImage)reread.Find("a")!).SourceLine.Line);
    }

    /// <summary>Proves that a pattern records, for itself, that the reader dropped one of its child elements.</summary>
    [Fact]
    public void SvgReader_Read_Pattern_RecordsADroppedChildPerPattern()
    {
        // Arrange / Act
        var document = SvgReader.Read(
            "<svg xmlns='http://www.w3.org/2000/svg'><metadata/><pattern id='a'><style>x{}</style></pattern><pattern id='b'><title>t</title></pattern>" +
            "<pattern id='c'><rect width='1' height='1'/></pattern></svg>");

        // Assert
        Assert.True(((SvgPattern)document.Find("a")!).Dropped.Any);
        Assert.False(((SvgPattern)document.Find("b")!).Dropped.Any);
        Assert.False(((SvgPattern)document.Find("c")!).Dropped.Any);
    }

    /// <summary>Proves that reference-valued properties load as typed references and that none is the initial value.</summary>
    [Fact]
    public void SvgReader_Read_ReferenceProperties_LoadAsTypedReferences()
    {
        // Arrange / Act
        var document = SvgReader.Read(SvgModelCorpus.Documents["paint"]);
        var rects = document.Root.Children.OfType<SvgRect>().ToList();
        var referencing = rects[0].Style;
        var keywords = rects[1].Style;

        // Assert
        Assert.Equal(SvgValue<SvgRef<SvgClipPath>>.Of(new SvgRef<SvgClipPath>("c")), referencing.ClipPath);
        Assert.Equal(SvgValue<SvgRef<SvgFilter>>.Of(new SvgRef<SvgFilter>("f")), referencing.Filter);
        Assert.Equal(SvgValue<SvgRef<SvgMarker>>.Of(new SvgRef<SvgMarker>("mk2")), referencing.MarkerEnd);
        var fill = Assert.IsType<SvgPaintReference>(referencing.Fill.Value);
        Assert.Equal("derived", fill.Server.Id);
        var stroke = Assert.IsType<SvgPaintReference>(referencing.Stroke.Value);
        Assert.IsType<SvgPaintNone>(stroke.Fallback);
        Assert.Equal(SvgValueKind.Initial, keywords.ClipPath.Kind);
        Assert.Equal(SvgValueKind.Initial, keywords.Filter.Kind);
        Assert.Equal(SvgValueKind.Inherit, keywords.Fill.Kind);
        Assert.Equal(SvgValueKind.Initial, keywords.Stroke.Kind);
        Assert.Equal(SvgValueKind.Initial, keywords.Opacity.Kind);
    }

    /// <summary>Proves that every filter primitive loads as its own typed record with typed parameters.</summary>
    [Fact]
    public void SvgReader_Read_Filters_LoadEveryPrimitiveAsTypedRecord()
    {
        // Arrange / Act
        var document = SvgReader.Read(SvgModelCorpus.Documents["filters"]);
        var filter = (SvgFilter)document.Find("f")!;
        var primitives = filter.Primitives;

        // Assert: types and a spread of parameters
        Assert.Equal(20, primitives.Count);
        var flood = (SvgFeFlood)primitives[0];
        Assert.Equal("flood", flood.Result);
        Assert.Equal(new SvgLength(50), flood.Width);
        Assert.Equal(SvgValue<Rgba32>.Of(new Rgba32(255, 0, 0, 255)), flood.Style.FloodColor);
        var blur = (SvgFeGaussianBlur)primitives[1];
        Assert.Equal(SvgFilterInputKind.SourceAlpha, blur.In.Kind);
        Assert.Equal(2, blur.StdDeviationX);
        Assert.Equal(3, blur.StdDeviationY);
        var composite = (SvgFeComposite)primitives[3];
        Assert.Equal(SvgCompositeOperator.Arithmetic, composite.Operator);
        Assert.Equal(new SvgFilterInput(SvgFilterInputKind.Named, "flood"), composite.In2);
        Assert.Equal(4, composite.K4);
        Assert.Equal(2, ((SvgFeMerge)primitives[5]).Nodes.Count);
        Assert.Equal(SvgBlendMode.ColorDodge, ((SvgFeBlend)primitives[6]).Mode);
        Assert.Equal(SvgColorMatrixType.HueRotate, ((SvgFeColorMatrix)primitives[7]).Type);
        Assert.Equal(20, ((SvgFeColorMatrix)primitives[8]).Values.Count);
        var transfer = (SvgFeComponentTransfer)primitives[9];
        Assert.Equal(SvgFuncType.Table, transfer.FuncR!.Type);
        Assert.Equal(2, transfer.FuncG!.Slope);
        Assert.Equal(3, transfer.FuncB!.Exponent);
        Assert.Equal(3, transfer.FuncA!.TableValues.Count);
        var convolve = (SvgFeConvolveMatrix)primitives[11];
        Assert.Equal(SvgEdgeMode.Wrap, convolve.EdgeMode);
        Assert.True(convolve.PreserveAlpha);
        Assert.Equal(2, convolve.Divisor);
        Assert.Equal(SvgChannel.R, ((SvgFeDisplacementMap)primitives[12]).XChannel);
        Assert.Equal(SvgHrefKind.Data, ((SvgFeImage)primitives[15]).Href!.Value.Kind);
        var diffuse = (SvgFeLighting)primitives[16];
        Assert.Equal(SvgLightingKind.Diffuse, diffuse.Kind);
        Assert.Equal(new SvgDistantLight(45, 60), diffuse.Light);
        Assert.Equal(SvgLightingKind.Specular, ((SvgFeLighting)primitives[17]).Kind);
        Assert.Equal(new SvgSpotLight(1, 2, 3, 4, 5, 6, 2, 30), ((SvgFeLighting)primitives[18]).Light);
    }

    /// <summary>Proves that the turbulence primitive loads its octaves, seed, stitching, and type.</summary>
    [Fact]
    public void SvgReader_Read_Turbulence_LoadsParameters()
    {
        // Arrange / Act
        var document = SvgModelTestSupport.LoadBody(
            "<filter id=\"f\"><feTurbulence baseFrequency=\"0.05\" numOctaves=\"3\" seed=\"7\" stitchTiles=\"stitch\" type=\"fractalNoise\"/></filter>");
        var turbulence = SvgModelTestSupport.First<SvgFeTurbulence>(document.Root)!;

        // Assert
        Assert.Equal(0.05f, turbulence.BaseFrequencyX);
        Assert.Null(turbulence.BaseFrequencyY);
        Assert.Equal(3, turbulence.NumOctaves);
        Assert.Equal(7, turbulence.Seed);
        Assert.True(turbulence.StitchTiles);
        Assert.Equal(SvgTurbulenceType.FractalNoise, turbulence.Type);
    }

    /// <summary>Proves that two elements with equal cascaded style share one interned style instance.</summary>
    [Fact]
    public void SvgReader_Read_EqualStyles_ShareOneInstance()
    {
        // Arrange / Act
        var document = SvgModelTestSupport.LoadBody(
            "<rect fill=\"red\" stroke=\"blue\"/><circle style=\"stroke: blue; fill: red\"/><rect width=\"1\"/>");
        var children = document.Root.Children.Cast<SvgElement>().ToList();

        // Assert
        Assert.Same(children[0].Style, children[1].Style);
        Assert.Same(SvgStyle.Empty, children[2].Style);
    }

    /// <summary>Proves that every presentation property of the model is reachable through its attribute.</summary>
    [Fact]
    public void SvgReader_Read_PresentationProperties_EachAttributeHasATypedHome()
    {
        // Arrange: attribute, value, and a check of the typed property it must set
        var cases = new (string Name, string Value, Func<SvgStyle, bool> Check)[]
        {
            ("fill", "red", s => s.Fill.Kind == SvgValueKind.Value),
            ("fill-opacity", "0.2", s => s.FillOpacity.Value.CompareTo(0.2f) == 0),
            ("fill-rule", "evenodd", s => s.FillRule.Value == SvgFillRule.EvenOdd),
            ("stroke", "none", s => s.Stroke.Value is SvgPaintNone),
            ("stroke-opacity", "0.3", s => s.StrokeOpacity.Value.CompareTo(0.3f) == 0),
            ("clip-rule", "evenodd", s => s.ClipRule.Value == SvgFillRule.EvenOdd),
            ("image-rendering", "pixelated", s => s.ImageRendering.Value == SvgImageRendering.Pixelated),
            ("visibility", "collapse", s => s.Visibility.Value == SvgVisibility.Collapse),
            ("paint-order", "stroke markers", s => s.PaintOrder.Value == SvgPaintOrder.StrokeMarkersFill),
            ("stroke-width", "4", s => s.StrokeWidth.Value == new SvgLength(4)),
            ("stroke-linecap", "square", s => s.StrokeLineCap.Value == SvgLineCap.Square),
            ("stroke-linejoin", "miter-clip", s => s.StrokeLineJoin.Value == SvgLineJoin.MiterClip),
            ("stroke-miterlimit", "7", s => s.StrokeMiterLimit.Value.CompareTo(7f) == 0),
            ("stroke-dasharray", "1 2 3", s => s.StrokeDashArray.Value.Count == 3),
            ("stroke-dashoffset", "5", s => s.StrokeDashOffset.Value == new SvgLength(5)),
            ("font-family", "a, b", s => s.FontFamily.Value.Count == 2),
            ("font-size", "medium", s => s.FontSize.Value.Expression == "medium"),
            ("font-weight", "300", s => s.FontWeight.Value.Value.CompareTo(300f) == 0),
            ("font-style", "oblique", s => s.FontStyle.Value == SvgFontSlant.Oblique),
            ("color", "#123456", s => s.Color.Value == new Rgba32(0x12, 0x34, 0x56, 255)),
            ("display", "none", s => s.Display.Value == SvgDisplay.None),
            ("letter-spacing", "2px", s => s.LetterSpacing.Value == new SvgLength(2, SvgUnit.Px)),
            ("word-spacing", "normal", s => s.WordSpacing.Kind == SvgValueKind.Initial),
            ("text-anchor", "end", s => s.TextAnchor.Value == SvgTextAnchor.End),
            ("baseline-shift", "super", s => s.BaselineShift.Value.Expression == "super"),
            ("dominant-baseline", "Middle", s => s.DominantBaseline.Value == "middle"),
            ("alignment-baseline", "hanging", s => s.AlignmentBaseline.Value == "hanging"),
            ("text-decoration", "underline", s => s.TextDecoration.Value == "underline"),
            ("writing-mode", "vertical-rl", s => s.WritingMode.Value == "vertical-rl"),
            ("direction", "rtl", s => s.Direction.Value == "rtl"),
            ("white-space", "pre", s => s.WhiteSpace.Value == "pre"),
            ("opacity", "0.4", s => s.Opacity.Value.CompareTo(0.4f) == 0),
            ("clip-path", "url(#c)", s => s.ClipPath.Value.Id == "c"),
            ("mask", "url(#m)", s => s.Mask.Value.Id == "m"),
            ("filter", "url(#f)", s => s.Filter.Value.Id == "f"),
            ("marker-start", "url(#a)", s => s.MarkerStart.Value.Id == "a"),
            ("marker-mid", "url(#b)", s => s.MarkerMid.Value.Id == "b"),
            ("marker-end", "url(#c)", s => s.MarkerEnd.Value.Id == "c"),
            ("overflow", "hidden", s => s.Overflow.Value == SvgOverflow.Hidden),
            ("stop-color", "#123456", s => s.StopColor.Value == new Rgba32(0x12, 0x34, 0x56, 255)),
            ("stop-opacity", "0.1", s => s.StopOpacity.Value.CompareTo(0.1f) == 0),
            ("flood-color", "#123456", s => s.FloodColor.Value == new Rgba32(0x12, 0x34, 0x56, 255)),
            ("flood-opacity", "0.1", s => s.FloodOpacity.Value.CompareTo(0.1f) == 0),
            ("lighting-color", "#123456", s => s.LightingColor.Value == new Rgba32(0x12, 0x34, 0x56, 255)),
        };

        foreach (var (name, value, check) in cases)
        {
            // Act: once as an attribute and once as an inline style declaration
            var asAttribute = ((SvgElement)SvgModelTestSupport.LoadBody($"<g {name}=\"{value}\"/>").Root.Children[0]).Style;
            var asInline = ((SvgElement)SvgModelTestSupport.LoadBody($"<g style=\"{name}: {value}\"/>").Root.Children[0]).Style;

            // Assert
            Assert.True(check(asAttribute), $"attribute {name}");
            Assert.Equal(asAttribute, asInline);
        }
    }

    /// <summary>Proves that the CSS-wide keywords load as kinds, with unset following inheritance.</summary>
    [Fact]
    public void SvgReader_Read_CssWideKeywords_LoadAsKinds()
    {
        // Arrange / Act
        var style = ((SvgElement)SvgModelTestSupport.LoadBody(
            "<g fill=\"unset\" opacity=\"unset\" stroke=\"INHERIT\" font-size=\"initial\"/>").Root.Children[0]).Style;

        // Assert: fill is inherited so unset inherits; opacity is not so unset is initial
        Assert.Equal(SvgValueKind.Inherit, style.Fill.Kind);
        Assert.Equal(SvgValueKind.Initial, style.Opacity.Kind);
        Assert.Equal(SvgValueKind.Inherit, style.Stroke.Kind);
        Assert.Equal(SvgValueKind.Initial, style.FontSize.Kind);
    }

    /// <summary>
    ///     Proves <c>revert</c> and <c>revert-layer</c> roll the cascade back past the whole author origin (CSS Cascade 4,
    ///     7.3.2; CSS Cascade 5, 6.4.2): a presentation attribute below them is discarded, and the user-agent value, which
    ///     SVG gives none of these properties, is the inherited one for an inherited property and the initial one otherwise.
    /// </summary>
    [Fact]
    public void SvgReader_Read_RevertKeywords_RollBackToTheUserAgentValue()
    {
        // Arrange / Act: the attributes are overridden by a declaration that reverts, in the case the keyword is written in
        var style = ((SvgElement)SvgModelTestSupport.LoadBody(
            "<g fill=\"red\" opacity=\"0.5\" stroke-linejoin=\"bevel\" overflow=\"visible\" display=\"none\" "
            + "style=\"fill: REVERT; opacity: revert-layer; stroke-linejoin: revert; overflow: revert; display: revert\"/>").Root.Children[0]).Style;

        // Assert: an inherited property inherits, a property that is not inherited takes its initial value, and overflow
        // is left unspecified so that the element's user-agent value (hidden for a marker) applies
        Assert.Equal(SvgValueKind.Inherit, style.Fill.Kind);
        Assert.Equal(SvgValueKind.Initial, style.Opacity.Kind);
        Assert.Equal(SvgValueKind.Inherit, style.StrokeLineJoin.Kind);
        Assert.Equal(SvgValueKind.Unspecified, style.Overflow.Kind);
        Assert.Equal(SvgValueKind.Initial, style.Display.Kind);
    }

    /// <summary>
    ///     Proves <c>paint-order</c> reads <c>normal</c> or a list of <c>fill</c>, <c>stroke</c>, and <c>markers</c>, each
    ///     once, as one of the six orders the omitted keywords complete in the default order (SVG 2, Painting 13.8), and that
    ///     any other text is invalid and leaves the property unspecified.
    /// </summary>
    /// <param name="text">The value text.</param>
    /// <param name="expected">The name of the order it stands for, or <see langword="null"/> when it is invalid.</param>
    [Theory]
    [InlineData("normal", "Normal")]
    [InlineData("NORMAL", "Normal")]
    [InlineData("fill", "Normal")]
    [InlineData("fill stroke", "Normal")]
    [InlineData("fill stroke markers", "Normal")]
    [InlineData("fill markers", "FillMarkersStroke")]
    [InlineData("fill markers stroke", "FillMarkersStroke")]
    [InlineData("stroke", "StrokeFillMarkers")]
    [InlineData("stroke fill", "StrokeFillMarkers")]
    [InlineData("  Stroke   Fill  Markers ", "StrokeFillMarkers")]
    [InlineData("stroke markers", "StrokeMarkersFill")]
    [InlineData("stroke markers fill", "StrokeMarkersFill")]
    [InlineData("markers", "MarkersFillStroke")]
    [InlineData("markers fill", "MarkersFillStroke")]
    [InlineData("markers fill stroke", "MarkersFillStroke")]
    [InlineData("markers stroke", "MarkersStrokeFill")]
    [InlineData("markers stroke fill", "MarkersStrokeFill")]
    [InlineData("stroke stroke", null)]
    [InlineData("fill bogus", null)]
    [InlineData("normal stroke", null)]
    [InlineData("fill stroke markers fill", null)]
    [InlineData("fill,stroke", null)]
    [InlineData("none", null)]
    [InlineData("", null)]
    public void SvgReader_Read_PaintOrder_CompletesTheListInTheDefaultOrder(string text, string? expected)
    {
        // Arrange / Act: as an attribute, and written and read again
        var style = ((SvgElement)SvgModelTestSupport.LoadBody($"<g paint-order=\"{text}\"/>").Root.Children[0]).Style;
        var roundTrip = SvgReader.Read(SvgWriter.WriteToString(SvgModelTestSupport.LoadBody($"<g paint-order=\"{text}\"/>")));
        var roundTripStyle = ((SvgElement)roundTrip.Root.Children[0]).Style;

        // Assert
        if (expected is not null)
        {
            Assert.Equal(expected, style.PaintOrder.Value.ToString());
            Assert.Equal(style.PaintOrder, roundTripStyle.PaintOrder);
        }
        else
        {
            Assert.False(style.PaintOrder.IsSpecified);
            Assert.False(roundTripStyle.PaintOrder.IsSpecified);
        }
    }

    /// <summary>
    ///     Proves <c>visibility</c> reads its three keywords without regard to case, takes the CSS-wide keywords (an inherited
    ///     property, so <c>unset</c> and <c>revert</c> inherit), drops an invalid value, and survives a write and a read.
    /// </summary>
    [Fact]
    public void SvgReader_Read_Visibility_ReadsTheKeywordsAndTheCssWideKeywords()
    {
        // Arrange / Act
        var document = SvgModelTestSupport.LoadBody(
            "<g id=\"a\" visibility=\"HIDDEN\"/><g id=\"b\" style=\"visibility: collapse\"/><g id=\"c\" visibility=\"unset\"/>"
            + "<g id=\"d\" visibility=\"initial\"/><g id=\"e\" visibility=\"revert\"/><g id=\"f\" visibility=\"bogus\"/>");
        var roundTrip = SvgReader.Read(SvgWriter.WriteToString(document));

        // Assert
        foreach (var read in new[] { document, roundTrip })
        {
            Assert.Equal(SvgVisibility.Hidden, ((SvgElement)read.Find("a")!).Style.Visibility.Value);
            Assert.Equal(SvgVisibility.Collapse, ((SvgElement)read.Find("b")!).Style.Visibility.Value);
            Assert.Equal(SvgValueKind.Inherit, ((SvgElement)read.Find("c")!).Style.Visibility.Kind);
            Assert.Equal(SvgValueKind.Initial, ((SvgElement)read.Find("d")!).Style.Visibility.Kind);
            Assert.Equal(SvgValueKind.Inherit, ((SvgElement)read.Find("e")!).Style.Visibility.Kind);
            Assert.False(((SvgElement)read.Find("f")!).Style.Visibility.IsSpecified);
        }
    }

    /// <summary>
    ///     Proves a nested <c>svg</c> keeps its <c>transform</c> (SVG 2, Structure 5.1.4), which the writer writes back.
    /// </summary>
    [Fact]
    public void SvgReader_Read_NestedSvgTransform_IsReadAndRoundTrips()
    {
        // Arrange / Act
        var document = SvgModelTestSupport.LoadBody("<svg x=\"1\" y=\"2\" width=\"3\" height=\"4\" transform=\"translate(5 6)\"/>");
        var roundTrip = SvgReader.Read(SvgWriter.WriteToString(document));

        // Assert
        var nested = SvgModelTestSupport.First<SvgNestedSvg>(roundTrip.Root)!;
        Assert.Equal(System.Numerics.Matrix3x2.CreateTranslation(5f, 6f), nested.Transform);
        Assert.Equal(new SvgLength(1), nested.X);
        Assert.Equal(new SvgLength(4), nested.Height);
    }

    /// <summary>Proves <c>font: revert</c> reverts every longhand of the shorthand, the family included.</summary>
    [Fact]
    public void SvgReader_Read_FontShorthandRevert_RevertsEveryLonghand()
    {
        // Arrange / Act
        var style = ((SvgElement)SvgModelTestSupport.LoadBody(
            "<text font-size=\"40\" font-weight=\"bold\" font-family=\"serif\" style=\"font: revert\"/>").Root.Children[0]).Style;

        // Assert: all are inherited properties, so all inherit
        Assert.Equal(SvgValueKind.Inherit, style.FontSize.Kind);
        Assert.Equal(SvgValueKind.Inherit, style.FontWeight.Kind);
        Assert.Equal(SvgValueKind.Inherit, style.FontFamily.Kind);
        Assert.Equal(SvgValueKind.Inherit, style.FontStyle.Kind);
    }

    /// <summary>Proves a <c>display</c> value is read by the grammar of CSS Display 3 and kept apart as none, contents, or inline through a write and a read.</summary>
    [Fact]
    public void SvgReader_Read_Display_KeepsNoneContentsAndInlineApart()
    {
        // Arrange / Act
        var document = SvgReader.Read(
            "<svg xmlns=\"http://www.w3.org/2000/svg\"><g id=\"a\" display=\"none\"/><g id=\"b\" display=\"CONTENTS\"/>"
            + "<g id=\"c\" display=\"block flow\"/><g id=\"d\" display=\"block block\"/></svg>");
        var roundTrip = SvgReader.Read(SvgWriter.WriteToString(document));

        // Assert: an invalid value leaves the style unspecified
        Assert.Equal(SvgDisplay.None, ((SvgElement)roundTrip.Find("a")!).Style.Display.Value);
        Assert.Equal(SvgDisplay.Contents, ((SvgElement)roundTrip.Find("b")!).Style.Display.Value);
        Assert.Equal(SvgDisplay.Inline, ((SvgElement)roundTrip.Find("c")!).Style.Display.Value);
        Assert.False(((SvgElement)roundTrip.Find("d")!).Style.Display.IsSpecified);
        Assert.Equal(document, roundTrip);
    }

    /// <summary>Proves a symbol keeps its x and y (SVG 2) apart from the use's, through a write and a read.</summary>
    [Fact]
    public void SvgReader_Read_SymbolPosition_RoundTrips()
    {
        // Arrange / Act
        var document = SvgReader.Read("<svg xmlns=\"http://www.w3.org/2000/svg\"><symbol id=\"s\" x=\"3\" y=\"4%\" width=\"5\"/><symbol id=\"n\"/></svg>");
        var roundTrip = SvgReader.Read(SvgWriter.WriteToString(document));
        var symbol = (SvgSymbol)roundTrip.Find("s")!;

        // Assert: the position survives, an omitted one stays omitted
        Assert.Equal(document, roundTrip);
        Assert.Equal(new SvgLength(3), symbol.X);
        Assert.NotNull(symbol.Y);
        Assert.Null(symbol.Height);
        Assert.Null(((SvgSymbol)roundTrip.Find("n")!).X);
    }

    /// <summary>Proves that a marker keeps an omitted preserveAspectRatio apart from an explicit default one, through a write and a read.</summary>
    [Fact]
    public void SvgReader_Read_MarkerAspectRatio_KeepsOmittedApartFromExplicitDefault()
    {
        // Arrange / Act: one marker without the attribute and one with the default value written out
        var document = SvgReader.Read(
            "<svg xmlns=\"http://www.w3.org/2000/svg\"><marker id=\"a\" viewBox=\"0 0 1 1\"/>"
            + "<marker id=\"b\" viewBox=\"0 0 1 1\" preserveAspectRatio=\"xMidYMid meet\"/></svg>");
        var omitted = (SvgMarker)document.Find("a")!;
        var explicitDefault = (SvgMarker)document.Find("b")!;
        var roundTrip = SvgReader.Read(SvgWriter.WriteToString(document));

        // Assert: the two differ, and each survives a write and a read
        Assert.Null(omitted.AspectRatio);
        Assert.Equal(SvgAspectRatio.Default, explicitDefault.AspectRatio);
        Assert.Equal(document, roundTrip);
        Assert.Null(((SvgMarker)roundTrip.Find("a")!).AspectRatio);
        Assert.Equal(SvgAspectRatio.Default, ((SvgMarker)roundTrip.Find("b")!).AspectRatio);
    }

    /// <summary>Proves that the reader records the length of the geometry text, and that the length is not part of equality.</summary>
    [Fact]
    public void SvgReader_Read_GeometryText_RecordsItsLengthApartFromEquality()
    {
        // Arrange / Act: the same geometry written with different spacing
        var compact = SvgReader.Read("<svg xmlns=\"http://www.w3.org/2000/svg\"><path d=\"M0 0L1 1\"/><polyline points=\"0,0 1,1\"/><polygon points=\"0 0 1 1\"/></svg>");
        var spaced = SvgReader.Read("<svg xmlns=\"http://www.w3.org/2000/svg\"><path d=\"M 0 0   L 1 1\"/><polyline points=\"0 0   1 1\"/><polygon points=\"0,0  1,1\"/></svg>");
        var children = compact.Root.Children;

        // Assert: the lengths are those of the text, and the two documents are equal all the same
        Assert.Equal(8, ((SvgPath)children[0]).D.SourceLength);
        Assert.Equal(7, ((SvgPolyline)children[1]).SourceLength.Characters);
        Assert.Equal(7, ((SvgPolygon)children[2]).SourceLength.Characters);
        Assert.Equal(13, ((SvgPath)spaced.Root.Children[0]).D.SourceLength);
        Assert.Equal(compact, spaced);
    }
}
