package CanvasNet_CodecsSubsystem {
    private import SoftwareItemMetadata::*;
    public import CanvasNet_BmpCodec::*;
    public import CanvasNet_PngCodec::*;
    public import CanvasNet_TiffCodec::*;
    public import CanvasNet_JpegCodec::*;
    public import CanvasNet_GifCodec::*;
    public import CanvasNet_Jpeg2000Codec::*;
    public import CanvasNet_Jbig2Codec::*;
    public import CanvasNet_ImageDecoder::*;

    part def Codecs {
        doc /* Image-format codecs subsystem: BmpCodec, PngCodec, TiffCodec, and JpegCodec, each converting to and from a Canvas subsystem Surface pixel buffer, plus GifCodec, a decode-only unit that decodes only the first frame of a GIF, Jpeg2000Codec, a decode-only unit for JPEG 2000 (JP2 and raw codestream) images, Jbig2Codec, a decode-only unit for the embedded JBIG2 streams of PDF images (generic regions, symbol dictionaries, text regions and refinement regions) that returns a bilevel Jbig2Image, and ImageDecoder, a format-neutral facade that recognizes an image's format (signature or media type) and decodes it through the matching sibling codec. */

        metadata info : SoftwareInfo {
            designFiles = ("docs/design/canvas-net/codecs.md");
            verificationFiles = ("docs/verification/canvas-net/codecs.md");
            requirementFiles = ("docs/reqstream/canvas-net/codecs.yaml");
        }

        part bmpCodec : BmpCodec;
        part pngCodec : PngCodec;
        part tiffCodec : TiffCodec;
        part jpegCodec : JpegCodec;
        part gifCodec : GifCodec;
        part jpeg2000Codec : Jpeg2000Codec;
        part jbig2Codec : Jbig2Codec;
        part imageDecoder : ImageDecoder;
    }
}
