using DemaConsulting.CanvasNet.MathMl.Tex;

namespace DemaConsulting.CanvasNet.MathMl;

/// <content>
///     The TeX front end of the document: TeX math text is read into the same equation tree as MathML, so every feature
///     of measuring and rendering (the display mode, strict mode, the reports, the limits, the SVG export) applies to it
///     unchanged.
/// </content>
public sealed partial class MathMlDocument
{
    /// <summary>
    ///     Parses TeX math text, the text of an equation as written between <c>$</c> signs in a TeX document, without the
    ///     delimiters.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The text is read into the same equation tree as MathML (not into MathML text), so the document is measured
    ///         and rendered, to a surface (<see cref="Render(MathMlRenderOptions?, CancellationToken)"/>) or to SVG
    ///         (<see cref="RenderSvg(MathMlRenderOptions?, CancellationToken)"/>), exactly as a MathML document. The
    ///         characters are drawn with the Noto Sans Math font. The TeX text is kept as an annotation of the document
    ///         (<c>application/x-tex</c>) and is never drawn.
    ///     </para>
    ///     <para>
    ///         <b>Supported.</b> Fractions (<c>\frac</c>, <c>\dfrac</c>, <c>\tfrac</c>, <c>\binom</c>, <c>\over</c>),
    ///         radicals (<c>\sqrt</c>, <c>\sqrt[n]</c>), scripts and primes (nested), the Greek letters, the font commands
    ///         (<c>\mathrm</c>, <c>\mathbf</c>, <c>\mathit</c>, <c>\mathsf</c>, <c>\mathtt</c>, <c>\mathcal</c>,
    ///         <c>\mathbb</c>, <c>\mathfrak</c>), text (<c>\text</c>, <c>\operatorname</c>), the named functions and the
    ///         operators with limits (<c>\sin</c>, <c>\lim</c>, <c>\max</c>, ...), the large operators (<c>\sum</c>,
    ///         <c>\prod</c>, <c>\int</c>, <c>\oint</c>, ...) with limits above and below in display style, the binary
    ///         operators, relations, arrows and set and logic symbols, the accents (<c>\hat</c>, <c>\bar</c>, <c>\vec</c>,
    ///         <c>\dot</c>, <c>\tilde</c>, <c>\overline</c>, <c>\underline</c>, <c>\overbrace</c>, <c>\underbrace</c>),
    ///         the delimiters (<c>\left</c>, <c>\right</c>, <c>\middle</c>, <c>\big</c> and its relatives), the
    ///         environments (<c>matrix</c>, <c>pmatrix</c>, <c>bmatrix</c>, <c>Bmatrix</c>, <c>vmatrix</c>,
    ///         <c>Vmatrix</c>, <c>cases</c>, <c>aligned</c>, <c>align*</c>, <c>array</c>, ...), the spaces (<c>\,</c>,
    ///         <c>\:</c>, <c>\;</c>, <c>\quad</c>, <c>\qquad</c>) and the escapes of the special characters.
    ///     </para>
    ///     <para>
    ///         <b>Errors.</b> Malformed text (an unbalanced brace, a missing argument, a <c>\left</c> without a
    ///         <c>\right</c>, a mismatched <c>\begin</c> and <c>\end</c>, a double superscript) throws a
    ///         <see cref="MathMlSyntaxException"/> with the code <see cref="MathMlDiagnosticCodes.TexSyntaxError"/> and the
    ///         line and column in the TeX text. A command or an environment that is not supported is never dropped: it is
    ///         drawn as an error marker that shows it and is reported as
    ///         <see cref="MathMlDiagnosticCodes.TexCommandUnsupported"/> when the equation is measured or rendered (an
    ///         exception in strict mode, <see cref="MathMlRenderOptions.ThrowOnUnsupportedFeature"/>). The limits of
    ///         <paramref name="options"/> bound the text, the nesting, the elements, the tables and the reports. Parsing
    ///         is deterministic and does not depend on the culture or the current directory.
    ///     </para>
    /// </remarks>
    /// <param name="tex">The TeX math text, without delimiters. Must not be null; an empty text is an empty equation.</param>
    /// <param name="display">The display mode: <see cref="MathMlDisplay.Inline"/> for an equation in a line of text (compact limits and fractions), <see cref="MathMlDisplay.Block"/> for a display equation.</param>
    /// <param name="options">Optional open options (the source name of the locations and the limits); <see langword="null"/> uses the defaults.</param>
    /// <returns>The parsed document.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="tex"/> is null.</exception>
    /// <exception cref="MathMlSyntaxException">Thrown, located, when the text is malformed or a structural limit is exceeded.</exception>
    /// <exception cref="InvalidDataException">Thrown when the text is longer than <see cref="MathMlLimits.MaxTextSize"/> allows.</exception>
    public static MathMlDocument ParseTex(string tex, MathMlDisplay display = MathMlDisplay.Inline, MathMlOpenOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(tex);
        var effective = options ?? new MathMlOpenOptions();
        var limits = effective.EffectiveLimits;
        if (tex.Length > limits.MaxTextSize)
        {
            throw new InvalidDataException(string.Create(
                System.Globalization.CultureInfo.InvariantCulture,
                $"The TeX text is longer than the limit of {limits.MaxTextSize} characters (MathMlLimits.MaxTextSize)."));
        }

        return new MathMlDocument(TexParser.Parse(tex, display, effective.SourceName, limits), effective.SourceName);
    }
}
