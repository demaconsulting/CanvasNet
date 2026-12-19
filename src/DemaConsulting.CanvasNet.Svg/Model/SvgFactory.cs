using System.Numerics;
using DemaConsulting.CanvasNet.Svg.Serialization;

namespace DemaConsulting.CanvasNet.Svg.Model;

/// <summary>Concise helpers that build SVG documents, nodes, styles, and transforms from <see cref="double"/> values.</summary>
/// <remarks>
///     <para>
///         The helpers are shorthand for the node records: each returns the record with the arguments set, so a result can
///         be refined with <c>with</c> (<c>Group(...) with { Transform = Translate(10, 5) }</c>). Every number is a
///         <see cref="double"/> that is narrowed once to the <see cref="float"/> of the model.
///     </para>
///     <para>
///         The transform helpers return a <see cref="Matrix3x2"/> in the row-vector convention of
///         <c>System.Numerics</c>: a point is multiplied from the left, so <c>a * b</c> applies <c>a</c> first and then
///         <c>b</c>. The SVG list <c>translate(10 5) rotate(30)</c> is therefore <c>Rotate(30) * Translate(10, 5)</c>, the
///         matrix a <c>transform</c> attribute of that text loads as.
///     </para>
/// </remarks>
/// <example>
///     <code language="csharp">
///     var document = SvgFactory.Document(
///         200,
///         100,
///         SvgFactory.Rect(10, 10, 80, 40, SvgFactory.Style(fill: SvgPaint.Parse("#336699"), stroke: SvgPaint.None)),
///         SvgFactory.Text("Hello", 20, 80, SvgFactory.Style(fontSize: 16)));
///     string svg = document.ToSvgString();
///     </code>
/// </example>
public static class SvgFactory
{
    /// <summary>Creates a document whose root has the given size and a <c>viewBox</c> of the same size at the origin.</summary>
    /// <param name="width">The width, in user units.</param>
    /// <param name="height">The height, in user units.</param>
    /// <param name="children">The children of the root.</param>
    /// <returns>The document.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="children"/> is null.</exception>
    public static SvgDocument Document(double width, double height, params SvgNode[] children) =>
        Document(width, height, (IEnumerable<SvgNode>)children);

    /// <summary>Creates a document whose root has the given size and a <c>viewBox</c> of the same size at the origin.</summary>
    /// <param name="width">The width, in user units.</param>
    /// <param name="height">The height, in user units.</param>
    /// <param name="children">The children of the root.</param>
    /// <returns>The document.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="children"/> is null.</exception>
    public static SvgDocument Document(double width, double height, IEnumerable<SvgNode> children)
    {
        ArgumentNullException.ThrowIfNull(children);
        return new SvgDocument(new SvgRoot
        {
            Width = width,
            Height = height,
            ViewBox = new SvgViewBox(0, 0, (float)width, (float)height),
            Children = [.. children],
        });
    }

    /// <summary>Creates a <c>g</c> group.</summary>
    /// <param name="children">The children.</param>
    /// <returns>The group.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="children"/> is null.</exception>
    public static SvgGroup Group(params SvgNode[] children) => Group((IEnumerable<SvgNode>)children);

    /// <summary>Creates a <c>g</c> group.</summary>
    /// <param name="children">The children.</param>
    /// <returns>The group.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="children"/> is null.</exception>
    public static SvgGroup Group(IEnumerable<SvgNode> children)
    {
        ArgumentNullException.ThrowIfNull(children);
        return new SvgGroup { Children = [.. children] };
    }

    /// <summary>Creates a <c>rect</c>.</summary>
    /// <param name="x">The left edge.</param>
    /// <param name="y">The top edge.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="style">The style, or <see langword="null"/> for none.</param>
    /// <param name="rx">The horizontal corner radius, or <see langword="null"/> for <c>auto</c>.</param>
    /// <param name="ry">The vertical corner radius, or <see langword="null"/> for <c>auto</c>.</param>
    /// <returns>The rectangle.</returns>
    public static SvgRect Rect(double x, double y, double width, double height, SvgStyle? style = null, double? rx = null, double? ry = null) =>
        new()
        {
            X = x,
            Y = y,
            Width = width,
            Height = height,
            Rx = rx,
            Ry = ry,
            Style = style ?? SvgStyle.Empty,
        };

    /// <summary>Creates a <c>circle</c>.</summary>
    /// <param name="cx">The x coordinate of the center.</param>
    /// <param name="cy">The y coordinate of the center.</param>
    /// <param name="r">The radius.</param>
    /// <param name="style">The style, or <see langword="null"/> for none.</param>
    /// <returns>The circle.</returns>
    public static SvgCircle Circle(double cx, double cy, double r, SvgStyle? style = null) =>
        new() { Cx = cx, Cy = cy, R = r, Style = style ?? SvgStyle.Empty };

    /// <summary>Creates an <c>ellipse</c>.</summary>
    /// <param name="cx">The x coordinate of the center.</param>
    /// <param name="cy">The y coordinate of the center.</param>
    /// <param name="rx">The horizontal radius.</param>
    /// <param name="ry">The vertical radius.</param>
    /// <param name="style">The style, or <see langword="null"/> for none.</param>
    /// <returns>The ellipse.</returns>
    public static SvgEllipse Ellipse(double cx, double cy, double rx, double ry, SvgStyle? style = null) =>
        new() { Cx = cx, Cy = cy, Rx = rx, Ry = ry, Style = style ?? SvgStyle.Empty };

    /// <summary>Creates a <c>line</c>.</summary>
    /// <param name="x1">The x coordinate of the start.</param>
    /// <param name="y1">The y coordinate of the start.</param>
    /// <param name="x2">The x coordinate of the end.</param>
    /// <param name="y2">The y coordinate of the end.</param>
    /// <param name="style">The style, or <see langword="null"/> for none.</param>
    /// <returns>The line.</returns>
    public static SvgLine Line(double x1, double y1, double x2, double y2, SvgStyle? style = null) =>
        new() { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Style = style ?? SvgStyle.Empty };

    /// <summary>Creates a <c>polyline</c>.</summary>
    /// <param name="points">The points.</param>
    /// <param name="style">The style, or <see langword="null"/> for none.</param>
    /// <returns>The polyline.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="points"/> is null.</exception>
    public static SvgPolyline Polyline(IEnumerable<Vector2> points, SvgStyle? style = null)
    {
        ArgumentNullException.ThrowIfNull(points);
        return new SvgPolyline { Points = [.. points], Style = style ?? SvgStyle.Empty };
    }

    /// <summary>Creates a <c>polygon</c>.</summary>
    /// <param name="points">The points; the shape is closed from the last to the first.</param>
    /// <param name="style">The style, or <see langword="null"/> for none.</param>
    /// <returns>The polygon.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="points"/> is null.</exception>
    public static SvgPolygon Polygon(IEnumerable<Vector2> points, SvgStyle? style = null)
    {
        ArgumentNullException.ThrowIfNull(points);
        return new SvgPolygon { Points = [.. points], Style = style ?? SvgStyle.Empty };
    }

    /// <summary>Creates a <c>path</c> from <c>d</c> text.</summary>
    /// <param name="d">The path data text.</param>
    /// <param name="style">The style, or <see langword="null"/> for none.</param>
    /// <returns>The path.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="d"/> is null.</exception>
    /// <exception cref="FormatException">Thrown when <paramref name="d"/> is not valid path data.</exception>
    public static SvgPath Path(string d, SvgStyle? style = null) => Path(SvgPathData.Parse(d), style);

    /// <summary>Creates a <c>path</c> from path data.</summary>
    /// <param name="d">The path data; see <see cref="SvgPathBuilder"/>.</param>
    /// <param name="style">The style, or <see langword="null"/> for none.</param>
    /// <returns>The path.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="d"/> is null.</exception>
    public static SvgPath Path(SvgPathData d, SvgStyle? style = null)
    {
        ArgumentNullException.ThrowIfNull(d);
        return new SvgPath { D = d, Style = style ?? SvgStyle.Empty };
    }

    /// <summary>Creates a <c>text</c> of one run of characters at a position.</summary>
    /// <param name="content">The characters; white space collapses as it does in SVG unless <c>xml:space</c> says otherwise.</param>
    /// <param name="x">The x coordinate of the start of the text.</param>
    /// <param name="y">The y coordinate of the baseline.</param>
    /// <param name="style">The style, or <see langword="null"/> for none.</param>
    /// <returns>The text.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="content"/> is null.</exception>
    public static SvgText Text(string content, double x, double y, SvgStyle? style = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        return new SvgText
        {
            Position = new SvgTextPosition { X = [x], Y = [y] },
            Content = [new SvgTextRun(content)],
            Style = style ?? SvgStyle.Empty,
        };
    }

    /// <summary>Creates a <c>use</c> that instantiates the node with an id.</summary>
    /// <param name="id">The <c>id</c> of the referenced node, without <c>#</c>.</param>
    /// <param name="x">The x offset of the instance.</param>
    /// <param name="y">The y offset of the instance.</param>
    /// <param name="style">The style, or <see langword="null"/> for none.</param>
    /// <returns>The <c>use</c>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="id"/> is null.</exception>
    public static SvgUse Use(string id, double x = 0, double y = 0, SvgStyle? style = null)
    {
        ArgumentNullException.ThrowIfNull(id);
        return new SvgUse { Href = new SvgRef<SvgNode>(id), X = x, Y = y, Style = style ?? SvgStyle.Empty };
    }

    /// <summary>Gets the shared instance of a style, so many nodes with the same style hold one object.</summary>
    /// <remarks>
    ///     A drawing with 100,000 marks has a handful of distinct styles; a producer passes the styles it builds through this
    ///     method (<see cref="Style"/> does it for its result) to hold one instance of each rather than one per mark. The
    ///     equal styles are looked up in a bounded, thread-safe cache of the process; once it is full a new style is returned
    ///     as it is. Sharing never changes a document: styles are values, and equal styles are equal either way.
    /// </remarks>
    /// <param name="style">The style.</param>
    /// <returns>The shared instance equal to <paramref name="style"/>, or <paramref name="style"/> itself when it cannot be shared.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="style"/> is null.</exception>
    public static SvgStyle Share(SvgStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        return SvgSharedStyles.Share(style);
    }

    /// <summary>Creates a style from the commonly used properties; a property that is not given stays unspecified.</summary>
    /// <param name="fill">The <c>fill</c> paint.</param>
    /// <param name="stroke">The <c>stroke</c> paint.</param>
    /// <param name="strokeWidth">The <c>stroke-width</c>, in user units.</param>
    /// <param name="opacity">The <c>opacity</c>, 0 to 1.</param>
    /// <param name="fillOpacity">The <c>fill-opacity</c>, 0 to 1.</param>
    /// <param name="strokeOpacity">The <c>stroke-opacity</c>, 0 to 1.</param>
    /// <param name="fontFamily">The <c>font-family</c>: one name, or a comma-separated list as CSS writes it.</param>
    /// <param name="fontSize">The <c>font-size</c>, in user units.</param>
    /// <param name="fontWeight">The <c>font-weight</c> as a number, 1 to 1000 (400 is normal, 700 is bold).</param>
    /// <param name="textAnchor">The <c>text-anchor</c>.</param>
    /// <param name="strokeDashArray">The <c>stroke-dasharray</c> lengths, in user units.</param>
    /// <param name="markerEnd">The <c>id</c> of the <c>marker-end</c> marker, without <c>#</c>.</param>
    /// <param name="markerStart">The <c>id</c> of the <c>marker-start</c> marker, without <c>#</c>.</param>
    /// <param name="markerMid">The <c>id</c> of the <c>marker-mid</c> marker, without <c>#</c>.</param>
    /// <param name="strokeLineCap">The <c>stroke-linecap</c>.</param>
    /// <param name="strokeLineJoin">The <c>stroke-linejoin</c>.</param>
    /// <returns>The style.</returns>
#pragma warning disable S107 // One optional argument per property of the style, all named at the call
    public static SvgStyle Style(
        SvgPaint? fill = null,
        SvgPaint? stroke = null,
        double? strokeWidth = null,
        double? opacity = null,
        double? fillOpacity = null,
        double? strokeOpacity = null,
        string? fontFamily = null,
        double? fontSize = null,
        double? fontWeight = null,
        SvgTextAnchor? textAnchor = null,
        IEnumerable<double>? strokeDashArray = null,
        string? markerEnd = null,
        string? markerStart = null,
        string? markerMid = null,
        SvgLineCap? strokeLineCap = null,
        SvgLineJoin? strokeLineJoin = null) =>
        SvgSharedStyles.Share(new SvgStyle
        {
            Fill = SpecifyReference(fill),
            Stroke = SpecifyReference(stroke),
            StrokeWidth = SpecifyLength(strokeWidth),
            Opacity = SpecifyNumber(opacity),
            FillOpacity = SpecifyNumber(fillOpacity),
            StrokeOpacity = SpecifyNumber(strokeOpacity),
            FontFamily = SpecifyFamilies(fontFamily),
            FontSize = SpecifyFontSize(fontSize),
            FontWeight = SpecifyFontWeight(fontWeight),
            TextAnchor = SpecifyValue(textAnchor),
            StrokeDashArray = SpecifyDashes(strokeDashArray),
            MarkerEnd = SpecifyMarker(markerEnd),
            MarkerStart = SpecifyMarker(markerStart),
            MarkerMid = SpecifyMarker(markerMid),
            StrokeLineCap = SpecifyValue(strokeLineCap),
            StrokeLineJoin = SpecifyValue(strokeLineJoin),
        });
#pragma warning restore S107

    /// <summary>Creates a translation.</summary>
    /// <param name="x">The offset along x.</param>
    /// <param name="y">The offset along y.</param>
    /// <returns>The matrix; see the convention in the remarks of <see cref="SvgFactory"/>.</returns>
    public static Matrix3x2 Translate(double x, double y) => Matrix3x2.CreateTranslation((float)x, (float)y);

    /// <summary>Creates a scale about the origin.</summary>
    /// <param name="sx">The factor along x.</param>
    /// <param name="sy">The factor along y.</param>
    /// <returns>The matrix; see the convention in the remarks of <see cref="SvgFactory"/>.</returns>
    public static Matrix3x2 Scale(double sx, double sy) => Matrix3x2.CreateScale((float)sx, (float)sy);

    /// <summary>Creates a rotation about a point, as SVG <c>rotate(degrees cx cy)</c> does.</summary>
    /// <param name="degrees">The angle in degrees; positive turns from the x axis towards the y axis, clockwise on screen.</param>
    /// <param name="cx">The x coordinate of the center of rotation.</param>
    /// <param name="cy">The y coordinate of the center of rotation.</param>
    /// <returns>The matrix; see the convention in the remarks of <see cref="SvgFactory"/>.</returns>
    public static Matrix3x2 Rotate(double degrees, double cx = 0, double cy = 0) =>
        Matrix3x2.CreateRotation((float)(degrees * (Math.PI / 180.0)), new Vector2((float)cx, (float)cy));

    /// <summary>Specifies a reference-typed property, or leaves it unspecified for <see langword="null"/>.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="value">The value, or <see langword="null"/>.</param>
    /// <returns>The specified value, or the unspecified one.</returns>
    private static SvgValue<T> SpecifyReference<T>(T? value)
        where T : class => value is null ? default : SvgValue<T>.Of(value);

    /// <summary>Specifies a value-typed property, or leaves it unspecified for <see langword="null"/>.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="value">The value, or <see langword="null"/>.</param>
    /// <returns>The specified value, or the unspecified one.</returns>
    private static SvgValue<T> SpecifyValue<T>(T? value)
        where T : struct => value is { } v ? SvgValue<T>.Of(v) : default;

    /// <summary>Specifies a number property, narrowing it to <see cref="float"/>.</summary>
    /// <param name="value">The number, or <see langword="null"/>.</param>
    /// <returns>The specified value, or the unspecified one.</returns>
    private static SvgValue<float> SpecifyNumber(double? value) => value is { } v ? SvgValue<float>.Of((float)v) : default;

    /// <summary>Specifies a length property in user units, narrowing it to <see cref="float"/>.</summary>
    /// <param name="value">The length, or <see langword="null"/>.</param>
    /// <returns>The specified value, or the unspecified one.</returns>
    private static SvgValue<SvgLength> SpecifyLength(double? value) => value is { } v ? SvgValue<SvgLength>.Of(v) : default;

    /// <summary>Specifies a font size in user units.</summary>
    /// <param name="value">The size, or <see langword="null"/>.</param>
    /// <returns>The specified value, or the unspecified one.</returns>
    private static SvgValue<SvgFontSize> SpecifyFontSize(double? value) =>
        value is { } v ? SvgValue<SvgFontSize>.Of(new SvgFontSize(v)) : default;

    /// <summary>Specifies a numeric font weight.</summary>
    /// <param name="value">The weight, or <see langword="null"/>.</param>
    /// <returns>The specified value, or the unspecified one.</returns>
    private static SvgValue<SvgFontWeight> SpecifyFontWeight(double? value) =>
        value is { } v ? SvgValue<SvgFontWeight>.Of(new SvgFontWeight(SvgFontWeightKind.Number, (float)v)) : default;

    /// <summary>Specifies a marker reference.</summary>
    /// <param name="id">The id of the marker, or <see langword="null"/>.</param>
    /// <returns>The specified value, or the unspecified one.</returns>
    private static SvgValue<SvgRef<SvgMarker>> SpecifyMarker(string? id) =>
        id is null ? default : SvgValue<SvgRef<SvgMarker>>.Of(new SvgRef<SvgMarker>(id));

    /// <summary>Specifies a dash array in user units.</summary>
    /// <param name="dashes">The dash lengths, or <see langword="null"/>; an empty sequence is <c>none</c>.</param>
    /// <returns>The specified value, or the unspecified one.</returns>
    private static SvgValue<IReadOnlyList<SvgLength>> SpecifyDashes(IEnumerable<double>? dashes) =>
        dashes is null ? default : SvgValue<IReadOnlyList<SvgLength>>.Of([.. dashes.Select(d => (SvgLength)d)]);

    /// <summary>Specifies a font family list.</summary>
    /// <param name="family">One name or a CSS list, or <see langword="null"/>.</param>
    /// <returns>The specified value, or the unspecified one.</returns>
    private static SvgValue<IReadOnlyList<string>> SpecifyFamilies(string? family)
    {
        if (family is null)
        {
            return default;
        }

        // A name the list grammar rejects is taken whole, so any text is a family name
        string[] names = SvgValueParser.TryParseFontFamily(family, out var parsed) ? parsed : [family];
        return SvgValue<IReadOnlyList<string>>.Of(names);
    }
}
