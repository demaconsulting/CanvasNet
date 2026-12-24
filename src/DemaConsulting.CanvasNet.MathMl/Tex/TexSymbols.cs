using System.Collections.Frozen;
using static DemaConsulting.CanvasNet.MathMl.Tex.TexSymbolData;

namespace DemaConsulting.CanvasNet.MathMl.Tex;

/// <summary>
///     The class of a symbol of TeX math, which decides the element it is drawn as and how it takes scripts.
/// </summary>
internal enum TexSymbolKind
{
    /// <summary>A letter, drawn as an <c>mi</c> in the automatic italic.</summary>
    Letter,

    /// <summary>An ordinary symbol, drawn as an upright <c>mi</c>.</summary>
    Ordinary,

    /// <summary>A binary operator, drawn as an <c>mo</c>.</summary>
    Binary,

    /// <summary>A relation (or an arrow), drawn as an <c>mo</c>.</summary>
    Relation,

    /// <summary>An opening delimiter, drawn as an <c>mo</c> that does not stretch.</summary>
    Opening,

    /// <summary>A closing delimiter, drawn as an <c>mo</c> that does not stretch.</summary>
    Closing,

    /// <summary>Any other operator (the dots), drawn as an <c>mo</c>.</summary>
    Operator,

    /// <summary>A large operator whose limits stand above and below it in display style (<c>\sum</c>).</summary>
    LargeOperator,

    /// <summary>A large operator whose limits stand beside it as scripts (<c>\int</c>).</summary>
    Integral,

    /// <summary>A named function (<c>\sin</c>): an upright name followed by the invisible function application.</summary>
    Function,

    /// <summary>A named function with limits (<c>\lim</c>): as <see cref="Function"/>, with its limits above and below in display style.</summary>
    LimitFunction,
}

/// <summary>
///     A symbol of TeX math: its class, its text and whether it is drawn upright.
/// </summary>
/// <param name="Kind">The class of the symbol.</param>
/// <param name="Text">The text the symbol is drawn as.</param>
/// <param name="Upright">Whether a letter is drawn upright (the upper-case Greek letters).</param>
internal sealed record TexSymbol(TexSymbolKind Kind, string Text, bool Upright = false);

/// <summary>
///     An accent: a mark over or under a base.
/// </summary>
/// <param name="Mark">The mark.</param>
/// <param name="Wide">Whether the mark stretches to the width of its base.</param>
/// <param name="Under">Whether the mark goes under the base.</param>
internal sealed record TexAccent(string Mark, bool Wide, bool Under);

/// <summary>
///     The shape of an environment (<c>\begin{name}</c> ... <c>\end{name}</c>).
/// </summary>
internal enum TexEnvironmentKind
{
    /// <summary>A matrix: centered columns, with optional fences.</summary>
    Matrix,

    /// <summary>A small matrix: a matrix in script style.</summary>
    SmallMatrix,

    /// <summary>Cases: left-aligned columns after a left brace.</summary>
    Cases,

    /// <summary>Aligned equations: right- and left-aligned column pairs in display style.</summary>
    Aligned,

    /// <summary>Centered lines in display style.</summary>
    Gathered,

    /// <summary>An array with its column specification.</summary>
    Array,
}

/// <summary>
///     An environment of TeX math.
/// </summary>
/// <param name="Kind">The shape of the environment.</param>
/// <param name="Open">The opening fence, or null.</param>
/// <param name="Close">The closing fence, or null.</param>
internal sealed record TexEnvironment(TexEnvironmentKind Kind, string? Open, string? Close);

/// <summary>
///     The tables of TeX math: the symbols, accents, spaces, font commands, delimiters and environments, as immutable
///     lookups.
/// </summary>
/// <remarks>
///     Everything is data plus lookup; the tables are built once, are immutable and are safe for concurrent use. The
///     parser decides what a command means; this class only says what is known.
/// </remarks>
internal static class TexSymbols
{
    /// <summary>The symbols by command name.</summary>
    private static readonly FrozenDictionary<string, TexSymbol> SymbolTable = BuildSymbols();

    /// <summary>The accents by command name.</summary>
    private static readonly FrozenDictionary<string, TexAccent> AccentTable =
        AccentData.ToFrozenDictionary(a => a.Name, a => new TexAccent(char.ConvertFromUtf32(a.CodePoint), a.Wide, a.Under), StringComparer.Ordinal);

    /// <summary>The braces by command name.</summary>
    private static readonly FrozenDictionary<string, TexAccent> BraceTable =
        BraceData.ToFrozenDictionary(b => b.Name, b => new TexAccent(char.ConvertFromUtf32(b.CodePoint), true, b.Under), StringComparer.Ordinal);

    /// <summary>The spaces by command name.</summary>
    private static readonly FrozenDictionary<string, string> SpaceTable = SpaceData.ToFrozenDictionary(s => s.Name, s => s.Width, StringComparer.Ordinal);

    /// <summary>The font commands by name.</summary>
    private static readonly FrozenDictionary<string, string> FontTable = FontData.ToFrozenDictionary(f => f.Name, f => f.Variant, StringComparer.Ordinal);

    /// <summary>The font switches by name.</summary>
    private static readonly FrozenDictionary<string, string> SwitchTable = SwitchData.ToFrozenDictionary(f => f.Name, f => f.Variant, StringComparer.Ordinal);

    /// <summary>The text commands by name.</summary>
    private static readonly FrozenDictionary<string, string> TextTable = TextData.ToFrozenDictionary(f => f.Name, f => f.Variant, StringComparer.Ordinal);

    /// <summary>The sizes by command name.</summary>
    private static readonly FrozenDictionary<string, string> SizeTable = SizeData.ToFrozenDictionary(s => s.Name, s => s.Size, StringComparer.Ordinal);

    /// <summary>The delimiters named by a command.</summary>
    private static readonly FrozenDictionary<string, string> DelimiterCommandTable =
        DelimiterData.ToFrozenDictionary(d => d.Name, d => char.ConvertFromUtf32(d.CodePoint), StringComparer.Ordinal);

    /// <summary>The delimiters written as a character.</summary>
    private static readonly FrozenDictionary<char, string> DelimiterCharacterTable =
        DelimiterCharacters.ToFrozenDictionary(d => d.Character, d => char.ConvertFromUtf32(d.CodePoint));

    /// <summary>The negations by the name of the symbol they negate.</summary>
    private static readonly FrozenDictionary<string, string> NegationTable =
        NegationData.ToFrozenDictionary(n => n.Name, n => char.ConvertFromUtf32(n.CodePoint), StringComparer.Ordinal);

    /// <summary>The environments by name.</summary>
    private static readonly FrozenDictionary<string, TexEnvironment> EnvironmentTable = new Dictionary<string, TexEnvironment>(StringComparer.Ordinal)
    {
        ["matrix"] = new(TexEnvironmentKind.Matrix, null, null),
        ["pmatrix"] = new(TexEnvironmentKind.Matrix, "(", ")"),
        ["bmatrix"] = new(TexEnvironmentKind.Matrix, "[", "]"),
        ["Bmatrix"] = new(TexEnvironmentKind.Matrix, "{", "}"),
        ["vmatrix"] = new(TexEnvironmentKind.Matrix, "|", "|"),
        ["Vmatrix"] = new(TexEnvironmentKind.Matrix, "\u2016", "\u2016"),
        ["smallmatrix"] = new(TexEnvironmentKind.SmallMatrix, null, null),
        ["cases"] = new(TexEnvironmentKind.Cases, "{", null),
        ["aligned"] = new(TexEnvironmentKind.Aligned, null, null),
        ["align"] = new(TexEnvironmentKind.Aligned, null, null),
        ["align*"] = new(TexEnvironmentKind.Aligned, null, null),
        ["split"] = new(TexEnvironmentKind.Aligned, null, null),
        ["gathered"] = new(TexEnvironmentKind.Gathered, null, null),
        ["gather"] = new(TexEnvironmentKind.Gathered, null, null),
        ["gather*"] = new(TexEnvironmentKind.Gathered, null, null),
        ["array"] = new(TexEnvironmentKind.Array, null, null),
    }.ToFrozenDictionary(StringComparer.Ordinal);
    /// <summary>
    ///     Gets the names of all symbols (the commands that stand for a character or a name).
    /// </summary>
    public static IEnumerable<string> SymbolNames => SymbolTable.Keys;

    /// <summary>
    ///     Gets the names of all accents.
    /// </summary>
    public static IEnumerable<string> AccentNames => AccentTable.Keys;

    /// <summary>
    ///     Gets the names of all environments.
    /// </summary>
    public static IEnumerable<string> EnvironmentNames => EnvironmentTable.Keys;

    /// <summary>
    ///     Gets the names of all font commands.
    /// </summary>
    public static IEnumerable<string> FontNames => FontTable.Keys;

    /// <summary>
    ///     Gets the names of all text commands.
    /// </summary>
    public static IEnumerable<string> TextNames => TextTable.Keys;

    /// <summary>
    ///     Gets the names of all functions (with and without limits).
    /// </summary>
    public static IEnumerable<string> FunctionNames => Functions.Concat(LimitFunctions.Select(f => f.Name));

    /// <summary>
    ///     Gets every code point that the tables can make an equation draw (a test checks each against the math font).
    /// </summary>
    public static IEnumerable<int> CodePoints =>
        SymbolTable.Values.SelectMany(s => s.Text.EnumerateRunes().Select(r => r.Value))
            .Concat(AccentTable.Values.Concat(BraceTable.Values).Select(a => char.ConvertToUtf32(a.Mark, 0)))
            .Concat(DelimiterCommandTable.Values.Concat(DelimiterCharacterTable.Values).Select(d => char.ConvertToUtf32(d, 0)))
            .Concat(NegationTable.Values.Select(n => char.ConvertToUtf32(n, 0)))
            .Concat(EnvironmentTable.Values.SelectMany(e => new[] { e.Open, e.Close }).Where(f => f is not null).Select(f => char.ConvertToUtf32(f!, 0)))
            .Distinct()
            .Order();

    /// <summary>
    ///     Looks up a symbol.
    /// </summary>
    /// <param name="name">The command name, without the backslash.</param>
    /// <param name="symbol">The symbol.</param>
    /// <returns>True when the name is a symbol.</returns>
    public static bool TryGetSymbol(string name, out TexSymbol symbol) => SymbolTable.TryGetValue(name, out symbol!);

    /// <summary>
    ///     Looks up an accent.
    /// </summary>
    /// <param name="name">The command name.</param>
    /// <param name="accent">The accent.</param>
    /// <returns>True when the name is an accent.</returns>
    public static bool TryGetAccent(string name, out TexAccent accent) => AccentTable.TryGetValue(name, out accent!);

    /// <summary>
    ///     Looks up a brace (<c>\overbrace</c> and its relatives).
    /// </summary>
    /// <param name="name">The command name.</param>
    /// <param name="brace">The brace.</param>
    /// <returns>True when the name is a brace.</returns>
    public static bool TryGetBrace(string name, out TexAccent brace) => BraceTable.TryGetValue(name, out brace!);

    /// <summary>
    ///     Looks up a space.
    /// </summary>
    /// <param name="name">The command name.</param>
    /// <param name="width">The width as a MathML length in em.</param>
    /// <returns>True when the name is a space.</returns>
    public static bool TryGetSpace(string name, out string width) => SpaceTable.TryGetValue(name, out width!);

    /// <summary>
    ///     Looks up a font command (<c>\mathbf</c>).
    /// </summary>
    /// <param name="name">The command name.</param>
    /// <param name="variant">The <c>mathvariant</c>.</param>
    /// <returns>True when the name is a font command.</returns>
    public static bool TryGetFont(string name, out string variant) => FontTable.TryGetValue(name, out variant!);

    /// <summary>
    ///     Looks up a font switch (<c>\bf</c>).
    /// </summary>
    /// <param name="name">The command name.</param>
    /// <param name="variant">The <c>mathvariant</c>.</param>
    /// <returns>True when the name is a font switch.</returns>
    public static bool TryGetSwitch(string name, out string variant) => SwitchTable.TryGetValue(name, out variant!);

    /// <summary>
    ///     Looks up a text command (<c>\text</c>).
    /// </summary>
    /// <param name="name">The command name.</param>
    /// <param name="variant">The <c>mathvariant</c> of the text, empty for none.</param>
    /// <returns>True when the name is a text command.</returns>
    public static bool TryGetText(string name, out string variant) => TextTable.TryGetValue(name, out variant!);

    /// <summary>
    ///     Looks up a delimiter size (<c>\big</c>, with an optional <c>l</c>, <c>r</c> or <c>m</c> suffix).
    /// </summary>
    /// <param name="name">The command name.</param>
    /// <param name="size">The size as a MathML length in em.</param>
    /// <param name="side">The side: <c>l</c>, <c>r</c>, <c>m</c> or empty.</param>
    /// <returns>True when the name is a size command.</returns>
    public static bool TryGetSize(string name, out string size, out string side)
    {
        if (SizeTable.TryGetValue(name, out size!))
        {
            side = string.Empty;
            return true;
        }

        if (name.Length > 1 && name[^1] is 'l' or 'r' or 'm' && SizeTable.TryGetValue(name[..^1], out size!))
        {
            side = name[^1..];
            return true;
        }

        side = string.Empty;
        return false;
    }

    /// <summary>
    ///     Looks up a delimiter (the character that follows <c>\left</c>, <c>\right</c> or <c>\big</c>).
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="delimiter">The delimiter, or empty for the null delimiter <c>.</c>.</param>
    /// <returns>True when the token is a delimiter (or the null delimiter).</returns>
    public static bool TryGetDelimiter(TexToken token, out string delimiter)
    {
        delimiter = string.Empty;
        switch (token.Kind)
        {
            case TexTokenKind.Command:
                return DelimiterCommandTable.TryGetValue(token.Text, out delimiter!);
            case TexTokenKind.Character when token.Text == ".":
                return true;
            case TexTokenKind.Character when token.Text.Length == 1:
                return DelimiterCharacterTable.TryGetValue(token.Text[0], out delimiter!);
            default:
                return false;
        }
    }

    /// <summary>
    ///     Looks up the negation of a symbol (<c>\not</c> followed by it).
    /// </summary>
    /// <param name="name">The command name or the character.</param>
    /// <param name="negated">The negated symbol.</param>
    /// <returns>True when the symbol has a negation.</returns>
    public static bool TryGetNegation(string name, out string negated) => NegationTable.TryGetValue(name, out negated!);

    /// <summary>
    ///     Looks up an environment.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="environment">The environment.</param>
    /// <returns>True when the name is an environment.</returns>
    public static bool TryGetEnvironment(string name, out TexEnvironment environment) => EnvironmentTable.TryGetValue(name, out environment!);

    /// <summary>
    ///     Decides whether an ASCII character is one that TeX sets without space and does not stretch.
    /// </summary>
    /// <param name="c">The character.</param>
    /// <returns>True for a tight character such as the period or the slash.</returns>
    public static bool IsTightCharacter(char c) => Array.IndexOf(TightCharacters, c) >= 0;

    /// <summary>
    ///     Builds the symbol table.
    /// </summary>
    /// <returns>The table.</returns>
    private static FrozenDictionary<string, TexSymbol> BuildSymbols()
    {
        var table = new Dictionary<string, TexSymbol>(StringComparer.Ordinal);
        void Add(IEnumerable<(string Name, int CodePoint)> entries, TexSymbolKind kind, bool upright = false)
        {
            foreach (var (name, codePoint) in entries)
            {
                table[name] = new TexSymbol(kind, char.ConvertFromUtf32(codePoint), upright);
            }
        }

        Add(GreekLower, TexSymbolKind.Letter);
        Add(GreekUpper, TexSymbolKind.Letter, upright: true);
        Add(Ordinary, TexSymbolKind.Ordinary);
        Add(Binary, TexSymbolKind.Binary);
        Add(Relations, TexSymbolKind.Relation);
        Add(Arrows, TexSymbolKind.Relation);
        Add(Operators, TexSymbolKind.Operator);
        Add(Opening, TexSymbolKind.Opening);
        Add(Closing, TexSymbolKind.Closing);
        Add(LargeOperators, TexSymbolKind.LargeOperator);
        Add(Integrals, TexSymbolKind.Integral);
        foreach (var name in Functions)
        {
            table[name] = new TexSymbol(TexSymbolKind.Function, name);
        }

        foreach (var (name, text) in LimitFunctions)
        {
            table[name] = new TexSymbol(TexSymbolKind.LimitFunction, text);
        }

        return table.ToFrozenDictionary(StringComparer.Ordinal);
    }
}
