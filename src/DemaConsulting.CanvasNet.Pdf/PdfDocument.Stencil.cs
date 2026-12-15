using System.Numerics;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Geometry;
using Kit = DemaConsulting.PdfKit;

namespace DemaConsulting.CanvasNet.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>
    ///     Paints a stencil mask (<c>/ImageMask true</c>, an image XObject or an inline image; ISO 32000-1 8.9.6.2):
    ///     the fill paint of the graphics state is applied where the stencil's samples mark, and the backdrop is left
    ///     alone elsewhere. A stencil that cannot be read is left out and noted, and the page carries on.
    /// </summary>
    /// <param name="e">The image event; its state is the one the stencil is painted with.</param>
    /// <remarks>
    ///     An inline stencil is rebuilt from the dictionary PdfKit lists (abbreviations already expanded) and the data
    ///     it decodes up to the first image compression filter, the same shape an image XObject is bridged to. A
    ///     stencil whose <c>/BitsPerComponent</c> is not <c>1</c>, that has a <c>/ColorSpace</c>, or whose data is too
    ///     short is malformed and skipped (see <see cref="DecodeStencilForPaint"/>).
    /// </remarks>
    private void KitPaintStencil(in Kit.PdfImageEvent e)
    {
        KitSyncState(e.State);

        // A fill that cannot be resolved, or a pattern that could not be selected, paints nothing, as for a path
        if (!_gs.FillPaintable || (_gs.FillColorSpace.Kind == PdfColorSpace.Family.Pattern && _gs.FillPattern is null))
        {
            return;
        }

        Surface stencil;
        try
        {
            stencil = DecodeStencilForPaint(BridgeStencil(e));
        }
        catch (Exception ex) when (IsReaderFailure(ex))
        {
            RecordSkipped("image", "an image mask was not drawn", ex);
            return;
        }

        using (stencil)
        {
            PaintStencil(stencil, _gs.CurrentTransform);
        }
    }

    /// <summary>
    ///     Gets the stencil as a bridged image stream: the XObject, or for an inline image a stream rebuilt from its
    ///     expanded dictionary and the data PdfKit decodes up to the first image compression filter.
    /// </summary>
    /// <param name="e">The image event.</param>
    private PdfObject BridgeStencil(in Kit.PdfImageEvent e)
    {
        if (e.Stream is { } stream)
        {
            return ToCn(stream);
        }

        var bridged = PdfObject.FromStream(ToCnEntries(e.Dictionary));
        try
        {
            ApplyImageDecodeResult(bridged, e.GetImage().Decode());
        }
        catch (Kit.PdfException ex)
        {
            throw MapKitRenderException(ex);
        }

        return bridged;
    }

    /// <summary>
    ///     Decodes a stencil to a surface that is black and opaque where the stencil marks (a sample of <c>0</c> under
    ///     the default <c>/Decode [0 1]</c>, <c>1</c> under <c>[1 0]</c>) and fully transparent elsewhere.
    /// </summary>
    /// <param name="stencil">The bridged stencil stream.</param>
    /// <returns>The surface, which the caller owns.</returns>
    /// <exception cref="InvalidDataException">
    ///     Thrown when <c>/BitsPerComponent</c> is present and not <c>1</c>, when a <c>/ColorSpace</c> is present (a
    ///     stencil has none), or from the sample pipeline for data that is too short or cannot be decoded.
    /// </exception>
    private Surface DecodeStencilForPaint(PdfObject stencil)
    {
        if (stencil.Get("ColorSpace") is not null)
        {
            throw new InvalidDataException("A stencil mask (/ImageMask true) must not have a /ColorSpace.");
        }

        if (GetIntEntry(stencil, "BitsPerComponent", 1) != 1)
        {
            throw new InvalidDataException("A stencil mask (/ImageMask true) must have /BitsPerComponent 1.");
        }

        return DecodeStencilSurface(stencil, null);
    }

    /// <summary>
    ///     Applies the current fill paint through <paramref name="stencil"/> placed on the unit square under
    ///     <paramref name="ctm"/>, by the existing fill path: the stencil is resampled onto the device grid exactly as an
    ///     image is (see <see cref="CompositeImageOntoSurface"/>), its coverage becomes a clip combined with the
    ///     current clip, and the region it covers is filled with <see cref="PaintFill"/>, so solid and pattern paint,
    ///     constant opacity, blend mode, soft mask and group compositing all apply as they do to any fill. The
    ///     stencil's own edge is therefore its coverage only: the filled region is a pixel-aligned rectangle, so the
    ///     edge is not attenuated twice.
    /// </summary>
    /// <param name="stencil">The decoded stencil (see <see cref="DecodeStencilForPaint"/>).</param>
    /// <param name="ctm">The matrix mapping the image's unit square to device space.</param>
    private void PaintStencil(Surface stencil, Matrix3x2 ctm)
    {
        var clip = _gs.Clip;
        LayerRegion region;
        float[]? coverage;

        // The coverage is computed without the clip (it is combined below, once)
        _gs.Clip = null;
        try
        {
            region = ComputeLayerRegion(UnitSquareBounds(ctm));
            if (region.IsEmpty)
            {
                return;
            }

            coverage = RenderStencilCoverage(stencil, ctm, region);
        }
        finally
        {
            _gs.Clip = clip;
        }

        if (coverage is null)
        {
            return;
        }

        var mask = ClipMask.FromCoverage(
            coverage, region.Left, region.Top, region.Right - region.Left, region.Bottom - region.Top, _surface.Width, _surface.Height);
        var area = new PathBuilder()
            .MoveTo(new Vector2(region.Left, region.Top))
            .LineTo(new Vector2(region.Right, region.Top))
            .LineTo(new Vector2(region.Right, region.Bottom))
            .LineTo(new Vector2(region.Left, region.Bottom))
            .Close()
            .Build();
        _gs.Clip = ClipMask.Combine(clip, mask);
        try
        {
            PaintFill(area, FillRule.NonZero);
        }
        finally
        {
            _gs.Clip = clip;
        }
    }

    /// <summary>
    ///     Draws <paramref name="stencil"/> onto a scratch layer with the image compositor and reads back its alpha over
    ///     <paramref name="region"/> as coverage.
    /// </summary>
    /// <param name="stencil">The decoded stencil.</param>
    /// <param name="ctm">The matrix mapping the image's unit square to device space.</param>
    /// <param name="region">The pixels the stencil can touch.</param>
    /// <returns>The coverage of the region, row-major, or <see langword="null"/> when no pixel is covered.</returns>
    private float[]? RenderStencilCoverage(Surface stencil, Matrix3x2 ctm, LayerRegion region)
    {
        var target = _surface;
        var layer = RentLayer(target.Width, target.Height, region);
        try
        {
            _surface = layer;
            CompositeImageOntoSurface(stencil, ctm);
        }
        finally
        {
            _surface = target;
        }

        var width = region.Right - region.Left;
        var coverage = new float[width * (region.Bottom - region.Top)];
        var any = false;
        for (var y = region.Top; y < region.Bottom; y++)
        {
            var row = layer.GetRowSpan(y)[region.Left..region.Right];
            var offset = (y - region.Top) * width;
            for (var x = 0; x < row.Length; x++)
            {
                if (row[x].A != 0)
                {
                    coverage[offset + x] = row[x].A / 255f;
                    any = true;
                }
            }
        }

        ReturnLayer(layer);
        return any ? coverage : null;
    }
}
