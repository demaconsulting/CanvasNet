package OtsDependencies {
    private import SoftwareItemMetadata::*;

    doc /* Off-the-shelf (OTS) runtime dependencies shipped with the CanvasNet packages. */

    part def HelpCards {
        doc /* OTS: DemaConsulting.HelpCards, Markdown help-card library used by the Viewer help and the tool help. */

        metadata info : SoftwareInfo {
            designFiles = ("docs/design/ots/help-cards.md");
            verificationFiles = ("docs/verification/ots/help-cards.md");
            requirementFiles = ("docs/reqstream/ots/help-cards.yaml");
        }
    }

    part def SystemNumericsTensors {
        doc /* OTS: System.Numerics.Tensors, vectorized numeric primitives (TensorPrimitives) used by the core canvas. */

        metadata info : SoftwareInfo {
            designFiles = ("docs/design/ots/system-numerics-tensors.md");
            verificationFiles = ("docs/verification/ots/system-numerics-tensors.md");
            requirementFiles = ("docs/reqstream/ots/system-numerics-tensors.yaml");
        }
    }

    part def TestResults {
        doc /* OTS: DemaConsulting.TestResults, TRX and JUnit test-result serialization used by the tool self-validation. */

        metadata info : SoftwareInfo {
            designFiles = ("docs/design/ots/test-results.md");
            verificationFiles = ("docs/verification/ots/test-results.md");
            requirementFiles = ("docs/reqstream/ots/test-results.yaml");
        }
    }
}
