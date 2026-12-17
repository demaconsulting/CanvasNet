package CanvasNetPdf_PdfImageDecoder {
    private import SoftwareItemMetadata::*;

    part def PdfImageDecoder {
        doc /* Single-image decoder built on the PdfKit Shared Package and the pixel pipeline PdfDocument paints images with: takes one image PdfKit lists on a page (an image XObject or an inline image, with its source resources, expanded keys and typed color space) and delivers it as a PNG file, or as its own JPEG bytes when those are a faithful image file (DCTDecode alone, no /Decode inversion, mask or /SMaskInData, DeviceGray/DeviceRGB/ICCBased N 1 or 3 matching the JPEG, baseline or progressive 8-bit, /ColorTransform not differing from the file's own transform when there is no Adobe marker (the marker decides otherwise), frame size equal to /Width and /Height). It decodes raw samples of 1, 2, 4, 8 and 16 bits, DCT, JPX (always to PNG), CCITT Group 3 and Group 4 and JBIG2 (generic, symbol dictionary, text and refinement regions) data, converts DeviceGray/RGB/CMYK, CalGray/CalRGB/Lab, ICCBased (through /N and /Alternate), Indexed, Separation and DeviceN images (tint functions of types 0, 2, 3 and 4) to RGB, and turns stencil masks (black on transparent), /SMask soft masks (with /Matte, scaled to the image grid), explicit /Mask streams, /Mask color keys and JPX /SMaskInData into alpha. It never throws for content: every unsupported feature (a JBIG2 pattern dictionary or halftone region, a CCITT or JBIG2 image in a multi-component color space, 12-bit or arithmetic-coded JPEG), malformed object, spent limit or pixel-limit breach is returned as a PdfImageDecodeResult with a status, a stable reason code and a reason, and every lossy step is returned as a conversion; only null arguments and cancellation throw. The unit includes the result and option types PdfImageDecodeResult, PdfImageDecodeStatus, PdfImageDecodeOptions and PdfImageConversion, the JPEG header reader PdfJpegHeader, and the decode-for-export part of the PdfDocument pipeline (PdfDocument.ImageExport.cs). It is stateless, so concurrent calls on different PdfKit documents are safe. */

        metadata info : SoftwareInfo {
            sourceFiles = (
                "src/DemaConsulting.CanvasNet.Pdf/PdfImageDecoder.cs",
                "src/DemaConsulting.CanvasNet.Pdf/PdfImageDecodeOptions.cs",
                "src/DemaConsulting.CanvasNet.Pdf/PdfImageDecodeResult.cs",
                "src/DemaConsulting.CanvasNet.Pdf/PdfImageDecodeStatus.cs",
                "src/DemaConsulting.CanvasNet.Pdf/PdfImageConversion.cs",
                "src/DemaConsulting.CanvasNet.Pdf/PdfJpegHeader.cs",
                "src/DemaConsulting.CanvasNet.Pdf/PdfDocument.ImageExport.cs"
            );
            testFiles = (
                "test/DemaConsulting.CanvasNet.Pdf.Tests/PdfImageDecoderTests.cs",
                "test/DemaConsulting.CanvasNet.Pdf.Tests/PdfImageDecoderTests.Filters.cs",
                "test/DemaConsulting.CanvasNet.Pdf.Tests/PdfImageDecoderTests.ColorSpaces.cs",
                "test/DemaConsulting.CanvasNet.Pdf.Tests/PdfImageDecoderTests.Masks.cs",
                "test/DemaConsulting.CanvasNet.Pdf.Tests/PdfImageDecoderTests.Jpeg.cs",
                "test/DemaConsulting.CanvasNet.Pdf.Tests/PdfImageDecoderTests.Inline.cs",
                "test/DemaConsulting.CanvasNet.Pdf.Tests/PdfImageDecoderJbig2Tests.cs",
                "test/DemaConsulting.CanvasNet.Pdf.Tests/PdfImageLowBitDecodeTests.cs",
                "test/DemaConsulting.CanvasNet.Pdf.Tests/PdfImageFixture.cs"
            );
            designFiles = ("docs/design/canvas-net-pdf/pdf-image-decoder.md");
            verificationFiles = ("docs/verification/canvas-net-pdf/pdf-image-decoder.md");
            requirementFiles = ("docs/reqstream/canvas-net-pdf/pdf-image-decoder.yaml");
        }
    }

    // Lists the image's objects (palettes, ICC profiles, functions, masks) and decodes its data through PdfKit
    dependency PdfImageDecoder to SharedPackages::PdfKit;
}
