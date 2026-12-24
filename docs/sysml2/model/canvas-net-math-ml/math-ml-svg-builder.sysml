package CanvasNetMathMl_MathMlSvgBuilder {
    private import SoftwareItemMetadata::*;
    private import CanvasNetMathMl_MathMlMathBox::*;
    private import CanvasNetMathMl_MathMlMathFont::*;
    private import CanvasNetMathMl_MathMlPainter::*;

    part def MathMlSvgBuilder {
        doc /* The internal static MathMlSvgBuilder of CanvasNetMathMl: the producer of the typed SVG document of a laid-out equation, the first producer of the public SVG document model of the Svg package. It reads the paint plan of MathMlPainter (the items of the visible boxes in the order of the backgrounds, glyphs, rules, and borders, after the glyph limit is checked) and the same placement, and builds an SvgDocument of the picture size (width, height, and a matching view box, with the text alternative as the title): the background of the call as the first rectangle; each glyph of a character (the layout records its code point, and the bundled math font with its fallback chain must resolve that character to the very glyph) as an SvgText at the pen position with the bundled Noto Sans Math family first, the font size, weight 400, normal style, and fill, a character outside the Basic Multilingual Plane as one surrogate pair; every other glyph (a size variant, a piece of an assembled fence, brace, integral, or radical, the missing-glyph box) as an SvgPath of its outline under the glyph transform of the painter; and each rule, background, and side of a border as an SvgRect at the device rectangle of the painter. Styles are interned per document. Stateless and thread-safe; the entry points are MathMlDocument.RenderSvg (the same pipeline, frame, and fit as Render) and the public record MathMlSvgPicture (MathMlSvgPicture.cs: the document, the size, and the baseline row of the picture) that writes the document with SvgDocument.ToSvgString. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/DemaConsulting.CanvasNet.MathMl/MathMlSvgBuilder.cs");
            testFiles = (
                "test/DemaConsulting.CanvasNet.MathMl.Tests/MathMlSvgBuilderTests.cs",
                "test/DemaConsulting.CanvasNet.MathMl.Tests/MathMlSvgParityTests.cs"
            );
            designFiles = ("docs/design/canvas-net-math-ml/math-ml-svg-builder.md");
            verificationFiles = ("docs/verification/canvas-net-math-ml/math-ml-svg-builder.md");
            requirementFiles = ("docs/reqstream/canvas-net-math-ml/math-ml-svg-builder.yaml");
        }

        // The builder draws the plan of the painter, the items of the boxes, and proves a glyph is text through the math font
        dependency usesPainter from MathMlSvgBuilder to MathMlPainter;
        dependency usesMathBox from MathMlSvgBuilder to MathMlMathBox;
        dependency usesMathFont from MathMlSvgBuilder to MathMlMathFont;

        // The document it builds and the text it writes are the public document model of the Svg package (public API)
        dependency usesSvgDocumentModel from MathMlSvgBuilder to CanvasNetSvg_SvgDocumentModel::SvgDocumentModel;
        dependency usesSvgStyleModel from MathMlSvgBuilder to CanvasNetSvg_SvgStyleModel::SvgStyleModel;

        // Colors come from the core canvas, and the outline of a glyph is a core path
        dependency usesCanvas from MathMlSvgBuilder to CanvasNet_CanvasSubsystem::Canvas;
        dependency usesGeometry from MathMlSvgBuilder to CanvasNet_GeometrySubsystem::Geometry;
    }
}
