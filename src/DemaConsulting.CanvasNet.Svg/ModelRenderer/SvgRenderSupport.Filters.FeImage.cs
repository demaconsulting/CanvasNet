using System.Numerics;
using DemaConsulting.CanvasNet.Canvas;

namespace DemaConsulting.CanvasNet.Svg.ModelRenderer;

internal static partial class SvgRenderSupport
{

    /// <summary>
    ///     Decodes a <c>feImage</c> data-URI payload and samples it into
    ///     <paramref name="output"/> at <paramref name="primitiveSubregion"/>; tolerantly leaves
    ///     <paramref name="output"/> untouched on any budget, decode or transform failure.
    /// </summary>
    /// <param name="aspectRatio">The <c>preserveAspectRatio</c> of the <c>feImage</c>.</param>
    /// <param name="mimeType">The parsed MIME type token.</param>
    /// <param name="base64Payload">The raw base64 payload.</param>
    /// <param name="filterWorkBudget">The shared cumulative filter work budget.</param>
    /// <param name="primitiveSubregion">The primitive's own resolved subregion.</param>
    /// <param name="output">The output buffer to paint into.</param>
    internal static void RenderFeImageDataUri(
        PreserveAspectRatio aspectRatio,
        string mimeType,
        string base64Payload,
        FilterWorkBudget filterWorkBudget,
        PixelRect primitiveSubregion,
        Surface output)
    {
        if (!filterWorkBudget.TryCharge(base64Payload.Length) || primitiveSubregion.IsEmpty)
        {
            return;
        }

        var decodeRaster = ResolveRasterDecoder(mimeType);
        if (decodeRaster == null)
        {
            return;
        }

        var decodedSurface = TryDecodeImageSurface(decodeRaster, base64Payload);
        if (decodedSurface == null)
        {
            return;
        }

        var fitTransform = ComputePreserveAspectRatioFit(
            Vector2.Zero,
            new Vector2(decodedSurface.Width, decodedSurface.Height),
            primitiveSubregion.Width,
            primitiveSubregion.Height,
            aspectRatio);
        var imageToPixel = fitTransform * Matrix3x2.CreateTranslation(primitiveSubregion.X, primitiveSubregion.Y);
        if (!IsFiniteTransform(imageToPixel) || !Matrix3x2.Invert(imageToPixel, out var pixelToImage))
        {
            return;
        }

        var sampled = SampleImageIntoRegion(decodedSurface, primitiveSubregion, imageToPixel, pixelToImage, nearest: false);
        output.CopyFrom(sampled, primitiveSubregion.X, primitiveSubregion.Y);
    }
}
