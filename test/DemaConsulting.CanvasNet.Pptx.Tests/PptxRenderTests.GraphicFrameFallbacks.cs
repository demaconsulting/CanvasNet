using System.Linq;
using DemaConsulting.CanvasNet.Canvas;

namespace DemaConsulting.CanvasNet.Pptx.Tests;

/// <summary>
///     Tests of the fallbacks a graphic frame of an unsupported object kind carries in the file (issue #305): the
///     preview picture of an OLE object and the cached drawing of a SmartArt diagram are drawn, and an element
///     whose fallback is missing or fails is skipped and reported.
/// </summary>
public partial class PptxRenderTests
{
    /// <summary>The nested picture's own transform is deliberately wrong: the frame's rectangle governs.</summary>
    private const string OlePictureXml =
        """
        <p:pic>
          <p:nvPicPr><p:cNvPr id="31" name="Preview"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr>
          <p:blipFill><a:blip r:embed="rId2"/><a:stretch><a:fillRect/></a:stretch></p:blipFill>
          <p:spPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="100000" cy="100000"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom></p:spPr>
        </p:pic>
        """;

    /// <summary>Builds an OLE graphic frame over the middle third of the slide, in one of three file layouts.</summary>
    /// <param name="layout">
    ///     <c>"direct"</c>: <c>oleObj</c> straight under <c>graphicData</c>; <c>"inner"</c>: <c>mc:AlternateContent</c>
    ///     inside <c>graphicData</c>; <c>"outer"</c>: <c>mc:AlternateContent</c> around the whole frame in the shape tree.
    /// </param>
    /// <param name="pictureXml">The preview picture, or empty for an object with none.</param>
    private static string OleFrameXml(string layout, string pictureXml = OlePictureXml)
    {
        const string mc = """xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006" """;
        var withPicture = $"""<p:oleObj name="Worksheet" r:id="rId9" imgW="100" imgH="100" progId="Excel.Sheet.12"><p:embed/>{pictureXml}</p:oleObj>""";
        var choice = """<p:oleObj showAsIcon="1" name="Worksheet" r:id="rId9" imgW="100" imgH="100" progId="Excel.Sheet.12"><p:embed/></p:oleObj>""";

        string Frame(string graphicDataContent) =>
            $"""
            <p:graphicFrame>
              <p:nvGraphicFramePr><p:cNvPr id="30" name="Worksheet"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>
              <p:xfrm><a:off x="3048000" y="0"/><a:ext cx="3048000" cy="6858000"/></p:xfrm>
              <a:graphic><a:graphicData uri="http://schemas.openxmlformats.org/presentationml/2006/ole">{graphicDataContent}</a:graphicData></a:graphic>
            </p:graphicFrame>
            """;

        return layout switch
        {
            "direct" => Frame(withPicture),
            "inner" => Frame(
                $"""<mc:AlternateContent {mc}><mc:Choice Requires="v">{choice}</mc:Choice><mc:Fallback>{withPicture}</mc:Fallback></mc:AlternateContent>"""),
            _ => $"""<mc:AlternateContent {mc}><mc:Choice Requires="v">{Frame(choice)}</mc:Choice><mc:Fallback>{Frame(withPicture)}</mc:Fallback></mc:AlternateContent>""",
        };
    }

    /// <summary>
    ///     Proves an OLE object's preview picture is drawn in the graphic frame's rectangle - in each layout the
    ///     files use, including inside <c>mc:AlternateContent</c> - and that it is not reported as skipped.
    /// </summary>
    /// <param name="layout">The file layout (see <see cref="OleFrameXml"/>).</param>
    [Theory]
    [InlineData("direct")]
    [InlineData("inner")]
    [InlineData("outer")]
    public void PptxDocument_Render_OleFrameWithPreviewPicture_DrawsThePreviewInTheFrameRectangle(string layout)
    {
        // Arrange: an OLE frame over the middle third, with a red preview
        using var stream = BuildRenderPackage(OleFrameXml(layout), media: ("png", "image/png", BuildPngBytes(Red)));
        using var document = PptxDocument.Open(stream);
        var skipped = new List<PptxSkippedElement>();

        // Act: strict mode, so a skip would throw
        using var surface = document.Render(0, ContainmentWidth, ContainmentHeight, new PptxRenderOptions { StrictUnsupportedElements = true, OnElementSkipped = skipped.Add });

        // Assert: the preview fills the frame's rectangle and nothing else, and nothing is reported
        Assert.Equal(Red, surface[45, 30]);
        Assert.Equal(Red, surface[31, 1]);
        Assert.Equal(Red, surface[58, 58]);
        Assert.Equal(White, surface[10, 30]);
        Assert.Equal(White, surface[80, 30]);
        Assert.Empty(skipped);
    }

    /// <summary>Proves an OLE object with no preview picture is skipped and reported, and throws in strict mode.</summary>
    [Fact]
    public void PptxDocument_Render_OleFrameWithoutPreviewPicture_IsSkippedAndReported()
    {
        // Arrange: a red column, then an OLE frame with no preview
        using var stream = BuildRenderPackage(
            ColumnShapeXml(2, "Left", 0, 3048000, "FF0000") + OleFrameXml("direct", pictureXml: string.Empty));
        using var document = PptxDocument.Open(stream);
        var skipped = new List<PptxSkippedElement>();

        // Act
        using var surface = document.Render(0, ContainmentWidth, ContainmentHeight, new PptxRenderOptions { OnElementSkipped = skipped.Add });

        // Assert: the frame is skipped and reported, the column is drawn, and strict mode throws
        Assert.Equal(Red, surface[10, 30]);
        AssertColumnUntouched(surface, 31, 58);
        var report = Assert.Single(skipped);
        Assert.Equal((PptxElementKind.GraphicFrame, 30, "Worksheet", "pptx-graphic-frame-kind"), (report.Kind, report.ShapeId, report.Name, report.Feature));
        Assert.Throws<PptxUnsupportedFeatureException>(
            () => document.Render(0, ContainmentWidth, ContainmentHeight, new PptxRenderOptions { StrictUnsupportedElements = true }));
    }

    /// <summary>Proves a preview picture that cannot be decoded skips (and reports) the OLE frame - the fallback itself failed.</summary>
    [Fact]
    public void PptxDocument_Render_OleFrameWithUndecodablePreview_IsSkippedAndReported()
    {
        // Arrange: a preview whose image bytes are not a PNG
        using var stream = BuildRenderPackage(OleFrameXml("outer"), media: ("png", "image/png", [1, 2, 3, 4]));
        using var document = PptxDocument.Open(stream);
        var skipped = new List<PptxSkippedElement>();

        // Act
        using var surface = document.Render(0, ContainmentWidth, ContainmentHeight, new PptxRenderOptions { OnElementSkipped = skipped.Add });

        // Assert: nothing is drawn, and the frame is reported as malformed data
        AssertColumnUntouched(surface, 31, 58);
        var report = Assert.Single(skipped);
        Assert.Equal((PptxElementKind.GraphicFrame, "Worksheet", "pptx-invalid-data"), (report.Kind, report.Name, report.Feature));
    }

    /// <summary>Proves alternate content that is not an OLE object stays ignored, as before.</summary>
    [Fact]
    public void PptxDocument_Render_AlternateContentThatIsNotAnOleFrame_IsStillIgnored()
    {
        // Arrange: alternate content holding an unsupported shape and a green fallback shape
        const string alternate =
            """
            <mc:AlternateContent xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006">
              <mc:Choice Requires="a14"><p:sp><p:nvSpPr><p:cNvPr id="40" name="Equation"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x="3048000" y="0"/><a:ext cx="3048000" cy="6858000"/></a:xfrm><a:prstGeom prst="sun"><a:avLst/></a:prstGeom></p:spPr></p:sp></mc:Choice>
              <mc:Fallback><p:sp><p:nvSpPr><p:cNvPr id="41" name="Fallback"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x="3048000" y="0"/><a:ext cx="3048000" cy="6858000"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom><a:solidFill><a:srgbClr val="00FF00"/></a:solidFill></p:spPr></p:sp></mc:Fallback>
            </mc:AlternateContent>
            """;
        using var stream = BuildRenderPackage(alternate);
        using var document = PptxDocument.Open(stream);
        var skipped = new List<PptxSkippedElement>();

        // Act
        using var surface = document.Render(0, ContainmentWidth, ContainmentHeight, new PptxRenderOptions { OnElementSkipped = skipped.Add });

        // Assert: neither branch is drawn or reported
        AssertColumnUntouched(surface, 0, 89);
        Assert.Empty(skipped);
    }

    private const string RelationshipRoot = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>Builds a SmartArt graphic frame over the middle third of the slide, with the given <c>relIds</c> attributes.</summary>
    private static string SmartArtFrameXml(string relIdsAttributes = """r:dm="rId10" r:lo="rId12" r:qs="rId13" r:cs="rId14" """) =>
        $"""
        <p:graphicFrame>
          <p:nvGraphicFramePr><p:cNvPr id="50" name="Diagram 2"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>
          <p:xfrm><a:off x="3048000" y="0"/><a:ext cx="3048000" cy="6858000"/></p:xfrm>
          <a:graphic>
            <a:graphicData uri="http://schemas.openxmlformats.org/drawingml/2006/diagram">
              <dgm:relIds xmlns:dgm="http://schemas.openxmlformats.org/drawingml/2006/diagram" {relIdsAttributes}/>
            </a:graphicData>
          </a:graphic>
        </p:graphicFrame>
        """;

    /// <summary>A SmartArt data part naming the relationship to its cached drawing.</summary>
    private const string SmartArtDataXml =
        """
        <dgm:dataModel xmlns:dgm="http://schemas.openxmlformats.org/drawingml/2006/diagram" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main">
          <dgm:ptLst/>
          <dgm:extLst>
            <a:ext uri="http://schemas.microsoft.com/office/drawing/2008/diagram">
              <dsp:dataModelExt xmlns:dsp="http://schemas.microsoft.com/office/drawing/2008/diagram" relId="rId11" minVer="http://schemas.openxmlformats.org/drawingml/2006/diagram"/>
            </a:ext>
          </dgm:extLst>
        </dgm:dataModel>
        """;

    /// <summary>A SmartArt data part with no cached drawing.</summary>
    private const string SmartArtDataWithoutDrawingXml =
        """<dgm:dataModel xmlns:dgm="http://schemas.openxmlformats.org/drawingml/2006/diagram"><dgm:ptLst/></dgm:dataModel>""";

    /// <summary>Builds a <c>dsp:sp</c> shape whose frame is in the drawing's own coordinate space.</summary>
    private static string DiagramShapeXml(string name, int x, int y, int cx, int cy, string preset, string fillXml) =>
        $"""
        <dsp:sp modelId="model-{name}">
          <dsp:nvSpPr><dsp:cNvPr id="0" name="{name}"/><dsp:cNvSpPr/></dsp:nvSpPr>
          <dsp:spPr>
            <a:xfrm><a:off x="{x}" y="{y}"/><a:ext cx="{cx}" cy="{cy}"/></a:xfrm>
            <a:prstGeom prst="{preset}"><a:avLst/></a:prstGeom>
            {fillXml}
            <a:ln><a:noFill/></a:ln>
          </dsp:spPr>
        </dsp:sp>
        """;

    /// <summary>Wraps shapes into a <c>dsp:drawing</c> part, with the given root group properties.</summary>
    private static string DiagramDrawingXml(string rootGroupPropertiesXml, params string[] shapes) =>
        $"""
        <dsp:drawing xmlns:dsp="http://schemas.microsoft.com/office/drawing/2008/diagram" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:r="{RelationshipRoot}">
          <dsp:spTree>
            <dsp:nvGrpSpPr><dsp:cNvPr id="0" name=""/><dsp:cNvGrpSpPr/></dsp:nvGrpSpPr>
            {rootGroupPropertiesXml}
            {string.Join("\n", shapes)}
          </dsp:spTree>
        </dsp:drawing>
        """;

    /// <summary>A root group with no transform.</summary>
    private const string EmptyRootGroup = "<dsp:grpSpPr/>";

    private const string SolidRedFill = """<a:solidFill><a:srgbClr val="FF0000"/></a:solidFill>""";
    private const string SolidBlueFill = """<a:solidFill><a:srgbClr val="0000FF"/></a:solidFill>""";

    /// <summary>The slide's relationships to a SmartArt's data part and cached drawing.</summary>
    private static IReadOnlyList<(string Id, string Type, string Path, string Xml)> SmartArtParts(
        string dataXml, string drawingXml, string drawingRelationshipId = "rId11") =>
        [
            ("rId10", $"{RelationshipRoot}/diagramData", "ppt/diagrams/data1.xml", dataXml),
            (drawingRelationshipId, "http://schemas.microsoft.com/office/2007/relationships/diagramDrawing", "ppt/diagrams/drawing1.xml", drawingXml),
        ];

    /// <summary>
    ///     Proves a SmartArt diagram is drawn from its cached drawing: each <c>dsp:sp</c> is positioned within the
    ///     graphic frame's transform, drawn by the ordinary shape code, and nothing is reported.
    /// </summary>
    [Fact]
    public void PptxDocument_Render_SmartArtWithCachedDrawing_DrawsTheDrawingInsideTheFrame()
    {
        // Arrange: a red and a blue shape in opposite quarters of the frame
        var drawing = DiagramDrawingXml(
            EmptyRootGroup,
            DiagramShapeXml("Red", 0, 0, 1524000, 3429000, "rect", SolidRedFill),
            DiagramShapeXml("Blue", 1524000, 3429000, 1524000, 3429000, "rect", SolidBlueFill));
        using var stream = BuildRenderPackage(SmartArtFrameXml(), extraSlideParts: SmartArtParts(SmartArtDataXml, drawing));
        using var document = PptxDocument.Open(stream);
        var skipped = new List<PptxSkippedElement>();

        // Act: strict mode, so a skip would throw
        using var surface = document.Render(0, ContainmentWidth, ContainmentHeight, new PptxRenderOptions { StrictUnsupportedElements = true, OnElementSkipped = skipped.Add });

        // Assert: the frame starts at 3,048,000 EMU (pixel 30): red is its top-left quarter, blue its bottom-right
        Assert.Equal(Red, surface[37, 15]);
        Assert.Equal(Blue, surface[52, 45]);
        Assert.Equal(White, surface[37, 45]);
        Assert.Equal(White, surface[52, 15]);
        Assert.Equal(White, surface[10, 30]);
        Assert.Empty(skipped);
    }

    /// <summary>
    ///     Proves the drawing's root group transform maps the shapes' child space onto the frame: a root
    ///     <c>grpSpPr/a:xfrm</c> with a 2x scale and a child origin offset places the same shapes as the identity case.
    /// </summary>
    [Fact]
    public void PptxDocument_Render_SmartArtWithRootGroupTransform_MapsChildSpaceOntoTheFrame()
    {
        // Arrange: child space is half the frame's size and starts at x = 500,000, so the shapes' own
        // coordinates are halved and shifted; the root transform must undo that
        const string rootGroup =
            """
            <dsp:grpSpPr>
              <a:xfrm><a:off x="0" y="0"/><a:ext cx="3048000" cy="6858000"/><a:chOff x="500000" y="0"/><a:chExt cx="1524000" cy="3429000"/></a:xfrm>
            </dsp:grpSpPr>
            """;
        var drawing = DiagramDrawingXml(
            rootGroup,
            DiagramShapeXml("Red", 500000, 0, 762000, 1714500, "rect", SolidRedFill),
            DiagramShapeXml("Blue", 1262000, 1714500, 762000, 1714500, "rect", SolidBlueFill));
        using var stream = BuildRenderPackage(SmartArtFrameXml(), extraSlideParts: SmartArtParts(SmartArtDataXml, drawing));
        using var document = PptxDocument.Open(stream);
        var skipped = new List<PptxSkippedElement>();

        // Act
        using var surface = document.Render(0, ContainmentWidth, ContainmentHeight, new PptxRenderOptions { StrictUnsupportedElements = true, OnElementSkipped = skipped.Add });

        // Assert: the same quarters as without a root transform
        Assert.Equal(Red, surface[37, 15]);
        Assert.Equal(Blue, surface[52, 45]);
        Assert.Equal(White, surface[37, 45]);
        Assert.Equal(White, surface[52, 15]);
        Assert.Empty(skipped);
    }

    /// <summary>
    ///     Proves a root group transform that cannot be read skips (and reports) the diagram as malformed data.
    /// </summary>
    [Fact]
    public void PptxDocument_Render_SmartArtWithMalformedRootGroupTransform_IsSkippedAsInvalidData()
    {
        // Arrange: a root xfrm with no ext
        const string rootGroup = """<dsp:grpSpPr><a:xfrm><a:off x="0" y="0"/></a:xfrm></dsp:grpSpPr>""";
        var drawing = DiagramDrawingXml(rootGroup, DiagramShapeXml("Red", 0, 0, 1524000, 3429000, "rect", SolidRedFill));
        using var stream = BuildRenderPackage(SmartArtFrameXml(), extraSlideParts: SmartArtParts(SmartArtDataXml, drawing));
        using var document = PptxDocument.Open(stream);
        var skipped = new List<PptxSkippedElement>();

        // Act
        using var surface = document.Render(0, ContainmentWidth, ContainmentHeight, new PptxRenderOptions { OnElementSkipped = skipped.Add });

        // Assert
        AssertColumnUntouched(surface, 31, 58);
        Assert.Equal(("Diagram 2", "pptx-invalid-data"), (Assert.Single(skipped).Name, skipped[0].Feature));
    }

    /// <summary>
    ///     Proves the drawing's own relationships are used for its pictures: a shape with a picture fill resolves
    ///     <c>r:embed</c> against the drawing part's <c>.rels</c> (where <c>rId1</c> is the image), not the slide's
    ///     (where <c>rId1</c> is the layout).
    /// </summary>
    [Fact]
    public void PptxDocument_Render_SmartArtShapeWithPictureFill_ResolvesTheImageAgainstTheDrawingPart()
    {
        // Arrange: a picture-filled shape, and a drawing .rels whose rId1 is the image
        const string pictureFill = """<a:blipFill><a:blip r:embed="rId1"/><a:stretch><a:fillRect/></a:stretch></a:blipFill>""";
        var drawing = DiagramDrawingXml(EmptyRootGroup, DiagramShapeXml("Picture", 0, 0, 3048000, 6858000, "rect", pictureFill));
        var parts = SmartArtParts(SmartArtDataXml, drawing).Append(
            (string.Empty, string.Empty, "ppt/diagrams/_rels/drawing1.xml.rels",
             $"""<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="{RelationshipRoot}/image" Target="../media/image1.png"/></Relationships>""")).ToList();
        using var stream = BuildRenderPackage(SmartArtFrameXml(), media: ("png", "image/png", BuildPngBytes(Red)), extraSlideParts: parts);
        using var document = PptxDocument.Open(stream);
        var skipped = new List<PptxSkippedElement>();

        // Act
        using var surface = document.Render(0, ContainmentWidth, ContainmentHeight, new PptxRenderOptions { StrictUnsupportedElements = true, OnElementSkipped = skipped.Add });

        // Assert
        Assert.Equal(Red, surface[45, 30]);
        Assert.Empty(skipped);
    }

    /// <summary>
    ///     Proves a shape of the cached drawing that fails skips only that shape - it is reported as a shape, with
    ///     its name - while the frame's other shapes are drawn.
    /// </summary>
    [Fact]
    public void PptxDocument_Render_SmartArtDrawingShapeFails_SkipsOnlyThatShape()
    {
        // Arrange: a red shape and an unsupported "sun" shape
        var drawing = DiagramDrawingXml(
            EmptyRootGroup,
            DiagramShapeXml("Red", 0, 0, 1524000, 6858000, "rect", SolidRedFill),
            DiagramShapeXml("Sunny", 1524000, 0, 1524000, 6858000, "sun", SolidBlueFill));
        using var stream = BuildRenderPackage(SmartArtFrameXml(), extraSlideParts: SmartArtParts(SmartArtDataXml, drawing));
        using var document = PptxDocument.Open(stream);
        var skipped = new List<PptxSkippedElement>();

        // Act
        using var surface = document.Render(0, ContainmentWidth, ContainmentHeight, new PptxRenderOptions { OnElementSkipped = skipped.Add });

        // Assert: red is drawn, the sun is not, and the report carries its slide-coordinate frame
        Assert.Equal(Red, surface[37, 30]);
        AssertColumnUntouched(surface, 46, 58);
        var report = Assert.Single(skipped);
        Assert.Equal((PptxElementKind.Shape, "Sunny", "pptx-preset-geometry"), (report.Kind, report.Name, report.Feature));
        var frame = Assert.NotNull(report.Frame);
        Assert.InRange(frame.X, 4571990, 4572010);
        Assert.InRange(frame.Width, 1523990, 1524010);
    }

    /// <summary>
    ///     Proves a SmartArt diagram without a cached drawing is skipped and reported as the diagram, and throws in
    ///     strict mode.
    /// </summary>
    /// <param name="variant">Why the diagram has no drawing.</param>
    [Theory]
    [InlineData("no-extension")]
    [InlineData("no-data-relationship")]
    public void PptxDocument_Render_SmartArtWithoutDrawingPart_IsSkippedAndReported(string variant)
    {
        // Arrange: a red column, then a diagram whose data part (or relIds) names no drawing
        var frame = variant == "no-data-relationship" ? SmartArtFrameXml(relIdsAttributes: string.Empty) : SmartArtFrameXml();
        using var stream = BuildRenderPackage(
            ColumnShapeXml(2, "Left", 0, 3048000, "FF0000") + frame,
            extraSlideParts: SmartArtParts(SmartArtDataWithoutDrawingXml, DiagramDrawingXml(EmptyRootGroup)));
        using var document = PptxDocument.Open(stream);
        var skipped = new List<PptxSkippedElement>();

        // Act
        using var surface = document.Render(0, ContainmentWidth, ContainmentHeight, new PptxRenderOptions { OnElementSkipped = skipped.Add });

        // Assert: the diagram is skipped and reported, the column is drawn, and strict mode throws
        Assert.Equal(Red, surface[10, 30]);
        AssertColumnUntouched(surface, 31, 58);
        var report = Assert.Single(skipped);
        Assert.Equal((PptxElementKind.GraphicFrame, 50, "Diagram 2", "pptx-graphic-frame-kind"), (report.Kind, report.ShapeId, report.Name, report.Feature));
        Assert.Throws<PptxUnsupportedFeatureException>(
            () => document.Render(0, ContainmentWidth, ContainmentHeight, new PptxRenderOptions { StrictUnsupportedElements = true }));
    }

    /// <summary>Proves a drawing relationship that dangles is skipped and reported (as a diagram with no cached drawing).</summary>
    [Fact]
    public void PptxDocument_Render_SmartArtWithDanglingDrawingRelationship_IsSkippedAndReported()
    {
        // Arrange: the data part names rId11, but the slide declares the drawing under another ID
        using var stream = BuildRenderPackage(
            SmartArtFrameXml(), extraSlideParts: SmartArtParts(SmartArtDataXml, DiagramDrawingXml(EmptyRootGroup), drawingRelationshipId: "rId77"));
        using var document = PptxDocument.Open(stream);
        var skipped = new List<PptxSkippedElement>();

        // Act
        using var surface = document.Render(0, ContainmentWidth, ContainmentHeight, new PptxRenderOptions { OnElementSkipped = skipped.Add });

        // Assert
        Assert.Equal("pptx-graphic-frame-kind", Assert.Single(skipped).Feature);
    }

    /// <summary>Proves a cached drawing part that is not a <c>dsp:drawing</c> is reported as malformed data.</summary>
    [Fact]
    public void PptxDocument_Render_SmartArtWithMalformedDrawingPart_IsSkippedAsInvalidData()
    {
        // Arrange: a drawing part with the wrong root element
        using var stream = BuildRenderPackage(
            SmartArtFrameXml(), extraSlideParts: SmartArtParts(SmartArtDataXml, """<notADrawing/>"""));
        using var document = PptxDocument.Open(stream);
        var skipped = new List<PptxSkippedElement>();

        // Act
        using var surface = document.Render(0, ContainmentWidth, ContainmentHeight, new PptxRenderOptions { OnElementSkipped = skipped.Add });

        // Assert
        Assert.Equal(("Diagram 2", "pptx-invalid-data"), (Assert.Single(skipped).Name, skipped[0].Feature));
    }
}
