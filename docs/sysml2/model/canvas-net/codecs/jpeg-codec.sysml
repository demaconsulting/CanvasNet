package CanvasNet_JpegCodec {
    private import SoftwareItemMetadata::*;

    part def JpegCodec {
        doc /* Hand-rolled loader/saver for a common real-world subset of JPEG files (baseline and progressive 8-bit Huffman; grayscale, YCbCr or RGB, and CMYK or YCCK with the Adobe APP14 transform), converting to and from Surface pixel buffers and exposing the decoded component samples to the PDF project, and a reader of the EXIF orientation (ReadExifOrientation) that examines only the marker segments in front of the image data and never throws for malformed data. */

        metadata info : SoftwareInfo {
            sourceFiles = (
                "src/DemaConsulting.CanvasNet/Codecs/JpegCodec.cs",
                "src/DemaConsulting.CanvasNet/Codecs/Jpeg/JpegCodec.Huffman.cs",
                "src/DemaConsulting.CanvasNet/Codecs/Jpeg/JpegCodec.Dct.cs",
                "src/DemaConsulting.CanvasNet/Codecs/Jpeg/JpegCodec.Decoder.cs",
                "src/DemaConsulting.CanvasNet/Codecs/Jpeg/JpegCodec.Decoder.Scan.cs",
                "src/DemaConsulting.CanvasNet/Codecs/Jpeg/JpegCodec.Encoder.cs",
                "src/DemaConsulting.CanvasNet/Codecs/Jpeg/JpegCodec.Exif.cs",
                "src/DemaConsulting.CanvasNet/Codecs/Jpeg/JpegCodec.Cmyk.cs",
                "src/DemaConsulting.CanvasNet/Codecs/Jpeg/JpegComponentImage.cs",
                "src/DemaConsulting.CanvasNet/Codecs/ImageInfo.cs"
            );
            testFiles = (
                "test/DemaConsulting.CanvasNet.Tests/Codecs/JpegCodecTests.cs",
                "test/DemaConsulting.CanvasNet.Tests/Codecs/JpegFixtureTests.cs",
                "test/DemaConsulting.CanvasNet.Tests/Codecs/JpegCodecExifTests.cs",
                "test/DemaConsulting.CanvasNet.Tests/Codecs/JpegCodecColorModelTests.cs",
                "test/DemaConsulting.CanvasNet.Tests/TestSupport/JpegTestEncoder.cs"
            );
            designFiles = ("docs/design/canvas-net/codecs/jpeg-codec.md");
            verificationFiles = ("docs/verification/canvas-net/codecs/jpeg-codec.md");
            requirementFiles = ("docs/reqstream/canvas-net/codecs/jpeg-codec.yaml");
        }
    }
}
