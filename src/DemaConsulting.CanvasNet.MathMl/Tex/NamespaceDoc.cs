namespace DemaConsulting.CanvasNet.MathMl.Tex;

/// <summary>
///     The <c>DemaConsulting.CanvasNet.MathMl.Tex</c> namespace turns TeX math text into the equation tree, with the
///     location of every element in the TeX text.
/// </summary>
/// <remarks>
///     <para>
///         <see cref="TexLexer"/> splits the text into tokens with their line and column; <see cref="TexSymbols"/> holds
///         the tables of the commands and the characters of the Noto Sans Math font they stand for; <see cref="TexParser"/>
///         reads the tokens into the same immutable tree that the MathML reader builds, so that every feature of measuring
///         and rendering applies to TeX unchanged. The public entry point is
///         <see cref="MathMlDocument.ParseTex(string, MathMlDisplay, MathMlOpenOptions?)"/>.
///     </para>
///     <para>
///         Everything here is internal. Malformed text throws a located <see cref="MathMlSyntaxException"/>; an unknown
///         command is drawn as an error marker and reported, never dropped; the limits bound the work.
///     </para>
/// </remarks>
internal static class NamespaceDoc
{
}
