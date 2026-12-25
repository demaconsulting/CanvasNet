package SharedPackages {
    private import SoftwareItemMetadata::*;

    doc /* Shared Packages: software packages produced by other repositories of the same program and consumed by the CanvasNet packages. */

    part def PdfKit {
        doc /* Shared Package: DemaConsulting.PdfKit.Core (PdfKit), the PDF reading library the Pdf package uses as its only parser: document structure and repair, page tree, encryption, stream filters, content-stream interpretation and font resolution. */

        metadata info : SoftwareInfo {
            designFiles = ("docs/design/shared/pdf-kit.md");
            verificationFiles = ("docs/verification/shared/pdf-kit.md");
            requirementFiles = ("docs/reqstream/shared/pdf-kit.yaml");
        }
    }

    part def Fonts {
        doc /* Shared Package: DemaConsulting.Fonts (core, no font data) with the data packages DemaConsulting.Fonts.Liberation, .NotoSans, .NotoMath, .NotoSymbols, .NotoEmoji and .Montserrat, the font selection and the fonts of the core package: face identity and data, resolution of a CSS family list, the default fallback chain, glyph fallback, coverage and the font license texts. */

        metadata info : SoftwareInfo {
            designFiles = ("docs/design/shared/fonts.md");
            verificationFiles = ("docs/verification/shared/fonts.md");
            requirementFiles = ("docs/reqstream/shared/fonts.yaml");
        }
    }
}
