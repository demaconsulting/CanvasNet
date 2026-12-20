using System.IO.Compression;
using System.Linq;
using System.Text;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.ImageSources;

namespace DemaConsulting.CanvasNet.Pptx.Tests;

/// <summary>
///     Element-containment tests (issue #305) for
///     <see cref="PptxDocument.Render(int, int, int, PptxRenderOptions?)"/>: an element that cannot be
///     drawn is skipped atomically and reported, while cancellation, resource limits, and
///     programming errors still propagate; strict mode throws instead.
/// </summary>
public partial class PptxRenderTests
{
    /// <summary>Renders at 90x60 pixels, so one pixel is 101,600 EMU and each third of the slide is 30 pixels wide.</summary>
    private const int ContainmentWidth = 90;

    /// <summary>The render height that goes with <see cref="ContainmentWidth"/>.</summary>
    private const int ContainmentHeight = 60;

    /// <summary>Builds a full-height <c>&lt;p:sp&gt;</c> from <paramref name="x"/> to <c>x + cx</c> EMU with a solid fill.</summary>
    private static string ColumnShapeXml(
        int id, string name, int x, int cx, string hexColor, string preset = "rect", string lineXml = "") =>
        $"""
        <p:sp>
          <p:nvSpPr><p:cNvPr id="{id}" name="{name}"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>
          <p:spPr>
            <a:xfrm><a:off x="{x}" y="0"/><a:ext cx="{cx}" cy="6858000"/></a:xfrm>
            <a:prstGeom prst="{preset}"><a:avLst/></a:prstGeom>
            <a:solidFill><a:srgbClr val="{hexColor}"/></a:solidFill>
            {(lineXml.Length > 0 ? lineXml : "<a:ln><a:noFill/></a:ln>")}
          </p:spPr>
        </p:sp>
        """;

    /// <summary>A line whose fill is a radial gradient, which this package does not implement.</summary>
    private const string RadialGradientLineXml =
        """
        <a:ln w="1270000">
          <a:gradFill>
            <a:gsLst><a:gs pos="0"><a:srgbClr val="FF0000"/></a:gs><a:gs pos="100000"><a:srgbClr val="0000FF"/></a:gs></a:gsLst>
            <a:path path="circle"><a:fillToRect l="50000" t="50000" r="50000" b="50000"/></a:path>
          </a:gradFill>
        </a:ln>
        """;

    /// <summary>Asserts every pixel of the column from <paramref name="firstPixel"/> to <paramref name="lastPixel"/> is the background.</summary>
    private static void AssertColumnUntouched(Surface surface, int firstPixel, int lastPixel)
    {
        for (var x = firstPixel; x <= lastPixel; x++)
        {
            for (var y = 0; y < surface.Height; y++)
            {
                Assert.Equal(White, surface[x, y]);
            }
        }
    }

    /// <summary>
    ///     Proves an unsupported preset skips only that shape: the shapes before and after it render,
    ///     the skip is reported with its ID, name, kind, feature, source, and frame, and the
    ///     surface has no pixel of the skipped shape.
    /// </summary>
    [Fact]
    public void Render_UnsupportedPresetBetweenOtherShapes_SkipsOnlyThatShapeAndReportsIt()
    {
        // Arrange: a red, an unsupported "sun" (green, would cover the middle third), and a blue column
        var shapes =
            ColumnShapeXml(2, "Left", 0, 3048000, "FF0000") +
            ColumnShapeXml(7, "Sunny", 3048000, 3048000, "00FF00", preset: "sun") +
            ColumnShapeXml(4, "Right", 6096000, 3048000, "0000FF");
        using var stream = BuildRenderPackage(shapes);
        using var document = PptxDocument.Open(stream);
        var skipped = new List<PptxSkippedElement>();

        // Act
        using var surface = document.Render(0, ContainmentWidth, ContainmentHeight, new PptxRenderOptions { OnElementSkipped = skipped.Add });

        // Assert: the others are drawn, and nothing of the skipped shape is
        Assert.Equal(Red, surface[10, 30]);
        Assert.Equal(Blue, surface[80, 30]);
        AssertColumnUntouched(surface, 31, 58);
        var report = Assert.Single(skipped);
        Assert.Equal(
            (0, 7, "Sunny", PptxElementKind.Shape, PptxSourcePart.Slide, "pptx-preset-geometry"),
            (report.SlideIndex, report.ShapeId, report.Name, report.Kind, report.Source, report.Feature));
        Assert.IsType<PptxUnsupportedFeatureException>(report.Exception);
        var frame = Assert.NotNull(report.Frame);
        Assert.InRange(frame.X, 3047990, 3048010);
        Assert.InRange(frame.Y, -10, 10);
        Assert.InRange(frame.Width, 3047990, 3048010);
        Assert.InRange(frame.Height, 6857990, 6858010);
    }

    /// <summary>
    ///     Proves containment is atomic: a shape whose fill resolves but whose outline fails (a radial
    ///     gradient) leaves no pixel of its already-resolvable fill behind.
    /// </summary>
    [Fact]
    public void Render_ShapeWhoseOutlineFailsAfterItsFillResolved_DrawsNothingOfThatShape()
    {
        var shapes =
            ColumnShapeXml(2, "Left", 0, 3048000, "FF0000") +
            ColumnShapeXml(3, "Broken", 3048000, 3048000, "00FF00", lineXml: RadialGradientLineXml);
        using var stream = BuildRenderPackage(shapes);
        using var document = PptxDocument.Open(stream);
        var skipped = new List<PptxSkippedElement>();

        using var surface = document.Render(0, ContainmentWidth, ContainmentHeight, new PptxRenderOptions { OnElementSkipped = skipped.Add });

        Assert.Equal(Red, surface[10, 30]);
        AssertColumnUntouched(surface, 31, 89);
        Assert.Equal("pptx-gradient-path", Assert.Single(skipped).Feature);
    }

    /// <summary>Proves a radial gradient fill is contained: the shape is skipped and reported, the rest renders.</summary>
    [Fact]
    public void Render_RadialGradientFill_IsContainedAndReported()
    {
        const string radialFillShape =
            """
            <p:sp>
              <p:nvSpPr><p:cNvPr id="5" name="Radial"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>
              <p:spPr>
                <a:xfrm><a:off x="3048000" y="0"/><a:ext cx="3048000" cy="6858000"/></a:xfrm>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
                <a:gradFill>
                  <a:gsLst><a:gs pos="0"><a:srgbClr val="FF0000"/></a:gs><a:gs pos="100000"><a:srgbClr val="0000FF"/></a:gs></a:gsLst>
                  <a:path path="circle"><a:fillToRect l="50000" t="50000" r="50000" b="50000"/></a:path>
                </a:gradFill>
              </p:spPr>
            </p:sp>
            """;
        using var stream = BuildRenderPackage(ColumnShapeXml(2, "Left", 0, 3048000, "FF0000") + radialFillShape);
        using var document = PptxDocument.Open(stream);
        var skipped = new List<PptxSkippedElement>();

        using var surface = document.Render(0, ContainmentWidth, ContainmentHeight, new PptxRenderOptions { OnElementSkipped = skipped.Add });

        Assert.Equal(Red, surface[10, 30]);
        AssertColumnUntouched(surface, 31, 89);
        var report = Assert.Single(skipped);
        Assert.Equal(("Radial", "pptx-gradient-path"), (report.Name, report.Feature));
    }

    /// <summary>Proves a <c>gradFill</c> with no <c>gsLst</c> is malformed data, contained with the invalid-data code.</summary>
    [Fact]
    public void Render_GradientFillWithoutStops_IsContainedAsInvalidData()
    {
        const string brokenFillShape =
            """
            <p:sp>
              <p:nvSpPr><p:cNvPr id="5" name="NoStops"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>
              <p:spPr>
                <a:xfrm><a:off x="3048000" y="0"/><a:ext cx="3048000" cy="6858000"/></a:xfrm>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
                <a:gradFill><a:lin ang="0"/></a:gradFill>
              </p:spPr>
            </p:sp>
            """;
        using var stream = BuildRenderPackage(ColumnShapeXml(2, "Left", 0, 3048000, "FF0000") + brokenFillShape);
        using var document = PptxDocument.Open(stream);
        var skipped = new List<PptxSkippedElement>();

        using var surface = document.Render(0, ContainmentWidth, ContainmentHeight, new PptxRenderOptions { OnElementSkipped = skipped.Add });

        Assert.Equal(Red, surface[10, 30]);
        var report = Assert.Single(skipped);
        Assert.Equal("pptx-invalid-data", report.Feature);
        Assert.IsType<InvalidDataException>(report.Exception);
    }

    /// <summary>Proves strict mode throws the first element's exception, and reports nothing.</summary>
    [Fact]
    public void Render_UnsupportedPresetInStrictMode_Throws()
    {
        using var stream = BuildRenderPackage(
            ColumnShapeXml(2, "Left", 0, 3048000, "FF0000") + ColumnShapeXml(7, "Sunny", 3048000, 3048000, "00FF00", preset: "sun"));
        using var document = PptxDocument.Open(stream);
        var skipped = new List<PptxSkippedElement>();

        var exception = Assert.Throws<PptxUnsupportedFeatureException>(() => document.Render(
            0, ContainmentWidth, ContainmentHeight, new PptxRenderOptions { StrictUnsupportedElements = true, OnElementSkipped = skipped.Add }));

        Assert.Equal("pptx-preset-geometry", exception.Feature);
        Assert.Empty(skipped);
    }

    /// <summary>Proves strict mode is opt-in: the default options are tolerant.</summary>
    [Fact]
    public void PptxRenderOptions_StrictUnsupportedElements_DefaultsToFalse()
    {
        Assert.False(new PptxRenderOptions().StrictUnsupportedElements);
        Assert.False(PptxRenderOptions.Default.StrictUnsupportedElements);
        Assert.Null(PptxRenderOptions.Default.OnElementSkipped);
    }

    /// <summary>Proves an undecodable image is contained: the picture is skipped and reported as malformed data.</summary>
    [Fact]
    public void Render_PictureWithUndecodableImage_IsContainedAndReported()
    {
        var shapes = ColumnShapeXml(2, "Left", 0, 3048000, "FF0000") + MetafilePictureXml(3048000, 0, 3048000, 6858000);
        using var stream = BuildRenderPackage(shapes, media: ("png", "image/png", [1, 2, 3, 4]));
        using var document = PptxDocument.Open(stream);
        var skipped = new List<PptxSkippedElement>();

        using var surface = document.Render(0, ContainmentWidth, ContainmentHeight, new PptxRenderOptions { OnElementSkipped = skipped.Add });

        Assert.Equal(Red, surface[10, 30]);
        AssertColumnUntouched(surface, 31, 89);
        var report = Assert.Single(skipped);
        Assert.Equal((PptxElementKind.Picture, "Pic"), (report.Kind, report.Name));
        Assert.Equal("pptx-invalid-data", report.Feature);
    }

    /// <summary>Proves a linked (not embedded) blip is contained with its own feature code.</summary>
    [Fact]
    public void Render_PictureWithLinkedBlip_IsContainedAndReported()
    {
        const string linkedPicture =
            """
            <p:pic>
              <p:nvPicPr><p:cNvPr id="9" name="Linked"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr>
              <p:blipFill><a:blip r:link="rId9"/></p:blipFill>
              <p:spPr>
                <a:xfrm><a:off x="3048000" y="0"/><a:ext cx="3048000" cy="6858000"/></a:xfrm>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
              </p:spPr>
            </p:pic>
            """;
        using var stream = BuildRenderPackage(ColumnShapeXml(2, "Left", 0, 3048000, "FF0000") + linkedPicture);
        using var document = PptxDocument.Open(stream);
        var skipped = new List<PptxSkippedElement>();

        using var surface = document.Render(0, ContainmentWidth, ContainmentHeight, new PptxRenderOptions { OnElementSkipped = skipped.Add });

        Assert.Equal(Red, surface[10, 30]);
        Assert.Equal("pptx-image-link", Assert.Single(skipped).Feature);
    }

    /// <summary>Proves a picture whose <c>blipFill</c> has no <c>blip</c> is contained as malformed data.</summary>
    [Fact]
    public void Render_PictureWithoutBlip_IsContainedAndReported()
    {
        const string noBlipPicture =
            """
            <p:pic>
              <p:nvPicPr><p:cNvPr id="9" name="NoBlip"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr>
              <p:blipFill/>
              <p:spPr>
                <a:xfrm><a:off x="3048000" y="0"/><a:ext cx="3048000" cy="6858000"/></a:xfrm>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
              </p:spPr>
            </p:pic>
            """;
        using var stream = BuildRenderPackage(ColumnShapeXml(2, "Left", 0, 3048000, "FF0000") + noBlipPicture);
        using var document = PptxDocument.Open(stream);
        var skipped = new List<PptxSkippedElement>();

        using var surface = document.Render(0, ContainmentWidth, ContainmentHeight, new PptxRenderOptions { OnElementSkipped = skipped.Add });

        Assert.Equal(Red, surface[10, 30]);
        Assert.Equal("pptx-invalid-data", Assert.Single(skipped).Feature);
    }

    /// <summary>
    ///     Proves a failing child of a group skips only that child: its siblings in the group render
    ///     at their group-transformed place, and the report carries the child's frame in slide
    ///     coordinates (through the group's offset and 2x scale).
    /// </summary>
    [Fact]
    public void Render_GroupChildFails_SkipsOnlyThatChildAndReportsItsSlideFrame()
    {
        // Group child space is half the size of slide space (chExt is half of ext): everything is drawn at 2x.
        const string group =
            """
            <p:grpSp>
              <p:nvGrpSpPr><p:cNvPr id="20" name="Group"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>
              <p:grpSpPr>
                <a:xfrm>
                  <a:off x="1000000" y="0"/><a:ext cx="4000000" cy="2000000"/>
                  <a:chOff x="0" y="0"/><a:chExt cx="2000000" cy="1000000"/>
                </a:xfrm>
              </p:grpSpPr>
              <p:sp>
                <p:nvSpPr><p:cNvPr id="21" name="Red"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>
                <p:spPr>
                  <a:xfrm><a:off x="0" y="0"/><a:ext cx="1000000" cy="1000000"/></a:xfrm>
                  <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
                  <a:solidFill><a:srgbClr val="FF0000"/></a:solidFill>
                </p:spPr>
              </p:sp>
              <p:sp>
                <p:nvSpPr><p:cNvPr id="22" name="Sun"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>
                <p:spPr>
                  <a:xfrm><a:off x="1000000" y="0"/><a:ext cx="500000" cy="500000"/></a:xfrm>
                  <a:prstGeom prst="sun"><a:avLst/></a:prstGeom>
                  <a:solidFill><a:srgbClr val="00FF00"/></a:solidFill>
                </p:spPr>
              </p:sp>
              <p:sp>
                <p:nvSpPr><p:cNvPr id="23" name="Blue"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>
                <p:spPr>
                  <a:xfrm><a:off x="1500000" y="500000"/><a:ext cx="500000" cy="500000"/></a:xfrm>
                  <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
                  <a:solidFill><a:srgbClr val="0000FF"/></a:solidFill>
                </p:spPr>
              </p:sp>
            </p:grpSp>
            """;
        using var stream = BuildRenderPackage(group);
        using var document = PptxDocument.Open(stream);
        var skipped = new List<PptxSkippedElement>();

        using var surface = document.Render(0, ContainmentWidth, ContainmentHeight, new PptxRenderOptions { OnElementSkipped = skipped.Add });

        // Slide space: Red 1,000,000..3,000,000 x 0..2,000,000; Sun 3,000,000..4,000,000 x 0..1,000,000; Blue 4,000,000..5,000,000 x 1,000,000..2,000,000
        Assert.Equal(Red, surface[19, 9]);
        Assert.Equal(Blue, surface[44, 15]);
        Assert.Equal(White, surface[34, 5]);
        var report = Assert.Single(skipped);
        Assert.Equal((22, "Sun", PptxElementKind.Shape), (report.ShapeId, report.Name, report.Kind));
        var frame = Assert.NotNull(report.Frame);
        Assert.InRange(frame.X, 2999990, 3000010);
        Assert.InRange(frame.Width, 999990, 1000010);
        Assert.InRange(frame.Height, 999990, 1000010);
    }

    /// <summary>
    ///     Proves a master's unsupported graphic frame is reported with <see cref="PptxSourcePart.Master"/>
    ///     (and its ID, name, and frame) on each render, while a master placeholder that would fail is
    ///     never drawn and so never reported; strict mode throws for the graphic frame.
    /// </summary>
    [Fact]
    public void Render_MasterGraphicFrameAndPlaceholder_ReportsOnlyTheDrawnElementWithMasterSource()
    {
        const string masterShapeTreeXml =
            """
            <p:graphicFrame>
              <p:nvGraphicFramePr><p:cNvPr id="3" name="MasterDiagram"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>
              <p:xfrm><a:off x="0" y="0"/><a:ext cx="1000000" cy="1000000"/></p:xfrm>
              <a:graphic><a:graphicData uri="http://schemas.openxmlformats.org/drawingml/2006/diagram"/></a:graphic>
            </p:graphicFrame>
            <p:sp>
              <p:nvSpPr><p:cNvPr id="4" name="MasterTitle"/><p:cNvSpPr/><p:nvPr><p:ph type="title"/></p:nvPr></p:nvSpPr>
              <p:spPr>
                <a:xfrm><a:off x="0" y="0"/><a:ext cx="1000000" cy="1000000"/></a:xfrm>
                <a:prstGeom prst="sun"><a:avLst/></a:prstGeom>
              </p:spPr>
            </p:sp>
            """;
        using var stream = BuildRenderPackage(FullSlideShapeXml("SlideShape", "0000FF"), masterShapeTreeXml: masterShapeTreeXml);
        using var document = PptxDocument.Open(stream);
        var skipped = new List<PptxSkippedElement>();
        var options = new PptxRenderOptions { OnElementSkipped = skipped.Add };

        using var first = document.Render(0, ContainmentWidth, ContainmentHeight, options);
        using var second = document.Render(0, ContainmentWidth, ContainmentHeight, options);

        Assert.Equal(Blue, first[10, 10]);
        Assert.Equal(2, skipped.Count);
        foreach (var report in skipped)
        {
            Assert.Equal(
                (PptxSourcePart.Master, PptxElementKind.GraphicFrame, 3, "MasterDiagram", "pptx-graphic-frame-kind"),
                (report.Source, report.Kind, report.ShapeId, report.Name, report.Feature));
            Assert.Equal(new PptxFrameEmu(0, 0, 1000000, 1000000), report.Frame);
        }

        Assert.Throws<PptxUnsupportedFeatureException>(
            () => document.Render(0, ContainmentWidth, ContainmentHeight, new PptxRenderOptions { StrictUnsupportedElements = true }));
    }

    /// <summary>Proves an unsupported connector preset is skipped and reported in tolerant mode, and throws in strict mode.</summary>
    [Fact]
    public void Render_ConnectorWithUnsupportedPreset_TolerantReportsStrictThrows()
    {
        const string connector =
            """
            <p:cxnSp>
              <p:nvCxnSpPr><p:cNvPr id="8" name="Link"/><p:cNvCxnSpPr/><p:nvPr/></p:nvCxnSpPr>
              <p:spPr>
                <a:xfrm><a:off x="0" y="0"/><a:ext cx="3048000" cy="3048000"/></a:xfrm>
                <a:prstGeom prst="sun"><a:avLst/></a:prstGeom>
                <a:ln w="38100"><a:solidFill><a:srgbClr val="000000"/></a:solidFill></a:ln>
              </p:spPr>
            </p:cxnSp>
            """;
        using var stream = BuildRenderPackage(FullSlideShapeXml("SlideShape", "0000FF") + connector);
        using var document = PptxDocument.Open(stream);
        var skipped = new List<PptxSkippedElement>();

        using var surface = document.Render(0, ContainmentWidth, ContainmentHeight, new PptxRenderOptions { OnElementSkipped = skipped.Add });

        Assert.Equal(Blue, surface[10, 10]);
        var report = Assert.Single(skipped);
        Assert.Equal((PptxElementKind.Connector, "Link"), (report.Kind, report.Name));
        Assert.Throws<PptxUnsupportedFeatureException>(
            () => document.Render(0, ContainmentWidth, ContainmentHeight, new PptxRenderOptions { StrictUnsupportedElements = true }));
    }

    /// <summary>
    ///     Proves a skipped element whose frame cannot be read (a malformed <c>xfrm</c>) is still
    ///     contained and reported, with a <see langword="null"/> frame.
    /// </summary>
    [Fact]
    public void Render_ShapeWithMalformedXfrm_IsContainedWithNullFrame()
    {
        const string malformed =
            """
            <p:sp>
              <p:nvSpPr><p:cNvPr id="6" name="BadXfrm"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>
              <p:spPr>
                <a:xfrm><a:off x="abc" y="0"/><a:ext cx="3048000" cy="6858000"/></a:xfrm>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
              </p:spPr>
            </p:sp>
            """;
        using var stream = BuildRenderPackage(ColumnShapeXml(2, "Left", 0, 3048000, "FF0000") + malformed);
        using var document = PptxDocument.Open(stream);
        var skipped = new List<PptxSkippedElement>();

        using var surface = document.Render(0, ContainmentWidth, ContainmentHeight, new PptxRenderOptions { OnElementSkipped = skipped.Add });

        Assert.Equal(Red, surface[10, 30]);
        var report = Assert.Single(skipped);
        Assert.Equal(("BadXfrm", "pptx-invalid-data"), (report.Name, report.Feature));
        Assert.Null(report.Frame);
    }

    /// <summary>
    ///     Proves cancellation, resource limits, out-of-memory, and programming errors thrown while an
    ///     element is being resolved are never contained: they propagate out of <c>Render</c> unchanged,
    ///     even in the default tolerant mode. The exception is injected deterministically through the
    ///     SVG picture work-charge seam, which runs while a picture is being resolved.
    /// </summary>
    /// <param name="kind">Which exception to inject.</param>
    [Theory]
    [InlineData("canceled")]
    [InlineData("image-source-budget")]
    [InlineData("out-of-memory")]
    [InlineData("argument")]
    [InlineData("null-reference")]
    public void Render_UncontainableExceptionWhileResolvingElement_Propagates(string kind)
    {
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        using var stream = BuildSvgBlipPackage(BlueCircleSvg, SvgBlipPictureXml());
        using var document = PptxDocument.Open(stream);
        var skipped = new List<PptxSkippedElement>();
        var options = new PptxRenderOptions
        {
            OnElementSkipped = skipped.Add,
            SvgPictureCharged = _ =>
            {
                if (kind == "canceled")
                {
                    canceled.Token.ThrowIfCancellationRequested();
                }

                throw kind switch
                {
                    "image-source-budget" => new ImageSourceBudgetException(2, 1),
                    "out-of-memory" => new OutOfMemoryException(),
                    "argument" => new ArgumentException("A programming error in our own code."),
                    _ => new NullReferenceException(),
                };
            },
        };

        var expected = kind switch
        {
            "canceled" => typeof(OperationCanceledException),
            "image-source-budget" => typeof(ImageSourceBudgetException),
            "out-of-memory" => typeof(OutOfMemoryException),
            "argument" => typeof(ArgumentException),
            _ => typeof(NullReferenceException),
        };

        var exception = Assert.ThrowsAny<Exception>(() => document.Render(0, 80, 60, options));

        Assert.IsType(expected, exception);
        Assert.Empty(skipped);
    }

    /// <summary>
    ///     Proves a callback that throws (a caller canceling from inside <see cref="PptxRenderOptions.OnElementSkipped"/>
    ///     with a pre-canceled token) propagates out of <c>Render</c> unchanged.
    /// </summary>
    [Fact]
    public void Render_CallbackThrowsOperationCanceled_Propagates()
    {
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        using var stream = BuildRenderPackage(ColumnShapeXml(7, "Sunny", 0, 3048000, "00FF00", preset: "sun"));
        using var document = PptxDocument.Open(stream);
        var options = new PptxRenderOptions { OnElementSkipped = _ => canceled.Token.ThrowIfCancellationRequested() };

        Assert.Throws<OperationCanceledException>(() => document.Render(0, ContainmentWidth, ContainmentHeight, options));
    }

    /// <summary>
    ///     Proves a group nested beyond the depth limit still fails the render with
    ///     <see cref="InvalidDataException"/> in tolerant mode: a resource limit is not an element failure.
    /// </summary>
    [Fact]
    public void Render_GroupNestedBeyondTheDepthLimit_ThrowsEvenInTolerantMode()
    {
        var xml = ColumnShapeXml(2, "Leaf", 0, 3048000, "FF0000");
        for (var i = 0; i < 101; i++)
        {
            xml =
                $"""
                <p:grpSp>
                  <p:nvGrpSpPr><p:cNvPr id="{100 + i}" name="G{i}"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>
                  <p:grpSpPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="9144000" cy="6858000"/><a:chOff x="0" y="0"/><a:chExt cx="9144000" cy="6858000"/></a:xfrm></p:grpSpPr>
                  {xml}
                </p:grpSp>
                """;
        }

        using var stream = BuildRenderPackage(xml);
        using var document = PptxDocument.Open(stream);

        Assert.Throws<InvalidDataException>(() => document.Render(0, ContainmentWidth, ContainmentHeight));
    }

    /// <summary>
    ///     Proves a slide whose layout relationship is missing stays a slide-level error, not an element
    ///     failure: nothing can be drawn without a layout, master, and theme, so it is not contained.
    /// </summary>
    [Fact]
    public void Render_SlideWithoutLayoutRelationship_ThrowsInvalidDataExceptionInTolerantMode()
    {
        using var source = BuildRenderPackage(FullSlideShapeXml("SlideShape", "0000FF"));
        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteTextEntry(archive, "[Content_Types].xml", ReadEntry(source, "[Content_Types].xml"));
            foreach (var name in new[]
            {
                "_rels/.rels", "ppt/presentation.xml", "ppt/_rels/presentation.xml.rels", "ppt/slides/slide1.xml",
                "ppt/slideLayouts/slideLayout1.xml", "ppt/slideLayouts/_rels/slideLayout1.xml.rels",
                "ppt/slideMasters/slideMaster1.xml", "ppt/slideMasters/_rels/slideMaster1.xml.rels", "ppt/theme/theme1.xml",
            })
            {
                WriteTextEntry(archive, name, ReadEntry(source, name));
            }

            // The slide's relationships part declares nothing, so its layout relationship dangles
            WriteTextEntry(
                archive, "ppt/slides/_rels/slide1.xml.rels",
                """<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"></Relationships>""");
        }

        stream.Position = 0;
        using var document = PptxDocument.Open(stream);

        Assert.Throws<InvalidDataException>(() => document.Render(0, ContainmentWidth, ContainmentHeight));
    }

    /// <summary>
    ///     Proves a positioned picture with no <c>blipFill</c> is malformed data: skipped and reported in tolerant
    ///     mode, and a throw in strict mode (it used to vanish silently).
    /// </summary>
    [Fact]
    public void PptxDocument_Render_PositionedPictureWithoutBlipFill_IsReportedAndStrictThrows()
    {
        // Arrange: a red column and a positioned picture with no blipFill element at all
        const string noBlipFillPicture =
            """
            <p:pic>
              <p:nvPicPr><p:cNvPr id="9" name="NoFill"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr>
              <p:spPr>
                <a:xfrm><a:off x="3048000" y="0"/><a:ext cx="3048000" cy="6858000"/></a:xfrm>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
              </p:spPr>
            </p:pic>
            """;
        using var stream = BuildRenderPackage(ColumnShapeXml(2, "Left", 0, 3048000, "FF0000") + noBlipFillPicture);
        using var document = PptxDocument.Open(stream);
        var skipped = new List<PptxSkippedElement>();

        // Act
        using var surface = document.Render(0, ContainmentWidth, ContainmentHeight, new PptxRenderOptions { OnElementSkipped = skipped.Add });

        // Assert
        Assert.Equal(Red, surface[10, 30]);
        var report = Assert.Single(skipped);
        Assert.Equal((PptxElementKind.Picture, "NoFill", "pptx-invalid-data"), (report.Kind, report.Name, report.Feature));
        Assert.Throws<InvalidDataException>(
            () => document.Render(0, ContainmentWidth, ContainmentHeight, new PptxRenderOptions { StrictUnsupportedElements = true }));
    }

    /// <summary>Reads a text entry of a package.</summary>
    private static string ReadEntry(MemoryStream package, string name)
    {
        package.Position = 0;
        using var archive = new ZipArchive(package, ZipArchiveMode.Read, leaveOpen: true);
        using var reader = new StreamReader(archive.GetEntry(name)!.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
