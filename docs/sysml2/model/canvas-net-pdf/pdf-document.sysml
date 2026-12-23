package CanvasNetPdf_PdfDocument {
    private import SoftwareItemMetadata::*;

    part def PdfDocument {
        doc /* PDF page-rendering codec built on the PdfKit Shared Package: opens a document through PdfKit, from a stream or a path, or by wrapping a PdfKit document the caller already opened and keeps owning (cross-references, repair, page tree, encryption, stream filters, content-stream interpretation and font resolution are PdfKit's), reports page count, CropBox-based size and rotation, and paints each page from PdfKit's content events onto the returned Surface through an adapter and an object-model bridge to the readers it keeps: device color, CIE-based (CalGray/CalRGB/Lab) and ICCBased (resolved through /N or /Alternate; profile data is never applied) color spaces, Separation/DeviceN/Indexed color spaces evaluated through tint-transform functions (FunctionType 0 including multi-input, 2, 3 and 4 PostScript calculator), image XObjects (raw, DCTDecode, CCITTFaxDecode, JBIG2Decode and JPXDecode samples, /Decode, /SMask soft masks and JPX /SMaskInData; device-aligned images are composited with geometric rectangle-clip coverage so an image edge coincident with a clip edge keeps its full ink), shading and tiling patterns, transparency groups, ExtGState soft masks, and glyph outlines from embedded TrueType, Type 1, Type 1C and CID fonts, with automatic system/Liberation/Noto (DemaConsulting.Fonts) font-fallback substitution for a non-embedded font. Content PdfKit tolerates is rendered leniently; wrong or missing passwords, exhausted limits, unopenable files and documents without usable pages fail closed. The unit also covers PdfImageSource (the IImageSource for .pdf files: the page the fragment of the link names with page=N, else the first, fitted inside the placement over a transparent background) for the shared image resolver of the core ImageSources subsystem. */

        metadata info : SoftwareInfo {
            sourceFiles = (
                "src/DemaConsulting.CanvasNet.Pdf/PdfImageSource.cs",
                "src/DemaConsulting.CanvasNet.Pdf/PdfDocument.cs",
                "src/DemaConsulting.CanvasNet.Pdf/PdfDocument.ObjectModel.cs",
                "src/DemaConsulting.CanvasNet.Pdf/PdfDocument.GraphicsState.cs",
                "src/DemaConsulting.CanvasNet.Pdf/PdfDocument.Paint.cs",
                "src/DemaConsulting.CanvasNet.Pdf/PdfDocument.Color.cs",
                "src/DemaConsulting.CanvasNet.Pdf/PdfDocument.ColorKernel.cs",
                "src/DemaConsulting.CanvasNet.Pdf/PdfDocument.Images.cs",
                "src/DemaConsulting.CanvasNet.Pdf/PdfDocument.Fonts.cs",
                "src/DemaConsulting.CanvasNet.Pdf/PdfDocument.FontFallback.cs",
                "src/DemaConsulting.CanvasNet.Pdf/PdfDocument.Text.cs",
                "src/DemaConsulting.CanvasNet.Pdf/PdfDocument.CcittFax.cs",
                "src/DemaConsulting.CanvasNet.Pdf/PdfDocument.Jbig2.cs",
                "src/DemaConsulting.CanvasNet.Pdf/PdfDocument.Stencil.cs",
                "src/DemaConsulting.CanvasNet.Pdf/PdfDocument.InlineImages.cs",
                "src/DemaConsulting.CanvasNet.Pdf/PdfDocument.Functions.cs",
                "src/DemaConsulting.CanvasNet.Pdf/PdfDocument.Functions.PostScript.cs",
                "src/DemaConsulting.CanvasNet.Pdf/PdfDocument.Patterns.cs",
                "src/DemaConsulting.CanvasNet.Pdf/PdfDocument.Patterns.Shading.cs",
                "src/DemaConsulting.CanvasNet.Pdf/PdfDocument.Patterns.Shading.Mesh.cs",
                "src/DemaConsulting.CanvasNet.Pdf/PdfDocument.Patterns.Tiling.cs",
                "src/DemaConsulting.CanvasNet.Pdf/PdfDocument.Blend.cs",
                "src/DemaConsulting.CanvasNet.Pdf/PdfDocument.TransparencyGroup.cs",
                "src/DemaConsulting.CanvasNet.Pdf/PdfDocument.SoftMask.cs",
                "src/DemaConsulting.CanvasNet.Pdf/PdfDocument.PdfKit.cs",
                "src/DemaConsulting.CanvasNet.Pdf/PdfDocument.PdfKit.Device.cs",
                "src/DemaConsulting.CanvasNet.Pdf/PdfDocument.PdfKit.Fonts.cs",
                "src/DemaConsulting.CanvasNet.Pdf/PdfDocument.PdfKit.Budget.cs",
                "src/DemaConsulting.CanvasNet.Pdf/PdfPageInfo.cs",
                "src/DemaConsulting.CanvasNet.Pdf/PdfRenderOptions.cs",
                "src/DemaConsulting.CanvasNet.Pdf/NamespaceDoc.cs"
            );
            testFiles = (
                "test/DemaConsulting.CanvasNet.Pdf.Tests/PdfImageSourceTests.cs",
                "test/DemaConsulting.CanvasNet.Pdf.Tests/PdfDocumentTests.cs",
                "test/DemaConsulting.CanvasNet.Pdf.Tests/PdfDocumentColorSpaceTests.cs",
                "test/DemaConsulting.CanvasNet.Pdf.Tests/PdfDocumentTintTests.cs",
                "test/DemaConsulting.CanvasNet.Pdf.Tests/PdfDocumentTransparencyTests.cs",
                "test/DemaConsulting.CanvasNet.Pdf.Tests/PdfDocumentShadingFidelityTests.cs",
                "test/DemaConsulting.CanvasNet.Pdf.Tests/PdfSystemIntegrationTests.cs",
                "test/DemaConsulting.CanvasNet.Pdf.Tests/PdfFixtureTests.cs",
                "test/DemaConsulting.CanvasNet.Pdf.Tests/PdfDocumentEncryptionTests.cs",
                "test/DemaConsulting.CanvasNet.Pdf.Tests/PdfDocumentMeshShadingTests.cs",
                "test/DemaConsulting.CanvasNet.Pdf.Tests/PdfDocumentSymbolicEncodingTests.cs",
                "test/DemaConsulting.CanvasNet.Pdf.Tests/PdfDocumentJpxTests.cs",
                "test/DemaConsulting.CanvasNet.Pdf.Tests/PdfDocumentJbig2Tests.cs",
                "test/DemaConsulting.CanvasNet.Pdf.Tests/Jbig2Harness.cs",
                "test/DemaConsulting.CanvasNet.Pdf.Tests/PdfDocumentStencilTests.cs",
                "test/DemaConsulting.CanvasNet.Pdf.Tests/PdfDocumentInlineImageTests.cs",
                "test/DemaConsulting.CanvasNet.Pdf.Tests/PdfDocumentImageWorkTests.cs",
                "test/DemaConsulting.CanvasNet.Pdf.Tests/PdfImageResamplingTests.cs",
                "test/DemaConsulting.CanvasNet.Pdf.Tests/PdfDocumentImageColorConversionTests.cs",
                "test/DemaConsulting.CanvasNet.Pdf.Tests/PdfDocumentImageDownscaleTests.cs",
                "test/DemaConsulting.CanvasNet.Pdf.Tests/PdfDocumentClipEdgeInkTests.cs",
                "test/DemaConsulting.CanvasNet.Pdf.Tests/PdfDocumentThinBarInkTests.cs",
                "test/DemaConsulting.CanvasNet.Pdf.Tests/PdfDocumentThinRuleInkTests.cs",
                "test/DemaConsulting.CanvasNet.Pdf.Tests/PdfDocumentHairlineStrokeTests.cs",
                "test/DemaConsulting.CanvasNet.Pdf.Tests/PdfDocumentSurfaceOwnershipTests.cs",
                "test/DemaConsulting.CanvasNet.Pdf.Tests/PdfDocumentOpenKitTests.cs"
            );
            designFiles = ("docs/design/canvas-net-pdf/pdf-document.md");
            verificationFiles = ("docs/verification/canvas-net-pdf/pdf-document.md");
            requirementFiles = ("docs/reqstream/canvas-net-pdf/pdf-document.yaml");
        }

        // The document paints onto a Surface of the core Canvas, decodes image XObjects with the codecs, accumulates and fills and strokes paths, loads fonts, and is itself an image source
        dependency usesCanvas from PdfDocument to CanvasNet_CanvasSubsystem::Canvas;
        dependency usesCodecs from PdfDocument to CanvasNet_CodecsSubsystem::Codecs;
        dependency usesGeometry from PdfDocument to CanvasNet_GeometrySubsystem::Geometry;
        dependency usesDrawing from PdfDocument to CanvasNet_DrawingSubsystem::Drawing;
        dependency usesFonts from PdfDocument to CanvasNet_FontsSubsystem::Fonts;
        dependency usesImageSources from PdfDocument to CanvasNet_ImageSourcesSubsystem::ImageSources;
    }

    // Opens, decodes, interprets and decrypts every document through PdfKit
    dependency PdfDocument to SharedPackages::PdfKit;
}
