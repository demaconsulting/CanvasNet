using System.Numerics;
using System.Xml.Linq;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Geometry;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.Serialization;
using Path = DemaConsulting.CanvasNet.Geometry.Path;

namespace DemaConsulting.CanvasNet.Svg.Tests.Serialization;

/// <summary>Unit tests for the SvgWriter unit: standard SVG output, determinism, and value formatting.</summary>
public class SvgWriterTests
{
    /// <summary>The SVG namespace.</summary>
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";

    /// <summary>Builds a one-child document around a programmatically built element.</summary>
    /// <param name="child">The element.</param>
    /// <returns>The document.</returns>
    private static SvgDocument Wrap(SvgNode child) =>
        new(new SvgRoot { Children = new EquatableArray<SvgNode>([child]) });

    /// <summary>Proves that the output is well-formed XML in the SVG namespace with an svg root.</summary>
    [Fact]
    public void SvgWriter_Write_Output_IsStandardSvgXml()
    {
        // Arrange
        var document = SvgReader.Read(SvgModelCorpus.Documents["structure"]);

        // Act
        var text = SvgWriter.WriteToString(document);
        var xml = XDocument.Parse(text);

        // Assert
        Assert.Equal(Svg + "svg", xml.Root!.Name);
        Assert.False(text.StartsWith("<?xml", StringComparison.Ordinal));
        Assert.Equal("Document title", xml.Root.Element(Svg + "title")!.Value);
        Assert.NotNull(xml.Root.Descendants(Svg + "use").First().Attribute(XNamespace.Get("http://www.w3.org/1999/xlink") + "href"));
        Assert.Equal("preserve", xml.Descendants(Svg + "g").First(g => (string?)g.Attribute("id") == "outer").Attribute(XNamespace.Xml + "space")!.Value);
    }

    /// <summary>Proves that the plain SVG 2 href spelling is used when the option asks for it.</summary>
    [Fact]
    public void SvgWriter_Write_XlinkHrefOptionOff_UsesPlainHref()
    {
        // Arrange
        var document = SvgReader.Read(SvgModelCorpus.Documents["structure"]);

        // Act
        var text = SvgWriter.WriteToString(document, new SvgWriterOptions { XlinkHref = false });
        var reloaded = SvgReader.Read(text);

        // Assert
        Assert.DoesNotContain("xlink", text, StringComparison.Ordinal);
        Assert.Contains("<use href=\"#proto\"", text, StringComparison.Ordinal);
        Assert.Equal(document, reloaded);
    }

    /// <summary>Proves that an orient with a unit and an image href with white space survive a write and a read.</summary>
    [Fact]
    public void SvgWriter_Write_OrientUnitAndImageHrefSource_RoundTrip()
    {
        // Arrange
        var document = SvgReader.Read(
            "<svg xmlns='http://www.w3.org/2000/svg'><marker id='m' orient='0.25turn'/><image href=' data:image/png;base64,AA ' width='1' height='1'/></svg>");

        // Act
        var text = SvgWriter.WriteToString(document);
        var reloaded = SvgReader.Read(text);

        // Assert
        Assert.Contains("orient=\"90deg\"", text, StringComparison.Ordinal);
        Assert.Contains("\" data:image/png;base64,AA \"", text, StringComparison.Ordinal);
        Assert.Equal(document, reloaded);
    }

    /// <summary>Proves that attributes appear in the documented fixed order and defaults are omitted.</summary>
    [Fact]
    public void SvgWriter_Write_Attributes_AreInFixedOrderWithDefaultsOmitted()
    {
        // Arrange
        var rect = new SvgRect
        {
            Width = new SvgLength(10),
            Height = new SvgLength(5),
            Id = "r",
            Class = new EquatableArray<string>(["a", "b"]),
            Transform = Matrix3x2.CreateTranslation(1, 2),
            Style = new SvgStyle { Fill = SvgValue<SvgPaint>.Of(new SvgPaintColor(new Rgba32(255, 0, 0, 255))) },
        };

        // Act
        var text = SvgWriter.WriteToString(Wrap(rect));

        // Assert: id, class, geometry in specification order (x and y are zero, so omitted), transform, style
        Assert.Contains("<rect id=\"r\" class=\"a b\" width=\"10\" height=\"5\" transform=\"translate(1 2)\" fill=\"#ff0000\" />", text, StringComparison.Ordinal);
    }

    /// <summary>Proves that writing the same document twice gives identical text.</summary>
    [Fact]
    public void SvgWriter_Write_SameDocument_IsDeterministic()
    {
        // Arrange
        var document = SvgReader.Read(SvgModelCorpus.Documents["filters"]);

        // Act
        var first = SvgWriter.WriteToString(document);
        var second = SvgWriter.WriteToString(SvgReader.Read(SvgModelCorpus.Documents["filters"]));

        // Assert
        Assert.Equal(first, second);
    }

    /// <summary>Proves that numbers are written as the shortest round-trip text with no exponent noise for ordinary values.</summary>
    [Fact]
    public void SvgWriter_Write_Numbers_AreShortestRoundTripAndNegativeZeroIsZero()
    {
        // Arrange
        var rect = new SvgRect
        {
            X = new SvgLength(0.1f),
            Y = new SvgLength(-0f, SvgUnit.Px),
            Width = new SvgLength(1234567f),
            Height = new SvgLength(1.5f, SvgUnit.Mm),
            Rx = new SvgLength(-3.25f, SvgUnit.Percent),
        };

        // Act
        var text = SvgWriter.WriteToString(Wrap(rect));
        var reloaded = (SvgRect)SvgReader.Read(text).Root.Children[0];

        // Assert
        Assert.Contains("x=\"0.1\"", text, StringComparison.Ordinal);
        Assert.Contains("y=\"0px\"", text, StringComparison.Ordinal);
        Assert.Contains("width=\"1234567\"", text, StringComparison.Ordinal);
        Assert.Contains("height=\"1.5mm\"", text, StringComparison.Ordinal);
        Assert.Contains("rx=\"-3.25%\"", text, StringComparison.Ordinal);
        Assert.Equal(0.1f, reloaded.X.Value);
    }

    /// <summary>Proves that line breaks in text are written as line feeds on every platform.</summary>
    [Fact]
    public void SvgWriter_Write_LineBreaksInText_AreWrittenAsLineFeeds()
    {
        // Arrange
        var document = Wrap(new SvgText { Content = new EquatableArray<SvgNode>([new SvgTextRun("a\r\nb\nc")]) });

        // Act
        var text = SvgWriter.WriteToString(document);

        // Assert
        Assert.DoesNotContain('\r', text);
        Assert.Contains(">a\nb\nc</text>", text, StringComparison.Ordinal);
    }

    /// <summary>Proves that font families with commas, quotes, backslashes, control characters, and reserved words round-trip.</summary>
    [Fact]
    public void SvgWriter_Write_FontFamilyNames_RoundTripThroughQuotingAndEscapes()
    {
        // Arrange
        string[] names =
        [
            "Acme, Sans",
            "It's \"quoted\"",
            "back\\slash",
            "Open Sans",
            "123",
            "inherit",
            "tab\tname",
            "Ünï-Code_1",
            "serif",
            "sans-serif",
            "Arial",
        ];
        var style = new SvgStyle { FontFamily = SvgValue<EquatableArray<string>>.Of(new EquatableArray<string>(names)) };

        // Act
        var text = SvgWriter.WriteToString(Wrap(new SvgGroup { Style = style }));
        var reloaded = (SvgGroup)SvgReader.Read(text).Root.Children[0];

        // Assert: the names survive, generic families and plain identifiers stay unquoted, the rest are escaped
        Assert.Equal(names, reloaded.Style.FontFamily.Value.ToArray());
        Assert.Contains("font-family=\"'Acme, Sans', 'It\\'s &quot;quoted&quot;', 'back\\\\slash', 'Open Sans', '123', 'inherit', 'tab\\9 name', Ünï-Code_1, serif, sans-serif, Arial\"", text, StringComparison.Ordinal);
    }

    /// <summary>Proves that a number that is not finite cannot be written.</summary>
    [Fact]
    public void SvgWriter_Write_NonFiniteNumber_ThrowsInvalidOperation()
    {
        // Arrange
        var rect = new SvgRect { Width = new SvgLength(float.NaN) };

        // Act / Assert
        Assert.Throws<InvalidOperationException>(() => SvgWriter.WriteToString(Wrap(rect)));
        Assert.Throws<InvalidOperationException>(() => SvgWriter.WriteToString(Wrap(new SvgCircle { R = new SvgLength(float.PositiveInfinity) })));
    }

    /// <summary>Proves that transforms are written as translate, scale, or matrix and read back exactly.</summary>
    [Fact]
    public void SvgWriter_Write_Transforms_UseShortestFaithfulForm()
    {
        // Arrange
        var cases = new (Matrix3x2 Matrix, string Expected)[]
        {
            (Matrix3x2.CreateTranslation(3, 4), "translate(3 4)"),
            (Matrix3x2.CreateScale(2, 3), "scale(2 3)"),
            (Matrix3x2.Identity, "matrix(1 0 0 1 0 0)"),
            (new Matrix3x2(1, 2, 3, 4, 5, 6), "matrix(1 2 3 4 5 6)"),
            (Matrix3x2.CreateRotation(0.5f), $"matrix({MathF.Cos(0.5f):R} {MathF.Sin(0.5f):R} {-MathF.Sin(0.5f):R} {MathF.Cos(0.5f):R} 0 0)"),
        };

        foreach (var (matrix, expected) in cases)
        {
            // Act
            var text = SvgWriter.WriteToString(Wrap(new SvgGroup { Transform = matrix }));
            var reloaded = (SvgGroup)SvgReader.Read(text).Root.Children[0];

            // Assert
            Assert.Contains($"transform=\"{expected}\"", text, StringComparison.Ordinal);
            Assert.Equal(matrix, reloaded.Transform);
        }
    }

    /// <summary>Proves that path data is written as absolute commands including arcs, curves, and close.</summary>
    [Fact]
    public void SvgWriter_Write_PathData_WritesAbsoluteCommands()
    {
        // Arrange
        var path = new PathBuilder()
            .MoveTo(new Vector2(1, 2))
            .LineTo(new Vector2(3, 4))
            .QuadraticBezierTo(new Vector2(5, 6), new Vector2(7, 8))
            .CubicBezierTo(new Vector2(1, 1), new Vector2(2, 2), new Vector2(3, 3))
            .ArcTo(new Vector2(5, 6), 30, true, false, new Vector2(9, 9))
            .Close()
            .MoveTo(new Vector2(0, 0))
            .Build();

        // Act
        var text = SvgWriter.WriteToString(Wrap(new SvgPath { D = new SvgPathData(path) }));

        // Assert
        Assert.Contains("d=\"M1 2 L3 4 Q5 6 7 8 C1 1 2 2 3 3 A5 6 30 1 0 9 9 Z M0 0\"", text, StringComparison.Ordinal);
        Assert.Equal(new SvgPathData(path), ((SvgPath)SvgReader.Read(text).Root.Children[0]).D);
    }

    /// <summary>Proves that indentation never alters text content, which is white space sensitive.</summary>
    [Fact]
    public void SvgWriter_Write_IndentOption_DoesNotAlterTextContent()
    {
        // Arrange
        var document = SvgReader.Read(SvgModelCorpus.Documents["text"]);
        var options = new SvgWriterOptions { Indent = true };

        // Act
        var text = SvgWriter.WriteToString(document, options);
        var reloaded = SvgReader.Read(text);

        // Assert
        Assert.Contains("\n  <defs>", text, StringComparison.Ordinal);
        Assert.Contains(">  spaced   out  </text>", text, StringComparison.Ordinal);
        Assert.Equal(document, reloaded);
        Assert.NotEqual(SvgWriter.WriteToString(document), text);
    }

    /// <summary>Proves that tombstones, deferred faults, and producer tags are not part of the written text.</summary>
    [Fact]
    public void SvgWriter_Write_TombstonesFaultsAndTags_AreNotWritten()
    {
        // Arrange
        var document = SvgModelTestSupport.LoadBody("<widget>x</widget><rect width=\"bad\" height=\"2\"/>");
        var tagged = document.Root.Children.OfType<SvgRect>().Single() with { Extras = new SvgExtras(Tag: new SvgTag("secret")) };
        var withTag = new SvgDocument(document.Root with { Children = new EquatableArray<SvgNode>([document.Root.Children[0], tagged]) });

        // Act
        var plain = SvgWriter.WriteToString(document);
        var tagText = SvgWriter.WriteToString(withTag);

        // Assert
        Assert.DoesNotContain("widget", plain, StringComparison.Ordinal);
        Assert.DoesNotContain("bad", plain, StringComparison.Ordinal);
        Assert.Contains("height=\"2\"", plain, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", tagText, StringComparison.Ordinal);
    }

    /// <summary>Proves that the style properties are written as attributes with CSS-wide keywords and per-property initial keywords.</summary>
    [Fact]
    public void SvgWriter_Write_StyleKeywords_UseTheRightInitialSpelling()
    {
        // Arrange
        var style = new SvgStyle
        {
            Fill = SvgValue<SvgPaint>.Inherit,
            Opacity = SvgValue<float>.Initial,
            Filter = SvgValue<SvgRef<SvgFilter>>.Initial,
            LineHeight = SvgValue<SvgLength>.Initial,
            StrokeDashArray = SvgValue<EquatableArray<SvgLength>>.Of(default),
            FontFamily = SvgValue<EquatableArray<string>>.Of(new EquatableArray<string>(["Open Sans", "serif"])),
        };

        // Act
        var text = SvgWriter.WriteToString(Wrap(new SvgGroup { Style = style }));

        // Assert
        Assert.Contains("fill=\"inherit\"", text, StringComparison.Ordinal);
        Assert.Contains("opacity=\"initial\"", text, StringComparison.Ordinal);
        Assert.Contains("filter=\"none\"", text, StringComparison.Ordinal);
        Assert.Contains("style=\"line-height:normal\"", text, StringComparison.Ordinal);
        Assert.Contains("stroke-dasharray=\"none\"", text, StringComparison.Ordinal);
        Assert.Contains("font-family=\"'Open Sans', serif\"", text, StringComparison.Ordinal);
        Assert.Equal(style, ((SvgGroup)SvgReader.Read(text).Root.Children[0]).Style);
    }

    /// <summary>Proves that colors with alpha survive a write and read.</summary>
    [Fact]
    public void SvgWriter_Write_ColorsWithAlpha_RoundTrip()
    {
        // Arrange
        var colors = new[] { new Rgba32(1, 2, 3, 4), new Rgba32(255, 255, 255, 128), new Rgba32(0, 0, 0, 0), new Rgba32(10, 20, 30, 255) };

        foreach (var color in colors)
        {
            var style = new SvgStyle { Fill = SvgValue<SvgPaint>.Of(new SvgPaintColor(color)), StopColor = SvgValue<Rgba32>.Of(color) };

            // Act
            var reloaded = (SvgGroup)SvgReader.Read(SvgWriter.WriteToString(Wrap(new SvgGroup { Style = style }))).Root.Children[0];

            // Assert
            Assert.Equal(style, reloaded.Style);
        }
    }

    /// <summary>Proves that a shared title and description and conditions are written back.</summary>
    [Fact]
    public void SvgWriter_Write_TitleDescriptionConditionsAndBindings_AreWritten()
    {
        // Arrange
        var line = new SvgLine
        {
            Extras = new SvgExtras("T", "D", new SvgConditions("e", null, "en"), null, default, new SvgPositionBindings("#i a", null, null, null)),
        };

        // Act
        var text = SvgWriter.WriteToString(Wrap(line));
        var xml = XDocument.Parse(text);
        var element = xml.Descendants(Svg + "line").Single();

        // Assert
        Assert.Equal("T", element.Element(Svg + "title")!.Value);
        Assert.Equal("D", element.Element(Svg + "desc")!.Value);
        Assert.Equal("e", (string?)element.Attribute("requiredExtensions"));
        Assert.Equal("#i a", (string?)element.Attribute(XNamespace.Get("https://demaconsulting.com/canvasnet") + "x1y1"));
        Assert.Equal(1, text.Split("xmlns:cn=", StringSplitOptions.None).Length - 1);
        Assert.Equal(Wrap(line), SvgReader.Read(text));
    }

    /// <summary>Proves that null arguments are rejected.</summary>
    [Fact]
    public void SvgWriter_Write_NullArguments_ThrowArgumentNull()
    {
        // Arrange
        var document = Wrap(new SvgGroup());

        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => SvgWriter.WriteToString(null!));
        Assert.Throws<ArgumentNullException>(() => SvgWriter.Write(null!, new MemoryStream()));
        Assert.Throws<ArgumentNullException>(() => SvgWriter.Write(document, null!));
    }

    /// <summary>Proves that the writer leaves the destination stream open and writes UTF-8 without a byte order mark.</summary>
    [Fact]
    public void SvgWriter_Write_Stream_IsUtf8WithoutBomAndStaysOpen()
    {
        // Arrange
        using var stream = new MemoryStream();
        var document = Wrap(new SvgText { Content = new EquatableArray<SvgNode>([new SvgTextRun("é€")]) });

        // Act
        SvgWriter.Write(document, stream);

        // Assert
        Assert.True(stream.CanWrite);
        var bytes = stream.ToArray();
        Assert.Equal((byte)'<', bytes[0]);
        Assert.Contains("é€", System.Text.Encoding.UTF8.GetString(bytes), StringComparison.Ordinal);
    }

    /// <summary>Proves that a model built without any reader writes and reads back equal.</summary>
    [Fact]
    public void SvgWriter_Write_ProgrammaticModel_ReadsBackEqual()
    {
        // Arrange: a model assembled by hand, as a producer would
        var path = new PathBuilder().MoveTo(new Vector2(0, 0)).LineTo(new Vector2(10, 10)).Build();
        var root = new SvgRoot
        {
            Width = new SvgLength(100),
            Height = new SvgLength(50),
            ViewBox = new SvgViewBox(0, 0, 100, 50),
            Children = new EquatableArray<SvgNode>(
            [
                new SvgPath { D = new SvgPathData(path), Style = new SvgStyle { Stroke = SvgValue<SvgPaint>.Of(new SvgPaintColor(new Rgba32(0, 0, 0, 255))) } },
                new SvgText
                {
                    Position = new SvgTextPosition(new EquatableArray<SvgLength>([new SvgLength(5)]), default, default, default, default, null),
                    Content = new EquatableArray<SvgNode>([new SvgTextRun("label")]),
                },
            ]),
        };
        var document = new SvgDocument(root);

        // Act
        var reloaded = SvgReader.Read(SvgWriter.WriteToString(document));

        // Assert
        Assert.Equal(document, reloaded);
    }
}
