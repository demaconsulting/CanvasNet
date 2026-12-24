namespace DemaConsulting.CanvasNet.MathMl.Tests;

/// <summary>
///     Tests of the public vector output: <see cref="MathMlSvgPicture"/> and the two public
///     <see cref="MathMlDocument.RenderSvg(MathMlRenderOptions?, CancellationToken)"/> overloads, whose size and
///     baseline are the ones of <see cref="MathMlDocument.Measure"/>.
/// </summary>
public class MathMlSvgPictureTests
{
    /// <summary>A fraction whose baseline lies well inside the picture.</summary>
    private const string Fraction = "<mfrac><mi>a</mi><mi>b</mi></mfrac><mo>+</mo><msqrt><mi>x</mi></msqrt>";

    /// <summary>
    ///     Validates that the natural picture has the size and the baseline that Measure reports, and that ascent and descent
    ///     split the height at the baseline.
    /// </summary>
    [Fact]
    public void MathMlSvgPicture_RenderSvg_Natural_SizeAndBaselineEqualMeasure()
    {
        // Arrange
        var document = MathMlDocument.Parse(MathMlTestHelpers.Math(Fraction));
        var options = new MathMlRenderOptions { FontSize = 20, Scale = 2 };

        // Act
        var measured = document.Measure(options, TestContext.Current.CancellationToken);
        var picture = document.RenderSvg(options, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(measured, picture.Size);
        Assert.Equal(measured.Width, picture.Width);
        Assert.Equal(measured.Height, picture.Height);
        Assert.Equal(measured.Baseline, picture.Baseline);
        Assert.Equal(picture.Baseline, picture.Ascent);
        Assert.Equal(picture.Height, picture.Ascent + picture.Descent);
        Assert.True(picture.Ascent > 0 && picture.Descent > 0);
    }

    /// <summary>
    ///     Validates that the fitted picture has the requested size and a baseline row inside it, below the middle for a
    ///     fraction (whose math axis is above the baseline of the text).
    /// </summary>
    [Fact]
    public void MathMlSvgPicture_RenderSvg_Fitted_HasRequestedSizeAndBaselineInside()
    {
        // Arrange
        var document = MathMlDocument.Parse(MathMlTestHelpers.Math(Fraction));

        // Act
        var picture = document.RenderSvg(200, 100, new MathMlRenderOptions(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(200, picture.Width);
        Assert.Equal(100, picture.Height);
        Assert.InRange(picture.Baseline, 1, 99);
        Assert.Equal(100, picture.Ascent + picture.Descent);
    }

    /// <summary>
    ///     Validates that the SVG text is deterministic, has no XML declaration, and is the text of the document.
    /// </summary>
    [Fact]
    public void MathMlSvgPicture_ToSvgText_IsDeterministicWithoutDeclaration()
    {
        // Arrange
        var document = MathMlDocument.Parse(MathMlTestHelpers.Math(Fraction));

        // Act
        var first = document.RenderSvg(null, TestContext.Current.CancellationToken).ToSvgText();
        var second = document.RenderSvg(null, TestContext.Current.CancellationToken).ToSvgText();

        // Assert
        Assert.Equal(first, second);
        Assert.StartsWith("<svg", first, StringComparison.Ordinal);
        Assert.DoesNotContain("<?xml", first, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Validates that the fitted overload rejects a size outside the surface limits before any work.
    /// </summary>
    [Theory]
    [InlineData(0, 10)]
    [InlineData(10, 0)]
    [InlineData(int.MaxValue, 10)]
    public void MathMlSvgPicture_RenderSvg_InvalidSize_ThrowsArgumentOutOfRange(int width, int height)
    {
        // Arrange
        var document = MathMlDocument.Parse(MathMlTestHelpers.Math(Fraction));

        // Act and Assert
        Assert.Throws<ArgumentOutOfRangeException>(() => document.RenderSvg(width, height, null, TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     Validates that a canceled token stops the export before any work.
    /// </summary>
    [Fact]
    public void MathMlSvgPicture_RenderSvg_CanceledToken_Throws()
    {
        // Arrange
        var document = MathMlDocument.Parse(MathMlTestHelpers.Math(Fraction));
        using var source = new CancellationTokenSource();
        source.Cancel();

        // Act and Assert
        Assert.Throws<OperationCanceledException>(() => document.RenderSvg(null, source.Token));
    }
}
