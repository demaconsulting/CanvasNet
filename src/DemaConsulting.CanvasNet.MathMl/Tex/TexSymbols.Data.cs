namespace DemaConsulting.CanvasNet.MathMl.Tex;

/// <content>
///     The data of the tables of <see cref="TexSymbols"/> (a class of its own, so that its arrays exist whenever a table is built): the commands of TeX math with the code points they stand for.
///     Every code point is one that the Noto Sans Math font of the package draws (a test of the package proves it), so an
///     equation never shows a missing-glyph box.
/// </content>
internal static class TexSymbolData
{
    /// <summary>The lower-case Greek letters (drawn in the automatic italic).</summary>
    internal static readonly (string Name, int CodePoint)[] GreekLower =
    [
        ("alpha", 0x03B1), ("beta", 0x03B2), ("gamma", 0x03B3), ("delta", 0x03B4), ("epsilon", 0x03F5), ("varepsilon", 0x03B5),
        ("zeta", 0x03B6), ("eta", 0x03B7), ("theta", 0x03B8), ("vartheta", 0x03D1), ("iota", 0x03B9), ("kappa", 0x03BA),
        ("varkappa", 0x03F0), ("lambda", 0x03BB), ("mu", 0x03BC), ("nu", 0x03BD), ("xi", 0x03BE), ("omicron", 0x03BF),
        ("pi", 0x03C0), ("varpi", 0x03D6), ("rho", 0x03C1), ("varrho", 0x03F1), ("sigma", 0x03C3), ("varsigma", 0x03C2),
        ("tau", 0x03C4), ("upsilon", 0x03C5), ("phi", 0x03D5), ("varphi", 0x03C6), ("chi", 0x03C7), ("psi", 0x03C8),
        ("omega", 0x03C9),
    ];

    /// <summary>The upper-case Greek letters (upright, as TeX sets them).</summary>
    internal static readonly (string Name, int CodePoint)[] GreekUpper =
    [
        ("Gamma", 0x0393), ("Delta", 0x0394), ("Theta", 0x0398), ("Lambda", 0x039B), ("Xi", 0x039E), ("Pi", 0x03A0),
        ("Sigma", 0x03A3), ("Upsilon", 0x03A5), ("Phi", 0x03A6), ("Psi", 0x03A8), ("Omega", 0x03A9),
    ];

    /// <summary>The ordinary symbols (upright, drawn as an identifier).</summary>
    internal static readonly (string Name, int CodePoint)[] Ordinary =
    [
        ("hbar", 0x210F), ("ell", 0x2113), ("partial", 0x2202), ("nabla", 0x2207), ("infty", 0x221E), ("emptyset", 0x2205),
        ("varnothing", 0x2205), ("forall", 0x2200), ("exists", 0x2203), ("nexists", 0x2204), ("neg", 0x00AC), ("lnot", 0x00AC),
        ("aleph", 0x2135), ("beth", 0x2136), ("gimel", 0x2137), ("daleth", 0x2138), ("imath", 0x0131), ("jmath", 0x0237),
        ("Re", 0x211C), ("Im", 0x2111), ("wp", 0x2118), ("angle", 0x2220), ("measuredangle", 0x2221), ("sphericalangle", 0x2222),
        ("triangle", 0x25B3), ("top", 0x22A4), ("bot", 0x22A5), ("Box", 0x25A1), ("square", 0x25A1), ("blacksquare", 0x25A0),
        ("flat", 0x266D), ("natural", 0x266E), ("sharp", 0x266F), ("clubsuit", 0x2663), ("diamondsuit", 0x2662),
        ("heartsuit", 0x2661), ("spadesuit", 0x2660), ("dag", 0x2020), ("ddag", 0x2021), ("S", 0x00A7), ("P", 0x00B6),
        ("copyright", 0x00A9), ("pounds", 0x00A3), ("checkmark", 0x2713), ("complement", 0x2201), ("mho", 0x2127),
        ("eth", 0x00F0), ("Bbbk", 0x1D55C), ("degree", 0x00B0), ("lozenge", 0x25CA), ("blacklozenge", 0x29EB),
        ("bigstar", 0x2605), ("backprime", 0x2035), ("prime", 0x2032), ("infin", 0x221E),
    ];

    /// <summary>The binary operators.</summary>
    internal static readonly (string Name, int CodePoint)[] Binary =
    [
        ("pm", 0x00B1), ("mp", 0x2213), ("times", 0x00D7), ("div", 0x00F7), ("cdot", 0x22C5), ("ast", 0x2217), ("star", 0x22C6),
        ("circ", 0x2218), ("bullet", 0x2219), ("cap", 0x2229), ("cup", 0x222A), ("uplus", 0x228E), ("sqcap", 0x2293),
        ("sqcup", 0x2294), ("vee", 0x2228), ("lor", 0x2228), ("wedge", 0x2227), ("land", 0x2227), ("setminus", 0x2216),
        ("smallsetminus", 0x2216), ("wr", 0x2240), ("diamond", 0x22C4), ("bigtriangleup", 0x25B3), ("bigtriangledown", 0x25BD),
        ("triangleleft", 0x25C1), ("triangleright", 0x25B7), ("oplus", 0x2295), ("ominus", 0x2296), ("otimes", 0x2297),
        ("oslash", 0x2298), ("odot", 0x2299), ("bigcirc", 0x25EF), ("dagger", 0x2020), ("ddagger", 0x2021), ("amalg", 0x2A3F),
        ("boxplus", 0x229E), ("boxminus", 0x229F), ("boxtimes", 0x22A0), ("boxdot", 0x22A1), ("circledast", 0x229B),
        ("circledcirc", 0x229A), ("circleddash", 0x229D), ("dotplus", 0x2214), ("ltimes", 0x22C9), ("rtimes", 0x22CA),
        ("intercal", 0x22BA), ("veebar", 0x22BB), ("barwedge", 0x22BC), ("curlyvee", 0x22CE), ("curlywedge", 0x22CF),
        ("Cap", 0x22D2), ("Cup", 0x22D3), ("centerdot", 0x22C5), ("divideontimes", 0x22C7), ("leftthreetimes", 0x22CB),
        ("rightthreetimes", 0x22CC),
    ];

    /// <summary>The relations.</summary>
    internal static readonly (string Name, int CodePoint)[] Relations =
    [
        ("leq", 0x2264), ("le", 0x2264), ("geq", 0x2265), ("ge", 0x2265), ("neq", 0x2260), ("ne", 0x2260), ("ll", 0x226A),
        ("gg", 0x226B), ("approx", 0x2248), ("sim", 0x223C), ("simeq", 0x2243), ("cong", 0x2245), ("equiv", 0x2261),
        ("propto", 0x221D), ("varpropto", 0x221D), ("in", 0x2208), ("notin", 0x2209), ("ni", 0x220B), ("owns", 0x220B),
        ("subset", 0x2282), ("supset", 0x2283), ("subseteq", 0x2286), ("supseteq", 0x2287), ("nsubseteq", 0x2288),
        ("nsupseteq", 0x2289), ("subsetneq", 0x228A), ("supsetneq", 0x228B), ("sqsubset", 0x228F), ("sqsupset", 0x2290),
        ("sqsubseteq", 0x2291), ("sqsupseteq", 0x2292), ("perp", 0x22A5), ("parallel", 0x2225), ("nparallel", 0x2226),
        ("mid", 0x2223), ("nmid", 0x2224), ("vdash", 0x22A2), ("dashv", 0x22A3), ("models", 0x22A8), ("vDash", 0x22A8),
        ("Vdash", 0x22A9), ("asymp", 0x224D), ("doteq", 0x2250), ("prec", 0x227A), ("succ", 0x227B), ("preceq", 0x227C),
        ("succeq", 0x227D), ("bowtie", 0x22C8), ("Join", 0x22C8), ("smile", 0x2323), ("frown", 0x2322), ("nleq", 0x2270),
        ("ngeq", 0x2271), ("nless", 0x226E), ("ngtr", 0x226F), ("lesssim", 0x2272), ("gtrsim", 0x2273), ("lessgtr", 0x2276),
        ("gtrless", 0x2277), ("ncong", 0x2247), ("nsim", 0x2241), ("napprox", 0x2249), ("nequiv", 0x2262),
        ("approxeq", 0x224A), ("backsim", 0x223D), ("thickapprox", 0x2248), ("thicksim", 0x223C), ("leqslant", 0x2A7D),
        ("geqslant", 0x2A7E), ("triangleq", 0x225C), ("therefore", 0x2234), ("because", 0x2235), ("lt", 0x003C),
        ("gt", 0x003E), ("trianglelefteq", 0x22B4), ("trianglerighteq", 0x22B5), ("vartriangleleft", 0x22B2),
        ("vartriangleright", 0x22B3), ("between", 0x226C), ("pitchfork", 0x22D4), ("Subset", 0x22D0), ("Supset", 0x22D1),
        ("subseteqq", 0x2AC5), ("supseteqq", 0x2AC6), ("lll", 0x22D8), ("ggg", 0x22D9), ("lneq", 0x2A87), ("gneq", 0x2A88),
        ("lneqq", 0x2268), ("gneqq", 0x2269), ("bumpeq", 0x224F), ("Bumpeq", 0x224E), ("doteqdot", 0x2251),
        ("fallingdotseq", 0x2252), ("risingdotseq", 0x2253), ("eqcirc", 0x2256), ("circeq", 0x2257), ("coloneq", 0x2254),
    ];

    /// <summary>The arrows (relations).</summary>
    internal static readonly (string Name, int CodePoint)[] Arrows =
    [
        ("leftarrow", 0x2190), ("gets", 0x2190), ("rightarrow", 0x2192), ("to", 0x2192), ("uparrow", 0x2191),
        ("downarrow", 0x2193), ("leftrightarrow", 0x2194), ("updownarrow", 0x2195), ("nearrow", 0x2197), ("searrow", 0x2198),
        ("swarrow", 0x2199), ("nwarrow", 0x2196), ("Leftarrow", 0x21D0), ("Rightarrow", 0x21D2), ("Uparrow", 0x21D1),
        ("Downarrow", 0x21D3), ("Leftrightarrow", 0x21D4), ("Updownarrow", 0x21D5), ("mapsto", 0x21A6),
        ("longmapsto", 0x27FC), ("longrightarrow", 0x27F6), ("longleftarrow", 0x27F5), ("longleftrightarrow", 0x27F7),
        ("Longrightarrow", 0x27F9), ("Longleftarrow", 0x27F8), ("Longleftrightarrow", 0x27FA), ("implies", 0x27F9),
        ("iff", 0x27FA), ("impliedby", 0x27F8), ("hookrightarrow", 0x21AA), ("hookleftarrow", 0x21A9),
        ("rightharpoonup", 0x21C0), ("rightharpoondown", 0x21C1), ("leftharpoonup", 0x21BC), ("leftharpoondown", 0x21BD),
        ("rightleftharpoons", 0x21CC), ("leadsto", 0x21DD), ("twoheadrightarrow", 0x21A0), ("twoheadleftarrow", 0x219E),
        ("rightsquigarrow", 0x21DD), ("leftrightsquigarrow", 0x21AD), ("nrightarrow", 0x219B), ("nleftarrow", 0x219A),
        ("nRightarrow", 0x21CF), ("nLeftarrow", 0x21CD), ("nleftrightarrow", 0x21AE), ("nLeftrightarrow", 0x21CE),
        ("curvearrowright", 0x21B7), ("curvearrowleft", 0x21B6), ("circlearrowleft", 0x21BA), ("circlearrowright", 0x21BB),
        ("Rrightarrow", 0x21DB), ("Lleftarrow", 0x21DA), ("rightrightarrows", 0x21C9), ("leftleftarrows", 0x21C7),
        ("rightleftarrows", 0x21C4), ("leftrightarrows", 0x21C6), ("upuparrows", 0x21C8), ("downdownarrows", 0x21CA),
        ("rightarrowtail", 0x21A3), ("leftarrowtail", 0x21A2), ("Lsh", 0x21B0), ("Rsh", 0x21B1),
    ];

    /// <summary>The other operators and dots (a plain operator, drawn with the spacing of the operator dictionary).</summary>
    internal static readonly (string Name, int CodePoint)[] Operators =
    [
        ("ldots", 0x2026), ("dots", 0x2026), ("dotsc", 0x2026), ("dotsb", 0x22EF), ("dotsm", 0x22EF), ("dotsi", 0x22EF),
        ("cdots", 0x22EF), ("vdots", 0x22EE), ("ddots", 0x22F1), ("surd", 0x221A), ("colon", 0x003A),
        ("mathellipsis", 0x2026),
    ];

    /// <summary>The opening delimiters (not stretched unless <c>\left</c> asks for it).</summary>
    internal static readonly (string Name, int CodePoint)[] Opening =
    [
        ("langle", 0x27E8), ("lfloor", 0x230A), ("lceil", 0x2308), ("lbrace", 0x007B), ("lbrack", 0x005B),
        ("lvert", 0x007C), ("lVert", 0x2016), ("ulcorner", 0x231C), ("llcorner", 0x231E),
    ];

    /// <summary>The closing delimiters.</summary>
    internal static readonly (string Name, int CodePoint)[] Closing =
    [
        ("rangle", 0x27E9), ("rfloor", 0x230B), ("rceil", 0x2309), ("rbrace", 0x007D), ("rbrack", 0x005D),
        ("rvert", 0x007C), ("rVert", 0x2016), ("urcorner", 0x231D), ("lrcorner", 0x231F),
    ];

    /// <summary>The large operators that take their limits above and below in display style.</summary>
    internal static readonly (string Name, int CodePoint)[] LargeOperators =
    [
        ("sum", 0x2211), ("prod", 0x220F), ("coprod", 0x2210), ("bigcup", 0x22C3), ("bigcap", 0x22C2), ("bigvee", 0x22C1),
        ("bigwedge", 0x22C0), ("bigoplus", 0x2A01), ("bigotimes", 0x2A02), ("bigodot", 0x2A00), ("biguplus", 0x2A04),
        ("bigsqcup", 0x2A06),
    ];

    /// <summary>The integrals, whose limits stand beside them as scripts.</summary>
    internal static readonly (string Name, int CodePoint)[] Integrals =
    [
        ("int", 0x222B), ("iint", 0x222C), ("iiint", 0x222D), ("iiiint", 0x2A0C), ("oint", 0x222E), ("oiint", 0x222F),
        ("oiiint", 0x2230), ("smallint", 0x222B), ("intop", 0x222B),
    ];

    /// <summary>The named functions: upright names with no limits.</summary>
    internal static readonly string[] Functions =
    [
        "arccos", "arcsin", "arctan", "arg", "cos", "cosh", "cot", "coth", "csc", "deg", "dim", "exp", "hom", "ker", "lg",
        "ln", "log", "sec", "sin", "sinh", "tan", "tanh",
    ];

    /// <summary>The named functions with limits (above and below in display style).</summary>
    internal static readonly (string Name, string Text)[] LimitFunctions =
    [
        ("det", "det"), ("gcd", "gcd"), ("inf", "inf"), ("lim", "lim"), ("liminf", "lim inf"), ("limsup", "lim sup"),
        ("max", "max"), ("min", "min"), ("Pr", "Pr"), ("sup", "sup"), ("injlim", "inj lim"), ("projlim", "proj lim"),
    ];

    /// <summary>The accents: the command, the mark (a combining mark of the math font, which the layout centers over the base), whether it stretches over a wide base, and whether it goes under.</summary>
    internal static readonly (string Name, int CodePoint, bool Wide, bool Under)[] AccentData =
    [
        ("hat", 0x0302, false, false), ("check", 0x030C, false, false), ("tilde", 0x0303, false, false),
        ("acute", 0x0301, false, false), ("grave", 0x0300, false, false), ("dot", 0x0307, false, false),
        ("ddot", 0x0308, false, false), ("breve", 0x0306, false, false), ("bar", 0x0304, false, false),
        ("vec", 0x20D7, false, false), ("mathring", 0x030A, false, false), ("widehat", 0x0302, true, false),
        ("widetilde", 0x0303, true, false), ("overline", 0x0305, true, false), ("underline", 0x0332, true, true),
        ("overrightarrow", 0x2192, true, false), ("overleftarrow", 0x2190, true, false),
        ("overleftrightarrow", 0x2194, true, false), ("underrightarrow", 0x2192, true, true),
        ("underleftarrow", 0x2190, true, true), ("underleftrightarrow", 0x2194, true, true),
    ];
    /// <summary>The braces over and under a base: the command, the mark and whether it goes under.</summary>
    internal static readonly (string Name, int CodePoint, bool Under)[] BraceData =
    [
        ("overbrace", 0x23DE, false), ("underbrace", 0x23DF, true), ("overparen", 0x23DC, false), ("underparen", 0x23DD, true),
    ];

    /// <summary>The spaces: the command and the width in em, as written in the <c>width</c> attribute of an <c>mspace</c>.</summary>
    internal static readonly (string Name, string Width)[] SpaceData =
    [
        (",", "0.1667em"), ("thinspace", "0.1667em"), (":", "0.2222em"), (">", "0.2222em"), ("medspace", "0.2222em"),
        (";", "0.2778em"), ("thickspace", "0.2778em"), ("quad", "1em"), ("qquad", "2em"), (" ", "0.3333em"),
        ("enspace", "0.5em"),
    ];

    /// <summary>The font commands: the command and the <c>mathvariant</c> it selects.</summary>
    internal static readonly (string Name, string Variant)[] FontData =
    [
        ("mathrm", "normal"), ("mathbf", "bold"), ("mathit", "italic"), ("mathsf", "sans-serif"), ("mathtt", "monospace"),
        ("mathcal", "script"), ("mathscr", "script"), ("mathbb", "double-struck"), ("mathfrak", "fraktur"),
        ("boldsymbol", "bold-italic"), ("bm", "bold-italic"), ("mathnormal", "italic"), ("mathbfit", "bold-italic"),
    ];

    /// <summary>The font switches (<c>\bf x</c>): the command and the <c>mathvariant</c>, applying to the rest of the group.</summary>
    internal static readonly (string Name, string Variant)[] SwitchData =
    [
        ("rm", "normal"), ("bf", "bold"), ("it", "italic"), ("sf", "sans-serif"), ("tt", "monospace"), ("cal", "script"),
    ];

    /// <summary>The text commands: the command and the <c>mathvariant</c> of the text.</summary>
    internal static readonly (string Name, string Variant)[] TextData =
    [
        ("text", string.Empty), ("textrm", "normal"), ("mbox", string.Empty), ("hbox", string.Empty), ("textnormal", "normal"),
        ("textbf", "bold"), ("textit", "italic"), ("textsf", "sans-serif"), ("texttt", "monospace"),
    ];

    /// <summary>The sizes of <c>\big</c> and its relatives, in em.</summary>
    internal static readonly (string Name, string Size)[] SizeData =
    [
        ("big", "1.2em"), ("Big", "1.8em"), ("bigg", "2.4em"), ("Bigg", "3em"),
    ];

    /// <summary>The delimiters that follow <c>\left</c>, <c>\right</c> or <c>\big</c>: the command, or the character, and the delimiter.</summary>
    internal static readonly (string Name, int CodePoint)[] DelimiterData =
    [
        ("{", 0x007B), ("}", 0x007D), ("|", 0x2016), ("langle", 0x27E8), ("rangle", 0x27E9), ("lfloor", 0x230A),
        ("rfloor", 0x230B), ("lceil", 0x2308), ("rceil", 0x2309), ("lbrace", 0x007B), ("rbrace", 0x007D),
        ("lbrack", 0x005B), ("rbrack", 0x005D), ("vert", 0x007C), ("Vert", 0x2016), ("lvert", 0x007C), ("rvert", 0x007C),
        ("lVert", 0x2016), ("rVert", 0x2016), ("backslash", 0x005C), ("uparrow", 0x2191), ("downarrow", 0x2193),
        ("Uparrow", 0x21D1), ("Downarrow", 0x21D3), ("updownarrow", 0x2195), ("Updownarrow", 0x21D5),
        ("ulcorner", 0x231C), ("urcorner", 0x231D), ("llcorner", 0x231E), ("lrcorner", 0x231F),
    ];

    /// <summary>The characters that are delimiters after <c>\left</c>, <c>\right</c> or <c>\big</c>.</summary>
    internal static readonly (char Character, int CodePoint)[] DelimiterCharacters =
    [
        ('(', 0x0028), (')', 0x0029), ('[', 0x005B), (']', 0x005D), ('<', 0x27E8), ('>', 0x27E9), ('|', 0x007C), ('/', 0x002F),
    ];

    /// <summary>The negations of <c>\not</c>: the symbol that follows (a command name or a character) and the negated code point.</summary>
    internal static readonly (string Name, int CodePoint)[] NegationData =
    [
        ("=", 0x2260), ("in", 0x2209), ("ni", 0x220C), ("subset", 0x2284), ("supset", 0x2285), ("subseteq", 0x2288),
        ("supseteq", 0x2289), ("equiv", 0x2262), ("sim", 0x2241), ("simeq", 0x2244), ("cong", 0x2247), ("approx", 0x2249),
        ("leq", 0x2270), ("geq", 0x2271), ("<", 0x226E), (">", 0x226F), ("exists", 0x2204), ("mid", 0x2224),
        ("parallel", 0x2226), ("prec", 0x2280), ("succ", 0x2281), ("vdash", 0x22AC), ("rightarrow", 0x219B),
        ("leftarrow", 0x219A), ("Rightarrow", 0x21CF), ("Leftarrow", 0x21CD), ("leftrightarrow", 0x21AE),
        ("Leftrightarrow", 0x21CE),
    ];

    /// <summary>The ordinary ASCII characters that TeX sets without space around them and without stretching.</summary>
    internal static readonly char[] TightCharacters = ['.', '/', '?', '@', '"', '`', '|'];
}
