namespace DemaConsulting.CanvasNet.Svg.Tests.ModelRenderer;

/// <summary>
///     The focused documents of the parity corpus for filters and position bindings: every primitive, the filter region and
///     the primitive units, the chaining of inputs and named results, the primitive subregions, filters on every kind of
///     element, the budgets, and the bindings that write the position of a labeled point into an element. Each document
///     is compared with the pixels, the work counters, and the reports of the element renderer.
/// </summary>
internal static class SvgParityFilterCorpus
{
    /// <summary>The SVG namespace declaration every inline document carries.</summary>
    private const string Ns = "xmlns='http://www.w3.org/2000/svg'";

    /// <summary>A 4 by 4 PNG with four colored quadrants and a transparent last pixel.</summary>
    private const string Png4 = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAQAAAAECAYAAACp8Z5+AAAAHUlEQVR42mP4z8DwH4SRIJoAlA8EDGCMIgDkMAAAXh4g4JEMckAAAAAASUVORK5CYII=";

    /// <summary>The shapes every primitive document filters: a stroked rectangle and a circle with some transparency.</summary>
    private const string Shapes = "<rect x='15' y='15' width='45' height='35' fill='red' stroke='blue' stroke-width='6'/><circle cx='62' cy='62' r='22' fill='lime' fill-opacity='0.6'/>";

    /// <summary>Wraps a body in the standard 100 by 100 root.</summary>
    /// <param name="body">The markup inside the root.</param>
    /// <returns>The document text.</returns>
    private static string Std(string body) => $"<svg {Ns} xmlns:xlink='http://www.w3.org/1999/xlink' viewBox='0 0 100 100' width='100' height='100'>{body}</svg>";

    /// <summary>Builds a document that filters a group of shapes with the given filter attributes and content.</summary>
    /// <param name="filterAttributes">The attributes of the <c>filter</c>.</param>
    /// <param name="primitives">The primitives.</param>
    /// <param name="content">The filtered content; the standard shapes by default.</param>
    /// <returns>The document text.</returns>
    private static string Filtered(string filterAttributes, string primitives, string content = Shapes) =>
        Std($"<defs><filter id='f' {filterAttributes}>{primitives}</filter></defs><g filter='url(#f)'>{content}</g>");

    /// <summary>Creates a document of the filter family.</summary>
    /// <param name="name">The name.</param>
    /// <param name="svg">The text.</param>
    /// <param name="width">The raster width.</param>
    /// <param name="height">The raster height.</param>
    /// <param name="resolver">Whether the document is rendered with the resolver of the harness.</param>
    /// <returns>The document.</returns>
    private static ParityDocument Doc(string name, string svg, int width = 128, int height = 128, bool resolver = false) =>
        new("filter:" + name, svg, width, height, resolver);

    /// <summary>Gets every document of this corpus.</summary>
    /// <returns>The documents in a stable order.</returns>
    public static IEnumerable<ParityDocument> Documents() =>
        Primitives().Concat(Lighting()).Concat(Regions()).Concat(Chains()).Concat(Elements()).Concat(Budgets()).Concat(Bindings());

    /// <summary>Gets the documents of every primitive.</summary>
    /// <returns>The documents.</returns>
    private static IEnumerable<ParityDocument> Primitives()
    {
        yield return Doc("blur", Filtered(string.Empty, "<feGaussianBlur stdDeviation='3'/>"));
        yield return Doc("blur-two-values", Filtered(string.Empty, "<feGaussianBlur stdDeviation='4 1'/>"));
        yield return Doc("blur-zero-is-a-copy", Filtered(string.Empty, "<feGaussianBlur stdDeviation='0'/>"));
        yield return Doc("blur-scaled-by-transform", Std("<defs><filter id='f'><feGaussianBlur stdDeviation='2'/></filter></defs><g transform='scale(1.5 0.7)' filter='url(#f)'><rect x='10' y='20' width='40' height='40'/></g>"));
        yield return Doc("offset", Filtered(string.Empty, "<feOffset dx='7' dy='-5'/>"));
        yield return Doc("offset-fraction-rounds", Filtered(string.Empty, "<feOffset dx='2.5' dy='3.49'/>"));
        yield return Doc("flood", Filtered(string.Empty, "<feFlood flood-color='#ff8000' flood-opacity='0.5'/>"));
        yield return Doc("flood-defaults", Filtered(string.Empty, "<feFlood/>"));
        yield return Doc("flood-percent-opacity", Filtered(string.Empty, "<feFlood flood-color='teal' flood-opacity='40%'/>"));
        yield return Doc("composite-over-in-out-atop-xor", Filtered(string.Empty, "<feFlood flood-color='yellow' result='y'/><feComposite in='y' in2='SourceGraphic' operator='in' result='a'/><feOffset in='a' dx='3' dy='3' result='o'/><feComposite in='SourceGraphic' in2='o' operator='xor'/>"));
        yield return Doc("composite-operators-each", Std("<defs><filter id='o'><feFlood flood-color='yellow' result='y'/><feComposite in='y' in2='SourceGraphic' operator='over'/></filter><filter id='i'><feFlood flood-color='yellow' result='y'/><feComposite in='y' in2='SourceGraphic' operator='in'/></filter><filter id='u'><feFlood flood-color='yellow' result='y'/><feComposite in='y' in2='SourceGraphic' operator='out'/></filter><filter id='a'><feFlood flood-color='yellow' result='y'/><feComposite in='y' in2='SourceGraphic' operator='atop'/></filter></defs><g filter='url(#o)'><circle cx='25' cy='25' r='15'/></g><g filter='url(#i)'><circle cx='75' cy='25' r='15'/></g><g filter='url(#u)'><circle cx='25' cy='75' r='15'/></g><g filter='url(#a)'><circle cx='75' cy='75' r='15'/></g>"));
        yield return Doc("composite-arithmetic", Filtered(string.Empty, "<feFlood flood-color='blue' flood-opacity='0.5' result='b'/><feComposite in='SourceGraphic' in2='b' operator='arithmetic' k1='0.2' k2='0.8' k3='0.5' k4='0.05'/>"));
        yield return Doc("merge", Filtered(string.Empty, "<feOffset dx='6' dy='6' result='s'/><feFlood flood-color='black' flood-opacity='0.4' result='k'/><feMerge><feMergeNode in='s'/><feMergeNode in='SourceGraphic'/></feMerge>"));
        yield return Doc("merge-empty", Filtered(string.Empty, "<feMerge/>"));
        yield return Doc("blend-modes", Std("<defs><filter id='m'><feFlood flood-color='#3050ff' result='b'/><feBlend in='SourceGraphic' in2='b' mode='multiply'/></filter><filter id='s'><feFlood flood-color='#3050ff' result='b'/><feBlend in='SourceGraphic' in2='b' mode='screen'/></filter><filter id='d'><feFlood flood-color='#3050ff' result='b'/><feBlend in='SourceGraphic' in2='b' mode='difference'/></filter><filter id='h'><feFlood flood-color='#3050ff' result='b'/><feBlend in='SourceGraphic' in2='b' mode='hue'/></filter></defs><g filter='url(#m)'><circle cx='25' cy='25' r='15' fill='orange'/></g><g filter='url(#s)'><circle cx='75' cy='25' r='15' fill='orange'/></g><g filter='url(#d)'><circle cx='25' cy='75' r='15' fill='orange'/></g><g filter='url(#h)'><circle cx='75' cy='75' r='15' fill='orange'/></g>"));
        yield return Doc("blend-more-modes", Std("<defs><filter id='a'><feFlood flood-color='#808080' result='b'/><feBlend in='SourceGraphic' in2='b' mode='overlay'/></filter><filter id='b'><feFlood flood-color='#808080' result='b'/><feBlend in='SourceGraphic' in2='b' mode='color-dodge'/></filter><filter id='c'><feFlood flood-color='#808080' result='b'/><feBlend in='SourceGraphic' in2='b' mode='soft-light'/></filter><filter id='d'><feFlood flood-color='#808080' result='b'/><feBlend in='SourceGraphic' in2='b' mode='luminosity'/></filter></defs><g filter='url(#a)'><circle cx='25' cy='25' r='15' fill='orange'/></g><g filter='url(#b)'><circle cx='75' cy='25' r='15' fill='orange'/></g><g filter='url(#c)'><circle cx='25' cy='75' r='15' fill='orange'/></g><g filter='url(#d)'><circle cx='75' cy='75' r='15' fill='orange'/></g>"));
        yield return Doc("color-matrix-matrix", Filtered(string.Empty, "<feColorMatrix type='matrix' values='0 1 0 0 0  0 0 1 0 0  1 0 0 0 0  0 0 0 1 0'/>"));
        yield return Doc("color-matrix-saturate-hue-luminance", Std("<defs><filter id='s'><feColorMatrix type='saturate' values='0.2'/></filter><filter id='h'><feColorMatrix type='hueRotate' values='90'/></filter><filter id='l'><feColorMatrix type='luminanceToAlpha'/></filter></defs><g filter='url(#s)'><circle cx='20' cy='30' r='15' fill='red'/></g><g filter='url(#h)'><circle cx='55' cy='30' r='15' fill='red'/></g><g filter='url(#l)'><circle cx='20' cy='70' r='15' fill='red'/></g>"));
        yield return Doc("color-matrix-wrong-count-is-a-copy", Filtered(string.Empty, "<feColorMatrix values='1 0 0'/>"));
        yield return Doc("color-matrix-default-identity", Filtered(string.Empty, "<feColorMatrix/>"));
        yield return Doc("component-transfer", Filtered(string.Empty, "<feComponentTransfer><feFuncR type='linear' slope='0.5' intercept='0.2'/><feFuncG type='gamma' amplitude='1' exponent='2' offset='0'/><feFuncB type='table' tableValues='1 0.5 0'/><feFuncA type='discrete' tableValues='0 1'/></feComponentTransfer>"));
        yield return Doc("component-transfer-identity-and-last-wins", Filtered(string.Empty, "<feComponentTransfer><feFuncR type='linear' slope='0'/><feFuncR type='identity'/></feComponentTransfer>"));
        yield return Doc("morphology", Std("<defs><filter id='e'><feMorphology operator='erode' radius='2'/></filter><filter id='d'><feMorphology operator='dilate' radius='3 1'/></filter></defs><g filter='url(#e)'><rect x='10' y='10' width='35' height='35'/></g><g filter='url(#d)'><rect x='55' y='55' width='25' height='25'/></g>"));
        yield return Doc("morphology-zero-radius", Filtered(string.Empty, "<feMorphology radius='0'/>"));
        yield return Doc("morphology-radius-too-large-throws", Filtered(string.Empty, "<feMorphology radius='100000'/>"));
        yield return Doc("convolve-sharpen", Filtered(string.Empty, "<feConvolveMatrix order='3' kernelMatrix='0 -1 0 -1 5 -1 0 -1 0'/>"));
        yield return Doc("convolve-edge-modes-and-target", Std("<defs><filter id='w'><feConvolveMatrix order='3' kernelMatrix='1 1 1 1 1 1 1 1 1' edgeMode='wrap'/></filter><filter id='n'><feConvolveMatrix order='3 3' kernelMatrix='0 0 0 0 1 0 0 0 0' edgeMode='none' targetX='0' targetY='2' bias='0.1' divisor='1'/></filter><filter id='p'><feConvolveMatrix order='3' kernelMatrix='1 2 1 2 4 2 1 2 1' preserveAlpha='true'/></filter></defs><g filter='url(#w)'><rect x='5' y='5' width='30' height='30'/></g><g filter='url(#n)'><rect x='55' y='5' width='30' height='30'/></g><g filter='url(#p)'><rect x='5' y='55' width='30' height='30' fill='orange' opacity='0.7'/></g>"));
        yield return Doc("convolve-wrong-kernel-count-is-a-copy", Filtered(string.Empty, "<feConvolveMatrix order='3' kernelMatrix='1 2 3'/>"));
        yield return Doc("convolve-order-invalid-throws", Filtered(string.Empty, "<feConvolveMatrix order='0' kernelMatrix='1'/>"));
        yield return Doc("convolve-order-too-large-throws", Filtered(string.Empty, "<feConvolveMatrix order='1000' kernelMatrix='1'/>"));
        yield return Doc("displacement-map", Filtered(string.Empty, "<feTurbulence type='turbulence' baseFrequency='0.05' numOctaves='2' result='n'/><feDisplacementMap in='SourceGraphic' in2='n' scale='12' xChannelSelector='R' yChannelSelector='G'/>"));
        yield return Doc("displacement-map-default-selector", Filtered(string.Empty, "<feFlood flood-color='#c0a0ff' result='m'/><feDisplacementMap in='SourceGraphic' in2='m' scale='20'/>"));
        yield return Doc("tile", Filtered(string.Empty, "<feOffset dx='0' dy='0' x='10' y='10' width='20' height='20' result='t'/><feTile in='t'/>", "<rect x='10' y='10' width='10' height='10' fill='red'/><rect x='20' y='20' width='10' height='10' fill='blue'/>"));
        yield return Doc("drop-shadow", Filtered(string.Empty, "<feDropShadow dx='4' dy='4' stdDeviation='2' flood-color='navy' flood-opacity='0.6'/>"));
        yield return Doc("drop-shadow-defaults", Filtered(string.Empty, "<feDropShadow/>"));
        yield return Doc("turbulence", Filtered(string.Empty, "<feTurbulence baseFrequency='0.04' numOctaves='3' seed='7'/>"));
        yield return Doc("turbulence-fractal-noise-two-frequencies", Filtered(string.Empty, "<feTurbulence type='fractalNoise' baseFrequency='0.02 0.08' numOctaves='2' seed='3'/>"));
        yield return Doc("turbulence-octaves-too-many-throws", Filtered(string.Empty, "<feTurbulence baseFrequency='0.04' numOctaves='5000'/>"));
        yield return Doc("image-data-uri", Filtered(string.Empty, $"<feImage href='{Png4}' x='10' y='10' width='40' height='40'/>"));
        yield return Doc("image-data-uri-aspect-ratio", Filtered(string.Empty, $"<feImage href='{Png4}' x='10' y='10' width='60' height='30' preserveAspectRatio='xMinYMin slice'/>"));
        yield return Doc("image-fragment", Std("<defs><filter id='f'><feImage href='#src'/></filter><g id='src'><circle cx='30' cy='30' r='20' fill='purple'/></g></defs><rect x='10' y='10' width='80' height='80' filter='url(#f)'/>"));
        yield return Doc("image-dangling-is-transparent", Filtered(string.Empty, "<feImage href='#missing'/>"));
        yield return Doc("image-without-href", Filtered(string.Empty, "<feImage/>"));
    }

    /// <summary>Gets the documents of the lighting primitives.</summary>
    /// <returns>The documents.</returns>
    private static IEnumerable<ParityDocument> Lighting()
    {
        const string Bump = "<circle cx='50' cy='50' r='30' fill='white'/>";
        yield return Doc("diffuse-distant", Filtered(string.Empty, "<feDiffuseLighting surfaceScale='4' diffuseConstant='1.2' lighting-color='#ffd0a0'><feDistantLight azimuth='45' elevation='50'/></feDiffuseLighting>", Bump));
        yield return Doc("diffuse-point", Filtered(string.Empty, "<feDiffuseLighting surfaceScale='5'><fePointLight x='30' y='30' z='40'/></feDiffuseLighting>", Bump));
        yield return Doc("diffuse-spot-cone", Filtered(string.Empty, "<feDiffuseLighting surfaceScale='3'><feSpotLight x='20' y='20' z='60' pointsAtX='50' pointsAtY='50' pointsAtZ='0' specularExponent='2' limitingConeAngle='40'/></feDiffuseLighting>", Bump));
        yield return Doc("specular-distant", Filtered(string.Empty, "<feSpecularLighting surfaceScale='4' specularConstant='1.1' specularExponent='12' lighting-color='white'><feDistantLight azimuth='225' elevation='45'/></feSpecularLighting><feComposite in2='SourceGraphic' operator='in'/>", Bump));
        yield return Doc("specular-point-and-spot", Std("<defs><filter id='p'><feSpecularLighting specularExponent='8' surfaceScale='4'><fePointLight x='20' y='20' z='30'/></feSpecularLighting></filter><filter id='s'><feSpecularLighting specularExponent='8' surfaceScale='4'><feSpotLight x='60' y='60' z='50' pointsAtX='75' pointsAtY='75' limitingConeAngle='30'/></feSpecularLighting></filter></defs><g filter='url(#p)'><circle cx='25' cy='25' r='20'/></g><g filter='url(#s)'><circle cx='75' cy='75' r='20'/></g>"));
        yield return Doc("lighting-without-a-light", Filtered(string.Empty, "<feDiffuseLighting/>", Bump));
        yield return Doc("lighting-primitive-units-bbox", Filtered("primitiveUnits='objectBoundingBox'", "<feDiffuseLighting surfaceScale='2'><fePointLight x='0.3' y='0.3' z='0.4'/></feDiffuseLighting>", Bump));
    }

    /// <summary>Gets the documents of the filter region and the units.</summary>
    /// <returns>The documents.</returns>
    private static IEnumerable<ParityDocument> Regions()
    {
        yield return Doc("region-default-is-120-percent", Filtered(string.Empty, "<feFlood flood-color='green' flood-opacity='0.4'/>"));
        yield return Doc("region-bbox-fractions", Filtered("x='0' y='0' width='1' height='0.5'", "<feFlood flood-color='green' flood-opacity='0.4'/>"));
        yield return Doc("region-bbox-percent-and-bad-value", Filtered("x='-20%' y='5px' width='150%' height='abc'", "<feFlood flood-color='green' flood-opacity='0.4'/>"));
        yield return Doc("region-user-space", Filtered("filterUnits='userSpaceOnUse' x='5' y='5' width='60' height='40'", "<feFlood flood-color='green' flood-opacity='0.4'/>"));
        yield return Doc("region-user-space-defaults-use-viewport", Filtered("filterUnits='userSpaceOnUse'", "<feFlood flood-color='green' flood-opacity='0.4'/>"));
        yield return Doc("region-user-space-units-and-percent", Filtered("filterUnits='userSpaceOnUse' x='10%' y='1mm' width='50%' height='3em'", "<feFlood flood-color='green' flood-opacity='0.4'/>"));
        yield return Doc("region-clips-the-blur", Filtered("x='0.2' y='0.2' width='0.5' height='0.5'", "<feGaussianBlur stdDeviation='6'/>"));
        yield return Doc("region-zero-width-is-not-applied", Filtered("width='0'", "<feFlood flood-color='green'/>"));
        yield return Doc("region-negative-height", Filtered("height='-1'", "<feFlood flood-color='green'/>"));
        yield return Doc("region-bbox-on-empty-box-draws-nothing", Std("<defs><filter id='f'><feFlood flood-color='green'/></filter></defs><line x1='10' y1='50' x2='90' y2='50' stroke='black' filter='url(#f)'/><rect x='10' y='10' width='20' height='20'/>"));
        yield return Doc("region-user-space-on-empty-box", Std("<defs><filter id='f' filterUnits='userSpaceOnUse' x='0' y='0' width='100' height='100'><feFlood flood-color='green' flood-opacity='0.3'/></filter></defs><line x1='10' y1='50' x2='90' y2='50' stroke='black' filter='url(#f)'/>"));
        yield return Doc("region-huge-falls-back-to-unfiltered", Filtered("x='-1000000' width='3000000'", "<feFlood flood-color='green'/>"));
        yield return Doc("region-under-rotation", Std("<defs><filter id='f'><feGaussianBlur stdDeviation='2'/></filter></defs><g transform='rotate(30 50 50)' filter='url(#f)'><rect x='25' y='35' width='50' height='30' fill='red'/></g>"));
        yield return Doc("primitive-units-bbox", Filtered("primitiveUnits='objectBoundingBox'", "<feGaussianBlur stdDeviation='0.05'/><feOffset dx='0.1' dy='0.05'/>"));
        yield return Doc("primitive-units-bbox-subregion", Filtered("primitiveUnits='objectBoundingBox'", "<feFlood x='0.1' y='0.1' width='0.5' height='0.4' flood-color='orange'/>"));
        yield return Doc("primitive-subregion-user-space", Filtered(string.Empty, "<feFlood x='20' y='20' width='30' height='30' flood-color='orange'/>"));
        yield return Doc("primitive-subregion-percent-and-units", Filtered(string.Empty, "<feFlood x='10%' y='1mm' width='40%' height='2em' flood-color='orange'/>"));
        yield return Doc("primitive-subregion-partial-defaults", Filtered(string.Empty, "<feFlood width='30' flood-color='orange'/>"));
        yield return Doc("primitive-subregion-empty", Filtered(string.Empty, "<feFlood width='0' flood-color='orange'/><feMerge><feMergeNode in='SourceGraphic'/></feMerge>"));
        yield return Doc("primitive-subregion-inherited-by-next", Filtered(string.Empty, "<feFlood x='20' y='20' width='40' height='40' flood-color='orange' result='o'/><feOffset in='o' dx='10' dy='10'/>"));
    }

    /// <summary>Gets the documents of input chaining.</summary>
    /// <returns>The documents.</returns>
    private static IEnumerable<ParityDocument> Chains()
    {
        yield return Doc("chain-previous-result", Filtered(string.Empty, "<feGaussianBlur stdDeviation='2'/><feOffset dx='5' dy='5'/><feColorMatrix type='saturate' values='0.3'/>"));
        yield return Doc("chain-named-results", Filtered(string.Empty, "<feGaussianBlur stdDeviation='3' result='b'/><feOffset in='SourceAlpha' dx='5' dy='5' result='o'/><feMerge><feMergeNode in='o'/><feMergeNode in='b'/><feMergeNode in='SourceGraphic'/></feMerge>"));
        yield return Doc("chain-source-alpha", Filtered(string.Empty, "<feGaussianBlur in='SourceAlpha' stdDeviation='3'/>"));
        yield return Doc("chain-unknown-input-is-source-graphic", Filtered(string.Empty, "<feOffset in='nothing' dx='4' dy='4'/>"));
        yield return Doc("chain-result-reused-name-last-wins", Filtered(string.Empty, "<feFlood flood-color='red' result='r'/><feFlood flood-color='blue' result='r'/><feComposite in='r' in2='SourceGraphic' operator='in'/>"));
        yield return Doc("chain-source-graphic-name-is-not-a-result", Filtered(string.Empty, "<feFlood flood-color='red' result='SourceGraphic'/><feOffset in='SourceGraphic' dx='3'/>"));
        yield return Doc("chain-empty-filter-is-not-applied", Filtered(string.Empty, string.Empty));
        yield return Doc("chain-many-primitives", Filtered(string.Empty, "<feGaussianBlur stdDeviation='1' result='a'/><feOffset in='a' dx='2' result='b'/><feGaussianBlur in='b' stdDeviation='1' result='c'/><feOffset in='c' dy='2' result='d'/><feMerge><feMergeNode in='d'/><feMergeNode in='SourceGraphic'/></feMerge>"));
    }

    /// <summary>Gets the documents of filters on each kind of element.</summary>
    /// <returns>The documents.</returns>
    private static IEnumerable<ParityDocument> Elements()
    {
        const string Blur = "<defs><filter id='f'><feGaussianBlur stdDeviation='2'/></filter></defs>";
        yield return Doc("on-rect", Std($"{Blur}<rect x='20' y='20' width='50' height='50' fill='red' stroke='black' stroke-width='6' filter='url(#f)'/>"));
        yield return Doc("on-circle-opacity", Std($"{Blur}<circle cx='50' cy='50' r='30' fill='red' opacity='0.5' filter='url(#f)'/>"));
        yield return Doc("on-line-and-path-with-markers", Std($"{Blur}<defs><marker id='m' markerWidth='6' markerHeight='6' refX='3' refY='3'><circle cx='3' cy='3' r='3' fill='red'/></marker></defs><path d='M10 20 L 80 20 L 80 70' stroke='black' fill='none' stroke-width='3' marker-end='url(#m)' filter='url(#f)'/>"));
        yield return Doc("on-polygon-and-polyline", Std($"{Blur}<polygon points='10,10 50,10 30,50' fill='green' filter='url(#f)'/><polyline points='60,60 90,60 75,90' fill='none' stroke='blue' stroke-width='4' filter='url(#f)'/>"));
        yield return Doc("on-use", Std($"{Blur}<defs><rect id='r' width='30' height='30' fill='red'/></defs><use href='#r' x='20' y='20' filter='url(#f)'/>"));
        yield return Doc("on-use-of-symbol", Std($"{Blur}<defs><symbol id='s' viewBox='0 0 10 10' width='40' height='40'><circle cx='5' cy='5' r='4' fill='purple'/></symbol></defs><use href='#s' x='10' y='10' filter='url(#f)'/>"));
        yield return Doc("on-nested-groups", Std($"{Blur}<g filter='url(#f)'><g filter='url(#f)'><rect x='20' y='20' width='30' height='30'/></g><circle cx='70' cy='70' r='10'/></g>"));
        yield return Doc("on-switch", Std($"{Blur}<switch filter='url(#f)'><rect width='30' height='30' x='20' y='20'/><circle r='10'/></switch>"));
        yield return Doc("on-image", Std($"{Blur}<image href='tall.png' x='10' y='10' width='60' height='60' filter='url(#f)'/>"), resolver: true);
        yield return Doc("on-image-data-uri", Std($"{Blur}<image href='{Png4}' x='10' y='10' width='60' height='60' filter='url(#f)'/>"));
        yield return Doc("filter-with-clip-and-mask", Std($"{Blur}<defs><clipPath id='c'><circle cx='40' cy='40' r='25'/></clipPath><mask id='m'><rect width='100' height='100' fill='white'/><circle cx='40' cy='40' r='10' fill='black'/></mask></defs><rect x='15' y='15' width='60' height='60' fill='red' clip-path='url(#c)' mask='url(#m)' filter='url(#f)'/>"));
        yield return Doc("filter-in-mask-content", Std($"{Blur}<defs><mask id='m'><circle cx='50' cy='50' r='25' fill='white' filter='url(#f)'/></mask></defs><rect width='100' height='100' fill='blue' mask='url(#m)'/>"));
        yield return Doc("filter-in-pattern-tile", Std($"{Blur}<defs><pattern id='p' width='20' height='20' patternUnits='userSpaceOnUse'><circle cx='10' cy='10' r='6' fill='red' filter='url(#f)'/></pattern></defs><rect width='100' height='100' fill='url(#p)'/>"));
        yield return Doc("filter-in-marker-content-has-no-effect", Std($"{Blur}<defs><marker id='m' markerWidth='8' markerHeight='8' refX='4' refY='4'><circle cx='4' cy='4' r='3' fill='red' filter='url(#f)'/></marker></defs><path d='M10 20 L 80 20' stroke='black' marker-end='url(#m)'/>"));
        yield return Doc("filter-on-clip-child-has-no-effect", Std($"{Blur}<defs><clipPath id='c'><circle cx='50' cy='50' r='30' filter='url(#f)'/></clipPath></defs><rect width='100' height='100' clip-path='url(#c)'/>"));
        yield return Doc("filter-via-style", Std("<style>.f { filter: url(#f) }</style><defs><filter id='f'><feOffset dx='5' dy='5'/></filter></defs><rect class='f' x='20' y='20' width='30' height='30' fill='red'/>"));
        yield return Doc("filter-reference-forms", Std($"{Blur}<rect x='5' y='5' width='20' height='20' filter='url(#missing)'/><rect x='30' y='5' width='20' height='20' filter='none'/><rect x='55' y='5' width='20' height='20' filter='url(#f)'/><circle id='notfilter' r='1'/><rect x='5' y='40' width='20' height='20' filter='url(#notfilter)'/>"));
        yield return Doc("filter-region-grows-the-parent-buffer", Std("<defs><filter id='f' x='-1' y='-1' width='3' height='3'><feGaussianBlur stdDeviation='4'/></filter><clipPath id='c'><rect width='100' height='100'/></clipPath></defs><g clip-path='url(#c)'><circle cx='50' cy='50' r='6' fill='red' filter='url(#f)'/></g>"));
        yield return Doc("filtered-child-inside-filtered-group", Std("<defs><filter id='a' x='-0.5' y='-0.5' width='2' height='2'><feGaussianBlur stdDeviation='3'/></filter><filter id='b'><feOffset dx='6' dy='6'/></filter></defs><g filter='url(#b)'><circle cx='40' cy='40' r='8' fill='red' filter='url(#a)'/></g>"));
        yield return Doc("filter-uses-inherited-font-for-units", Std("<defs><filter id='f' filterUnits='userSpaceOnUse' x='1em' y='1em' width='6em' height='6em'><feFlood flood-color='green' flood-opacity='0.4'/></filter></defs><g font-size='10'><rect width='100' height='100' filter='url(#f)'/></g>"));
    }

    /// <summary>Gets the documents of the budgets and limits.</summary>
    /// <returns>The documents.</returns>
    private static IEnumerable<ParityDocument> Budgets()
    {
        yield return Doc("budget-too-many-primitives-not-applied", Filtered(string.Empty, string.Concat(Enumerable.Repeat("<feOffset dx='1'/>", 600))));
        yield return Doc("budget-primitives-work-exceeded", Filtered(string.Empty, string.Concat(Enumerable.Repeat("<feOffset dx='1'/>", 120)), "<rect width='100' height='100'/>"), 4000, 4000);
        yield return Doc("budget-many-filtered-elements", Std("<defs><filter id='f'><feGaussianBlur stdDeviation='1'/></filter></defs>" + string.Concat(Enumerable.Range(0, 60).Select(i => $"<rect x='{i % 10 * 10}' y='{i / 10 * 10}' width='8' height='8' filter='url(#f)'/>"))), 1200, 1200);
        yield return Doc("budget-source-alpha-and-subregions", Filtered(string.Empty, "<feOffset in='SourceAlpha' dx='2' x='10' width='60' result='a'/><feOffset in='a' dx='2' y='10' height='60'/>"));
        yield return Doc("budget-feimage-reference-charges-region", Std("<defs><filter id='f'><feImage href='#s'/><feImage href='#s' x='10' width='40'/></filter><circle id='s' cx='30' cy='30' r='20'/></defs><rect width='90' height='90' filter='url(#f)'/>"));
        yield return Doc("budget-feimage-reference-cycle-depth", Std("<defs><filter id='f'><feImage href='#r'/></filter><rect id='r' width='50' height='50' filter='url(#f)'/></defs><use href='#r'/>"));
    }

    /// <summary>Gets the documents of position bindings.</summary>
    /// <returns>The documents.</returns>
    private static IEnumerable<ParityDocument> Bindings()
    {
        const string Cn = "xmlns:cn='https://demaconsulting.com/canvasnet'";
        string Doc2(string body) => $"<svg {Ns} {Cn} viewBox='0 0 100 100' width='100' height='100'>{body}</svg>";
        ParityDocument B(string name, string body) => new("binding:" + name, Doc2(body), 128, 128, true);
        const string Img = "<image id='img' href='exact.png' x='10' y='20' width='40' height='20'/>";
        yield return B("line-both-ends", $"{Img}<line cn:x1y1='#img node:a' cn:x2y2='#img node:b' x1='0' y1='0' x2='1' y2='1' stroke='black' stroke-width='3'/>");
        yield return B("circle-center", $"{Img}<circle cn:center='#img node:a' cx='1' cy='1' r='5' fill='red'/>");
        yield return B("ellipse-center", $"{Img}<ellipse cn:center='#img node:b' rx='6' ry='3' fill='blue'/>");
        yield return B("text-xy", $"{Img}<text cn:xy='#img node:a' x='1' y='1' font-size='8'>Here</text>");
        yield return B("transformed-element-and-image", $"<g transform='translate(5 5) scale(1.5)'>{Img}<circle cn:center='#img node:a' r='4' fill='green'/></g>");
        yield return B("transformed-element-only", $"{Img}<g transform='rotate(20 50 50)'><circle cn:center='#img node:a' r='4' fill='green'/></g>");
        yield return B("two-selectors-one-image", $"{Img}<circle cn:center='#img node:a' r='3'/><circle cn:center='#img node:b' r='3' fill='red'/>");
        yield return B("unmatched-selector", $"{Img}<circle cn:center='#img node:zzz' cx='30' cy='30' r='5'/>");
        yield return B("ambiguous-selector", $"{Img}<circle cn:center='#img node:dup' cx='30' cy='30' r='5'/>");
        yield return B("selector-without-pixel", $"{Img}<circle cn:center='#img node:blank' cx='30' cy='30' r='5'/>");
        yield return B("malformed-values", $"{Img}<circle cn:center='img node:a' cx='30' cy='30' r='5'/><circle cn:center='#img' cx='40' cy='30' r='5'/><circle cn:center='#' cx='50' cy='30' r='5'/>");
        yield return B("image-missing-or-wrong-element", $"{Img}<circle id='c' r='1'/><circle cn:center='#nothing node:a' cx='30' cy='30' r='5'/><circle cn:center='#c node:a' cx='40' cy='30' r='5'/>");
        yield return B("wrong-attribute-for-element", $"{Img}<rect cn:xy='#img node:a' width='5' height='5'/><line cn:center='#img node:a' x1='0' y1='0' x2='9' y2='9' stroke='black'/>");
        yield return B("unknown-binding-attribute", $"{Img}<circle cn:foo='#img node:a' cx='30' cy='30' r='5'/>");
        yield return B("element-inside-defs-is-unsupported", $"{Img}<defs><circle id='d' cn:center='#img node:a' r='5'/></defs><use href='#d'/>");
        yield return B("element-referenced-by-use", $"{Img}<circle id='d' cn:center='#img node:a' r='5'/><use href='#d' x='10'/>");
        yield return B("text-with-coordinate-list-is-unsupported", $"{Img}<text cn:xy='#img node:a' x='1 2' y='5' font-size='8'>List</text>");
        yield return B("image-data-uri-is-unsupported", $"<image id='img' href='{Png4}' width='20' height='20'/><circle cn:center='#img node:a' cx='30' cy='30' r='5'/>");
        yield return B("image-not-painted", "<image id='img' href='exact.png' width='0' height='20'/><circle cn:center='#img node:a' cx='30' cy='30' r='5'/>");
        yield return B("image-with-filter-region-and-binding", $"<defs><filter id='f'><feOffset dx='2'/></filter></defs><image id='img' href='exact.png' x='10' y='20' width='40' height='20' filter='url(#f)'/><circle cn:center='#img node:a' r='4' fill='red'/>");
        yield return B("image-resolver-returns-nothing", "<image id='img' href='none.png' x='10' y='20' width='40' height='20'/><circle cn:center='#img node:a' cx='30' cy='30' r='5'/>");
        yield return B("binding-on-root-and-group", $"{Img}<g cn:center='#img node:a'><circle cx='3' cy='3' r='2'/></g>");
        yield return B("binding-prefix-other-than-cn", "<defs/>" + "<image id='img' href='exact.png' x='10' y='20' width='40' height='20'/><circle xmlns:q='https://demaconsulting.com/canvasnet' q:center='#img node:a' r='4'/>");
        yield return B("bound-circle-with-filter", $"<defs><filter id='f'><feGaussianBlur stdDeviation='2'/></filter></defs>{Img}<circle cn:center='#img node:a' r='6' fill='red' filter='url(#f)'/>");
        yield return B("elements-before-the-binding-count-in-the-index", $"<title>t</title><desc>d</desc><defs/><g/>{Img}<circle cn:center='#img node:a' r='4'/>");
    }
}
