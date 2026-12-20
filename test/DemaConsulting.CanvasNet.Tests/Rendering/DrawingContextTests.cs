using System.Numerics;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Drawing;
using DemaConsulting.CanvasNet.Geometry;
using DemaConsulting.CanvasNet.Rendering;
using GeoPath = DemaConsulting.CanvasNet.Geometry.Path;

namespace DemaConsulting.CanvasNet.Tests.Rendering;

/// <summary>Unit tests for the <see cref="DrawingContext"/> class.</summary>
public class DrawingContextTests
{
    private static Surface NewSurface(int w = 32, int h = 32) => new(w, h);

    private static GeoPath Triangle() => new PathBuilder()
        .MoveTo(new Vector2(4, 4))
        .LineTo(new Vector2(20, 4))
        .LineTo(new Vector2(12, 20))
        .Close()
        .Build();

    private static byte[] SurfaceBytes(Surface s)
    {
        var buffer = new byte[s.Width * s.Height * 4];
        var i = 0;
        for (var y = 0; y < s.Height; y++)
        {
            s.GetRowSpanBytes(y).CopyTo(buffer.AsSpan(i, s.Width * 4));
            i += s.Width * 4;
        }

        return buffer;
    }

    /// <summary>DrawingContext_Constructor_WithSurface_HasIdentityTransform.</summary>
    [Fact]
    public void DrawingContext_Constructor_WithSurface_HasIdentityTransform()
    {
        var context = new DrawingContext(NewSurface());
        Assert.Equal(Matrix3x2.Identity, context.CurrentTransform);
    }

    /// <summary>DrawingContext_Constructor_WithNullSurface_ThrowsArgumentNullException.</summary>
    [Fact]
    public void DrawingContext_Constructor_WithNullSurface_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new DrawingContext(null!));
    }

    /// <summary>DrawingContext_Save_ThenRestore_RestoresPreviousTransform.</summary>
    [Fact]
    public void DrawingContext_Save_ThenRestore_RestoresPreviousTransform()
    {
        var context = new DrawingContext(NewSurface());
        context.Translate(3, 4);
        var before = context.CurrentTransform;
        context.Save();
        context.Translate(10, 20);
        Assert.NotEqual(before, context.CurrentTransform);
        context.Restore();
        Assert.Equal(before, context.CurrentTransform);
    }

    /// <summary>DrawingContext_Save_NestedSaveRestore_UnwindsInLifoOrder.</summary>
    [Fact]
    public void DrawingContext_Save_NestedSaveRestore_UnwindsInLifoOrder()
    {
        var context = new DrawingContext(NewSurface());
        context.Save();
        context.Translate(1, 0);
        context.Save();
        context.Translate(0, 2);
        var innermost = context.CurrentTransform;
        context.Restore();
        // After restoring inner: only the (1,0) translation should remain.
        Assert.Equal(Matrix3x2.CreateTranslation(1, 0), context.CurrentTransform);
        context.Restore();
        Assert.Equal(Matrix3x2.Identity, context.CurrentTransform);
        Assert.NotEqual(innermost, context.CurrentTransform);
    }

    /// <summary>DrawingContext_Restore_OnEmptyStack_ThrowsInvalidOperationException.</summary>
    [Fact]
    public void DrawingContext_Restore_OnEmptyStack_ThrowsInvalidOperationException()
    {
        var context = new DrawingContext(NewSurface());
        Assert.Throws<InvalidOperationException>(() => context.Restore());
    }

    /// <summary>DrawingContext_Translate_ThenTranslate_ComposesAdditively.</summary>
    [Fact]
    public void DrawingContext_Translate_ThenTranslate_ComposesAdditively()
    {
        var context = new DrawingContext(NewSurface());
        context.Translate(3, 4);
        context.Translate(2, -1);
        // Applying to origin yields (5, 3).
        var mapped = Vector2.Transform(Vector2.Zero, context.CurrentTransform);
        Assert.Equal(5f, mapped.X, 5);
        Assert.Equal(3f, mapped.Y, 5);
    }

    /// <summary>DrawingContext_RotateDegrees_ThenTranslate_AppliesTranslationInRotatedFrame.</summary>
    [Fact]
    public void DrawingContext_RotateDegrees_ThenTranslate_AppliesTranslationInRotatedFrame()
    {
        // Compose: RotateDegrees(90), then Translate(10, 0). With prepend semantics,
        // p' = translate(10,0) * rotate(90) applied to p means "translate first, then rotate".
        // So Vector2(0,0) -> translate to (10,0) -> rotate 90 -> approx (0, 10).
        var context = new DrawingContext(NewSurface());
        context.RotateDegrees(90);
        context.Translate(10, 0);
        var mapped = Vector2.Transform(Vector2.Zero, context.CurrentTransform);
        Assert.Equal(0f, mapped.X, 3);
        Assert.Equal(10f, mapped.Y, 3);
    }

    /// <summary>DrawingContext_Translate_ThenRotateDegrees_AppliesRotationInTranslatedFrame.</summary>
    [Fact]
    public void DrawingContext_Translate_ThenRotateDegrees_AppliesRotationInTranslatedFrame()
    {
        // Compose: Translate(10, 0), then RotateDegrees(90). p' = rotate(90) * translate(10,0)
        // means "rotate first, then translate". So Vector2(0,0) -> rotate 90 -> (0,0) -> translate(10,0) -> (10, 0).
        var context = new DrawingContext(NewSurface());
        context.Translate(10, 0);
        context.RotateDegrees(90);
        var mapped = Vector2.Transform(Vector2.Zero, context.CurrentTransform);
        Assert.Equal(10f, mapped.X, 3);
        Assert.Equal(0f, mapped.Y, 3);
    }

    /// <summary>
    ///     Proves that DrawingContext.Clear(Rgba32) delegates to Surface.Clear and produces
    ///     byte-identical output to calling Surface.Clear directly on an independent surface with
    ///     the same starting pixel data.
    /// </summary>
    [Fact]
    public void DrawingContext_Clear_DelegatesToSurfaceClear_ProducesByteIdenticalOutput()
    {
        // Arrange: two independent surfaces starting with identical, non-trivial pixel data
        var direct = NewSurface(9, 5);
        var viaContext = NewSurface(9, 5);
        for (var y = 0; y < direct.Height; y++)
        {
            for (var x = 0; x < direct.Width; x++)
            {
                var pixel = new Rgba32((byte)(x * 7), (byte)(y * 11), 5, 250);
                direct[x, y] = pixel;
                viaContext[x, y] = pixel;
            }
        }

        var context = new DrawingContext(viaContext);
        var color = new Rgba32(9, 99, 199, 249);

        // Act
        direct.Clear(color);
        context.Clear(color);

        // Assert
        Assert.Equal(SurfaceBytes(direct), SurfaceBytes(viaContext));
    }

    /// <summary>
    ///     Proves that DrawingContext.Clear(Rgba32) is unaffected by the current transform - unlike
    ///     FillPath/StrokePath, the whole surface is always filled regardless of any pending
    ///     Translate/RotateDegrees composition.
    /// </summary>
    [Fact]
    public void DrawingContext_Clear_WithNonIdentityTransform_StillFillsWholeSurfaceIdentically()
    {
        // Arrange: two drawing contexts with identical starting pixels, one with a non-identity
        // transform applied before Clear
        var plain = NewSurface(4, 4);
        var transformed = NewSurface(4, 4);
        var plainContext = new DrawingContext(plain);
        var transformedContext = new DrawingContext(transformed);
        transformedContext.Translate(2, 2);
        transformedContext.RotateDegrees(45);

        var color = new Rgba32(1, 2, 3, 4);

        // Act
        plainContext.Clear(color);
        transformedContext.Clear(color);

        // Assert: the transform has no effect on Clear's result
        Assert.Equal(SurfaceBytes(plain), SurfaceBytes(transformed));
    }

    /// <summary>DrawingContext_FillPath_NoTransform_ProducesByteIdenticalOutputToPathFillerFill.</summary>
    [Fact]
    public void DrawingContext_FillPath_NoTransform_ProducesByteIdenticalOutputToPathFillerFill()
    {
        var s1 = NewSurface();
        var s2 = NewSurface();
        var path = Triangle();

        var context = new DrawingContext(s1);
        context.FillPath(path, new Rgba32(255, 0, 0, 255));

        PathFiller.Fill(s2, path, new Rgba32(255, 0, 0, 255));

        Assert.Equal(SurfaceBytes(s2), SurfaceBytes(s1));
    }

    /// <summary>DrawingContext_StrokePath_NoTransform_ProducesByteIdenticalOutputToPathStrokerPlusPathFiller.</summary>
    [Fact]
    public void DrawingContext_StrokePath_NoTransform_ProducesByteIdenticalOutputToPathStrokerPlusPathFiller()
    {
        var s1 = NewSurface();
        var s2 = NewSurface();
        var path = Triangle();
        var style = new StrokeStyle(2f);

        var context = new DrawingContext(s1);
        context.StrokePath(path, style, new Rgba32(0, 255, 0, 255));

        var outline = PathStroker.Stroke(path, style);
        PathFiller.Fill(s2, outline, new Rgba32(0, 255, 0, 255));

        Assert.Equal(SurfaceBytes(s2), SurfaceBytes(s1));
    }

    /// <summary>DrawingContext_FillPath_WithTranslate_ShiftsOutputByExpectedPixels.</summary>
    [Fact]
    public void DrawingContext_FillPath_WithTranslate_ShiftsOutputByExpectedPixels()
    {
        var s1 = NewSurface();
        var s2 = NewSurface();
        var basePath = new PathBuilder()
            .MoveTo(new Vector2(2, 2))
            .LineTo(new Vector2(6, 2))
            .LineTo(new Vector2(6, 6))
            .LineTo(new Vector2(2, 6))
            .Close()
            .Build();

        var color = new Rgba32(10, 20, 30, 255);
        var context = new DrawingContext(s1);
        context.Translate(8, 4);
        context.FillPath(basePath, color);

        // Reference: manually build the translated path and fill directly.
        var translated = new PathBuilder()
            .MoveTo(new Vector2(10, 6))
            .LineTo(new Vector2(14, 6))
            .LineTo(new Vector2(14, 10))
            .LineTo(new Vector2(10, 10))
            .Close()
            .Build();
        PathFiller.Fill(s2, translated, color);

        Assert.Equal(SurfaceBytes(s2), SurfaceBytes(s1));
    }

    /// <summary>
    ///     DrawingContext_FillPath_GradientWithRotateAndTranslate_MatchesPreTransformedGradientFill.
    /// </summary>
    /// <remarks>
    ///     Regression test: <see cref="DrawingContext.FillPath(GeoPath, Gradient, FillRule)"/> must
    ///     compose the DrawingContext's current transform into the <see cref="Gradient"/>'s own coordinate
    ///     mapping (<see cref="Gradient.Transform"/>), not just into the filled path - otherwise a
    ///     transformed DrawingContext moves the filled geometry while the gradient is still sampled in the
    ///     old, untransformed local frame, so the gradient no longer visually follows the
    ///     transformed shape. Verified by comparing against manually pre-transforming both the
    ///     path and the gradient (via <see cref="Gradient.WithTransform"/>) and filling with the
    ///     static <see cref="PathFiller"/> directly, with no DrawingContext transform involved at all -
    ///     the two must produce byte-identical output.
    /// </remarks>
    [Fact]
    public void DrawingContext_FillPath_GradientWithRotateAndTranslate_MatchesPreTransformedGradientFill()
    {
        var s1 = NewSurface();
        var s2 = NewSurface();
        var basePath = new PathBuilder()
            .MoveTo(new Vector2(2, 2))
            .LineTo(new Vector2(14, 2))
            .LineTo(new Vector2(14, 14))
            .LineTo(new Vector2(2, 14))
            .Close()
            .Build();

        var gradient = new LinearGradient(
            new Vector2(2, 2),
            new Vector2(14, 14),
            [new GradientStop(0f, new Rgba32(255, 0, 0, 255)), new GradientStop(1f, new Rgba32(0, 0, 255, 255))]);

        var context = new DrawingContext(s1);
        // 30 degrees (not a multiple of 90) rotates the diagonal gradient vector away from any
        // reflective/rotational symmetry the shape or gradient might otherwise coincidentally
        // share with a 90-degree rotation - which would let a bugged, untransformed-gradient fill
        // accidentally match the correct output and defeat this regression test.
        context.RotateDegrees(30);
        context.Translate(10, 4);
        context.FillPath(basePath, gradient);

        // Reference: pre-transform both the path and the gradient's own mapping with the exact
        // same composed transform, then fill directly via the static PathFiller with no DrawingContext
        // transform involved.
        var transformedPath = basePath.Transform(context.CurrentTransform);
        var transformedGradient = gradient.WithTransform(context.CurrentTransform);
        PathFiller.Fill(s2, transformedPath, transformedGradient);

        Assert.Equal(SurfaceBytes(s2), SurfaceBytes(s1));

        // Sanity check that this scenario actually exercises the bug this test guards against:
        // transforming the path alone while leaving the gradient in its old, untransformed local
        // frame (the pre-fix behavior) must produce a visibly DIFFERENT result from the correct,
        // fully-composed reference above - otherwise this test could pass "by accident" even
        // without DrawingContext.FillPath(Path, Gradient, FillRule) composing the transform into the
        // gradient.
        var s3 = NewSurface();
        PathFiller.Fill(s3, transformedPath, gradient);
        Assert.NotEqual(SurfaceBytes(s2), SurfaceBytes(s3));
    }

    /// <summary>DrawingContext_FillPath_NullPath_ThrowsArgumentNullException.</summary>
    [Fact]
    public void DrawingContext_FillPath_NullPath_ThrowsArgumentNullException()
    {
        var context = new DrawingContext(NewSurface());
        Assert.Throws<ArgumentNullException>(() => context.FillPath((GeoPath)null!, new Rgba32(0, 0, 0, 255)));
    }

    /// <summary>DrawingContext_StrokePath_NullStyle_ThrowsArgumentNullException.</summary>
    [Fact]
    public void DrawingContext_StrokePath_NullStyle_ThrowsArgumentNullException()
    {
        var context = new DrawingContext(NewSurface());
        Assert.Throws<ArgumentNullException>(() => context.StrokePath(Triangle(), null!, new Rgba32(0, 0, 0, 255)));
    }

    /// <summary>DrawingContext_FillPath_NullGradient_ThrowsArgumentNullException.</summary>
    [Fact]
    public void DrawingContext_FillPath_NullGradient_ThrowsArgumentNullException()
    {
        var context = new DrawingContext(NewSurface());
        Assert.Throws<ArgumentNullException>(() => context.FillPath(Triangle(), (Gradient)null!, FillRule.NonZero));
    }

    /// <summary>DrawingContext_FillPath_InvalidFillRule_ThrowsArgumentOutOfRangeException.</summary>
    [Fact]
    public void DrawingContext_FillPath_InvalidFillRule_ThrowsArgumentOutOfRangeException()
    {
        var context = new DrawingContext(NewSurface());
        Assert.Throws<ArgumentOutOfRangeException>(() => context.FillPath(Triangle(), new Rgba32(0, 0, 0, 255), (FillRule)999));
    }

    /// <summary>
    ///     Design-intent regression test: DrawingContext does not own or dispose the Surface it wraps, so
    ///     disposing that Surface externally must not cause DrawingContext itself to throw when its
    ///     Surface property is subsequently accessed - DrawingContext adds no ownership check of its own.
    ///     (Calling a buffer-touching member on the returned, already-disposed Surface would
    ///     legitimately throw ObjectDisposedException from Surface - that is not exercised here.)
    /// </summary>
    [Fact]
    public void DrawingContext_Surface_DisposedExternally_DrawingContextDoesNotThrowFromAccessingSurfaceProperty()
    {
        var surface = NewSurface();
        var context = new DrawingContext(surface);

        surface.Dispose();

        var exception = Record.Exception(() => _ = context.Surface);
        Assert.Null(exception);
        Assert.Same(surface, context.Surface);
    }
}
