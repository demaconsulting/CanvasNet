namespace DemaConsulting.CanvasNet.MathMl;

/// <summary>
///     The <c>DemaConsulting.CanvasNet.MathMl</c> namespace renders equations written in MathML Core onto a CanvasNet
///     <c>Surface</c>, statically, offline and deterministically.
/// </summary>
/// <remarks>
///     <para>
///         <see cref="MathMlDocument"/> parses a text (<c>Parse</c>, <c>Open</c>), describes it without drawing it
///         (<see cref="MathMlDocument.Display"/>, <see cref="MathMlDocument.ElementCount"/>,
///         <see cref="MathMlDocument.AltText"/>, <see cref="MathMlDocument.Annotations"/>), measures it with its baseline
///         and renders it. Every element of MathML Core is drawn: the token elements, <c>mrow</c> and the grouping
///         elements, stretchy and large operators, fractions (<c>mfrac</c>), radicals (<c>msqrt</c>, <c>mroot</c>),
///         scripts (<c>msub</c>, <c>msup</c>, <c>msubsup</c>, <c>mmultiscripts</c>), under- and overscripts
///         (<c>munder</c>, <c>mover</c>, <c>munderover</c>, with accents, limits and horizontally stretched operators) and
///         tables (<c>mtable</c>, <c>mtr</c>, <c>mtd</c> with row and column spans, and the MathML 3 attributes
///         <c>columnalign</c>, <c>rowalign</c>, <c>columnspacing</c>, <c>rowspacing</c>, <c>framespacing</c>,
///         <c>columnlines</c>, <c>rowlines</c> and <c>frame</c>), with the automatic italic of a single-character
///         <c>mi</c> and every <c>mathvariant</c>; every construct that is recognized but not
///         drawn is reported with a stable <c>mathml-*</c> code and a location (<see cref="MathMlUnsupportedFeature"/>),
///         and strict mode (<see cref="MathMlRenderOptions.ThrowOnUnsupportedFeature"/>) turns the first one into an
///         exception. Untrusted text is bounded by <see cref="MathMlLimits"/>.
///     </para>
///     <para>
///         <see cref="MathMlDocument.ParseTex(string, MathMlDisplay, MathMlOpenOptions?)"/> reads an equation written in TeX
///         math (fractions, radicals, scripts, limits, delimiters, fonts, text, spaces and the matrix, cases, aligned, and
///         gathered environments) into the same tree as <c>Parse</c> reads MathML, so that it is measured and rendered
///         exactly as the equivalent MathML. A malformed text throws a located
///         <see cref="MathMlSyntaxException"/>, and an unknown command is drawn as an error marker and reported.
///         <see cref="MathMlDocument.RenderSvg(MathMlRenderOptions?, CancellationToken)"/> (and the overload that fits a
///         box) draws any equation, from MathML or TeX, as a vector <see cref="MathMlSvgPicture"/> whose text stays text, with
///         the size and baseline of <see cref="MathMlDocument.Measure(MathMlRenderOptions?, CancellationToken)"/>.
///     </para>
///     <para>
///         <see cref="MathMlImageSource"/> draws a <c>.mml</c> file that another document links to (an SVG
///         <c>image</c>, a picture of a diagram), with the fragment <c>#display=block</c> or <c>#display=inline</c>.
///     </para>
///     <para>
///         The layout follows MathML Core over the OpenType MATH table of the Noto Sans Math font of DemaConsulting.Fonts, so a rendering is
///         the same on every machine. The library never uses the network. The package is not affiliated with the W3C; its
///         tables of named character references and of the italic mappings are derived from W3C documents, and its
///         <c>mathvariant</c> tables from the Unicode Character Database (see the package's third-party notices).
///     </para>
/// </remarks>
/// <example>
///     <code>
///     using DemaConsulting.CanvasNet.Codecs;
///     using DemaConsulting.CanvasNet.MathMl;
///
///     var equation = MathMlDocument.Parse("""
///         &lt;math display="block"&gt;
///           &lt;mi&gt;E&lt;/mi&gt;&lt;mo&gt;=&lt;/mo&gt;&lt;mi&gt;m&lt;/mi&gt;&lt;mo&gt;&amp;InvisibleTimes;&lt;/mo&gt;&lt;mi&gt;c&lt;/mi&gt;
///         &lt;/math&gt;
///         """);
///     using var image = equation.Render(new MathMlRenderOptions { FontSize = 32 });
///     PngCodec.Save(image, "equation.png");
///     </code>
/// </example>
internal static class NamespaceDoc
{
}
