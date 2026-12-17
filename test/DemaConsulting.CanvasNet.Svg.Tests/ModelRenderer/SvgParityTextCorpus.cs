namespace DemaConsulting.CanvasNet.Svg.Tests.ModelRenderer;

/// <summary>
///     The focused documents of the parity corpus for text: positioning, anchors, spans, fonts, spacing, white space,
///     decoration and the reports of what is not drawn, text in effects, and the lengths that depend on the font. Each
///     document exercises one rule of the element renderer and is compared pixel for pixel (UseSystemFonts is off, so the
///     bundled fonts make the result the same on every machine), with the unsupported-feature reports.
/// </summary>
internal static class SvgParityTextCorpus
{
    /// <summary>The SVG namespace declaration every inline document carries.</summary>
    private const string Ns = "xmlns='http://www.w3.org/2000/svg'";

    /// <summary>Wraps a body in the standard 100 by 100 root.</summary>
    /// <param name="body">The markup inside the root.</param>
    /// <param name="attributes">More attributes of the root.</param>
    /// <returns>The document text.</returns>
    private static string Std(string body, string attributes = "") =>
        $"<svg {Ns} viewBox='0 0 100 100' width='100' height='100' {attributes}>{body}</svg>";

    /// <summary>Creates a document of the text family.</summary>
    /// <param name="prefix">The family prefix.</param>
    /// <param name="name">The name.</param>
    /// <param name="svg">The text.</param>
    /// <returns>The document.</returns>
    private static ParityDocument Doc(string prefix, string name, string svg) => new(prefix + name, svg, 200, 200);

    /// <summary>Gets every document of this corpus.</summary>
    /// <returns>The documents in a stable order.</returns>
    public static IEnumerable<ParityDocument> Documents() => Text().Concat(Fonts()).Concat(Reports()).Concat(InEffects());

    /// <summary>Gets the documents of text layout.</summary>
    /// <returns>The documents.</returns>
    private static IEnumerable<ParityDocument> Text()
    {
        const string P = "text:";
        yield return Doc(P, "plain", Std("<text x='10' y='50' font-size='20'>Hello</text>"));
        yield return Doc(P, "default-font-size", Std("<text x='5' y='40'>Default size</text>"));
        yield return Doc(P, "anchor-middle", Std("<text x='50' y='30' font-size='14' text-anchor='middle'>Centered</text><line x1='50' y1='0' x2='50' y2='100' stroke='red'/>"));
        yield return Doc(P, "anchor-end", Std("<text x='90' y='30' font-size='14' text-anchor='end'>Right</text>"));
        yield return Doc(P, "anchor-inherited-and-reset", Std("<g text-anchor='middle'><text x='50' y='20' font-size='12'>A mid</text><text x='50' y='50' font-size='12' text-anchor='start'>B start</text></g>"));
        yield return Doc(P, "anchor-inherit-keyword-is-ignored", Std("<g text-anchor='end'><text x='90' y='20' font-size='12' text-anchor='inherit'>x</text></g>"));
        yield return Doc(P, "position-lists", Std("<text x='10 25 40 55' y='30 40 50 60' font-size='16'>ABCD</text>"));
        yield return Doc(P, "dx-dy-lists", Std("<text x='10' y='40' dx='0 5 10' dy='0 -5 5' font-size='16'>ABCDEF</text>"));
        yield return Doc(P, "units-in-lists", Std("<text x='1em 3em' y='4em' dx='2mm' font-size='10'>ABC</text>"));
        yield return Doc(P, "percent-positions", Std("<text x='10%' y='50%' font-size='12'>Half</text>"));
        yield return Doc(P, "tspan-fill", Std("<text x='5' y='40' font-size='16'>One <tspan fill='red'>two</tspan> <tspan fill='blue' font-weight='bold'>three</tspan></text>"));
        yield return Doc(P, "tspan-positioned", Std("<text x='5' y='20' font-size='14'>Line<tspan x='5' dy='20'>Second</tspan><tspan x='5' dy='20'>Third</tspan></text>"));
        yield return Doc(P, "tspan-nested", Std("<text x='5' y='40' font-size='14'>a<tspan fill='green'>b<tspan fill='red' font-size='24'>c</tspan>d</tspan>e</text>"));
        yield return Doc(P, "anchor-link-inside-text", Std("<text x='5' y='40' font-size='16'>go <a href='#x' fill='blue'>there</a> now</text>"));
        yield return Doc(P, "whitespace-collapse", Std("<text x='5' y='30' font-size='14'>  many   spaces\n  and\tnewlines  </text>"));
        yield return Doc(P, "whitespace-preserve", Std("<text x='5' y='30' font-size='14' xml:space='preserve'>  kept   spaces  </text>"));
        yield return Doc(P, "whitespace-preserve-inherited", Std("<g xml:space='preserve'><text x='5' y='30' font-size='14'>a   b</text></g>"));
        yield return Doc(P, "whitespace-default-on-span", Std("<text x='5' y='30' font-size='14' xml:space='preserve'>a   b<tspan xml:space='default'>  c   d  </tspan>e   f</text>"));
        yield return Doc(P, "baseline-shift", Std("<text x='5' y='50' font-size='16'>x<tspan baseline-shift='super' font-size='10'>2</tspan> y<tspan baseline-shift='sub' font-size='10'>i</tspan> z<tspan baseline-shift='5'>up</tspan><tspan baseline-shift='-30%'>down</tspan></text>"));
        yield return Doc(P, "baseline-shift-nested-accumulates", Std("<text x='5' y='60' font-size='16'><tspan baseline-shift='4'>a<tspan baseline-shift='4'>b</tspan></tspan></text>"));
        yield return Doc(P, "baseline-shift-keywords-ignored", Std("<text x='5' y='40' font-size='16' baseline-shift='baseline'>a<tspan baseline-shift='inherit'>b</tspan></text>"));
        yield return Doc(P, "letter-spacing", Std("<text x='5' y='30' font-size='14' letter-spacing='3'>Spaced</text><text x='5' y='60' font-size='14' letter-spacing='-1'>Tight</text>"));
        yield return Doc(P, "word-spacing", Std("<text x='5' y='30' font-size='14' word-spacing='10'>a b c d</text>"));
        yield return Doc(P, "spacing-percent-and-em", Std("<text x='5' y='30' font-size='10' letter-spacing='50%'>ab</text><text x='5' y='60' font-size='10' letter-spacing='0.3em' word-spacing='1em'>a b</text>"));
        yield return Doc(P, "spacing-anchored", Std("<text x='50' y='40' font-size='14' letter-spacing='4' text-anchor='middle'>Centered</text>"));
        yield return Doc(P, "spacing-inherit-initial-normal", Std("<g letter-spacing='5'><text x='5' y='20' font-size='12'>a</text><text x='5' y='40' font-size='12' letter-spacing='normal'>ab</text><text x='5' y='60' font-size='12' letter-spacing='initial'>ab</text><text x='5' y='80' font-size='12' letter-spacing='inherit'>ab</text></g>"));
        yield return Doc(P, "stroke-and-fill", Std("<text x='5' y='50' font-size='30' fill='yellow' stroke='black' stroke-width='1.5'>Out</text>"));
        yield return Doc(P, "gradient-fill-spans-whole-text", Std("<defs><linearGradient id='g'><stop offset='0' stop-color='red'/><stop offset='1' stop-color='blue'/></linearGradient></defs><text x='5' y='50' font-size='24' fill='url(#g)'>Grad<tspan fill='url(#g)'>ient</tspan></text>"));
        yield return Doc(P, "transform-and-opacity", Std("<text transform='rotate(-20 50 50) scale(1.2)' x='10' y='60' font-size='20' opacity='0.5'>Tilt</text>"));
        yield return Doc(P, "opacity-of-several-runs-is-one-layer", Std("<text x='5' y='40' font-size='30' opacity='0.5' fill='red'>ab<tspan fill='blue' dx='-12'>cd</tspan></text>"));
        yield return Doc(P, "tspan-opacity", Std("<text x='5' y='40' font-size='30' fill='red'>ab<tspan opacity='0.3'>cd</tspan></text>"));
        yield return Doc(P, "empty-and-blank", Std("<text x='5' y='20'></text><text x='5' y='40'>   </text><text x='5' y='60' font-size='14'>kept</text>"));
        yield return Doc(P, "zero-font-size", Std("<text x='5' y='40' font-size='0'>none</text>"));
        yield return Doc(P, "negative-font-size", Std("<text x='5' y='40' font-size='-10'>none</text>"));
        yield return Doc(P, "unicode-and-surrogates", Std("<text x='5' y='40' font-size='16'>é ü \uD83D\uDE00 ñ</text>"));
        yield return Doc(P, "text-in-use", Std("<defs><text id='t' x='5' y='30' font-size='14'>Used</text></defs><use href='#t'/><use href='#t' y='30' fill='red'/>"));
        yield return Doc(P, "text-in-symbol-and-group", Std("<g transform='translate(10 10)' fill='green'><text x='0' y='20' font-size='14'>In group</text></g>"));
        yield return Doc(P, "text-after-switch", Std("<switch><text x='5' y='30' font-size='14'>First</text><text x='5' y='60' font-size='14'>Second</text></switch>"));
        yield return Doc(P, "huge-coordinates", Std("<text x='1e9' y='50' font-size='14'>far</text><text x='5' y='60' font-size='14'>near</text>"));
        yield return Doc(P, "invalid-x-list-throws", Std("<text x='10 abc' y='50' font-size='14'>Ab</text>"));
        yield return Doc(P, "width-bounded-by-viewport-percent", Std("<text x='50%' y='50%' font-size='5%'>pct</text>"));
        yield return Doc(P, "style-sheet", Std("<style>text { fill: purple; font-size: 18px } .b { font-weight: bold }</style><text x='5' y='30'>Sheet</text><text class='b' x='5' y='60'>Bold</text>"));
    }

    /// <summary>Gets the documents of font selection and the font-dependent lengths.</summary>
    /// <returns>The documents.</returns>
    private static IEnumerable<ParityDocument> Fonts()
    {
        const string P = "font:";
        yield return Doc(P, "families", Std("<g font-size='14'><text x='5' y='20' font-family='serif'>Serif</text><text x='5' y='40' font-family='monospace'>Mono</text><text x='5' y='60' font-family='sans-serif'>Sans</text><text x='5' y='80' font-family=\"'Liberation Mono', serif\">Quoted</text></g>"));
        yield return Doc(P, "family-fallback-list", Std("<text x='5' y='40' font-size='16' font-family='NoSuchFont, Another, serif'>Fallback</text>"));
        yield return Doc(P, "family-inherit-initial", Std("<g font-family='serif' font-size='16'><text x='5' y='30'>inherit</text><text x='5' y='60' font-family='initial'>initial</text></g>"));
        yield return Doc(P, "weights-and-styles", Std("<g font-size='14'><text x='5' y='20' font-weight='bold'>Bold</text><text x='5' y='40' font-style='italic'>Italic</text><text x='5' y='60' font-weight='700' font-style='oblique'>Both</text><text x='5' y='80' font-weight='300'>Light</text></g>"));
        yield return Doc(P, "weight-relative-keeps-inherited", Std("<g font-weight='bold' font-size='14'><text x='5' y='30' font-weight='lighter'>Light?</text><text x='5' y='60' font-weight='bolder'>Bolder?</text></g>"));
        yield return Doc(P, "size-keywords", Std("<g><text x='2' y='15' font-size='xx-small'>a</text><text x='20' y='15' font-size='small'>b</text><text x='40' y='15' font-size='medium'>c</text><text x='60' y='15' font-size='large'>d</text><text x='2' y='60' font-size='x-large'>e</text><text x='40' y='60' font-size='xx-large'>f</text></g>"));
        yield return Doc(P, "size-larger-smaller", Std("<g font-size='20'><text x='5' y='30' font-size='larger'>big</text><text x='5' y='60' font-size='smaller'>small</text></g>"));
        yield return Doc(P, "size-em-percent-inherited", Std("<g font-size='20'><g font-size='50%'><text x='5' y='40' font-size='1.5em'>nest</text></g></g>"));
        yield return Doc(P, "size-initial-inherit", Std("<g font-size='30'><text x='5' y='40' font-size='initial'>init</text><text x='5' y='80' font-size='inherit'>inh</text></g>"));
        yield return Doc(P, "size-math-expression", Std("<text x='5' y='40' font-size='calc(10px + 1em)'>calc</text>"));
        yield return Doc(P, "font-shorthand-attribute", Std("<text x='5' y='40' font='italic bold 20px serif'>short</text>"));
        yield return Doc(P, "font-shorthand-css", Std("<style>.s { font: bold 18px monospace }</style><text class='s' x='5' y='40'>css</text><text x='5' y='70' style='font: 12px/20px sans-serif'>inline</text>"));
        yield return Doc(P, "font-shorthand-yields-to-longhand", Std("<text x='5' y='40' font='20px serif' font-size='10'>mixed</text>"));
        yield return Doc(P, "em-lengths", Std("<g font-size='10'><rect x='1em' y='1em' width='3em' height='2em' fill='red'/><circle cx='8em' cy='5em' r='1.5em'/></g>"));
        yield return Doc(P, "em-lengths-default-font", Std("<rect x='1em' y='1em' width='3em' height='2em' fill='red'/>"));
        yield return Doc(P, "ex-and-ch-lengths", Std("<g font-size='20' font-family='serif'><rect width='4ex' height='4ch' fill='blue'/><rect x='50' width='3ex' height='6ch' fill='green'/></g>"));
        yield return Doc(P, "ex-needs-font-metrics-of-family", Std("<rect width='10ex' height='10ex' fill='orange' font-family='monospace' font-size='12'/><rect x='50' width='10ex' height='10ex' fill='teal' font-family='serif' font-size='12'/>"));
        yield return Doc(P, "rem-lengths", Std("<g font-size='40'><rect width='2rem' height='2rem' fill='red'/></g>", "font-size='10'"));
        yield return Doc(P, "root-font-size-sizes-the-root", $"<svg {Ns} font-size='10' width='10em' height='8em'><rect width='5em' height='4em' fill='red'/></svg>");
        yield return Doc(P, "root-font-size-percent-is-not-a-length", $"<svg {Ns} font-size='50%' width='10em' height='8em'><rect width='20' height='20' fill='red'/></svg>");
        yield return Doc(P, "line-height-units", Std("<g font-size='10' style='line-height: 2'><rect width='2lh' height='1lh' fill='red'/></g>", "style='line-height: 1.5'"));
        yield return Doc(P, "rlh-units", Std("<rect width='2rlh' height='3rlh' fill='red'/>", "style='line-height: 20px'"));
        yield return Doc(P, "line-height-attribute-differs-by-design", Std("<g font-size='10' line-height='2'><rect width='2lh' height='1lh' fill='red'/></g>"));
        yield return Doc(P, "font-size-in-clip-and-mask-content-restarts", Std("<defs><clipPath id='c'><rect width='4em' height='4em'/></clipPath></defs><g font-size='5'><rect width='100' height='100' fill='red' clip-path='url(#c)'/></g>"));
        yield return Doc(P, "font-size-unit-forms", Std("<g><text x='2' y='20' font-size='14pt'>pt</text><text x='2' y='45' font-size='1cm'>cm</text><text x='2' y='70' font-size='12'>none</text></g>"));
    }

    /// <summary>Gets the documents that report text the element renderer does not draw.</summary>
    /// <returns>The documents.</returns>
    private static IEnumerable<ParityDocument> Reports()
    {
        const string P = "text:";
        yield return Doc(P, "report-text-path", Std("<defs><path id='p' d='M10 50 L90 50'/></defs><text font-size='12'><textPath href='#p'>On a path</textPath></text>"));
        yield return Doc(P, "report-rotate-and-text-length", Std("<text x='5' y='40' font-size='14' rotate='10 20' textLength='50'>Report</text>"));
        yield return Doc(P, "report-rotate-zero-is-quiet", Std("<text x='5' y='40' font-size='14' rotate='0 0'>Quiet</text>"));
        yield return Doc(P, "report-decoration-baseline-direction", Std("<text x='5' y='40' font-size='14' text-decoration='underline' dominant-baseline='middle' alignment-baseline='hanging' direction='rtl'>Report</text>"));
        yield return Doc(P, "report-writing-mode-on-ancestor", Std("<g writing-mode='tb'><text x='5' y='40' font-size='14'>Vertical</text></g>"));
        yield return Doc(P, "report-property-on-root", Std("<text x='5' y='40' font-size='14'>Root</text>", "text-decoration='line-through'"));
        yield return Doc(P, "report-defaults-are-quiet", Std("<text x='5' y='40' font-size='14' text-decoration='none' dominant-baseline='alphabetic' alignment-baseline='baseline'>Quiet</text>"));
        yield return Doc(P, "report-missing-glyph", Std("<text x='5' y='40' font-size='14'>A\u65E5B\u672C</text>"));
        yield return Doc(P, "report-negative-font-size-span", Std("<text x='5' y='40' font-size='14'>ok<tspan font-size='-4'>hidden</tspan></text>"));
        yield return Doc(P, "report-baseline-shift-unusable", Std("<text x='5' y='40' font-size='14' baseline-shift='1e9999'>bad</text>"));
        yield return Doc(P, "report-unknown-element-inside-text", Std("<text x='5' y='40' font-size='14'>a<foo>hidden words</foo>b</text>"));
        yield return Doc(P, "report-style-element-inside-text", Std("<text x='5' y='40' font-size='14'>a<style>.x{fill:red}</style>b</text>"));
        yield return Doc(P, "report-foreign-object", Std("<switch><foreignObject width='10' height='10'><p xmlns='http://www.w3.org/1999/xhtml'>Words  of   html</p></foreignObject><rect width='5' height='5'/></switch>"));
        yield return Doc(P, "report-foreign-object-blank-is-quiet", Std("<foreignObject width='10' height='10'>  </foreignObject>"));
        yield return Doc(P, "report-nested-svg", Std("<svg x='10' y='10' width='50' height='50'><text x='5' y='20'>Nested</text></svg>"));
        yield return Doc(P, "report-unknown-element-with-text", Std("<widget><text x='5' y='20'>Inside</text></widget>"));
        yield return Doc(P, "report-non-finite-transform", Std("<g transform='scale(1e30) scale(1e30) scale(1e30) scale(1e30) scale(1e30) scale(1e30) scale(1e30) scale(1e30) scale(1e30)'><text x='5' y='20'>Far</text></g>"));
        yield return Doc(P, "report-switch-without-drawable-child", Std("<g><switch><foreignObject width='10' height='10'>Words</foreignObject></switch></g>"));
        yield return Doc(P, "report-coordinates-beyond-range", Std("<text x='1e8' y='40' font-size='14'>Far</text>"));
        yield return Doc(P, "report-more-than-sixteen-features", Std("<text x='5' y='40' font-size='14' rotate='1' textLength='3' text-decoration='underline'>Many<tspan baseline-shift='1e9999'>a</tspan><tspan>\u65E5\u672C\u8A9E\u4E2D\u6587\u5B57\u6F22\u5B57\u4EEE\u540D</tspan></text>"));
        yield return Doc(P, "report-two-texts-count-two", Std("<text x='5' y='20' rotate='5'>One</text><text x='5' y='40' rotate='5'>Two</text>"));
        yield return Doc(P, "report-long-text-is-quoted-short", Std("<text x='5' y='20' font-size='4' rotate='5'>The quick brown fox jumps over the lazy dog again</text>"));
    }

    /// <summary>Gets the documents of text inside the effects pipeline.</summary>
    /// <returns>The documents.</returns>
    private static IEnumerable<ParityDocument> InEffects()
    {
        const string P = "text:";
        yield return Doc(P, "clip-path-text", Std("<defs><clipPath id='c'><text x='5' y='60' font-size='50'>AB</text></clipPath></defs><rect width='100' height='100' fill='red' clip-path='url(#c)'/>"));
        yield return Doc(P, "mask-with-text", Std("<defs><mask id='m'><rect width='100' height='100' fill='black'/><text x='5' y='60' font-size='50' fill='white'>MK</text></mask></defs><rect width='100' height='100' fill='blue' mask='url(#m)'/>"));
        yield return Doc(P, "text-clipped", Std("<defs><clipPath id='c'><circle cx='30' cy='50' r='25'/></clipPath></defs><text x='5' y='60' font-size='40' clip-path='url(#c)'>Clipped</text>"));
        yield return Doc(P, "text-masked", Std("<defs><linearGradient id='g'><stop offset='0' stop-color='white'/><stop offset='1' stop-color='black'/></linearGradient><mask id='m'><rect width='100' height='100' fill='url(#g)'/></mask></defs><text x='5' y='60' font-size='30' mask='url(#m)'>Fade</text>"));
        yield return Doc(P, "text-with-filter", Std("<defs><filter id='f'><feGaussianBlur stdDeviation='1'/></filter></defs><text x='5' y='60' font-size='30' filter='url(#f)'>Blur</text>"));
        yield return Doc(P, "text-with-filter-and-spans", Std("<defs><filter id='f'><feOffset dx='3' dy='3'/></filter></defs><text x='5' y='60' font-size='30' filter='url(#f)' opacity='0.6'>Sh<tspan fill='red'>ad</tspan></text>"));
        yield return Doc(P, "group-filter-with-text", Std("<defs><filter id='f'><feDropShadow dx='2' dy='2' stdDeviation='1' flood-color='gray'/></filter></defs><g filter='url(#f)'><text x='5' y='40' font-size='24'>Drop</text><rect x='60' y='20' width='30' height='30'/></g>"));
        yield return Doc(P, "group-clip-with-text", Std("<defs><clipPath id='c'><rect width='60' height='100'/></clipPath></defs><g clip-path='url(#c)'><text x='5' y='60' font-size='40'>Group</text></g>"));
        yield return Doc(P, "empty-text-with-filter-region", Std("<defs><filter id='f' filterUnits='userSpaceOnUse' x='0' y='0' width='50' height='50'><feFlood flood-color='green'/></filter></defs><text x='5' y='60' font-size='20' filter='url(#f)'>   </text>"));
        yield return Doc(P, "text-in-pattern-tile", Std("<defs><pattern id='p' width='30' height='20' patternUnits='userSpaceOnUse'><text x='2' y='14' font-size='12'>ab</text></pattern></defs><rect width='100' height='100' fill='url(#p)'/>"));
        yield return Doc(P, "text-in-marker", Std("<defs><marker id='m' markerWidth='30' markerHeight='20' refX='0' refY='10' markerUnits='userSpaceOnUse'><text x='0' y='14' font-size='12'>mk</text></marker></defs><path d='M10 20 L80 20' stroke='black' marker-end='url(#m)'/>"));
        yield return Doc(P, "binding-free-text-with-xy-bindings-unresolved", $"<svg {Ns} xmlns:cn='https://demaconsulting.com/canvasnet' viewBox='0 0 100 100'><text cn:xy='#img node:a' x='5' y='40' font-size='14'>Bound</text><image id='img' href='tall.png' width='10' height='10'/></svg>");
    }
}
