using System.Numerics;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Svg.Model;

namespace DemaConsulting.CanvasNet.Svg.Tests.Model;

/// <summary>
///     Tests of the public document model of <c>DemaConsulting.CanvasNet.Svg</c> as a consumer sees it: a diagram is built
///     from the node records and the factory, written as SVG text, read back, and drawn onto a surface. The class uses only
///     public members, so it also proves the public API is enough for that work.
/// </summary>
public class SvgPublicApiTests
{
    /// <summary>The solid red used to check the rendered pixels.</summary>
    private static readonly Rgba32 Red = new(255, 0, 0, 255);

    /// <summary>The solid black of the marker the tests draw.</summary>
    private static readonly Rgba32 Black = new(0, 0, 0, 255);

    /// <summary>The empty pixel of a surface nothing was drawn on.</summary>
    private static readonly Rgba32 Clear = new(0, 0, 0, 0);

    /// <summary>Builds a 100 by 100 diagram that uses every kind of node a layout library draws.</summary>
    /// <returns>The document: a gradient, a square marker, a group with a transform, shapes, a path, and text.</returns>
    private static SvgDocument BuildDiagram()
    {
        // The definitions: a horizontal gradient and a square marker that is drawn at the end of a line
        var gradient = new SvgLinearGradient
        {
            Id = "fade",
            Stops =
            [
                new SvgStop { Offset = 0, Style = new SvgStyle { StopColor = Red } },
                new SvgStop { Offset = 1, Style = new SvgStyle { StopColor = new Rgba32(0, 0, 255, 255) } },
            ],
        };
        var marker = new SvgMarker
        {
            Id = "square",
            MarkerWidth = 4,
            MarkerHeight = 4,
            RefX = 2,
            RefY = 2,
            MarkerUnits = SvgMarkerUnits.UserSpaceOnUse,
            Children = [SvgFactory.Rect(0, 0, 4, 4, SvgFactory.Style(fill: SvgPaint.FromColor(Black)))],
        };

        return SvgFactory.Document(
            100,
            100,
            new SvgDefs { Children = [gradient, marker] },
            SvgFactory.Rect(0, 0, 100, 20, SvgFactory.Style(fill: SvgPaint.FromServer("fade"))),
            SvgFactory.Line(10, 50, 80, 50, SvgFactory.Style(markerEnd: "square")),
            SvgFactory.Group(
                SvgFactory.Circle(0, 0, 10, SvgFactory.Style(fill: SvgPaint.FromColor(Red))),
                SvgFactory.Path(new SvgPathBuilder().MoveTo(-10, 20).LineTo(10, 20).LineTo(0, 30).Close().Build(), SvgFactory.Style(stroke: SvgPaint.FromColor(Black), fill: SvgPaint.None))) with
            {
                Id = "node",
                Transform = SvgFactory.Translate(50, 70),
            },
            SvgFactory.Text("Node", 50, 95, SvgFactory.Style(fontFamily: "sans-serif", fontSize: 8, textAnchor: SvgTextAnchor.Middle)));
    }

    /// <summary>Proves that a built document survives save, load, and a second save unchanged.</summary>
    [Fact]
    public void SvgDocument_SaveThenParse_RoundTripsABuiltDiagram()
    {
        // Arrange
        var diagram = BuildDiagram();

        // Act
        var text = diagram.ToSvgString();
        var reloaded = SvgDocument.Parse(text);

        // Assert: the reloaded document equals the built one, and writing it again gives the same text
        Assert.Equal(diagram, reloaded);
        Assert.Equal(text, reloaded.ToSvgString());
        Assert.Empty(reloaded.Diagnostics.Items);
        Assert.IsType<SvgGroup>(reloaded.Find("node"));
    }

    /// <summary>Proves that the writer keeps the commands of path data as they were built, and the reader gives them back.</summary>
    [Fact]
    public void SvgDocument_SaveThenParse_KeepsPathCommands()
    {
        // Arrange: relative and absolute commands in one path
        var path = SvgPathData.Parse("M10 10 l5 0 h5 V30 A5 5 0 1 0 20 30 z");
        var document = SvgFactory.Document(50, 50, SvgFactory.Path(path));

        // Act
        var reloaded = SvgDocument.Parse(document.ToSvgString());
        var loaded = Assert.IsType<SvgPath>(Assert.Single(reloaded.Root.Children));

        // Assert: the same commands, relative and absolute as written
        Assert.Equal(path, loaded.D);
        Assert.Equal(6, loaded.D.Count);
        Assert.True(loaded.D[1].IsRelative);
        Assert.False(loaded.D[3].IsRelative);
        Assert.Equal("M10 10 l5 0 h5 V30 A5 5 0 1 0 20 30 Z", loaded.D.ToString());
    }

    /// <summary>Proves that a built diagram draws the gradient, the marker, and the transformed group where the SVG places them.</summary>
    [Fact]
    public void SvgDocument_Render_DrawsGradientMarkerAndTransformedGroup()
    {
        // Arrange
        var diagram = BuildDiagram();

        // Act: one pixel per user unit
        using var surface = diagram.Render(100, 100);

        // Assert: the gradient runs from red on the left to blue on the right
        var left = surface[2, 10];
        var right = surface[97, 10];
        Assert.True(left.R > right.R);
        Assert.True(right.B > left.B);

        // Assert: the marker is centered on the end of the line, and nothing else is drawn on the line
        Assert.Equal(Black, surface[80, 50]);
        Assert.Equal(Clear, surface[40, 50]);

        // Assert: the group moved its circle to (50, 70); the origin is untouched
        Assert.Equal(Red, surface[50, 70]);
        Assert.Equal(Clear, surface[5, 40]);
    }

    /// <summary>Proves that a document that is loaded from text renders the same pixels as the one that was built.</summary>
    [Fact]
    public void SvgDocument_Render_LoadedDocumentDrawsTheSamePixelsAsTheBuiltOne()
    {
        // Arrange
        var built = BuildDiagram();
        var loaded = SvgDocument.Parse(built.ToSvgString());

        // Act
        using var fromBuilt = built.Render(100, 100);
        using var fromLoaded = loaded.Render(100, 100);

        // Assert: spot checks of the places the diagram draws
        foreach (var (x, y) in new[] { (2, 10), (97, 10), (80, 50), (50, 70), (5, 40) })
        {
            Assert.Equal(fromBuilt[x, y], fromLoaded[x, y]);
        }
    }

    /// <summary>Proves that loading reports what the model does not carry as diagnostics and never fails for it.</summary>
    [Fact]
    public void SvgDocument_Parse_ReportsDroppedContentAsDiagnostics()
    {
        // Arrange: an unknown element, a foreignObject, and an attribute of another namespace
        const string Text =
            "<svg xmlns='http://www.w3.org/2000/svg' xmlns:x='urn:x' width='10' height='10' x:flag='1'>" +
            "<unknown/><foreignObject><p>hi</p></foreignObject><rect id='r' width='5' height='5'/></svg>";

        // Act
        var document = SvgDocument.Parse(Text);

        // Assert: the rect is loaded, the rest is reported with stable codes and lines
        Assert.IsType<SvgRect>(document.Find("r"));
        var codes = document.Diagnostics.Items.Select(item => item.Code).ToList();
        Assert.Contains("svg-unknown-element", codes);
        Assert.Contains("svg-unsupported-element", codes);
        Assert.All(document.Diagnostics.Items, item => Assert.True(item.Line > 0));
        Assert.Contains(document.Diagnostics.DroppedAttributes, group => group.Namespace == "urn:x");
    }

    /// <summary>Proves that a document that is not well-formed fails the load with an <see cref="InvalidDataException"/>.</summary>
    [Fact]
    public void SvgDocument_Parse_MalformedDocument_Throws()
    {
        // Act / Assert
        Assert.Throws<InvalidDataException>(() => SvgDocument.Parse("<svg xmlns='http://www.w3.org/2000/svg'><g></svg>"));
        Assert.Throws<InvalidDataException>(() => SvgDocument.Parse("<html/>"));
    }

    /// <summary>Proves that nodes are immutable values: a copy changes only the copy, and equal content is equal.</summary>
    [Fact]
    public void SvgNode_With_LeavesTheOriginalUnchanged_AndEqualContentIsEqual()
    {
        // Arrange
        var rect = SvgFactory.Rect(1, 2, 3, 4, SvgFactory.Style(fill: SvgPaint.FromColor(Red)));
        var same = SvgFactory.Rect(1, 2, 3, 4, SvgFactory.Style(fill: SvgPaint.FromColor(Red)));

        // Act
        var moved = rect with { X = 10 };

        // Assert
        Assert.Equal(rect, same);
        Assert.Equal(rect.GetHashCode(), same.GetHashCode());
        Assert.NotEqual(rect, moved);
        Assert.Equal(1f, rect.X.Value);
        Assert.Equal(10f, moved.X.Value);
        Assert.Equal(rect.Style, moved.Style);
    }

    /// <summary>Proves that lists compare by content and that a list the caller keeps cannot change a node.</summary>
    [Fact]
    public void SvgContainer_Children_CompareByContentAndAreCopiedFromTheCaller()
    {
        // Arrange
        var list = new List<SvgNode> { SvgFactory.Circle(0, 0, 1) };
        var group = new SvgGroup { Children = list };
        var equal = new SvgGroup { Children = [SvgFactory.Circle(0, 0, 1)] };

        // Act: the caller keeps using its list
        list.Add(SvgFactory.Circle(5, 5, 1));

        // Assert
        Assert.Single(group.Children);
        Assert.Equal(equal, group);
        Assert.NotEqual(equal, group with { Children = [SvgFactory.Circle(0, 0, 2)] });
    }

    /// <summary>Proves that the style is a flat record of specified values with the CSS-wide keywords.</summary>
    [Fact]
    public void SvgStyle_Values_KeepTheKindOfTheSpecifiedValue()
    {
        // Arrange
        var style = new SvgStyle
        {
            Fill = SvgValue<SvgPaint>.Inherit,
            StrokeWidth = SvgLength.User(2),
            Opacity = 0.5f,
            FontFamily = new[] { "Arial", "sans-serif" },
            FontSize = SvgFontSize.FromKeyword(SvgFontSizeKeyword.Large),
        };

        // Act
        var reloaded = SvgDocument.Parse(SvgFactory.Document(10, 10, SvgFactory.Rect(0, 0, 1, 1, style)).ToSvgString());
        var loaded = Assert.IsType<SvgRect>(Assert.Single(reloaded.Root.Children)).Style;

        // Assert: nothing specified stays unspecified, and a keyword stays a keyword
        Assert.Equal(SvgValueKind.Inherit, loaded.Fill.Kind);
        Assert.Equal(SvgValueKind.Unspecified, loaded.Stroke.Kind);
        Assert.Equal(2f, loaded.StrokeWidth.Value.Value);
        Assert.Equal(0.5f, loaded.Opacity.Value);
        Assert.Equal(["Arial", "sans-serif"], loaded.FontFamily.Value!);
        Assert.Equal(SvgFontSizeKeyword.Large, loaded.FontSize.Value.Keyword);
        Assert.Equal(style, loaded);
    }

    /// <summary>Proves that a transform built with the factory is written and read back as the same matrix.</summary>
    [Fact]
    public void SvgElement_Transform_RoundTripsAsTheSameMatrix()
    {
        // Arrange
        var matrix = SvgFactory.Rotate(30, 10, 10) * SvgFactory.Translate(5, 6);
        var document = SvgFactory.Document(50, 50, SvgFactory.Group(SvgFactory.Circle(0, 0, 1)) with { Transform = matrix });

        // Act
        var reloaded = SvgDocument.Parse(document.ToSvgString());
        var group = Assert.IsType<SvgGroup>(Assert.Single(reloaded.Root.Children));

        // Assert: the matrix survives to within the precision of the text
        Assert.NotNull(group.Transform);
        Assert.Equal(matrix.M11, group.Transform.Value.M11, 5f);
        Assert.Equal(matrix.M31, group.Transform.Value.M31, 4f);
        Assert.Equal(matrix.M32, group.Transform.Value.M32, 4f);
        Assert.Equal(Vector2.Transform(Vector2.One, matrix).X, Vector2.Transform(Vector2.One, group.Transform.Value).X, 3f);
    }

    /// <summary>Proves that a deferred geometry error of a loaded document fails the render, not the load.</summary>
    [Fact]
    public void SvgDocument_Render_MalformedGeometryOfALoadedDocument_ThrowsWhenDrawn()
    {
        // Arrange: the load succeeds (the error is deferred to the node)
        var document = SvgDocument.Parse(
            "<svg xmlns='http://www.w3.org/2000/svg' width='10' height='10'><rect width='5' height='bogus'/></svg>");

        // Act / Assert
        Assert.Contains(document.Diagnostics.Items, item => item.Code == "svg-deferred-error");
        Assert.Throws<InvalidDataException>(() => document.Render(10, 10));
    }

    /// <summary>The root start tag that wraps the budget documents.</summary>
    private const string Open = "<svg xmlns='http://www.w3.org/2000/svg' width='10' height='10'>";

    /// <summary>Proves that an untrusted text that is over a caller's budget fails deterministically, naming the budget.</summary>
    [Theory]
    [InlineData("elements", "<g/><g/><g/>", 2, 0, 0, 0, 0, 0)]
    [InlineData("nested deeper", "<g><g><g/></g></g>", 0, 3, 0, 0, 0, 0)]
    [InlineData("longer than 20 characters", "<rect width='10' height='10' id='aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa'/>", 0, 0, 20, 0, 0, 0)]
    [InlineData("image data", "<image href='data:image/png;base64,AAAAAAAAAAAAAAAAAAAA'/>", 0, 0, 0, 10, 0, 0)]
    [InlineData("path and polygon data", "<path d='M0 0 L1 1 L2 2 L3 3 L4 4'/>", 0, 0, 0, 0, 3, 0)]
    [InlineData("characters", "<g><g><g><g/></g></g></g>", 0, 0, 0, 0, 0, 40)]
    public void SvgDocument_Parse_OverACallerBudget_FailsNamingTheBudget(
        string budget, string body, int elements, int depth, int attribute, long imageData, long geometry, int characters)
    {
        // Arrange: tighten only the budget under test
        var options = new SvgReadOptions();
        options = elements > 0 ? options with { MaxElements = elements } : options;
        options = depth > 0 ? options with { MaxDepth = depth } : options;
        options = attribute > 0 ? options with { MaxAttributeLength = attribute } : options;
        options = imageData > 0 ? options with { MaxImageDataCharacters = imageData } : options;
        options = geometry > 0 ? options with { MaxGeometryWork = geometry } : options;
        options = characters > 0 ? options with { MaxDocumentCharacters = characters } : options;
        var text = Open + body + "</svg>";

        // Act: the same text is within the default budgets, and fails the same way on every public overload
        var defaults = SvgDocument.Parse(text);
        var fromText = Assert.Throws<InvalidDataException>(() => SvgDocument.Parse(text, options));
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(text));
        var fromStream = Assert.Throws<InvalidDataException>(() => SvgDocument.Load(stream, options));
        var path = Path.Join(Path.GetTempPath(), $"svg-budget-{Guid.NewGuid():N}.svg");
        File.WriteAllText(path, text);
        try
        {
            var fromFile = Assert.Throws<InvalidDataException>(() => SvgDocument.Load(path, options));
            Assert.Equal(fromText.Message, fromFile.Message);
        }
        finally
        {
            File.Delete(path);
        }

        // Assert
        Assert.NotNull(defaults);
        Assert.Contains(budget, fromText.Message);
        Assert.Equal(fromText.Message, fromStream.Message);
    }

    /// <summary>Proves that a budget can only be tightened and that the codec honors the read options of its load options.</summary>
    [Fact]
    public void SvgReadOptions_Budgets_CanOnlyBeTightened_AndTheCodecHonorsThem()
    {
        // Act / Assert: a zero or a budget above the safe ceiling is refused
        Assert.Throws<ArgumentOutOfRangeException>(() => new SvgReadOptions { MaxElements = 0 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new SvgReadOptions { MaxDepth = SvgReadOptions.DefaultMaxDepth + 1 });
        Assert.Equal(SvgReadOptions.DefaultMaxElements, SvgReadOptions.Default.MaxElements);

        // Assert: the codec reads with the same budgets
        var text = Open + "<g/><g/><g/></svg>";
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(text));
        var load = new SvgLoadOptions { ReadOptions = new SvgReadOptions { MaxElements = 2 } };
        Assert.Throws<InvalidDataException>(() => SvgCodec.LoadWithFontFaces(stream, 10, 10, null, load));
    }

    /// <summary>Proves that concurrent sharing of many distinct styles never grows a cache past its capacity (a private cache, never the global one).</summary>
    [Fact]
    public void SvgStyleShareCache_Share_ConcurrentDistinctStyles_NeverExceedTheCapacity()
    {
        // Arrange: a small private cache and far more distinct styles than it holds
        var cache = new SvgStyleShareCache(64);
        const int Total = 64 * 64;

        // Act: many threads share distinct styles at once; each result is still an equal style
        Parallel.For(
            0,
            Total,
            new ParallelOptions { MaxDegreeOfParallelism = 16 },
            index =>
            {
                var style = new SvgStyle { Opacity = SvgValue<float>.Of(1f / (index + 2)) };
                Assert.Equal(style, cache.Share(style));
            });

        // Assert: the bound holds however the calls interleaved, and is reached because there were more styles than room
        Assert.Equal(64, cache.Count);
    }

    /// <summary>Proves that a private cache shares equal styles, returns a style unshared when full, and rejects a bad capacity.</summary>
    [Fact]
    public void SvgStyleShareCache_Share_EqualStyles_ShareOneInstance_AndAFullCacheReturnsTheGivenStyle()
    {
        // Arrange
        var cache = new SvgStyleShareCache(2);
        var first = new SvgStyle { Fill = SvgPaint.FromColor(new Rgba32(1, 2, 3, 255)) };
        var second = new SvgStyle { Fill = SvgPaint.FromColor(new Rgba32(1, 2, 3, 255)) };
        var other = new SvgStyle { Fill = SvgPaint.FromColor(new Rgba32(4, 5, 6, 255)) };
        var extra = new SvgStyle { Fill = SvgPaint.FromColor(new Rgba32(7, 8, 9, 255)) };

        // Act
        var a = cache.Share(first);
        var b = cache.Share(second);
        cache.Share(other);
        var unshared = cache.Share(extra);

        // Assert: equal styles share one instance, the empty style is the singleton, and a full cache returns the given style
        Assert.Same(a, b);
        Assert.Same(SvgStyle.Empty, cache.Share(new SvgStyle()));
        Assert.Equal(2, cache.Count);
        Assert.Same(extra, unshared);
        Assert.Same(a, cache.Share(first));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SvgStyleShareCache(0));
    }

    /// <summary>Proves that the public sharing helper returns an equal style, whatever the fill level of the process-wide cache.</summary>
    [Fact]
    public void SvgFactory_Share_EqualStyles_ShareOneInstance()
    {
        // Arrange
        var first = new SvgStyle { Fill = SvgPaint.FromColor(new Rgba32(1, 2, 3, 255)) };

        // Act: the instance returned may be the given one when the process-wide cache is full, so only equality is asserted
        var shared = SvgFactory.Share(first);

        // Assert
        Assert.Equal(first, shared);
        Assert.Same(shared, SvgFactory.Share(shared));
        Assert.Same(SvgStyle.Empty, SvgFactory.Share(new SvgStyle()));
        Assert.Throws<ArgumentNullException>(() => SvgFactory.Share(null!));
    }
}
