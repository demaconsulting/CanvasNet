using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.Serialization;

namespace DemaConsulting.CanvasNet.Svg.Tests.Serialization;

/// <summary>
///     Subsystem tests of the Serialization subsystem: the reader, the CSS cascade, and the writer working
///     together, above all the load, write, load round trip over the fixture corpus.
/// </summary>
public class SerializationTests
{
    /// <summary>
    ///     Proves that every SVG fixture file loads, writes, and loads again to an equal model, so the writer
    ///     loses nothing the model carries (the real-world Inkscape filter file included).
    /// </summary>
    [Fact]
    public void Serialization_RoundTrip_FixtureCorpus_ReloadsEqualModel()
    {
        // Arrange: the fixture files shipped with the test project
        var names = SvgModelTestSupport.FixtureNames().ToList();
        Assert.NotEmpty(names);

        foreach (var name in names)
        {
            // Act: load, write, and load again
            var first = SvgModelTestSupport.LoadFixture(name);
            var second = SvgModelTestSupport.RoundTrip(first);

            // Assert: the two models are equal
            Assert.True(first.Equals(second), $"Round trip of '{name}' changed the model.");
        }
    }

    /// <summary>
    ///     Proves that every inline corpus document (shapes, structure, text, paint servers, CSS, filters,
    ///     images, and bindings) loads, writes, and loads again to an equal model.
    /// </summary>
    [Fact]
    public void Serialization_RoundTrip_InlineCorpus_ReloadsEqualModel()
    {
        foreach (var (name, xml) in SvgModelCorpus.Documents)
        {
            // Act
            var first = SvgReader.Read(xml);
            var second = SvgModelTestSupport.RoundTrip(first);

            // Assert
            Assert.True(first.Equals(second), $"Round trip of '{name}' changed the model.");
        }
    }

    /// <summary>
    ///     Proves that writing the reloaded model produces the same text again, so the writer is a fixed point
    ///     after the first normalization.
    /// </summary>
    [Fact]
    public void Serialization_RoundTrip_SecondWrite_IsByteStable()
    {
        foreach (var (name, xml) in SvgModelCorpus.Documents)
        {
            // Arrange: normalize once
            var once = SvgWriter.WriteToString(SvgReader.Read(xml));

            // Act: normalize the normalized text
            var twice = SvgWriter.WriteToString(SvgReader.Read(once));

            // Assert
            Assert.True(once == twice, $"The written text of '{name}' is not stable.");
        }
    }

    /// <summary>
    ///     Proves that the CSS cascade is resolved at load: a document styled by a style sheet, a class, and an
    ///     inline style round-trips with the winning values as presentation attributes and no style sheet.
    /// </summary>
    [Fact]
    public void Serialization_RoundTrip_Stylesheet_BecomesPresentationAttributes()
    {
        // Arrange
        var document = SvgReader.Read(SvgModelCorpus.Documents["css"]);

        // Act
        var text = SvgWriter.WriteToString(document);

        // Assert: no style element or attribute remains, and the cascade result is in the model
        Assert.DoesNotContain("<style", text, StringComparison.Ordinal);
        Assert.DoesNotContain("style=", text, StringComparison.Ordinal);
        Assert.Contains("stroke-width=\"3\"", text, StringComparison.Ordinal);
        var special = SvgModelTestSupport.All<SvgRect>(document.Root).Single(r => r.Id == "special");
        Assert.Equal(SvgValue<SvgLength>.Of(new SvgLength(1)), special.Style.StrokeWidth);
    }

    /// <summary>Proves that a stream written by the writer is read back by the stream overload of the reader.</summary>
    [Fact]
    public void Serialization_WriteAndRead_Stream_RoundTrips()
    {
        // Arrange
        var document = SvgReader.Read(SvgModelCorpus.Documents["shapes"]);
        using var stream = new MemoryStream();

        // Act
        SvgWriter.Write(document, stream);
        stream.Position = 0;
        var reloaded = SvgReader.Read(stream);

        // Assert
        Assert.Equal(document, reloaded);
    }

    /// <summary>
    ///     Proves that textPath survives a round trip with its path reference, offset, and content, even
    ///     though the renderer does not draw it yet.
    /// </summary>
    [Fact]
    public void Serialization_RoundTrip_TextPath_KeepsHrefOffsetAndContent()
    {
        // Arrange
        var first = SvgReader.Read(SvgModelCorpus.Documents["text"]);

        // Act
        var second = SvgModelTestSupport.RoundTrip(first);
        var textPath = SvgModelTestSupport.First<SvgTextPath>(second.Root)!;

        // Assert
        Assert.Equal("curve", textPath.Href!.Value.Id);
        Assert.Equal(new SvgLength(10, SvgUnit.Percent), textPath.StartOffset);
        Assert.Equal("along", ((SvgTextRun)textPath.Content[0]).Raw);
        Assert.Equal(first, second);
    }

    /// <summary>
    ///     Proves that dropped content is not preserved: unknown elements and foreign-namespace elements are
    ///     reported when read and are absent from the written text, so the reloaded model has no tombstone.
    /// </summary>
    [Fact]
    public void Serialization_RoundTrip_UnknownContent_IsDroppedWithDiagnostics()
    {
        // Arrange
        var first = SvgReader.Read(
            "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:x=\"urn:x\"><widget>w</widget><x:thing/><rect width=\"1\"/></svg>");

        // Act
        var text = SvgWriter.WriteToString(first);
        var second = SvgReader.Read(text);

        // Assert
        Assert.Equal(["svg-unknown-element", "svg-foreign-namespace"], first.Diagnostics.Items.Select(d => d.Code).ToArray());
        Assert.DoesNotContain("widget", text, StringComparison.Ordinal);
        Assert.DoesNotContain("thing", text, StringComparison.Ordinal);
        Assert.Empty(second.Diagnostics.Items);
        Assert.Single(second.Root.Children);
        Assert.IsType<SvgRect>(second.Root.Children[0]);
    }

    /// <summary>Proves that currentColor and the color property are read as values, and that a property the model does not read is ignored.</summary>
    [Fact]
    public void Serialization_Read_CurrentColorAndColor_AreValues()
    {
        // Arrange / Act
        var document = SvgModelTestSupport.LoadBody(
            "<rect fill=\"CurrentColor\" stroke=\"url(#g) currentcolor\" color=\"red\" stop-color=\"currentColor\" display=\"none\" paint-order=\"stroke\"/>");
        var style = ((SvgRect)document.Root.Children[0]).Style;

        // Assert: currentColor is a paint, a paint fallback, and a color keyword; color: currentColor means inherit
        Assert.Same(SvgPaintCurrentColor.Instance, style.Fill.Value);
        Assert.Same(SvgPaintCurrentColor.Instance, ((SvgPaintReference)style.Stroke.Value!).Fallback);
        Assert.Equal(new Rgba32(255, 0, 0, 255), style.Color.Value);
        Assert.Equal(SvgValueKind.CurrentColor, style.StopColor.Kind);
        Assert.Equal(SvgDisplay.None, style.Display.Value);
        Assert.Equal(SvgValueKind.Inherit, ((SvgRect)SvgModelTestSupport.LoadBody("<rect color=\"currentColor\"/>").Root.Children[0]).Style.Color.Kind);
        Assert.Empty(document.Diagnostics.Items);
    }

    /// <summary>Proves that currentColor, the color property, and display survive a write and read.</summary>
    [Fact]
    public void Serialization_RoundTrip_CurrentColorColorAndDisplay_AreKept()
    {
        // Arrange
        var style = new SvgStyle
        {
            Fill = SvgValue<SvgPaint>.Of(SvgPaintCurrentColor.Instance),
            Stroke = SvgValue<SvgPaint>.Of(new SvgPaintReference(new SvgRef<SvgPaintServer>("g"), SvgPaintCurrentColor.Instance)),
            Color = SvgValue<Rgba32>.Of(new Rgba32(1, 2, 3, 255)),
            StopColor = SvgValue<Rgba32>.CurrentColor,
            Display = SvgValue<SvgDisplay>.Of(SvgDisplay.None),
        };

        // Act
        var document = new SvgDocument(new SvgRoot { Children = new EquatableArray<SvgNode>([new SvgGroup { Style = style }]) });
        var reloaded = (SvgGroup)SvgReader.Read(SvgWriter.WriteToString(document)).Root.Children[0];

        // Assert
        Assert.Equal(style, reloaded.Style);
    }
}
