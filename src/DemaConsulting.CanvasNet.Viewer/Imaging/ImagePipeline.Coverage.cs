using DemaConsulting.CanvasNet.Canvas;

namespace DemaConsulting.CanvasNet.Viewer.Imaging;

/// <summary>
///     The part of the pipeline that remembers which pixels a rotation filled in.
/// </summary>
public static partial class ImagePipeline
{
    /// <summary>
    ///     Follows the pixels that came from the source through the geometry of the pipeline, so that auto-levels can
    ///     leave out the corners a rotation exposed.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The mask is a surface the size of the picture: opaque where the pixel came from the source, transparent
    ///         where a rotation filled it in. There is no mask (<see cref="Mask"/> is <see langword="null"/>) until the
    ///         first rotation by an angle that is not a multiple of 90 degrees, so a pipeline that exposes no fill pays
    ///         nothing. The rotation turns the mask with the same angle and filter as the picture; the operations that
    ///         move or resample pixels (crop, resize, fit, flip, quarter turns, pad, and trim) are applied to the mask
    ///         exactly as they are to the picture, and the operations that only change colors leave it alone. A border
    ///         added by a pad counts as covered: it is a color the user chose, not an exposure of the rotation.
    ///     </para>
    ///     <para>
    ///         A pixel is covered when its alpha in the mask is fully opaque, so a pixel that a bilinear rotation, or a
    ///         later resampling, blended with the fill is left out as well.
    ///     </para>
    /// </remarks>
    private sealed class FillCoverage : IDisposable
    {
        /// <summary>The color of a pixel that came from the source.</summary>
        private static readonly Rgba32 Covered = new(255, 255, 255, 255);

        /// <summary>The mask, or <see langword="null"/> while no fill has been exposed.</summary>
        private Surface? _mask;

        /// <summary>
        ///     Gets the mask of the pixels that came from the source: opaque where covered. <see langword="null"/> when no
        ///     rotation has exposed any fill (every pixel is covered).
        /// </summary>
        public Surface? Mask => _mask;

        /// <summary>
        ///     Counts the luma levels of the covered pixels of a surface.
        /// </summary>
        /// <param name="surface">The surface.</param>
        /// <param name="mask">The mask of the surface, of the same size.</param>
        /// <returns>The 256 counts of the luma levels of the pixels whose mask pixel is opaque.</returns>
        /// <exception cref="InvalidOperationException">Thrown when the mask does not have the size of the surface.</exception>
        public static long[] CoveredHistogram(Surface surface, Surface mask)
        {
            if (mask.Width != surface.Width || mask.Height != surface.Height)
            {
                throw new InvalidOperationException("The coverage mask does not have the size of the image.");
            }

            var histogram = new long[256];
            for (var y = 0; y < surface.Height; y++)
            {
                var pixels = surface.GetRowSpan(y);
                var covered = mask.GetRowSpan(y);
                for (var x = 0; x < pixels.Length; x++)
                {
                    if (covered[x].A == 255)
                    {
                        histogram[Surface.Luma(pixels[x])]++;
                    }
                }
            }

            return histogram;
        }

        /// <summary>
        ///     Records a rotation by an angle that is not a multiple of 90 degrees.
        /// </summary>
        /// <param name="source">The surface that was rotated.</param>
        /// <param name="degrees">The angle of the rotation, clockwise.</param>
        /// <param name="nearest"><see langword="true"/> when the rotation copied the nearest pixel.</param>
        public void Rotated(Surface source, double degrees, bool nearest)
        {
            // Everything of the source is covered until the first rotation; the mask turns like the picture, with a
            // transparent fill
            using var all = _mask is null ? NewCovered(source.Width, source.Height) : null;
            var rotated = (_mask ?? all!).RotateArbitrary(degrees, default, nearest);
            _mask?.Dispose();
            _mask = rotated;
        }

        /// <summary>
        ///     Moves the mask through an operation that has just been applied to the picture.
        /// </summary>
        /// <param name="operation">The operation.</param>
        /// <param name="step">What the operation reported; the box of a trim is read from it.</param>
        /// <remarks>
        ///     Nothing happens before a rotation has exposed fill. A rotation by an arbitrary angle and a deskew are
        ///     recorded by <see cref="Rotated"/> when they run, and the operations that change only colors leave the
        ///     mask alone.
        /// </remarks>
        public void Follow(IImageOperation operation, AppliedOperation step)
        {
            if (_mask is null)
            {
                return;
            }

            var next = operation switch
            {
                CropOperation crop => ApplyCrop(_mask, crop).Item1,
                ResizeOperation resize => ApplyResize(_mask, resize).Item1,
                FitOperation fit => ApplyFit(_mask, fit).Item1,
                RotateOperation rotate when IsRightAngle(rotate.Degrees) => ApplyRotate(_mask, rotate, null, null).Item1,
                FlipOperation flip => ApplyFlip(_mask, flip).Item1,
                PadOperation pad => ApplyPad(_mask, pad with { Color = Covered }, Covered).Item1,
                TrimOperation => _mask.Crop(Field(step, "x"), Field(step, "y"), Field(step, "width"), Field(step, "height")),
                _ => null
            };

            if (next is not null)
            {
                _mask.Dispose();
                _mask = next;
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            _mask?.Dispose();
            _mask = null;
        }

        /// <summary>
        ///     Creates a mask that covers every pixel.
        /// </summary>
        /// <param name="width">The width.</param>
        /// <param name="height">The height.</param>
        /// <returns>The mask.</returns>
        private static Surface NewCovered(int width, int height)
        {
            var mask = new Surface(width, height);
            mask.Clear(Covered);
            return mask;
        }

        /// <summary>
        ///     Reads an integer field of a step.
        /// </summary>
        /// <param name="step">The description of what an operation did.</param>
        /// <param name="name">The name of the field.</param>
        /// <returns>The value.</returns>
        private static int Field(AppliedOperation step, string name)
        {
            return Convert.ToInt32(step.Fields.First(f => f.Key == name).Value, System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
