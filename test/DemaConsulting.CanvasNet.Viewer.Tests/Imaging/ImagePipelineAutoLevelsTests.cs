using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Viewer.Imaging;

namespace DemaConsulting.CanvasNet.Viewer.Tests.Imaging;

/// <summary>
///     Unit tests for the auto-levels operation of the ImagePipeline unit after a rotation: the corners a rotation or a
///     deskew exposes are left out of the black and white points, however the picture is moved before the auto-levels.
/// </summary>
public class ImagePipelineAutoLevelsTests
{
    /// <summary>The opaque white that fills the corners.</summary>
    private static readonly Rgba32 White = new(255, 255, 255, 255);

    /// <summary>The fully transparent color, the default border of the tests.</summary>
    private static readonly Rgba32 Transparent = new(0, 0, 0, 0);

    /// <summary>The gray of the left half of the test image.</summary>
    private static readonly Rgba32 Dark = new(100, 100, 100, 255);

    /// <summary>The gray of the right half of the test image.</summary>
    private static readonly Rgba32 Light = new(150, 150, 150, 255);

    /// <summary>
    ///     Creates the test image: 60 by 40 pixels, <see cref="Dark"/> on the left half and <see cref="Light"/> on the right.
    /// </summary>
    /// <returns>A new surface.</returns>
    private static Surface TwoGrays()
    {
        var surface = new Surface(60, 40);
        for (var y = 0; y < surface.Height; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                surface[x, y] = x < 30 ? Dark : Light;
            }
        }

        return surface;
    }

    /// <summary>
    ///     Finds the lowest and highest luma level of a surface that is not that of the fill.
    /// </summary>
    /// <param name="surface">The surface, made of the two grays and a white fill (a rotation by the nearest pixel).</param>
    /// <returns>The lowest and the highest level among the pixels that are not the white fill.</returns>
    private static (int Black, int White) PointsOfTheSource(Surface surface)
    {
        var levels = new List<int>();
        for (var y = 0; y < surface.Height; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                if (surface[x, y] != White)
                {
                    levels.Add(Surface.Luma(surface[x, y]));
                }
            }
        }

        return (levels.Min(), levels.Max());
    }

    /// <summary>
    ///     Reads the black and white points that an auto-levels step reported.
    /// </summary>
    /// <param name="step">The step.</param>
    /// <returns>The points.</returns>
    private static (int Black, int White) PointsOf(AppliedOperation step)
    {
        Assert.Equal("auto-levels", step.Op);
        return ((int)step.Fields.Single(f => f.Key == "black").Value, (int)step.Fields.Single(f => f.Key == "white").Value);
    }

    /// <summary>
    ///     Creates a rectangle in pixels.
    /// </summary>
    /// <param name="x">The left edge.</param>
    /// <param name="y">The top edge.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <returns>The region.</returns>
    private static GeometrySpec Pixels(double x, double y, double width, double height)
    {
        return new GeometrySpec(new Dimension(x, false), new Dimension(y, false), new Dimension(width, false), new Dimension(height, false));
    }

    /// <summary>
    ///     Test that the white corners of a rotation are not counted: the points are those of the grays of the picture, the
    ///     grays are stretched to black and white, and the corners stay white.
    /// </summary>
    [Fact]
    public void ImagePipeline_Apply_RotateThenAutoLevels_IgnoresTheFilledCorners()
    {
        // Arrange: two grays turned 30 degrees onto a white fill
        using var input = TwoGrays();
        var rotate = new RotateOperation(30, White, ResamplingMode.Nearest);

        // Act
        using var rotated = ImagePipeline.Apply(input, [rotate], Transparent, out _);
        using var leveled = ImagePipeline.Apply(input, [rotate, new AutoLevelsOperation(0)], Transparent, out var applied);

        // Assert: the points are the two grays; counting the corners (the plain operation) would make 255 the white point
        Assert.Equal((100, 150), PointsOf(applied[1]));
        using var counted = rotated.Clone();
        Assert.Equal((100, 255), counted.AutoLevels(0));
        var colors = new HashSet<Rgba32>();
        for (var y = 0; y < leveled.Height; y++)
        {
            for (var x = 0; x < leveled.Width; x++)
            {
                colors.Add(leveled[x, y]);
            }
        }

        Assert.Equal(new HashSet<Rgba32> { new(0, 0, 0, 255), White }, colors);
        Assert.Equal(White, leveled[0, 0]);
    }

    /// <summary>
    ///     Test that the corners of a rotation are left out however the picture is moved before the auto-levels: a crop, a
    ///     flip, a resize, and a quarter turn.
    /// </summary>
    [Fact]
    public void ImagePipeline_Apply_RotateMoveThenAutoLevels_FollowsTheCornersThroughTheMoves()
    {
        // Arrange: the corners are in the top-left region of the crop and, after a flip and a quarter turn, elsewhere
        using var input = TwoGrays();
        IImageOperation[] moves =
        [
            new RotateOperation(30, White, ResamplingMode.Nearest),
            new CropOperation(Pixels(0, 0, 50, 40)),
            new FlipOperation(FlipAxis.Horizontal),
            new ResizeOperation(40, 30, ResamplingMode.Nearest),
            new RotateOperation(90)
        ];

        // Act
        using var moved = ImagePipeline.Apply(input, moves, Transparent, out _);
        using var leveled = ImagePipeline.Apply(input, [.. moves, new AutoLevelsOperation(0)], Transparent, out var applied);

        // Assert: the points are the lowest and highest gray left in the moved picture, not the white corners
        var expected = PointsOfTheSource(moved);
        Assert.Contains(White, Enumerate(moved));
        Assert.Equal(expected, PointsOf(applied[^1]));
        Assert.Equal((100, 150), expected);
        Assert.Equal(moved.Width, leveled.Width);
    }

    /// <summary>
    ///     Test that a border added by a pad is counted: it is a color the user chose, not fill exposed by the rotation.
    /// </summary>
    [Fact]
    public void ImagePipeline_Apply_RotatePadThenAutoLevels_CountsTheBorder()
    {
        // Arrange: a border darker than both grays
        using var input = TwoGrays();
        var border = new Rgba32(20, 20, 20, 255);

        // Act
        using var leveled = ImagePipeline.Apply(
            input,
            [new RotateOperation(30, White, ResamplingMode.Nearest), new PadOperation(new PadSpec(5, 5, 5, 5), border), new AutoLevelsOperation(0)],
            Transparent,
            out var applied);

        // Assert: the black point is the border, the white point is a gray of the picture and not the corners
        Assert.Equal((20, 150), PointsOf(applied[2]));
        Assert.NotNull(leveled);
    }

    /// <summary>
    ///     Test that an auto-levels before a rotation, and a rotation by a right angle, expose no fill and count every pixel.
    /// </summary>
    [Fact]
    public void ImagePipeline_Apply_NoFillExposed_CountsEveryPixel()
    {
        // Arrange
        using var input = TwoGrays();

        // Act: a quarter turn exposes nothing; an auto-levels before a rotation has no corners to ignore
        ImagePipeline.Apply(input, [new RotateOperation(90, White), new AutoLevelsOperation(0)], Transparent, out var quarter).Dispose();
        ImagePipeline.Apply(input, [new AutoLevelsOperation(0), new RotateOperation(30, White, ResamplingMode.Nearest)], Transparent, out var before).Dispose();

        // Assert
        Assert.Equal((100, 150), PointsOf(quarter[1]));
        Assert.Equal((100, 150), PointsOf(before[0]));
    }

    /// <summary>
    ///     Test that the corners exposed by a deskew are left out of the auto-levels.
    /// </summary>
    [Fact]
    public void ImagePipeline_Apply_DeskewThenAutoLevels_IgnoresTheFilledCorners()
    {
        // Arrange: dark lines on gray paper, skewed by 4 degrees; a deskew fills the corners with white (the paper is opaque)
        using var level = new Surface(240, 240);
        level.Clear(new Rgba32(200, 200, 200, 255));
        for (var top = 10; top < 230; top += 14)
        {
            for (var y = top; y < top + 5; y++)
            {
                for (var x = 10; x < 230; x++)
                {
                    level[x, y] = new Rgba32(50, 50, 50, 255);
                }
            }
        }

        using var skewed = level.RotateArbitrary(4, new Rgba32(200, 200, 200, 255), true);

        // Act
        using var leveled = ImagePipeline.Apply(skewed, [new DeskewOperation(null, ResamplingMode.Nearest), new AutoLevelsOperation(0)], Transparent, out var applied);

        // Assert: the skew was corrected, and the points are those of the paper and the lines, not the white corners
        Assert.Equal("deskew", applied[0].Op);
        Assert.True((bool)applied[0].Fields.Single(f => f.Key == "applied").Value);
        Assert.Equal((50, 200), PointsOf(applied[1]));
        Assert.Equal(White, leveled[0, 0]);
    }

    /// <summary>
    ///     Lists the pixels of a surface.
    /// </summary>
    /// <param name="surface">The surface.</param>
    /// <returns>The pixels, row by row.</returns>
    private static IEnumerable<Rgba32> Enumerate(Surface surface)
    {
        for (var y = 0; y < surface.Height; y++)
        {
            for (var x = 0; x < surface.Width; x++)
            {
                yield return surface[x, y];
            }
        }
    }
}
