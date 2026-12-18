namespace DemaConsulting.CanvasNet.Svg.Tests.Serialization;

/// <summary>
///     The inline documents of the typed-model round-trip corpus, each exercising one family of elements. They
///     complement the fixture files so that every element and attribute the model carries is loaded, written,
///     and loaded again by at least one test.
/// </summary>
internal static class SvgModelCorpus
{
    /// <summary>Gets the inline documents by name.</summary>
    public static IReadOnlyDictionary<string, string> Documents { get; } = new Dictionary<string, string>
    {
        ["shapes"] =
            """
            <svg xmlns="http://www.w3.org/2000/svg" width="200mm" height="100" viewBox="0 0 200 100" preserveAspectRatio="xMinYMax slice">
              <rect id="r" x="1.5" y="2" width="30" height="20" rx="3" ry="4" fill="#ff0000" stroke="blue" stroke-width="2"/>
              <rect x="1em" width="calc(10px + 5%)" height="10"/>
              <circle cx="50" cy="50" r="10" fill-opacity="0.5" opacity="50%"/>
              <ellipse cx="80" cy="50" rx="10" ry="5" fill="rgb(1,2,3)"/>
              <line x1="0" y1="0" x2="100" y2="100" stroke="black" stroke-dasharray="4 2" stroke-dashoffset="1" stroke-linecap="round" stroke-linejoin="bevel" stroke-miterlimit="2"/>
              <polyline points="0,0 10,10 20,0" fill="none" stroke="green"/>
              <polygon points="0 0 10 0 10 10 5 15" fill="url(#g) yellow" fill-rule="evenodd"/>
              <path d="M10 10 h 20 v 20 H 10 z m 5 5 l 3 3 c 1 1 2 2 3 3 s 4 4 5 5 q 1 2 3 4 t 5 5 a 5 5 0 1 1 10 10 A 5 5 30 0 0 1 1 L 2 2 Z M 50 50 L 60 60"/>
              <path d="M0 0 a3 3 0 1010 10"/>
            </svg>
            """,
        ["structure"] =
            """
            <svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" viewBox="0 0 100 100" width="100" height="100">
              <title>Document title</title>
              <desc>Document description</desc>
              <defs>
                <symbol id="s" viewBox="0 0 10 10" preserveAspectRatio="none" width="10" height="10"><rect width="10" height="10"/></symbol>
                <g id="proto"><circle r="3"/></g>
              </defs>
              <g id="outer" class="a b" transform="translate(10 20) rotate(30) scale(2)" xml:space="preserve" fill="red" opacity="0.5">
                <use xlink:href="#proto" x="5" y="6"/>
                <use href="#s" width="20" height="20"/>
                <a href="http://example.com"><rect width="5" height="5"/></a>
                <svg x="10" y="10" width="30" height="30" viewBox="0 0 10 10"><rect width="4" height="4"/></svg>
              </g>
              <g transform="matrix(1 2 3 4 5 6)" requiredFeatures="f" requiredExtensions="e" systemLanguage="en"><rect width="1" height="1"/></g>
              <g transform="scale(2 3)"/>
              <g transform="skewX(10) skewY(5) translate(1)"/>
              <switch><rect width="1" height="1" systemLanguage="en"/><g/></switch>
            </svg>
            """,
        ["text"] =
            """
            <svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" width="100" height="100">
              <defs><path id="curve" d="M0 50 C 30 0 70 100 100 50"/></defs>
              <text x="10 20" y="30" dx="1" dy="2 3" rotate="5 10" textLength="50" font-family="Open Sans, serif" font-size="12px" font-weight="bold" font-style="italic" text-anchor="middle" letter-spacing="normal" baseline-shift="sub">Hello <tspan x="5" fill="red" font-size="larger">  big  </tspan> world<textPath xlink:href="#curve" startOffset="10%">along</textPath></text>
              <text xml:space="preserve">  spaced   out  </text>
              <text>one <![CDATA[two & <three>]]></text>
            </svg>
            """,
        ["paint"] =
            """
            <svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" width="100" height="100">
              <defs>
                <linearGradient id="base" x1="0" y1="0" x2="1" y2="1" gradientUnits="objectBoundingBox" spreadMethod="reflect" gradientTransform="rotate(45)">
                  <stop offset="0" stop-color="red"/><stop offset="50%" stop-color="#00ff0080" stop-opacity="0.5"/><stop offset="1" style="stop-color: blue"/>
                </linearGradient>
                <radialGradient id="derived" xlink:href="#base" cx="0.5" cy="0.5" r="0.5" fx="0.4" fy="0.4" fr="0.1"/>
                <pattern id="p" x="0" y="0" width="10" height="10" patternUnits="userSpaceOnUse" patternContentUnits="objectBoundingBox" patternTransform="scale(2)" viewBox="0 0 5 5" preserveAspectRatio="xMidYMid meet" href="#p2"><rect width="5" height="5"/></pattern>
                <pattern id="p2" width="1" height="1"/>
                <clipPath id="c" clipPathUnits="objectBoundingBox"><rect width="1" height="1"/><circle r="1"/></clipPath>
                <mask id="m" maskUnits="userSpaceOnUse" maskContentUnits="objectBoundingBox" x="0" y="0" width="100" height="100"><rect width="1" height="1" fill="white"/></mask>
                <marker id="mk" markerWidth="5" markerHeight="5" refX="2" refY="2" markerUnits="userSpaceOnUse" orient="auto-start-reverse" viewBox="0 0 4 4" overflow="visible"><path d="M0 0 L4 2 L0 4 z"/></marker>
                <marker id="mk2" orient="45"/>
              </defs>
              <rect width="50" height="50" fill="url(#derived)" stroke="url('#base') none" clip-path="url(#c)" mask="url(#m)" filter="url(#f)" marker-start="url(#mk)" marker-mid="url(#mk)" marker-end="url(#mk2)"/>
              <rect width="10" height="10" fill="inherit" stroke="initial" opacity="unset" clip-path="none" filter="none"/>
            </svg>
            """,
        ["css"] =
            """
            <svg xmlns="http://www.w3.org/2000/svg" width="100" height="100">
              <style type="text/css">
                rect { fill: red }
                .a, #special { fill: green; stroke: black }
                g > rect.a { stroke-width: 3 !important }
                g rect { opacity: 0.25 }
                @media print { rect { fill: blue } }
                rect:hover { fill: pink }
              </style>
              <g><rect class="a" width="10" height="10"/><rect id="special" width="5" height="5" fill="yellow" style="stroke: purple; stroke-width: 1"/></g>
              <rect width="2" height="2"/>
            </svg>
            """,
        ["filters"] =
            """
            <svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" width="100" height="100">
              <defs>
                <filter id="f" filterUnits="userSpaceOnUse" primitiveUnits="objectBoundingBox" x="-10" y="-10" width="120" height="120">
                  <feFlood flood-color="red" flood-opacity="0.5" result="flood" x="0" y="0" width="50" height="50"/>
                  <feGaussianBlur in="SourceAlpha" stdDeviation="2 3" result="blur"/>
                  <feOffset in="blur" dx="2" dy="3" result="off"/>
                  <feComposite in="off" in2="flood" operator="arithmetic" k1="1" k2="2" k3="3" k4="4"/>
                  <feComposite in="off" in2="SourceGraphic" operator="xor"/>
                  <feMerge><feMergeNode in="off"/><feMergeNode in="SourceGraphic"/></feMerge>
                  <feBlend in="off" in2="blur" mode="color-dodge"/>
                  <feColorMatrix type="hueRotate" values="90"/>
                  <feColorMatrix values="1 0 0 0 0  0 1 0 0 0  0 0 1 0 0  0 0 0 1 0"/>
                  <feComponentTransfer><feFuncR type="table" tableValues="0 1"/><feFuncG type="linear" slope="2" intercept="0.1"/><feFuncB type="gamma" amplitude="2" exponent="3" offset="0.5"/><feFuncA type="discrete" tableValues="0 0.5 1"/></feComponentTransfer>
                  <feMorphology operator="dilate" radius="1 2"/>
                  <feConvolveMatrix order="3 3" kernelMatrix="0 1 0 1 -4 1 0 1 0" divisor="2" bias="0.1" targetX="1" targetY="1" edgeMode="wrap" preserveAlpha="true"/>
                  <feDisplacementMap in2="blur" scale="5" xChannelSelector="R" yChannelSelector="G"/>
                  <feTile in="flood"/>
                  <feDropShadow dx="1" dy="1" stdDeviation="3" flood-color="blue"/>
                  <feImage xlink:href="data:image/png;base64,AAAA" preserveAspectRatio="none"/>
                  <feDiffuseLighting surfaceScale="2" diffuseConstant="1.5" lighting-color="#ff8000"><feDistantLight azimuth="45" elevation="60"/></feDiffuseLighting>
                  <feSpecularLighting specularConstant="2" specularExponent="10"><fePointLight x="1" y="2" z="3"/></feSpecularLighting>
                  <feSpecularLighting><feSpotLight x="1" y="2" z="3" pointsAtX="4" pointsAtY="5" pointsAtZ="6" specularExponent="2" limitingConeAngle="30"/></feSpecularLighting>
                  <feTurbulence baseFrequency="0.05 0.1" numOctaves="3" seed="7" stitchTiles="stitch" type="fractalNoise"/>
                </filter>
              </defs>
              <rect width="10" height="10" filter="url(#f)"/>
            </svg>
            """,
        ["image-and-bindings"] =
            """
            <svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" xmlns:cn="https://demaconsulting.com/canvasnet" width="100" height="100">
              <image id="img" x="1" y="2" width="30" height="40" preserveAspectRatio="xMaxYMax slice" xlink:href="data:image/png;base64,iVBORw0KGgo="/>
              <image href="picture.png" width="10" height="10" opacity="0.5"/>
              <line x1="0" y1="0" x2="1" y2="1" cn:x1y1="#img node:a" cn:x2y2="#img node:b"/>
              <circle r="2" cn:center="#img node:c"/>
              <text cn:xy="#img node:d">label</text>
            </svg>
            """,
    };
}
