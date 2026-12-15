using DemaConsulting.CanvasNet.Canvas;

namespace DemaConsulting.CanvasNet.Pdf;

/// <summary>
///     The soft-mask scaling of the decode-for-export side of the image pipeline: multiplying a soft mask into the
///     alpha channel of an image whose pixel grid differs from the mask's, for images and masks of any size.
/// </summary>
public sealed partial class PdfDocument
{
    /// <summary>One piece of one axis of a tiled mask scaling: which output pixels it fills and which source pixels it reads.</summary>
    /// <param name="Start">The first output (image) pixel of the tile.</param>
    /// <param name="Count">The number of output pixels of the tile.</param>
    /// <param name="CropStart">The first source (mask) pixel the tile reads.</param>
    /// <param name="CropCount">The number of source pixels the tile reads.</param>
    /// <param name="WindowStart">The source coordinate, relative to <paramref name="CropStart"/>, of the tile's leading edge.</param>
    /// <param name="WindowExtent">The source length the tile's output pixels cover.</param>
    private readonly record struct MaskAxisTile(int Start, int Count, int CropStart, int CropCount, double WindowStart, double WindowExtent);

    /// <summary>
    ///     Multiplies the alpha channel of <paramref name="image"/>, in place, by the opacity (the red channel of the
    ///     DeviceGray-decoded mask) of <paramref name="mask"/>. A mask on a different pixel grid is first resampled to the
    ///     image's grid with the same bilinear resampling the renderer uses.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The resampling engine works on surfaces, which are limited per side, so an image or mask larger than a surface
    ///         is resampled tile by tile: each tile of the output is computed from the part of the mask it needs (its source
    ///         span plus the filter's reach, so a tile's pixels equal what one whole-image resampling would give) and
    ///         multiplied in straight away. Only one tile of each is held at a time, so the memory beyond the two rasters
    ///         themselves is bounded by the surface size, however large the image is. When both grids fit a surface
    ///         there is exactly one tile and the result is that of <see cref="Surface.Resize"/>.
    ///     </para>
    /// </remarks>
    /// <param name="image">The image; its alpha channel is modified in place.</param>
    /// <param name="mask">The decoded mask (opaque gray).</param>
    /// <param name="export">The report and token of the export.</param>
    /// <param name="tileLimit">The largest tile or source span of one resampling, in pixels per side; a surface's size, unless a test makes it smaller to force tiling.</param>
    /// <exception cref="InvalidDataException">The mask is so much larger or smaller than the image that one output pixel cannot be computed within a tile.</exception>
    internal static void ApplySoftMaskOpacity(
        ImageRaster image, ImageRaster mask, ImageExportContext export, int tileLimit = Surface.MaxDimension)
    {
        // The same grid: the mask's opacity multiplies the image's alpha pixel by pixel
        if (mask.Width == image.Width && mask.Height == image.Height)
        {
            for (var y = 0; y < image.Height; y++)
            {
                MultiplyAlpha(image.GetRowSpan(y), mask.GetRowSpan(y));
            }

            return;
        }

        // A different grid: resample the mask to the image's grid tile by tile (see the remarks)
        var columnTiles = PlanMaskAxis(mask.Width, image.Width, tileLimit);
        var rowTiles = PlanMaskAxis(mask.Height, image.Height, tileLimit);
        foreach (var rowTile in rowTiles)
        {
            foreach (var columnTile in columnTiles)
            {
                export.ThrowIfCancelled();
                using var crop = CropMask(mask, columnTile, rowTile);
                using var scaled = SurfaceResampler.Resample(
                    crop,
                    new SurfaceResampler.AxisWindow(columnTile.WindowStart, columnTile.WindowExtent),
                    new SurfaceResampler.AxisWindow(rowTile.WindowStart, rowTile.WindowExtent),
                    columnTile.Count,
                    rowTile.Count,
                    ResamplingMode.Bilinear);
                for (var r = 0; r < rowTile.Count; r++)
                {
                    MultiplyAlpha(image.GetRowSpan(rowTile.Start + r).Slice(columnTile.Start, columnTile.Count), scaled.GetRowSpan(r));
                }
            }
        }
    }

    /// <summary>Multiplies the alpha of each pixel of a row by the red channel (the opacity) of the mask pixel beside it.</summary>
    /// <param name="pixels">The image pixels; their alpha is modified.</param>
    /// <param name="mask">The mask pixels, at least as many as <paramref name="pixels"/>.</param>
    private static void MultiplyAlpha(Span<Rgba32> pixels, ReadOnlySpan<Rgba32> mask)
    {
        for (var x = 0; x < pixels.Length; x++)
        {
            pixels[x].A = (byte)(((pixels[x].A * mask[x].R) + 127) / 255);
        }
    }

    /// <summary>Copies the part of the mask one tile reads into a surface.</summary>
    private static Surface CropMask(ImageRaster mask, MaskAxisTile columns, MaskAxisTile rows)
    {
        var crop = new Surface(columns.CropCount, rows.CropCount);
        for (var r = 0; r < rows.CropCount; r++)
        {
            mask.GetRowSpan(rows.CropStart + r).Slice(columns.CropStart, columns.CropCount).CopyTo(crop.GetRowSpan(r));
        }

        return crop;
    }

    /// <summary>
    ///     Plans the tiles of one axis of a mask scaling: the whole axis as one tile when both the mask and the image fit a
    ///     surface on it, otherwise tiles of output pixels whose source span (with the filter's reach on either side) fits a
    ///     surface.
    /// </summary>
    /// <param name="sourceSize">The mask's size along the axis.</param>
    /// <param name="targetSize">The image's size along the axis.</param>
    /// <param name="limit">The largest tile or source span in pixels.</param>
    /// <returns>The tiles, in order, covering all <paramref name="targetSize"/> output pixels.</returns>
    /// <exception cref="InvalidDataException">One output pixel needs more source pixels than a surface holds.</exception>
    private static List<MaskAxisTile> PlanMaskAxis(int sourceSize, int targetSize, int limit)
    {
        if (sourceSize <= limit && targetSize <= limit)
        {
            return [new MaskAxisTile(0, targetSize, 0, sourceSize, 0, sourceSize)];
        }

        // Source pixels per output pixel. The bilinear filter reaches max(1, step) source pixels to either side of an
        // output pixel's center; the margin adds slack for the rounding of the span to whole pixels
        var step = (double)sourceSize / targetSize;
        var margin = (int)Math.Ceiling(Math.Max(1.0, step)) + 2;
        var tileSize = (int)Math.Min(limit, Math.Floor((limit - (2.0 * margin) - 2.0) / step));
        if (tileSize < 1)
        {
            throw new InvalidDataException(
                $"The mask ({sourceSize} pixels) and the image ({targetSize} pixels) differ too much in size to scale the mask.");
        }

        var tiles = new List<MaskAxisTile>();
        for (var start = 0; start < targetSize; start += tileSize)
        {
            var count = Math.Min(tileSize, targetSize - start);
            var windowStart = (double)start * sourceSize / targetSize;
            var windowExtent = (double)count * sourceSize / targetSize;
            var cropStart = (int)Math.Max(0, Math.Floor(windowStart) - margin);
            var cropEnd = (int)Math.Min(sourceSize - 1, Math.Ceiling(windowStart + windowExtent) + margin);
            tiles.Add(new MaskAxisTile(start, count, cropStart, cropEnd - cropStart + 1, windowStart - cropStart, windowExtent));
        }

        return tiles;
    }
}
