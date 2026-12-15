using System.Numerics;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Geometry;
using Path = DemaConsulting.CanvasNet.Geometry.Path;

namespace DemaConsulting.CanvasNet.Tests.Drawing;

/// <summary>
///     Unit tests for <see cref="ClipMask"/>.
/// </summary>
public class ClipMaskTests
{
    /// <summary>
    ///     Proves <see cref="ClipMask.Bounds"/> reports the clip path's own whole-pixel bounding
    ///     box, not the full device extent.
    /// </summary>
    [Fact]
    public void ClipMask_Bounds_SmallRectangle_ReportsPathBoundingBox()
    {
        // Arrange: a rectangle from (2.5, 3) to (6, 7) on a 100x100 extent
        var path = new PathBuilder()
            .MoveTo(new Vector2(2.5f, 3))
            .LineTo(new Vector2(6, 3))
            .LineTo(new Vector2(6, 7))
            .LineTo(new Vector2(2.5f, 7))
            .Close()
            .Build();

        // Act
        var bounds = ClipMask.FromPath(path, FillRule.NonZero, 100, 100).Bounds;

        // Assert: outward-rounded to whole pixels
        Assert.Equal(2f, bounds.Left);
        Assert.Equal(3f, bounds.Top);
        Assert.Equal(6f, bounds.Right);
        Assert.Equal(7f, bounds.Bottom);
    }

    /// <summary>
    ///     Proves that <see cref="ClipMask.FromPath"/> rasterizes an axis-aligned rectangle's
    ///     coverage identically to the way <see cref="PathFiller"/> itself would fill it: fully
    ///     opaque (coverage <c>1f</c>) strictly inside, and zero outside.
    /// </summary>
    [Fact]
    public void ClipMask_FromPath_AxisAlignedRectangle_InteriorFullCoverageExteriorZero()
    {
        // Arrange: a rectangle from (2, 2) to (6, 6) on a 10x10 extent
        var path = new PathBuilder()
            .MoveTo(new Vector2(2, 2))
            .LineTo(new Vector2(6, 2))
            .LineTo(new Vector2(6, 6))
            .LineTo(new Vector2(2, 6))
            .Close()
            .Build();

        // Act
        var mask = ClipMask.FromPath(path, FillRule.NonZero, 10, 10);

        // Assert: interior pixel fully covered
        Assert.Equal(1f, mask.GetCoverage(3, 3));

        // Assert: exterior pixel not covered
        Assert.Equal(0f, mask.GetCoverage(8, 8));

        // Assert: dimensions match the requested extent
        Assert.Equal(10, mask.Width);
        Assert.Equal(10, mask.Height);
    }

    /// <summary>
    ///     Proves that <see cref="ClipMask.FromPath"/> interprets two identically wound,
    ///     overlapping rectangles differently under <see cref="FillRule.NonZero"/> (overlap
    ///     remains covered) versus <see cref="FillRule.EvenOdd"/> (overlap becomes a hole), the
    ///     same divergence <see cref="PathFiller"/> itself exhibits for ordinary fills.
    /// </summary>
    [Fact]
    public void ClipMask_FromPath_OverlappingSameWoundRectangles_NonZeroVsEvenOddDiverge()
    {
        // Arrange: two identically wound, integer-aligned, overlapping 4x4 rectangles on a 8x8
        // extent, so the overlap pixel has an exact (non-antialiased) winding count of 2
        Path BuildOverlappingRectangles()
        {
            var builder = new PathBuilder();
            builder.MoveTo(new Vector2(0, 0)).LineTo(new Vector2(4, 0)).LineTo(new Vector2(4, 4)).LineTo(new Vector2(0, 4)).Close();
            builder.MoveTo(new Vector2(2, 2)).LineTo(new Vector2(6, 2)).LineTo(new Vector2(6, 6)).LineTo(new Vector2(2, 6)).Close();
            return builder.Build();
        }

        var path = BuildOverlappingRectangles();

        // Act
        var nonZeroMask = ClipMask.FromPath(path, FillRule.NonZero, 8, 8);
        var evenOddMask = ClipMask.FromPath(path, FillRule.EvenOdd, 8, 8);

        // Assert: NonZero keeps the overlap (winding 2) fully covered
        Assert.Equal(1f, nonZeroMask.GetCoverage(3, 3));

        // Assert: EvenOdd folds the overlap (winding 2) to a hole
        Assert.Equal(0f, evenOddMask.GetCoverage(3, 3));

        // Assert: both rules agree the non-overlapping region (winding 1) is covered
        Assert.Equal(1f, nonZeroMask.GetCoverage(1, 1));
        Assert.Equal(1f, evenOddMask.GetCoverage(1, 1));
    }

    /// <summary>
    ///     Proves that <see cref="ClipMask.FromPath"/> throws <see cref="ArgumentNullException"/>
    ///     when the path argument is <see langword="null"/>.
    /// </summary>
    [Fact]
    public void ClipMask_FromPath_NullPath_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => ClipMask.FromPath(null!, FillRule.NonZero, 4, 4));
    }

    /// <summary>
    ///     Proves that <see cref="ClipMask.FromPath"/> throws <see cref="ArgumentOutOfRangeException"/>
    ///     when <c>width</c> is not greater than zero.
    /// </summary>
    [Fact]
    public void ClipMask_FromPath_NonPositiveWidth_ThrowsArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ClipMask.FromPath(Path.Empty, FillRule.NonZero, 0, 4));
    }

    /// <summary>
    ///     Proves that <see cref="ClipMask.FromPath"/> throws <see cref="ArgumentOutOfRangeException"/>
    ///     when <c>height</c> is not greater than zero.
    /// </summary>
    [Fact]
    public void ClipMask_FromPath_NonPositiveHeight_ThrowsArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ClipMask.FromPath(Path.Empty, FillRule.NonZero, 4, 0));
    }

    /// <summary>
    ///     Proves that <see cref="ClipMask.FromPath"/> with an empty path produces an all-zero
    ///     coverage mask spanning the requested extent, rather than throwing.
    /// </summary>
    [Fact]
    public void ClipMask_FromPath_EmptyPath_AllZeroCoverage()
    {
        var mask = ClipMask.FromPath(Path.Empty, FillRule.NonZero, 4, 4);

        Assert.Equal(0f, mask.GetCoverage(0, 0));
        Assert.Equal(0f, mask.GetCoverage(3, 3));
    }

    /// <summary>
    ///     Proves that <see cref="ClipMask.Intersect"/> returns a new mask whose coverage at
    ///     every pixel is the elementwise product of the two operands' own coverage, computing
    ///     the geometric intersection of two overlapping (but not identical) rectangles.
    /// </summary>
    [Fact]
    public void ClipMask_Intersect_OverlappingRectangles_ProducesGeometricIntersection()
    {
        // Arrange: rect A = (0,0)-(5,5), rect B = (3,3)-(8,8), both on a 8x8 extent
        var pathA = new PathBuilder()
            .MoveTo(new Vector2(0, 0)).LineTo(new Vector2(5, 0)).LineTo(new Vector2(5, 5)).LineTo(new Vector2(0, 5))
            .Close().Build();
        var pathB = new PathBuilder()
            .MoveTo(new Vector2(3, 3)).LineTo(new Vector2(8, 3)).LineTo(new Vector2(8, 8)).LineTo(new Vector2(3, 8))
            .Close().Build();
        var maskA = ClipMask.FromPath(pathA, FillRule.NonZero, 8, 8);
        var maskB = ClipMask.FromPath(pathB, FillRule.NonZero, 8, 8);

        // Act
        var intersected = maskA.Intersect(maskB);

        // Assert: pixel in the geometric overlap (A ∩ B) is covered
        Assert.Equal(1f, intersected.GetCoverage(4, 4));

        // Assert: pixel only in A (not B) is not covered by the intersection
        Assert.Equal(0f, intersected.GetCoverage(1, 1));

        // Assert: pixel only in B (not A) is not covered by the intersection
        Assert.Equal(0f, intersected.GetCoverage(6, 6));

        // Assert: pixel in neither remains uncovered
        Assert.Equal(0f, intersected.GetCoverage(7, 1));
    }

    /// <summary>
    ///     Proves that <see cref="ClipMask.Intersect"/> never mutates either operand - both
    ///     masks retain their own original, pre-intersection coverage after the call.
    /// </summary>
    [Fact]
    public void ClipMask_Intersect_DoesNotMutateEitherOperand()
    {
        var pathA = new PathBuilder()
            .MoveTo(new Vector2(0, 0)).LineTo(new Vector2(5, 0)).LineTo(new Vector2(5, 5)).LineTo(new Vector2(0, 5))
            .Close().Build();
        var pathB = new PathBuilder()
            .MoveTo(new Vector2(3, 3)).LineTo(new Vector2(8, 3)).LineTo(new Vector2(8, 8)).LineTo(new Vector2(3, 8))
            .Close().Build();
        var maskA = ClipMask.FromPath(pathA, FillRule.NonZero, 8, 8);
        var maskB = ClipMask.FromPath(pathB, FillRule.NonZero, 8, 8);

        _ = maskA.Intersect(maskB);

        // Assert: maskA still reports its own, unmodified full coverage at (1, 1)
        Assert.Equal(1f, maskA.GetCoverage(1, 1));

        // Assert: maskB still reports its own, unmodified full coverage at (6, 6)
        Assert.Equal(1f, maskB.GetCoverage(6, 6));
    }

    /// <summary>
    ///     Proves that <see cref="ClipMask.Intersect"/> throws <see cref="ArgumentNullException"/>
    ///     when the other mask argument is <see langword="null"/>.
    /// </summary>
    [Fact]
    public void ClipMask_Intersect_NullOther_ThrowsArgumentNullException()
    {
        var mask = ClipMask.FromPath(Path.Empty, FillRule.NonZero, 4, 4);

        Assert.Throws<ArgumentNullException>(() => mask.Intersect(null!));
    }

    /// <summary>
    ///     Proves that <see cref="ClipMask.Intersect"/> throws <see cref="ArgumentException"/>
    ///     when the two masks cover different device pixel extents.
    /// </summary>
    [Fact]
    public void ClipMask_Intersect_MismatchedExtents_ThrowsArgumentException()
    {
        var maskA = ClipMask.FromPath(Path.Empty, FillRule.NonZero, 4, 4);
        var maskB = ClipMask.FromPath(Path.Empty, FillRule.NonZero, 8, 8);

        Assert.Throws<ArgumentException>(() => maskA.Intersect(maskB));
    }

    /// <summary>
    ///     Proves that <see cref="ClipMask.GetCoverage"/> returns <c>0f</c> for coordinates
    ///     outside the mask's own <see cref="ClipMask.Width"/> x <see cref="ClipMask.Height"/>
    ///     extent, including negative coordinates, rather than throwing.
    /// </summary>
    [Fact]
    public void ClipMask_GetCoverage_OutOfBoundsCoordinates_ReturnsZero()
    {
        var path = new PathBuilder()
            .MoveTo(new Vector2(0, 0)).LineTo(new Vector2(4, 0)).LineTo(new Vector2(4, 4)).LineTo(new Vector2(0, 4))
            .Close().Build();
        var mask = ClipMask.FromPath(path, FillRule.NonZero, 4, 4);

        Assert.Equal(0f, mask.GetCoverage(-1, 0));
        Assert.Equal(0f, mask.GetCoverage(0, -1));
        Assert.Equal(0f, mask.GetCoverage(4, 0));
        Assert.Equal(0f, mask.GetCoverage(0, 4));
    }

    #region Analytic rectangle representation

    private static Path RectPath(float l, float t, float r, float b)
        => new PathBuilder()
            .MoveTo(new Vector2(l, t)).LineTo(new Vector2(r, t)).LineTo(new Vector2(r, b)).LineTo(new Vector2(l, b))
            .Close().Build();

    private static Path CirclePath(float cx, float cy, float radius)
    {
        var builder = new PathBuilder();
        const int segments = 24;
        for (var i = 0; i < segments; i++)
        {
            var angle = i * 2f * MathF.PI / segments;
            var p = new Vector2(cx + (radius * MathF.Cos(angle)), cy + (radius * MathF.Sin(angle)));
            _ = i == 0 ? builder.MoveTo(p) : builder.LineTo(p);
        }

        return builder.Close().Build();
    }

    private static void AssertSameCoverage(ClipMask expected, ClipMask actual, int width, int height)
    {
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                Assert.Equal(expected.GetCoverage(x, y), actual.GetCoverage(x, y), 1e-4f);
            }
        }
    }

    /// <summary>Proves an axis-aligned rectangle is represented analytically and matches the dense reference.</summary>
    [Fact]
    public void ClipMask_FromPath_AxisAlignedRectangle_IsRectangleMatchingDenseReference()
    {
        var path = RectPath(10.25f, 20.5f, 40.75f, 50.25f);

        var mask = ClipMask.FromPath(path, FillRule.NonZero, 64, 64);
        var reference = ClipMask.FromPathDense(path, FillRule.NonZero, 64, 64);

        Assert.True(mask.IsRectangle);
        Assert.False(reference.IsRectangle);
        AssertSameCoverage(reference, mask, 64, 64);
    }

    /// <summary>Proves fractional edges give fractional boundary coverage.</summary>
    [Fact]
    public void ClipMask_FromPath_FractionalEdges_BoundaryCoverageIsFractional()
    {
        var mask = ClipMask.FromPath(RectPath(10.25f, 20.5f, 40.75f, 50.25f), FillRule.NonZero, 64, 64);

        Assert.Equal(0.75f, mask.GetCoverage(10, 30), 1e-4f);
        Assert.Equal(0.75f, mask.GetCoverage(40, 30), 1e-4f);
        Assert.Equal(0.5f, mask.GetCoverage(20, 20), 1e-4f);
        Assert.Equal(0.25f, mask.GetCoverage(20, 50), 1e-4f);
        Assert.Equal(1f, mask.GetCoverage(20, 30), 1e-4f);
    }

    /// <summary>Proves a rotated rectangle is not treated as an analytic rectangle.</summary>
    [Fact]
    public void ClipMask_FromPath_RotatedRectangle_StaysDense()
    {
        var path = new PathBuilder()
            .MoveTo(new Vector2(10, 20)).LineTo(new Vector2(30, 10)).LineTo(new Vector2(40, 30)).LineTo(new Vector2(20, 40))
            .Close().Build();

        var mask = ClipMask.FromPath(path, FillRule.NonZero, 64, 64);

        Assert.False(mask.IsRectangle);
    }

    /// <summary>Proves non-rectangular shapes (circle, L shape, two subpaths) stay dense.</summary>
    [Fact]
    public void ClipMask_FromPath_NonRectangles_StayDense()
    {
        var lShape = new PathBuilder()
            .MoveTo(new Vector2(0, 0)).LineTo(new Vector2(20, 0)).LineTo(new Vector2(20, 10))
            .LineTo(new Vector2(10, 10)).LineTo(new Vector2(10, 20)).LineTo(new Vector2(0, 20))
            .Close().Build();
        var twoRects = new PathBuilder()
            .MoveTo(new Vector2(0, 0)).LineTo(new Vector2(5, 0)).LineTo(new Vector2(5, 5)).LineTo(new Vector2(0, 5)).Close()
            .MoveTo(new Vector2(10, 10)).LineTo(new Vector2(15, 10)).LineTo(new Vector2(15, 15)).LineTo(new Vector2(10, 15)).Close()
            .Build();

        Assert.False(ClipMask.FromPath(CirclePath(20, 20, 10), FillRule.NonZero, 64, 64).IsRectangle);
        Assert.False(ClipMask.FromPath(lShape, FillRule.NonZero, 64, 64).IsRectangle);
        Assert.False(ClipMask.FromPath(twoRects, FillRule.NonZero, 64, 64).IsRectangle);
    }

    /// <summary>Proves an even-odd rectangle and a clockwise/counter-clockwise rectangle are both detected.</summary>
    [Fact]
    public void ClipMask_FromPath_EvenOddAndReverseWinding_AreRectangles()
    {
        var reversed = new PathBuilder()
            .MoveTo(new Vector2(5, 5)).LineTo(new Vector2(5, 15)).LineTo(new Vector2(25, 15)).LineTo(new Vector2(25, 5))
            .Close().Build();

        var evenOdd = ClipMask.FromPath(RectPath(5, 5, 25, 15), FillRule.EvenOdd, 64, 64);
        var reverse = ClipMask.FromPath(reversed, FillRule.NonZero, 64, 64);

        Assert.True(evenOdd.IsRectangle);
        Assert.True(reverse.IsRectangle);
        Assert.Equal(1f, evenOdd.GetCoverage(10, 10));
        Assert.Equal(1f, reverse.GetCoverage(10, 10));
    }

    /// <summary>Proves a rectangle partly off the surface is clamped to the surface.</summary>
    [Fact]
    public void ClipMask_FromPath_RectangleOffSurface_IsClampedOrEmpty()
    {
        var clamped = ClipMask.FromPath(RectPath(-10, -10, 20, 20), FillRule.NonZero, 64, 64);
        var outside = ClipMask.FromPath(RectPath(100, 100, 120, 120), FillRule.NonZero, 64, 64);

        Assert.Equal(1f, clamped.GetCoverage(0, 0));
        Assert.Equal(0f, clamped.GetCoverage(20, 20));
        Assert.True(outside.IsEmpty);
        Assert.Equal(0f, outside.GetCoverage(10, 10));
    }

    /// <summary>Proves rectangle intersect rectangle yields a rectangle equal to the dense reference.</summary>
    [Theory]
    [InlineData(10f, 10f, 40f, 40f, 20f, 25f, 60f, 50f)]
    [InlineData(10.25f, 10.5f, 40.75f, 40.25f, 20.5f, 25.25f, 60.5f, 50.75f)]
    public void ClipMask_Intersect_RectangleWithRectangle_IsRectangleEqualToDenseReference(
        float al, float at, float ar, float ab, float bl, float bt, float br, float bb)
    {
        var a = ClipMask.FromPath(RectPath(al, at, ar, ab), FillRule.NonZero, 64, 64);
        var b = ClipMask.FromPath(RectPath(bl, bt, br, bb), FillRule.NonZero, 64, 64);
        var reference = ClipMask.FromPathDense(RectPath(al, at, ar, ab), FillRule.NonZero, 64, 64)
            .Intersect(ClipMask.FromPathDense(RectPath(bl, bt, br, bb), FillRule.NonZero, 64, 64));

        var result = a.Intersect(b);

        Assert.True(result.IsRectangle);
        Assert.Null(result.DenseBuffer);
        AssertSameCoverage(reference, result, 64, 64);
    }

    /// <summary>
    ///     Documents (and guards) the one intentional difference between the analytic rectangle
    ///     path and a dense-mask product: when two rectangle clips share a pixel with fractional
    ///     coverage on the same edge, <see cref="ClipMask.Intersect"/> yields the exact geometric
    ///     overlap of the intersected rectangle, whereas multiplying two independent dense
    ///     coverages yields the product of the per-clip coverages. The geometric result is the
    ///     correct area of the intersected clip (PDF 32000-1 &#xA7;8.5.4); the product
    ///     underestimates it by up to 0.25 (e.g. 0.5 x 0.5 = 0.25 versus a true overlap of 0.5).
    ///     This is not a bug in the rectangle fast path.
    /// </summary>
    [Fact]
    public void ClipMask_Intersect_RectanglesSharingFractionalEdgePixel_IsExactGeometricOverlapNotProduct()
    {
        // Both clips start at x = 10.5 / 10.3: pixel column 10 is covered 0.5 by A and 0.7 by B.
        var a = ClipMask.FromPath(RectPath(10.5f, 10f, 40f, 40f), FillRule.NonZero, 64, 64);
        var b = ClipMask.FromPath(RectPath(10.3f, 10f, 40f, 40f), FillRule.NonZero, 64, 64);
        var denseProduct = ClipMask.FromPathDense(RectPath(10.5f, 10f, 40f, 40f), FillRule.NonZero, 64, 64)
            .Intersect(ClipMask.FromPathDense(RectPath(10.3f, 10f, 40f, 40f), FillRule.NonZero, 64, 64));

        var result = a.Intersect(b);

        // Exact geometric overlap of the intersected rectangle [10.5, 40] with pixel 10 is 0.5.
        Assert.Equal(0.5f, result.GetCoverage(10, 20), 1e-4f);

        // The per-clip product (0.5 * 0.7) is smaller, by design of the dense path.
        Assert.Equal(0.35f, denseProduct.GetCoverage(10, 20), 1e-3f);

        // Worst case: both clips cover exactly half of the pixel: 0.5 geometric versus 0.25 product.
        var c = ClipMask.FromPath(RectPath(10.5f, 10f, 40f, 40f), FillRule.NonZero, 64, 64);
        var d = ClipMask.FromPath(RectPath(10.5f, 10f, 40f, 40f), FillRule.NonZero, 64, 64);
        Assert.Equal(0.5f, c.Intersect(d).GetCoverage(10, 20), 1e-4f);
    }

    /// <summary>Proves rectangle intersect dense equals the dense-with-dense product when the rectangle's edges are pixel aligned (no shared fractional pixel).</summary>
    [Fact]
    public void ClipMask_Intersect_PixelAlignedRectangleWithDense_EqualsDenseWithDense()
    {
        var circle = CirclePath(30, 30, 15);
        var rect = RectPath(20f, 22f, 45f, 50f);

        var fast = ClipMask.FromPath(rect, FillRule.NonZero, 64, 64)
            .Intersect(ClipMask.FromPath(circle, FillRule.NonZero, 64, 64));
        var reference = ClipMask.FromPathDense(rect, FillRule.NonZero, 64, 64)
            .Intersect(ClipMask.FromPathDense(circle, FillRule.NonZero, 64, 64));

        AssertSameCoverage(reference, fast, 64, 64);
    }

    /// <summary>Proves a disjoint pair of rectangles intersects to an empty mask.</summary>
    [Fact]
    public void ClipMask_Intersect_DisjointRectangles_IsEmpty()
    {
        var a = ClipMask.FromPath(RectPath(0, 0, 10, 10), FillRule.NonZero, 64, 64);
        var b = ClipMask.FromPath(RectPath(20, 20, 30, 30), FillRule.NonZero, 64, 64);

        Assert.True(a.Intersect(b).IsEmpty);
    }

    /// <summary>Proves a full-surface rectangle clip is reported as no clip.</summary>
    [Fact]
    public void ClipMask_FromPathOrNull_FullSurfaceRectangle_ReturnsNull()
    {
        var full = RectPath(0.00000912f, 0, 612, 792);
        var almost = RectPath(0, 0, 611, 792);

        Assert.Null(ClipMask.FromPathOrNull(full, FillRule.NonZero, 612, 792));
        Assert.NotNull(ClipMask.FromPathOrNull(almost, FillRule.NonZero, 612, 792));
        Assert.Null(ClipMask.Combine(null, null));
    }

    /// <summary>Proves combining with a full-surface rectangle or with null leaves the other clip unchanged.</summary>
    [Fact]
    public void ClipMask_Combine_FullSurfaceAndNull_NormalizesToOtherOperandOrNull()
    {
        var partial = ClipMask.FromPath(RectPath(5, 5, 30, 30), FillRule.NonZero, 64, 64);
        var full = ClipMask.FromPath(RectPath(0, 0, 64, 64), FillRule.NonZero, 64, 64);

        Assert.True(full.IsFullSurface);
        Assert.Same(partial, ClipMask.Combine(partial, null));
        Assert.Same(partial, ClipMask.Combine(null, partial));
        Assert.Null(ClipMask.Combine(full, null));
        Assert.Null(ClipMask.Combine(null, full));
        Assert.Equal(partial.GetCoverage(10, 10), ClipMask.Combine(partial, full)!.GetCoverage(10, 10));
        Assert.Equal(0f, ClipMask.Combine(partial, full)!.GetCoverage(40, 40));
    }

    /// <summary>Proves rectangle/dense intersections (either order) equal the dense reference and share the buffer.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ClipMask_Intersect_RectangleWithDense_EqualsDenseReferenceAndSharesBuffer(bool rectFirst)
    {
        var circle = CirclePath(30, 30, 18);
        var rect = RectPath(15.3f, 20.6f, 45.7f, 55.2f);
        var dense = ClipMask.FromPath(circle, FillRule.NonZero, 64, 64);
        var rectMask = ClipMask.FromPath(rect, FillRule.NonZero, 64, 64);
        var reference = ClipMask.FromPathDense(circle, FillRule.NonZero, 64, 64)
            .Intersect(ClipMask.FromPathDense(rect, FillRule.NonZero, 64, 64));

        var result = rectFirst ? rectMask.Intersect(dense) : dense.Intersect(rectMask);

        Assert.True(rectMask.IsRectangle);
        Assert.False(dense.IsRectangle);
        Assert.Same(dense.DenseBuffer, result.DenseBuffer);
        AssertSameCoverage(reference, result, 64, 64);
    }

    /// <summary>Proves dense/dense intersection equals the reference and is bounded to the overlap.</summary>
    [Fact]
    public void ClipMask_Intersect_DenseWithDense_EqualsReferenceAndBoundsAreOverlap()
    {
        var a = ClipMask.FromPath(CirclePath(25, 30, 15), FillRule.NonZero, 64, 64);
        var b = ClipMask.FromPath(CirclePath(40, 30, 15), FillRule.NonZero, 64, 64);

        var result = a.Intersect(b);

        var expectedLeft = Math.Max(a.Bounds.Left, b.Bounds.Left);
        var expectedRight = Math.Min(a.Bounds.Right, b.Bounds.Right);
        Assert.Equal(expectedLeft, result.Bounds.Left);
        Assert.Equal(expectedRight, result.Bounds.Right);
        for (var y = 0; y < 64; y++)
        {
            for (var x = 0; x < 64; x++)
            {
                Assert.Equal(a.GetCoverage(x, y) * b.GetCoverage(x, y), result.GetCoverage(x, y), 1e-4f);
            }
        }
    }

    /// <summary>Proves dense/dense intersection folds in prior rectangle restrictions.</summary>
    [Fact]
    public void ClipMask_Intersect_RestrictedDenseWithDense_EqualsReference()
    {
        var circleA = CirclePath(25, 30, 15);
        var circleB = CirclePath(35, 32, 15);
        var rect = RectPath(18.5f, 20.25f, 44.5f, 50.75f);
        var restricted = ClipMask.FromPath(circleA, FillRule.NonZero, 64, 64)
            .Intersect(ClipMask.FromPath(rect, FillRule.NonZero, 64, 64));
        var reference = ClipMask.FromPathDense(circleA, FillRule.NonZero, 64, 64)
            .Intersect(ClipMask.FromPathDense(rect, FillRule.NonZero, 64, 64))
            .Intersect(ClipMask.FromPathDense(circleB, FillRule.NonZero, 64, 64));

        var result = restricted.Intersect(ClipMask.FromPath(circleB, FillRule.NonZero, 64, 64));

        AssertSameCoverage(reference, result, 64, 64);
    }

    #endregion

    #region Geometric rectangle clipping

    /// <summary>Builds an explicitly closed rectangle polygon (last vertex equals the first).</summary>
    private static List<Vector2> ClosedRect(float l, float t, float r, float b) =>
        [new(l, t), new(r, t), new(r, b), new(l, b), new(l, t)];

    /// <summary>Absolute shoelace area of one closed polygon.</summary>
    private static double PolygonArea(List<Vector2> polygon)
    {
        double sum = 0;
        for (var i = 0; i + 1 < polygon.Count; i++)
        {
            sum += ((double)polygon[i].X * polygon[i + 1].Y) - ((double)polygon[i + 1].X * polygon[i].Y);
        }

        return Math.Abs(sum) / 2;
    }

    /// <summary>Total of <see cref="PolygonArea"/> over a polygon list (valid for non-overlapping polygons).</summary>
    private static double TotalArea(IReadOnlyList<List<Vector2>> polygons)
    {
        double total = 0;
        foreach (var p in polygons)
        {
            total += PolygonArea(p);
        }

        return total;
    }

    private static double OverlapArea(float l1, float t1, float r1, float b1, float l2, float t2, float r2, float b2) =>
        Math.Max(0.0, Math.Min(r1, r2) - Math.Max(l1, l2)) * Math.Max(0.0, Math.Min(b1, b2) - Math.Max(t1, t2));

    private static ClipMask RectClip(float l, float t, float r, float b) =>
        ClipMask.FromPath(RectPath(l, t, r, b), FillRule.NonZero, 64, 64);

    /// <summary>Proves a polygon fully inside the clip rectangle is returned untouched (same list instances).</summary>
    [Fact]
    public void ClipMask_TryClipPolygonsToRect_PolygonInside_ReturnsSameInstances()
    {
        var clip = RectClip(5.25f, 6.5f, 40.75f, 38.25f);
        var polygons = new List<List<Vector2>> { ClosedRect(10, 10, 20, 20) };

        var ok = clip.TryClipPolygonsToRect(polygons, out var clipped, out var bounds);

        Assert.True(ok);
        Assert.Same(polygons, clipped);
        Assert.Equal(10f, bounds.Left);
        Assert.Equal(20f, bounds.Bottom);
    }

    /// <summary>Proves polygons wholly outside (or only touching) the clip rectangle report nothing visible.</summary>
    [Fact]
    public void ClipMask_TryClipPolygonsToRect_PolygonOutsideOrTouching_ReturnsFalse()
    {
        var clip = RectClip(5.25f, 6.5f, 40.75f, 38.25f);

        Assert.False(clip.TryClipPolygonsToRect([ClosedRect(50, 10, 60, 20)], out _, out _));
        Assert.False(clip.TryClipPolygonsToRect([ClosedRect(40.75f, 10, 50, 20)], out _, out _));
        Assert.False(clip.TryClipPolygonsToRect([ClosedRect(0, 0, 3, 3), ClosedRect(10, 60, 20, 63)], out _, out _));
    }

    /// <summary>Proves the clipped area equals the analytic intersection for polygons crossing one, two, or all four sides.</summary>
    [Theory]
    [InlineData(0f, 10f, 20f, 20f)] // crosses left only
    [InlineData(30f, 10f, 50f, 20f)] // crosses right only
    [InlineData(0f, 0f, 20f, 20f)] // crosses left and top
    [InlineData(0f, 10.3f, 60f, 20.9f)] // crosses left and right
    [InlineData(-5f, -5f, 60f, 60f)] // swallows the clip on all four sides
    public void ClipMask_TryClipPolygonsToRect_CrossingSides_AreaEqualsAnalyticIntersection(float l, float t, float r, float b)
    {
        var clip = RectClip(5.25f, 6.5f, 40.75f, 38.25f);
        var polygons = new List<List<Vector2>> { ClosedRect(l, t, r, b) };

        var ok = clip.TryClipPolygonsToRect(polygons, out var clipped, out var bounds);

        Assert.True(ok);
        var expected = OverlapArea(l, t, r, b, 5.25f, 6.5f, 40.75f, 38.25f);
        Assert.Equal(expected, TotalArea(clipped), 1e-4);
        Assert.True(bounds.Left >= 5.25f && bounds.Right <= 40.75f && bounds.Top >= 6.5f && bounds.Bottom <= 38.25f);
        foreach (var polygon in clipped)
        {
            Assert.Equal(polygon[0], polygon[^1]);
        }
    }

    /// <summary>Proves a concave (L-shaped) polygon is clipped to the exact analytic area.</summary>
    [Fact]
    public void ClipMask_TryClipPolygonsToRect_ConcavePolygon_AreaEqualsAnalyticIntersection()
    {
        // L shape: 30x30 square minus its top-right 20x20 quadrant, offset to (0, 0)
        List<Vector2> l = [new(0, 0), new(10, 0), new(10, 20), new(30, 20), new(30, 30), new(0, 30), new(0, 0)];
        var clip = RectClip(5.5f, 5.5f, 25.5f, 25.5f);

        var ok = clip.TryClipPolygonsToRect([l], out var clipped, out _);

        // Expected: the L minus its missing quadrant, intersected with the clip (20x20): the clip square
        // minus the part with x>10, y<20 -> 20*20 - (25.5-10)*(20-5.5)
        Assert.True(ok);
        Assert.Equal((20.0 * 20.0) - (15.5 * 14.5), TotalArea(clipped), 1e-4);
    }

    /// <summary>Proves both fill rules stay correct after clipping a polygon set containing a hole.</summary>
    [Fact]
    public void ClipMask_TryClipPolygonsToRect_HoleAndNonZero_PreserveFillRuleCoverage()
    {
        var clip = RectClip(8f, 8f, 28f, 28f);
        List<Vector2> outer = ClosedRect(2, 2, 40, 40);
        List<Vector2> hole = ClosedRect(12, 12, 20, 20);

        var ok = clip.TryClipPolygonsToRect([outer, hole], out var clipped, out var bounds);
        Assert.True(ok);

        // Rasterize the clipped polygons with both rules; the hole only subtracts for even-odd (same winding).
        var maskWidth = 32;
        var evenOdd = new float[maskWidth * maskWidth];
        var nonZero = new float[maskWidth * maskWidth];
        ScanlineRasterizer.AccumulateCoverageMask(clipped, FillRule.EvenOdd, bounds, evenOdd, maskWidth, 0, 0);
        ScanlineRasterizer.AccumulateCoverageMask(clipped, FillRule.NonZero, bounds, nonZero, maskWidth, 0, 0);

        Assert.Equal(20.0 * 20.0 - 8.0 * 8.0, evenOdd.Sum(v => (double)v), 1e-3);
        Assert.Equal(20.0 * 20.0, nonZero.Sum(v => (double)v), 1e-3);
    }

    /// <summary>Proves polygons whose clipped result is degenerate (a sliver on the boundary) are dropped.</summary>
    [Fact]
    public void ClipMask_TryClipPolygonsToRect_DegenerateResult_IsDropped()
    {
        var clip = RectClip(5.25f, 6.5f, 40.75f, 38.25f);
        List<Vector2> triangle = [new(0, 0), new(5.25f, 0), new(5.25f, 10), new(0, 0)];
        List<Vector2> twoPoints = [new(10, 10), new(20, 20)];

        var ok = clip.TryClipPolygonsToRect([triangle, twoPoints], out _, out _);

        Assert.False(ok);
    }

    private static Path MultiRectPath(params (float L, float T, float R, float B)[] rects)
    {
        var builder = new PathBuilder();
        foreach (var (l, t, r, b) in rects)
        {
            builder.MoveTo(new Vector2(l, t)).LineTo(new Vector2(r, t)).LineTo(new Vector2(r, b)).LineTo(new Vector2(l, b)).Close();
        }

        return builder.Build();
    }

    /// <summary>Total coverage (sum of fill coverage) of <paramref name="polygons"/> under <paramref name="rule"/> over a 64x64 extent.</summary>
    private static double FillCoverageSum(IReadOnlyList<List<Vector2>> polygons, FillRule rule)
    {
        var buffer = new float[64 * 64];
        ScanlineRasterizer.AccumulateCoverageMask(polygons, rule, new Rect(0, 0, 64, 64), buffer, 64, 0, 0);
        return buffer.Sum(v => (double)v);
    }

    /// <summary>Proves an even-odd ring of rectangles is kept as a rectangle union and clipping a fill to it gives the exact area.</summary>
    [Fact]
    public void ClipMask_FromPath_EvenOddRectangleRing_IsRectangleUnionWithExactFillArea()
    {
        var outer = (L: 4.3f, T: 5.6f, R: 40.7f, B: 30.2f);
        var inner = (L: 4.3f, T: 7.1f, R: 40.7f, B: 28.9f);
        var clip = ClipMask.FromPath(MultiRectPath(outer, inner), FillRule.EvenOdd, 64, 64);

        Assert.True(clip.HasPieces);
        Assert.True(clip.TryClipPolygonsToRect([ClosedRect(0, 0, 64, 64)], out var clipped, out _));

        var expected = ((outer.R - outer.L) * (outer.B - outer.T)) - ((inner.R - inner.L) * (inner.B - inner.T));
        Assert.Equal(expected, FillCoverageSum(clipped, FillRule.NonZero), 1e-2);
    }

    /// <summary>Proves a fill edge coincident with a rectangle-union clip edge is covered exactly (not squared).</summary>
    [Fact]
    public void ClipMask_RectangleUnion_FillEdgeCoincidentWithClipEdge_CoverageIsExact()
    {
        var clip = ClipMask.FromPath(MultiRectPath((10.5f, 20.25f, 30.5f, 21.75f), (40, 40, 50, 50)), FillRule.EvenOdd, 64, 64);

        // A fill whose top and bottom edges coincide with the first clip rectangle's fractional edges
        Assert.True(clip.TryClipPolygonsToRect([ClosedRect(10.5f, 20.25f, 30.5f, 21.75f)], out var clipped, out _));

        Assert.Equal(20.0 * 1.5, FillCoverageSum(clipped, FillRule.NonZero), 1e-3);
    }

    /// <summary>Proves non-zero overlapping rectangles decompose into a disjoint union with the exact union area.</summary>
    [Fact]
    public void ClipMask_FromPath_NonZeroOverlappingRectangles_UnionAreaIsExact()
    {
        var clip = ClipMask.FromPath(
            MultiRectPath((5.5f, 5.5f, 25.5f, 20.5f), (15.5f, 10.25f, 35.5f, 30.75f)), FillRule.NonZero, 64, 64);

        Assert.True(clip.HasPieces);
        Assert.True(clip.TryClipPolygonsToRect([ClosedRect(0, 0, 64, 64)], out var clipped, out _));

        var union = (20.0 * 15.0) + (20.0 * 20.5) - OverlapArea(5.5f, 5.5f, 25.5f, 20.5f, 15.5f, 10.25f, 35.5f, 30.75f);
        Assert.Equal(union, FillCoverageSum(clipped, FillRule.NonZero), 1e-2);
    }

    /// <summary>Proves a rectangle-union clip intersected with a rectangle stays a rectangle union restricted to it.</summary>
    [Fact]
    public void ClipMask_Intersect_RectangleUnionWithRectangle_RestrictsPieces()
    {
        var union = ClipMask.FromPath(MultiRectPath((0, 0, 20, 10), (30, 0, 50, 10)), FillRule.NonZero, 64, 64);
        var rect = RectClip(10.5f, 2.5f, 40.5f, 8.5f);

        var result = union.Intersect(rect);

        Assert.True(result.HasPieces);
        Assert.True(result.TryClipPolygonsToRect([ClosedRect(0, 0, 64, 64)], out var clipped, out _));
        Assert.Equal((9.5 * 6) + (10.5 * 6), FillCoverageSum(clipped, FillRule.NonZero), 1e-3);
    }

    /// <summary>Proves two rectangle-union clips intersect pairwise to their exact overlap area.</summary>
    [Fact]
    public void ClipMask_Intersect_RectangleUnionWithRectangleUnion_IsExactOverlap()
    {
        var a = ClipMask.FromPath(MultiRectPath((0, 0, 20, 10), (30, 0, 50, 10)), FillRule.NonZero, 64, 64);
        var b = ClipMask.FromPath(MultiRectPath((10.5f, 0, 35.5f, 4.25f), (60, 60, 62, 62)), FillRule.NonZero, 64, 64);

        var result = a.Intersect(b);

        Assert.True(result.HasPieces);
        Assert.True(result.TryClipPolygonsToRect([ClosedRect(0, 0, 64, 64)], out var clipped, out _));
        Assert.Equal((9.5 * 4.25) + (5.5 * 4.25), FillCoverageSum(clipped, FillRule.NonZero), 1e-3);
    }

    /// <summary>Proves a rectangle-union clip with a non-rectangular clip keeps the multiplicative dense semantics (no pieces).</summary>
    [Fact]
    public void ClipMask_Intersect_RectangleUnionWithCircle_FallsBackToDense()
    {
        var union = ClipMask.FromPath(MultiRectPath((0, 0, 20, 10), (30, 0, 50, 10)), FillRule.NonZero, 64, 64);
        var circle = ClipMask.FromPath(CirclePath(20, 8, 6), FillRule.NonZero, 64, 64);

        var result = union.Intersect(circle);

        Assert.False(result.HasPieces);
        Assert.Equal(0f, result.GetCoverage(40, 5));
        Assert.Equal(union.GetCoverage(18, 8) * circle.GetCoverage(18, 8), result.GetCoverage(18, 8), 1e-6);
    }

    /// <summary>Proves a path that is not purely rectangles is never decomposed into pieces.</summary>
    [Fact]
    public void ClipMask_FromPath_RectanglePlusCircle_HasNoPieces()
    {
        var builder = new PathBuilder();
        builder.MoveTo(new Vector2(0, 0)).LineTo(new Vector2(10, 0)).LineTo(new Vector2(10, 10)).LineTo(new Vector2(0, 10)).Close();
        builder.MoveTo(new Vector2(30, 30)).LineTo(new Vector2(40, 32)).LineTo(new Vector2(35, 40)).Close();

        Assert.False(ClipMask.FromPath(builder.Build(), FillRule.NonZero, 64, 64).HasPieces);
    }

    /// <summary>Proves the dense coverage of a rectangle union (used for non-fill consumers) still matches the reference.</summary>
    [Fact]
    public void ClipMask_RectangleUnion_GetCoverage_MatchesDenseReference()
    {
        var path = MultiRectPath((2.25f, 3.5f, 20.75f, 9.5f), (2.25f, 4.5f, 20.75f, 8.5f));
        var clip = ClipMask.FromPath(path, FillRule.EvenOdd, 64, 64);

        AssertSameCoverage(ClipMask.FromPathDense(path, FillRule.EvenOdd, 64, 64), clip, 64, 64);
    }

    /// <summary>Proves a rectangle union well beyond the former subpath cap (100 rectangles) is decomposed into pieces and matches the dense reference.</summary>
    [Fact]
    public void ClipMask_LargeRectangleUnion_HasPiecesAndMatchesDenseReference()
    {
        var rects = new List<(float L, float T, float R, float B)>();
        for (var row = 0; row < 10; row++)
        {
            for (var col = 0; col < 10; col++)
            {
                rects.Add((2.25f + (col * 6f), 3.5f + (row * 6f), 6.75f + (col * 6f), 7.5f + (row * 6f)));
            }
        }

        var path = MultiRectPath([.. rects]);
        var clip = ClipMask.FromPath(path, FillRule.EvenOdd, 80, 80);

        Assert.True(clip.HasPieces);
        AssertSameCoverage(ClipMask.FromPathDense(path, FillRule.EvenOdd, 80, 80), clip, 80, 80);
    }

    /// <summary>Proves overlapping rectangles decompose under both fill rules like the dense reference (sweep decomposition).</summary>
    [Theory]
    [InlineData(FillRule.EvenOdd)]
    [InlineData(FillRule.NonZero)]
    public void ClipMask_OverlappingRectangleUnion_DecompositionMatchesDenseReference(FillRule rule)
    {
        var path = MultiRectPath((2.25f, 3.5f, 20.75f, 9.5f), (10.5f, 5.25f, 30.5f, 15.75f), (12f, 1f, 14f, 40f), (1f, 20f, 50f, 22.5f));
        var clip = ClipMask.FromPath(path, rule, 64, 64);

        Assert.True(clip.HasPieces);
        AssertSameCoverage(ClipMask.FromPathDense(path, rule, 64, 64), clip, 64, 64);
    }

    /// <summary>Proves the shape-aware coverage counts a shape edge coincident with a rectangle clip edge once.</summary>
    [Fact]
    public void ClipMask_GetCoverageWithinShape_CoincidentRectangleEdge_IsFullCoverage()
    {
        var clip = ClipMask.FromPath(MultiRectPath((10.25f, 10.25f, 20.5f, 20.5f)), FillRule.NonZero, 64, 64);

        // The shape equals the clip: every touched pixel is fully inside the shape-and-clip region
        var shape = (10.25f, 10.25f, 20.5f, 20.5f);
        Assert.Equal(1f, clip.GetCoverageWithinShape(10, 10, shape), 1e-4f);
        Assert.Equal(1f, clip.GetCoverageWithinShape(20, 20, shape), 1e-4f);

        // The plain product-style coverage is fractional there
        Assert.True(clip.GetCoverage(10, 10) < 1f);
    }

    /// <summary>Proves the shape-aware coverage applies a clip that cuts the shape at a fractional position exactly.</summary>
    [Fact]
    public void ClipMask_GetCoverageWithinShape_ClipCuttingShape_ReturnsExactFraction()
    {
        var clip = ClipMask.FromPath(MultiRectPath((0f, 0f, 15.5f, 64f)), FillRule.NonZero, 64, 64);

        // Shape spans x 10..20; the clip keeps half of pixel 15
        Assert.Equal(0.5f, clip.GetCoverageWithinShape(15, 5, (10f, 0f, 20f, 64f)), 1e-4f);
        Assert.Equal(0f, clip.GetCoverageWithinShape(17, 5, (10f, 0f, 20f, 64f)), 1e-4f);
    }

    /// <summary>Proves a curved (dense, non-rectangle-union) clip yields no geometric rectangles and falls back to its own coverage.</summary>
    [Fact]
    public void ClipMask_GetRectsWithinShape_CurvedClip_ReturnsNullAndFallsBack()
    {
        var builder = new PathBuilder();
        builder.MoveTo(new Vector2(30, 30)).LineTo(new Vector2(50, 32)).LineTo(new Vector2(40, 50)).Close();
        var clip = ClipMask.FromPath(builder.Build(), FillRule.NonZero, 64, 64);

        Assert.Null(clip.GetRectsWithinShape((0f, 0f, 64f, 64f)));
        Assert.Equal(clip.GetCoverage(40, 40), clip.GetCoverageWithinShape(40, 40, (0f, 0f, 64f, 64f)));
    }

    /// <summary>Proves a mask built from precomputed coverage reports that coverage inside its region and zero outside it.</summary>
    [Fact]
    public void ClipMask_FromCoverage_Region_ReportsCoverageInsideAndZeroOutside()
    {
        // Arrange: a 3 x 2 region at (4, 5) of a 16 x 16 extent
        float[] values = [0.25f, 0.5f, 1f, 0f, 0.75f, 1f];

        // Act
        var mask = ClipMask.FromCoverage(values, 4, 5, 3, 2, 16, 16);

        // Assert
        Assert.Equal(0.25f, mask.GetCoverage(4, 5), 1e-6f);
        Assert.Equal(1f, mask.GetCoverage(6, 5), 1e-6f);
        Assert.Equal(0.75f, mask.GetCoverage(5, 6), 1e-6f);
        Assert.Equal(0f, mask.GetCoverage(3, 5));
        Assert.Equal(0f, mask.GetCoverage(7, 5));
        Assert.Equal(0f, mask.GetCoverage(4, 7));
        Assert.True(mask.HasDense);
    }

    /// <summary>Proves a coverage mask intersects with a rectangle clip like any other dense mask.</summary>
    [Fact]
    public void ClipMask_FromCoverage_IntersectedWithRectangle_RestrictsCoverage()
    {
        // Arrange
        var mask = ClipMask.FromCoverage([1f, 0.5f, 1f, 1f], 2, 2, 2, 2, 8, 8);
        var rectangle = ClipMask.FromPath(MultiRectPath((3f, 0f, 8f, 8f)), FillRule.NonZero, 8, 8);

        // Act
        var combined = ClipMask.Combine(rectangle, mask);

        // Assert
        Assert.NotNull(combined);
        Assert.Equal(0f, combined.GetCoverage(2, 2));
        Assert.Equal(0.5f, combined.GetCoverage(3, 2), 1e-6f);
        Assert.Equal(1f, combined.GetCoverage(3, 3), 1e-6f);
    }

    /// <summary>Proves an empty region gives an empty mask, and a region outside the extent or a wrong-sized array is rejected.</summary>
    [Fact]
    public void ClipMask_FromCoverage_InvalidArguments_EmptyOrThrows()
    {
        Assert.True(ClipMask.FromCoverage([], 0, 0, 0, 0, 8, 8).IsEmpty);
        Assert.Throws<ArgumentNullException>(() => ClipMask.FromCoverage(null!, 0, 0, 1, 1, 8, 8));
        Assert.Throws<ArgumentException>(() => ClipMask.FromCoverage([1f], 7, 0, 2, 1, 8, 8));
        Assert.Throws<ArgumentException>(() => ClipMask.FromCoverage([1f], -1, 0, 1, 1, 8, 8));
        Assert.Throws<ArgumentException>(() => ClipMask.FromCoverage([1f, 1f], 0, 0, 1, 1, 8, 8));
    }
    #endregion
}
