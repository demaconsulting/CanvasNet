package CanvasNetSvg_SvgModelFeatures {
    private import SoftwareItemMetadata::*;

    part def SvgModelFeatures {
        doc /* Finds the places of a typed SvgDocument where SvgModelRenderer follows the specifications and the retired element-tree walker (kept only for the parity harness) does something else, as distinct, sorted codes: css-wide-keywords (inherit and initial, which the walker does not interpret, an inherited marker reference, and image-rendering), invalid-values (a value the reader dropped where the walker keeps the first value, and keywords matched without regard to case), pattern-template-chain (a pattern template the model cannot follow as the walker does), differing-semantics (dropped filter children, a flood or lighting color set by a style sheet, and a fractional font-weight), current-color, display, content-inheritance, clip-rule-inheritance, orient-units, image-href-url, and image-rendering-keywords. It walks every node, referenced or not, with an explicit stack. CountOccurrences counts the places that contribute a finding so a caller can localize them and compare the rest of a document. A document with no finding must render exactly as the walker renders it. Stateless and thread-safe. */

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
