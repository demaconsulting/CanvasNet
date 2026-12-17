package CanvasNetSvg_SvgModelFeatures {
    private import SoftwareItemMetadata::*;

    part def SvgModelFeatures {
        doc /* Finds the features of a typed SvgDocument that SvgModelRenderer does not draw yet, as distinct, sorted codes: text, skipped-text (an unknown element or foreignObject that holds text), filter (only where the reference resolves to a filter), font-relative-lengths (ex or ch anywhere, or em, rem, lh, or rlh in a document that also specifies a font property), position-bindings, and three differences of meaning the model makes on purpose: css-wide-keywords (inherit and initial, which SvgCodec does not interpret, an inherited marker reference or marker overflow, and image-rendering), invalid-values (a value the reader dropped where SvgCodec keeps the first value), and pattern-template-chain (a pattern template the model cannot follow as SvgCodec does). Patterns, clip paths, masks, markers, images, and nested svg are ported and not reported. It walks every node, referenced or not, with an explicit stack. A document with no finding is fully ported and must render exactly as SvgCodec renders it. Stateless and thread-safe. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/DemaConsulting.CanvasNet.Svg/ModelRenderer/SvgModelFeatures.cs");
            testFiles = ("test/DemaConsulting.CanvasNet.Svg.Tests/ModelRenderer/SvgModelFeaturesTests.cs");
            designFiles = ("docs/design/canvas-net-svg/model-renderer/svg-model-features.md");
            verificationFiles = ("docs/verification/canvas-net-svg/model-renderer/svg-model-features.md");
            requirementFiles = ("docs/reqstream/canvas-net-svg/model-renderer/svg-model-features.yaml");
        }

        // The detector walks the node types and the specified style of the model
        dependency usesDocumentModel from SvgModelFeatures to CanvasNetSvg_SvgDocumentModel::SvgDocumentModel;
        dependency usesStyleModel from SvgModelFeatures to CanvasNetSvg_SvgStyleModel::SvgStyleModel;
    }
}
