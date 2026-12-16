package CanvasNetSvg_SvgCssCascade {
    private import SoftwareItemMetadata::*;

    part def SvgCssCascade {
        doc /* The CSS engine of the reader: parses style sheets (type, universal, class, id, compound, list selectors with descendant and child combinators; attribute, pseudo-class and sibling selectors dropped one by one; at-rules and comments skipped; important flags stripped) and, for an element presented through the ICssElementSource view of the tree, appends the declarations of every matching rule in ascending precedence (specificity, then source order). Budgets: 2,000 rules and 2,000,000 selector-matching steps fail the load; selectors beyond 64 per rule, chains beyond 16 segments and declarations beyond 256 are dropped. Also parses style attributes. Not thread-safe: one instance per load. */

        metadata info : SoftwareInfo {
            sourceFiles = ("src/DemaConsulting.CanvasNet.Svg/Serialization/SvgCssCascade.cs");
            testFiles = ("test/DemaConsulting.CanvasNet.Svg.Tests/Serialization/SvgCssCascadeTests.cs");
            designFiles = ("docs/design/canvas-net-svg/serialization/svg-css-cascade.md");
            verificationFiles = ("docs/verification/canvas-net-svg/serialization/svg-css-cascade.md");
            requirementFiles = ("docs/reqstream/canvas-net-svg/serialization/svg-css-cascade.yaml");
        }

        // The budgets of the reader (SvgLimits) are shared constants; the cascade uses them and nothing else of the reader
        dependency usesReaderLimits from SvgCssCascade to CanvasNetSvg_SvgReader::SvgReader;
    }
}