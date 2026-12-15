using System.Numerics;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Geometry;
using Kit = DemaConsulting.PdfKit;

namespace DemaConsulting.CanvasNet.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>
    ///     The most pixels of a stencil's region one band paints at once (4 Mpx): bounds the scratch surface (4 bytes
    ///     per pixel) and the coverage (4 bytes per pixel) a stencil needs, whatever the page size. Settable so tests can
    ///     force banding.
    /// </summary>
    internal int StencilBandPixels { get; set; } = 4 * 1024 * 1024;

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
    ///     short is malformed and skipped (see <see cref="DecodeStencilForPaint"/>). The work is charged to the render's
    ///     image work (see <see cref="MaxImageWork"/>) in the order it is done: the painted region first, then the
    ///     declared size, and only then is the stencil decoded and allocated, so a spent limit stops the render before
    ///     any allocation.
    /// </remarks>
    private void KitPaintStencil(in Kit.PdfImageEvent e)
    {
        KitSyncState(e.State);

        // A fill that cannot be resolved, or a pattern that could not be selected, paints nothing, as for a path
        if (!_gs.FillPaintable || (_gs.FillColorSpace.Kind == PdfColorSpace.Family.Pattern && _gs.FillPattern is null))
        {
            return;
        }

        // The pixels the stencil can touch: its footprint limited to the page and the current clip, so a small stencil
        // on a large page costs its own size only, and a stencil wholly outside them is not even decoded
        var ctm = _gs.CurrentTransform;
        var region = ComputeLayerRegion(UnitSquareBounds(ctm));
        if (region.IsEmpty)
        {
            return;
        }

        _kitBudget!.ChargeImageWork((long)(region.Right - region.Left) * (region.Bottom - region.Top));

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
            PaintStencil(stencil, ctm, region);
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
            // The decoded stencil is charged to the render before it is allocated; an inline image charges in its bridge
            ChargeDeclaredImageWork(e.Dictionary);
            return ToCn(stream);
        }

        return BridgeInlineImage(in e);
    }

    /// <summary>
    ///     Decodes a stencil to a surface that is black and opaque where the stencil marks (a sample of <c>0</c> under
    ///     the default <c>/Decode [0 1]</c>, <c>1</c> under <c>[1 0]</c>) and fully transparent elsewhere.
    /// </summary>
    /// <param name="stencil">The bridged stencil stream.</param>
    /// <returns>The surface, which the caller owns.</returns>
    /// <exception cref="InvalidDataException">
    ///     Thrown when <c>/Width</c> or <c>/Height</c> is not an integral number, when <c>/BitsPerComponent</c> is present
    ///     and is not exactly the number <c>1</c>, when a <c>/ColorSpace</c> is present (a stencil has none), when the
    ///     stencil uses <c>DCTDecode</c> or <c>JPXDecode</c> (not 1-bit codecs), when a <c>CCITTFaxDecode</c> stencil's
    ///     <c>/Columns</c> differs from its <c>/Width</c> or its <c>/Rows</c> exceeds its <c>/Height</c> (the decode
    ///     would allocate more than the declared, charged size), or from the sample pipeline for data that is too short
    ///     or cannot be decoded.
    /// </exception>
    private Surface DecodeStencilForPaint(PdfObject stencil)
    {
        if (stencil.Get("ColorSpace") is not null)
        {
            throw new InvalidDataException("A stencil mask (/ImageMask true) must not have a /ColorSpace.");
        }

        if (new[] { "Width", "Height" }.Any(key => stencil.Get(key) is not null && !IsIntegralEntry(stencil, key, null)))
        {
            throw new InvalidDataException("A stencil mask's /Width and /Height must be integers.");
        }

        if (stencil.Get("BitsPerComponent") is not null && !IsIntegralEntry(stencil, "BitsPerComponent", 1))
        {
            throw new InvalidDataException("A stencil mask (/ImageMask true) must have /BitsPerComponent 1.");
        }

        var (filterNames, filterParms) = ResolveFilterPipeline(stencil);
        if (filterNames.Contains("DCTDecode") || filterNames.Contains("JPXDecode"))
        {
            throw new InvalidDataException("A stencil mask (/ImageMask true) cannot use the DCTDecode or JPXDecode filter.");
        }

        if (filterNames.Count == 1 && filterNames[0] == "CCITTFaxDecode")
        {
            // The CCITT decoder sizes its buffers from /Columns and /Rows, not /Width and /Height; the declared size is
            // what was charged, so the data must not ask for more
            var parms = filterParms[0];
            var columns = parms is null ? 1728 : GetIntEntry(parms, "Columns", 1728);
            var rows = parms is null ? 0 : GetIntEntry(parms, "Rows", 0);
            if (columns != RequireIntEntry(stencil, "Width") || rows > RequireIntEntry(stencil, "Height"))
            {
                throw new InvalidDataException("A CCITTFaxDecode stencil mask's /Columns must equal its /Width and its /Rows must not exceed its /Height.");
            }
        }

        return DecodeStencilSurface(stencil, null);
    }

    /// <summary>
    ///     Determines whether a dictionary entry is a finite integral number, and equal to <paramref name="expected"/>
    ///     when one is given.
    /// </summary>
    /// <param name="dictionary">The dictionary or stream.</param>
    /// <param name="key">The entry.</param>
    /// <param name="expected">The required value, or <see langword="null"/> for any integer.</param>
    private bool IsIntegralEntry(PdfObject dictionary, string key, int? expected)
    {
        var entry = dictionary.Get(key);
        if (entry is null || Resolve(entry) is not { Kind: PdfKind.Number } number
            || !double.IsFinite(number.Number) || !double.IsInteger(number.Number))
        {
            return false;
        }

        return expected is null || (Math.Abs(number.Number) < int.MaxValue && (int)number.Number == expected.Value);
    }

    /// <summary>
    ///     Applies the current fill paint through <paramref name="stencil"/> placed on the unit square under
    ///     <paramref name="ctm"/>, by the existing fill path: the stencil is resampled onto the device grid exactly as an
    ///     image is (see <see cref="CompositeImageOntoSurface"/>), its coverage becomes a clip combined with the
    ///     current clip, and the region it covers is filled with <see cref="PaintFill"/>, so solid and pattern paint,
    ///     constant opacity, blend mode, soft mask and group compositing all apply as they do to any fill. The
    ///     stencil's own edge is therefore its coverage only: the filled region is a pixel-aligned rectangle, so the
    ///     edge is not attenuated twice. The region (the footprint limited to the page and the clip, charged to the
    ///     render's image work by the caller before the stencil was decoded) is painted in bands of at
    ///     most <see cref="StencilBandPixels"/> pixels.
    /// </summary>
    /// <param name="stencil">The decoded stencil (see <see cref="DecodeStencilForPaint"/>).</param>
    /// <param name="ctm">The matrix mapping the image's unit square to device space.</param>
    /// <param name="region">The pixels the stencil can touch (not empty).</param>
    private void PaintStencil(Surface stencil, Matrix3x2 ctm, LayerRegion region)
    {
        var clip = _gs.Clip;
        var width = region.Right - region.Left;

        // A large region is painted in horizontal bands, so the scratch surface and the coverage never exceed the band size
        var bandRows = Math.Max(1, StencilBandPixels / width);
        for (var top = region.Top; top < region.Bottom; top += bandRows)
        {
            PaintStencilBand(stencil, ctm, new LayerRegion(region.Left, top, region.Right, Math.Min(region.Bottom, top + bandRows)), clip);
        }
    }

    /// <summary>
    ///     Paints one band of a stencil's region: the stencil is drawn with the image compositor onto a scratch surface of
    ///     the band's size and its alpha becomes the coverage of a dense clip, which is combined with the current clip
    ///     while the band's pixel-aligned rectangle is filled with <see cref="PaintFill"/>.
    /// </summary>
    /// <param name="stencil">The decoded stencil.</param>
    /// <param name="ctm">The matrix mapping the image's unit square to device space.</param>
    /// <param name="band">The pixels of this band.</param>
    /// <param name="clip">The clip in effect (restored afterwards).</param>
    private void PaintStencilBand(Surface stencil, Matrix3x2 ctm, LayerRegion band, ClipMask? clip)
    {
        var width = band.Right - band.Left;
        var height = band.Bottom - band.Top;
        float[] coverage;
        using (var scratch = new Surface(width, height))
        {
            var target = _surface;

            // The coverage is computed without the clip (it is combined below, once)
            _gs.Clip = null;
            try
            {
                _surface = scratch;
                CompositeImageOntoSurface(stencil, ctm * Matrix3x2.CreateTranslation(-band.Left, -band.Top));
            }
            finally
            {
                _surface = target;
                _gs.Clip = clip;
            }

            coverage = new float[width * height];
            var any = false;
            for (var y = 0; y < height; y++)
            {
                var row = scratch.GetRowSpan(y);
                for (var x = 0; x < row.Length; x++)
                {
                    if (row[x].A != 0)
                    {
                        coverage[(y * width) + x] = row[x].A / 255f;
                        any = true;
                    }
                }
            }

            if (!any)
            {
                return;
            }
        }

        var mask = ClipMask.FromCoverage(coverage, band.Left, band.Top, width, height, _surface.Width, _surface.Height);
        var area = new PathBuilder()
            .MoveTo(new Vector2(band.Left, band.Top))
            .LineTo(new Vector2(band.Right, band.Top))
            .LineTo(new Vector2(band.Right, band.Bottom))
            .LineTo(new Vector2(band.Left, band.Bottom))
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
}
