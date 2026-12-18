using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.Serialization;

namespace DemaConsulting.CanvasNet.Svg.Tests.ModelRenderer;

/// <summary>
///     Unit tests for the text, font cascade, and unsupported-text parts of the SvgModelRenderer unit and for the reader
///     rules that feed them: the layout, the reports, the font-relative lengths, and the font shorthand.
/// </summary>
public class SvgModelRendererTextTests
{
    /// <summary>The SVG namespace declaration of an inline document.</summary>
    private const string Ns = "xmlns='http://www.w3.org/2000/svg'";

    /// <summary>Wraps a body in the standard 100 by 100 root.</summary>
    /// <param name="body">The markup inside the root.</param>
    /// <returns>The document text.</returns>
    private static string Std(string body) => $"<svg {Ns} viewBox='0 0 100 100'>{body}</svg>";

    /// <summary>The options of a render: the bundled fonts only, so the result is the same on every machine.</summary>
    /// <param name="reports">Receives the reports of what is not drawn.</param>
    /// <returns>The options.</returns>
    private static SvgLoadOptions Options(List<SvgUnsupportedFeature> reports) =>
        new() { UseSystemFonts = false, UnsupportedFeatureHandler = reports.Add };

    /// <summary>Renders a document and returns the surface and the reports of what is not drawn.</summary>
    /// <param name="svg">The document text.</param>
    /// <returns>The surface and the reports.</returns>
    private static (Surface Model, List<SvgUnsupportedFeature> ModelReports) Render(string svg)
    {
        var modelReports = new List<SvgUnsupportedFeature>();
        var model = ModelRendererTestSupport.Render(svg, Options(modelReports), null, 160, 160);
        return (model, modelReports);
    }

    /// <summary>Tells whether a surface has any pixel that is not transparent.</summary>
    /// <param name="surface">The surface.</param>
    /// <returns><see langword="true"/> when something was drawn.</returns>
    private static bool HasInk(Surface surface)
    {
        for (var y = 0; y < surface.Height; y++)
        {
            if (surface.GetRowSpan(y).ToArray().Any(p => p.A != 0))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Proves that a text with spans, anchors, positions, and spacing draws the recorded pixels.</summary>
    [Fact]
    public void SvgModelRenderer_Render_Text_DrawsTheRecordedPixels()
    {
        // Arrange
        var svg = Std("<text x='50' y='30' font-size='14' text-anchor='middle' letter-spacing='1'>Mid <tspan fill='red' dx='2' dy='3'>span</tspan></text><text x='5' y='70' font-size='12' word-spacing='5'>a b</text>");

        // Act
        var (model, _) = Render(svg);

        // Assert
        using (model)
        {
            Assert.True(HasInk(model));
            Assert.Equal("29E5CA18DEF424A50A1B84EA7E668698353D3A45E1AE950DD15EF6CD2F8E43D9", GoldenSupport.PixelHash(model));
        }
    }

    /// <summary>Proves that a textPath stays unsupported and is reported as not drawn.</summary>
    [Fact]
    public void SvgModelRenderer_Render_TextPath_IsReportedAsNotDrawn()
    {
        // Arrange
        var svg = Std("<defs><path id='p' d='M10 50 L90 50'/></defs><text font-size='10'>x<textPath href='#p'>On a path</textPath></text>");

        // Act
        var (model, modelReports) = Render(svg);

        // Assert
        using (model)
        {
            var report = Assert.Single(modelReports);
            Assert.Equal(SvgUnsupportedFeature.TextNotDrawnCode, report.Code);
            Assert.Contains("textPath", report.Message, StringComparison.Ordinal);
            Assert.Equal(("svg-text-not-drawn", 1, "text is not drawn: textPath (1 element; first: <text> 'xOn a path')"), (report.Code, report.Count, report.Message));
        }
    }

    /// <summary>Proves that the ancestors of a text, not only its own style, contribute the unsupported features it is reported for.</summary>
    [Fact]
    public void SvgModelRenderer_Render_UnsupportedPropertyOnAnAncestor_IsReportedForTheText()
    {
        // Arrange: a vertical writing mode on a group and a rotate list on the text
        var svg = Std("<g writing-mode='tb'><text x='5' y='40' rotate='5' font-size='12'>Report</text></g>");

        // Act
        var (model, modelReports) = Render(svg);

        // Assert
        using (model)
        {
            var report = Assert.Single(modelReports);
            Assert.Equal(SvgUnsupportedFeature.TextUnsupportedCode, report.Code);
            Assert.Contains("vertical writing-mode", report.Message, StringComparison.Ordinal);
            Assert.Contains("rotate", report.Message, StringComparison.Ordinal);
            Assert.Equal("text is drawn without: rotate, vertical writing-mode (1 element; first: <text> 'Report')", report.Message);
        }
    }

    /// <summary>Proves that the text a foreignObject and an unknown element hold is reported, as it is not drawn, and that the text of a nested svg is drawn and not reported.</summary>
    [Fact]
    public void SvgModelRenderer_Render_SkippedContentHoldingText_IsReported()
    {
        // Arrange
        var svg = Std("<foreignObject width='5' height='5'>Words  here</foreignObject><svg width='9' height='9'><text>In</text></svg><widget><text>Deep</text></widget>");

        // Act
        var (model, modelReports) = Render(svg);

        // Assert
        using (model)
        {
            Assert.Single(modelReports);
            Assert.Equal(("svg-text-not-drawn", 2, "text is not drawn: HTML content of <foreignObject>, text inside unsupported element <widget> (2 elements; first: <foreignObject> 'Words here')"), (modelReports[0].Code, modelReports[0].Count, modelReports[0].Message));
            Assert.Contains("foreignObject", modelReports[0].Message, StringComparison.Ordinal);
        }
    }

    /// <summary>Proves that em, ex, and rem lengths follow the font cascade: the size of the element, and the root's for rem.</summary>
    [Fact]
    public void SvgModelRenderer_Render_FontRelativeLengths_FollowTheFontCascade()
    {
        // Arrange: a 2em square under font-size 20 (40 user units), and a 2rem square under a root font-size of 10 (20)
        var svg = $"<svg {Ns} viewBox='0 0 100 100' font-size='10'><g font-size='20'><rect width='2em' height='2em' fill='red'/></g><rect x='50' y='50' width='2rem' height='2rem' fill='blue'/></svg>";

        // Act
        using var model = ModelRendererTestSupport.Render(svg, null, null, 100, 100);

        // Assert
        Assert.Equal(new Rgba32(255, 0, 0, 255), model[39, 39]);
        Assert.Equal(new Rgba32(0, 0, 0, 0), model[41, 41]);
        Assert.Equal(new Rgba32(0, 0, 255, 255), model[69, 69]);
        Assert.Equal(new Rgba32(0, 0, 0, 0), model[71, 71]);
    }

    /// <summary>Proves that an entry of an x list beyond the supported magnitude is a fault the renderer throws.</summary>
    [Fact]
    public void SvgModelRenderer_Render_InvalidTextPositionEntry_IsRejected()
    {
        // Arrange: the reader keeps a list it cannot read as an invalid value
        var svg = Std("<text x='1e9' y='5'>Far</text>");

        // Act / Assert
        Assert.Throws<InvalidDataException>(() => ModelRendererTestSupport.Render(svg, null, null, 50, 50));
    }

    /// <summary>Proves that the font shorthand is read into the longhands, below the longhands an element states itself.</summary>
    [Fact]
    public void SvgReader_Read_FontShorthand_ExpandsBelowTheLonghands()
    {
        // Arrange
        var document = SvgReader.Read($"<svg {Ns}><text font='italic bold 20px serif' font-size='10'>a</text><text style='font: 12px sans-serif'>b</text></svg>");

        // Act
        var first = ((SvgText)document.Root.Children[0]).Style;
        var second = ((SvgText)document.Root.Children[1]).Style;

        // Assert: the attribute shorthand loses to font-size and sets the others; the style one resets the omitted ones
        Assert.Equal(new SvgLength(10), first.FontSize.Value);
        Assert.Equal(SvgFontSlant.Italic, first.FontStyle.Value);
        Assert.Equal(700f, first.FontWeight.Value.Value);
        Assert.Equal(["serif"], first.FontFamily.Value);
        Assert.Equal(new SvgLength(12, SvgUnit.Px), second.FontSize.Value);
        Assert.Equal(SvgFontSlant.Normal, second.FontStyle.Value);
    }

    /// <summary>Proves that an <c>a</c> inside text is kept as a span, and a dropped element leaves a tombstone with its text.</summary>
    [Fact]
    public void SvgReader_Read_TextContent_KeepsAnchorsAndTombstonesWithTheirText()
    {
        // Arrange
        var document = SvgReader.Read($"<svg {Ns}><text>go <a fill='red'>there</a><widget>  two   words </widget></text></svg>");

        // Act
        var text = (SvgText)document.Root.Children[0];

        // Assert
        var anchor = Assert.IsType<SvgTspan>(text.Content[1]);
        Assert.True(anchor.Anchor);
        var tombstone = Assert.IsType<SvgOpaqueElement>(text.Content[2]);
        Assert.Equal("widget", tombstone.Name);
        Assert.Equal("two words ", tombstone.Sample);
        Assert.Equal(14, tombstone.TextLength);
    }

    /// <summary>Proves that the reader keeps where the binding attributes were written, without it making two documents differ.</summary>
    [Fact]
    public void SvgReader_Read_PositionBinding_KeepsItsSourceOutOfEquality()
    {
        // Arrange
        var first = SvgReader.Read($"<svg {Ns} xmlns:q='https://demaconsulting.com/canvasnet'><title>t</title><circle q:center='#i node:a' q:foo='x' r='1'/></svg>");
        var second = SvgReader.Read($"<svg {Ns} xmlns:cn='https://demaconsulting.com/canvasnet'><circle cn:center='#i node:a' r='1'/></svg>");

        // Act
        var binding = first.Root.Children[0].Extras!.Binding!;

        // Assert: the prefix, the element index, and every attribute of the namespace are kept; equality ignores them
        Assert.Equal("q", binding.Source!.Prefix);
        Assert.Equal(2, binding.Source.ElementIndex);
        Assert.Equal([("center", "#i node:a"), ("foo", "x")], binding.Source.Attributes);
        Assert.Equal(binding, second.Root.Children[0].Extras!.Binding);
    }

    /// <summary>
    ///     Proves that the reader reports a style-sheet flood color apart from a plain attribute, and that a
    ///     <c>line-height</c> attribute is ignored: <c>line-height</c> is a CSS property but not a presentation attribute
    ///     (SVG 2, Styling), so only a style sheet or the <c>style</c> attribute sets it.
    /// </summary>
    [Fact]
    public void SvgReader_Read_FilterColorStyleAndLineHeightAttribute_AreReportedAndIgnoredAsTheSpecSays()
    {
        // Arrange / Act
        var document = SvgReader.Read($"<svg {Ns} line-height='2'><filter id='f'><feFlood style='flood-color: red'/><feFlood flood-color='blue'/></filter></svg>");
        var fromStyle = SvgReader.Read($"<svg {Ns} style='line-height: 2'/>");

        // Assert: one finding for the style sheet color, none for the plain attribute or for the line-height attribute
        Assert.Equal(["svg-filter-color-style"], document.Diagnostics.Items.Select(i => i.Code));
        Assert.False(document.Root.Style.LineHeight.IsSpecified);
        Assert.True(fromStyle.Root.Style.LineHeight.IsSpecified);
    }
}
