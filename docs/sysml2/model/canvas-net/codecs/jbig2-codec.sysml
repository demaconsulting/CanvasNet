package CanvasNet_Jbig2Codec {
    private import SoftwareItemMetadata::*;

    part def Jbig2Codec {
        doc /* Hand-rolled, decode-only, dependency-free JBIG2 (ITU-T T.88) decoder for the embedded stream organization of PDF /JBIG2Decode images: segment headers, page information, stripes, immediate generic regions (MMR and arithmetic, templates 0-3, adaptive pixels, typical prediction), symbol dictionaries (arithmetic and Huffman, refinement and aggregation, retained contexts), text regions (arithmetic and Huffman, all corners, transposition, refinement), generic refinement regions, intermediate regions and the standard and user-defined Huffman tables, returning a bilevel Jbig2Image. Pattern dictionaries and halftone regions are reported by name. Shares the MQ arithmetic decoder with Jpeg2000Codec and the T.4/T.6 line coding with the PDF CCITTFaxDecode filter. */

        metadata info : SoftwareInfo {
            sourceFiles = (
                "src/DemaConsulting.CanvasNet/Codecs/Jbig2Codec.cs",
                "src/DemaConsulting.CanvasNet/Codecs/Jbig2Image.cs",
                "src/DemaConsulting.CanvasNet/Codecs/Jbig2DecoderLimits.cs",
                "src/DemaConsulting.CanvasNet/Codecs/Jbig2/Jbig2Decoder.cs",
                "src/DemaConsulting.CanvasNet/Codecs/Jbig2/Jbig2Decoder.GenericRegion.cs",
                "src/DemaConsulting.CanvasNet/Codecs/Jbig2/Jbig2Decoder.SymbolDictionary.cs",
                "src/DemaConsulting.CanvasNet/Codecs/Jbig2/Jbig2Decoder.TextRegion.cs",
                "src/DemaConsulting.CanvasNet/Codecs/Jbig2/Jbig2Decoder.Refinement.cs",
                "src/DemaConsulting.CanvasNet/Codecs/Jbig2/Jbig2ArithmeticState.cs",
                "src/DemaConsulting.CanvasNet/Codecs/Jbig2/Jbig2BitReader.cs",
                "src/DemaConsulting.CanvasNet/Codecs/Jbig2/Jbig2HuffmanTable.cs",
                "src/DemaConsulting.CanvasNet/Codecs/Jbig2/Jbig2StandardTables.cs",
                "src/DemaConsulting.CanvasNet/Codecs/Jbig2/Jbig2Bitmap.cs",
                "src/DemaConsulting.CanvasNet/Codecs/MqArithmeticDecoder.cs",
                "src/DemaConsulting.CanvasNet/Codecs/CcittFaxCoding.cs",
                "src/DemaConsulting.CanvasNet/Codecs/CcittBitReader.cs"
            );
            testFiles = (
                "test/DemaConsulting.CanvasNet.Tests/Codecs/Jbig2CodecTests.cs",
                "test/DemaConsulting.CanvasNet.Tests/Codecs/Jbig2ValidationTests.cs",
                "test/DemaConsulting.CanvasNet.Tests/Codecs/Jbig2SymbolValidationTests.cs",
                "test/DemaConsulting.CanvasNet.Tests/Codecs/Jbig2HuffmanTests.cs",
                "test/DemaConsulting.CanvasNet.Tests/Codecs/Jbig2TextRegionTests.cs",
                "test/DemaConsulting.CanvasNet.Tests/Codecs/Jbig2TestEncoder.cs",
                "test/DemaConsulting.CanvasNet.Tests/Codecs/Jbig2TextTestEncoder.cs",
                "test/DemaConsulting.CanvasNet.Tests/Codecs/Jbig2StandardTableData.cs",
                "test/DemaConsulting.CanvasNet.Tests/Codecs/Jbig2TextVectors.cs",
                "test/DemaConsulting.CanvasNet.Tests/Codecs/Jbig2TextVectors.Cases.cs",
                "test/DemaConsulting.CanvasNet.Tests/Codecs/Jbig2FixtureTests.cs",
                "test/DemaConsulting.CanvasNet.Tests/Codecs/Jbig2KnownAnswerVectors.cs",
                "test/DemaConsulting.CanvasNet.Tests/Jbig2Fixtures/README.md"
            );
            designFiles = ("docs/design/canvas-net/codecs/jbig2-codec.md");
            verificationFiles = ("docs/verification/canvas-net/codecs/jbig2-codec.md");
            requirementFiles = ("docs/reqstream/canvas-net/codecs/jbig2-codec.yaml");
        }
    }
}
