using System.Collections;
using System.Numerics;
using DemaConsulting.CanvasNet.Geometry;
using Path = DemaConsulting.CanvasNet.Geometry.Path;

namespace DemaConsulting.CanvasNet.Svg.Model;

/// <summary>The kind of a path data command (SVG 2, Paths, "The grammar for path data").</summary>
/// <remarks>New members may be added in a later version, so a <c>switch</c> over it needs a default case.</remarks>
public enum SvgPathCommandKind
{
    /// <summary><c>M</c> or <c>m</c>: start a new subpath.</summary>
    MoveTo,

    /// <summary><c>L</c> or <c>l</c>: a line to a point.</summary>
    LineTo,

    /// <summary><c>H</c> or <c>h</c>: a horizontal line.</summary>
    HorizontalLineTo,

    /// <summary><c>V</c> or <c>v</c>: a vertical line.</summary>
    VerticalLineTo,

    /// <summary><c>C</c> or <c>c</c>: a cubic Bezier curve.</summary>
    CurveTo,

    /// <summary><c>S</c> or <c>s</c>: a smooth cubic Bezier curve.</summary>
    SmoothCurveTo,

    /// <summary><c>Q</c> or <c>q</c>: a quadratic Bezier curve.</summary>
    QuadraticCurveTo,

    /// <summary><c>T</c> or <c>t</c>: a smooth quadratic Bezier curve.</summary>
    SmoothQuadraticCurveTo,

    /// <summary><c>A</c> or <c>a</c>: an elliptical arc.</summary>
    ArcTo,

    /// <summary><c>Z</c> or <c>z</c>: close the subpath.</summary>
    ClosePath,
}

/// <summary>One command of path data, written absolute (upper case letter) or relative (lower case letter).</summary>
/// <remarks>
///     The commands are kept as written, so the path data reads back and writes out as the author wrote them; use
///     <see cref="SvgPathData.ToPath"/> to get the absolute geometry. A command is an immutable value with value equality.
///     The set of commands is closed: only the records of this namespace derive from it.
/// </remarks>
public abstract record SvgPathCommand
{
    /// <summary>Initializes a new instance; the hierarchy is closed to this assembly.</summary>
    /// <param name="isRelative"><see langword="true"/> for a lower case command.</param>
    private protected SvgPathCommand(bool isRelative) => IsRelative = isRelative;

    /// <summary>Gets a value indicating whether the command is relative: a lower case letter, whose coordinates are relative to the current point.</summary>
    public bool IsRelative { get; }

    /// <summary>Gets the kind of the command.</summary>
    public abstract SvgPathCommandKind Kind { get; }

    /// <summary>Gets the command letter as written: upper case when absolute, lower case when relative.</summary>
    public char Letter
    {
        get
        {
            var upper = Kind switch
            {
                SvgPathCommandKind.MoveTo => 'M',
                SvgPathCommandKind.LineTo => 'L',
                SvgPathCommandKind.HorizontalLineTo => 'H',
                SvgPathCommandKind.VerticalLineTo => 'V',
                SvgPathCommandKind.CurveTo => 'C',
                SvgPathCommandKind.SmoothCurveTo => 'S',
                SvgPathCommandKind.QuadraticCurveTo => 'Q',
                SvgPathCommandKind.SmoothQuadraticCurveTo => 'T',
                SvgPathCommandKind.ArcTo => 'A',
                _ => 'Z',
            };
            return IsRelative ? char.ToLowerInvariant(upper) : upper;
        }
    }

    /// <summary>Gets the numbers of the command in the order of the path data grammar, with an arc flag as 0 or 1.</summary>
    /// <returns>The arguments; none for a close.</returns>
    public abstract IReadOnlyList<float> GetArguments();
}

/// <summary>A move-to (<c>M</c>, <c>m</c>).</summary>
/// <param name="X">The x coordinate.</param>
/// <param name="Y">The y coordinate.</param>
/// <param name="IsRelative">Whether the coordinates are relative.</param>
public sealed record SvgMoveTo(float X, float Y, bool IsRelative = false) : SvgPathCommand(IsRelative)
{
    /// <inheritdoc/>
    public override SvgPathCommandKind Kind => SvgPathCommandKind.MoveTo;

    /// <inheritdoc/>
    public override IReadOnlyList<float> GetArguments() => [X, Y];
}

/// <summary>A line-to (<c>L</c>, <c>l</c>).</summary>
/// <param name="X">The x coordinate of the end point.</param>
/// <param name="Y">The y coordinate of the end point.</param>
/// <param name="IsRelative">Whether the coordinates are relative.</param>
public sealed record SvgLineTo(float X, float Y, bool IsRelative = false) : SvgPathCommand(IsRelative)
{
    /// <inheritdoc/>
    public override SvgPathCommandKind Kind => SvgPathCommandKind.LineTo;

    /// <inheritdoc/>
    public override IReadOnlyList<float> GetArguments() => [X, Y];
}

/// <summary>A horizontal line-to (<c>H</c>, <c>h</c>).</summary>
/// <param name="X">The x coordinate of the end point.</param>
/// <param name="IsRelative">Whether the coordinate is relative.</param>
public sealed record SvgHorizontalLineTo(float X, bool IsRelative = false) : SvgPathCommand(IsRelative)
{
    /// <inheritdoc/>
    public override SvgPathCommandKind Kind => SvgPathCommandKind.HorizontalLineTo;

    /// <inheritdoc/>
    public override IReadOnlyList<float> GetArguments() => [X];
}

/// <summary>A vertical line-to (<c>V</c>, <c>v</c>).</summary>
/// <param name="Y">The y coordinate of the end point.</param>
/// <param name="IsRelative">Whether the coordinate is relative.</param>
public sealed record SvgVerticalLineTo(float Y, bool IsRelative = false) : SvgPathCommand(IsRelative)
{
    /// <inheritdoc/>
    public override SvgPathCommandKind Kind => SvgPathCommandKind.VerticalLineTo;

    /// <inheritdoc/>
    public override IReadOnlyList<float> GetArguments() => [Y];
}

/// <summary>A cubic Bezier curve (<c>C</c>, <c>c</c>).</summary>
/// <param name="X1">The x coordinate of the first control point.</param>
/// <param name="Y1">The y coordinate of the first control point.</param>
/// <param name="X2">The x coordinate of the second control point.</param>
/// <param name="Y2">The y coordinate of the second control point.</param>
/// <param name="X">The x coordinate of the end point.</param>
/// <param name="Y">The y coordinate of the end point.</param>
/// <param name="IsRelative">Whether the coordinates are relative.</param>
public sealed record SvgCurveTo(float X1, float Y1, float X2, float Y2, float X, float Y, bool IsRelative = false) : SvgPathCommand(IsRelative)
{
    /// <inheritdoc/>
    public override SvgPathCommandKind Kind => SvgPathCommandKind.CurveTo;

    /// <inheritdoc/>
    public override IReadOnlyList<float> GetArguments() => [X1, Y1, X2, Y2, X, Y];
}

/// <summary>A smooth cubic Bezier curve (<c>S</c>, <c>s</c>): the first control point reflects the previous one.</summary>
/// <param name="X2">The x coordinate of the second control point.</param>
/// <param name="Y2">The y coordinate of the second control point.</param>
/// <param name="X">The x coordinate of the end point.</param>
/// <param name="Y">The y coordinate of the end point.</param>
/// <param name="IsRelative">Whether the coordinates are relative.</param>
public sealed record SvgSmoothCurveTo(float X2, float Y2, float X, float Y, bool IsRelative = false) : SvgPathCommand(IsRelative)
{
    /// <inheritdoc/>
    public override SvgPathCommandKind Kind => SvgPathCommandKind.SmoothCurveTo;

    /// <inheritdoc/>
    public override IReadOnlyList<float> GetArguments() => [X2, Y2, X, Y];
}

/// <summary>A quadratic Bezier curve (<c>Q</c>, <c>q</c>).</summary>
/// <param name="X1">The x coordinate of the control point.</param>
/// <param name="Y1">The y coordinate of the control point.</param>
/// <param name="X">The x coordinate of the end point.</param>
/// <param name="Y">The y coordinate of the end point.</param>
/// <param name="IsRelative">Whether the coordinates are relative.</param>
public sealed record SvgQuadraticCurveTo(float X1, float Y1, float X, float Y, bool IsRelative = false) : SvgPathCommand(IsRelative)
{
    /// <inheritdoc/>
    public override SvgPathCommandKind Kind => SvgPathCommandKind.QuadraticCurveTo;

    /// <inheritdoc/>
    public override IReadOnlyList<float> GetArguments() => [X1, Y1, X, Y];
}

/// <summary>A smooth quadratic Bezier curve (<c>T</c>, <c>t</c>): the control point reflects the previous one.</summary>
/// <param name="X">The x coordinate of the end point.</param>
/// <param name="Y">The y coordinate of the end point.</param>
/// <param name="IsRelative">Whether the coordinates are relative.</param>
public sealed record SvgSmoothQuadraticCurveTo(float X, float Y, bool IsRelative = false) : SvgPathCommand(IsRelative)
{
    /// <inheritdoc/>
    public override SvgPathCommandKind Kind => SvgPathCommandKind.SmoothQuadraticCurveTo;

    /// <inheritdoc/>
    public override IReadOnlyList<float> GetArguments() => [X, Y];
}

/// <summary>An elliptical arc (<c>A</c>, <c>a</c>).</summary>
/// <param name="Rx">The x radius; its sign is kept as written and ignored when the arc is drawn.</param>
/// <param name="Ry">The y radius; its sign is kept as written and ignored when the arc is drawn.</param>
/// <param name="XAxisRotation">The rotation of the ellipse in degrees.</param>
/// <param name="LargeArc">Whether the larger of the two arcs is drawn.</param>
/// <param name="Sweep">Whether the arc is drawn in the positive-angle direction.</param>
/// <param name="X">The x coordinate of the end point.</param>
/// <param name="Y">The y coordinate of the end point.</param>
/// <param name="IsRelative">Whether the end point is relative.</param>
public sealed record SvgArcTo(float Rx, float Ry, float XAxisRotation, bool LargeArc, bool Sweep, float X, float Y, bool IsRelative = false) : SvgPathCommand(IsRelative)
{
    /// <inheritdoc/>
    public override SvgPathCommandKind Kind => SvgPathCommandKind.ArcTo;

    /// <inheritdoc/>
    public override IReadOnlyList<float> GetArguments() => [Rx, Ry, XAxisRotation, LargeArc ? 1f : 0f, Sweep ? 1f : 0f, X, Y];
}

/// <summary>A close-path (<c>Z</c>, <c>z</c>); the two spellings mean the same, so there is no relative form.</summary>
public sealed record SvgClosePath() : SvgPathCommand(false)
{
    /// <inheritdoc/>
    public override SvgPathCommandKind Kind => SvgPathCommandKind.ClosePath;

    /// <inheritdoc/>
    public override IReadOnlyList<float> GetArguments() => [];
}

/// <summary>
///     The data of a <c>path</c> element (<c>d</c>): an immutable list of path commands that reads back and writes out as
///     written, with the conversion to core geometry.
/// </summary>
/// <remarks>
///     <para>
///         The list keeps the commands as the author wrote them (absolute or relative, shorthand <c>H V S T</c> and
///         arcs included), which is what makes a document round-trip. <see cref="ToPath"/> resolves them to the absolute
///         <see cref="Geometry.Path"/> of the canvas, with arcs preserved. The conversion is computed once and cached.
///     </para>
///     <para>
///         Two path data are equal when their commands are equal. The class is immutable and thread-safe.
///     </para>
/// </remarks>
public sealed class SvgPathData : IReadOnlyList<SvgPathCommand>, IEquatable<SvgPathData>
{
    /// <summary>The commands.</summary>
    private readonly SvgPathCommand[] _commands;

    /// <summary>The cached geometry, or <see langword="null"/> until first needed.</summary>
    private Path? _path;

    /// <summary>Initializes a new instance over a copy of <paramref name="commands"/>.</summary>
    /// <param name="commands">The commands in order; must not be null or hold a null.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="commands"/> is null.</exception>
    public SvgPathData(IEnumerable<SvgPathCommand> commands)
    {
        ArgumentNullException.ThrowIfNull(commands);
        _commands = [.. commands];
        if (Array.IndexOf(_commands, null) >= 0)
        {
            throw new ArgumentException("The commands must not hold a null.", nameof(commands));
        }
    }

    /// <summary>Gets the path data with no command.</summary>
    public static SvgPathData Empty { get; } = new([]);

    /// <inheritdoc/>
    public int Count => _commands.Length;

    /// <inheritdoc/>
    public SvgPathCommand this[int index] => _commands[index];

    /// <summary>Creates path data from core geometry, as absolute <c>M L Q C A Z</c> commands.</summary>
    /// <param name="path">The geometry; must not be null.</param>
    /// <returns>The path data.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="path"/> is null.</exception>
    public static SvgPathData FromPath(Path path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var commands = new List<SvgPathCommand>();
        foreach (var subpath in path.Subpaths)
        {
            commands.Add(new SvgMoveTo(subpath.Start.X, subpath.Start.Y));
            foreach (var command in subpath.Commands)
            {
                commands.Add(command.Type switch
                {
                    PathCommandType.LineTo => new SvgLineTo(command.EndPoint.X, command.EndPoint.Y),
                    PathCommandType.QuadraticBezierTo => new SvgQuadraticCurveTo(
                        command.Control1.X, command.Control1.Y, command.EndPoint.X, command.EndPoint.Y),
                    PathCommandType.CubicBezierTo => new SvgCurveTo(
                        command.Control1.X, command.Control1.Y, command.Control2.X, command.Control2.Y, command.EndPoint.X, command.EndPoint.Y),
                    PathCommandType.ArcTo => new SvgArcTo(
                        command.Radius.X, command.Radius.Y, command.RotationDegrees, command.LargeArc, command.Sweep, command.EndPoint.X, command.EndPoint.Y),
                    _ => new SvgClosePath(),
                });
            }
        }

        // The geometry is the one the commands resolve to, so it need not be computed again
        return new SvgPathData(commands) { _path = path };
    }

    /// <summary>Resolves the commands to absolute core geometry.</summary>
    /// <remarks>
    ///     Relative commands become absolute, <c>H V S T</c> become lines and curves, a drawing command after a close
    ///     starts a new subpath at the start of the closed one (SVG 2, Paths), and arc radii are made positive. Path data
    ///     that does not begin with a move-to draws nothing. The result is cached.
    /// </remarks>
    /// <returns>The geometry; empty for no commands.</returns>
    public Path ToPath()
    {
        var path = _path;
        if (path is null)
        {
            path = new Resolver().Resolve(_commands);
            _path = path;
        }

        return path;
    }

    /// <summary>Parses path data text, stopping at the first error.</summary>
    /// <param name="text">The <c>d</c> attribute value.</param>
    /// <param name="data">The commands read before the end of the text or the first error.</param>
    /// <param name="error">A description of the problem when parsing stopped early; <see langword="null"/> otherwise.</param>
    /// <returns><see langword="true"/> when the whole text is valid path data.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="text"/> is null.</exception>
    public static bool TryParse(string text, out SvgPathData data, out string? error)
    {
        ArgumentNullException.ThrowIfNull(text);
        var ok = Serialization.SvgValueParser.TryParsePathData(text, long.MaxValue, out data, out _, out error);
        return ok;
    }

    /// <summary>Parses path data text.</summary>
    /// <param name="text">The <c>d</c> attribute value.</param>
    /// <returns>The path data.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="text"/> is null.</exception>
    /// <exception cref="FormatException">Thrown when the text is not valid path data.</exception>
    public static SvgPathData Parse(string text) =>
        TryParse(text, out var data, out var error) ? data : throw new FormatException(error);

    /// <summary>Formats the commands as <c>d</c> attribute text.</summary>
    /// <returns>The text; the commands exactly as kept, numbers in the shortest round-trip form.</returns>
    /// <exception cref="InvalidOperationException">Thrown when a number is not finite.</exception>
    public override string ToString() => Serialization.SvgValueFormatter.PathData(this);

    /// <inheritdoc/>
    public bool Equals(SvgPathData? other) =>
        other is not null && (ReferenceEquals(this, other) || _commands.AsSpan().SequenceEqual(other._commands));

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is SvgPathData other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var command in _commands)
        {
            hash.Add(command);
        }

        return hash.ToHashCode();
    }

    /// <inheritdoc/>
    public IEnumerator<SvgPathCommand> GetEnumerator() => ((IEnumerable<SvgPathCommand>)_commands).GetEnumerator();

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>A single-use state machine that resolves commands to geometry.</summary>
    private sealed class Resolver
    {
        /// <summary>The builder collecting the geometry.</summary>
        private readonly PathBuilder _builder = new();

        /// <summary>The current point.</summary>
        private Vector2 _current;

        /// <summary>The start of the current subpath.</summary>
        private Vector2 _start;

        /// <summary>The previous cubic control point, for smooth curves, or <see langword="null"/>.</summary>
        private Vector2? _lastCubic;

        /// <summary>The previous quadratic control point, for smooth curves, or <see langword="null"/>.</summary>
        private Vector2? _lastQuad;

        /// <summary><see langword="true"/> after a close until the next move; a drawing command then starts a subpath.</summary>
        private bool _closed;

        /// <summary><see langword="true"/> once a move-to was seen: path data must begin with one (SVG 2, Paths).</summary>
        private bool _started;

        /// <summary>Resolves the commands.</summary>
        /// <param name="commands">The commands.</param>
        /// <returns>The geometry.</returns>
        public Path Resolve(SvgPathCommand[] commands)
        {
            foreach (var command in commands)
            {
                // Path data that does not begin with a move-to is in error, and nothing of it is drawn
                if (!_started && command is not SvgMoveTo)
                {
                    break;
                }

                _started = true;
                var origin = command.IsRelative ? _current : Vector2.Zero;
                switch (command)
                {
                    case SvgMoveTo m:
                        Move(origin + new Vector2(m.X, m.Y));
                        break;
                    case SvgLineTo l:
                        Line(origin + new Vector2(l.X, l.Y));
                        break;
                    case SvgHorizontalLineTo h:
                        Line(new Vector2(command.IsRelative ? _current.X + h.X : h.X, _current.Y));
                        break;
                    case SvgVerticalLineTo v:
                        Line(new Vector2(_current.X, command.IsRelative ? _current.Y + v.Y : v.Y));
                        break;
                    case SvgCurveTo c:
                        Cubic(origin + new Vector2(c.X1, c.Y1), origin + new Vector2(c.X2, c.Y2), origin + new Vector2(c.X, c.Y));
                        break;
                    case SvgSmoothCurveTo s:
                        Cubic(
                            _lastCubic is { } p ? (2 * _current) - p : _current,
                            origin + new Vector2(s.X2, s.Y2),
                            origin + new Vector2(s.X, s.Y));
                        break;
                    case SvgQuadraticCurveTo q:
                        Quad(origin + new Vector2(q.X1, q.Y1), origin + new Vector2(q.X, q.Y));
                        break;
                    case SvgSmoothQuadraticCurveTo t:
                        Quad(_lastQuad is { } tp ? (2 * _current) - tp : _current, origin + new Vector2(t.X, t.Y));
                        break;
                    case SvgArcTo a:
                        Arc(a, origin);
                        break;
                    default:
                        Close();
                        break;
                }
            }

            return _builder.Build();
        }

        /// <summary>Starts a subpath.</summary>
        /// <param name="to">The new current point.</param>
        private void Move(Vector2 to)
        {
            _builder.MoveTo(to);
            _current = _start = to;
            _lastCubic = _lastQuad = null;
            _closed = false;
        }

        /// <summary>Starts an implicit subpath after a close.</summary>
        private void ResumeAfterClose()
        {
            if (_closed)
            {
                _builder.MoveTo(_start);
                _current = _start;
                _closed = false;
            }
        }

        /// <summary>Draws a line.</summary>
        /// <param name="to">The end point.</param>
        private void Line(Vector2 to)
        {
            ResumeAfterClose();
            _builder.LineTo(to);
            _current = to;
            _lastCubic = _lastQuad = null;
        }

        /// <summary>Draws a cubic curve.</summary>
        /// <param name="c1">The first control point.</param>
        /// <param name="c2">The second control point.</param>
        /// <param name="to">The end point.</param>
        private void Cubic(Vector2 c1, Vector2 c2, Vector2 to)
        {
            ResumeAfterClose();
            _builder.CubicBezierTo(c1, c2, to);
            _current = to;
            _lastCubic = c2;
            _lastQuad = null;
        }

        /// <summary>Draws a quadratic curve.</summary>
        /// <param name="control">The control point.</param>
        /// <param name="to">The end point.</param>
        private void Quad(Vector2 control, Vector2 to)
        {
            ResumeAfterClose();
            _builder.QuadraticBezierTo(control, to);
            _current = to;
            _lastQuad = control;
            _lastCubic = null;
        }

        /// <summary>Draws an elliptical arc.</summary>
        /// <param name="arc">The arc command.</param>
        /// <param name="origin">The offset of a relative command.</param>
        private void Arc(SvgArcTo arc, Vector2 origin)
        {
            ResumeAfterClose();
            var end = origin + new Vector2(arc.X, arc.Y);
            _builder.ArcTo(new Vector2(MathF.Abs(arc.Rx), MathF.Abs(arc.Ry)), arc.XAxisRotation, arc.LargeArc, arc.Sweep, end);
            _current = end;
            _lastCubic = _lastQuad = null;
        }

        /// <summary>Closes the current subpath.</summary>
        private void Close()
        {
            if (!_closed)
            {
                _builder.Close();
            }

            _current = _start;
            _closed = true;
            _lastCubic = _lastQuad = null;
        }
    }
}
