namespace DemaConsulting.CanvasNet.VegaLite.Tests;

/// <summary>
///     The charts that the parity harness of the SVG export adds to the fixtures and the gallery: original charts with made-up numbers
///     that reach the scene items, paints, and strokes the others do not (half-circle slices, corner radii of every kind, dashes, caps,
///     joins, symbols of every shape that rotate, translucent trails, text that rotates, keeps its spaces, and is truncated, and clips).
/// </summary>
internal static class VegaLiteSvgCharts
{
    /// <summary>The folder name that stands for these charts in the corpus.</summary>
    public const string Folder = "Inline";

    /// <summary>Gets the charts by name, in order.</summary>
    public static IReadOnlyList<(string Name, string Json)> All { get; } =
    [
        (
            "pie-halves",
            """
            { "$schema": "https://vega.github.io/schema/vega-lite/v6.json", "width": 200, "height": 200,
              "data": { "values": [ { "g": "a", "v": 1 }, { "g": "b", "v": 1 } ] },
              "mark": "arc",
              "encoding": { "theta": { "field": "v", "type": "quantitative" }, "color": { "field": "g", "type": "nominal" } } }
            """),
        (
            "pie-stroked",
            """
            { "$schema": "https://vega.github.io/schema/vega-lite/v6.json", "width": 200, "height": 200,
              "data": { "values": [ { "g": "a", "v": 1 }, { "g": "b", "v": 3 }, { "g": "c", "v": 2 } ] },
              "mark": { "type": "arc", "stroke": "#ffffff", "strokeWidth": 2, "opacity": 0.85 },
              "encoding": { "theta": { "field": "v", "type": "quantitative" }, "color": { "field": "g", "type": "nominal", "legend": null } } }
            """),
        (
            "donut-rounded",
            """
            { "$schema": "https://vega.github.io/schema/vega-lite/v6.json", "width": 200, "height": 200,
              "data": { "values": [ { "g": "a", "v": 1 }, { "g": "b", "v": 1 }, { "g": "c", "v": 2 } ] },
              "mark": { "type": "arc", "innerRadius": 50, "padAngle": 0.03, "cornerRadius": 6 },
              "encoding": { "theta": { "field": "v", "type": "quantitative" }, "color": { "field": "g", "type": "nominal" } } }
            """),
        (
            "trail-translucent",
            """
            { "$schema": "https://vega.github.io/schema/vega-lite/v6.json", "width": 260, "height": 140,
              "data": { "values": [ { "x": 0, "y": 3 }, { "x": 1, "y": 9 }, { "x": 2, "y": 4 }, { "x": 3, "y": 8 }, { "x": 4, "y": 2 }, { "x": 5, "y": 7 } ] },
              "mark": { "type": "trail", "opacity": 0.6, "stroke": "#1b4f72", "strokeWidth": 1.5 },
              "encoding": { "x": { "field": "x", "type": "quantitative" }, "y": { "field": "y", "type": "quantitative" },
                            "size": { "field": "y", "type": "quantitative", "legend": null } } }
            """),
        (
            "bars-rounded",
            """
            { "$schema": "https://vega.github.io/schema/vega-lite/v6.json", "width": 240, "height": 140,
              "data": { "values": [ { "k": "a", "v": 3 }, { "k": "b", "v": 7 }, { "k": "c", "v": 5 }, { "k": "d", "v": 9 } ] },
              "mark": { "type": "bar", "cornerRadiusTopLeft": 12, "cornerRadiusTopRight": 3, "cornerRadiusBottomRight": 8, "stroke": "#333333", "strokeWidth": 1.5, "fillOpacity": 0.8 },
              "encoding": { "x": { "field": "k", "type": "nominal" }, "y": { "field": "v", "type": "quantitative" } } }
            """),
        (
            "bars-end-radius",
            """
            { "$schema": "https://vega.github.io/schema/vega-lite/v6.json", "width": 240, "height": 140,
              "data": { "values": [ { "k": "a", "v": 3 }, { "k": "b", "v": 7 }, { "k": "c", "v": 5 } ] },
              "mark": { "type": "bar", "cornerRadiusEnd": 10 },
              "encoding": { "x": { "field": "k", "type": "nominal" }, "y": { "field": "v", "type": "quantitative" } } }
            """),
        (
            "rects-rounded",
            """
            { "$schema": "https://vega.github.io/schema/vega-lite/v6.json", "width": 200, "height": 140,
              "data": { "values": [ { "a": "p", "b": "u", "v": 1 }, { "a": "q", "b": "u", "v": 4 }, { "a": "p", "b": "w", "v": 3 }, { "a": "q", "b": "w", "v": 8 } ] },
              "mark": { "type": "rect", "cornerRadius": 8 },
              "encoding": { "x": { "field": "a", "type": "ordinal" }, "y": { "field": "b", "type": "ordinal" }, "color": { "field": "v", "type": "quantitative" } } }
            """),
        (
            "line-dashed",
            """
            { "$schema": "https://vega.github.io/schema/vega-lite/v6.json", "width": 260, "height": 140,
              "data": { "values": [ { "x": 0, "y": 3 }, { "x": 1, "y": 7 }, { "x": 2, "y": 4 }, { "x": 3, "y": 9 }, { "x": 4, "y": 5 } ] },
              "layer": [
                { "mark": { "type": "line", "strokeDash": [7, 3], "strokeDashOffset": 2, "strokeCap": "round", "strokeJoin": "round", "strokeWidth": 3, "opacity": 0.8 },
                  "encoding": { "x": { "field": "x", "type": "quantitative" }, "y": { "field": "y", "type": "quantitative" } } },
                { "mark": { "type": "line", "interpolate": "monotone", "strokeDash": [2, 2, 6], "strokeWidth": 1.5, "color": "#e45756" },
                  "encoding": { "x": { "field": "x", "type": "quantitative" }, "y": { "field": "y", "type": "quantitative" } } },
                { "mark": { "type": "line", "interpolate": "step-after", "strokeJoin": "bevel", "strokeMiterLimit": 2, "strokeWidth": 2, "color": "#54a24b" },
                  "encoding": { "x": { "field": "x", "type": "quantitative" }, "y": { "field": "y", "type": "quantitative" } } } ] }
            """),
        (
            "symbols-every-shape",
            """
            { "$schema": "https://vega.github.io/schema/vega-lite/v6.json", "width": 280, "height": 160,
              "data": { "values": [
                { "x": 1, "y": 1, "s": "circle", "a": 0 }, { "x": 2, "y": 2, "s": "square", "a": 30 }, { "x": 3, "y": 3, "s": "cross", "a": 45 },
                { "x": 4, "y": 4, "s": "diamond", "a": 90 }, { "x": 5, "y": 5, "s": "triangle-up", "a": 15 }, { "x": 6, "y": 6, "s": "triangle-down", "a": 0 },
                { "x": 7, "y": 5, "s": "triangle-left", "a": 120 }, { "x": 8, "y": 4, "s": "triangle-right", "a": 200 }, { "x": 9, "y": 3, "s": "stroke", "a": 70 } ] },
              "mark": { "type": "point", "filled": true, "size": 140, "opacity": 0.75, "stroke": "#222222", "strokeWidth": 1 },
              "encoding": { "x": { "field": "x", "type": "quantitative" }, "y": { "field": "y", "type": "quantitative" },
                            "shape": { "field": "s", "type": "nominal", "scale": { "range": ["circle", "square", "cross", "diamond", "triangle-up", "triangle-down", "triangle-left", "triangle-right", "stroke"] } },
                            "angle": { "field": "a", "type": "quantitative", "scale": { "domain": [0, 360], "range": [0, 360] } } } }
            """),
        (
            "symbols-custom-path",
            """
            { "$schema": "https://vega.github.io/schema/vega-lite/v6.json", "width": 200, "height": 120,
              "data": { "values": [ { "x": 1, "y": 2 }, { "x": 2, "y": 4 }, { "x": 3, "y": 3 } ] },
              "mark": { "type": "point", "shape": "M-1,-1 L1,-1 L0,1 Z", "size": 300, "fill": "#b279a2", "stroke": "#444444" },
              "encoding": { "x": { "field": "x", "type": "quantitative" }, "y": { "field": "y", "type": "quantitative" } } }
            """),
        (
            "text-rotated-spaced-truncated",
            """
            { "$schema": "https://vega.github.io/schema/vega-lite/v6.json", "width": 280, "height": 180,
              "data": { "values": [
                { "x": 1, "y": 1, "t": "Rotated" }, { "x": 2, "y": 2, "t": "Two  words" }, { "x": 3, "y": 3, "t": "A rather long label that is cut" }, { "x": 4, "y": 4, "t": "Plain" } ] },
              "layer": [
                { "mark": { "type": "text", "angle": 30, "fontSize": 13, "fontWeight": "bold", "fontStyle": "italic", "align": "left", "baseline": "middle", "dx": 4 },
                  "encoding": { "x": { "field": "x", "type": "quantitative" }, "y": { "field": "y", "type": "quantitative" }, "text": { "field": "t", "type": "nominal" } } },
                { "mark": { "type": "text", "limit": 60, "fontSize": 11, "color": "#a0302a", "align": "center", "dy": -14 },
                  "encoding": { "x": { "field": "x", "type": "quantitative" }, "y": { "field": "y", "type": "quantitative" }, "text": { "field": "t", "type": "nominal" } } } ],
              "encoding": { "x": { "axis": { "labelAngle": -45, "title": "Horizontal axis with a long title", "titleAngle": 0 } }, "y": { "axis": { "labelAngle": 20 } } } }
            """),
        (
            "text-fonts-serif-mono",
            """
            { "$schema": "https://vega.github.io/schema/vega-lite/v6.json", "width": 240, "height": 120, "title": { "text": "A serif title", "font": "Times New Roman", "fontStyle": "italic" },
              "data": { "values": [ { "x": 1, "y": 1, "t": "mono" }, { "x": 2, "y": 2, "t": "serif" } ] },
              "layer": [
                { "mark": { "type": "text", "font": "Courier New", "fontSize": 14 },
                  "encoding": { "x": { "field": "x", "type": "quantitative" }, "y": { "field": "y", "type": "quantitative" }, "text": { "field": "t", "type": "nominal" } } },
                { "mark": { "type": "text", "font": "Georgia", "fontSize": 14, "dy": 16, "opacity": 0.6 },
                  "encoding": { "x": { "field": "x", "type": "quantitative" }, "y": { "field": "y", "type": "quantitative" }, "text": { "field": "t", "type": "nominal" } } } ] }
            """),
        (
            "points-clipped",
            """
            { "$schema": "https://vega.github.io/schema/vega-lite/v6.json", "width": 200, "height": 140,
              "data": { "values": [ { "x": 0, "y": 0 }, { "x": 1, "y": 3 }, { "x": 2, "y": 5 }, { "x": 3, "y": 2 }, { "x": 4, "y": 8 }, { "x": 5, "y": 1 } ] },
              "layer": [
                { "mark": { "type": "point", "clip": true, "size": 400, "filled": true, "opacity": 0.7 },
                  "encoding": { "x": { "field": "x", "type": "quantitative", "scale": { "domain": [0.5, 3.5] } }, "y": { "field": "y", "type": "quantitative" } } },
                { "mark": { "type": "line", "clip": true, "strokeWidth": 4 },
                  "encoding": { "x": { "field": "x", "type": "quantitative", "scale": { "domain": [0.5, 3.5] } }, "y": { "field": "y", "type": "quantitative" } } } ] }
            """),
        (
            "area-layered-opacity",
            """
            { "$schema": "https://vega.github.io/schema/vega-lite/v6.json", "width": 260, "height": 140,
              "data": { "values": [ { "x": 0, "a": 3, "b": 1 }, { "x": 1, "a": 6, "b": 4 }, { "x": 2, "a": 4, "b": 2 }, { "x": 3, "a": 8, "b": 3 }, { "x": 4, "a": 5, "b": 6 } ] },
              "layer": [
                { "mark": { "type": "area", "interpolate": "basis", "opacity": 0.5, "line": { "strokeWidth": 2 } },
                  "encoding": { "x": { "field": "x", "type": "quantitative" }, "y": { "field": "a", "type": "quantitative" } } },
                { "mark": { "type": "area", "interpolate": "monotone", "opacity": 0.4, "color": "#e45756" },
                  "encoding": { "x": { "field": "x", "type": "quantitative" }, "y": { "field": "b", "type": "quantitative" } } },
                { "mark": { "type": "rule", "strokeDash": [4, 4], "color": "#555555" }, "encoding": { "y": { "datum": 4, "type": "quantitative" } } },
                { "mark": { "type": "tick", "thickness": 3, "size": 20, "color": "#2d6a4f" }, "encoding": { "x": { "field": "x", "type": "quantitative" }, "y": { "field": "b", "type": "quantitative" } } } ] }
            """),
    ];
}
