using DemaConsulting.CanvasNet.MathMl.Syntax;

namespace DemaConsulting.CanvasNet.MathMl.Tex;

/// <content>
///     The environments (<c>\begin{name}</c> ... <c>\end{name}</c>) and the other tables (<c>\substack</c>): rows, cells,
///     column specifications and the attributes of the <c>mtable</c> each environment stands for.
/// </content>
internal sealed partial class TexParser
{
    /// <summary>
    ///     The rows of a table body.
    /// </summary>
    /// <param name="Rows">The rows, each a list of cell nodes.</param>
    /// <param name="LinesBefore">The indexes of the rows that a <c>\hline</c> precedes (the number of rows for a line after the last row).</param>
    /// <param name="MaxColumns">The largest number of cells of a row.</param>
    private sealed record TableBody(List<List<MathNode>> Rows, HashSet<int> LinesBefore, int MaxColumns);

    /// <summary>
    ///     Reads an environment after its <c>\begin</c>.
    /// </summary>
    /// <param name="token">The <c>\begin</c> token.</param>
    /// <returns>The node.</returns>
    private MathNode ParseEnvironment(TexToken token)
    {
        var location = Loc(token);
        var raw = _lexer.ReadRawGroup();
        if (raw is not { IsClosed: true } nameGroup)
        {
            throw Error("missing environment name: \\begin must be followed by {name}", location, "write \\begin{matrix}, \\begin{aligned}, ...");
        }

        var name = _lexer.Slice(nameGroup.Start, nameGroup.End).Trim();
        if (!TexSymbols.TryGetEnvironment(name, out var environment))
        {
            Unsupported($"the TeX environment '{name}' is not supported; it is drawn as an error marker and its content is skipped", location);
            SkipEnvironment(name, location);
            return Element("merror", location, [Token("mtext", "\\begin{" + name + "}", location)]);
        }

        TexRawText? specification = null;
        if (environment.Kind == TexEnvironmentKind.Array)
        {
            specification = _lexer.ReadRawGroup();
            if (specification is not { IsClosed: true })
            {
                throw Error("missing column specification: \\begin{array} must be followed by {lcr...}", location, "write \\begin{array}{cc}");
            }
        }

        var body = ParseTableBody(name, location);
        return BuildTable(environment, body, specification, location);
    }

    /// <summary>
    ///     Skips the content of an environment that is not supported, up to its matching <c>\end</c>.
    /// </summary>
    /// <param name="name">The name of the environment.</param>
    /// <param name="location">The location of the <c>\begin</c>.</param>
    private void SkipEnvironment(string name, MathMlLocation location)
    {
        var depth = 1;
        while (true)
        {
            var token = _lexer.Next();
            if (token.Kind == TexTokenKind.End)
            {
                throw Error($"missing \\end{{{name}}}: the environment opened here is never closed", location, "add the \\end");
            }

            if (token.Kind == TexTokenKind.Command && token.Text is "begin" or "end"
                && _lexer.ReadRawGroup() is { IsClosed: true } group
                && _lexer.Slice(group.Start, group.End).Trim() == name)
            {
                depth += token.Text == "begin" ? 1 : -1;
                if (depth == 0)
                {
                    return;
                }
            }
        }
    }

    /// <summary>
    ///     Reads <c>\substack{a \\ b}</c>: lines in a column, centered.
    /// </summary>
    /// <param name="token">The command token.</param>
    /// <returns>The <c>mtable</c>.</returns>
    private MathNode ParseSubstack(TexToken token)
    {
        var location = Loc(token);
        var raw = _lexer.ReadRawGroup();
        if (raw is not { IsClosed: true } group)
        {
            throw Error("missing argument: \\substack must be followed by a group {...}", location, "write the lines in braces");
        }

        var saved = _lexer;
        _lexer = new TexLexer(_text, group.Start, group.End, group.Line, group.Column);
        var body = ParseTableBody(null, location);
        _lexer = saved;
        return Element("mtable", location, RowNodes(body, location), ("columnalign", "center"));
    }

    /// <summary>
    ///     Reads the rows of a table up to the <c>\end</c> of the environment (or the end of a range).
    /// </summary>
    /// <param name="name">The name of the environment, or null for a range that ends at its end.</param>
    /// <param name="location">The location of the <c>\begin</c>.</param>
    /// <returns>The rows.</returns>
    private TableBody ParseTableBody(string? name, MathMlLocation location)
    {
        List<List<MathNode>> rows = [];
        HashSet<int> lines = [];
        List<MathNode> cells = [];
        var maxColumns = 0;
        while (true)
        {
            while (_lexer.Peek() is { Kind: TexTokenKind.Command, Text: "hline" })
            {
                _lexer.Next();
                lines.Add(rows.Count);
            }

            var start = _lexer.Peek();
            var items = ParseRow();
            var stop = _lexer.Peek();
            switch (stop.Kind)
            {
                case TexTokenKind.Ampersand:
                    _lexer.Next();
                    cells.Add(Cell(items, Loc(start)));
                    continue;
                case TexTokenKind.RowEnd:
                    _lexer.Next();
                    SkipRowSpacing();
                    cells.Add(Cell(items, Loc(start)));
                    maxColumns = Math.Max(maxColumns, cells.Count);
                    rows.Add(cells);
                    cells = [];
                    continue;
                case TexTokenKind.End when name is null:
                case TexTokenKind.Command when name is not null && stop.Text == "end":
                    break;
                case TexTokenKind.End:
                    throw Error($"missing \\end{{{name}}}: the environment opened here is never closed", location, "add the \\end");
                default:
                    throw Unexpected(stop);
            }

            if (stop.Kind == TexTokenKind.Command)
            {
                _lexer.Next();
                CheckEnd(name!, stop);
            }

            // A \\ before the \end leaves an empty last row, which is not a row
            if (cells.Count > 0 || items.Count > 0 || rows.Count == 0)
            {
                cells.Add(Cell(items, Loc(start)));
                maxColumns = Math.Max(maxColumns, cells.Count);
                rows.Add(cells);
            }

            return new TableBody(rows, lines, maxColumns);
        }
    }

    /// <summary>
    ///     Skips the optional <c>[length]</c> after a <c>\\</c> (the extra space of a row has no meaning here).
    /// </summary>
    private void SkipRowSpacing()
    {
        if (_lexer.ReadOptionalBracket() is { IsClosed: false } open)
        {
            throw Error("missing ]: the space after \\\\ is never closed", At(open.OpenLine, open.OpenColumn), "add the closing ]");
        }
    }

    /// <summary>
    ///     Checks that an <c>\end</c> closes the environment that is open.
    /// </summary>
    /// <param name="name">The name of the open environment.</param>
    /// <param name="end">The <c>\end</c> token (consumed).</param>
    private void CheckEnd(string name, TexToken end)
    {
        var raw = _lexer.ReadRawGroup();
        if (raw is not { IsClosed: true } group)
        {
            throw Error("missing environment name: \\end must be followed by {name}", Loc(end), $"write \\end{{{name}}}");
        }

        var closed = _lexer.Slice(group.Start, group.End).Trim();
        if (closed != name)
        {
            throw Error($"\\end{{{closed}}} does not match \\begin{{{name}}}", Loc(end), $"write \\end{{{name}}}");
        }
    }

    /// <summary>
    ///     Makes a cell, charging it to the cell limit.
    /// </summary>
    /// <param name="items">The content.</param>
    /// <param name="location">The location.</param>
    /// <returns>The <c>mtd</c>.</returns>
    private MathNode Cell(List<MathNode> items, MathMlLocation location)
    {
        if (++_cellCount > _limits.MaxTableCells)
        {
            throw Limit($"the tables have more than {_limits.MaxTableCells} cells (MathMlLimits.MaxTableCells)", location);
        }

        return Element("mtd", location, items.Count == 0 ? [] : [MakeRow(items, location)]);
    }

    /// <summary>
    ///     Makes the <c>mtr</c> elements of a table body.
    /// </summary>
    /// <param name="body">The body.</param>
    /// <param name="location">The location.</param>
    /// <returns>The rows.</returns>
    private List<MathNode> RowNodes(TableBody body, MathMlLocation location) =>
        [.. body.Rows.Select(row => (MathNode)Element("mtr", location, row))];

    /// <summary>
    ///     Builds the node of an environment from its rows.
    /// </summary>
    /// <param name="environment">The environment.</param>
    /// <param name="body">The rows.</param>
    /// <param name="specification">The column specification of an array, or null.</param>
    /// <param name="location">The location of the <c>\begin</c>.</param>
    /// <returns>The node: the table, with its fences.</returns>
    private MathNode BuildTable(TexEnvironment environment, TableBody body, TexRawText? specification, MathMlLocation location)
    {
        List<(string, string)> attributes = [];
        switch (environment.Kind)
        {
            case TexEnvironmentKind.Matrix:
                attributes.Add(("columnspacing", "1em"));
                break;
            case TexEnvironmentKind.SmallMatrix:
                attributes.Add(("columnspacing", "0.5em"));
                break;
            case TexEnvironmentKind.Cases:
                attributes.Add(("columnalign", "left left"));
                attributes.Add(("columnspacing", "1em"));
                break;
            case TexEnvironmentKind.Aligned:
                AddAlignedAttributes(attributes, body.MaxColumns);
                break;
            case TexEnvironmentKind.Gathered:
                attributes.Add(("displaystyle", "true"));
                break;
            default:
                AddArrayAttributes(attributes, specification!.Value, location);
                attributes.Add(("columnspacing", "1em"));
                break;
        }

        AddRowLines(attributes, body, location);
        MathNode table = Element("mtable", location, RowNodes(body, location), [.. attributes]);
        if (environment.Kind == TexEnvironmentKind.SmallMatrix)
        {
            table = Element("mstyle", location, [table], ("scriptlevel", "1"), ("displaystyle", "false"));
        }

        return environment.Open is null && environment.Close is null ? table : Fenced(environment.Open, table, environment.Close, location);
    }

    /// <summary>
    ///     Adds the attributes of aligned equations: right- and left-aligned column pairs with the gap between the pairs.
    /// </summary>
    /// <param name="attributes">The attributes.</param>
    /// <param name="columns">The number of columns.</param>
    private static void AddAlignedAttributes(List<(string, string)> attributes, int columns)
    {
        attributes.Add(("displaystyle", "true"));
        var count = Math.Max(columns, 1);
        attributes.Add(("columnalign", string.Join(' ', Enumerable.Range(0, count).Select(i => i % 2 == 0 ? "right" : "left"))));
        if (count > 1)
        {
            attributes.Add(("columnspacing", string.Join(' ', Enumerable.Range(0, count - 1).Select(i => i % 2 == 0 ? "0em" : "2em"))));
        }
    }

    /// <summary>
    ///     Adds the attributes of an array from its column specification.
    /// </summary>
    /// <param name="attributes">The attributes.</param>
    /// <param name="specification">The column specification: <c>l</c>, <c>c</c> and <c>r</c> columns with <c>|</c> rules between.</param>
    /// <param name="location">The location of the <c>\begin</c>.</param>
    private void AddArrayAttributes(List<(string, string)> attributes, TexRawText specification, MathMlLocation location)
    {
        List<string> aligns = [];
        List<string> rules = [];
        var pendingRule = false;
        var leftRule = false;
        foreach (var c in _lexer.Slice(specification.Start, specification.End))
        {
            switch (c)
            {
                case 'l' or 'c' or 'r':
                    if (aligns.Count > 0)
                    {
                        rules.Add(pendingRule ? "solid" : "none");
                    }

                    leftRule |= pendingRule && aligns.Count == 0;
                    pendingRule = false;
                    aligns.Add(c switch { 'l' => "left", 'r' => "right", _ => "center" });
                    break;
                case '|':
                    pendingRule = true;
                    break;
                case ' ' or '\t' or '\r' or '\n':
                    break;
                default:
                    throw Error(
                        $"the column type '{c}' of the array is not supported",
                        At(specification.Line, specification.Column),
                        "use l, c and r columns, with | for a rule between columns");
            }
        }

        if (aligns.Count == 0)
        {
            throw Error("the column specification of the array has no column", At(specification.Line, specification.Column), "write \\begin{array}{cc}");
        }

        attributes.Add(("columnalign", string.Join(' ', aligns)));
        if (rules.Contains("solid"))
        {
            attributes.Add(("columnlines", string.Join(' ', rules)));
        }

        if (leftRule && pendingRule)
        {
            attributes.Add(("frame", "solid"));
        }
        else if (leftRule || pendingRule)
        {
            Unsupported("a rule at only one side of an array cannot be drawn; it is left out", location, "put a | at both ends of the column specification for a frame");
        }
    }

    /// <summary>
    ///     Adds the row lines that the <c>\hline</c> commands of a table ask for.
    /// </summary>
    /// <param name="attributes">The attributes.</param>
    /// <param name="body">The rows.</param>
    /// <param name="location">The location of the <c>\begin</c>.</param>
    private void AddRowLines(List<(string, string)> attributes, TableBody body, MathMlLocation location)
    {
        if (body.LinesBefore.Count == 0)
        {
            return;
        }

        var rowCount = body.Rows.Count;
        var between = Enumerable.Range(1, Math.Max(rowCount - 1, 0)).Select(i => body.LinesBefore.Contains(i) ? "solid" : "none").ToList();
        if (between.Contains("solid"))
        {
            attributes.Add(("rowlines", string.Join(' ', between)));
        }

        var top = body.LinesBefore.Contains(0);
        var bottom = body.LinesBefore.Contains(rowCount);
        if (top && bottom && !attributes.Contains(("frame", "solid")))
        {
            attributes.Add(("frame", "solid"));
        }
        else if (top != bottom)
        {
            Unsupported("an \\hline above the first row or below the last row alone cannot be drawn; it is left out", location, "put an \\hline above the first row and below the last row for a frame");
        }
    }
}
