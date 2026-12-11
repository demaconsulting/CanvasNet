using DemaConsulting.CanvasNet.VegaLite.SpecModel;

namespace DemaConsulting.CanvasNet.VegaLite.Tests.SpecModel;

/// <summary>
///     Unit tests for <see cref="FeatureCatalog"/>, the list of recognized-but-unsupported constructs with stable
///     identifiers.
/// </summary>
public class FeatureCatalogTests
{
    /// <summary>The shape names and paths that a mark may name.</summary>
    private static readonly string[] KnownShapes =
    [
        "circle", "square", "cross", "diamond", "arrow", "wedge", "triangle", "triangle-up", "triangle-down", "triangle-left", "triangle-right", "stroke", "M0,0L1,1Z", "M-1,-1 h2 v2 h-2 z",
    ];

    /// <summary>The report of a sort that the renderer does not apply.</summary>
    private static readonly string[] SortReportIds = ["vl-encoding-sort"];
    /// <summary>
    ///     Parses a specification and lists the findings of the catalog as identifier and pointer pairs.
    /// </summary>
    /// <param name="json">The specification text.</param>
    /// <returns>The findings in the order the catalog returns them.</returns>
    private static List<(string Id, string Pointer)> Visit(string json) =>
        FeatureCatalog.Visit(SpecParser.Parse(json)).Select(r => (r.Id, r.Location.Pointer)).ToList();

    /// <summary>
    ///     Validates that every recognized-but-unsupported construct of an original specification is reported with its
    ///     stable identifier at the right pointer, in document order, and that supported and ignored constructs are not.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_RecognizedUnsupportedPropertiesReturnsStableIds()
    {
        // Arrange: one construct per line, so that document order is easy to follow; tooltip is accepted silently
        const string json = """
            {
              "$schema": "https://vega.github.io/schema/vega-lite/v4.json",
              "title": { "text": { "expr": "'t'" } },
              "autosize": "fit",
              "params": [
                { "name": "v", "value": 1 },
                { "name": "s", "select": "interval" }
              ],
              "projection": { "type": "mercator" },
              "data": { "url": "sales.csv", "format": { "type": "csv", "parse": { "d": "date:'%d/%m/%Y'", "n": "number" } } },
              "transform": [
                { "calculate": "datum.a * 2", "as": "b" },
                { "filter": "datum.b > 1" },
                { "regression": "n", "on": "a" }
              ],
              "mark": "geoshape",
              "encoding": {
                "x": { "field": "d", "type": "temporal", "timeUnit": "year" },
                "y": { "field": "n", "type": "quantitative", "aggregate": "sum", "bin": true, "stack": "zero", "sort": "-x", "condition": { "param": "s", "value": 1 } },
                "color": { "field": "c", "type": "nominal", "bin": true, "scale": { "type": "log", "scheme": "x" }, "legend": { "encode": {} } },
                "longitude": { "field": "lon", "type": "quantitative" },
                "latitude": { "field": "lat", "type": "quantitative" },
                "tooltip": { "field": "c" }
              }
            }
            """;

        // Act
        var reports = FeatureCatalog.Visit(SpecParser.Parse(json, "all.json"));

        // Assert: stable identifiers at exact pointers, in document order
        Assert.Equal(
            [
                ("vl-schema-version", "/$schema"),
                ("vl-projection", "/projection"),
                ("vl-mark-geoshape", "/mark"),
                ("vl-encoding-sort-ignored", "/encoding/y/sort"),
                ("vl-encoding-condition", "/encoding/y/condition"),
                ("vl-scale-type-ignored", "/encoding/color/scale/type"),
                ("vl-guide-encode", "/encoding/color/legend/encode"),
                ("vl-channel-geo", "/encoding/longitude"),
                ("vl-channel-geo", "/encoding/latitude"),
            ],
            reports.Select(r => (r.Id, r.Location.Pointer)));

        // Assert: only the schema version, the ignored sort and the ignored scale type are warnings; every other report is an unsupported feature; all carry positions and the file
        Assert.Equal(
            ["vl-schema-version", "vl-encoding-sort-ignored", "vl-scale-type-ignored"],
            reports.Where(r => r.Kind == FeatureReportKind.Warning).Select(r => r.Id));
        Assert.All(
            reports.Where(r => r.Id is not ("vl-schema-version" or "vl-encoding-sort-ignored" or "vl-scale-type-ignored")),
            r => Assert.Equal(FeatureReportKind.UnsupportedFeature, r.Kind));
        Assert.All(reports, r => Assert.True(r.Location.Line >= 1 && r.Location.Column >= 1 && r.Message.Length > 0));
        Assert.All(reports, r => Assert.Equal("all.json", r.Location.File));
        Assert.Equal((2, 14), (reports[0].Location.Line, reports[0].Location.Column));
    }

    /// <summary>
    ///     Validates that a specification that uses only supported constructs produces no reports at all.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_SupportedSpecificationHasNoReports()
    {
        // Arrange: bar and friends, supported channels with field, value and datum forms, supported scale and axis properties
        const string json = """
            {
              "$schema": "https://vega.github.io/schema/vega-lite/v6.json",
              "title": { "text": "Widgets", "subtitle": "per day", "anchor": "start" },
              "width": 300, "height": { "step": 20 }, "padding": 5, "autosize": "pad", "background": "white",
              "data": { "values": [ { "k": "a", "v": 1 }, { "k": "b", "v": 2 } ] },
              "mark": { "type": "bar", "color": "red" },
              "encoding": {
                "x": { "field": "k", "type": "nominal", "scale": { "type": "band", "padding": 0.2 }, "axis": { "labelAngle": 0, "grid": false, "title": null }, "sort": "descending" },
                "y": { "field": "v", "type": "quantitative", "stack": null, "scale": { "zero": true, "nice": true, "domain": [0, 10], "range": [100, 0] }, "axis": { "tickCount": 5, "format": ".1f" } },
                "color": { "value": "steelblue" },
                "opacity": { "datum": 0.5 },
                "size": { "value": 5, "legend": null },
                "fill": { "field": "k", "type": "nominal", "legend": null },
                "stroke": { "field": "k", "type": "nominal", "scale": null },
                "tooltip": { "field": "v" }, "href": { "value": "x" }, "description": { "value": "d" }, "key": { "field": "k" }
              }
            }
            """;

        // Act
        var reports = Visit(json);

        // Assert
        Assert.Empty(reports);
    }

    /// <summary>
    ///     Validates that remote data (every scheme other than a local <c>file:</c> URI, and network paths) reports
    ///     <c>vl-data-remote-url</c> at the data object and that a local path (relative, absolute, a drive path or a
    ///     <c>file:</c> URI without a host) reports nothing.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_RemoteUrlsRemainVlDataRemoteUrl()
    {
        // Arrange: every scheme the contract names, UNC and network paths, then local paths of every form
        string[] remote =
        [
            "http://example.org/a.csv", "https://example.org/a.csv", "ftp://host/a.csv", "file://server/share/a.csv",
            "data:text/csv,a", "javascript:alert(1)", "//server/share/a.csv", "\\\\server\\share\\a.csv",
            "file://localhost/a.csv", "FILE://host/a.csv",
        ];
        string[] local =
        [
            "a.csv", "data/a.csv", "../a.csv", "C:\\data\\a.csv", "/etc/hosts", "/a.csv", "\\windows\\system32\\a.csv",
            "C:a.csv", "d:/data/a.csv", "file:///etc/hosts", "file:/etc/hosts",
        ];
        var layers = string.Join(",", remote.Concat(local).Select(u => "{\"data\":{\"url\":" + System.Text.Json.JsonSerializer.Serialize(u) + "}}"));

        // Act
        var reports = FeatureCatalog.Visit(SpecParser.Parse("{\"layer\":[" + layers + "]}"));

        // Assert: remote urls first (they come first in the text), each at its data object and never a warning
        var remoteReports = reports.Where(r => r.Id == "vl-data-remote-url").ToList();
        Assert.Equal(remote.Length, remoteReports.Count);
        Assert.Equal(
            Enumerable.Range(0, remote.Length).Select(i => $"/layer/{i}/data"),
            remoteReports.Select(r => r.Location.Pointer));
        Assert.All(remoteReports, r => Assert.Equal(FeatureReportKind.UnsupportedFeature, r.Kind));
        Assert.Contains("never fetched", remoteReports[0].Message, StringComparison.Ordinal);

        // Assert: local urls are supported and report nothing (the layer composition itself is drawn and not reported)
        Assert.All(reports, r => Assert.Equal("vl-data-remote-url", r.Id));
    }

    /// <summary>
    ///     Validates that relative local urls, the file formats, parse maps, JSON properties, named datasets and sequences
    ///     are supported and report nothing, so that strict mode accepts them.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_LocalUrlsAndPhase4FormatsAreSupported()
    {
        // Arrange: each supported Phase 4 source form in its own layer
        const string json = """
            { "layer": [
              { "data": { "url": "a.csv" } },
              { "data": { "url": "dir/a.tsv", "format": { "type": "tsv" } } },
              { "data": { "url": "a.txt", "format": { "type": "dsv", "delimiter": ";" } } },
              { "data": { "url": "a.json", "format": { "type": "json", "property": "rows.items", "parse": { "d": "date", "n": "number", "b": "boolean", "s": "string" } } } },
              { "data": { "url": "a.csv", "format": { "parse": "auto" } } },
              { "data": { "url": "a.csv", "format": { "parse": null } } },
              { "data": { "name": "t" } },
              { "data": { "sequence": { "start": 0, "stop": 3, "step": 1, "as": "x" } } }
            ] }
            """;

        // Act
        var reports = FeatureCatalog.Visit(SpecParser.Parse(json));

        // Assert
        Assert.Empty(reports);
    }

    /// <summary>
    ///     Validates that a custom date format of a parse map is supported (the data stage applies it), so that the feature
    ///     catalog reports nothing for it and the retired identifier <c>vl-data-parse-date-format</c> never appears.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_CustomDateFormatIsSupportedAndReportsNothing()
    {
        // Arrange
        const string json = """
            { "data": { "url": "a.csv", "format": { "parse": {
              "a": "date", "b": "date:'%d/%m/%Y'", "c": "utc:'%Y%m%d'", "d": "number"
            } } } }
            """;

        // Act
        var reports = FeatureCatalog.Visit(SpecParser.Parse(json, "dates.json"));

        // Assert: nothing is unsupported, so a strict render would not stop here
        Assert.Empty(reports);
        Assert.DoesNotContain(reports, r => r.Id == "vl-data-parse-date-format");
    }

    /// <summary>
    ///     Validates the url classification of remote data: schemes other than a local <c>file:</c> URI, <c>file:</c>
    ///     URIs with a host, and network paths are remote; relative, absolute and drive paths and local <c>file:</c> URIs
    ///     are local, on every operating system.
    /// </summary>
    /// <param name="url">The URL as written.</param>
    /// <param name="expected">Whether the URL names remote data.</param>
    [Theory]
    [InlineData("http://example.org/a.csv", true)]
    [InlineData("HTTPS://example.org/a.csv", true)]
    [InlineData("file:///etc/passwd", false)]
    [InlineData("data:text/csv,a", true)]
    [InlineData("javascript:alert(1)", true)]
    [InlineData("ftp://host/a.csv", true)]
    [InlineData("C:\\data\\a.csv", false)]
    [InlineData("//server/share/a.csv", true)]
    [InlineData("\\\\server\\share\\a.csv", true)]
    [InlineData("/etc/hosts", false)]
    [InlineData("/", false)]
    [InlineData("  /etc/hosts", false)]
    [InlineData("\\windows\\a.csv", false)]
    [InlineData("C:data.csv", false)]
    [InlineData("d:/data/a.csv", false)]
    [InlineData("file:/etc/hosts", false)]
    [InlineData("file:/C:/data/a.csv", false)]
    [InlineData("FILE://host/share/a.csv", true)]
    [InlineData("file://localhost/a.csv", true)]
    [InlineData("  http://example.org/a.csv", true)]
    [InlineData("a.csv", false)]
    [InlineData("data/a.csv", false)]
    [InlineData("../a.csv", false)]
    [InlineData("a b.csv", false)]
    [InlineData("", false)]
    [InlineData("1:2.csv", false)]
    public void FeatureCatalog_IsRemoteDataUrl_ClassifiesUrls(string url, bool expected)
    {
        // Arrange / Act
        var result = FeatureCatalog.IsRemoteDataUrl(url);

        // Assert
        Assert.Equal(expected, result);
    }

    /// <summary>
    ///     Validates that the local path of a <c>file:</c> URI without a host is its percent-decoded path, and that a URI
    ///     with a host and a text that is not a <c>file:</c> URI have none.
    /// </summary>
    [Fact]
    public void FeatureCatalog_LocalPathOfFileUri_ReturnsThePathOfAUriWithoutHost()
    {
        // Arrange
        var path = Path.Join(Path.GetTempPath(), "my data", "a.csv");
        var uri = new Uri(path).AbsoluteUri;

        // Act / Assert
        Assert.Equal(path, FeatureCatalog.LocalPathOfFileUri(uri));
        Assert.Equal(path, FeatureCatalog.LocalPathOfFileUri("  " + uri));
        Assert.Null(FeatureCatalog.LocalPathOfFileUri("file://server/share/a.csv"));
        Assert.Null(FeatureCatalog.LocalPathOfFileUri("data/a.csv"));
        Assert.Null(FeatureCatalog.LocalPathOfFileUri(path));
    }

    /// <summary>
    ///     Validates that every mark type except the supported ones reports <c>vl-mark-&lt;type&gt;</c> at the mark.
    /// </summary>
    /// <param name="type">The mark type.</param>
    /// <param name="supported">Whether the renderer draws the mark.</param>
    [Theory]
    [InlineData("bar", true)]
    [InlineData("rect", true)]
    [InlineData("point", true)]
    [InlineData("circle", true)]
    [InlineData("square", true)]
    [InlineData("rule", true)]
    [InlineData("tick", true)]
    [InlineData("arc", true)]
    [InlineData("area", true)]
    [InlineData("image", false)]
    [InlineData("line", true)]
    [InlineData("text", true)]
    [InlineData("trail", true)]
    [InlineData("geoshape", false)]
    [InlineData("boxplot", true)]
    [InlineData("errorbar", true)]
    [InlineData("errorband", true)]
    public void FeatureCatalog_Visit_UnsupportedMarkReportsMarkId(string type, bool supported)
    {
        // Arrange: the same mark written as a string and as a mark definition object, in two layers
        var json = "{\"layer\":[{\"mark\":\"" + type + "\"},{\"mark\":{\"type\":\"" + type + "\",\"color\":\"red\"}}]}";

        // Act
        var reports = Visit(json).Where(r => r.Id.StartsWith("vl-mark-", StringComparison.Ordinal)).ToList();

        // Assert
        if (supported)
        {
            Assert.Empty(reports);
        }
        else
        {
            Assert.Equal([("vl-mark-" + type, "/layer/0/mark"), ("vl-mark-" + type, "/layer/1/mark")], reports);
        }
    }

    /// <summary>
    ///     Validates the report location of a mark: the value of the <c>mark</c> property.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_MarkReportCarriesLineAndColumn()
    {
        // Arrange
        const string json = "{\n  \"mark\": \"geoshape\"\n}";

        // Act
        var report = Assert.Single(FeatureCatalog.Visit(SpecParser.Parse(json, "m.json")));

        // Assert
        Assert.Equal("vl-mark-geoshape", report.Id);
        Assert.Equal(new VegaLiteLocation("m.json", "/mark", 2, 11), report.Location);
    }

    /// <summary>
    ///     Validates which channels are drawn, which are accepted silently, and which report
    ///     <c>vl-channel-&lt;name&gt;</c>, with the geographic channels sharing one identifier.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_ChannelsReportExceptSupportedAndIgnored()
    {
        // Arrange
        const string json = """
            { "mark": "point", "encoding": {
              "x": {"field":"a","type":"quantitative"}, "y": {"field":"a","type":"quantitative"},
              "color": {"value":"red"}, "fill": {"value":"red"}, "stroke": {"value":"red"}, "size": {"value":3}, "opacity": {"value":1},
              "tooltip": {"value":"t"}, "href": {"value":"h"}, "description": {"value":"d"}, "key": {"field":"a"},
              "x2": {"field":"a"}, "shape": {"field":"a","type":"nominal","legend":null}, "strokeWidth": {"value":2}, "text": {"field":"a"},
              "detail": [ {"field":"a"} ], "order": {"field":"a"}, "xOffset": {"field":"a"},
              "longitude": {"field":"a"}, "latitude2": {"field":"a"},
              "strokeDash": {"value":[1,1]}, "fillOpacity": {"value":0.5}, "strokeOpacity": {"value":0.5}, "angle": {"value":45}
            } }
            """;

        // Act
        var ids = Visit(json);

        // Assert: shape, strokeWidth, strokeDash, fillOpacity, strokeOpacity and angle are drawn by a point mark (a row channel would facet the view, which is drawn and not reported)
        Assert.Equal(
            [
                ("vl-channel-x2", "/encoding/x2"),
                ("vl-channel-text", "/encoding/text"),
                ("vl-offset-position", "/encoding/xOffset"),
                ("vl-channel-geo", "/encoding/longitude"),
                ("vl-channel-geo", "/encoding/latitude2"),
            ],
            ids);
    }

    /// <summary>
    ///     Validates that unknown channels are only warned about by the parser, not reported again by the catalog.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_UnknownChannelIsNotReported()
    {
        // Arrange
        var tree = SpecParser.Parse("{\"mark\":\"bar\",\"encoding\":{\"hue\":{\"field\":\"a\"}}}");

        // Act
        var reports = FeatureCatalog.Visit(tree);

        // Assert
        Assert.Empty(reports);
        Assert.Equal("vl-unknown-property", Assert.Single(tree.Warnings).Id);
    }

    /// <summary>
    ///     Validates the schema version rules: 5 and 6 are silent, other versions and non-Vega-Lite URLs warn.
    /// </summary>
    /// <param name="schema">The <c>$schema</c> text.</param>
    /// <param name="warns">Whether a warning is expected.</param>
    [Theory]
    [InlineData("https://vega.github.io/schema/vega-lite/v5.json", false)]
    [InlineData("https://vega.github.io/schema/vega-lite/v6.json", false)]
    [InlineData("https://vega.github.io/schema/vega-lite/v5.17.0.json", false)]
    [InlineData("https://vega.github.io/schema/vega-lite/v4.json", true)]
    [InlineData("https://vega.github.io/schema/vega-lite/v7.json", true)]
    [InlineData("https://example.org/chart.json", true)]
    public void FeatureCatalog_Visit_SchemaVersionWarnsOutsideFiveAndSix(string schema, bool warns)
    {
        // Arrange / Act
        var reports = FeatureCatalog.Visit(SpecParser.Parse("{\"$schema\":\"" + schema + "\"}"));

        // Assert
        if (warns)
        {
            var report = Assert.Single(reports);
            Assert.Equal("vl-schema-version", report.Id);
            Assert.Equal(FeatureReportKind.Warning, report.Kind);
            Assert.Equal("/$schema", report.Location.Pointer);
        }
        else
        {
            Assert.Empty(reports);
        }
    }

    /// <summary>
    ///     Validates the data reports: empty or sourceless inline data warns, text and object data have their own identifiers,
    ///     and the supported sources (files, named datasets, sequences) are not reported.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_DataSourcesReportTheirOwnIdentifiers()
    {
        // Arrange: one data object per layer
        const string json = """
            { "datasets": { "txt": "a,b\n1,2", "geo": { "type": "Topology" }, "rows": [ {"a":1} ] },
              "layer": [
              { "data": { "values": [] } },
              { "data": { "values": [ {"a":1} ] } },
              { "data": { "format": {} } },
              { "data": { "name": "t" } },
              { "data": { "name": "t", "values": [ {"a":1} ] } },
              { "data": { "sequence": { "start": 0, "stop": 3 } } },
              { "data": { "values": "a,b" } },
              { "data": { "values": { "type": "Topology" } } },
              { "data": { "sphere": true } },
              { "data": { "values": [ {"a":1} ], "format": { "type": "topojson" } } },
              { "data": null },
              { "data": { "name": "txt" } },
              { "data": { "name": "geo" } },
              { "data": { "name": "rows" } }
            ] }
            """;

        // Act
        var reports = FeatureCatalog.Visit(SpecParser.Parse(json));

        // Assert
        Assert.Equal(
            [
                ("vl-data-empty", "/layer/0/data", FeatureReportKind.Warning),
                ("vl-data-empty", "/layer/2/data", FeatureReportKind.Warning),
                ("vl-data-values-text", "/layer/6/data/values", FeatureReportKind.UnsupportedFeature),
                ("vl-data-geo", "/layer/7/data/values", FeatureReportKind.UnsupportedFeature),
                ("vl-data-geo", "/layer/8/data/sphere", FeatureReportKind.UnsupportedFeature),
                ("vl-data-geo", "/layer/9/data/format/type", FeatureReportKind.UnsupportedFeature),
                ("vl-data-values-text", "/layer/11/data", FeatureReportKind.UnsupportedFeature),
                ("vl-data-geo", "/layer/12/data", FeatureReportKind.UnsupportedFeature),
            ],
            reports.Select(r => (r.Id, r.Location.Pointer, r.Kind)));
    }

    /// <summary>
    ///     Validates the encoding feature rules: what each of the encoding identifiers is reported for, and what is not.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_EncodingPropertiesReportOnlyWhenTheyChangeTheChart()
    {
        // Arrange: harmless forms first (switched off or neutral), then the reported forms
        const string json = """
            { "mark": "point", "encoding": {
              "x": { "field": "a", "type": "quantitative", "bin": false, "stack": false, "sort": "ascending" },
              "y": { "field": "a", "type": "quantitative", "bin": null, "stack": null, "sort": null, "aggregate": null, "timeUnit": null, "impute": null },
              "color": { "field": "a", "type": "ordinal", "sort": [ "b", "a" ], "legend": null, "bin": "binned", "stack": true, "sort2": 1 },
              "size": { "field": "a", "type": "nominal", "sort": { "encoding": "x", "order": "descending" }, "impute": { "value": 0 }, "bandPosition": 0.5, "legend": null }
            } }
            """;

        // Act
        var ids = Visit(json);

        // Assert: the impute on a non-position channel is ignored without a report (Vega-Lite reads only x and y), the other forms report as before
        Assert.Equal(
            [
                ("vl-encoding-bin", "/encoding/color/bin"),
                ("vl-encoding-bandposition", "/encoding/size/bandPosition"),
            ],
            ids);
    }

    /// <summary>
    ///     Validates the legend rule: legends are drawn, so they are not reported; only the parts of a legend that are not drawn are
    ///     (an encode, a custom format type; the clip height (Phase 14), the title orient and a valid custom symbol path are drawn; the label expression is evaluated and
    ///     reports only a function the engine does not have), at the exact property, and never for a position channel or a channel without a legend.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_LegendsAreDrawnAndOnlyTheirUnsupportedPropertiesAreReported()
    {
        // Arrange
        const string json = """
            { "mark": "point", "encoding": {
              "color": { "field": "a", "type": "nominal", "legend": { "titleOrient": "left", "clipHeight": 20, "labelExpr": "luminance(datum.value)", "formatType": "myFormat", "symbolType": "M0,0L1,1", "encode": {} } },
              "size": { "field": "a", "type": "quantitative", "legend": { "orient": "left", "titleOrient": "top", "symbolType": "diamond", "title": "S" } },
              "opacity": { "field": "a", "type": "quantitative", "legend": null },
              "fill": { "field": "a", "type": "nominal", "scale": null },
              "stroke": { "field": "a", "type": "nominal" },
              "x": { "field": "a", "type": "nominal", "legend": { "titleOrient": "left" } }
            } }
            """;

        // Act
        var ids = Visit(json);

        // Assert: in document order; the legend of the size channel and the plain ones draw without a report
        Assert.Equal(
            [
                ("vl-expr-function-luminance", "/encoding/color/legend/labelExpr"),
                ("vl-format-type-custom", "/encoding/color/legend/formatType"),
                ("vl-guide-encode", "/encoding/color/legend/encode"),
            ],
            ids);
    }

    /// <summary>
    ///     Validates the scale rules: unsupported types and properties report, the supported subset does not.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_ScaleTypesAndPropertiesReportOutsideTheSupportedSubset()
    {
        // Arrange
        const string json = """
            { "mark": "point", "encoding": {
              "x": { "field": "a", "type": "quantitative", "scale": { "type": "linear", "zero": false, "nice": true, "padding": 1, "domain": [0, 1], "range": [0, 1] } },
              "y": { "field": "a", "type": "nominal", "scale": { "type": "point", "paddingInner": 0.1, "clamp": true, "bins": [0, 1] } },
              "size": { "field": "a", "type": "ordinal", "scale": { "type": "ordinal" }, "legend": null },
              "opacity": { "value": 1, "scale": { "type": "bin-ordinal", "reverse": true } },
              "stroke": { "value": "x", "scale": { "type": "identity" } },
              "fill": { "value": "x", "scale": { "type": "band" } }
            } }
            """;

        // Act
        var ids = Visit(json);

        // Assert
        Assert.Equal(
            [
                ("vl-scale-property-bins", "/encoding/y/scale/bins"),
                ("vl-scale-identity", "/encoding/stroke/scale/type"),
            ],
            ids);
    }

    /// <summary>
    ///     Validates that the <c>bin</c> of every channel that has a scale is supported (it reports nothing), that <c>bin: "binned"</c> on such a
    ///     channel and a bin on a secondary channel are reported, and that the bin-ordinal scale type is supported for a binned quantitative color but warns, with the
    ///     default type used instead, for a field that is not binned, a nominal field, and a channel Vega-Lite does not give it.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_BinOnScaleChannelsAndTheBinOrdinalScaleAreSupported()
    {
        // Arrange
        const string json = """
            { "mark": "point", "encoding": {
              "x": { "field": "a", "type": "quantitative" },
              "color": { "field": "b", "type": "quantitative", "bin": true, "scale": { "type": "bin-ordinal" } },
              "fill": { "field": "b", "type": "quantitative", "bin": { "maxbins": 4 }, "scale": { "type": "linear" } },
              "stroke": { "field": "b", "type": "quantitative", "scale": { "type": "bin-ordinal" } },
              "size": { "field": "b", "type": "quantitative", "bin": true, "scale": { "type": "bin-ordinal" } },
              "opacity": { "field": "b", "type": "quantitative", "bin": true },
              "strokeWidth": { "field": "b", "type": "ordinal", "bin": true },
              "angle": { "field": "b", "type": "quantitative", "bin": "binned" },
              "shape": { "field": "b", "type": "nominal", "scale": { "type": "bin-ordinal" } },
              "fillOpacity": { "field": "b", "type": "nominal", "bin": true, "scale": { "type": "bin-ordinal" } }
            } }
            """;

        // Act
        var reports = FeatureCatalog.Visit(SpecParser.Parse(json, "bins.json"));
        var secondary = Visit("""{ "mark": "bar", "encoding": { "x": { "field": "a", "type": "quantitative" }, "x2": { "field": "b", "bin": true } } }""");

        // Assert: the bins of the scale channels are silent; the bin-ordinal scale of a binned quantitative color is silent too
        Assert.Equal(
            [
                ("vl-scale-type-ignored", "/encoding/stroke/scale/type"),
                ("vl-scale-type-ignored", "/encoding/size/scale/type"),
                ("vl-encoding-bin", "/encoding/angle/bin"),
                ("vl-scale-type-ignored", "/encoding/shape/scale/type"),
                ("vl-scale-type-ignored", "/encoding/fillOpacity/scale/type"),
            ],
            reports.Select(r => (r.Id, r.Location.Pointer)));
        Assert.Equal(["vl-scale-type-ignored", "vl-scale-type-ignored", "vl-scale-type-ignored", "vl-scale-type-ignored"], reports.Where(r => r.Kind == FeatureReportKind.Warning).Select(r => r.Id));
        Assert.Contains("only supported on the x and y channels", reports.Single(r => r.Location.Pointer == "/encoding/angle/bin").Message, StringComparison.Ordinal);
        Assert.Equal([("vl-encoding-bin", "/encoding/x2/bin")], secondary);
    }

    /// <summary>
    ///     Validates that the log, pow, sqrt and symlog scale types and their <c>base</c>, <c>exponent</c> and <c>constant</c> are supported
    ///     (they report nothing), on position, color and numeric channels alike.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_LogPowSqrtAndSymlogScalesAreSupported()
    {
        // Arrange
        const string json = """
            { "mark": "point", "encoding": {
              "x": { "field": "a", "type": "quantitative", "scale": { "type": "log", "base": 2, "nice": true, "clamp": true } },
              "y": { "field": "b", "type": "quantitative", "scale": { "type": "pow", "exponent": 2, "zero": false } },
              "size": { "field": "c", "type": "quantitative", "scale": { "type": "sqrt" }, "legend": null },
              "color": { "field": "d", "type": "quantitative", "scale": { "type": "symlog", "constant": 10, "scheme": "blues" }, "legend": null },
              "opacity": { "field": "e", "type": "quantitative", "scale": { "type": "log" }, "legend": null }
            } }
            """;

        // Act / Assert
        Assert.Empty(FeatureCatalog.Visit(SpecParser.Parse(json)));
    }

    /// <summary>
    ///     Validates that continuous color scales, the color schemes (of every kind) and the other color scale properties of Phase 7 are not
    ///     reported, and that the retired <c>vl-scale-color-ramp</c> never is.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_ContinuousColorsAndSchemesAreSupported()
    {
        // Arrange
        const string json = """
            { "mark": "point", "encoding": {
              "color": { "field": "a", "type": "quantitative", "legend": null },
              "fill": { "field": "b", "type": "quantitative", "scale": { "scheme": { "name": "viridis", "count": 5, "extent": [0.1, 0.9] }, "domainMid": 0, "domainMin": -1, "domainMax": 1, "interpolate": { "type": "hcl", "gamma": 2 }, "type": "sequential" }, "legend": null },
              "stroke": { "field": "c", "type": "nominal", "scale": { "scheme": "category20" }, "legend": null },
              "opacity": { "field": "d", "type": "quantitative", "scale": { "scheme": "blues", "type": "quantize", "rangeMin": 0.1, "rangeMax": 1 }, "legend": null }
            } }
            """;

        // Act
        var ids = Visit(json);

        // Assert
        Assert.Empty(ids);
    }

    /// <summary>
    ///     Validates that the cubehelix interpolations are drawn and not reported (the id <c>vl-scale-interpolate-cubehelix</c> is retired), in both spellings, as a string and as an object.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_CubehelixInterpolationIsNotReported()
    {
        // Arrange
        const string json = """
            { "mark": "point", "encoding": {
              "color": { "field": "a", "type": "quantitative", "scale": { "interpolate": "cubehelix" }, "legend": null },
              "fill": { "field": "b", "type": "quantitative", "scale": { "interpolate": { "type": "cubehelix-long", "gamma": 1 } }, "legend": null },
              "stroke": { "field": "c", "type": "quantitative", "scale": { "interpolate": "lab" }, "legend": null }
            } }
            """;

        // Act
        var ids = Visit(json);

        // Assert
        Assert.Empty(ids);
    }

    /// <summary>
    ///     Validates that a shape that is neither a symbol name nor SVG path data that parses is the warning <c>vl-shape-path-invalid</c> wherever it can be given (the mark, the channel
    ///     value, the scale range, the legend), that path data that parses and every symbol name the painter draws are not reported, and that path data without a command is reported as
    ///     drawing nothing.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_InvalidPathShapesAreReported()
    {
        // Arrange
        const string json = """
            { "mark": { "type": "point", "shape": "M0,0L" }, "encoding": {
              "shape": { "field": "a", "type": "nominal", "scale": { "range": ["circle", "M0,0L1,1Z", "M1,x", "wedge"] }, "legend": null }
            } }
            """;
        const string value = """
            { "mark": "point", "encoding": { "shape": { "value": "M0,0L1" } } }
            """;
        const string empty = """
            { "mark": { "type": "point", "shape": "fgi" } }
            """;
        var known = string.Join(
            ",",
            KnownShapes.Select(s => $"\"{s}\""));

        // Act
        var reports = FeatureCatalog.Visit(SpecParser.Parse(json, "t.json"));
        var channelValue = Visit(value);
        var nothing = FeatureCatalog.Visit(SpecParser.Parse(empty, "t.json"));
        var symbols = Visit("{\"mark\":{\"type\":\"point\",\"shape\":\"cross\"},\"encoding\":{\"shape\":{\"field\":\"a\",\"type\":\"nominal\",\"scale\":{\"range\":[" + known + "]},\"legend\":null}}}");

        // Assert
        Assert.Equal(
            [("vl-shape-path-invalid", "/mark/shape"), ("vl-shape-path-invalid", "/encoding/shape/scale/range/2")],
            reports.Select(r => (r.Id, r.Location.Pointer)));
        Assert.All(reports, r => Assert.Equal(FeatureReportKind.Warning, r.Kind));
        Assert.Contains("incorrect parameter", reports[0].Message, StringComparison.Ordinal);
        Assert.Equal([("vl-shape-path-invalid", "/encoding/shape/value")], channelValue);
        Assert.Equal([("vl-shape-path-invalid", "/mark/shape")], nothing.Select(r => (r.Id, r.Location.Pointer)));
        Assert.Contains("nothing is drawn", nothing[0].Message, StringComparison.Ordinal);
        Assert.Empty(symbols);
    }

    /// <summary>
    ///     Validates that the shape, angle and stroke dash channels are reported (and ignored) on a mark that does not draw them, and are not
    ///     reported on one that does.
    /// </summary>
    /// <param name="mark">The mark type.</param>
    /// <param name="channel">The channel with its definition.</param>
    /// <param name="drawn">Whether the mark draws the channel.</param>
    [Theory]
    [InlineData("point", "\"shape\":{\"value\":\"cross\"}", true)]
    [InlineData("circle", "\"shape\":{\"value\":\"cross\"}", false)]
    [InlineData("bar", "\"shape\":{\"value\":\"cross\"}", false)]
    [InlineData("point", "\"angle\":{\"value\":10}", true)]
    [InlineData("square", "\"angle\":{\"value\":10}", true)]
    [InlineData("tick", "\"angle\":{\"value\":10}", false)]
    [InlineData("bar", "\"strokeDash\":{\"value\":[2,2]}", true)]
    [InlineData("rule", "\"strokeDash\":{\"value\":[2,2]}", true)]
    [InlineData("rect", "\"strokeDash\":{\"value\":[2,2]}", false)]
    public void FeatureCatalog_Visit_ShapeAngleAndDashChannelsAreReportedForMarksThatDoNotDrawThem(string mark, string channel, bool drawn)
    {
        // Act
        var ids = Visit("{\"mark\":\"" + mark + "\",\"encoding\":{" + channel + "}}");

        // Assert
        var name = channel[1..channel.IndexOf('"', 1)];
        Assert.Equal(drawn ? [] : [("vl-channel-" + name.ToLowerInvariant(), "/encoding/" + name)], ids);
    }

    /// <summary>
    ///     Validates the scale type warning: a type the channel or the field type cannot use, a quantitative field on a shape or stroke dash
    ///     channel, and no warning for accepted types, for types that are reported otherwise, or for a channel without a field.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_ScaleTypeIgnoredWarnsAboutTypesThatCannotBeUsed()
    {
        // Arrange
        const string json = """
            { "mark": "point", "encoding": {
              "x": { "field": "a", "type": "quantitative", "scale": { "type": "band" } },
              "y": { "field": "b", "type": "nominal", "scale": { "type": "linear" } },
              "color": { "field": "c", "type": "nominal", "scale": { "type": "sequential" }, "legend": null },
              "fill": { "field": "d", "type": "quantitative", "scale": { "type": "quantize" }, "legend": null },
              "stroke": { "field": "e", "type": "quantitative", "scale": { "type": "log" }, "legend": null },
              "size": { "field": "f", "type": "quantitative", "scale": { "type": "threshold", "domain": [1] }, "legend": null },
              "shape": { "field": "g", "type": "quantitative", "legend": null },
              "strokeDash": { "field": "h", "type": "quantitative", "scale": { "type": "quantile" }, "legend": null },
              "opacity": { "value": 1, "scale": { "type": "band" } }
            } }
            """;

        // Act
        var reports = FeatureCatalog.Visit(SpecParser.Parse(json));

        // Assert: log on a quantitative stroke is a supported type and warns about nothing; band on a quantitative field, linear on a nominal
        // one, sequential on a nominal color and the quantitative shape each warn
        var warnings = reports.Where(r => r.Id == "vl-scale-type-ignored").Select(r => (r.Kind, r.Location.Pointer)).ToList();
        Assert.Equal(
            [
                (FeatureReportKind.Warning, "/encoding/x/scale/type"),
                (FeatureReportKind.Warning, "/encoding/y/scale/type"),
                (FeatureReportKind.Warning, "/encoding/color/scale/type"),
                (FeatureReportKind.Warning, "/encoding/shape/type"),
            ],
            warnings);
        Assert.DoesNotContain(reports, r => r.Id == "vl-scale-log");
        Assert.DoesNotContain(reports, r => r.Id == "vl-scale-quantize");
    }

    /// <summary>
    ///     Validates that a sort that orders categories is not ignored on a discretizing color scale, and that scheme names are never
    ///     catalog reports (an unknown name is a specification error of the scale resolver).
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_SchemeNamesAreNotReported()
    {
        // Arrange
        const string json = """
            { "mark": "point", "encoding": {
              "color": { "field": "a", "type": "quantitative", "scale": { "type": "quantize", "scheme": "Blues" }, "sort": ["a"], "legend": null },
              "fill": { "field": "b", "type": "nominal", "scale": { "scheme": "TABLEAU10" }, "legend": null },
              "stroke": { "field": "c", "type": "nominal", "scale": { "scheme": "no-such-scheme" }, "legend": null }
            } }
            """;

        // Act
        var ids = Visit(json);

        // Assert
        Assert.Empty(ids);
    }

    /// <summary>
    ///     Validates the axis rules: guide encodes, expressions and custom formats are reported; the static properties (<c>labelBound</c>, <c>tickBand</c>, <c>position</c> and the others) are drawn and not.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_AxisPropertiesReportOnlyTheUnsupportedOnes()
    {
        // Arrange
        const string json = """
            { "mark": "point", "encoding": {
              "x": { "field": "a", "type": "quantitative", "axis": { "grid": true, "tickCount": 3, "format": ".2f", "title": "T", "orient": "top", "labelOverlap": "parity", "tickMinStep": 2, "labelFlush": true, "labelBound": true, "tickBand": "extent", "tickExtra": true, "bandPosition": 1, "translate": 1, "titleX": 10, "titleY": 5 } },
              "y": { "field": "a", "type": "quantitative", "axis": { "encode": { "labels": {} }, "labelExpr": "luminance(datum.value)", "formatType": "custom", "position": 5 } }
            } }
            """;

        // Act
        var ids = Visit(json);

        // Assert
        Assert.Equal(
            [
                ("vl-guide-encode", "/encoding/y/axis/encode"),
                ("vl-expr-function-luminance", "/encoding/y/axis/labelExpr"),
                ("vl-format-type-custom", "/encoding/y/axis/formatType"),
            ],
            ids);
    }

    /// <summary>
    ///     Validates that no bar chart is reported for being stacked implicitly (the stack is computed now), whatever the channels.
    /// </summary>
    /// <param name="json">The specification text.</param>
    [Theory]
    [InlineData("{\"mark\":\"bar\",\"encoding\":{\"x\":{\"field\":\"k\",\"type\":\"nominal\"},\"y\":{\"field\":\"v\",\"type\":\"quantitative\"},\"color\":{\"field\":\"g\",\"type\":\"nominal\",\"legend\":null}}}")]
    [InlineData("{\"mark\":{\"type\":\"bar\"},\"encoding\":{\"y\":{\"field\":\"k\",\"type\":\"ordinal\"},\"x\":{\"field\":\"v\",\"type\":\"quantitative\"},\"detail\":[{\"field\":\"g\"}]}}")]
    [InlineData("{\"mark\":\"bar\",\"encoding\":{\"y\":{\"field\":\"v\",\"type\":\"quantitative\"},\"size\":{\"field\":\"g\",\"type\":\"nominal\",\"legend\":null}}}")]
    [InlineData("{\"mark\":\"bar\",\"encoding\":{\"x\":{\"field\":\"k\",\"type\":\"nominal\"},\"y\":{\"field\":\"v\",\"type\":\"quantitative\",\"stack\":null},\"color\":{\"field\":\"g\",\"type\":\"nominal\",\"legend\":null}}}")]
    [InlineData("{\"mark\":\"bar\",\"encoding\":{\"x\":{\"field\":\"k\",\"type\":\"nominal\"},\"y\":{\"field\":\"v\",\"type\":\"quantitative\"},\"y2\":{\"field\":\"w\"},\"color\":{\"field\":\"g\",\"type\":\"nominal\",\"legend\":null}}}")]
    public void FeatureCatalog_Visit_ImplicitBarStackIsNotReported(string json)
    {
        // Arrange / Act
        var ids = Visit(json).Select(r => r.Id).ToList();

        // Assert: no report is about stacking (the detail channel of the second chart is reported for what it is)
        Assert.DoesNotContain("vl-encoding-stack", ids);
        Assert.DoesNotContain(ids, id => id.StartsWith("vl-encoding-", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Validates that the <c>order</c> channel is accepted by every mark: it orders a stack (also for a bar with two measures, whose orientation Vega-Lite infers as vertical,
    ///     and for one whose mark gives the orientation), the points of a path or the drawing of the marks.
    /// </summary>
    /// <param name="json">The specification text.</param>
    [Theory]
    [InlineData("{\"mark\":\"bar\",\"encoding\":{\"x\":{\"field\":\"k\",\"type\":\"nominal\"},\"y\":{\"field\":\"v\",\"type\":\"quantitative\"},\"color\":{\"field\":\"g\",\"type\":\"nominal\",\"legend\":null},\"order\":{\"field\":\"o\"}}}")]
    [InlineData("{\"mark\":\"bar\",\"encoding\":{\"x\":{\"field\":\"k\",\"type\":\"nominal\"},\"y\":{\"field\":\"v\",\"type\":\"quantitative\"},\"color\":{\"field\":\"g\",\"type\":\"nominal\",\"legend\":null},\"order\":[{\"field\":\"o\"},{\"field\":\"p\",\"sort\":\"descending\"}]}}")]
    [InlineData("{\"mark\":\"bar\",\"encoding\":{\"x\":{\"field\":\"k\",\"type\":\"nominal\"},\"y\":{\"field\":\"v\",\"type\":\"quantitative\",\"stack\":null},\"order\":{\"field\":\"o\"}}}")]
    [InlineData("{\"mark\":\"point\",\"encoding\":{\"x\":{\"field\":\"k\",\"type\":\"nominal\"},\"y\":{\"field\":\"v\",\"type\":\"quantitative\"},\"order\":{\"field\":\"o\"}}}")]
    [InlineData("{\"mark\":\"point\",\"encoding\":{\"x\":{\"field\":\"k\",\"type\":\"nominal\"},\"y\":{\"field\":\"v\",\"type\":\"quantitative\",\"stack\":true},\"color\":{\"field\":\"g\",\"type\":\"nominal\",\"legend\":null},\"order\":{\"field\":\"o\"}}}")]
    [InlineData("{\"mark\":\"bar\",\"encoding\":{\"x\":{\"field\":\"a\",\"type\":\"quantitative\"},\"y\":{\"field\":\"v\",\"type\":\"quantitative\"},\"color\":{\"field\":\"g\",\"type\":\"nominal\",\"legend\":null},\"order\":{\"field\":\"o\"}}}")]
    [InlineData("{\"mark\":{\"type\":\"bar\",\"orient\":\"horizontal\"},\"encoding\":{\"x\":{\"field\":\"a\",\"type\":\"quantitative\"},\"y\":{\"field\":\"v\",\"type\":\"quantitative\"},\"color\":{\"field\":\"g\",\"type\":\"nominal\",\"legend\":null},\"order\":{\"field\":\"o\"}}}")]
    [InlineData("{\"mark\":\"line\",\"encoding\":{\"x\":{\"field\":\"k\",\"type\":\"quantitative\"},\"y\":{\"field\":\"v\",\"type\":\"quantitative\"},\"order\":{\"field\":\"o\"},\"detail\":[{\"field\":\"d\"}]}}")]
    [InlineData("{\"mark\":\"tick\",\"encoding\":{\"x\":{\"field\":\"k\",\"type\":\"quantitative\"},\"order\":{\"value\":null},\"detail\":{\"field\":\"d\"}}}")]
    public void FeatureCatalog_Visit_OrderChannelIsAcceptedForEveryMark(string json)
    {
        // Arrange / Act
        var ids = Visit(json).Select(r => r.Id).ToList();

        // Assert: neither the order nor the detail channel is reported
        Assert.Empty(ids);
    }

    /// <summary>
    ///     Validates that a secondary position channel is accepted for a bar, rect, rule or area that has the channel it extends, and reported otherwise.
    /// </summary>
    /// <param name="json">The specification text.</param>
    /// <param name="expectedId">The identifier that is expected, or null when there must be no report.</param>
    [Theory]
    [InlineData("{\"mark\":\"bar\",\"encoding\":{\"x\":{\"field\":\"a\",\"type\":\"quantitative\"},\"x2\":{\"field\":\"b\"}}}", null)]
    [InlineData("{\"mark\":\"rect\",\"encoding\":{\"y\":{\"field\":\"a\",\"type\":\"quantitative\"},\"y2\":{\"field\":\"b\"}}}", null)]
    [InlineData("{\"mark\":\"rule\",\"encoding\":{\"x\":{\"field\":\"a\",\"type\":\"quantitative\"},\"x2\":{\"value\":3}}}", null)]
    [InlineData("{\"mark\":\"area\",\"encoding\":{\"x\":{\"field\":\"a\",\"type\":\"quantitative\"},\"y\":{\"field\":\"a\",\"type\":\"quantitative\"},\"y2\":{\"field\":\"b\"}}}", null)]
    [InlineData("{\"mark\":\"area\",\"encoding\":{\"x\":{\"field\":\"a\",\"type\":\"quantitative\"},\"y2\":{\"field\":\"b\"}}}", "vl-channel-y2")]
    [InlineData("{\"mark\":\"line\",\"encoding\":{\"x\":{\"field\":\"a\",\"type\":\"quantitative\"},\"x2\":{\"field\":\"b\"}}}", "vl-channel-x2")]
    [InlineData("{\"mark\":\"point\",\"encoding\":{\"x\":{\"field\":\"a\",\"type\":\"quantitative\"},\"x2\":{\"field\":\"b\"}}}", "vl-channel-x2")]
    [InlineData("{\"mark\":\"tick\",\"encoding\":{\"y\":{\"field\":\"a\",\"type\":\"quantitative\"},\"y2\":{\"field\":\"b\"}}}", "vl-channel-y2")]
    [InlineData("{\"mark\":\"bar\",\"encoding\":{\"y\":{\"field\":\"a\",\"type\":\"quantitative\"},\"x2\":{\"field\":\"b\"}}}", "vl-channel-x2")]
    public void FeatureCatalog_Visit_SecondaryPositionChannelsAreAcceptedForRanges(string json, string? expectedId)
    {
        // Arrange / Act
        var ids = Visit(json).Select(r => r.Id).ToList();

        // Assert
        Assert.Equal(expectedId is null ? [] : new[] { expectedId }, ids);
    }

    /// <summary>
    ///     Validates that an explicit stack on a scale that is not linear is reported, and a stack on a linear scale is not.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_StackOnANonLinearScaleIsReported()
    {
        // Arrange
        const string json = """
            { "mark": "bar", "encoding": {
              "x": { "field": "k", "type": "nominal" },
              "y": { "field": "v", "type": "quantitative", "stack": "center", "scale": { "type": "log" } }
            } }
            """;

        // Act
        var reports = Visit(json);

        // Assert
        Assert.Equal([("vl-encoding-stack-nonlinear", "/encoding/y/stack")], reports);
    }

    /// <summary>
    ///     Validates the report of transforms, expressions and parameters, including expression references anywhere in
    ///     the view's properties and the silent handling of <c>bind</c>.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_TransformsExpressionsAndParametersAreReported()
    {
        // Arrange
        const string json = """
            {
              "width": { "expr": "w" },
              "params": [ { "name": "a", "bind": { "input": "range" }, "value": 1 }, { "name": "b", "select": { "type": "point" } } ],
              "transform": [ { "filter": { "field": "x", "equal": 1 } }, { "timeUnit": "month", "field": "d", "as": "m" }, { "joinaggregate": [], "groupby": [] } ],
              "mark": { "type": "bar", "size": { "expr": "3" } },
              "encoding": { "x": { "field": "a", "type": "nominal" }, "color": { "value": { "expr": "'red'" } } }
            }
            """;

        // Act
        var ids = Visit(json);

        // Assert: the filter object, the variable parameter (bind is ignored), the row-bound color expression, the bar's size (a static site, evaluated once) and the selection (a point selection with a projection)
        // are supported; the width is not a site that Vega-Lite's schema allows an expression at
        Assert.Equal(
            [
                ("vl-expr-ref", "/width"),
            ],
            ids);
    }

    /// <summary>
    ///     Validates that a concatenation, a facet and a repeat are all drawn and not reported, and that the views nested in any of them are examined too, at any depth.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_ConcatFacetAndRepeatAreDrawnAndNestedViewsExamined()
    {
        // Arrange
        const string json = """
            {
              "hconcat": [ { "mark": "geoshape" }, { "vconcat": [ { "mark": "image" } ] } ],
              "concat": [], "facet": { "row": { "field": "a" } }, "spec": { "mark": "geoshape" }, "repeat": [ "a" ],
              "resolve": { "scale": { "x": "independent" } }, "projection": { "type": "albers" }
            }
            """;

        // Act
        var ids = Visit(json);

        // Assert: the facet is not reported (its identifier vl-composition-facet is retired), the views inside it are
        Assert.Equal(
            [
                ("vl-mark-geoshape", "/hconcat/0/mark"),
                ("vl-mark-image", "/hconcat/1/vconcat/0/mark"),
                ("vl-mark-geoshape", "/spec/mark"),
                ("vl-projection", "/projection"),
            ],
            ids);
    }

    /// <summary>
    ///     Validates that no autosize type is reported any more: <c>fit</c>, <c>fit-x</c> and <c>fit-y</c> are drawn (the family <c>vl-layout-autosize-&lt;type&gt;</c> is retired).
    /// </summary>
    /// <param name="json">The specification text.</param>
    [Theory]
    [InlineData("{\"autosize\":\"pad\"}")]
    [InlineData("{\"autosize\":\"none\"}")]
    [InlineData("{\"autosize\":{\"type\":\"pad\",\"resize\":true}}")]
    [InlineData("{\"autosize\":\"fit\"}")]
    [InlineData("{\"autosize\":\"fit-x\"}")]
    [InlineData("{\"autosize\":{\"type\":\"fit-y\",\"contains\":\"padding\"}}")]
    [InlineData("{\"width\":\"container\",\"autosize\":{\"type\":\"fit\"}}")]
    public void FeatureCatalog_Visit_AutosizeTypesAreNotReported(string json)
    {
        // Arrange / Act
        var reports = Visit(json);

        // Assert: nothing at all, and in particular none of the retired family
        Assert.DoesNotContain(reports, r => r.Id.StartsWith("vl-layout-autosize", StringComparison.Ordinal));
        Assert.Empty(reports);
    }

    /// <summary>
    ///     Validates that reports are sorted by position in the text, not by the order in which the constructs are visited.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_ReportsAreInDocumentOrder()
    {
        // Arrange: the encoding is written before the mark, and a nested view before the parent's later properties
        const string json = "{\"encoding\":{\"shape\":{\"field\":\"a\"}},\"layer\":[{\"mark\":\"geoshape\"}],\"mark\":\"image\"}";

        // Act
        var ids = Visit(json);

        // Assert
        Assert.Equal(
            [("vl-channel-shape", "/encoding/shape"), ("vl-mark-geoshape", "/layer/0/mark"), ("vl-mark-image", "/mark")],
            ids);
    }

    /// <summary>
    ///     Validates that the Phase 5 transforms, the variable parameters and the row-bound expressions of the drawn view are
    ///     supported: a specification that uses all of them has no reports.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_SupportedPhase5TransformsAndParametersAreNotReported()
    {
        // Arrange
        const string json = """
            {
              "params": [ { "name": "k", "value": 2 }, { "name": "kk", "expr": "k * 2", "bind": { "input": "range" } } ],
              "data": { "values": [ { "a": 1, "b": [1, 2], "c": "x" } ] },
              "transform": [
                { "calculate": "datum.a * kk + abs(-1)", "as": "d" },
                { "filter": "datum.d > k && isValid(datum.a)" },
                { "filter": { "and": [ { "field": "a", "range": [0, 9] }, { "not": { "field": "a", "oneOf": [3, 4] } }, { "param": "k" } ] } },
                { "fold": ["a", "d"] },
                { "flatten": ["b"] },
                { "sample": 5 },
                { "pivot": "key", "value": "value", "groupby": ["c"], "op": "sum" },
                { "lookup": "c", "from": { "data": { "name": "other" }, "key": "k", "fields": ["v"] }, "default": 0 }
              ],
              "datasets": { "other": [ { "k": "x", "v": 1 } ] },
              "mark": { "type": "point", "color": { "expr": "datum.a > 1 ? 'red' : 'blue'" }, "size": { "expr": "30 + k" }, "opacity": { "expr": "0.5" }, "strokeWidth": { "expr": "k" } },
              "encoding": { "color": { "value": { "expr": "'green'" } }, "size": { "value": { "expr": "k * 10" } }, "opacity": { "value": { "expr": "0.7" } } }
            }
            """;

        // Act
        var ids = Visit(json);

        // Assert
        Assert.Empty(ids);
    }

    /// <summary>
    ///     Validates that the constructs of a supported expression that the engine does not execute are reported at the
    ///     expression text with stable identifiers: unlisted functions, view state, deferred operators and view signals.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_UnsupportedExpressionConstructsAreReportedAtTheExpression()
    {
        // Arrange
        const string json = """
            {
              "params": [ { "name": "p", "expr": "geoArea(1)" }, { "name": "width", "value": 3 } ],
              "data": { "values": [ { "a": 1 } ] },
              "transform": [
                { "calculate": "gradient(datum.d, 1)", "as": "y" },
                { "filter": "signal('a') || event.x" },
                { "calculate": "datum.a & 3 in datum.b", "as": "z" },
                { "calculate": "height / 2 + width", "as": "w" },
                { "filter": { "or": [ "rgb(1, 2, 3)", { "field": "a", "equal": 1 } ] } }
              ],
              "mark": "point",
              "encoding": { "color": { "value": { "expr": "luminance(datum.a)" } } }
            }
            """;

        // Act
        var reports = FeatureCatalog.Visit(SpecParser.Parse(json));

        // Assert: one report per construct, at the expression text, in document order (width is a declared parameter here)
        Assert.Equal(
            [
                ("vl-expr-function-geoarea", "/params/0/expr"),
                ("vl-expr-function-gradient", "/transform/0/calculate"),
                ("vl-expr-view-state", "/transform/1/filter"),
                ("vl-expr-view-state", "/transform/1/filter"),
                ("vl-expr-construct-bitwise-and", "/transform/2/calculate"),
                ("vl-expr-construct-in", "/transform/2/calculate"),
                ("vl-expr-view-state", "/transform/3/calculate"),
                ("vl-expr-function-rgb", "/transform/4/filter/or/0"),
                ("vl-expr-function-luminance", "/encoding/color/value/expr"),
            ],
            reports.Select(r => (r.Id, r.Location.Pointer)));
        Assert.All(reports, r => Assert.Equal(FeatureReportKind.UnsupportedFeature, r.Kind));
        Assert.Contains("(at expression offset 0)", reports[0].Message, StringComparison.Ordinal);
        Assert.Contains("'height'", reports[6].Message, StringComparison.Ordinal);

        // Assert: the identifier is lower case while the message keeps the function name as written
        Assert.Contains("'gradient'", reports[1].Message, StringComparison.Ordinal);

        // Assert: the location is that of the string value, so the first report is at line 2 (the parameter) and a strict render stops there
        Assert.Equal(2, reports[0].Location.Line);
    }

    /// <summary>
    ///     Validates that differently-cased spellings of one unlisted function share the lower-case identifier, and that
    ///     every call is still reported once, in order of appearance, with the spelling as written in the message.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_DifferentlyCasedFunctionNames_ShareOneLowerCaseIdentifier()
    {
        // Arrange
        const string json = """
            {
              "data": { "values": [ { "a": 1 } ] },
              "transform": [ { "calculate": "gradient(datum.d, 1) + GRADIENT(datum.d, 1) + Gradient(datum.d, 1)", "as": "y" } ],
              "mark": "point",
              "encoding": { "x": { "field": "a", "type": "quantitative" } }
            }
            """;

        // Act
        var reports = FeatureCatalog.Visit(SpecParser.Parse(json));

        // Assert: three reports with one identifier and distinct messages, in offset order
        Assert.Equal(3, reports.Count);
        Assert.All(reports, r => Assert.Equal("vl-expr-function-gradient", r.Id));
        Assert.Contains("'gradient'", reports[0].Message, StringComparison.Ordinal);
        Assert.Contains("'GRADIENT'", reports[1].Message, StringComparison.Ordinal);
        Assert.Contains("'Gradient'", reports[2].Message, StringComparison.Ordinal);
        Assert.Equal(3, reports.Select(r => r.Message).Distinct(StringComparer.Ordinal).Count());
    }

    /// <summary>
    ///     Validates that every transform of Vega-Lite (the statistical transforms of Phase 13 included) is accepted without a report, while conditional encodings on selection parameters
    ///     are still reported elsewhere; the retired identifiers <c>vl-transform-&lt;name&gt;</c> are never produced.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_EveryTransformOfTheDrawnViewIsAcceptedWithoutAReport()
    {
        // Arrange
        const string json = """
            {
              "params": [ { "name": "s", "select": "interval" } ],
              "data": { "values": [ { "a": 1 } ] },
              "transform": [
                { "aggregate": [ { "op": "count", "as": "n" } ] },
                { "joinaggregate": [ { "op": "sum", "field": "v", "as": "t" } ] },
                { "window": [ { "op": "rank", "as": "r" } ] },
                { "bin": true, "field": "x", "as": "b" },
                { "stack": "v", "as": ["a", "b"] },
                { "impute": "v", "key": "k" },
                { "timeUnit": "year", "field": "d", "as": "y" },
                { "regression": "y", "on": "x" },
                { "loess": "y", "on": "x" },
                { "density": "x" },
                { "quantile": "x" },
                { "extent": "x", "param": "e" }
              ],
              "mark": "point",
              "encoding": { "color": { "condition": { "param": "s", "value": "red" }, "value": "gray" } }
            }
            """;

        // Act
        var ids = Visit(json);

        // Assert: the twelve computed transforms and the condition on the selection are not reported
        Assert.Empty(ids);
    }

    /// <summary>
    ///     Validates that the aggregating transforms of a view in a concatenation or a facet are applied (a bin extent that is a parameter included: it sets the span of the bins, so nothing is reported
    ///     for a concatenation, a facet or a drawn view; <c>vl-transform-bin-extent-param</c> was retired in Phase 12).
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_NestedViewAggregatingTransformsAreAppliedInConcatAndFacet()
    {
        // Arrange
        const string transforms = """
            "transform": [
              { "aggregate": [ { "op": "count", "as": "n" } ] },
              { "joinaggregate": [ { "op": "sum", "field": "v", "as": "t" } ] },
              { "window": [ { "op": "rank", "as": "r" } ] },
              { "bin": { "extent": { "param": "e" } }, "field": "x", "as": "b" },
              { "stack": "v" },
              { "impute": "v", "key": "k" }
            ]
            """;
        var concat = "{ \"hconcat\": [ { \"mark\": \"point\", " + transforms + " } ] }";
        var facet = "{ \"facet\": { \"field\": \"f\", \"type\": \"nominal\" }, \"spec\": { \"mark\": \"point\", " + transforms + " } }";
        const string drawn = """
            { "mark": "point", "transform": [
              { "bin": { "extent": { "param": "e" } }, "field": "x", "as": "b" },
              { "bin": { "extent": [ 0, 10 ] }, "field": "x", "as": "c" }
            ] }
            """;

        // Act
        var concatIds = Visit(concat);
        var facetIds = Visit(facet);
        var drawnIds = Visit(drawn);

        // Assert: nothing is reported for a concatenation, a facet or a single view
        Assert.Empty(concatIds);
        Assert.Empty(facetIds);
        Assert.Empty(drawnIds);
    }

    /// <summary>
    ///     Validates the parts of the aggregation features that are reported, and that the supported forms are not: a bin extent that is a
    ///     parameter (retired in Phase 12: it sets the span of the bins), the order channel without a stack, a secondary channel that a mark cannot draw, the
    ///     impute of a channel, and a stack on a scale that is not linear (the bin of a color channel is supported).
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_Phase6FeaturesAreNotReportedAndRemainingPartsAre()
    {
        // Arrange
        const string json = """
            { "mark": "bar", "encoding": {
              "x": { "field": "k", "type": "quantitative", "bin": { "maxbins": 5, "extent": { "param": "p" } } },
              "y": { "aggregate": "sum", "field": "v", "type": "quantitative", "stack": "normalize", "scale": { "type": "linear" } },
              "color": { "field": "c", "type": "nominal", "bin": true, "legend": null },
              "size": { "field": "c", "type": "nominal", "legend": null, "sort": { "encoding": "y", "order": "descending" } },
              "x2": { "field": "e" },
              "order": { "field": "o", "sort": "descending" }
            } }
            """;

        // Act
        var ids = Visit(json);

        // Assert: x2 draws a range and the order channel orders the stack of y; the bin of the color channel is supported, and so is the extent parameter
        Assert.Empty(ids);
    }

    /// <summary>
    ///     Validates the parts of the supported transforms that are not supported: a lookup in a parameter
    ///     and a remote lookup source; that a filter on a selection and a pivot with any aggregate operation are supported (the identifier <c>vl-transform-pivot-op</c> is retired); and that a time unit or a date-time object in a predicate is supported (only the parts a predicate does not apply
    ///     are reported, at the time unit; a binned unit and the maxbins form, in a predicate and in the <c>timeUnit</c> transform, are applied and not reported).
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_UnsupportedPartsOfSupportedTransformsAreReported()
    {
        // Arrange
        const string json = """
            {
              "params": [ { "name": "brush", "select": "interval" } ],
              "data": { "values": [ { "a": 1 } ] },
              "transform": [
                { "filter": { "param": "brush" } },
                { "filter": { "selection": "brush" } },
                { "filter": { "field": "x", "equal": 1, "timeUnit": "year" } },
                { "filter": { "field": "x", "oneOf": [ { "year": 2020 } ] } },
                { "filter": { "field": "x", "equal": { "year": 2020 } } },
                { "pivot": "k", "value": "v", "op": "mean" },
                { "pivot": "k", "value": "v", "op": "count" },
                { "lookup": "k", "from": { "param": "brush" } },
                { "lookup": "k", "from": { "data": { "url": "https://example.com/a.csv" }, "key": "a", "fields": ["b"] } },
                { "filter": { "field": "x", "equal": 1, "timeUnit": "yearweek" } },
                { "filter": { "field": "x", "equal": 1, "timeUnit": { "maxbins": 10 } } },
                { "filter": { "field": "x", "equal": 1, "timeUnit": { "unit": "month", "binned": true } } },
                { "timeUnit": "binnedyearmonth", "field": "d", "as": "m" },
                { "timeUnit": { "maxbins": 10 }, "field": "d", "as": "n" }
              ],
              "mark": "point"
            }
            """;

        // Act
        var reports = Visit(json);

        // Assert
        Assert.Equal(
            [
                ("vl-transform-lookup-param", "/transform/7/from/param"),
                ("vl-data-remote-url", "/transform/8/from/data"),
                ("vl-predicate-timeunit-part", "/transform/9/filter/timeUnit"),
            ],
            reports);
    }

    /// <summary>
    ///     Validates that the transforms of a view in a concatenation or a facet are applied while its variable parameters are reported (Phase 12), and that the variable parameters of
    ///     the root are not reported.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_NestedViewTransformsAreAppliedAndVariableParametersAreReported()
    {
        // Arrange
        const string json = """
            {
              "params": [ { "name": "r", "value": 2 } ],
              "hconcat": [
                { "params": [ { "name": "v", "value": 1 } ], "transform": [ { "calculate": "1", "as": "x" }, { "lookup": "k", "from": { "param": "r" } } ], "mark": "point" }
              ]
            }
            """;
        const string facet = """
            {
              "params": [ { "name": "r", "value": 2 } ],
              "facet": { "field": "f", "type": "nominal" },
              "spec": { "params": [ { "name": "v", "value": 1 } ], "transform": [ { "calculate": "1", "as": "x" }, { "lookup": "k", "from": { "param": "r" } } ], "mark": "point" }
            }
            """;

        // Act
        var ids = Visit(json);
        var facetIds = Visit(facet);

        // Assert
        Assert.Equal(
            [
                ("vl-param-variable", "/hconcat/0/params/0"),
                ("vl-transform-lookup-param", "/hconcat/0/transform/1/from/param"),
            ],
            ids);
        Assert.Equal(
            [
                ("vl-param-variable", "/spec/params/0"),
                ("vl-transform-lookup-param", "/spec/transform/1/from/param"),
            ],
            facetIds);
    }

    /// <summary>
    ///     Validates that an expression reference is reported as <c>vl-expr-ref</c> only where it is not evaluated: the row-bound sites and the static sites that Vega-Lite's schema
    ///     allows are evaluated (a static one is evaluated once, so a <c>datum</c> in it is reported), the others (the width) are reported as not supported.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_ExpressionReferencesAreReportedOnlyWhereTheyAreNotEvaluated()
    {
        // Arrange: a symbol size and a color value are row-bound; a bar's size, a position value and the title text are static; the font size of the title reads a datum, the width is not a site
        const string json = """
            {
              "title": { "text": { "expr": "'t'" }, "fontSize": { "expr": "datum.a" } },
              "width": { "expr": "200" },
              "mark": { "type": "bar", "size": { "expr": "3" }, "fill": { "expr": "toString(datum.a)" } },
              "encoding": { "color": { "value": { "expr": "regexp('a')" } }, "x": { "value": { "expr": "10" } }, "size": { "value": { "expr": "1" } } }
            }
            """;

        // Act
        var ids = Visit(json);

        // Assert
        Assert.Equal(
            [
                ("vl-expr-ref", "/title/fontSize"),
                ("vl-expr-ref", "/width"),
            ],
            ids);
    }

    /// <summary>
    ///     Validates that an expression reference inside a selection (Vega-Lite's schema allows none there) is reported as <c>vl-expr-ref</c> at its own pointer, in <c>config.selection</c>, in
    ///     <c>params[].select</c>, in the value of a selection parameter and in an entry of the legacy <c>selection</c>, with a message that names the schema rule, and that a plain value is not reported.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_ExpressionReferencesInASelectionAreReported()
    {
        // Arrange
        const string json = """
            {
              "params": [
                { "name": "p", "value": "red" },
                { "name": "b", "select": { "type": "interval", "mark": { "fill": { "expr": "p" }, "stroke": "blue", "strokeWidth": { "expr": "datum.a" } }, "on": { "expr": "'x'" } }, "value": { "x": [ { "expr": "1" }, 5 ] } }
              ],
              "selection": { "legacy": { "type": "interval", "mark": { "stroke": { "expr": "p" } } } },
              "mark": "point",
              "config": { "selection": { "interval": { "mark": { "fillOpacity": { "expr": "0.5" } } }, "point": { "toggle": true } } }
            }
            """;

        // Act
        var reports = FeatureCatalog.Visit(SpecParser.Parse(json)).Where(r => r.Id == "vl-expr-ref").ToList();

        // Assert
        Assert.Equal(
            ["/params/1/select/mark/fill", "/params/1/select/mark/strokeWidth", "/params/1/select/on", "/params/1/value/x/0", "/selection/legacy/mark/stroke", "/config/selection/interval/mark/fillOpacity"],
            reports.Select(r => r.Location.Pointer));
        Assert.All(reports, r => Assert.Contains("schema does not allow", r.Message, StringComparison.Ordinal));
        Assert.All(reports, r => Assert.Equal(FeatureReportKind.UnsupportedFeature, r.Kind));
    }

    /// <summary>
    ///     Validates that the expression references of the caller's configuration text are reported as <c>vl-expr-ref</c> (nothing evaluates them there), each at its JSON pointer inside the
    ///     text, in document order, through objects and arrays, and that a text without a reference, an empty text and no text give no report.
    /// </summary>
    [Fact]
    public void FeatureCatalog_VisitCallerConfig_ReportsEveryExpressionReferenceAtItsPointer()
    {
        // Arrange: a reference in an object, a reference in an array of an object, a reference whose content is not searched, and a property named expr that is not a reference
        const string text = """
            { "axis": { "labelFontSize": { "expr": "12" } },
              "legend": { "items": [ 1, { "titleFontSize": { "expr": "p" } } ] },
              "view": { "stroke": "red", "expr": 5 },
              "mark/a": { "expr": { "expr": "x" } } }
            """;

        // Act
        var reports = FeatureCatalog.VisitCallerConfig(text);

        // Assert: three references, in order (the third is inside a property named expr whose value is an object, and its name has an escaped slash); each is an unsupported feature
        // with the pointer in the message and no location
        Assert.Equal(["vl-expr-ref", "vl-expr-ref", "vl-expr-ref"], reports.Select(r => r.Id));
        Assert.Contains("/axis/labelFontSize", reports[0].Message, StringComparison.Ordinal);
        Assert.Contains("/legend/items/1/titleFontSize", reports[1].Message, StringComparison.Ordinal);
        Assert.Contains("/mark~1a/expr", reports[2].Message, StringComparison.Ordinal);
        Assert.All(reports, r => Assert.Equal((FeatureReportKind.UnsupportedFeature, false), (r.Kind, r.Location.IsKnown)));
        Assert.Empty(FeatureCatalog.VisitCallerConfig("""{ "axis": { "labelFontSize": 12 } }"""));
        Assert.Empty(FeatureCatalog.VisitCallerConfig(string.Empty));
        Assert.Empty(FeatureCatalog.VisitCallerConfig(null));
    }
    /// <param name="sort">The text of the <c>sort</c> value.</param>
    /// <param name="reported">Whether <c>vl-encoding-sort</c> is expected.</param>
    [Theory]
    [InlineData("\"ascending\"", false)]
    [InlineData("[\"b\", \"a\"]", false)]
    [InlineData("{\"op\":\"sum\",\"field\":\"v\"}", false)]
    [InlineData("{\"op\":\"count\"}", false)]
    [InlineData("{\"op\":\"median\",\"field\":\"v\",\"order\":\"descending\"}", false)]
    [InlineData("{\"op\":\"sum\",\"field\":\"v\",\"order\":null}", false)]
    [InlineData("{\"op\":\"valid\",\"field\":\"v\"}", false)]
    [InlineData("{\"op\":\"q1\",\"field\":\"v\",\"order\":\"descending\"}", false)]
    [InlineData("{\"field\":\"v\"}", false)]
    [InlineData("{\"encoding\":\"y\",\"order\":\"descending\"}", false)]
    [InlineData("{\"encoding\":\"color\"}", true)]
    [InlineData("{\"op\":\"values\",\"field\":\"v\"}", true)]
    [InlineData("{\"op\":\"exponential\",\"field\":\"v\"}", true)]
    [InlineData("\"-y\"", false)]
    [InlineData("\"x\"", false)]
    [InlineData("\"-color\"", true)]
    public void FeatureCatalog_Visit_SortByFieldIsReportedOnlyForUnsupportedForms(string sort, bool reported)
    {
        // Arrange
        var json = "{\"mark\":\"bar\",\"encoding\":{\"x\":{\"field\":\"k\",\"type\":\"nominal\",\"sort\":" + sort + "},\"y\":{\"field\":\"v\",\"type\":\"quantitative\"}}}";

        // Act
        var ids = Visit(json).Select(r => r.Id).ToList();

        // Assert
        Assert.Equal(reported ? SortReportIds : [], ids);
    }

    /// <summary>
    ///     Validates that a sort that refers to a channel the encoding lacks is reported as <c>vl-encoding-sort</c> with a message that names the channel
    ///     (the specification is the problem, not the renderer), at the sort, and that an operation that cannot order categories keeps the general message.
    /// </summary>
    /// <param name="encoding">The text of the encoding (x always has the sort).</param>
    /// <param name="channel">The channel the message must name, or null for the operation message.</param>
    [Theory]
    [InlineData("""{"x":{"field":"k","type":"nominal","sort":{"encoding":"y"}}}""", "y")]
    [InlineData("""{"x":{"field":"k","type":"nominal","sort":"-y"},"y":{"value":3}}""", "y")]
    [InlineData("""{"x":{"field":"k","type":"nominal","sort":"color"},"y":{"field":"v","type":"quantitative"}}""", "color")]
    [InlineData("""{"x":{"field":"k","type":"nominal","sort":{"encoding":"size","order":"descending"}},"size":{"value":3}}""", "size")]
    [InlineData("""{"x":{"field":"k","type":"nominal","sort":{"op":"values","field":"v"}},"y":{"field":"v","type":"quantitative"}}""", null)]
    public void FeatureCatalog_Visit_SortOfAMissingChannelNamesTheChannel(string encoding, string? channel)
    {
        // Act
        var reports = FeatureCatalog.Visit(SpecParser.Parse("{\"mark\":\"bar\",\"encoding\":" + encoding + "}"));

        // Assert
        var report = Assert.Single(reports);
        Assert.Equal("vl-encoding-sort", report.Id);
        Assert.Equal(FeatureReportKind.UnsupportedFeature, report.Kind);
        Assert.Equal("/encoding/x/sort", report.Location.Pointer);
        if (channel is null)
        {
            Assert.Contains("operation", report.Message, StringComparison.Ordinal);
        }
        else
        {
            Assert.Contains("refers to the '" + channel + "' channel", report.Message, StringComparison.Ordinal);
            Assert.Contains("sorted ascending", report.Message, StringComparison.Ordinal);
        }
    }

    /// <summary>
    ///     Validates that a sort that lists or computes an order of categories is a <c>vl-encoding-sort-ignored</c> warning on a quantitative field with a
    ///     continuous scale, and is not reported for the plain directions, for null, for an order-only object, for a discrete field, or when the scale type is
    ///     a discrete one.
    /// </summary>
    /// <param name="definition">The definition of the <c>x</c> channel.</param>
    /// <param name="reported">Whether the warning is expected.</param>
    [Theory]
    [InlineData("""{"field":"v","type":"quantitative","sort":["a"]}""", true)]
    [InlineData("""{"field":"v","type":"quantitative","sort":[]}""", true)]
    [InlineData("""{"field":"v","type":"quantitative","sort":"-y"}""", true)]
    [InlineData("""{"field":"v","type":"quantitative","sort":{"op":"sum","field":"w"}}""", true)]
    [InlineData("""{"field":"v","type":"quantitative","sort":{"field":"w"}}""", true)]
    [InlineData("""{"field":"v","type":"quantitative","sort":"ascending"}""", false)]
    [InlineData("""{"field":"v","type":"quantitative","sort":"descending"}""", false)]
    [InlineData("""{"field":"v","type":"quantitative","sort":null}""", false)]
    [InlineData("""{"field":"v","type":"quantitative","sort":{"order":"descending"}}""", false)]
    [InlineData("""{"field":"v","type":"nominal","sort":["a"]}""", false)]
    [InlineData("""{"field":"v","type":"ordinal","sort":"-y"}""", false)]
    [InlineData("""{"field":"v","type":"quantitative","scale":{"type":"linear"},"sort":["a"]}""", true)]
    public void FeatureCatalog_Visit_SortOnAContinuousScaleIsIgnoredWithAWarning(string definition, bool reported)
    {
        // Act: the y channel exists, so a channel shorthand is applicable
        var reports = FeatureCatalog.Visit(SpecParser.Parse("{\"mark\":\"point\",\"encoding\":{\"x\":" + definition + ",\"y\":{\"field\":\"w\",\"type\":\"quantitative\"}}}"));

        // Assert
        if (reported)
        {
            var report = Assert.Single(reports);
            Assert.Equal(("vl-encoding-sort-ignored", FeatureReportKind.Warning, "/encoding/x/sort"), (report.Id, report.Kind, report.Location.Pointer));
        }
        else
        {
            Assert.Empty(reports);
        }
    }

    /// <summary>
    ///     Parses a specification whose color channel is the given definition and lists its findings (the specification declares a selection parameter).
    /// </summary>
    /// <param name="color">The JSON text of the color definition.</param>
    /// <returns>The findings as identifier and pointer pairs.</returns>
    private static List<(string Id, string Pointer)> VisitColor(string color) =>
        Visit("{\"params\":[{\"name\":\"sel\",\"select\":\"interval\"}],\"data\":{\"values\":[{\"q\":1,\"g\":\"a\"}]},\"mark\":\"point\",\"encoding\":{\"x\":{\"field\":\"q\",\"type\":\"quantitative\"},\"color\":" + color + "}}")
            .ToList();

    /// <summary>
    ///     Validates that the catalog does not write the text of a predicate to find out whether it can be evaluated: a color condition whose test is a 100,000 character field name
    ///     with 100 members, 10 million characters as an expression (within the budget of the parser, which compiles it), is visited without allocating anywhere near that text again.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_DoesNotExpandAnOverBudgetPredicate()
    {
        // Arrange
        var members = string.Join(", ", Enumerable.Repeat("1", 100));
        var tree = SpecParser.Parse(
            "{\"data\":{\"values\":[{\"q\":1}]},\"mark\":\"point\",\"encoding\":{\"x\":{\"field\":\"q\",\"type\":\"quantitative\"},\"color\":{\"condition\":{\"test\":{\"field\":\""
            + new string('f', 100_000) + "\",\"oneOf\":[" + members + "]},\"value\":1}}}}");

        // Act
        var before = GC.GetAllocatedBytesForCurrentThread();
        var reports = FeatureCatalog.Visit(tree);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        // Assert: the predicate can be evaluated, so there is nothing to report, and the text of 10 million characters (20 MB) was not written again
        Assert.Empty(reports);
        Assert.True(allocated < 8_000_000, $"{allocated} bytes were allocated.");
    }

    /// <summary>
    ///     Validates that the conditions that the renderer evaluates are not reported: an expression test, the predicate forms, value and field
    ///     conditions, and an array of conditions.
    /// </summary>
    [Theory]
    [InlineData("""{"condition":{"test":"datum.q > 1","value":"red"},"value":"gray"}""")]
    [InlineData("""{"condition":{"test":{"field":"q","gt":1},"value":"red"}}""")]
    [InlineData("""{"condition":{"test":{"and":[{"field":"q","range":[1,3]},{"not":{"field":"g","oneOf":["b"]}}]},"value":"red"}}""")]
    [InlineData("""{"condition":{"test":"datum.q > 1","field":"g","type":"nominal"},"value":"gray"}""")]
    [InlineData("""{"field":"g","type":"nominal","condition":[{"test":"datum.q > 1","value":"red"},{"test":"datum.q > 2","value":"blue"}]}""")]
    public void FeatureCatalog_Visit_ConditionsWithATestAreNotReported(string color) =>
        Assert.Empty(VisitColor(color));

    /// <summary>
    ///     Validates that a condition on a selection parameter, a test that names one, and the legacy <c>selection</c> form are evaluated and not reported.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_ParameterConditionsAreNotReported()
    {
        // Act
        var single = VisitColor("""{"condition":{"param":"sel","value":"red"},"value":"gray"}""");
        var array = VisitColor("""{"condition":[{"test":"datum.q > 1","value":"blue"},{"param":"sel","empty":false,"value":"red"}]}""");
        var inTest = VisitColor("""{"condition":{"test":{"and":[{"field":"q","gt":1},{"param":"sel"}]},"value":"red"}}""");
        var legacy = VisitColor("""{"condition":{"selection":"sel","value":"red"}}""");

        // Assert
        Assert.Empty(single);
        Assert.Empty(array);
        Assert.Empty(inTest);
        Assert.Empty(legacy);
    }

    /// <summary>
    ///     Validates that a time unit or a date-time object in the predicate of a test is evaluated and not reported, that the parts a predicate does not
    ///     apply are the warning <c>vl-predicate-timeunit-part</c> at the time unit, and that a binned unit is not reported (the field is compared as an instant).
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_TimeUnitAndDateTestsAreSupported()
    {
        // Act
        var timeUnit = VisitColor("""{"condition":{"test":{"field":"q","timeUnit":"year","equal":2020},"value":"red"}}""");
        var date = VisitColor("""{"condition":{"test":{"or":[{"field":"q","gt":1},{"field":"q","equal":{"year":2020}}]},"value":"red"}}""");
        var part = VisitColor("""{"condition":{"test":{"field":"q","timeUnit":"yearweek","equal":2020},"value":"red"}}""");
        var binned = VisitColor("""{"condition":{"test":{"field":"q","timeUnit":"binnedyearmonth","equal":2020},"value":"red"}}""");
        var binnedWeek = VisitColor("""{"condition":{"test":{"field":"q","timeUnit":"binnedyearweek","equal":2020},"value":"red"}}""");

        // Assert: a binned unit builds no part, so even the week of a binned yearweek is not a warning
        Assert.Empty(timeUnit);
        Assert.Empty(date);
        Assert.Equal([("vl-predicate-timeunit-part", "/encoding/color/condition/test/timeUnit")], part);
        Assert.Empty(binned);
        Assert.Empty(binnedWeek);
    }

    /// <summary>
    ///     Validates that a condition on a channel that takes none is reported as a whole, and that a position channel keeps the report.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_ConditionOnAChannelThatTakesNoneIsReported()
    {
        // Act
        var reports = Visit("""{"mark":"point","encoding":{"x":{"field":"q","type":"quantitative","condition":{"test":"datum.q > 1","value":1}},"y":{"field":"r","type":"quantitative"}}}""");

        // Assert
        Assert.Equal([("vl-encoding-condition", "/encoding/x/condition")], reports);
    }

    /// <summary>
    ///     Validates that the expressions of a condition are reported for what the engine cannot do (a function outside the whitelist in the test
    ///     and in a value expression), and that the properties of a field condition are visited like those of a channel.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_ConditionExpressionsAndFieldPropertiesAreVisited()
    {
        // Act
        var test = VisitColor("""{"condition":{"test":"datum.q > now()","value":"red"}}""");
        var value = VisitColor("""{"condition":{"test":"datum.q > 1","value":{"expr":"now()"}}}""");
        var field = VisitColor("""{"condition":{"test":"datum.q > 1","field":"q","type":"temporal"},"value":"gray"}""");
        var geo = VisitColor("""{"condition":{"test":"datum.q > 1","field":"q","type":"geojson"},"value":"gray"}""");

        // Assert
        Assert.Equal([("vl-expr-function-now", "/encoding/color/condition/test")], test);
        Assert.Equal([("vl-expr-function-now", "/encoding/color/condition/value/expr")], value);
        Assert.Empty(field);
        Assert.Equal([("vl-type-geojson", "/encoding/color/condition/type")], geo);
    }

    /// <summary>
    ///     Validates that <c>vl-encoding-impute</c> is retired: the <c>impute</c> of a channel other than <c>x</c> and <c>y</c> is ignored without a report (Vega-Lite's <c>ImputeNode</c>
    ///     reads the position channels only; the impute of a position channel is run by the pipeline), as is an explicit null.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Report_ImputeOutsideXAndYIsNotReported()
    {
        // Arrange: a bar chart, so that no mark report is mixed in
        const string json = """
            {
              "data": { "values": [ { "t": 1, "v": 2, "g": "a" } ] },
              "mark": "bar",
              "encoding": {
                "x": { "field": "t", "type": "quantitative", "impute": { "value": 0 } },
                "y": { "field": "v", "type": "quantitative", "impute": { "method": "mean", "keyvals": [1, 2] } },
                "color": { "field": "g", "type": "nominal", "impute": { "value": 1 } },
                "size": { "field": "v", "type": "quantitative", "impute": null }
              }
            }
            """;

        // Act
        var reports = FeatureCatalog.Visit(SpecParser.Parse(json));

        // Assert: the impute of a non-position channel is ignored without a report (Vega-Lite's ImputeNode reads x and y only; vl-encoding-impute is retired)
        Assert.Empty(reports);
    }

    /// <summary>
    ///     Validates the warning <c>vl-encoding-stack-impute-bin</c>: a stacked line or area with stack-by fields whose dimension channel is binned is not imputed, and
    ///     the warning is located at the dimension definition; no warning without the bin, without a layer, with <c>impute: null</c> on the stacked channel, for a mark that
    ///     is not a path mark or when the marks are not stacked.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Report_StackImputeBinWarnsAboutABinnedDimension()
    {
        // Arrange
        static string Area(string mark, string x, string y, string color) =>
            "{\"mark\":\"" + mark + "\",\"encoding\":{\"x\":" + x + ",\"y\":" + y + color + "}}";
        const string Binned = """{"field":"t","type":"quantitative","bin":true}""";
        const string Plain = """{"field":"t","type":"ordinal"}""";
        const string Measure = """{"field":"v","type":"quantitative"}""";
        const string Layer = ",\"color\":{\"field\":\"g\",\"type\":\"nominal\"}";
        static List<(string Id, string Pointer)> Stack(string json) => [.. FeatureCatalog.Visit(SpecParser.Parse(json)).Where(r => r.Id == "vl-encoding-stack-impute-bin").Select(r => (r.Id, r.Location.Pointer))];

        // Act
        var area = FeatureCatalog.Visit(SpecParser.Parse(Area("area", Binned, Measure, Layer))).Where(r => r.Id == "vl-encoding-stack-impute-bin").ToList();
        var line = Stack(Area("line", Binned, """{"field":"v","type":"quantitative","stack":"zero"}""", Layer));
        var horizontal = Stack("{\"mark\":\"area\",\"encoding\":{\"y\":" + Binned + ",\"x\":" + Measure + Layer + "}}");

        // Assert: located at the dimension definition, as a warning
        var areaReport = Assert.Single(area);
        Assert.Equal("/encoding/x", areaReport.Location.Pointer);
        Assert.Equal(FeatureReportKind.Warning, areaReport.Kind);
        Assert.Contains("binned 'x' channel", areaReport.Message, StringComparison.Ordinal);
        Assert.Equal([("vl-encoding-stack-impute-bin", "/encoding/x")], line);
        Assert.Equal([("vl-encoding-stack-impute-bin", "/encoding/y")], horizontal);

        // Assert: nothing to warn about without the bin, a layer or the stack impute, or for another mark
        Assert.Empty(Stack(Area("area", Plain, Measure, Layer)));
        Assert.Empty(Stack(Area("area", Binned, Measure, string.Empty)));
        Assert.Empty(Stack(Area("area", Binned, """{"field":"v","type":"quantitative","impute":null}""", Layer)));
        Assert.Empty(Stack(Area("area", Binned, """{"field":"v","type":"quantitative","stack":null}""", Layer)));
        Assert.Empty(Stack(Area("bar", Binned, Measure, Layer)));
        Assert.Empty(Stack(Area("line", Binned, Measure, Layer)));
        Assert.Single(Stack(Area("area", Binned, """{"field":"v","type":"quantitative","impute":{"value":1}}""", Layer)));
    }

    /// <summary>
    ///     Validates that <c>line</c>, <c>area</c> and <c>trail</c> are drawn (no report, not even with the properties that they read), and that <c>geoshape</c>, <c>image</c> and the
    ///     composite marks are still reported at the mark.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Report_LineAreaTrailAreSupportedAndGeoshapeImageAreNot()
    {
        // Arrange: a path mark with every property that the mark builder reads
        const string properties = """
            "interpolate": "monotone", "tension": 0.5, "invalid": "break-paths-show-path-domains", "order": false, "strokeDash": [4, 2], "strokeDashOffset": 1,
            "strokeCap": "round", "strokeJoin": "round", "strokeMiterLimit": 3, "point": { "color": "red" }, "line": true
            """;
        foreach (var type in new[] { "line", "area", "trail" })
        {
            // Act
            var reports = Visit("{ \"mark\": { \"type\": \"" + type + "\", " + properties + " }, \"encoding\": { \"x\": { \"field\": \"a\", \"type\": \"quantitative\" } } }");

            // Assert
            Assert.Empty(reports);
            Assert.Empty(Visit("{ \"mark\": \"" + type + "\" }"));
        }

        // Assert: the marks that stay unsupported are reported at the mark (also with the properties of a path mark); the composite marks are drawn (Phase 10) and their ids are retired
        Assert.Equal([("vl-mark-geoshape", "/mark")], Visit("{ \"mark\": { \"type\": \"geoshape\", \"invalid\": \"show\", \"interpolate\": \"bundle\" } }"));

        // Assert: the image mark is drawn when the caller supplies a resolver (Phase 13), so it is reported like a drawn mark; without a resolver it is also reported as itself; invalid: show is drawn now
        Assert.Equal(
            [("vl-mark-image", "/mark")],
            Visit("{ \"mark\": { \"type\": \"image\", \"invalid\": \"show\", \"interpolate\": \"bundle\" } }"));
        Assert.DoesNotContain(Visit("{ \"mark\": \"boxplot\" }"), r => r.Id == "vl-mark-boxplot");
        Assert.DoesNotContain(Visit("{ \"mark\": \"errorbar\" }"), r => r.Id == "vl-mark-errorbar");
        Assert.DoesNotContain(Visit("{ \"mark\": \"errorband\" }"), r => r.Id == "vl-mark-errorband");
    }

    /// <summary>
    ///     Validates which channels the path marks accept and which they report: <c>x2</c> and <c>y2</c> for an area with the channel they extend, <c>size</c> not for an area,
    ///     <c>strokeDash</c> not for an area and a trail, <c>shape</c> not for a path mark whose point overlay is off, <c>angle</c> never, and <c>order</c> and <c>detail</c> always.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Report_ChannelGatingFollowsTheSupportTable()
    {
        // Arrange: (mark, extra channels, expected identifiers)
        (string Mark, string Channels, string[] Expected)[] table =
        [
            ("area", ", \"y2\": { \"field\": \"c\" }", []),
            ("area", ", \"x2\": { \"field\": \"c\" }", []),
            ("line", ", \"y2\": { \"field\": \"c\" }", ["vl-channel-y2"]),
            ("trail", ", \"x2\": { \"field\": \"c\" }", ["vl-channel-x2"]),
            ("area", ", \"size\": { \"field\": \"c\", \"type\": \"quantitative\" }", ["vl-channel-size"]),
            ("line", ", \"size\": { \"field\": \"c\", \"type\": \"quantitative\" }", []),
            ("trail", ", \"size\": { \"field\": \"c\", \"type\": \"quantitative\" }", []),
            ("line", ", \"strokeDash\": { \"field\": \"c\", \"type\": \"nominal\" }", []),
            ("area", ", \"strokeDash\": { \"field\": \"c\", \"type\": \"nominal\" }", ["vl-channel-strokedash"]),
            ("trail", ", \"strokeDash\": { \"field\": \"c\", \"type\": \"nominal\" }", ["vl-channel-strokedash"]),
            ("line", ", \"shape\": { \"field\": \"c\", \"type\": \"nominal\" }", []),
            ("area", ", \"angle\": { \"field\": \"c\", \"type\": \"quantitative\" }", ["vl-channel-angle"]),
            ("line", ", \"detail\": [ { \"field\": \"c\" } ], \"order\": { \"field\": \"d\" }", []),
            ("area", ", \"detail\": { \"field\": \"c\" }, \"order\": [ { \"field\": \"d\" } ]", []),
            ("trail", ", \"order\": { \"value\": null }", []),
            ("bar", ", \"detail\": { \"field\": \"c\" }", []),
            ("line", ", \"text\": { \"field\": \"c\" }", ["vl-channel-text"]),
            ("line", ", \"theta\": { \"field\": \"c\" }", ["vl-channel-theta"]),
        ];

        foreach (var (mark, channels, expected) in table)
        {
            // Act
            var json = "{ \"mark\": \"" + mark + "\", \"encoding\": { \"x\": { \"field\": \"a\", \"type\": \"quantitative\" }, \"y\": { \"field\": \"b\", \"type\": \"quantitative\", \"stack\": null }" + channels + " } }";
            var ids = Visit(json).Select(r => r.Id).ToList();

            // Assert
            Assert.Equal(expected, ids);
        }
    }

    /// <summary>
    ///     Validates the identifiers of the invalid data modes and of the bundle interpolation of an area: <c>show</c> and null are drawn (<c>vl-mark-invalid-show</c> is retired), the modes that filter
    ///     the domains are warned about, and the bundle interpolation of an area (not of a line) is unsupported.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Report_InvalidShowDomainsAndBundleAreaIds()
    {
        // Arrange
        static List<(string Id, string Pointer, FeatureReportKind Kind)> Report(string mark) =>
            [.. FeatureCatalog.Visit(SpecParser.Parse("{ \"mark\": " + mark + " }")).Select(r => (r.Id, r.Location.Pointer, r.Kind))];

        // Assert: show and null are drawn, so they are not reported
        Assert.Empty(Report("""{ "type": "line", "invalid": "show" }"""));
        Assert.Empty(Report("""{ "type": "area", "invalid": null }"""));

        // Assert: the modes that leave the invalid rows out of the scale domains are warned about
        Assert.Equal([("vl-mark-invalid-domains", "/mark/invalid", FeatureReportKind.Warning)], Report("""{ "type": "line", "invalid": "filter" }"""));
        Assert.Equal([("vl-mark-invalid-domains", "/mark/invalid", FeatureReportKind.Warning)], Report("""{ "type": "trail", "invalid": "break-paths-filter-domains" }"""));

        // Assert: the modes that keep the rows in the domains are not reported
        Assert.Empty(Report("""{ "type": "line", "invalid": "break-paths-show-domains" }"""));
        Assert.Empty(Report("""{ "type": "line", "invalid": "break-paths-show-path-domains" }"""));

        // Assert: the bundle interpolation of an area is unsupported, at the value; a line draws it and another interpolation is fine for an area
        Assert.Equal([("vl-mark-interpolate-bundle-area", "/mark/interpolate", FeatureReportKind.UnsupportedFeature)], Report("""{ "type": "area", "interpolate": "bundle" }"""));
        Assert.Empty(Report("""{ "type": "line", "interpolate": "bundle" }"""));
        Assert.Empty(Report("""{ "type": "area", "interpolate": "step" }"""));
    }

    /// <summary>
    ///     Validates that the <c>invalid</c> mode and the <c>interpolate</c> name that a mark gets from the configuration (<c>config.&lt;mark&gt;</c>, <c>config.mark</c> and <c>config.style</c>) are reported
    ///     exactly as when the mark definition gives them, at the value in the configuration, with the same precedence as the mark builder uses, and once however many marks use the value.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Report_ConfigValuesOfInvalidAndInterpolateAreReportedAtTheConfig()
    {
        // Arrange
        static List<(string Id, string Pointer, FeatureReportKind Kind)> Report(string json) =>
            [.. FeatureCatalog.Visit(SpecParser.Parse(json)).Where(r => r.Id.StartsWith("vl-mark-", StringComparison.Ordinal)).Select(r => (r.Id, r.Location.Pointer, r.Kind))];

        // Assert: show and null from the configuration are drawn (not reported); the filter modes warn at the value in the configuration
        Assert.Empty(Report("""{ "mark": "line", "config": { "line": { "invalid": "show" } } }"""));
        Assert.Empty(Report("""{ "mark": { "type": "area" }, "config": { "mark": { "invalid": null } } }"""));
        Assert.Equal([("vl-mark-invalid-domains", "/config/line/invalid", FeatureReportKind.Warning)], Report("""{ "mark": "line", "config": { "line": { "invalid": "filter" } } }"""));
        Assert.Equal([("vl-mark-invalid-domains", "/config/mark/invalid", FeatureReportKind.Warning)], Report("""{ "mark": "trail", "config": { "mark": { "invalid": "filter" } } }"""));
        Assert.Empty(Report("""{ "mark": "line", "config": { "mark": { "invalid": "break-paths-show-domains" } } }"""));

        // Assert: the configuration of another mark type does not apply
        Assert.Empty(Report("""{ "mark": "line", "config": { "area": { "invalid": "filter" } } }"""));

        // Assert: the bundle interpolation of an area from the configuration is reported, that of a line is not; an unknown name is reported for a line and an area (it is drawn as a linear
        // line), but not for a mark that has no curve
        Assert.Equal([("vl-mark-interpolate-bundle-area", "/config/area/interpolate", FeatureReportKind.UnsupportedFeature)], Report("""{ "mark": "area", "config": { "area": { "interpolate": "bundle" } } }"""));
        Assert.Equal([("vl-mark-interpolate-bundle-area", "/config/mark/interpolate", FeatureReportKind.UnsupportedFeature)], Report("""{ "mark": "area", "config": { "mark": { "interpolate": "bundle" } } }"""));
        Assert.Empty(Report("""{ "mark": "line", "config": { "line": { "interpolate": "bundle" } } }"""));
        Assert.Equal([("vl-mark-interpolate-unknown", "/config/line/interpolate", FeatureReportKind.UnsupportedFeature)], Report("""{ "mark": "line", "config": { "line": { "interpolate": "zigzag" } } }"""));
        Assert.Equal([("vl-mark-interpolate-unknown", "/config/mark/interpolate", FeatureReportKind.UnsupportedFeature)], Report("""{ "mark": "area", "config": { "mark": { "interpolate": "catmull-rom-open" } } }"""));
        Assert.Empty(Report("""{ "mark": "trail", "config": { "mark": { "interpolate": "zigzag" } } }"""));
        Assert.Empty(Report("""{ "mark": "bar", "config": { "mark": { "interpolate": "zigzag" } } }"""));
        Assert.Empty(Report("""{ "mark": "line", "config": { "mark": { "interpolate": 3 } } }"""));

        // Assert: the mark definition wins over the configuration, config.<mark> over config.mark, and a style of the mark over both of those (the later style wins); the sentinel is the
        // filter mode, which is reported as a warning
        Assert.Empty(Report("""{ "mark": { "type": "line", "invalid": "break-paths-show-domains" }, "config": { "line": { "invalid": "filter" } } }"""));
        Assert.Empty(Report("""{ "mark": "line", "config": { "line": { "invalid": "break-paths-show-domains" }, "mark": { "invalid": "filter" } } }"""));
        Assert.Equal(
            [("vl-mark-invalid-domains", "/config/style/loud/invalid", FeatureReportKind.Warning)],
            Report("""{ "mark": { "type": "line", "style": "loud" }, "config": { "line": { "invalid": "break-paths-show-domains" }, "style": { "loud": { "invalid": "filter" } } } }"""));
        Assert.Empty(Report("""{ "mark": { "type": "line", "style": ["loud", "quiet"] }, "config": { "style": { "loud": { "invalid": "filter" }, "quiet": { "invalid": "break-paths-show-domains" } } } }"""));

        // Assert: the style of the mark type itself (config.style.line) is read, as the mark builder reads it
        Assert.Equal(
            [("vl-mark-invalid-domains", "/config/style/line/invalid", FeatureReportKind.Warning)],
            Report("""{ "mark": "line", "config": { "style": { "line": { "invalid": "filter" } } } }"""));

        // Assert: a value in the configuration that two marks use is reported once
        Assert.Equal(
            [("vl-mark-invalid-domains", "/config/mark/invalid", FeatureReportKind.Warning)],
            Report("""{ "layer": [ { "mark": "line" }, { "mark": "point" } ], "config": { "mark": { "invalid": "filter" } } }"""));

        // Assert: an unsupported mark is reported at the mark only, as before
        Assert.Equal([("vl-mark-geoshape", "/mark", FeatureReportKind.UnsupportedFeature)], Report("""{ "mark": "geoshape", "config": { "mark": { "invalid": "filter" } } }"""));
    }

    /// <summary>
    ///     Validates that the text mark is supported, that the <c>text</c> channel is drawn by it only (any other mark reports <c>vl-channel-text</c> and ignores the channel), that a binned
    ///     text field is supported, that a custom <c>formatType</c> of the channel is reported and the evaluated ones are not, and that the <c>size</c> and <c>angle</c> channels are drawn by text.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Report_TextIsSupportedAndItsChannelsAreGated()
    {
        // Assert: the mark is not reported, as a string and as a definition, with its own properties
        Assert.Empty(Visit("""{ "mark": "text" }"""));
        Assert.Empty(Visit("""{ "mark": { "type": "text", "text": ["a", "b"], "lineBreak": "|", "limit": 40, "fontWeight": 700 } }"""));

        // Assert: the text channel is drawn by the text mark, with a size, an angle, a format and a bin
        Assert.Empty(Visit(
            """
            { "mark": "text", "encoding": { "x": { "field": "a", "type": "quantitative" }, "size": { "field": "b", "type": "quantitative" }, "angle": { "value": 30 },
              "text": { "field": "c", "type": "quantitative", "format": ".2f", "formatType": "number", "bin": true } } }
            """));
        Assert.Empty(Visit("""{ "mark": "text", "encoding": { "text": { "field": "c", "type": "temporal", "format": "%Y", "formatType": "utc" } } }"""));
        Assert.Empty(Visit("""{ "mark": "text", "encoding": { "text": { "value": ["a", "b"] } } }"""));

        // Assert: every other mark ignores the channel and says so at the channel
        foreach (var mark in new[] { "point", "circle", "square", "bar", "rect", "tick", "rule", "line", "area", "trail" })
        {
            Assert.Equal(
                [("vl-channel-text", "/encoding/text")],
                Visit("{ \"mark\": \"" + mark + "\", \"encoding\": { \"text\": { \"field\": \"c\", \"type\": \"nominal\" } } }"));
        }

        // Assert: a custom format type is reported at the formatType; number, time and utc are evaluated
        Assert.Equal(
            [("vl-format-type-custom", "/encoding/text/formatType")],
            Visit("""{ "mark": "text", "encoding": { "text": { "field": "c", "type": "quantitative", "format": "x", "formatType": "mine" } } }"""));
        foreach (var formatType in new[] { "number", "time", "utc" })
        {
            Assert.Empty(Visit("{ \"mark\": \"text\", \"encoding\": { \"text\": { \"field\": \"c\", \"type\": \"quantitative\", \"formatType\": \"" + formatType + "\" } } }"));
        }

        // Assert: a bin that is binned already has no meaning for a label (the position channels read it), a plain bin does
        Assert.Equal(
            [("vl-encoding-bin", "/encoding/text/bin")],
            Visit("""{ "mark": "text", "encoding": { "text": { "field": "c", "type": "quantitative", "bin": "binned" } } }"""));
    }

    /// <summary>
    ///     Validates that the arc mark is supported with its own properties, that <c>theta</c> and <c>radius</c> are drawn by an arc and a text mark and <c>theta2</c> and <c>radius2</c> by an arc only
    ///     (every other mark reports <c>vl-channel-&lt;name&gt;</c> at the channel and ignores it), that <c>size</c> and <c>strokeDash</c> are reported on an arc, that the <c>bandPosition</c> of a
    ///     stacked polar channel of a text mark is accepted, and that the geographic channels and the marks that stay unsupported still report.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Report_ArcIsSupportedAndPolarChannelsAreGated()
    {
        // Assert: the mark is not reported, as a string and as a definition, with its own properties and every polar channel
        Assert.Empty(Visit("""{ "mark": "arc" }"""));
        Assert.Empty(Visit("""{ "mark": { "type": "arc", "innerRadius": 20, "outerRadius": 80, "radius": 90, "radius2": 10, "theta": 0, "theta2": 1, "padAngle": 0.02, "cornerRadius": 3 } }"""));
        Assert.Empty(Visit(
            """
            { "mark": "arc", "encoding": { "theta": { "field": "a", "type": "quantitative", "stack": true }, "radius": { "field": "b", "type": "quantitative", "scale": { "type": "sqrt", "zero": true, "rangeMin": 20 } },
              "theta2": { "value": 3 }, "radius2": { "field": "c", "type": "quantitative" }, "color": { "field": "d", "type": "nominal" } } }
            """));

        // Assert: a text mark draws theta and radius but not their second ends
        Assert.Empty(Visit("""{ "mark": "text", "encoding": { "theta": { "field": "a", "type": "quantitative" }, "radius": { "value": 60 } } }"""));
        Assert.Equal(
            [("vl-channel-theta2", "/encoding/theta2"), ("vl-channel-radius2", "/encoding/radius2")],
            Visit("""{ "mark": "text", "encoding": { "theta2": { "field": "a", "type": "quantitative" }, "radius2": { "value": 1 } } }"""));

        // Assert: every other mark reports all four channels at the channel
        foreach (var mark in new[] { "point", "circle", "square", "bar", "rect", "tick", "rule", "line", "area", "trail" })
        {
            Assert.Equal(
                [("vl-channel-theta", "/encoding/theta"), ("vl-channel-radius", "/encoding/radius"), ("vl-channel-theta2", "/encoding/theta2"), ("vl-channel-radius2", "/encoding/radius2")],
                Visit("{ \"mark\": \"" + mark + "\", \"encoding\": { \"theta\": { \"field\": \"a\" }, \"radius\": { \"field\": \"b\" }, \"theta2\": { \"field\": \"a\" }, \"radius2\": { \"field\": \"b\" } } }"));
        }

        // Assert: an arc has no size and no dash (Vega-Lite ignores them), and still reports a channel that no mark draws
        Assert.Equal(
            [("vl-channel-size", "/encoding/size"), ("vl-channel-strokedash", "/encoding/strokeDash"), ("vl-channel-geo", "/encoding/longitude")],
            Visit(
                """
                { "mark": "arc", "encoding": { "size": { "field": "a", "type": "quantitative" }, "strokeDash": { "field": "b", "type": "nominal" }, "longitude": { "field": "c", "type": "quantitative" } } }
                """));

        // Assert: the band position of a stacked theta or radius of a text mark places the label in its slice and is accepted; anywhere else it is reported as before
        Assert.Empty(Visit(
            """
            { "mark": "text", "encoding": { "theta": { "field": "a", "type": "quantitative", "stack": true, "bandPosition": 0.25 }, "color": { "field": "c", "type": "nominal" } } }
            """));
        Assert.Equal(
            [("vl-encoding-bandposition", "/encoding/theta/bandPosition")],
            Visit("""{ "mark": "text", "encoding": { "theta": { "field": "a", "type": "quantitative", "stack": false, "bandPosition": 0.25 } } }"""));
        Assert.Equal(
            [("vl-encoding-bandposition", "/encoding/theta/bandPosition")],
            Visit("""{ "mark": "arc", "encoding": { "theta": { "field": "a", "type": "quantitative", "bandPosition": 0.25 } } }"""));

        // Assert: a stack on a sqrt radius is not made, and says so like a stack on a sqrt y
        Assert.Equal(
            [("vl-encoding-stack-nonlinear", "/encoding/radius/stack")],
            Visit("""{ "mark": "arc", "encoding": { "radius": { "field": "a", "type": "quantitative", "stack": true, "scale": { "type": "sqrt" } } } }"""));
    }

    /// <summary>
    ///     Validates the selections that are not modeled: an animation (a timer in <c>on</c>), a point selection over the identity of the rows with an initial value, and a top-level selection that two layers of
    ///     a layered view receive are reported at the declaration; the interaction properties and every selection that is modeled are not.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_SelectionsThatAreNotModeledAreReported()
    {
        // Arrange
        const string unit = """{ "mark": "point", "encoding": { "x": { "field": "a", "type": "quantitative" } } }""";
        string Chart(string parameters) => "{ \"params\": " + parameters + ", \"data\": { \"values\": [ { \"a\": 1 } ] }, \"mark\": \"point\", \"encoding\": { \"x\": { \"field\": \"a\", \"type\": \"quantitative\" } } }";

        // Act
        var timer = Visit(Chart("""[ { "name": "t", "select": { "type": "point", "on": "timer" } } ]"""));
        var time = Visit(Chart("""[ { "name": "t", "select": { "type": "point", "encodings": ["time"] } } ]"""));
        var identity = Visit(Chart("""[ { "name": "p", "select": "point", "value": 3 } ]"""));
        var layers = Visit("{ \"params\": [ { \"name\": \"s\", \"select\": \"interval\" } ], \"data\": { \"values\": [ { \"a\": 1 } ] }, \"layer\": [ " + unit + ", " + unit + " ] }");
        var narrowed = Visit("{ \"params\": [ { \"name\": \"s\", \"select\": \"interval\", \"views\": [\"one\"] } ], \"data\": { \"values\": [ { \"a\": 1 } ] }, \"layer\": [ "
            + unit.Replace("\"mark\"", "\"name\": \"one\", \"mark\"", StringComparison.Ordinal) + ", " + unit + " ] }");
        var legacyTimer = Visit("""{ "selection": { "t": { "type": "single", "on": "timer" } }, "data": { "values": [ { "a": 1 } ] }, "mark": "point" }""");
        var modeled = Visit(Chart("""[ { "name": "p", "select": { "type": "point", "fields": ["a"], "on": "dblclick", "clear": false, "toggle": true, "nearest": true }, "value": [ { "a": 1 } ], "bind": { "a": { "input": "range" } } }, { "name": "i", "select": "interval", "bind": "scales" }, { "name": "q", "select": "point" } ]"""));

        // Assert
        Assert.Equal([("vl-param-selection-animation", "/params/0")], timer);
        Assert.Equal([("vl-param-selection-animation", "/params/0")], time);
        Assert.Equal([("vl-param-selection-id", "/params/0")], identity);
        Assert.Equal([("vl-param-selection-layer", "/params/0")], layers);
        Assert.Empty(narrowed);
        Assert.Equal([("vl-param-selection-animation", "/selection/t")], legacyTimer);
        Assert.Empty(modeled);
    }

    /// <summary>
    ///     Validates that the row-identity finding is decided by the effective configuration (the defaults, the specification, then the caller's), as the selection model projects: a point selection
    ///     with a value whose projection the caller's <c>selection.point</c> names is modeled, and one that the caller's configuration puts back on the identity is reported.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_RowIdentityFindingFollowsTheEffectiveConfiguration()
    {
        // Arrange
        const string chart = """{ "params": [ { "name": "p", "select": "point", "value": 3 } ], "data": { "values": [ { "a": 1 } ] }, "mark": "point", "encoding": { "x": { "field": "a", "type": "quantitative" } } }""";
        const string specificationFields = """{ "config": { "selection": { "point": { "fields": ["a"] } } }, "params": [ { "name": "p", "select": "point", "value": 3 } ], "data": { "values": [ { "a": 1 } ] }, "mark": "point" }""";
        List<(string Id, string Pointer)> Effective(string json, string? caller)
        {
            var tree = SpecParser.Parse(json);
            return FeatureCatalog.Visit(tree, ConfigResolver.Resolve(tree, caller)).Select(r => (r.Id, r.Location.Pointer)).ToList();
        }

        // Act
        var plain = Effective(chart, null);
        var callerFields = Effective(chart, """{ "selection": { "point": { "fields": ["a"] } } }""");
        var callerEncodings = Effective(chart, """{ "selection": { "point": { "fields": [], "encodings": ["x"] } } }""");
        var callerRestoresIdentity = Effective(specificationFields, """{ "selection": { "point": { "fields": ["_vgsid_"] } } }""");
        var specificationOnly = Effective(specificationFields, null);

        // Assert
        Assert.Equal([("vl-param-selection-id", "/params/0")], plain);
        Assert.Empty(callerFields);
        Assert.Empty(callerEncodings);
        Assert.Equal([("vl-param-selection-id", "/params/0")], callerRestoresIdentity);
        Assert.Empty(specificationOnly);
    }

    /// <summary>
    ///     Validates that, when asked for, a field definition without a type is reported for information at the channel, naming the field and the type Vega-Lite infers, and that
    ///     nothing is reported without the request, with a written type, for a datum, for a secondary channel, or for the field of an ignored channel.
    /// </summary>
    [Fact]
    public void FeatureCatalog_Visit_FieldWithoutType_ReportsInferredTypeWhenAsked()
    {
        // Arrange: the issue's chart, then one chart with a channel of each kind that is not reported and a time unit that infers temporal
        var issue = SpecParser.Parse("""{ "data": { "values": [ { "a": 1 } ] }, "mark": "bar", "encoding": { "x": { "field": "a" } } }""");
        var mixed = SpecParser.Parse("""
            {
              "data": { "values": [ { "a": 1, "b": 2, "d": "2024-01-01" } ] },
              "mark": "bar",
              "encoding": {
                "x": { "field": "d", "timeUnit": "month" },
                "x2": { "field": "d" },
                "y": { "field": "b", "type": "quantitative" },
                "color": { "datum": "fixed" },
                "tooltip": { "field": "a" }
              }
            }
            """);

        // Act
        var notAsked = FeatureCatalog.Visit(issue);
        var asked = FeatureCatalog.Visit(issue, reportInferredTypes: true);
        var mixedReports = FeatureCatalog.Visit(mixed, reportInferredTypes: true);

        // Assert: nothing unless asked; then one note for information at the channel that names the field and nominal
        Assert.Empty(notAsked);
        var note = Assert.Single(asked);
        Assert.Equal("vl-type-inferred", note.Id);
        Assert.Equal(FeatureReportKind.Info, note.Kind);
        Assert.Equal("/encoding/x", note.Location.Pointer);
        Assert.Contains("'a'", note.Message, StringComparison.Ordinal);
        Assert.Contains("'x' channel", note.Message, StringComparison.Ordinal);
        Assert.Contains("read as nominal", note.Message, StringComparison.Ordinal);

        // Assert: only the x channel without a type is noted (a time unit infers temporal); x2, a written type, a datum and the ignored tooltip are not
        var mixedNote = Assert.Single(mixedReports);
        Assert.Equal(("vl-type-inferred", "/encoding/x"), (mixedNote.Id, mixedNote.Location.Pointer));
        Assert.Contains("read as temporal", mixedNote.Message, StringComparison.Ordinal);
    }
}
