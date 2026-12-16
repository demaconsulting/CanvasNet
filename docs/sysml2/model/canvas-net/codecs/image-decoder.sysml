package CanvasNet_ImageDecoder {
    private import SoftwareItemMetadata::*;
    private import CanvasNet_BmpCodec::*;
    private import CanvasNet_PngCodec::*;
    private import CanvasNet_TiffCodec::*;
    private import CanvasNet_JpegCodec::*;
    private import CanvasNet_GifCodec::*;
    private import CanvasNet_Jpeg2000Codec::*;

    part def ImageDecoder {
        doc /* Format-neutral image decoding facade: the ImageFormat enum, the ImageFormats recognizer (signature and media-type detection), and the ImageDecoder dispatcher that decodes a stream or byte span into a Surface through the matching sibling codec. */

        metadata info : SoftwareInfo {
            sourceFiles = (
                "src/DemaConsulting.CanvasNet/Codecs/ImageFormat.cs",
                "src/DemaConsulting.CanvasNet/Codecs/ImageFormats.cs",
                "src/DemaConsulting.CanvasNet/Codecs/ImageDecoder.cs"
            );
            testFiles = (
                "test/DemaConsulting.CanvasNet.Tests/Codecs/ImageFormatsTests.cs",
                "test/DemaConsulting.CanvasNet.Tests/Codecs/ImageDecoderTests.cs"
            );
            designFiles = ("docs/design/canvas-net/codecs/image-decoder.md");
            verificationFiles = ("docs/verification/canvas-net/codecs/image-decoder.md");
            requirementFiles = ("docs/reqstream/canvas-net/codecs/image-decoder.yaml");
        }

        // The decoder recognizes the format of an image and decodes it through the matching sibling codec
        dependency decoderUsesBmp from ImageDecoder to BmpCodec;
        dependency decoderUsesPng from ImageDecoder to PngCodec;
        dependency decoderUsesTiff from ImageDecoder to TiffCodec;
        dependency decoderUsesJpeg from ImageDecoder to JpegCodec;
        dependency decoderUsesGif from ImageDecoder to GifCodec;
        dependency decoderUsesJpeg2000 from ImageDecoder to Jpeg2000Codec;
    }
}
