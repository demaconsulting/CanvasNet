using System.Runtime.InteropServices;
using DemaConsulting.CanvasNet.Canvas;

namespace DemaConsulting.CanvasNet.Pdf;

/// <summary>
///     The pixels of one decoded PDF image: either a <see cref="Canvas.Surface"/> (what the page renderer composites, so it
///     keeps the <see cref="Canvas.Surface.MaxDimension"/> ceiling) or, for <see cref="PdfImageDecoder"/>, a plain row-major
///     array of RGBA pixels that has no limit per side, only on the total pixel count.
/// </summary>
/// <remarks>
///     A decoded image is written to a file and never composited onto a page, so it does not need a surface and must not be
///     held to the surface's per-side ceiling. Both kinds are read and written one row at a time through
///     <see cref="GetRowSpan"/>, which is what the shared sample pipeline does, so one conversion serves both. A large
///     raster holds four bytes per pixel in one array, so its size is bounded by <see cref="MaxLargePixels"/> as well as by
///     the caller's pixel limit, and is checked before anything is allocated. Not thread-safe.
/// </remarks>
internal sealed class ImageRaster : IDisposable
{
    /// <summary>
    ///     The largest pixel count a large raster can have: the most four-byte pixels (and, with them, the four one-byte
    ///     samples of a CMYK image) a single array can hold.
    /// </summary>
    internal const long MaxLargePixels = 2_147_483_591L / 4;

    private readonly Surface? _surface;
    private readonly Rgba32[]? _pixels;

    /// <summary>Wraps a surface.</summary>
    private ImageRaster(Surface surface)
    {
        _surface = surface;
        Width = surface.Width;
        Height = surface.Height;
    }

    /// <summary>Wraps a pixel array of <c>width * height</c> pixels.</summary>
    private ImageRaster(int width, int height, Rgba32[] pixels)
    {
        _pixels = pixels;
        Width = width;
        Height = height;
    }

    /// <summary>Gets the width in pixels.</summary>
    internal int Width { get; }

    /// <summary>Gets the height in pixels.</summary>
    internal int Height { get; }

    /// <summary>
    ///     Gets the surface of a raster created by <see cref="Create"/> with <c>large: false</c>; the caller of the render
    ///     path takes it over.
    /// </summary>
    /// <exception cref="InvalidOperationException">The raster is not surface-backed.</exception>
    internal Surface Surface => _surface ?? throw new InvalidOperationException("The raster is not backed by a surface.");

    /// <summary>Gets or sets the pixel at a position; prefer <see cref="GetRowSpan"/> in loops.</summary>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    internal Rgba32 this[int x, int y]
    {
        get => GetRowSpan(y)[x];
        set => GetRowSpan(y)[x] = value;
    }

    /// <summary>Creates an all-transparent raster.</summary>
    /// <param name="width">The width in pixels, at least one.</param>
    /// <param name="height">The height in pixels, at least one.</param>
    /// <param name="large">
    ///     <see langword="false"/> for a surface-backed raster (at most <see cref="Canvas.Surface.MaxDimension"/> per side),
    ///     <see langword="true"/> for an array-backed one (at most <see cref="MaxLargePixels"/> pixels).
    /// </param>
    /// <returns>The raster; the caller owns it.</returns>
    /// <exception cref="PdfDocument.PdfImageTooLargeException">A large raster would have more than <see cref="MaxLargePixels"/> pixels.</exception>
    internal static ImageRaster Create(int width, int height, bool large)
    {
        if (!large)
        {
            return new ImageRaster(new Surface(width, height));
        }

        if ((long)width * height > MaxLargePixels)
        {
            throw new PdfDocument.PdfImageTooLargeException(
                $"The image is {width} x {height} pixels; the decoder holds at most {MaxLargePixels} pixels of one image.");
        }

        return new ImageRaster(width, height, new Rgba32[width * height]);
    }

    /// <summary>Gets the pixels of one row.</summary>
    /// <param name="y">The row, from <c>0</c> to <c>Height - 1</c>.</param>
    /// <returns>A span of <see cref="Width"/> pixels over the raster's own storage.</returns>
    internal Span<Rgba32> GetRowSpan(int y)
    {
        if (_surface is not null)
        {
            return _surface.GetRowSpan(y);
        }

        if ((uint)y >= (uint)Height)
        {
            throw new ArgumentOutOfRangeException(nameof(y));
        }

        return _pixels.AsSpan(y * Width, Width);
    }

    /// <summary>Gets the pixels of one row as RGBA bytes (four bytes per pixel), the form the PNG writer takes.</summary>
    /// <param name="y">The row, from <c>0</c> to <c>Height - 1</c>.</param>
    /// <returns>A span of <c>Width * 4</c> bytes over the raster's own storage.</returns>
    internal ReadOnlySpan<byte> GetRowBytes(int y) => MemoryMarshal.AsBytes(GetRowSpan(y));

    /// <summary>Releases the surface of a surface-backed raster; an array-backed one is left to the garbage collector.</summary>
    public void Dispose() => _surface?.Dispose();
}
