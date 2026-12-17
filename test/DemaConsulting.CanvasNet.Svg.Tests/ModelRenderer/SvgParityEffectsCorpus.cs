using System.Text;

namespace DemaConsulting.CanvasNet.Svg.Tests.ModelRenderer;

/// <summary>
///     The focused documents of the parity corpus for the effects and resource areas ported in the second part of the
///     renderer port: patterns, clip paths, masks, markers, images, and the nested <c>svg</c> (which the element renderer
///     skips). Each document exercises one rule of the element renderer, including the documents both paths must reject.
/// </summary>
internal static class SvgParityEffectsCorpus
{
    /// <summary>The SVG namespace declaration every inline document carries.</summary>
    private const string Ns = "xmlns='http://www.w3.org/2000/svg'";

    /// <summary>A 4 by 4 PNG with four colored quadrants and a transparent last pixel.</summary>
    private const string Png4 = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAQAAAAECAYAAACp8Z5+AAAAHUlEQVR42mP4z8DwH4SRIJoAlA8EDGCMIgDkMAAAXh4g4JEMckAAAAAASUVORK5CYII=";

    /// <summary>An 8 by 4 PNG with a color gradient.</summary>
    private const string Png84 = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAgAAAAECAYAAACzzX7wAAAAPUlEQVR42hXKMQGAAAgAMKIYhShEIQpRiEITnce+RUS/D0nRDMsRkQJJ0QzL5R9aICmaYbn+wwokRTMsxwdSc0nhAWftFQAAAABJRU5ErkJggg==";

    /// <summary>A 2 by 2 BMP with four colors.</summary>
    private const string Bmp2 = "data:image/bmp;base64,Qk1GAAAAAAAAADYAAAAoAAAAAgAAAAIAAAABABgAAAAAABAAAAATCwAAEwsAAAAAAAAAAAAA/wAA////AAAAAP8A/wAAAA==";

    /// <summary>Wraps a body in the standard 100 by 100 root.</summary>
    /// <param name="body">The markup inside the root.</param>
    /// <returns>The document text.</returns>
    private static string Std(string body) => $"<svg {Ns} xmlns:xlink='http://www.w3.org/1999/xlink' viewBox='0 0 100 100' width='100' height='100'>{body}</svg>";

    /// <summary>Creates a document at the default raster size.</summary>
    /// <param name="name">The name.</param>
    /// <param name="svg">The text.</param>
    /// <param name="width">The raster width.</param>
    /// <param name="height">The raster height.</param>
    /// <param name="resolver">Whether the document is rendered with the resolver of the harness.</param>
    /// <returns>The document.</returns>
    private static ParityDocument Doc(string name, string svg, int width = SvgParityHarness.DefaultWidth, int height = SvgParityHarness.DefaultHeight, bool resolver = false) =>
        new("effects:" + name, svg, width, height, resolver);

    /// <summary>Gets every document of this corpus.</summary>
    /// <returns>The documents in a stable order.</returns>
    public static IEnumerable<ParityDocument> Documents() =>
        Patterns().Concat(ClipPaths()).Concat(Masks()).Concat(Markers()).Concat(Images()).Concat(NestedSvgs()).Concat(GroupEffects()).Concat(Budgets());

    /// <summary>Gets the pattern documents.</summary>
    /// <returns>The documents.</returns>
    private static IEnumerable<ParityDocument> Patterns()
    {
        const string Tile = "<circle cx='5' cy='5' r='4' fill='blue'/><rect width='3' height='3' fill='red'/>";
        const string BoxTile = "<circle cx='0.05' cy='0.05' r='0.04' fill='blue'/><rect width='0.03' height='0.03' fill='red'/>";
        yield return Doc("pattern-bbox-tile-with-user-space-content", Std($"<defs><pattern id='p' width='0.25' height='0.25'>{Tile}</pattern></defs><rect x='10' y='10' width='80' height='60' fill='url(#p)'/>"));
        yield return Doc("pattern-bbox-tile-and-bbox-content", Std($"<defs><pattern id='p' width='0.25' height='0.25' patternContentUnits='objectBoundingBox'>{BoxTile}</pattern></defs><rect x='10' y='10' width='80' height='60' fill='url(#p)'/>"));
        yield return Doc("pattern-user-space", Std($"<defs><pattern id='p' width='10' height='10' patternUnits='userSpaceOnUse'>{Tile}</pattern></defs><rect width='100' height='100' fill='url(#p)'/>"));
        yield return Doc("pattern-content-units-bbox", Std("<defs><pattern id='p' width='20' height='20' patternUnits='userSpaceOnUse' patternContentUnits='objectBoundingBox'><rect width='0.1' height='0.1' fill='green'/></pattern></defs><rect x='10' y='10' width='80' height='80' fill='url(#p)'/>"));
        yield return Doc("pattern-tile-offset", Std($"<defs><pattern id='p' x='3' y='7' width='15' height='12' patternUnits='userSpaceOnUse'>{Tile}</pattern></defs><rect width='100' height='100' fill='url(#p)'/>"));
        yield return Doc("pattern-transform-rotate", Std($"<defs><pattern id='p' width='10' height='10' patternUnits='userSpaceOnUse' patternTransform='rotate(30) scale(1.5)'>{Tile}</pattern></defs><rect width='100' height='100' fill='url(#p)'/>"));
        yield return Doc("pattern-transform-skew", Std($"<defs><pattern id='p' width='10' height='10' patternUnits='userSpaceOnUse' patternTransform='skewX(20)'>{Tile}</pattern></defs><circle cx='50' cy='50' r='45' fill='url(#p)'/>"));
        yield return Doc("pattern-view-box-meet", Std("<defs><pattern id='p' width='20' height='10' patternUnits='userSpaceOnUse' viewBox='0 0 10 10'><circle cx='5' cy='5' r='5' fill='orange'/></pattern></defs><rect width='100' height='100' fill='url(#p)'/>"));
        yield return Doc("pattern-view-box-slice", Std("<defs><pattern id='p' width='20' height='10' patternUnits='userSpaceOnUse' viewBox='0 0 10 10' preserveAspectRatio='xMinYMin slice'><circle cx='5' cy='5' r='5' fill='orange'/></pattern></defs><rect width='100' height='100' fill='url(#p)'/>"));
        yield return Doc("pattern-view-box-none", Std("<defs><pattern id='p' width='20' height='10' patternUnits='userSpaceOnUse' viewBox='0 0 10 10' preserveAspectRatio='none'><circle cx='5' cy='5' r='5' fill='orange'/></pattern></defs><rect width='100' height='100' fill='url(#p)'/>"));
        yield return Doc("pattern-view-box-beats-content-units", Std("<defs><pattern id='p' width='20' height='20' patternUnits='userSpaceOnUse' patternContentUnits='objectBoundingBox' viewBox='0 0 4 4'><rect width='2' height='2' fill='crimson'/></pattern></defs><rect x='5' y='5' width='90' height='90' fill='url(#p)'/>"));
        yield return Doc("pattern-href-content-chain", Std("<defs><pattern id='a' width='12' height='12' patternUnits='userSpaceOnUse' href='#b'/><pattern id='b' width='4' height='4'><rect width='6' height='6' fill='purple'/></pattern></defs><rect width='100' height='100' fill='url(#a)'/>"));
        yield return Doc("pattern-href-reads-own-geometry", Std("<defs><pattern id='a' x='5' y='5' width='25' height='25' patternUnits='userSpaceOnUse' href='#b'/><pattern id='b' x='0' y='0' width='5' height='5' patternUnits='userSpaceOnUse'><rect x='6' y='6' width='9' height='9' fill='teal'/></pattern></defs><rect width='100' height='100' fill='url(#a)'/>"));
        yield return Doc("pattern-href-cycle-throws", Std("<defs><pattern id='a' width='10' height='10' href='#b'/><pattern id='b' width='10' height='10' href='#a'/></defs><rect width='100' height='100' fill='url(#a)'/>"));
        yield return Doc("pattern-href-cycle-unused", Std("<defs><pattern id='a' width='10' height='10' href='#b'/><pattern id='b' width='10' height='10' href='#a'/></defs><rect width='100' height='100' fill='red'/>"));
        yield return Doc("pattern-href-dangling", Std("<defs><pattern id='a' width='10' height='10' href='#nothing'/></defs><rect width='100' height='100' fill='url(#a) red'/>"));
        yield return Doc("pattern-title-child-counts-as-content", Std("<defs><pattern id='a' width='10' height='10' patternUnits='userSpaceOnUse' href='#b'><title>t</title></pattern><pattern id='b' width='4' height='4'><rect width='6' height='6'/></pattern></defs><rect width='100' height='100' fill='url(#a) lime'/>"));
        yield return Doc("pattern-dropped-element-elsewhere-does-not-matter", Std($"<metadata/><defs><pattern id='p' href='#q' width='10' height='10' patternUnits='userSpaceOnUse'/><pattern id='q' width='10' height='10' patternUnits='userSpaceOnUse'>{Tile}</pattern><pattern id='d' href='#nothing' width='10' height='10' patternUnits='userSpaceOnUse'/></defs><rect width='100' height='50' fill='url(#p)'/><rect y='50' width='100' height='50' fill='url(#d) red'/><rect x='5' y='5' width='4' height='4' fill='url(#p)'/>"));
        yield return Doc("pattern-empty-with-title-and-metadata-children", Std($"<defs><pattern id='p' href='#q' width='10' height='10' patternUnits='userSpaceOnUse'><metadata/><desc>d</desc></pattern><pattern id='q' width='10' height='10' patternUnits='userSpaceOnUse'>{Tile}</pattern></defs><rect width='100' height='100' fill='url(#p)'/>"));
        yield return Doc("pattern-empty-paints-nothing", Std("<defs><pattern id='p' width='10' height='10'/></defs><rect width='100' height='100' fill='url(#p) red'/>"));
        yield return Doc("pattern-no-size-paints-nothing", Std($"<defs><pattern id='p'>{Tile}</pattern></defs><rect width='100' height='100' fill='url(#p) red'/>"));
        yield return Doc("pattern-negative-size-paints-nothing", Std($"<defs><pattern id='p' width='-5' height='10' patternUnits='userSpaceOnUse'>{Tile}</pattern></defs><rect width='100' height='100' fill='url(#p) red'/>"));
        yield return Doc("pattern-huge-tile-paints-nothing", Std($"<defs><pattern id='p' width='1000000' height='10' patternUnits='userSpaceOnUse'>{Tile}</pattern></defs><rect width='100' height='100' fill='url(#p) red'/>"));
        yield return Doc("pattern-percent-user-space", Std($"<defs><pattern id='p' x='0%' y='0%' width='20%' height='15%' patternUnits='userSpaceOnUse'>{Tile}</pattern></defs><rect width='100' height='100' fill='url(#p)'/>"));
        yield return Doc("pattern-percent-user-space-offset", Std($"<defs><pattern id='p' x='5%' y='10%' width='20%' height='15%' patternUnits='userSpaceOnUse'>{Tile}</pattern></defs><rect width='100' height='100' fill='url(#p)'/>"));
        yield return Doc("pattern-units-mm", Std($"<defs><pattern id='p' width='4mm' height='3mm' patternUnits='userSpaceOnUse'>{Tile}</pattern></defs><rect width='100' height='100' fill='url(#p)'/>"));
        yield return Doc("pattern-stroke-line", Std($"<defs><pattern id='p' width='6' height='6' patternUnits='userSpaceOnUse'>{Tile}</pattern></defs><line x1='10' y1='20' x2='90' y2='80' stroke='url(#p)' stroke-width='14'/>"));
        yield return Doc("pattern-stroke-bbox-circle", Std($"<defs><pattern id='p' width='0.2' height='0.2' patternContentUnits='objectBoundingBox'>{BoxTile}</pattern></defs><circle cx='50' cy='50' r='35' fill='none' stroke='url(#p)' stroke-width='12'/>"));
        yield return Doc("pattern-bbox-on-horizontal-line-uses-fallback", Std($"<defs><pattern id='p' width='0.2' height='0.2'>{Tile}</pattern></defs><line x1='10' y1='50' x2='90' y2='50' stroke='url(#p) green' stroke-width='9'/>"));
        yield return Doc("pattern-bbox-on-horizontal-line-no-fallback", Std($"<defs><pattern id='p' width='0.2' height='0.2'>{Tile}</pattern></defs><line x1='10' y1='50' x2='90' y2='50' stroke='url(#p)' stroke-width='9'/><path d='M10 70 H90' fill='url(#p) blue' stroke='black'/>"));
        yield return Doc("pattern-user-space-on-horizontal-line", Std($"<defs><pattern id='p' width='4' height='4' patternUnits='userSpaceOnUse'>{Tile}</pattern></defs><line x1='10' y1='50' x2='90' y2='50' stroke='url(#p)' stroke-width='9'/>"));
        yield return Doc("pattern-content-bbox-ignored-on-flat-user-space-pattern", Std("<defs><pattern id='p' width='8' height='8' patternUnits='userSpaceOnUse' patternContentUnits='objectBoundingBox'><rect width='0.1' height='0.1'/></pattern></defs><line x1='10' y1='50' x2='90' y2='50' stroke='url(#p) red' stroke-width='9'/>"));
        yield return Doc("pattern-opacity", Std($"<defs><pattern id='p' width='10' height='10' patternUnits='userSpaceOnUse'>{Tile}</pattern></defs><g opacity='0.5'><rect width='100' height='100' fill='url(#p)' fill-opacity='0.5'/></g>"));
        yield return Doc("pattern-scaled-magnified", Std($"<defs><pattern id='p' width='10' height='10' patternUnits='userSpaceOnUse'>{Tile}</pattern></defs><g transform='scale(3)'><rect width='30' height='30' fill='url(#p)'/></g>"));
        yield return Doc("pattern-scaled-minified", Std("<defs><pattern id='p' width='1' height='1' patternUnits='userSpaceOnUse'><rect width='0.5' height='0.5'/><rect x='0.5' y='0.5' width='0.5' height='0.5' fill='red'/></pattern></defs><rect width='100' height='100' fill='url(#p)'/>"));
        yield return Doc("pattern-large-raster", Std($"<defs><pattern id='p' width='7' height='7' patternUnits='userSpaceOnUse'>{Tile}</pattern></defs><rect width='100' height='100' fill='url(#p)'/>"), 400, 300);
        yield return Doc("pattern-content-gradient-and-groups", Std("<defs><linearGradient id='g'><stop offset='0' stop-color='red'/><stop offset='1' stop-color='blue'/></linearGradient><pattern id='p' width='20' height='20' patternUnits='userSpaceOnUse'><g opacity='0.5' transform='rotate(20 10 10)'><rect width='14' height='14' fill='url(#g)' stroke='black' stroke-width='2'/></g></pattern></defs><rect width='100' height='100' fill='url(#p)'/>"));
        yield return Doc("pattern-content-uses-defs", Std("<defs><circle id='c' r='3' fill='navy'/><pattern id='p' width='12' height='12' patternUnits='userSpaceOnUse'><use href='#c' x='6' y='6'/></pattern></defs><rect width='100' height='100' fill='url(#p)'/>"));
        yield return Doc("pattern-content-fresh-cascade", Std("<defs><pattern id='p' width='10' height='10' patternUnits='userSpaceOnUse' fill='red'><rect width='5' height='5'/></pattern></defs><g fill='lime' stroke='black'><rect width='100' height='100' fill='url(#p)'/></g>"));
        yield return Doc("pattern-self-reference-throws", Std("<defs><pattern id='p' width='10' height='10' patternUnits='userSpaceOnUse'><rect width='5' height='5' fill='url(#p)'/></pattern></defs><rect width='100' height='100' fill='url(#p)'/>"));
        yield return Doc("pattern-nested-pattern", Std("<defs><pattern id='inner' width='4' height='4' patternUnits='userSpaceOnUse'><rect width='2' height='2' fill='red'/></pattern><pattern id='outer' width='20' height='20' patternUnits='userSpaceOnUse'><circle cx='10' cy='10' r='9' fill='url(#inner)'/></pattern></defs><rect width='100' height='100' fill='url(#outer)'/>"));
        yield return Doc("pattern-on-use", Std($"<defs><pattern id='p' width='8' height='8' patternUnits='userSpaceOnUse'>{Tile}</pattern><rect id='r' width='40' height='40' fill='url(#p)'/></defs><use href='#r' x='10' y='10'/><use href='#r' x='50' y='50' transform='rotate(10)'/>"));
        yield return Doc("pattern-with-clip-on-shape", Std($"<defs><pattern id='p' width='8' height='8' patternUnits='userSpaceOnUse'>{Tile}</pattern><clipPath id='c'><circle cx='50' cy='50' r='30'/></clipPath></defs><rect width='100' height='100' fill='url(#p)' clip-path='url(#c)'/>"));
        yield return Doc("pattern-on-polyline-and-path", Std($"<defs><pattern id='p' width='6' height='6' patternUnits='userSpaceOnUse'>{Tile}</pattern></defs><polyline points='10,10 50,90 90,10' fill='url(#p)' stroke='url(#p)' stroke-width='6'/>"));
        yield return Doc("pattern-image-content", Std($"<defs><pattern id='p' width='20' height='20' patternUnits='userSpaceOnUse'><image href='{Png4}' width='20' height='20'/></pattern></defs><rect width='100' height='100' fill='url(#p)'/>"));
        yield return Doc("pattern-hint-excluded", Std("<defs><pattern id='p' width='100' height='100' patternUnits='userSpaceOnUse'><line x1='10' y1='50' x2='70' y2='50' stroke='black' stroke-width='2'/><polygon points='70,44 86,50 70,56'/></pattern></defs><rect width='100' height='100' fill='url(#p)'/>"));
        yield return Doc("pattern-malformed-geometry-in-content-throws", Std("<defs><pattern id='p' width='10' height='10' patternUnits='userSpaceOnUse'><rect x='oops' width='5' height='5'/></pattern></defs><rect width='100' height='100' fill='url(#p)'/>"));
    }

    /// <summary>Gets the clip path documents.</summary>
    /// <returns>The documents.</returns>
    private static IEnumerable<ParityDocument> ClipPaths()
    {
        const string Frame = "M0 0 H100 V100 H0 Z M20 20 H80 V80 H20 Z";
        yield return Doc("clip-rect", Std("<defs><clipPath id='c'><rect x='20' y='20' width='50' height='40'/></clipPath></defs><rect width='100' height='100' fill='tomato' clip-path='url(#c)'/>"));
        yield return Doc("clip-union-of-shapes", Std("<defs><clipPath id='c'><circle cx='30' cy='30' r='20'/><ellipse cx='70' cy='60' rx='25' ry='12'/><polygon points='10,90 40,60 50,95'/><polyline points='60,10 90,10 90,40'/><path d='M60 70 L95 70 L95 95 Z'/></clipPath></defs><rect width='100' height='100' fill='tomato' clip-path='url(#c)'/>"));
        yield return Doc("clip-units-object-bounding-box", Std("<defs><clipPath id='c' clipPathUnits='objectBoundingBox'><circle cx='0.5' cy='0.5' r='0.5'/></clipPath></defs><rect x='10' y='20' width='80' height='40' fill='tomato' clip-path='url(#c)'/>"));
        yield return Doc("clip-units-object-bounding-box-on-group", Std("<defs><clipPath id='c' clipPathUnits='objectBoundingBox'><rect x='0.25' y='0.25' width='0.5' height='0.5'/></clipPath></defs><g clip-path='url(#c)'><rect x='10' y='10' width='50' height='30' fill='tomato'/><circle cx='70' cy='70' r='20' fill='navy'/></g>"));
        yield return Doc("clip-rule-evenodd", Std("<defs><clipPath id='c'><path clip-rule='evenodd' d='M10 10 H90 V90 H10 Z M30 30 V70 H70 V30 Z'/></clipPath><clipPath id='n'><path d='M10 10 H90 V90 H10 Z M30 30 V70 H70 V30 Z'/></clipPath></defs><rect width='100' height='50' fill='tomato' clip-path='url(#c)'/><rect y='50' width='100' height='50' fill='navy' clip-path='url(#n)'/>"));
        yield return Doc("clip-rule-on-clip-path-element-ignored", Std("<defs><clipPath id='c' clip-rule='evenodd'><path d='M10 10 H90 V90 H10 Z M30 30 V70 H70 V30 Z'/></clipPath></defs><rect width='100' height='100' fill='tomato' clip-path='url(#c)'/>"));
        yield return Doc("clip-rule-not-inherited-from-ancestors", Std($"<defs clip-rule='evenodd'><clipPath id='a'><path d='{Frame}'/></clipPath></defs><g clip-rule='evenodd'><clipPath id='b'><path d='{Frame}'/></clipPath></g><clipPath id='c' clip-rule='evenodd'><g clip-rule='evenodd'><path d='{Frame}'/></g><path d='{Frame}'/></clipPath><rect width='100' height='30' fill='tomato' clip-path='url(#a)'/><rect y='30' width='100' height='30' fill='navy' clip-path='url(#b)'/><rect y='60' width='100' height='40' fill='green' clip-path='url(#c)'/>"));
        yield return Doc("clip-rule-on-root-is-not-inherited", $"<svg {Ns} viewBox='0 0 100 100' width='100' height='100' clip-rule='evenodd'><clipPath id='c'><path d='{Frame}'/></clipPath><rect width='100' height='100' fill='tomato' clip-path='url(#c)'/></svg>");
        yield return Doc("clip-rule-from-sheet-and-style", Std($"<style>#s path {{ clip-rule: evenodd }} #t {{ clip-rule: evenodd }}</style><clipPath id='s'><path d='{Frame}'/></clipPath><clipPath id='t'><path d='{Frame}'/></clipPath><clipPath id='u' clip-rule='evenodd'><path d='{Frame}'/></clipPath><clipPath id='v'><path style='clip-rule:  evenodd ' d='{Frame}'/></clipPath><rect width='25' height='100' fill='tomato' clip-path='url(#s)'/><rect x='25' width='25' height='100' fill='navy' clip-path='url(#t)'/><rect x='50' width='25' height='100' fill='green' clip-path='url(#u)'/><g transform='translate(75)' clip-path='url(#v)'><rect width='25' height='50' fill='purple'/></g>"));
        yield return Doc("clip-only-ignored-children-clips-everything", Std("<defs><clipPath id='c'><line x1='0' y1='0' x2='100' y2='100' stroke='black'/><g><rect width='100' height='100'/></g><use href='#r'/><rect id='r' width='100' height='100'/></clipPath></defs><rect width='100' height='100' fill='tomato' clip-path='url(#c)'/>"));
        yield return Doc("clip-use-child-is-ignored-but-rect-after-it-counts", Std("<defs><rect id='r' width='100' height='100'/><clipPath id='c'><use href='#r'/><circle cx='50' cy='50' r='20'/></clipPath></defs><rect width='100' height='100' fill='tomato' clip-path='url(#c)'/>"));
        yield return Doc("clip-child-transform-and-nested-clip-ignored", Std("<defs><clipPath id='inner'><circle cx='5' cy='5' r='2'/></clipPath><clipPath id='c'><rect width='40' height='40' transform='translate(20 30) rotate(15)' clip-path='url(#inner)'/></clipPath></defs><rect width='100' height='100' fill='tomato' clip-path='url(#c)'/>"));
        yield return Doc("clip-element-own-transform-ignored", Std("<defs><clipPath id='c' transform='translate(30 30)'><rect width='40' height='40'/></clipPath></defs><rect width='100' height='100' fill='tomato' clip-path='url(#c)'/>"));
        yield return Doc("clip-percent-child", Std("<defs><clipPath id='c'><rect x='10%' y='20%' width='50%' height='40%'/></clipPath></defs><rect width='100' height='100' fill='tomato' clip-path='url(#c)'/>"));
        yield return Doc("clip-on-group-with-opacity", Std("<defs><clipPath id='c'><circle cx='50' cy='50' r='35'/></clipPath></defs><g clip-path='url(#c)' opacity='0.5'><rect width='60' height='100' fill='tomato'/><rect x='40' width='60' height='100' fill='navy' opacity='0.5'/></g>"));
        yield return Doc("clip-on-shape-with-stroke", Std("<defs><clipPath id='c'><rect x='20' y='20' width='60' height='60'/></clipPath></defs><circle cx='50' cy='50' r='35' fill='none' stroke='tomato' stroke-width='20' clip-path='url(#c)'/>"));
        yield return Doc("clip-on-horizontal-line-bbox-not-drawn", Std("<defs><clipPath id='c' clipPathUnits='objectBoundingBox'><rect width='1' height='1'/></clipPath></defs><line x1='10' y1='50' x2='90' y2='50' stroke='black' stroke-width='8' clip-path='url(#c)'/><rect width='5' height='5'/>"));
        yield return Doc("clip-on-horizontal-line-user-space-drawn", Std("<defs><clipPath id='c'><rect x='30' y='40' width='20' height='20'/></clipPath></defs><line x1='10' y1='50' x2='90' y2='50' stroke='black' stroke-width='8' clip-path='url(#c)'/>"));
        yield return Doc("clip-on-use", Std("<defs><clipPath id='c'><rect width='25' height='25'/></clipPath><rect id='r' width='50' height='50' fill='tomato'/></defs><use href='#r' x='10' y='10' clip-path='url(#c)'/><use href='#r' x='50' y='50' clip-path='url(#c)' transform='rotate(20 50 50)'/>"));
        yield return Doc("clip-on-use-of-symbol", Std("<defs><clipPath id='c'><circle cx='20' cy='20' r='18'/></clipPath><symbol id='s' viewBox='0 0 10 10'><rect width='10' height='10' fill='tomato'/><circle cx='5' cy='5' r='3' fill='white'/></symbol></defs><use href='#s' x='5' y='5' width='40' height='40' clip-path='url(#c)'/><use href='#s' x='50' y='50' width='40' height='40'/>"));
        yield return Doc("clip-on-symbol-in-place-and-switch-and-anchor", Std("<defs><clipPath id='c'><rect x='10' y='10' width='30' height='30'/></clipPath></defs><symbol clip-path='url(#c)'><rect width='60' height='60' fill='tomato'/></symbol><switch clip-path='url(#c)' transform='translate(50 50)'><rect width='60' height='60' fill='navy'/></switch><a clip-path='url(#c)' transform='translate(50 0)'><rect width='60' height='60' fill='green'/></a>"));
        yield return Doc("clip-on-empty-group-draws-nothing", Std("<defs><clipPath id='c'><rect width='10' height='10'/></clipPath></defs><g clip-path='url(#c)'></g><g clip-path='url(#c)'><defs><rect width='5' height='5'/></defs></g><rect x='50' width='10' height='10'/>"));
        yield return Doc("clip-dangling-and-wrong-kind-draw-normally", Std("<defs><rect id='r' width='5' height='5'/></defs><rect x='10' width='30' height='30' clip-path='url(#nothing)'/><rect x='50' width='30' height='30' clip-path='url(#r)' fill='red'/><rect y='50' width='30' height='30' clip-path='none' fill='blue'/><rect x='50' y='50' width='30' height='30' clip-path='inherit' fill='green'/>"));
        yield return Doc("clip-from-style-attribute-and-sheet", Std("<style>.k { clip-path: url(#c) }</style><defs><clipPath id='c'><circle cx='50' cy='50' r='30'/></clipPath></defs><rect class='k' width='100' height='100' fill='tomato'/><rect width='100' height='100' fill='navy' style='clip-path: url(#c)' transform='translate(10 10) scale(0.3)'/>"));
        yield return Doc("clip-nested-groups-with-transforms", Std("<defs><clipPath id='a'><rect width='60' height='60'/></clipPath><clipPath id='b'><circle cx='30' cy='30' r='25'/></clipPath></defs><g transform='translate(20 20) rotate(10)' clip-path='url(#a)'><g clip-path='url(#b)' transform='scale(1.2)'><rect width='80' height='80' fill='tomato'/></g></g>"));
        yield return Doc("clip-with-mask-and-opacity", Std("<defs><clipPath id='c'><rect width='70' height='100'/></clipPath><mask id='m'><rect width='100' height='100' fill='white'/><circle cx='50' cy='50' r='20' fill='black'/></mask></defs><rect width='100' height='100' fill='tomato' opacity='0.8' clip-path='url(#c)' mask='url(#m)'/>"));
        yield return Doc("clip-256-shape-cap", Std("<defs><clipPath id='c'>" + string.Concat(Enumerable.Range(0, 300).Select(i => $"<rect x='{(i % 20) * 5}' y='{(i / 20) * 6}' width='4' height='5'/>")) + "</clipPath></defs><rect width='100' height='100' fill='tomato' clip-path='url(#c)'/>"));
        yield return Doc("clip-child-malformed-geometry-throws", Std("<defs><clipPath id='c'><rect x='oops' width='10' height='10'/></clipPath></defs><rect width='100' height='100' clip-path='url(#c)'/>"));
        yield return Doc("clip-child-malformed-path-throws", Std("<defs><clipPath id='c'><path d='M 1 2 Q'/></clipPath></defs><rect width='100' height='100' clip-path='url(#c)'/>"));
        yield return Doc("clip-child-line-with-malformed-geometry-is-ignored-by-element-renderer", Std("<defs><clipPath id='c'><line x1='oops' x2='1' y1='1' y2='2'/><rect width='50' height='50'/></clipPath></defs><rect width='100' height='100' clip-path='url(#c)'/>"));
        yield return Doc("clip-region-beyond-the-surface-limit-draws-directly", Std("<defs><clipPath id='c'><rect width='10' height='10'/></clipPath></defs><rect x='-300000' width='700000' height='100' fill='tomato' clip-path='url(#c)'/>"));
        yield return Doc("clip-coordinates-beyond-the-bound-throw", Std("<defs><clipPath id='c'><rect width='10' height='10'/></clipPath></defs><rect x='-3000000' width='6000000' height='100' fill='tomato' clip-path='url(#c)'/>"));
        yield return Doc("clip-polygon-clip-on-polyline-shape", Std("<defs><clipPath id='c'><polygon points='0,0 100,0 50,100'/></clipPath></defs><polyline points='10,10 90,10 50,90' fill='navy' stroke='tomato' stroke-width='10' clip-path='url(#c)'/>"));
        yield return Doc("clip-raster-large", Std("<defs><clipPath id='c'><circle cx='50' cy='50' r='30'/></clipPath></defs><rect width='100' height='100' fill='tomato' clip-path='url(#c)'/>"), 400, 300);
        yield return Doc("clip-gradient-content", Std("<defs><linearGradient id='g'><stop offset='0' stop-color='red'/><stop offset='1' stop-color='blue'/></linearGradient><clipPath id='c'><circle cx='50' cy='50' r='40'/></clipPath></defs><rect width='100' height='100' fill='url(#g)' clip-path='url(#c)'/>"));
        yield return Doc("clip-path-on-clip-path-element-ignored", Std("<defs><clipPath id='o'><rect width='20' height='20'/></clipPath><clipPath id='c' clip-path='url(#o)'><rect width='100' height='100'/></clipPath></defs><rect width='100' height='100' fill='tomato' clip-path='url(#c)'/>"));
    }

    /// <summary>Gets the mask documents.</summary>
    /// <returns>The documents.</returns>
    private static IEnumerable<ParityDocument> Masks()
    {
        const string Gradient = "<linearGradient id='g'><stop offset='0' stop-color='white'/><stop offset='1' stop-color='black'/></linearGradient>";
        yield return Doc("mask-luminance-gradient", Std($"<defs>{Gradient}<mask id='m'><rect width='100' height='100' fill='url(#g)'/></mask></defs><rect width='100' height='100' fill='tomato' mask='url(#m)'/>"));
        yield return Doc("mask-units-bbox-default-region", Std("<defs><mask id='m'><rect x='-100' y='-100' width='400' height='400' fill='white'/></mask></defs><rect x='20' y='20' width='60' height='60' fill='tomato' mask='url(#m)'/>"));
        yield return Doc("mask-units-user-space-region", Std("<defs><mask id='m' maskUnits='userSpaceOnUse' x='30' y='30' width='40' height='40'><rect width='100' height='100' fill='white'/></mask></defs><rect width='100' height='100' fill='tomato' mask='url(#m)'/>"));
        yield return Doc("mask-units-user-space-percent-region", Std("<defs><mask id='m' maskUnits='userSpaceOnUse' x='10%' y='20%' width='50%' height='40%'><rect width='100' height='100' fill='white'/></mask></defs><rect width='100' height='100' fill='tomato' mask='url(#m)'/>"));
        yield return Doc("mask-units-bbox-explicit-fractions", Std("<defs><mask id='m' x='0.1' y='0.2' width='0.5' height='50%'><rect width='100' height='100' fill='white'/></mask></defs><rect x='10' y='10' width='80' height='80' fill='tomato' mask='url(#m)'/>"));
        yield return Doc("mask-content-units-bbox", Std("<defs><mask id='m' maskContentUnits='objectBoundingBox'><rect x='0.25' y='0.25' width='0.5' height='0.5' fill='white'/></mask></defs><rect x='10' y='20' width='80' height='60' fill='tomato' mask='url(#m)'/>"));
        yield return Doc("mask-colors-weigh-by-luminance", Std("<defs><mask id='m'><rect width='25' height='100' fill='red'/><rect x='25' width='25' height='100' fill='lime'/><rect x='50' width='25' height='100' fill='blue'/><rect x='75' width='25' height='100' fill='white' fill-opacity='0.5'/></mask></defs><rect width='100' height='100' fill='navy' mask='url(#m)'/>"));
        yield return Doc("mask-own-presentation-attributes-ignored", Std("<defs><mask id='m' fill='white'><rect width='100' height='100'/><circle cx='50' cy='50' r='20' fill='white'/></mask></defs><rect width='100' height='100' fill='tomato' mask='url(#m)'/>"));
        yield return Doc("mask-on-group-use-and-switch", Std($"<defs>{Gradient}<mask id='m'><rect width='100' height='100' fill='url(#g)'/></mask><rect id='r' width='40' height='40' fill='tomato'/></defs><g mask='url(#m)'><rect width='50' height='50' fill='navy'/><circle cx='70' cy='70' r='20' fill='green'/></g><use href='#r' x='55' y='5' mask='url(#m)'/><switch mask='url(#m)' transform='translate(5 55)'><rect width='40' height='40'/></switch>"));
        yield return Doc("mask-with-opacity-and-clip", Std($"<defs>{Gradient}<mask id='m'><rect width='100' height='100' fill='url(#g)'/></mask><clipPath id='c'><circle cx='50' cy='50' r='40'/></clipPath></defs><rect width='100' height='100' fill='tomato' opacity='0.7' mask='url(#m)' clip-path='url(#c)'/>"));
        yield return Doc("mask-on-horizontal-line-bbox-not-drawn", Std("<defs><mask id='m'><rect width='100' height='100' fill='white'/></mask></defs><line x1='10' y1='50' x2='90' y2='50' stroke='black' stroke-width='8' mask='url(#m)'/><rect width='5' height='5'/>"));
        yield return Doc("mask-user-space-on-horizontal-line-drawn", Std("<defs><mask id='m' maskUnits='userSpaceOnUse' x='0' y='0' width='100' height='100'><rect width='100' height='100' fill='white'/></mask></defs><line x1='10' y1='50' x2='90' y2='50' stroke='black' stroke-width='8' mask='url(#m)'/>"));
        yield return Doc("mask-zero-region-draws-directly", Std("<defs><mask id='m' x='0' y='0' width='0' height='0'><rect width='100' height='100' fill='black'/></mask></defs><rect width='100' height='100' fill='tomato' mask='url(#m)'/>"));
        yield return Doc("mask-dangling-and-wrong-kind-draw-normally", Std("<defs><rect id='r' width='5' height='5'/></defs><rect width='40' height='40' mask='url(#nothing)'/><rect x='50' width='40' height='40' mask='url(#r)' fill='red'/>"));
        yield return Doc("mask-self-reference-throws", Std("<defs><mask id='m'><rect width='100' height='100' fill='white' mask='url(#m)'/></mask></defs><rect width='100' height='100' fill='tomato' mask='url(#m)'/>"));
        yield return Doc("mask-content-with-clip-and-nested-mask", Std("<defs><clipPath id='c'><circle cx='50' cy='50' r='30'/></clipPath><mask id='inner'><rect width='100' height='50' fill='white'/></mask><mask id='m'><rect width='100' height='100' fill='white' clip-path='url(#c)' mask='url(#inner)'/></mask></defs><rect width='100' height='100' fill='tomato' mask='url(#m)'/>"));
        yield return Doc("mask-content-with-pattern-and-use", Std("<defs><pattern id='p' width='10' height='10' patternUnits='userSpaceOnUse'><rect width='5' height='5' fill='white'/></pattern><circle id='c' r='20' fill='white'/><mask id='m'><rect width='100' height='100' fill='url(#p)'/><use href='#c' x='50' y='50'/></mask></defs><rect width='100' height='100' fill='tomato' mask='url(#m)'/>"));
        yield return Doc("mask-from-style", Std("<defs><mask id='m'><circle cx='50' cy='50' r='30' fill='white'/></mask></defs><rect width='100' height='100' fill='tomato' style='mask: url(#m)'/>"));
        yield return Doc("mask-raster-large", Std("<defs><mask id='m'><circle cx='50' cy='50' r='30' fill='white'/></mask></defs><rect width='100' height='100' fill='tomato' mask='url(#m)'/>"), 400, 300);
        yield return Doc("mask-content-malformed-geometry-throws", Std("<defs><mask id='m'><rect x='oops' width='10' height='10'/></mask></defs><rect width='100' height='100' mask='url(#m)'/>"));
        yield return Doc("mask-hint-excluded", Std("<defs><mask id='m'><line x1='10' y1='50' x2='70' y2='50' stroke='white' stroke-width='2'/><polygon points='70,44 86,50 70,56' fill='white'/></mask></defs><rect width='100' height='100' mask='url(#m)'/>"));
    }

    /// <summary>Gets the marker documents.</summary>
    /// <returns>The documents.</returns>
    private static IEnumerable<ParityDocument> Markers()
    {
        const string Arrow = "<marker id='a' viewBox='0 0 10 10' refX='9' refY='5' markerWidth='6' markerHeight='6' orient='auto'><path d='M0 0 L10 5 L0 10 z' fill='crimson'/></marker>";
        yield return Doc("marker-end-orient-auto", Std($"<defs>{Arrow}</defs><line x1='10' y1='20' x2='80' y2='60' stroke='black' stroke-width='3' marker-end='url(#a)'/>"));
        yield return Doc("marker-start-mid-end", Std($"<defs>{Arrow}</defs><polyline points='10,80 30,20 60,70 90,15' fill='none' stroke='black' stroke-width='2' marker-start='url(#a)' marker-mid='url(#a)' marker-end='url(#a)'/>"));
        yield return Doc("marker-auto-start-reverse", Std("<defs><marker id='a' viewBox='0 0 10 10' refX='9' refY='5' markerWidth='6' markerHeight='6' orient='auto-start-reverse'><path d='M0 0 L10 5 L0 10 z'/></marker></defs><path d='M20 50 L80 50' stroke='black' stroke-width='3' marker-start='url(#a)' marker-end='url(#a)'/>"));
        yield return Doc("marker-closed-polygon-and-multiple-subpaths", Std($"<defs>{Arrow}</defs><polygon points='20,20 60,20 40,60' fill='none' stroke='black' marker-start='url(#a)' marker-mid='url(#a)' marker-end='url(#a)'/><path d='M10 70 L40 70 L40 90 M60 70 L90 70 L90 90 Z L60 90' fill='none' stroke='black' marker-start='url(#a)' marker-mid='url(#a)' marker-end='url(#a)'/>"));
        yield return Doc("marker-fixed-angle-and-absent-orient", Std("<defs><marker id='f' markerWidth='8' markerHeight='3' refX='0' refY='1.5' orient='45' markerUnits='userSpaceOnUse'><rect width='8' height='3' fill='navy'/></marker><marker id='n' markerWidth='8' markerHeight='3' refX='0' refY='1.5' markerUnits='userSpaceOnUse'><rect width='8' height='3' fill='green'/></marker></defs><line x1='10' y1='20' x2='80' y2='20' stroke='black' marker-end='url(#f)'/><line x1='10' y1='60' x2='80' y2='80' stroke='black' marker-end='url(#n)'/>"));
        foreach (var (label, orient) in new[]
        {
            ("deg", "90deg"), ("rad", "1.5rad"), ("grad", "100grad"), ("turn", "0.25turn"), ("upper-deg", "45DEG"), ("space-deg", "45 deg"),
            ("padded", "  30  "), ("exponent", "1e1"), ("signed", "+45"), ("leading-dot", ".5e2"), ("trailing-dot", "45."), ("negative", "-30"),
            ("upper-auto", "AUTO"), ("padded-auto", " auto "),
        })
        {
            yield return Doc("marker-orient-" + label, Std($"<defs><marker id='m' markerWidth='8' markerHeight='3' refX='0' refY='1.5' orient='{orient}' markerUnits='userSpaceOnUse'><rect width='8' height='3' fill='navy'/></marker></defs><line x1='10' y1='30' x2='80' y2='60' stroke='black' marker-start='url(#m)' marker-end='url(#m)'/>"));
        }

        yield return Doc("marker-orient-from-style-and-sheet", Std("<style>#a { orient: 90deg } marker { orient: auto }</style><defs><marker id='m' markerWidth='8' markerHeight='3' refX='0' refY='1.5' orient='90deg' style='orient: 45' markerUnits='userSpaceOnUse'><rect width='8' height='3' fill='navy'/></marker></defs><line x1='10' y1='30' x2='80' y2='60' stroke='black' marker-end='url(#m)'/>"));
        yield return Doc("marker-units-stroke-width-scales", Std($"<defs>{Arrow}</defs><path d='M10 20 H80' stroke='black' stroke-width='1' marker-end='url(#a)'/><path d='M10 50 H80' stroke='black' stroke-width='4' marker-end='url(#a)'/><path d='M10 80 H80' stroke='black' stroke-width='8' marker-end='url(#a)'/>"));
        yield return Doc("marker-units-user-space", Std("<defs><marker id='u' markerUnits='userSpaceOnUse' viewBox='0 0 10 10' refX='5' refY='5' markerWidth='12' markerHeight='12' orient='auto'><circle cx='5' cy='5' r='4' fill='teal'/></marker></defs><path d='M10 20 H80' stroke='black' stroke-width='8' marker-start='url(#u)' marker-end='url(#u)'/>"));
        yield return Doc("marker-no-stroke-width-skips-stroke-width-units", Std($"<defs>{Arrow}</defs><path d='M10 20 H80' stroke='black' stroke-width='0' marker-end='url(#a)'/><path d='M10 50 H80' stroke='black' stroke-width='1' marker-end='url(#a)'/>"));
        yield return Doc("marker-default-size-and-no-view-box", Std("<defs><marker id='d' refX='1' refY='1' orient='auto'><rect width='2' height='2' fill='navy'/></marker></defs><line x1='10' y1='20' x2='80' y2='60' stroke='black' stroke-width='4' marker-start='url(#d)' marker-end='url(#d)'/>"));
        yield return Doc("marker-view-box-default-fit", Std("<defs><marker id='v' viewBox='2 2 10 5' refX='7' refY='4' markerWidth='10' markerHeight='10' orient='auto'><rect x='2' y='2' width='10' height='5' fill='purple'/></marker></defs><line x1='10' y1='50' x2='80' y2='50' stroke='black' stroke-width='2' marker-end='url(#v)'/>"));
        yield return Doc("marker-view-box-explicit-aspect-ratio", Std("<defs><marker id='x' viewBox='2 2 10 5' refX='7' refY='4' markerWidth='10' markerHeight='10' orient='auto' preserveAspectRatio='xMinYMin slice'><rect x='2' y='2' width='10' height='5' fill='purple'/></marker><marker id='y' viewBox='2 2 10 5' refX='7' refY='4' markerWidth='10' markerHeight='10' orient='auto' preserveAspectRatio='xMidYMid meet'><rect x='2' y='2' width='10' height='5' fill='orange'/></marker><marker id='z' viewBox='2 2 10 5' refX='7' refY='4' markerWidth='10' markerHeight='10' orient='auto' preserveAspectRatio='none'><rect x='2' y='2' width='10' height='5' fill='green'/></marker></defs><line x1='10' y1='20' x2='80' y2='20' stroke='black' marker-end='url(#x)'/><line x1='10' y1='50' x2='80' y2='50' stroke='black' marker-end='url(#y)'/><line x1='10' y1='80' x2='80' y2='80' stroke='black' marker-end='url(#z)'/>"));
        yield return Doc("marker-overflow-hidden-clips", Std("<defs><marker id='h' markerWidth='4' markerHeight='4' refX='2' refY='2' markerUnits='userSpaceOnUse' orient='auto'><rect x='-4' y='-4' width='12' height='12' fill='crimson'/></marker></defs><line x1='20' y1='50' x2='80' y2='50' stroke='black' stroke-width='6' marker-start='url(#h)' marker-end='url(#h)'/>"));
        yield return Doc("marker-overflow-visible-auto-initial", Std("<defs><marker id='v' overflow='visible' markerWidth='4' markerHeight='4' refX='2' refY='2' markerUnits='userSpaceOnUse'><rect x='-4' y='-4' width='12' height='12' fill='crimson'/></marker><marker id='a' overflow='auto' markerWidth='4' markerHeight='4' refX='2' refY='2' markerUnits='userSpaceOnUse'><rect x='-4' y='-4' width='12' height='12' fill='navy'/></marker><marker id='i' style='overflow: initial' markerWidth='4' markerHeight='4' refX='2' refY='2' markerUnits='userSpaceOnUse'><rect x='-4' y='-4' width='12' height='12' fill='green'/></marker></defs><line x1='20' y1='20' x2='80' y2='20' stroke='black' marker-start='url(#v)' marker-end='url(#a)'/><line x1='20' y1='60' x2='80' y2='60' stroke='black' marker-end='url(#i)'/>"));
        yield return Doc("marker-overflow-scroll-clips", Std("<defs><marker id='s' overflow='scroll' markerWidth='4' markerHeight='4' refX='2' refY='2' markerUnits='userSpaceOnUse'><rect x='-4' y='-4' width='12' height='12' fill='crimson'/></marker></defs><line x1='20' y1='50' x2='80' y2='50' stroke='black' marker-end='url(#s)'/>"));
        yield return Doc("marker-clipped-partly-and-fully-off-the-surface", Std("<defs><marker id='h' markerWidth='8' markerHeight='8' refX='4' refY='4' markerUnits='userSpaceOnUse'><rect x='-2' y='-2' width='12' height='12' fill='crimson'/></marker></defs><line x1='-2' y1='20' x2='60' y2='20' stroke='black' marker-start='url(#h)'/><line x1='-60' y1='60' x2='-20' y2='60' stroke='black' marker-end='url(#h)'/><line x1='90' y1='90' x2='102' y2='90' stroke='black' marker-end='url(#h)'/>"));
        yield return Doc("marker-rotated-and-scaled-clipped", Std("<defs><marker id='h' markerWidth='6' markerHeight='3' refX='3' refY='1.5' orient='auto'><rect x='-3' y='-3' width='12' height='9' fill='crimson'/></marker></defs><g transform='rotate(20 50 50) scale(1.5 0.8)'><line x1='20' y1='50' x2='60' y2='50' stroke='black' stroke-width='4' marker-start='url(#h)' marker-end='url(#h)'/></g>"));
        yield return Doc("marker-content-fresh-cascade", Std("<defs><marker id='f' markerWidth='6' markerHeight='6' refX='3' refY='3' fill='orange'><rect width='6' height='6'/><circle cx='3' cy='3' r='1' fill='navy'/></marker></defs><g fill='red' stroke='lime' stroke-width='4'><line x1='10' y1='30' x2='80' y2='30' marker-end='url(#f)' stroke='black'/></g>"));
        yield return Doc("marker-own-opacity", Std("<defs><marker id='f' markerWidth='6' markerHeight='6' refX='3' refY='3' opacity='0.4'><rect width='6' height='6' fill='navy'/></marker></defs><line x1='10' y1='30' x2='80' y2='30' stroke='black' stroke-width='3' marker-end='url(#f)'/>"));
        yield return Doc("marker-content-effects-are-suppressed", Std("<defs><clipPath id='c'><rect width='1' height='1'/></clipPath><mask id='m'><rect width='1' height='1' fill='white'/></mask><marker id='e' markerWidth='6' markerHeight='6' refX='3' refY='3'><g clip-path='url(#c)'><rect width='6' height='6' fill='navy'/></g><rect width='3' height='3' fill='red' mask='url(#m)'/></marker></defs><line x1='10' y1='30' x2='80' y2='30' stroke='black' stroke-width='3' marker-end='url(#e)'/>"));
        yield return Doc("marker-cycle-throws", Std("<defs><marker id='m' markerWidth='6' markerHeight='6'><path d='M0 0 L5 5 L0 5' stroke='black' marker-end='url(#m)'/></marker></defs><path d='M10 10 L50 50' stroke='black' marker-end='url(#m)'/>"));
        yield return Doc("marker-on-rect-circle-and-dangling-are-ignored", Std($"<defs>{Arrow}<rect id='r' width='3' height='3'/></defs><rect x='10' y='10' width='30' height='30' marker-start='url(#a)' marker-end='url(#a)'/><circle cx='70' cy='30' r='15' marker-mid='url(#a)'/><line x1='10' y1='70' x2='80' y2='70' stroke='black' marker-end='url(#missing)' marker-start='url(#r)'/>"));
        yield return Doc("marker-from-style-and-sheet", Std("<style>.k { marker-end: url(#a) }</style><defs><marker id='a' viewBox='0 0 10 10' refX='9' refY='5' markerWidth='6' markerHeight='6' orient='auto'><path d='M0 0 L10 5 L0 10 z'/></marker></defs><line class='k' x1='10' y1='20' x2='80' y2='20' stroke='black'/><line x1='10' y1='60' x2='80' y2='60' stroke='black' style='marker-end: url(#a)'/>"));
        yield return Doc("marker-inherited-through-groups", Std("<defs><marker id='a' viewBox='0 0 10 10' refX='9' refY='5' markerWidth='6' markerHeight='6' orient='auto'><path d='M0 0 L10 5 L0 10 z'/></marker></defs><g marker-end='url(#a)'><g><line x1='10' y1='20' x2='80' y2='20' stroke='black'/><line x1='10' y1='50' x2='80' y2='50' stroke='black' marker-end='none'/></g></g>"));
        yield return Doc("marker-single-point-and-zero-length", Std("<defs><marker id='a' markerWidth='6' markerHeight='6'><rect width='6' height='6'/></marker></defs><path d='M10 10' stroke='black' marker-end='url(#a)'/><path d='M30 30 L30 30' stroke='black' marker-end='url(#a)'/><polygon points='60 60' marker-end='url(#a)'/>"));
        yield return Doc("marker-width-height-zero-and-percent", Std("<defs><marker id='z' markerWidth='0' markerHeight='5'><rect width='5' height='5'/></marker><marker id='p' markerWidth='10%' markerHeight='5%' refX='1%' refY='calc(1px + 1px)' markerUnits='userSpaceOnUse'><rect width='10' height='5' fill='navy'/></marker></defs><line x1='10' y1='20' x2='80' y2='20' stroke='black' marker-end='url(#z)'/><line x1='10' y1='60' x2='80' y2='60' stroke='black' marker-end='url(#p)'/>"));
        yield return Doc("marker-shared-by-many-shapes-and-use", Std("<defs><marker id='a' viewBox='0 0 10 10' refX='9' refY='5' markerWidth='6' markerHeight='6' orient='auto'><path d='M0 0 L10 5 L0 10 z'/></marker><path id='p' d='M5 5 L40 5' stroke='black' marker-end='url(#a)'/></defs><use href='#p' y='10'/><use href='#p' y='30' x='10'/><path d='M5 60 L40 60' stroke='black' marker-end='url(#a)'/><path d='M5 80 L40 80' stroke='black' marker-end='url(#a)'/>"));
        yield return Doc("marker-content-with-image-pattern-gradient", Std($"<defs><linearGradient id='g'><stop offset='0' stop-color='red'/><stop offset='1' stop-color='blue'/></linearGradient><pattern id='p' width='2' height='2' patternUnits='userSpaceOnUse'><rect width='1' height='1'/></pattern><marker id='k' markerWidth='12' markerHeight='12' refX='6' refY='6' markerUnits='userSpaceOnUse'><rect width='6' height='6' fill='url(#g)'/><rect x='6' width='6' height='6' fill='url(#p)'/><image href='{Png4}' y='6' width='6' height='6'/></marker></defs><line x1='10' y1='30' x2='80' y2='30' stroke='black' marker-start='url(#k)' marker-end='url(#k)'/>"));
        yield return Doc("marker-bounds-in-group-with-clip", Std("<defs><clipPath id='c'><rect x='0' y='0' width='100' height='100'/></clipPath><marker id='a' viewBox='0 0 10 10' refX='9' refY='5' markerWidth='6' markerHeight='6' orient='auto' overflow='visible'><path d='M0 0 L10 5 L0 10 z' fill='crimson'/></marker></defs><g clip-path='url(#c)' opacity='0.8'><line x1='10' y1='20' x2='90' y2='60' stroke='black' stroke-width='3' marker-start='url(#a)' marker-end='url(#a)'/><polyline points='10,80 40,90 70,70' fill='none' stroke='black' marker-mid='url(#a)'/></g>"));
        yield return Doc("marker-only-content-paints-in-clipped-group", Std("<defs><clipPath id='c'><circle cx='50' cy='50' r='30'/></clipPath><marker id='a' markerWidth='20' markerHeight='20' refX='10' refY='10' markerUnits='userSpaceOnUse' overflow='visible'><circle cx='10' cy='10' r='9' fill='crimson'/></marker></defs><g clip-path='url(#c)'><path d='M20 50 L80 50' stroke='none' marker-start='url(#a)' marker-end='url(#a)'/></g>"));
        yield return Doc("marker-group-with-mask-and-markers-on-transformed-path", Std("<defs><mask id='m'><rect width='100' height='100' fill='white'/></mask><marker id='a' viewBox='0 0 10 10' refX='5' refY='5' markerWidth='5' markerHeight='5' orient='auto' overflow='visible'><circle cx='5' cy='5' r='5' fill='green'/></marker></defs><g mask='url(#m)' transform='translate(10 10) scale(0.8)'><path d='M10 10 C 40 0 60 80 90 90' fill='none' stroke='black' stroke-width='3' marker-start='url(#a)' marker-mid='url(#a)' marker-end='url(#a)'/></g>"));
        yield return Doc("marker-hint-arrowhead-next-to-marked-start", Std("<defs><marker id='a' markerWidth='4' markerHeight='4' refX='2' refY='2'><circle cx='2' cy='2' r='1'/></marker></defs><line x1='10' y1='50' x2='70' y2='50' stroke='black' stroke-width='2' marker-start='url(#a)'/><polygon points='70,44 86,50 70,56' fill='black'/>"));
        yield return Doc("marker-hint-end-marked-suppresses-hint", Std("<defs><marker id='a' markerWidth='4' markerHeight='4' refX='2' refY='2'><circle cx='2' cy='2' r='1'/></marker></defs><line x1='10' y1='50' x2='70' y2='50' stroke='black' stroke-width='2' marker-end='url(#a)'/><polygon points='70,44 86,50 70,56' fill='black'/>"));
        yield return Doc("marker-hint-dangling-marker-does-not-count-as-marked", Std("<line x1='10' y1='50' x2='70' y2='50' stroke='black' stroke-width='2' marker-end='url(#nothing)'/><polygon points='70,44 86,50 70,56' fill='black'/>"));
        yield return Doc("marker-raster-large", Std($"<defs>{Arrow}</defs><polyline points='10,80 30,20 60,70 90,15' fill='none' stroke='black' stroke-width='2' marker-start='url(#a)' marker-mid='url(#a)' marker-end='url(#a)'/>"), 400, 300);
        yield return Doc("marker-malformed-content-throws", Std("<defs><marker id='a' markerWidth='6' markerHeight='6'><rect x='oops' width='1' height='1'/></marker></defs><line x1='10' y1='20' x2='80' y2='20' stroke='black' marker-end='url(#a)'/>"));
        yield return Doc("marker-malformed-content-unused-is-fine", Std("<defs><marker id='a' markerWidth='6' markerHeight='6'><rect x='oops' width='1' height='1'/></marker></defs><line x1='10' y1='20' x2='80' y2='20' stroke='black'/>"));
        yield return Doc("marker-huge-stroke-width-units-skipped", Std($"<defs>{Arrow}</defs><line x1='10' y1='20' x2='80' y2='20' stroke='none' stroke-width='999999' marker-end='url(#a)'/><line x1='10' y1='50' x2='80' y2='50' stroke='black' marker-end='url(#a)'/>"));
        yield return Doc("marker-stroke-width-beyond-the-bound-throws", Std($"<defs>{Arrow}</defs><line x1='10' y1='20' x2='80' y2='20' stroke='black' stroke-width='2000000' marker-end='url(#a)'/>"));
    }

    /// <summary>Gets the image documents.</summary>
    /// <returns>The documents.</returns>
    private static IEnumerable<ParityDocument> Images()
    {
        yield return Doc("image-png-meet", Std($"<image href='{Png4}' x='10' y='10' width='40' height='40'/>"));
        yield return Doc("image-png-placement-aspect-ratios", Std($"<image href='{Png84}' x='5' y='5' width='40' height='40'/><image href='{Png84}' x='55' y='5' width='40' height='40' preserveAspectRatio='xMinYMin slice'/><image href='{Png84}' x='5' y='55' width='40' height='40' preserveAspectRatio='none'/><image href='{Png84}' x='55' y='55' width='40' height='40' preserveAspectRatio='xMaxYMax meet'/>"));
        yield return Doc("image-bmp", Std($"<image href='{Bmp2}' width='50' height='50'/>"));
        yield return Doc("image-rotated-and-skewed", Std($"<image href='{Png4}' x='20' y='20' width='40' height='40' transform='rotate(25 40 40)'/><image href='{Png84}' x='50' y='60' width='40' height='30' transform='skewX(20)'/>"));
        yield return Doc("image-rendering-pixelated-and-smooth", Std($"<image href='{Png4}' width='45' height='45' image-rendering='pixelated'/><g image-rendering='crisp-edges'><image href='{Png4}' x='50' width='45' height='45'/></g><image href='{Png4}' y='50' width='45' height='45' image-rendering='auto'/><image href='{Png4}' x='50' y='50' width='45' height='45' style='image-rendering: optimizeSpeed'/>"));
        yield return Doc("image-opacity-and-group-opacity", Std($"<g opacity='0.5'><image href='{Png4}' width='60' height='60' opacity='0.5'/></g><rect x='40' y='40' width='50' height='50' fill='navy'/>"));
        yield return Doc("image-with-clip-and-mask", Std($"<defs><clipPath id='c'><circle cx='25' cy='25' r='20'/></clipPath><mask id='m'><rect width='100' height='100' fill='white' fill-opacity='0.6'/></mask></defs><image href='{Png4}' width='50' height='50' clip-path='url(#c)'/><image href='{Png4}' x='50' y='50' width='50' height='50' mask='url(#m)'/>"));
        yield return Doc("image-without-size-or-with-bad-size-draws-nothing", Std($"<image href='{Png4}'/><image href='{Png4}' width='0' height='10'/><image href='{Png4}' width='10' height='-5'/><image href='{Png4}' width='10'/>"));
        yield return Doc("image-percent-geometry", Std($"<image href='{Png4}' x='10%' y='20%' width='50%' height='40%'/>"));
        yield return Doc("image-xlink-href-and-uppercase-scheme", Std($"<image xlink:href='{Png4}' width='20' height='20'/><image href='{Png4.Replace("data:image/png", "DATA:IMAGE/PNG")}' x='30' width='20' height='20'/>"));
        yield return Doc("image-data-not-base64-and-bad-base64-and-unsupported-types", Std("<image href='data:image/png,abc' width='10' height='10'/><image href='data:image/png;base64,!!!not-base-64' width='10' height='10'/><image href='data:image/svg+xml;base64,PHN2Zy8+' width='10' height='10'/><image href='data:image/jp2;base64,AAAA' width='10' height='10'/><image href='data:image/png;base64,AAAA' width='10' height='10'/><image href='data:text/plain;base64,AAAA' width='10' height='10'/>"));
        yield return Doc("image-whitespace-around-data-uri-is-not-decoded", Std($"<image href=' {Png4}' x='0' y='0' width='30' height='30'/><image href='{Png4} ' x='35' y='0' width='30' height='30'/><image href='\n{Png4}' x='0' y='35' width='30' height='30'/><image xlink:href='  {Png4}' x='35' y='35' width='30' height='30'/><image href='\t{Png4}\t' x='70' y='0' width='25' height='25'/><image href='{Png4}' x='70' y='35' width='25' height='25'/>"));
        yield return Doc("image-whitespace-around-reference-reaches-the-resolver", Std("<image href=' tall.png ' x='5' y='5' width='40' height='40'/><image href='\twide.png\n' x='55' y='5' width='40' height='40'/><image href='   ' x='5' y='55' width='20' height='20'/><image href=' #r ' x='30' y='55' width='20' height='20'/><rect id='r' width='3' height='3'/>"), resolver: true);
        yield return Doc("image-href-spelling-precedence", Std($"<image href='' xlink:href='{Png4}' width='20' height='20'/><image href='{Png4}' xlink:href='tall.png' x='30' width='20' height='20'/><image href=' ' xlink:href='{Png4}' y='30' width='20' height='20'/>"), resolver: true);
        yield return Doc("image-fragment-empty-and-external-without-resolver", Std("<image href='#r' width='10' height='10'/><image href='' width='10' height='10'/><image width='10' height='10'/><image href='pic.png' width='10' height='10'/><image href='https://example.com/a.png' width='10' height='10'/><rect id='r' width='3' height='3'/>"));
        yield return Doc("image-resolver-pictures", Std("<image href='tall.png' x='5' y='5' width='40' height='40'/><image href='wide.png' x='55' y='5' width='40' height='40'/><image href='exact.png' x='5' y='55' width='40' height='40'/><image href='none.png' x='55' y='55' width='40' height='40'/><image href='unknown.png' width='5' height='5'/>"), resolver: true);
        yield return Doc("image-resolver-request-sizes-under-transforms", Std("<g transform='scale(2 1)'><image href='exact.png' width='20' height='10'/></g><g transform='rotate(30)'><image href='exact.png' x='30' y='10' width='30' height='20'/></g><g transform='skewX(30)'><image href='exact.png' x='10' y='60' width='30' height='20'/></g>"), resolver: true);
        yield return Doc("image-resolver-oversized-result-is-charged", Std("<image href='huge.png' width='10' height='10'/><image href='huge.png' x='20' width='30' height='30'/>"), resolver: true);
        yield return Doc("image-resolver-not-asked-for-unpainted-images", Std("<image href='exact.png' width='0' height='10'/><image href='exact.png' width='10' height='10' transform='scale(0)'/><defs><mask id='m' x='0' y='0' width='0' height='0'><rect width='1' height='1'/></mask></defs><image href='exact.png' width='10' height='10' mask='url(#m)'/>"), resolver: true);
        yield return Doc("image-resolver-in-use-fan-out", Std("<defs><image id='i' href='exact.png' width='5' height='5'/></defs>" + string.Concat(Enumerable.Range(0, 30).Select(i => $"<use href='#i' x='{(i % 6) * 15}' y='{(i / 6) * 15}'/>"))), resolver: true);
        yield return Doc("image-resolver-budget-declines-tolerantly", Std("<defs><image id='i' href='exact.png' width='5' height='5'/></defs>" + string.Concat(Enumerable.Range(0, 600).Select(i => $"<use href='#i' x='{i % 20 * 5}' y='{i / 20 * 3}'/>"))), resolver: true);
        yield return Doc("image-resolver-in-pattern-and-marker", Std("<defs><pattern id='p' width='20' height='20' patternUnits='userSpaceOnUse'><image href='exact.png' width='20' height='20'/></pattern><marker id='k' markerWidth='8' markerHeight='8' refX='4' refY='4' markerUnits='userSpaceOnUse'><image href='tall.png' width='8' height='8'/></marker></defs><rect width='60' height='60' fill='url(#p)'/><line x1='10' y1='80' x2='80' y2='80' stroke='black' marker-end='url(#k)'/>"), resolver: true);
        yield return Doc("image-in-clipped-group-adds-no-bounds", Std($"<defs><clipPath id='c'><circle cx='50' cy='50' r='30'/></clipPath></defs><g clip-path='url(#c)'><image href='{Png4}' width='100' height='100'/></g><g clip-path='url(#c)' transform='translate(0 5)'><rect width='10' height='10'/><image href='{Png4}' x='20' y='20' width='60' height='60'/></g>"));
        yield return Doc("image-in-use-and-symbol", Std($"<defs><image id='i' href='{Png4}' width='30' height='30'/><symbol id='s' viewBox='0 0 10 10'><image href='{Png4}' width='10' height='10'/></symbol></defs><use href='#i' x='5' y='5'/><use href='#s' x='50' y='50' width='40' height='40'/>"));
        yield return Doc("image-malformed-geometry-throws", Std($"<image href='{Png4}' x='oops' width='10' height='10'/>"));
        yield return Doc("image-raster-large", Std($"<image href='{Png84}' x='10' y='10' width='80' height='60'/>"), 400, 300);
        yield return Doc("image-view-box-scaled-root-and-transform-nesting", $"<svg {Ns} viewBox='0 0 20 20' width='20' height='20'><g transform='translate(2 2) scale(0.5)'><image href='{Png4}' width='30' height='30'/></g></svg>");
        yield return Doc("image-hint-not-applicable", Std($"<image href='{Png4}' width='20' height='20'/><line x1='10' y1='50' x2='70' y2='50' stroke='black' stroke-width='2'/><polygon points='70,44 86,50 70,56' fill='black'/>"));
    }

    /// <summary>Gets the nested <c>svg</c> documents; the element renderer does not draw a nested <c>svg</c>.</summary>
    /// <returns>The documents.</returns>
    private static IEnumerable<ParityDocument> NestedSvgs()
    {
        yield return Doc("nested-svg-is-skipped", Std("<rect width='20' height='20' fill='navy'/><svg x='30' y='30' width='50' height='50' viewBox='0 0 10 10'><rect width='100' height='100' fill='red'/></svg><circle cx='80' cy='20' r='10' fill='green'/>"));
        yield return Doc("nested-svg-referenced-by-use-draws-the-target", Std("<svg id='n' x='40' y='40' width='20' height='20'><rect id='r' width='100' height='100' fill='red'/></svg><use href='#r' x='10' y='10'/><use href='#n'/>"));
        yield return Doc("nested-svg-with-own-style-and-transform-is-never-read", Std("<svg stroke-width='1000000000' transform='translate(5 5)' width='50' height='50' fill='red'><rect width='100' height='100'/></svg><rect x='60' width='30' height='30'/>"));
        yield return Doc("nested-svg-in-group-with-clip", Std("<defs><clipPath id='c'><rect width='50' height='50'/></clipPath></defs><g clip-path='url(#c)'><svg width='100' height='100'><rect width='100' height='100' fill='red'/></svg><rect width='30' height='30' fill='navy'/></g>"));
        yield return Doc("nested-svg-with-markers-and-pattern-content", Std("<svg width='100' height='100'><defs><pattern id='p' width='10' height='10' patternUnits='userSpaceOnUse'><rect width='5' height='5'/></pattern></defs><rect width='100' height='100' fill='url(#p)'/></svg><use href='#p'/><rect x='50' y='50' width='40' height='40' fill='url(#p)'/>"));
        yield return Doc("nested-svg-counts-toward-element-budget-only-once", Std("<svg><svg><svg><rect width='10' height='10'/></svg></svg></svg><rect x='20' width='10' height='10'/>"));
    }

    /// <summary>Gets the documents that exercise group and <c>use</c> effects.</summary>
    /// <returns>The documents.</returns>
    private static IEnumerable<ParityDocument> GroupEffects()
    {
        yield return Doc("group-effects-nested-depth-and-transform-chain", Std("<defs><clipPath id='c'><rect width='80' height='80'/></clipPath></defs>" + string.Concat(Enumerable.Range(0, 12).Select(i => $"<g clip-path='url(#c)' transform='translate({i % 3} 1)' opacity='0.95'>")) + "<rect width='60' height='60' fill='tomato'/>" + string.Concat(Enumerable.Repeat("</g>", 12))));
        yield return Doc("group-effects-use-chain-with-clip-and-opacity", Std("<defs><clipPath id='c'><circle cx='25' cy='25' r='22'/></clipPath><g id='a' clip-path='url(#c)' opacity='0.8'><rect width='50' height='50' fill='tomato'/></g><use id='b' href='#a' x='10' y='10' clip-path='url(#c)'/></defs><use href='#b' transform='translate(20 20)'/>"));
        yield return Doc("group-effects-empty-group-bounds-fall-back-to-direct", Std("<defs><clipPath id='c'><rect width='10' height='10'/></clipPath><mask id='m'><rect width='100' height='100' fill='white'/></mask></defs><g clip-path='url(#c)' mask='url(#m)'><g></g><use href='#nothing'/><defs><rect width='5' height='5'/></defs></g><rect x='30' width='10' height='10'/>"));
        yield return Doc("group-effects-box-with-no-area-is-not-drawn", Std("<defs><mask id='m'><rect width='100' height='100' fill='white'/></mask><clipPath id='c' clipPathUnits='objectBoundingBox'><rect width='1' height='1'/></clipPath></defs><g mask='url(#m)'><line x1='10' y1='50' x2='90' y2='50' stroke='black' stroke-width='5'/></g><g clip-path='url(#c)'><path d='M10 70 H90' stroke='black' stroke-width='5'/></g><rect width='5' height='5'/>"));
        yield return Doc("group-effects-with-unusable-mask-region-draws-children-directly", Std("<defs><mask id='m' maskUnits='userSpaceOnUse' x='0' y='0' width='-5' height='10'><rect width='100' height='100' fill='black'/></mask></defs><g mask='url(#m)'><rect width='40' height='40' fill='tomato'/></g>"));
        yield return Doc("group-effects-switch-and-symbol-use", Std("<defs><clipPath id='c'><rect width='30' height='30'/></clipPath><symbol id='s' viewBox='0 0 10 10' clip-path='url(#c)'><rect width='10' height='10' fill='navy'/></symbol></defs><switch clip-path='url(#c)'><foreignObject width='10' height='10'/><rect width='60' height='60' fill='tomato'/></switch><use href='#s' x='50' y='50' width='40' height='40'/>"));
        yield return Doc("group-effects-pre-pass-measures-shape-stroke-and-transforms", Std("<defs><clipPath id='c'><rect width='100' height='100'/></clipPath></defs><g clip-path='url(#c)'><g transform='rotate(30 50 50)'><circle cx='50' cy='50' r='20' stroke='tomato' stroke-width='12' fill='none'/><polyline points='10,10 50,10' stroke='black' stroke-width='4'/><path d='M60 60 q10 10 20 0' stroke='navy' stroke-width='3' fill='none'/></g></g>"));
        yield return Doc("group-effects-pre-pass-faults-in-shapes-throw", Std("<defs><clipPath id='c'><rect width='1' height='1'/></clipPath></defs><g clip-path='url(#c)'><rect x='oops' width='10' height='10'/></g>"));
        yield return Doc("group-effects-pre-pass-non-finite-transform-skips", Std("<defs><clipPath id='c'><rect width='100' height='100'/></clipPath></defs><g clip-path='url(#c)'><g transform='scale(1e6)'><g transform='scale(1e6)'><g transform='scale(1e6)'><g transform='scale(1e6)'><g transform='scale(1e6)'><g transform='scale(1e6)'><g transform='scale(1e6)'><g transform='scale(1e6)'><g transform='scale(1e6)'><rect width='1' height='1'/></g></g></g></g></g></g></g></g></g><rect width='20' height='20' fill='tomato'/></g>"));
        yield return Doc("group-effects-hints-inside-clipped-group", Std("<defs><clipPath id='c'><rect width='100' height='100'/></clipPath></defs><g clip-path='url(#c)'><line x1='10' y1='50' x2='70' y2='50' stroke='black' stroke-width='2'/><polygon points='70,44 86,50 70,56' fill='black'/></g>"));
        yield return Doc("group-effects-fallback-pixel-region-too-large", Std("<defs><mask id='m'><rect width='100' height='100' fill='white'/></mask></defs><g mask='url(#m)' transform='scale(100000)'><rect x='0' y='0' width='1' height='1' fill='tomato'/></g>"));
    }

    /// <summary>Gets the documents that exceed a budget or a depth limit, which both paths must report the same way.</summary>
    /// <returns>The documents.</returns>
    private static IEnumerable<ParityDocument> Budgets()
    {
        // 95 nested clipped groups around a path of 25,000 characters: every level's pre-pass charges the text again
        var path = "M0 0" + string.Concat(Enumerable.Repeat(" L1 1", 5000));
        var nested = new StringBuilder("<defs><clipPath id='c'><rect width='100' height='100'/></clipPath></defs>");
        for (var i = 0; i < 90; i++)
        {
            nested.Append("<g clip-path='url(#c)'>");
        }

        nested.Append($"<path d='{path}' fill='none' stroke='black'/>");
        for (var i = 0; i < 90; i++)
        {
            nested.Append("</g>");
        }

        yield return Doc("budget-pre-pass-geometry-work-exceeded-throws", Std(nested.ToString()));

        // The same nesting around blank path data: nothing is drawn, yet each level charges the length of the text
        var blank = new StringBuilder("<defs><clipPath id='c'><rect width='100' height='100'/></clipPath></defs>");
        blank.Append(string.Concat(Enumerable.Repeat("<g clip-path='url(#c)'>", 90)));
        blank.Append($"<path d='{new string(' ', 25_000)}' fill='none' stroke='black'/>");
        blank.Append(string.Concat(Enumerable.Repeat("</g>", 90)));
        yield return Doc("budget-pre-pass-blank-path-data-throws", Std(blank.ToString()));

        // The same nesting around a small shape stays well inside every budget
        var small = new StringBuilder("<defs><clipPath id='c'><rect width='100' height='100'/></clipPath></defs>");
        small.Append(string.Concat(Enumerable.Repeat("<g clip-path='url(#c)'>", 60)));
        small.Append("<rect width='50' height='50' fill='tomato'/>");
        small.Append(string.Concat(Enumerable.Repeat("</g>", 60)));
        yield return Doc("budget-deep-clip-nesting-within-limits", Std(small.ToString()));

        // A chain of 110 masks, each used by the content of the one before: the walk of mask content is deeper than the
        // element depth limit although the document itself is flat
        var chain = new StringBuilder();
        for (var i = 0; i < 110; i++)
        {
            chain.Append(i < 109
                ? $"<mask id='m{i}'><rect width='100' height='100' fill='white' mask='url(#m{i + 1})'/></mask>"
                : $"<mask id='m{i}'><rect width='100' height='100' fill='white'/></mask>");
        }

        yield return Doc("budget-element-depth-through-mask-chain-throws", Std($"<defs>{chain}</defs><rect width='100' height='100' fill='tomato' mask='url(#m0)'/>"));

        // Eight clipped uses of a line magnified by 20 each need an offscreen region of about 6.5 million pixels, so the
        // shared effects budget declines the later ones tolerantly
        yield return Doc(
            "budget-effects-work-declines-tolerantly",
            Std("<defs><clipPath id='c'><rect width='100' height='100'/></clipPath><line id='r' x2='100' y2='100' stroke='red'/></defs>" +
                string.Concat(Enumerable.Repeat("<use href='#r' clip-path='url(#c)' transform='scale(20)'/>", 8))));

        // A pattern stroke on the same magnified line allocates a region and a tile each time it is painted
        yield return Doc(
            "budget-pattern-work-declines-tolerantly",
            Std("<defs><pattern id='p' width='50' height='50' patternUnits='userSpaceOnUse'><rect width='25' height='25'/></pattern><line id='r' x2='100' y2='100' stroke='url(#p)' stroke-width='4'/></defs>" +
                string.Concat(Enumerable.Repeat("<use href='#r' transform='scale(20)'/>", 14))));

        // Too many rendered elements through a fan-out of uses of a clipped group
        yield return Doc(
            "budget-total-elements-through-clipped-fan-out-throws",
            Std("<defs><clipPath id='c'><rect width='100' height='100'/></clipPath><g id='leaf'>" + string.Concat(Enumerable.Repeat("<rect width='1' height='1'/>", 300)) + "</g><g id='mid' clip-path='url(#c)'>" +
                string.Concat(Enumerable.Repeat("<use href='#leaf'/>", 400)) + "</g></defs><use href='#mid'/>"));

        // A use cycle through an effect
        yield return Doc("budget-use-cycle-through-clipped-group-throws", Std("<defs><clipPath id='c'><rect width='100' height='100'/></clipPath></defs><g id='a' clip-path='url(#c)'><use href='#a'/></g>"));
    }
}
