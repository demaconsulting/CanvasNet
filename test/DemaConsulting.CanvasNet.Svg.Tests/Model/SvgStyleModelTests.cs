using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Svg.Model;

namespace DemaConsulting.CanvasNet.Svg.Tests.Model;

/// <summary>Unit tests for the SvgStyleModel unit: specified values, paints, and style interning.</summary>
public class SvgStyleModelTests
{
    /// <summary>Proves that the four value kinds are distinct and the default is unspecified.</summary>
    [Fact]
    public void SvgValue_Kinds_AreDistinctAndDefaultIsUnspecified()
    {
        // Arrange
        var unspecified = default(SvgValue<float>);
        var inherit = SvgValue<float>.Inherit;
        var initial = SvgValue<float>.Initial;
        var value = SvgValue<float>.Of(0.5f);

        // Act / Assert
        Assert.False(unspecified.IsSpecified);
        Assert.True(inherit.IsSpecified);
        Assert.Equal(SvgValueKind.Unspecified, unspecified.Kind);
        Assert.Equal(SvgValueKind.Inherit, inherit.Kind);
        Assert.Equal(SvgValueKind.Initial, initial.Kind);
        Assert.Equal(SvgValueKind.Value, value.Kind);
        Assert.Equal(0.5f, value.Value);
        Assert.NotEqual(inherit, initial);
        Assert.Equal(SvgValue<float>.Of(0.5f), value);
    }

    /// <summary>Proves that styles with the same specified values are equal and a with-copy is independent.</summary>
    [Fact]
    public void SvgStyle_Equals_SameValues_AreEqualAndWithCopyIsIndependent()
    {
        // Arrange
        var a = new SvgStyle { Fill = SvgValue<SvgPaint>.Of(new SvgPaintColor(new Rgba32(1, 2, 3, 255))), Opacity = SvgValue<float>.Of(0.5f) };
        var b = new SvgStyle { Fill = SvgValue<SvgPaint>.Of(new SvgPaintColor(new Rgba32(1, 2, 3, 255))), Opacity = SvgValue<float>.Of(0.5f) };

        // Act
        var copy = a with { Opacity = 1f };

        // Assert
        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.NotEqual(a, copy);
        Assert.Equal(0.5f, a.Opacity.Value);
    }

    /// <summary>Proves that list-valued properties compare by content.</summary>
    [Fact]
    public void SvgStyle_Equals_ListValuedProperties_CompareByContent()
    {
        // Arrange
        var a = new SvgStyle { FontFamily = SvgValue<IReadOnlyList<string>>.Of(["Open Sans", "serif"]) };
        var b = new SvgStyle { FontFamily = SvgValue<IReadOnlyList<string>>.Of(new List<string> { "Open Sans", "serif" }) };
        var c = new SvgStyle { FontFamily = SvgValue<IReadOnlyList<string>>.Of(["Open Sans"]) };

        // Act / Assert
        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.NotEqual(a, c);
    }

    /// <summary>Proves that a font size and a baseline shift hold a keyword or a length, never both.</summary>
    [Fact]
    public void SvgFontSize_And_BaselineShift_KeywordAndLength_AreDistinct()
    {
        // Act / Assert
        Assert.Equal(SvgFontSize.FromKeyword(SvgFontSizeKeyword.Large), SvgFontSize.FromKeyword(SvgFontSizeKeyword.Large));
        Assert.NotEqual(SvgFontSize.FromKeyword(SvgFontSizeKeyword.Large), SvgFontSize.FromKeyword(SvgFontSizeKeyword.Small));
        Assert.Null(((SvgFontSize)SvgLength.User(12)).Keyword);
        Assert.Equal(SvgBaselineShiftKeyword.Super, SvgBaselineShift.FromKeyword(SvgBaselineShiftKeyword.Super).Keyword);
        Assert.NotEqual((SvgBaselineShift)SvgLength.User(0), SvgBaselineShift.FromKeyword(SvgBaselineShiftKeyword.Baseline));
    }

    /// <summary>Proves that paints compare by content, including a paint server reference with a fallback.</summary>
    [Fact]
    public void SvgPaint_Equals_ComparesContent()
    {
        // Act / Assert
        Assert.Equal(new SvgPaintColor(new Rgba32(9, 9, 9, 255)), new SvgPaintColor(new Rgba32(9, 9, 9, 255)));
        Assert.NotEqual<SvgPaint>(new SvgPaintColor(new Rgba32(9, 9, 9, 255)), SvgPaintNone.Instance);
        Assert.Equal(
            new SvgPaintReference(new SvgRef<SvgPaintServer>("g"), SvgPaintNone.Instance),
            new SvgPaintReference(new SvgRef<SvgPaintServer>("g"), SvgPaintNone.Instance));
        Assert.NotEqual(
            new SvgPaintReference(new SvgRef<SvgPaintServer>("g"), null),
            new SvgPaintReference(new SvgRef<SvgPaintServer>("h"), null));
    }

    /// <summary>Proves that the Pool returns one shared instance for equal styles.</summary>
    [Fact]
    public void SvgStylePool_Intern_EqualStyles_ShareOneInstance()
    {
        // Arrange
        var Pool = new SvgStylePool();
        var first = new SvgStyle { StrokeWidth = SvgValue<SvgLength>.Of(new SvgLength(2)) };
        var second = new SvgStyle { StrokeWidth = SvgValue<SvgLength>.Of(new SvgLength(2)) };
        var other = new SvgStyle { StrokeWidth = SvgValue<SvgLength>.Of(new SvgLength(3)) };

        // Act
        var a = Pool.Intern(first);
        var b = Pool.Intern(second);
        var c = Pool.Intern(other);

        // Assert
        Assert.Same(a, b);
        Assert.NotSame(a, c);
        Assert.Equal(2, Pool.Count);
    }

    /// <summary>Proves that an empty style interns to the shared empty singleton.</summary>
    [Fact]
    public void SvgStylePool_Intern_EmptyStyle_ReturnsEmptySingleton()
    {
        // Arrange
        var Pool = new SvgStylePool();

        // Act
        var result = Pool.Intern(new SvgStyle());

        // Assert
        Assert.Same(SvgStyle.Empty, result);
        Assert.Equal(0, Pool.Count);
    }

    /// <summary>Proves that font weights compare by kind and number.</summary>
    [Fact]
    public void SvgFontWeight_Equals_ComparesKindAndNumber()
    {
        // Act / Assert
        Assert.Equal(new SvgFontWeight(SvgFontWeightKind.Number, 700), new SvgFontWeight(SvgFontWeightKind.Number, 700));
        Assert.NotEqual(new SvgFontWeight(SvgFontWeightKind.Number, 700), new SvgFontWeight(SvgFontWeightKind.Bolder, 0));
    }
}
