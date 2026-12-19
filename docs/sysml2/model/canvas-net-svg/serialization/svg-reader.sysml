package CanvasNetSvg_SvgReader {
    private import SoftwareItemMetadata::*;

    part def SvgReader {
        doc /* Loads an SVG document from a stream or a string into the typed model in two phases: a hardened SafeXml reader (no DTD, no external resolution, a character cap) streams into a flat arena of raw elements while the deterministic load budgets are charged (elements, depth, attribute and text size, geometry work), then a binder produces typed nodes with the cascade resolved and the style interned. The value parsers read numbers, lengths, lists, transforms, view boxes, colors, paints, references, and path data. A malformed strict attribute becomes a deferred fault kept in the document's side table, a tolerant one falls back with a finding, unknown and misplaced content (a foreignObject among it) is dropped with a stable svg- finding. Any malformed or oversized document fails with InvalidDataException naming the limit. Stateless and thread-safe. */

        metadata info : SoftwareInfo {
            sourceFiles = (
                "src/DemaConsulting.CanvasNet.Svg/Serialization/SvgReader.cs",
                "src/DemaConsulting.CanvasNet.Svg/Serialization/SvgRawDocument.cs",
                "src/DemaConsulting.CanvasNet.Svg/Serialization/SvgBinder.cs",
                "src/DemaConsulting.CanvasNet.Svg/Serialization/SvgBinder.Elements.cs",
                "src/DemaConsulting.CanvasNet.Svg/Serialization/SvgBinder.Style.cs",
                "src/DemaConsulting.CanvasNet.Svg/Serialization/SvgBinder.Filters.cs",
                "src/DemaConsulting.CanvasNet.Svg/Serialization/SvgStyleBuilder.cs",
                "src/DemaConsulting.CanvasNet.Svg/Serialization/SvgValueParser.cs",
                "src/DemaConsulting.CanvasNet.Svg/Serialization/SvgLimits.cs"
            );
            testFiles = (
                "test/DemaConsulting.CanvasNet.Svg.Tests/Serialization/SvgReaderTests.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/Serialization/SvgReaderTests.Limits.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/Serialization/SvgModelCorpus.cs",
                "test/DemaConsulting.CanvasNet.Svg.Tests/Serialization/SvgModelTestSupport.cs"
            );
            designFiles = ("docs/design/canvas-net-svg/serialization/svg-reader.md");
            verificationFiles = ("docs/verification/canvas-net-svg/serialization/svg-reader.md");
            requirementFiles = ("docs/reqstream/canvas-net-svg/serialization/svg-reader.yaml");
        }

        // The reader builds the typed nodes, values, and styles of the model
        dependency usesDocumentModel from SvgReader to CanvasNetSvg_SvgDocumentModel::SvgDocumentModel;
        dependency usesStyleModel from SvgReader to CanvasNetSvg_SvgStyleModel::SvgStyleModel;
        dependency usesFilterModel from SvgReader to CanvasNetSvg_SvgFilterModel::SvgFilterModel;

        // The binder asks the cascade which declarations apply to each element
        dependency usesCssCascade from SvgReader to CanvasNetSvg_SvgCssCascade::SvgCssCascade;

        // The document is read through the hardened reader of the core, colors through its CSS grammar, and path data into its Path
        dependency usesPackaging from SvgReader to CanvasNet_PackagingSubsystem::Packaging;
        dependency usesCanvas from SvgReader to CanvasNet_CanvasSubsystem::Canvas;
        dependency usesGeometry from SvgReader to CanvasNet_GeometrySubsystem::Geometry;
    }
}