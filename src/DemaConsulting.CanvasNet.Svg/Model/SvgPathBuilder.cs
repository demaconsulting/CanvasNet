namespace DemaConsulting.CanvasNet.Svg.Model;

/// <summary>A fluent builder of <see cref="SvgPathData"/>, one method per SVG path command.</summary>
/// <remarks>
///     <para>
///         Every coordinate is a <see cref="double"/> that is narrowed once to the <see cref="float"/> of the model. The
///         commands are kept as written: a command is absolute unless its <c>relative</c> argument is
///         <see langword="true"/>, which writes the lower-case form. <see cref="SvgPathData.ToPath"/> resolves them to
///         core geometry.
///     </para>
///     <para>The builder is mutable and not thread-safe; <see cref="Build"/> copies the commands, so it can be called again after more commands.</para>
/// </remarks>
/// <example>
///     <code language="csharp">
///     var d = new SvgPathBuilder().MoveTo(10, 10).LineTo(90, 10).LineTo(50, 80).Close().Build();
///     </code>
/// </example>
public sealed class SvgPathBuilder
{
    /// <summary>The commands added so far.</summary>
    private readonly List<SvgPathCommand> _commands = [];

    /// <summary>Starts a new subpath (<c>M</c>, or <c>m</c> when relative).</summary>
    /// <param name="x">The x coordinate.</param>
    /// <param name="y">The y coordinate.</param>
    /// <param name="relative"><see langword="true"/> when the point is relative to the current point.</param>
    /// <returns>This builder.</returns>
    public SvgPathBuilder MoveTo(double x, double y, bool relative = false) => Add(new SvgMoveTo((float)x, (float)y, relative));

    /// <summary>Draws a line (<c>L</c>, or <c>l</c> when relative).</summary>
    /// <param name="x">The x coordinate of the end point.</param>
    /// <param name="y">The y coordinate of the end point.</param>
    /// <param name="relative"><see langword="true"/> when the point is relative to the current point.</param>
    /// <returns>This builder.</returns>
    public SvgPathBuilder LineTo(double x, double y, bool relative = false) => Add(new SvgLineTo((float)x, (float)y, relative));

    /// <summary>Draws a horizontal line (<c>H</c>, or <c>h</c> when relative).</summary>
    /// <param name="x">The x coordinate of the end point.</param>
    /// <param name="relative"><see langword="true"/> when the coordinate is relative to the current point.</param>
    /// <returns>This builder.</returns>
    public SvgPathBuilder HorizontalLineTo(double x, bool relative = false) => Add(new SvgHorizontalLineTo((float)x, relative));

    /// <summary>Draws a vertical line (<c>V</c>, or <c>v</c> when relative).</summary>
    /// <param name="y">The y coordinate of the end point.</param>
    /// <param name="relative"><see langword="true"/> when the coordinate is relative to the current point.</param>
    /// <returns>This builder.</returns>
    public SvgPathBuilder VerticalLineTo(double y, bool relative = false) => Add(new SvgVerticalLineTo((float)y, relative));

    /// <summary>Draws a cubic Bezier curve (<c>C</c>, or <c>c</c> when relative).</summary>
    /// <param name="x1">The x coordinate of the first control point.</param>
    /// <param name="y1">The y coordinate of the first control point.</param>
    /// <param name="x2">The x coordinate of the second control point.</param>
    /// <param name="y2">The y coordinate of the second control point.</param>
    /// <param name="x">The x coordinate of the end point.</param>
    /// <param name="y">The y coordinate of the end point.</param>
    /// <param name="relative"><see langword="true"/> when the points are relative to the current point.</param>
    /// <returns>This builder.</returns>
    public SvgPathBuilder CurveTo(double x1, double y1, double x2, double y2, double x, double y, bool relative = false) =>
        Add(new SvgCurveTo((float)x1, (float)y1, (float)x2, (float)y2, (float)x, (float)y, relative));

    /// <summary>Draws a smooth cubic Bezier curve (<c>S</c>, or <c>s</c> when relative): the first control point is the reflection of the previous one.</summary>
    /// <param name="x2">The x coordinate of the second control point.</param>
    /// <param name="y2">The y coordinate of the second control point.</param>
    /// <param name="x">The x coordinate of the end point.</param>
    /// <param name="y">The y coordinate of the end point.</param>
    /// <param name="relative"><see langword="true"/> when the points are relative to the current point.</param>
    /// <returns>This builder.</returns>
    public SvgPathBuilder SmoothCurveTo(double x2, double y2, double x, double y, bool relative = false) =>
        Add(new SvgSmoothCurveTo((float)x2, (float)y2, (float)x, (float)y, relative));

    /// <summary>Draws a quadratic Bezier curve (<c>Q</c>, or <c>q</c> when relative).</summary>
    /// <param name="x1">The x coordinate of the control point.</param>
    /// <param name="y1">The y coordinate of the control point.</param>
    /// <param name="x">The x coordinate of the end point.</param>
    /// <param name="y">The y coordinate of the end point.</param>
    /// <param name="relative"><see langword="true"/> when the points are relative to the current point.</param>
    /// <returns>This builder.</returns>
    public SvgPathBuilder QuadraticCurveTo(double x1, double y1, double x, double y, bool relative = false) =>
        Add(new SvgQuadraticCurveTo((float)x1, (float)y1, (float)x, (float)y, relative));

    /// <summary>Draws a smooth quadratic Bezier curve (<c>T</c>, or <c>t</c> when relative): the control point is the reflection of the previous one.</summary>
    /// <param name="x">The x coordinate of the end point.</param>
    /// <param name="y">The y coordinate of the end point.</param>
    /// <param name="relative"><see langword="true"/> when the point is relative to the current point.</param>
    /// <returns>This builder.</returns>
    public SvgPathBuilder SmoothQuadraticCurveTo(double x, double y, bool relative = false) =>
        Add(new SvgSmoothQuadraticCurveTo((float)x, (float)y, relative));

    /// <summary>Draws an elliptical arc (<c>A</c>, or <c>a</c> when relative).</summary>
    /// <param name="rx">The x radius of the ellipse.</param>
    /// <param name="ry">The y radius of the ellipse.</param>
    /// <param name="rotation">The rotation of the ellipse's x axis, in degrees.</param>
    /// <param name="largeArc"><see langword="true"/> to take the larger of the two arcs.</param>
    /// <param name="sweep"><see langword="true"/> to draw in the positive-angle (clockwise on screen) direction.</param>
    /// <param name="x">The x coordinate of the end point.</param>
    /// <param name="y">The y coordinate of the end point.</param>
    /// <param name="relative"><see langword="true"/> when the end point is relative to the current point.</param>
    /// <returns>This builder.</returns>
#pragma warning disable S107 // One argument per field of the SVG arc command, which has seven
    public SvgPathBuilder ArcTo(double rx, double ry, double rotation, bool largeArc, bool sweep, double x, double y, bool relative = false) =>
        Add(new SvgArcTo((float)rx, (float)ry, (float)rotation, largeArc, sweep, (float)x, (float)y, relative));
#pragma warning restore S107

    /// <summary>Closes the current subpath (<c>Z</c>).</summary>
    /// <returns>This builder.</returns>
    public SvgPathBuilder Close() => Add(new SvgClosePath());

    /// <summary>Creates the path data from the commands added so far.</summary>
    /// <returns>The path data.</returns>
    public SvgPathData Build() => new(_commands);

    /// <summary>Appends a command.</summary>
    /// <param name="command">The command.</param>
    /// <returns>This builder.</returns>
    private SvgPathBuilder Add(SvgPathCommand command)
    {
        _commands.Add(command);
        return this;
    }
}
