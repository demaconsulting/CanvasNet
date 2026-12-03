using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Files;
using DemaConsulting.CanvasNet.VegaLite;
using DemaConsulting.CanvasNet.Viewer.Imaging;

namespace DemaConsulting.CanvasNet.Viewer.Tests.Imaging;

/// <summary>
///     Unit tests for the Vega-Lite source of the SourceLoader class: detection by suffix and schema, probing a chart,
///     drawing it, the diagnostics, strict mode, and the mapping of the library's failures.
/// </summary>
/// <remarks>A test reads the current directory, so the class is in the Sequential collection.</remarks>
[Collection("Sequential")]
public class SourceLoaderVegaLiteTests
{
    /// <summary>
    ///     A chart of one geoshape mark, which the library does not draw (yet), with a property Vega-Lite does not define.
    /// </summary>
    private const string NoisyChart =
        """
        {
          "$schema": "https://vega.github.io/schema/vega-lite/v5.json",
          "bogus": 4,
          "width": 100,
          "height": 60,
          "data": { "values": [ { "k": "a", "v": 3 } ] },
          "mark": "geoshape",
          "encoding": { "longitude": { "field": "v", "type": "quantitative" } }
        }
        """;

    /// <summary>
    ///     Gets the color of a pixel as a packed value, comparable with <see cref="FixtureFactory.BarColor"/>.
    /// </summary>
    /// <param name="surface">The surface.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The pixel as 0xAARRGGBB.</returns>
    private static uint Rgb(Surface surface, int x, int y)
    {
        var pixel = surface[x, y];
        return ((uint)pixel.A << 24) | ((uint)pixel.R << 16) | ((uint)pixel.G << 8) | pixel.B;
    }

    /// <summary>
    ///     Test that the suffixes <c>.vl.json</c> and <c>.vl</c> and a Vega-Lite schema in a <c>.json</c> file are
    ///     detected as a chart, whatever the text mentions, while other files keep their kind.
    /// </summary>
    [Fact]
    public void SourceLoader_Detect_VegaLiteSuffixesAndSchema_ReturnsVegaLite()
    {
        // Arrange: a chart under each name, one with an SVG start tag in its text, and a plain JSON file
        using var directory = new TempDirectory();
        var suffix = FixtureFactory.WriteText(directory.Path, "chart.vl.json", FixtureFactory.TwoBarChart);
        var upper = FixtureFactory.WriteText(directory.Path, "CHART.VL.JSON", "{}");
        var shortSuffix = FixtureFactory.WriteText(directory.Path, "chart.vl", "{}");
        var schema = FixtureFactory.WriteText(directory.Path, "chart.json", FixtureFactory.TwoBarChart);
        var tagged = FixtureFactory.WriteText(directory.Path, "tagged.vl.json", "{\"title\": \"<svg>\"}");
        var taggedSchema = FixtureFactory.WriteText(
            directory.Path,
            "tagged.json",
            "{\"title\": \"<svg>\", \"$schema\": \"https://vega.github.io/schema/vega-lite/v6.json\"}");

        // Act / Assert: a chart by its suffix (any case), by its extension, or by its schema; never an SVG
        foreach (var path in new[] { suffix, upper, shortSuffix, schema, tagged, taggedSchema })
        {
            Assert.Equal(SourceKind.VegaLite, SourceLoader.Detect(path));
        }

        // The content decides first: a PNG named like a chart is a PNG, and an SVG named .json has no schema
        var png = directory.Combine("fake.vl.json");
        File.WriteAllBytes(png, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        Assert.Equal(SourceKind.Png, SourceLoader.Detect(png));
        Assert.Equal("vega-lite", SourceKind.VegaLite.ToFormatName());
        Assert.True(SourceKind.VegaLite.IsVector());
        Assert.False(SourceKind.VegaLite.IsModel());
        Assert.False(SourceKind.VegaLite.IsDocument());
    }

    /// <summary>
    ///     Test that a Vega specification and a JSON file that is not a Vega-Lite chart are unsupported formats, each with
    ///     a hint that says what is read instead.
    /// </summary>
    [Fact]
    public void SourceLoader_Detect_VegaSchema_IsUnsupported()
    {
        // Arrange: a plain Vega specification, a JSON file without a schema, a JSON file with another schema, and a
        // chart whose schema is beyond the first 4 KiB
        using var directory = new TempDirectory();
        var vega = FixtureFactory.WriteText(directory.Path, "plain.json", "{\"$schema\": \"https://vega.github.io/schema/vega/v5.json\"}");
        var plain = FixtureFactory.WriteText(directory.Path, "data.json", "{\"values\": [1, 2, 3]}");
        var other = FixtureFactory.WriteText(directory.Path, "other.json", "{\"$schema\": \"https://example.org/schema.json\"}");
        var late = FixtureFactory.WriteText(
            directory.Path,
            "late.json",
            "{\"padding\": \"" + new string('x', 5000) + "\", \"$schema\": \"https://vega.github.io/schema/vega-lite/v5.json\"}");

        // Act
        var vegaError = Assert.Throws<ViewerException>(() => SourceLoader.Detect(vega));
        var plainError = Assert.Throws<ViewerException>(() => SourceLoader.Detect(plain));
        var otherError = Assert.Throws<ViewerException>(() => SourceLoader.Detect(other));
        var lateError = Assert.Throws<ViewerException>(() => SourceLoader.Detect(late));

        // Assert: all are unsupported formats; the Vega hint says Vega is not supported, the others say how to name a chart
        Assert.All([vegaError, plainError, otherError, lateError], e => Assert.Equal(ErrorCodes.UnsupportedFormat, e.Code));
        Assert.Contains("Vega specification", vegaError.Message);
        Assert.Contains("Vega is not supported", vegaError.Hint);
        Assert.Contains("not a Vega-Lite chart", plainError.Message);
        Assert.Contains(".vl.json", plainError.Hint);
        Assert.Contains(".vl.json", lateError.Hint);
        Assert.Contains("not a Vega-Lite chart", otherError.Message);
    }

    /// <summary>
    ///     Test that only a top-level <c>$schema</c> string property decides: the schema address in another property, in
    ///     a nested object or in a comment is not a chart, a plain Vega schema is still reported as Vega, and a document
    ///     cut off by the end of the 4 KiB header still gives the properties before the cut.
    /// </summary>
    [Fact]
    public void SourceLoader_Detect_SchemaMustBeATopLevelProperty()
    {
        // Arrange
        const string lite = "https://vega.github.io/schema/vega-lite/v5.json";
        const string vegaUrl = "https://vega.github.io/schema/vega/v5.json";
        using var directory = new TempDirectory();
        var otherProperty = FixtureFactory.WriteText(directory.Path, "other-property.json", "{\"description\": \"see " + lite + "\"}");
        var nested = FixtureFactory.WriteText(directory.Path, "nested.json", "{\"config\": {\"$schema\": \"" + lite + "\"}}");
        var inArray = FixtureFactory.WriteText(directory.Path, "array.json", "[{\"$schema\": \"" + lite + "\"}]");
        var notString = FixtureFactory.WriteText(directory.Path, "not-string.json", "{\"$schema\": [\"" + lite + "\"]}");
        var vegaWithLiteText = FixtureFactory.WriteText(directory.Path, "vega-with-text.json", "{\"title\": \"" + lite + "\", \"$schema\": \"" + vegaUrl + "\"}");
        var topLevel = FixtureFactory.WriteText(directory.Path, "top.json", "{\"$schema\": \"" + lite + "\", \"data\": {\"values\": []}}");
        var afterNested = FixtureFactory.WriteText(directory.Path, "after-nested.json", "{\"config\": {\"a\": [1, {\"b\": 2}]}, \"$schema\": \"" + lite + "\"}");
        var commented = FixtureFactory.WriteText(directory.Path, "commented.json", "\uFEFF// chart\n{ /* c */ \"$schema\": \"" + lite + "\",}");
        var escaped = FixtureFactory.WriteText(directory.Path, "escaped.json", "{\"\\u0024schema\": \"https://vega.github.io/schema/vega-lite/v6.json\"}");
        var cutOff = FixtureFactory.WriteText(
            directory.Path,
            "cut-off.json",
            "{\"$schema\": \"" + lite + "\", \"padding\": \"" + new string('x', 6000) + "\"}");

        // Act / Assert: the address elsewhere is an unsupported JSON file
        foreach (var path in new[] { otherProperty, nested, inArray, notString })
        {
            var error = Assert.Throws<ViewerException>(() => SourceLoader.Detect(path));
            Assert.Equal(ErrorCodes.UnsupportedFormat, error.Code);
            Assert.Contains("not a Vega-Lite chart", error.Message);
        }

        // Assert: a plain Vega schema is Vega whatever else the text mentions
        var vegaError = Assert.Throws<ViewerException>(() => SourceLoader.Detect(vegaWithLiteText));
        Assert.Equal(ErrorCodes.UnsupportedFormat, vegaError.Code);
        Assert.Contains("Vega is not supported", vegaError.Hint);

        // Assert: a top-level $schema is a chart, wherever it is among the properties and however it is written
        foreach (var path in new[] { topLevel, afterNested, commented, escaped, cutOff })
        {
            Assert.Equal(SourceKind.VegaLite, SourceLoader.Detect(path));
        }
    }

    /// <summary>
    ///     Test that probing a chart reports its natural size, four channels, one page, and what the specification declares.
    /// </summary>
    [Fact]
    public void SourceLoader_Probe_VegaLite_ReportsChartFacts()
    {
        // Arrange: a chart with a title, a layer of two marks, a parameter, and inline and named data
        using var directory = new TempDirectory();
        var path = FixtureFactory.WriteText(
            directory.Path,
            "facts.vl.json",
            """
            {
              "$schema": "https://vega.github.io/schema/vega-lite/v5.json",
              "title": "Facts", "datasets": { "limits": [ { "v": 4 } ] },
              "width": 100,
              "height": 50,
              "params": [ { "name": "cutoff", "value": 3 } ],
              "data": { "values": [ { "k": "a", "v": 3 }, { "k": "b", "v": 5 } ] },
              "layer": [
                { "mark": "bar", "encoding": { "x": { "field": "k", "type": "nominal" }, "y": { "field": "v", "type": "quantitative" } } },
                { "mark": { "type": "rule" }, "data": { "name": "limits" } }
              ]
            }
            """);

        // Act
        var info = SourceLoader.Probe(path);

        // Assert: the kind and the sizes, from the library's own measure
        Assert.Equal(SourceKind.VegaLite, info.Format);
        Assert.Equal(new FileInfo(path).Length, info.Bytes);
        Assert.Equal(4, info.Channels);
        Assert.True(info.HasAlpha);
        Assert.True(info.CanDecode);
        Assert.Equal((1, 1, 0), (info.FrameCount, info.PageCount, info.Pages.Count));
        var size = VegaLiteDocument.Open(path).Measure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal((size.Width, size.Height), (info.Width, info.Height));
        Assert.True(info.Width > 100 && info.Height > 50);
        Assert.Empty(info.Modules);
        Assert.Empty(info.Directives);

        // The chart facts, in document order
        var chart = info.Chart!;
        Assert.Equal("Facts", chart.Title);
        Assert.Equal(5, chart.SchemaMajorVersion);
        Assert.Equal(["bar", "rule"], chart.Marks);
        Assert.Equal(["cutoff"], chart.Parameters);
        Assert.Equal(
            ["inline", "name"],
            chart.DataReferences.Select(r => r.Kind));
        Assert.Equal(2, chart.DataReferences[0].Rows);
        Assert.All(chart.DataReferences, r => Assert.Null(r.Url));
    }

    /// <summary>
    ///     Test that a chart is drawn at its natural size over white, with the default bar color at the places the
    ///     layout puts the bars, and that a size option fits the chart sharply.
    /// </summary>
    [Fact]
    public void SourceLoader_Load_VegaLite_RendersInlineChartWithExpectedPixels()
    {
        // Arrange: a two-bar chart with a 200x100 data rectangle (see FixtureFactory.TwoBarChart)
        using var directory = new TempDirectory();
        var path = FixtureFactory.WriteText(directory.Path, "bars.vl.json", FixtureFactory.TwoBarChart);

        // Act
        using var loaded = SourceLoader.Load(path, new SourceOptions());

        // Assert: the natural size, a vector source of one page, no notes, and the render operation
        var surface = loaded.Surface;
        Assert.Equal((loaded.Info.Width, loaded.Info.Height), (surface.Width, surface.Height));
        Assert.True(loaded.IsVector);
        Assert.Equal(1, loaded.Page);
        Assert.Empty(loaded.Diagnostics);
        Assert.Empty(loaded.Echo);
        var operation = Assert.Single(loaded.Operations);
        Assert.Equal("render", operation.Op);
        Assert.Equal(["width", "height", "timeZone"], operation.Fields.Select(f => f.Key));

        // The padding is 5 pixels at the top and the right, the data rectangle is 200x100, and its two bands are 100
        // wide with a bar of 90 in each: the bars span 195 to 105 and 95 to 5 pixels left of the right edge of the
        // rectangle, 3 of the 5 units high for the first and all of it for the second
        var right = surface.Width - 5;
        const uint white = 0xFFFFFFFF;
        const uint opaque = 0xFF000000;
        Assert.Equal(white, Rgb(surface, 0, 0));
        Assert.Equal(FixtureFactory.BarColor | opaque, Rgb(surface, right - 50, 15));
        Assert.Equal(FixtureFactory.BarColor | opaque, Rgb(surface, right - 150, 80));
        Assert.Equal(white, Rgb(surface, right - 150, 15));
        Assert.Equal(white, Rgb(surface, right - 100, 80));

        // Twice the scale is a chart twice the size
        using var doubled = SourceLoader.Load(path, new SourceOptions { Scale = 2 });
        Assert.Equal((surface.Width * 2, surface.Height * 2), (doubled.Surface.Width, doubled.Surface.Height));

        // A background replaces the white and is reported
        using var dark = SourceLoader.Load(path, new SourceOptions { Background = new Rgba32(10, 20, 30, 255) });
        Assert.Equal(0xFF0A141Eu, Rgb(dark.Surface, 0, 0));
        Assert.Contains(("background", "#0A141E"), dark.Operations[0].Fields.Select(f => (f.Key, f.Value)));
    }

    /// <summary>
    ///     Test that a composition is drawn as a chart: the size that probing reports is the size of the drawn picture,
    ///     both charts of an <c>hconcat</c> and both cells of a facet draw their bars, and nothing is reported (so strict
    ///     mode has nothing to refuse).
    /// </summary>
    /// <param name="fixture">The text of the chart.</param>
    /// <param name="minimumWidth">The least width of the picture in pixels.</param>
    [Theory]
    [InlineData(FixtureFactory.TwoChartHConcat, 400)]
    [InlineData(FixtureFactory.TwoColumnFacetChart, 200)]
    public void SourceLoader_Load_VegaLiteComposition_DrawsEveryCellAtTheProbedSizeWithoutDiagnostics(string fixture, int minimumWidth)
    {
        // Arrange
        using var directory = new TempDirectory();
        var path = FixtureFactory.WriteText(directory.Path, "composition.vl.json", fixture);

        // Act
        var info = SourceLoader.Probe(path);
        using var loaded = SourceLoader.Load(path, new SourceOptions());
        using var strict = SourceLoader.Load(path, new SourceOptions { Strict = true });

        // Assert: the probe and the picture agree, the picture holds the cells side by side, and nothing is noted
        var surface = loaded.Surface;
        Assert.Equal((info.Width, info.Height), (surface.Width, surface.Height));
        Assert.Equal((surface.Width, surface.Height), (strict.Surface.Width, strict.Surface.Height));
        Assert.True(surface.Width > minimumWidth);
        Assert.Empty(loaded.Diagnostics);
        Assert.Empty(strict.Diagnostics);

        // Assert: each half of the picture draws bars in the default color (every cell has bars)
        const uint opaqueBar = FixtureFactory.BarColor | 0xFF000000;
        var half = surface.Width / 2;
        var left = 0;
        var right = 0;
        for (var y = 0; y < surface.Height; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                if (Rgb(surface, x, y) != opaqueBar)
                {
                    continue;
                }

                if (x < half)
                {
                    left++;
                }
                else
                {
                    right++;
                }
            }
        }

        Assert.True(left > 0, "no bar in the left half");
        Assert.True(right > 0, "no bar in the right half");
    }

    /// <summary>
    ///     Test that a composition is measured from the library: the probe of a faceted chart is the size of the
    ///     library's own measure, and the chart facts name the mark of its cells.
    /// </summary>
    [Fact]
    public void SourceLoader_Probe_VegaLiteFacet_ReportsTheMeasuredSizeAndTheMarkOfItsCells()
    {
        // Arrange
        using var directory = new TempDirectory();
        var path = FixtureFactory.WriteText(directory.Path, "facet.vl.json", FixtureFactory.TwoColumnFacetChart);

        // Act
        var info = SourceLoader.Probe(path);

        // Assert
        var size = VegaLiteDocument.Open(path).Measure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(SourceKind.VegaLite, info.Format);
        Assert.Equal((size.Width, size.Height), (info.Width, info.Height));
        Assert.Equal(["bar"], info.Chart!.Marks);
    }

    /// <summary>
    ///     Test that the library's warnings and unsupported features are diagnostics, that strict mode turns the
    ///     unsupported feature into an error, and that the failures of the library are mapped to the stable codes.
    /// </summary>
    [Fact]
    public void SourceLoader_Load_VegaLite_MapsDiagnosticsAndStrictErrors()
    {
        // Arrange: a chart with an unknown property and a mark the library does not draw
        using var directory = new TempDirectory();
        var path = FixtureFactory.WriteText(directory.Path, "noisy.vl.json", NoisyChart);

        // Act
        using var loaded = SourceLoader.Load(path, new SourceOptions());
        var strict = Assert.Throws<ViewerException>(() => SourceLoader.Load(path, new SourceOptions { Strict = true }));

        // Assert: the warning and the two unsupported features (the mark and its channel), in document order, each on one line with its location
        var warning = loaded.Diagnostics.Single(d => d.Severity == "warning");
        Assert.Equal(("vega-lite", "vega-lite-warning"), (warning.Source, warning.Code));
        Assert.Contains("vl-unknown-property", warning.Message);
        Assert.Contains("/bogus", warning.Message);
        Assert.Contains($"{path}:", warning.Message);
        var unsupportedNotes = loaded.Diagnostics.Where(d => d.Severity == "unsupported").ToList();
        Assert.Equal(["vl-mark-geoshape", "vl-channel-geo"], unsupportedNotes.Select(d => d.Code));
        var unsupported = unsupportedNotes[0];
        Assert.Equal(("vega-lite", "vl-mark-geoshape"), (unsupported.Source, unsupported.Code));
        Assert.Contains("/mark", unsupported.Message);
        Assert.Contains($"{path}:", unsupported.Message);
        Assert.All(loaded.Diagnostics, d => Assert.DoesNotContain('\n', d.Message));
        Assert.Null(unsupported.Page);

        // Strict: an unsupported-feature error that names the feature and the hint
        Assert.Equal(ErrorCodes.UnsupportedFeature, strict.Code);
        Assert.Contains("vl-mark-geoshape", strict.Message);
        Assert.Contains("strict mode", strict.Hint);
        Assert.IsType<VegaLiteUnsupportedFeatureException>(strict.InnerException);

        // A specification error is a vega-lite-error with the location, on one line
        var broken = FixtureFactory.WriteText(directory.Path, "broken.vl.json", "{\n  \"mark\": \n");
        var syntax = Assert.Throws<ViewerException>(() => SourceLoader.Probe(broken));
        Assert.Equal(ErrorCodes.VegaLiteError, syntax.Code);
        Assert.StartsWith("Vega-Lite specification error: ", syntax.Message);
        Assert.Contains(broken, syntax.Message);
        Assert.DoesNotContain('\n', syntax.Message);
        Assert.IsType<VegaLiteSpecException>(syntax.InnerException);

        // Plain Vega is a specification error when the file is named like a chart
        var vega = FixtureFactory.WriteText(directory.Path, "vega.vl.json", "{\"$schema\": \"https://vega.github.io/schema/vega/v5.json\"}");
        Assert.Equal(ErrorCodes.VegaLiteError, Assert.Throws<ViewerException>(() => SourceLoader.Probe(vega)).Code);

        // A missing file is input-not-found, as for every other kind
        Assert.Equal(ErrorCodes.InputNotFound, Assert.Throws<ViewerException>(() => SourceLoader.Probe(directory.Combine("gone.vl.json"))).Code);
    }

    /// <summary>
    ///     Test that a field without a type is reported as the informational note <c>vega-lite-info</c> (severity <c>info</c>, detail <c>vl-type-inferred</c>, located at the
    ///     channel) that names the field and the inferred type, and that strict mode still draws the chart.
    /// </summary>
    [Fact]
    public void SourceLoader_Load_FieldWithoutType_ReportsInfoNoteAndStrictPasses()
    {
        // Arrange: the chart of issue #165
        using var directory = new TempDirectory();
        var path = FixtureFactory.WriteText(directory.Path, "chart.vl.json", """{ "data": { "values": [ { "a": 1 } ] }, "mark": "bar", "encoding": { "x": { "field": "a" } } }""");

        // Act
        using var loaded = SourceLoader.Load(path, new SourceOptions { Strict = true });

        // Assert: one note for information, no warning, at the channel, naming the field and the type
        var note = Assert.Single(loaded.Diagnostics);
        Assert.Equal(("vega-lite", "info", "vega-lite-info", "vl-type-inferred"), (note.Source, note.Severity, note.Code, note.Detail));
        Assert.Equal("/encoding/x", note.Location?.Pointer);
        Assert.Contains("The field 'a' of the 'x' channel has no type; it is read as nominal", note.Message);
        Assert.Contains($"{path}:", note.Message);
        Assert.True(loaded.Surface.Width > 0);
    }

    /// <summary>
    ///     Test that the failures of the library's render are mapped to <c>vega-lite-error</c>, and to
    ///     <c>budget-exceeded</c> when they report a limit; the texts of the library are pinned here because the
    ///     tool tells the two apart by them.
    /// </summary>
    [Fact]
    public void SourceLoader_Load_VegaLite_MapsLimitFailuresToBudgetExceeded()
    {
        // Arrange: a document and options whose limits the chart exceeds (rows, scene items)
        var document = VegaLiteDocument.Parse(FixtureFactory.TwoBarChart);
        var rows = Assert.Throws<VegaLiteRenderException>(
            () => document.Render(new VegaLiteRenderOptions { Limits = new VegaLiteLimits { MaxDataRows = 1 } }, TestContext.Current.CancellationToken));
        var items = Assert.Throws<VegaLiteRenderException>(
            () => document.Render(new VegaLiteRenderOptions { Limits = new VegaLiteLimits { MaxSceneItems = 2 } }, TestContext.Current.CancellationToken));
        var other = new VegaLiteRenderException("Data file 'x.csv' is missing.");

        // Act
        var mappedRows = SourceLoader.MapVegaLiteRender(rows);
        var mappedItems = SourceLoader.MapVegaLiteRender(items);
        var mappedOther = SourceLoader.MapVegaLiteRender(other);

        // Assert: a limit is a budget error with a hint and the library's exception as the cause; anything else is an error of the chart
        Assert.Equal(ErrorCodes.BudgetExceeded, mappedRows.Code);
        Assert.Equal(ErrorCodes.BudgetExceeded, mappedItems.Code);
        Assert.Contains("exceeds a limit", mappedRows.Message);
        Assert.NotNull(mappedRows.Hint);
        Assert.Same(rows, mappedRows.InnerException);
        Assert.Equal(ErrorCodes.VegaLiteError, mappedOther.Code);
        Assert.Equal("Vega-Lite render error: Data file 'x.csv' is missing.", mappedOther.Message);
        Assert.Null(mappedOther.Hint);
    }

    /// <summary>
    ///     Test that a chart that paints more than <see cref="VegaLiteLimits.MaxPaintedPixels"/> is <c>budget-exceeded</c> as well: the message of the library names
    ///     <c>VegaLiteLimits.MaxPaintedPixels</c>, which is the text the mapping recognizes, so the tool cannot report it as an error of the chart.
    /// </summary>
    [Fact]
    public void SourceLoader_Load_VegaLite_MapsPaintLimitFailureToBudgetExceeded()
    {
        // Arrange: a chart whose first filled item already covers more pixels than the limit allows
        var document = VegaLiteDocument.Parse(FixtureFactory.TwoBarChart);
        var painted = Assert.Throws<VegaLiteRenderException>(
            () => document.Render(new VegaLiteRenderOptions { Limits = new VegaLiteLimits { MaxPaintedPixels = 10 } }, TestContext.Current.CancellationToken));

        // Act
        var mapped = SourceLoader.MapVegaLiteRender(painted);

        // Assert
        Assert.Contains("VegaLiteLimits.MaxPaintedPixels", painted.Message);
        Assert.Equal(ErrorCodes.BudgetExceeded, mapped.Code);
        Assert.Contains("exceeds a limit", mapped.Message);
        Assert.NotNull(mapped.Hint);
        Assert.Same(painted, mapped.InnerException);
    }

    /// <summary>
    ///     Test that the limits of the views of a composition, which the library names as <c>the limit (MaxViews)</c>, are
    ///     <c>budget-exceeded</c> as well: this pins the second text form that the mapping recognizes.
    /// </summary>
    [Theory]
    [InlineData(FixtureFactory.TwoChartHConcat)]
    [InlineData(FixtureFactory.TwoColumnFacetChart)]
    public void SourceLoader_Load_VegaLite_MapsCompositionLimitFailuresToBudgetExceeded(string fixture)
    {
        // Arrange: a composition of more views than the limit allows
        var document = VegaLiteDocument.Parse(fixture);
        var inner = Assert.Throws<VegaLiteRenderException>(
            () => document.Render(new VegaLiteRenderOptions { Limits = new VegaLiteLimits { MaxViews = 1 } }, TestContext.Current.CancellationToken));

        // Act
        var mapped = SourceLoader.MapVegaLiteRender(inner);

        // Assert: a budget error with a hint and the library's exception as the cause
        Assert.Equal(ErrorCodes.BudgetExceeded, mapped.Code);
        Assert.Contains("exceeds a limit", mapped.Message);
        Assert.NotNull(mapped.Hint);
        Assert.Same(inner, mapped.InnerException);
    }

    /// <summary>
    ///     Test that a chart that lays out larger than the maximum image size is a size-limit error, not an unexpected
    ///     exception.
    /// </summary>
    [Fact]
    public void SourceLoader_Probe_VegaLiteLargerThanMaximum_IsSizeLimit()
    {
        // Arrange: a chart whose data rectangle is wider than the maximum image size
        using var directory = new TempDirectory();
        var path = FixtureFactory.WriteText(
            directory.Path,
            "wide.vl.json",
            "{\"width\": 9000, \"height\": 50, \"data\": {\"values\": [{\"k\": \"a\", \"v\": 1}]}, \"mark\": \"bar\", "
            + "\"encoding\": {\"x\": {\"field\": \"k\", \"type\": \"nominal\"}, \"y\": {\"field\": \"v\", \"type\": \"quantitative\"}}}");

        // Act
        var exception = Assert.Throws<ViewerException>(() => SourceLoader.Probe(path));

        // Assert: size-limit, on one line, with a hint
        Assert.Equal(ErrorCodes.SizeLimit, exception.Code);
        Assert.Contains(path, exception.Message);
        Assert.DoesNotContain('\n', exception.Message);
        Assert.NotNull(exception.Hint);
    }

    /// <summary>
    ///     Test that a specification longer than the limit of the library is corrupt input, as it is for a SCAD model.
    /// </summary>
    [Fact]
    public void SourceLoader_Probe_VegaLiteSourceBeyondLimit_IsCorruptInput()
    {
        // Arrange: a chart with a string of more characters than the default source limit (4 MiB)
        using var directory = new TempDirectory();
        var path = FixtureFactory.WriteText(
            directory.Path,
            "huge.vl.json",
            "{\"description\": \"" + new string('x', VegaLiteLimits.Default.MaxSourceLength + 10) + "\"}");

        // Act
        var exception = Assert.Throws<ViewerException>(() => SourceLoader.Probe(path));

        // Assert
        Assert.Equal(ErrorCodes.CorruptInput, exception.Code);
        Assert.Contains("limit", exception.Message);
        Assert.DoesNotContain('\n', exception.Message);
    }

    /// <summary>
    ///     Test that the limits of the specification parser (the depth of the nesting and the length of a string) are
    ///     <c>vega-lite-error</c> of the specification, as the nesting limit of the SCAD parser is a <c>scad-error</c>,
    ///     while only the limits of the layout and the render are <c>budget-exceeded</c>.
    /// </summary>
    [Fact]
    public void SourceLoader_Probe_VegaLiteParserLimits_AreSpecificationErrors()
    {
        // Arrange: a specification nested deeper than the default depth limit, and one with a string over the length limit
        using var directory = new TempDirectory();
        var depth = VegaLiteLimits.Default.MaxJsonDepth + 10;
        var deep = FixtureFactory.WriteText(
            directory.Path,
            "deep.vl.json",
            "{\"x\":" + new string('[', depth) + new string(']', depth) + "}");
        var longText = FixtureFactory.WriteText(
            directory.Path,
            "string.vl.json",
            "{\"description\": \"" + new string('x', VegaLiteLimits.Default.MaxStringLength + 10) + "\"}");

        // Act
        var deepError = Assert.Throws<ViewerException>(() => SourceLoader.Probe(deep));
        var longError = Assert.Throws<ViewerException>(() => SourceLoader.Probe(longText));

        // Assert: specification errors that name the limit, on one line, with the library's exception as the cause
        Assert.All([deepError, longError], e =>
        {
            Assert.Equal(ErrorCodes.VegaLiteError, e.Code);
            Assert.StartsWith("Vega-Lite specification error: ", e.Message);
            Assert.Contains("limit", e.Message);
            Assert.DoesNotContain('\n', e.Message);
            Assert.IsType<VegaLiteSpecException>(e.InnerException);
        });
    }

    /// <summary>
    ///     Test that an argument failure of the library's render is a <c>vega-lite-error</c> and never an unexpected
    ///     exception (which the entry point reports as a usage error), and that an argument failure of the measure is a
    ///     <c>size-limit</c> only when it reports the size of the chart.
    /// </summary>
    [Fact]
    public void SourceLoader_RenderAndMeasureChart_MapArgumentFailures()
    {
        // Arrange: the argument failures the library can throw: any ArgumentException, and the size check of the options
        var itemName = "item";
        var optionsName = "options";
        var argument = new ArgumentException("The stroke is not valid.", itemName);
        var range = new ArgumentOutOfRangeException(itemName, 1e300, "The value is out of range.");
        var size = new ArgumentOutOfRangeException(optionsName, 1.0, "The scale gives a size of 9000 by 50; each side must be between 1 and 8192.");

        // Act
        var render = Assert.Throws<ViewerException>(() => SourceLoader.RenderChart(() => throw argument, "chart.vl.json"));
        var renderRange = Assert.Throws<ViewerException>(() => SourceLoader.RenderChart(() => throw range, "chart.vl.json"));
        var measure = Assert.Throws<ViewerException>(() => SourceLoader.MeasureChart(() => throw argument, "chart.vl.json"));
        var measureRange = Assert.Throws<ViewerException>(() => SourceLoader.MeasureChart(() => throw range, "chart.vl.json"));
        var measureSize = Assert.Throws<ViewerException>(() => SourceLoader.MeasureChart(() => throw size, "chart.vl.json"));
        var mappedLimit = Assert.Throws<ViewerException>(
            () => SourceLoader.RenderChart(() => throw new VegaLiteRenderException("There are more rows than the limit of 1 (MaxDataRows)."), "chart.vl.json"));

        // Assert: a render argument failure is an error of the chart, with the exception as the cause
        Assert.Equal(ErrorCodes.VegaLiteError, render.Code);
        Assert.Equal("Vega-Lite render error: The stroke is not valid. (Parameter 'item')", render.Message);
        Assert.Same(argument, render.InnerException);
        Assert.Equal(ErrorCodes.VegaLiteError, renderRange.Code);

        // Assert: only the size check of the options is a size-limit; every other argument failure is an error of the chart
        Assert.Equal(ErrorCodes.VegaLiteError, measure.Code);
        Assert.Equal(ErrorCodes.VegaLiteError, measureRange.Code);
        Assert.Equal(ErrorCodes.SizeLimit, measureSize.Code);
        Assert.NotNull(measureSize.Hint);

        // Assert: the failures of the library keep their mapping through the render
        Assert.Equal(ErrorCodes.BudgetExceeded, mappedLimit.Code);
    }

    /// <summary>
    ///     Test that a chart whose domain overflows a double (and so has no ticks) is measured like any other chart and is
    ///     not mistaken for a chart that is too large (<c>size-limit</c>).
    /// </summary>
    [Fact]
    public void SourceLoader_Probe_VegaLiteOverflowingDomain_IsNotSizeLimit()
    {
        // Arrange: a quantitative field whose extent is wider than the double range
        using var directory = new TempDirectory();
        var path = FixtureFactory.WriteText(
            directory.Path,
            "overflow.vl.json",
            "{\"width\": 200, \"height\": 100, \"data\": {\"values\": [{\"v\": -1e308}, {\"v\": 1e308}]}, \"mark\": \"point\", "
            + "\"encoding\": {\"y\": {\"field\": \"v\", \"type\": \"quantitative\"}}}");

        // Act
        var info = SourceLoader.Probe(path);

        // Assert: the chart is measured at a size that fits the surface limits (the axis has no ticks to lay out)
        Assert.InRange(info.Width, 1, Surface.MaxDimension);
        Assert.InRange(info.Height, 1, Surface.MaxDimension);
    }

    /// <summary>
    ///     Compares the pixels of two surfaces.
    /// </summary>
    /// <param name="expected">The expected surface.</param>
    /// <param name="actual">The actual surface.</param>
    /// <returns><see langword="true"/> when both have the same size and the same pixels.</returns>
    private static bool SamePixels(Surface expected, Surface actual)
    {
        if (expected.Width != actual.Width || expected.Height != actual.Height)
        {
            return false;
        }

        for (var y = 0; y < expected.Height; y++)
        {
            if (!expected.GetRowSpanBytes(y).SequenceEqual(actual.GetRowSpanBytes(y)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    ///     Test that a chart whose rows are in a CSV file beside its specification is measured and drawn from the folder of
    ///     the specification, whatever the current directory is, exactly like the same chart with inline rows, and that the
    ///     chart facts name the file.
    /// </summary>
    [Fact]
    public void SourceLoader_Probe_VegaLiteLocalDataIsMeasuredFromSpecFolder()
    {
        // Arrange: the specification and its data file in a sub folder, and the inline chart as the reference
        using var directory = new TempDirectory();
        var path = FixtureFactory.WriteText(directory.Path, "charts/bars.vl.json", FixtureFactory.TwoBarFileChart);
        FixtureFactory.WriteText(directory.Path, "charts/bars.csv", FixtureFactory.TwoBarCsv);
        var inline = FixtureFactory.WriteText(directory.Path, "inline.vl.json", FixtureFactory.TwoBarChart);
        Assert.NotEqual(Path.GetDirectoryName(Path.GetFullPath(path)), Path.GetFullPath(Directory.GetCurrentDirectory()));

        // Act
        var info = SourceLoader.Probe(path);
        var reference = SourceLoader.Probe(inline);
        using var loaded = SourceLoader.Load(path, new SourceOptions());
        using var expected = SourceLoader.Load(inline, new SourceOptions());

        // Assert: the same natural size and the same pixels as the inline chart, and no diagnostic
        Assert.Equal((reference.Width, reference.Height), (info.Width, info.Height));
        Assert.True(SamePixels(expected.Surface, loaded.Surface));
        Assert.Empty(loaded.Diagnostics);

        // Assert: the chart facts describe the text only, so they name the file
        var data = Assert.Single(info.Chart!.DataReferences);
        Assert.Equal(("url", "bars.csv"), (data.Kind, data.Url));
    }

    /// <summary>
    ///     Test that a local data file that is missing or not valid text is a <c>vega-lite-error</c> in lenient and strict
    ///     mode (never an empty chart), that remote data is only a diagnostic (and an <c>unsupported-feature</c> error
    ///     with strict) and is never fetched.
    /// </summary>
    [Fact]
    public void SourceLoader_Load_VegaLiteMissingDataMapsToVegaLiteError()
    {
        // Arrange: charts that name a missing file, a file of invalid UTF-8, and a remote url
        using var directory = new TempDirectory();
        string Chart(string url) => FixtureFactory.TwoBarFileChart.Replace("bars.csv", url, StringComparison.Ordinal);
        var missing = FixtureFactory.WriteText(directory.Path, "charts/missing.vl.json", Chart("gone.csv"));
        var invalid = FixtureFactory.WriteText(directory.Path, "charts/invalid.vl.json", Chart("bad.csv"));
        var remote = FixtureFactory.WriteText(directory.Path, "charts/remote.vl.json", Chart("https://example.invalid/bars.csv"));
        File.WriteAllBytes(directory.Combine("charts/bad.csv"), [0x6B, 0x0A, 0xFF, 0xFE, 0x0A]);

        // Act / Assert: each is a located error of the chart on one line, whether it is probed or loaded, strict or not
        foreach (var (path, expected) in new[] { (missing, "was not found"), (invalid, "is not valid UTF-8") })
        {
            var probe = Assert.Throws<ViewerException>(() => SourceLoader.Probe(path));
            var load = Assert.Throws<ViewerException>(() => SourceLoader.Load(path, new SourceOptions()));
            var strict = Assert.Throws<ViewerException>(() => SourceLoader.Load(path, new SourceOptions { Strict = true }));
            foreach (var error in new[] { probe, load, strict })
            {
                Assert.Equal(ErrorCodes.VegaLiteError, error.Code);
                Assert.StartsWith("Vega-Lite render error: ", error.Message);
                Assert.Contains(expected, error.Message);
                Assert.DoesNotContain('\n', error.Message);
                Assert.IsType<VegaLiteRenderException>(error.InnerException);
            }
        }

        // Assert: remote data is reported (not fetched) and the chart is empty; strict mode makes it an error
        using var loaded = SourceLoader.Load(remote, new SourceOptions());
        Assert.Equal(["vl-data-remote-url"], loaded.Diagnostics.Select(d => d.Code));
        var remoteStrict = Assert.Throws<ViewerException>(() => SourceLoader.Load(remote, new SourceOptions { Strict = true }));
        Assert.Equal(ErrorCodes.UnsupportedFeature, remoteStrict.Code);
        Assert.Contains("vl-data-remote-url", remoteStrict.Message);
    }

    /// <summary>
    ///     Test that, under a policy confined to the folder of the specification, a data file beside the folder is the
    ///     error <c>file-access-denied</c>, whether the chart is probed with the policy or loaded, strict or not: the
    ///     probe, which measures the chart and so reads its data, is judged by the policy too.
    /// </summary>
    [Fact]
    public void SourceLoader_Load_VegaLiteDataOutsideTheRoots_ThrowsFileAccessDenied()
    {
        // Arrange
        using var directory = new TempDirectory();
        string Chart(string url) => FixtureFactory.TwoBarFileChart.Replace("bars.csv", url, StringComparison.Ordinal);
        var outside = FixtureFactory.WriteText(directory.Path, "charts/outside.vl.json", Chart("../secret.csv"));
        FixtureFactory.WriteText(directory.Path, "secret.csv", FixtureFactory.TwoBarCsv);
        var policy = FileAccessPolicy.UnderRoots(directory.Combine("charts"));

        // Act
        var probe = Assert.Throws<ViewerException>(() => SourceLoader.Probe(outside, policy));
        var probeInput = Assert.Throws<ViewerException>(() => SourceLoader.Probe(InputReference.Parse(outside), policy));
        var load = Assert.Throws<ViewerException>(() => SourceLoader.Load(outside, new SourceOptions { FileAccess = policy }));
        var strict = Assert.Throws<ViewerException>(() => SourceLoader.Load(outside, new SourceOptions { FileAccess = policy, Strict = true }));

        // Assert
        foreach (var error in new[] { probe, probeInput, load, strict })
        {
            Assert.Equal(ErrorCodes.FileAccessDenied, error.Code);
            Assert.Contains("denied by the file-access policy 'roots'", error.Message);
            Assert.DoesNotContain('\n', error.Message);
            Assert.IsType<VegaLiteRenderException>(error.InnerException);
        }
    }

    /// <summary>
    ///     Test, through the public APIs, that a chart whose data file lies outside the roots never has that file opened
    ///     under the policy: probing with the policy, loading with it, and rendering with the viewer all fail with the
    ///     denial before the open (the denial carries no real path, which is set only once a file is open, and on
    ///     Windows the data file is held without sharing, so any open would fail differently), and facts probed under
    ///     another policy are refused with <c>usage-error</c> instead of being loaded with this one.
    /// </summary>
    [Fact]
    public void SourceLoader_VegaLiteDataOutsideTheRoots_IsNeverOpenedUnderThePolicy()
    {
        // Arrange: the facts of the default probe are taken first, while the data file can still be read
        using var directory = new TempDirectory();
        var chart = FixtureFactory.WriteText(
            directory.Path,
            "charts/outside.vl.json",
            FixtureFactory.TwoBarFileChart.Replace("bars.csv", "../secret.csv", StringComparison.Ordinal));
        var secret = FixtureFactory.WriteText(directory.Path, "secret.csv", FixtureFactory.TwoBarCsv);
        var policy = FileAccessPolicy.UnderRoots(directory.Combine("charts"));
        var probedUnderDefault = SourceLoader.Probe(chart);
        using var held = OperatingSystem.IsWindows() ? new FileStream(secret, FileMode.Open, FileAccess.Read, FileShare.None) : null;

        // Act
        var probe = Assert.Throws<ViewerException>(() => SourceLoader.Probe(chart, policy));
        var load = Assert.Throws<ViewerException>(() => SourceLoader.Load(chart, new SourceOptions { FileAccess = policy }));
        var render = Assert.ThrowsAny<Exception>(() => CanvasNetViewer.Render(chart, new ViewerRenderOptions { FileAccess = policy }));
        var mismatched = Assert.Throws<ViewerException>(() => SourceLoader.Load(probedUnderDefault, new SourceOptions { FileAccess = policy }));

        // Assert
        Assert.Equal(ErrorCodes.FileAccessDenied, probe.Code);
        Assert.Equal(ErrorCodes.FileAccessDenied, load.Code);
        foreach (var error in new Exception[] { probe, load, render })
        {
            var denial = FindDenial(error);
            Assert.NotNull(denial);
            Assert.Equal(FileReferenceFailureKind.AccessDenied, denial.Kind);
            Assert.Null(denial.RealPath);
        }

        Assert.Equal(ErrorCodes.UsageError, mismatched.Code);
        Assert.Same(FileAccessPolicy.AllowAll, probedUnderDefault.FileAccess);
        Assert.Same(policy, SourceLoader.Probe(FixtureFactory.WriteText(directory.Path, "charts/inline.vl.json", FixtureFactory.TwoBarChart), policy).FileAccess);
    }

    /// <summary>
    ///     Finds the file-access denial in the chain of inner exceptions.
    /// </summary>
    /// <param name="exception">The outermost exception.</param>
    /// <returns>The denial, or <see langword="null"/>.</returns>
    private static FileReferenceException? FindDenial(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is FileReferenceException denial)
            {
                return denial;
            }
        }

        return null;
    }

    /// <summary>
    ///     Test that, under the default policy, a data file beside the folder of the specification is read.
    /// </summary>
    [Fact]
    public void SourceLoader_Load_VegaLiteDataInTheParentFolder_IsReadByDefault()
    {
        // Arrange
        using var directory = new TempDirectory();
        var path = FixtureFactory.WriteText(
            directory.Path,
            "charts/outside.vl.json",
            FixtureFactory.TwoBarFileChart.Replace("bars.csv", "../secret.csv", StringComparison.Ordinal));
        FixtureFactory.WriteText(directory.Path, "secret.csv", FixtureFactory.TwoBarCsv);

        // Act
        var info = SourceLoader.Probe(path);
        using var loaded = SourceLoader.Load(path, new SourceOptions { Strict = true });

        // Assert
        Assert.True(info.Width > 0);
        Assert.Empty(loaded.Diagnostics);
    }

    /// <summary>
    ///     Test that the library's data failures are mapped from the real exceptions: a data limit is
    ///     <c>budget-exceeded</c> (rows of a file, bytes of a file) and every other data failure is a
    ///     <c>vega-lite-error</c>; the texts of the library are pinned here because the tool tells the two apart by them.
    /// </summary>
    [Fact]
    public void SourceLoader_Load_VegaLiteDataLimitMapsToBudgetExceeded()
    {
        // Arrange: a file-backed chart opened from its path, and limits that its file exceeds
        using var directory = new TempDirectory();
        var path = FixtureFactory.WriteText(directory.Path, "bars.vl.json", FixtureFactory.TwoBarFileChart);
        FixtureFactory.WriteText(directory.Path, "bars.csv", FixtureFactory.TwoBarCsv);
        var document = VegaLiteDocument.Open(path);
        var rows = Assert.Throws<VegaLiteRenderException>(
            () => document.Render(new VegaLiteRenderOptions { Limits = new VegaLiteLimits { MaxDataRows = 1 } }, TestContext.Current.CancellationToken));
        var bytes = Assert.Throws<VegaLiteRenderException>(
            () => document.Render(new VegaLiteRenderOptions { Limits = new VegaLiteLimits { MaxDataBytes = 3 } }, TestContext.Current.CancellationToken));
        var missing = Assert.Throws<VegaLiteRenderException>(
            () => VegaLiteDocument.Parse(FixtureFactory.TwoBarFileChart).Render(cancellationToken: TestContext.Current.CancellationToken));

        // Act
        var mappedRows = SourceLoader.MapVegaLiteRender(rows);
        var mappedBytes = SourceLoader.MapVegaLiteRender(bytes);
        var mappedMissing = SourceLoader.MapVegaLiteRender(missing);

        // Assert: limits are budget errors that name the limit; a document without a data folder is an error of the chart
        Assert.Equal(ErrorCodes.BudgetExceeded, mappedRows.Code);
        Assert.Contains("MaxDataRows", mappedRows.Message);
        Assert.Equal(ErrorCodes.BudgetExceeded, mappedBytes.Code);
        Assert.Contains("MaxDataBytes", mappedBytes.Message);
        Assert.Same(bytes, mappedBytes.InnerException);
        Assert.Equal(ErrorCodes.VegaLiteError, mappedMissing.Code);
        Assert.Contains("no base directory, data path or file resolver", mappedMissing.Message);
    }
}
