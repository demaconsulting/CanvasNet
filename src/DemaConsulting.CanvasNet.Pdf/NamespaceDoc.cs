namespace DemaConsulting.CanvasNet.Pdf;

/// <summary>
///     The <see cref="DemaConsulting.CanvasNet.Pdf"/> namespace provides a restricted,
///     decode/rasterize-only codec for PDF (Portable Document Format)
///     documents: <see cref="PdfDocument"/>, which reads the document through the PdfKit
///     (<c>DemaConsulting.PdfKit.Core</c>) package and renders it with its own rasterizer. Unlike the four raster codecs in the core
///     <c>DemaConsulting.CanvasNet</c> package's <see cref="DemaConsulting.CanvasNet.Codecs"/>
///     namespace (which each convert to and from a
///     <see cref="DemaConsulting.CanvasNet.Canvas.Surface"/> pixel buffer using only its
///     existing public API), <see cref="PdfDocument"/> only decodes/rasterizes PDF page content
///     into a <see cref="DemaConsulting.CanvasNet.Canvas.Surface"/> - it has no <c>Save</c>
///     method, since rasterizing a paginated vector document is a fundamentally different (and
///     non-invertible) operation from encoding a fixed-size raster format, so it has no
///     encode/save direction either. This namespace is distributed as the separate
///     <c>DemaConsulting.CanvasNet.Pdf</c> NuGet package, which references the core
///     <c>DemaConsulting.CanvasNet</c> package.
/// </summary>
/// <remarks>
///     <see cref="PdfDocument.Render(int, int, int, PdfRenderOptions?)"/> fully interprets a page's content stream:
///     vector path construction/painting with real device color (<c>DeviceGray</c>/
///     <c>DeviceRGB</c>/<c>DeviceCMYK</c>, <c>CalGray</c>/<c>CalRGB</c>/<c>Lab</c> (converted through a CIE
///     XYZ kernel), ICC-based (via <c>/N</c>/<c>/Alternate</c>; the profile data is not applied), and <c>/Indexed</c> color
///     spaces), text shown with a resolved font - simple <c>/Subtype /TrueType</c>/<c>/Type1</c>
///     fonts, composite <c>/Subtype /Type0</c> fonts, and procedure-painted <c>/Subtype /Type3</c>
///     fonts are all supported, with embedded font programs used directly and non-embedded simple
///     fonts automatically substituted with a matching system font or a DemaConsulting.Fonts font (only
///     <c>/MMType1</c> is unsupported) - placed raster image XObjects (<c>DCTDecode</c>/
///     <c>CCITTFaxDecode</c> (Groups 3 and 4)/<c>JBIG2Decode</c> (generic, symbol dictionary, text and refinement segments)/<c>JPXDecode</c> (JPEG 2000, with <c>/SMask</c> and
///     <c>/SMaskInData</c> transparency)/raw samples through the full supported <c>/Filter</c>
///     pipeline: <c>FlateDecode</c>, <c>LZWDecode</c>, <c>ASCII85Decode</c>,
///     <c>ASCIIHexDecode</c>, and <c>RunLengthDecode</c>, each with PNG/TIFF predictor reversal
///     where applicable), placed Form XObjects (nested content streams with their own
///     <c>/Matrix</c>/<c>/Resources</c>), and <c>/Pattern</c>-color-space shading (axial, radial, and
///     mesh types 4-7) and tiling pattern fills/strokes. Opening a document encrypted with the PDF
///     <c>/Filter /Standard</c> security handler (RC4, AES-128, or AES-256/R5/R6) is also supported.
///     See <see cref="PdfDocument"/>'s own remarks for the complete, current feature list and its
///     documented scope boundaries (for example function-based shadings, ICC profile application,
///     knockout transparency groups, and Type 3 glyphs shown in the
///     clipping text-rendering modes). <c>/Separation</c> and <c>/DeviceN</c> colors are evaluated
///     through their tint-transform functions (including <c>/FunctionType 4</c> PostScript calculator functions).
///     See <see cref="PdfDocument"/> for opening a document (<see cref="PdfRenderOptions"/> for the rendering options) and
///     <see cref="DemaConsulting.CanvasNet.Codecs"/> for saving the result. Page numbers here are <b>0-based</b>
///     (<c>pageIndex</c>); the <c>DemaConsulting.CanvasNet.Viewer</c> package, which reads PDF through the same code,
///     numbers pages from 1. To let an SVG document embed a PDF page, see <c>PdfImageSource</c> and
///     <see cref="DemaConsulting.CanvasNet.ImageSources"/>. To get one embedded image of a page as a file (a PNG, or the
///     image's own JPEG bytes) without rendering the page, see <see cref="PdfImageDecoder"/>, which takes the images
///     PdfKit lists on a page and never throws for content; <see cref="PdfDocument.Open(DemaConsulting.PdfKit.PdfDocument)"/>
///     renders pages from a PdfKit document the caller has already opened and keeps owning.
/// </remarks>
/// <example>
///     Rendering every page of a PDF document to a 300 DPI PNG file, using
///     <see cref="PdfDocument.Render(int, float, PdfRenderOptions?)"/> (which preserves each page's own aspect
///     ratio) together with the core <c>DemaConsulting.CanvasNet</c> package's
///     <see cref="DemaConsulting.CanvasNet.Codecs.PngCodec"/> - the separate package that holds
///     <see cref="DemaConsulting.CanvasNet.Canvas.Surface"/> and every raster codec, since this
///     namespace only rasterizes into a <c>Surface</c> and has no <c>Save</c> method of its own:
///     <code language="csharp">
///     using DemaConsulting.CanvasNet.Codecs;
///     using DemaConsulting.CanvasNet.Pdf;
///
///     using var document = PdfDocument.Open("input.pdf");
///     for (var pageIndex = 0; pageIndex &lt; document.PageCount; pageIndex++)
///     {
///         using var surface = document.Render(pageIndex, dpi: 300f);
///         PngCodec.Save(surface, $"page-{pageIndex}.png");
///     }
///     </code>
/// </example>
internal static class NamespaceDoc
{
}
