using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.Serialization;

namespace DemaConsulting.CanvasNet.Svg.Tests.Model;

/// <summary>
///     Unit tests for the public entry points of the SvgDocumentModel unit: the factory and path builder that build a
///     document, the load and save members, the render members, and the traversal.
/// </summary>
public class SvgDocumentApiTests
{
    /// <summary>The solid red used to check the rendered pixels.</summary>
    private static readonly Rgba32 Red = new(255, 0, 0, 255);

    /// <summary>The empty pixel of a surface nothing was drawn on.</summary>
    private static readonly Rgba32 Clear = new(0, 0, 0, 0);

    /// <summary>Builds a document that uses each kind of helper once.</summary>
    /// <returns>The document, 100 by 50 user units.</returns>
    private static SvgDocument Sample() => SvgFactory.Document(
        100,
        50,
        SvgFactory.Rect(5, 5, 40, 20, SvgFactory.Style(fill: SvgPaint.Parse("#336699"), stroke: SvgPaint.None, strokeWidth: 2), rx: 3),
        SvgFactory.Group(
            SvgFactory.Circle(70, 25, 10),
            SvgFactory.Path(new SvgPathBuilder().MoveTo(0, 0).LineTo(10, 10).Close().Build())) with
        {
            Transform = SvgFactory.Translate(5, 5),
        },
        SvgFactory.Text("Hi", 10, 40, SvgFactory.Style(fontFamily: "Sans", fontSize: 12, textAnchor: SvgTextAnchor.Middle)));

    /// <summary>Proves that the document helper sizes the root and fits its viewBox to the size.</summary>
    [Fact]
    public void SvgFactory_Document_SizesRootAndViewBox()
    {
        // Act
        var document = SvgFactory.Document(200, 100, SvgFactory.Group());

        // Assert
        Assert.Equal(new SvgLength(200), document.Root.Width);
        Assert.Equal(new SvgLength(100), document.Root.Height);
        Assert.Equal(new SvgViewBox(0, 0, 200, 100), document.Root.ViewBox);
        Assert.IsType<SvgGroup>(Assert.Single(document.Root.Children));
    }

    /// <summary>Proves that a style specifies only the properties it is given, narrowing the numbers once.</summary>
    [Fact]
    public void SvgFactory_Style_SpecifiesOnlyGivenProperties()
    {
        // Act
        var style = SvgFactory.Style(
            fill: SvgPaint.None,
            strokeWidth: 1.5,
            opacity: 0.5,
            fontFamily: "Helvetica, 'Times New Roman'",
            fontWeight: 700,
            strokeDashArray: [4, 2],
            markerEnd: "arrow");

        // Assert
        Assert.Equal(SvgPaint.None, style.Fill.Value);
        Assert.Equal(new SvgLength(1.5f), style.StrokeWidth.Value);
        Assert.Equal(0.5f, style.Opacity.Value);
        Assert.Equal(["Helvetica", "Times New Roman"], style.FontFamily.Value);
        Assert.Equal(SvgFontWeight.Bold, style.FontWeight.Value);
        Assert.Equal([new SvgLength(4), new SvgLength(2)], style.StrokeDashArray.Value);
        Assert.Equal(new SvgRef<SvgMarker>("arrow"), style.MarkerEnd.Value);
        Assert.False(style.Stroke.IsSpecified);
        Assert.False(style.FontSize.IsSpecified);
        Assert.False(style.MarkerStart.IsSpecified);
        Assert.Equal(SvgStyle.Empty, SvgFactory.Style());
    }

    /// <summary>Proves that the transform helpers compose like the SVG transform list they stand for.</summary>
    [Fact]
    public void SvgFactory_Transforms_ComposeLikeTheSvgTransformList()
    {
        // Arrange: the list "translate(10 5) rotate(30 4 2) scale(2 3)", read by the loader
        var loaded = SvgDocument.Parse("<svg xmlns='http://www.w3.org/2000/svg'><g transform='translate(10 5) rotate(30 4 2) scale(2 3)'/></svg>");
        var expected = Assert.IsType<SvgGroup>(Assert.Single(loaded.Root.Children)).Transform!.Value;

        // Act: the first function of the list is the outermost, so it is applied last
        var built = SvgFactory.Scale(2, 3) * SvgFactory.Rotate(30, 4, 2) * SvgFactory.Translate(10, 5);

        // Assert
        Assert.Equal(expected.M11, built.M11, 4);
        Assert.Equal(expected.M12, built.M12, 4);
        Assert.Equal(expected.M21, built.M21, 4);
        Assert.Equal(expected.M22, built.M22, 4);
        Assert.Equal(expected.M31, built.M31, 4);
        Assert.Equal(expected.M32, built.M32, 4);
    }

    /// <summary>Proves that a number converts to a length in user units.</summary>
    [Fact]
    public void SvgLength_ImplicitConversion_FromDouble_IsUserUnits()
    {
        // Act
        var rect = new SvgRect { Width = 200, Rx = 2.5 };

        // Assert
        Assert.Equal(new SvgLength(200f, SvgUnit.None), rect.Width);
        Assert.Equal(new SvgLength(2.5f), rect.Rx);
        Assert.Null(rect.Ry);
    }

    /// <summary>Proves that paint text parses to the paint kinds and that an invalid text does not.</summary>
    [Fact]
    public void SvgPaint_Parse_ReadsEachKindOfPaint()
    {
        // Act / Assert
        Assert.Equal(SvgPaint.None, SvgPaint.Parse("none"));
        Assert.Equal(SvgPaint.CurrentColor, SvgPaint.Parse("currentColor"));
        Assert.Equal(SvgPaint.FromColor(Red), SvgPaint.Parse("#ff0000"));
        Assert.Equal(SvgPaint.FromServer("g", SvgPaint.None), SvgPaint.Parse("url(#g) none"));
        Assert.False(SvgPaint.TryParse("not a paint", out _));
        Assert.False(SvgPaint.TryParse(null, out _));
        Assert.Throws<FormatException>(() => SvgPaint.Parse("not a paint"));
        Assert.Throws<ArgumentNullException>(() => SvgPaint.Parse(null!));
    }

    /// <summary>Proves that the path builder writes each command, absolute or relative, and resolves to geometry.</summary>
    [Fact]
    public void SvgPathBuilder_Build_KeepsTheCommandsAsWritten()
    {
        // Act
        var data = new SvgPathBuilder()
            .MoveTo(1, 2)
            .LineTo(3, 4, relative: true)
            .HorizontalLineTo(5)
            .VerticalLineTo(6)
            .CurveTo(1, 1, 2, 2, 3, 3)
            .SmoothCurveTo(2, 2, 3, 3)
            .QuadraticCurveTo(1, 1, 2, 2)
            .SmoothQuadraticCurveTo(3, 3)
            .ArcTo(5, 5, 0, true, false, 9, 9)
            .Close()
            .Build();

        // Assert
        Assert.Equal("M1 2 l3 4 H5 V6 C1 1 2 2 3 3 S2 2 3 3 Q1 1 2 2 T3 3 A5 5 0 1 0 9 9 Z", data.ToString());
        Assert.Equal(data, SvgPathData.Parse(data.ToString()));
        Assert.Single(data.ToPath().Subpaths);
    }

    /// <summary>Proves that a built document survives a write and a read, as text, as a stream, and as a file.</summary>
    [Fact]
    public void SvgDocument_SaveAndLoad_RoundTripsTextStreamAndFile()
    {
        // Arrange
        var document = Sample();
        var path = System.IO.Path.GetTempFileName();

        try
        {
            // Act
            var text = document.ToSvgString();
            using var stream = new MemoryStream();
            document.Save(stream, new SvgWriterOptions { Indent = true });
            stream.Position = 0;
            document.Save(path);

            // Assert
            Assert.Equal(document, SvgDocument.Parse(text));
            Assert.Equal(document, SvgDocument.Load(stream));
            Assert.Equal(document, SvgDocument.Load(path));
            Assert.Equal((byte)'<', File.ReadAllBytes(path)[0]);
            Assert.Equal(text, File.ReadAllText(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Proves that the load members reject a missing argument and a malformed document.</summary>
    [Fact]
    public void SvgDocument_Load_InvalidInput_Throws()
    {
        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => SvgDocument.Parse(null!));
        Assert.Throws<ArgumentNullException>(() => SvgDocument.Load((Stream)null!));
        Assert.Throws<ArgumentNullException>(() => SvgDocument.Load((string)null!));
        Assert.Throws<ArgumentException>(() => SvgDocument.Load(" "));
        Assert.Throws<ArgumentNullException>(() => Sample().Save((string)null!));
        Assert.Throws<ArgumentException>(() => Sample().Save(string.Empty));
        Assert.Throws<InvalidDataException>(() => SvgDocument.Parse("<svg"));
        Assert.Throws<InvalidDataException>(() => SvgDocument.Parse("<html/>"));
    }

    /// <summary>Proves that a built document renders, fitted to the surface, without going through text.</summary>
    [Fact]
    public void SvgDocument_Render_DrawsTheDocumentFittedToTheSurface()
    {
        // Arrange: a red square on the left half of a 20 by 10 document
        var document = SvgFactory.Document(20, 10, SvgFactory.Rect(0, 0, 10, 10, SvgFactory.Style(fill: SvgPaint.FromColor(Red))));

        // Act
        using var surface = document.Render(40, 20);

        // Assert
        Assert.Equal(Red, surface[10, 10]);
        Assert.Equal(Clear, surface[30, 10]);
    }

    /// <summary>Proves that drawing onto a surface keeps the pixels the document does not cover.</summary>
    [Fact]
    public void SvgDocument_RenderOnto_KeepsExistingPixelsUnderTheDrawing()
    {
        // Arrange
        var blue = new Rgba32(0, 0, 255, 255);
        var document = SvgFactory.Document(20, 10, SvgFactory.Rect(0, 0, 10, 10, SvgFactory.Style(fill: SvgPaint.FromColor(Red))));
        using var surface = new Surface(40, 20);
        surface.Clear(blue);

        // Act
        document.RenderOnto(surface);

        // Assert
        Assert.Equal(Red, surface[10, 10]);
        Assert.Equal(blue, surface[30, 10]);
        Assert.Throws<ArgumentNullException>(() => document.RenderOnto(null!));
    }

    /// <summary>Proves that an invalid size is rejected before anything is drawn.</summary>
    [Fact]
    public void SvgDocument_Render_InvalidSize_Throws()
    {
        // Act / Assert
        Assert.Throws<ArgumentOutOfRangeException>(() => Sample().Render(0, 10));
        Assert.Throws<ArgumentOutOfRangeException>(() => Sample().Render(10, -1));
    }

    /// <summary>Proves that the traversal visits the root first and each parent before its children, in document order.</summary>
    [Fact]
    public void SvgDocument_Descendants_VisitsInDocumentOrder_AndFindsParents()
    {
        // Arrange
        var document = Sample();

        // Act
        var kinds = document.Descendants().Select(node => node.GetType().Name).ToList();
        var circle = document.Descendants().OfType<SvgCircle>().Single();
        var run = document.Descendants().OfType<SvgTextRun>().Single();

        // Assert
        Assert.Equal(["SvgRoot", "SvgRect", "SvgGroup", "SvgCircle", "SvgPath", "SvgText", "SvgTextRun"], kinds);
        Assert.IsType<SvgGroup>(document.ParentOf(circle));
        Assert.IsType<SvgText>(document.ParentOf(run));
        Assert.Same(document.Root, document.Root.DescendantsAndSelf().First());
    }

    /// <summary>Proves that a deep tree is walked without recursion.</summary>
    [Fact]
    public void SvgNode_DescendantsAndSelf_DeepTree_DoesNotOverflowTheStack()
    {
        // Arrange: 20,000 nested groups, far deeper than a recursive walk survives
        SvgNode node = new SvgRect();
        for (var i = 0; i < 20_000; i++)
        {
            node = new SvgGroup { Children = [node] };
        }

        // Act / Assert
        Assert.Equal(20_001, node.DescendantsAndSelf().Count());
    }

    /// <summary>Proves that a style pool hands out one instance for equal styles.</summary>
    [Fact]
    public void SvgStylePool_Intern_EqualStyles_ShareOneInstance()
    {
        // Arrange
        var pool = new SvgStylePool();

        // Act
        var first = pool.Intern(SvgFactory.Style(opacity: 0.5));
        var second = pool.Intern(SvgFactory.Style(opacity: 0.5));

        // Assert
        Assert.Same(first, second);
        Assert.Equal(1, pool.Count);
        Assert.Same(SvgStyle.Empty, pool.Intern(SvgFactory.Style()));
    }
}
