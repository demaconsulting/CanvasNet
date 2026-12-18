using DemaConsulting.CanvasNet.Svg.Model;

namespace DemaConsulting.CanvasNet.Svg.Tests.Model;

/// <summary>Unit tests for the SvgFilterModel unit: the filter, its primitives, and their children.</summary>
public class SvgFilterModelTests
{
    /// <summary>Proves that every primitive type is a record that compares by content.</summary>
    [Fact]
    public void SvgFilterPrimitive_Equals_EveryPrimitiveComparesByContent()
    {
        // Arrange: a pair of equal instances for each primitive, built independently
        static SvgFilterPrimitive[] Build(float k) =>
        [
            new SvgFeFlood(),
            new SvgFeGaussianBlur { StdDeviationX = k, StdDeviationY = 2 },
            new SvgFeOffset { Dx = k },
            new SvgFeComposite { Operator = SvgCompositeOperator.Arithmetic, K1 = k },
            new SvgFeMerge { Nodes = [new SvgFeMergeNode(new SvgFilterInput(SvgFilterInputKind.Named, "a"))] },
            new SvgFeBlend { Mode = SvgBlendMode.Luminosity },
            new SvgFeColorMatrix { Type = SvgColorMatrixType.Saturate, Values = [k] },
            new SvgFeComponentTransfer { FuncR = new SvgFeFunc { Channel = SvgChannel.R, Type = SvgFuncType.Linear, Slope = k } },
            new SvgFeMorphology { Operator = SvgMorphologyOperator.Dilate, RadiusX = k },
            new SvgFeConvolveMatrix { OrderX = 3, KernelMatrix = [k, 0, 0] },
            new SvgFeDisplacementMap { Scale = k, XChannel = SvgChannel.R },
            new SvgFeTile(),
            new SvgFeDropShadow { Dx = k },
            new SvgFeImage { Href = SvgHref.Parse("#x") },
            new SvgFeLighting { Kind = SvgLightingKind.Specular, Light = new SvgPointLight(k, 0, 0) },
            new SvgFeTurbulence { BaseFrequencyX = k, NumOctaves = 2 },
        ];

        var left = Build(3);
        var right = Build(3);
        var different = Build(4);

        // Act / Assert
        for (var i = 0; i < left.Length; i++)
        {
            Assert.Equal(left[i], right[i]);
            Assert.Equal(left[i].GetHashCode(), right[i].GetHashCode());
        }

        Assert.Equal(16, left.Select(p => p.GetType()).Distinct().Count());
        Assert.NotEqual(left[1], different[1]);
    }

    /// <summary>Proves that composite primitives enumerate their typed children.</summary>
    [Fact]
    public void SvgFilterPrimitive_GetChildren_CompositesEnumerateTheirChildren()
    {
        // Arrange
        var merge = new SvgFeMerge
        {
            Nodes = [new SvgFeMergeNode(default), new SvgFeMergeNode(default)],
        };
        var transfer = new SvgFeComponentTransfer
        {
            FuncG = new SvgFeFunc { Channel = SvgChannel.G, Type = SvgFuncType.Identity },
            FuncA = new SvgFeFunc { Channel = SvgChannel.A, Type = SvgFuncType.Identity },
        };
        var lighting = new SvgFeLighting { Light = new SvgDistantLight(45, 30) };

        // Act / Assert
        Assert.Equal(2, merge.GetChildren().Count());
        Assert.Equal(2, transfer.GetChildren().Count());
        Assert.Single(lighting.GetChildren());
        Assert.Empty(new SvgFeLighting().GetChildren());
        Assert.Empty(new SvgFeTile().GetChildren());
    }

    /// <summary>Proves that a filter holds its primitives in order and enumerates them.</summary>
    [Fact]
    public void SvgFilter_Primitives_AreEnumeratedInOrder()
    {
        // Arrange
        var blur = new SvgFeGaussianBlur { Result = "blur" };
        var offset = new SvgFeOffset { In = new SvgFilterInput(SvgFilterInputKind.Named, "blur") };
        var filter = new SvgFilter
        {
            Id = "f",
            Units = SvgUnits.UserSpaceOnUse,
            Primitives = [blur, offset],
        };

        // Act
        var children = filter.GetChildren().ToList();

        // Assert
        Assert.Equal(new SvgNode[] { blur, offset }, children);
    }

    /// <summary>Proves that the three light sources and filter inputs compare by value.</summary>
    [Fact]
    public void SvgLightSource_And_FilterInput_CompareByValue()
    {
        // Act / Assert
        Assert.Equal(new SvgSpotLight(1, 2, 3, 4, 5, 6, 7, 8), new SvgSpotLight(1, 2, 3, 4, 5, 6, 7, 8));
        Assert.NotEqual<SvgLightSource>(new SvgPointLight(1, 2, 3), new SvgDistantLight(1, 2));
        Assert.Equal(new SvgFilterInput(SvgFilterInputKind.SourceAlpha, null), new SvgFilterInput(SvgFilterInputKind.SourceAlpha, null));
        Assert.NotEqual(default, new SvgFilterInput(SvgFilterInputKind.Named, "x"));
    }

    /// <summary>Proves that the transfer function defaults are the specification's.</summary>
    [Fact]
    public void SvgFeFunc_Defaults_MatchTheSpecification()
    {
        // Act
        var func = new SvgFeFunc();

        // Assert
        Assert.Equal(1f, func.Slope);
        Assert.Equal(0f, func.Intercept);
        Assert.Equal(1f, func.Amplitude);
        Assert.Equal(1f, func.Exponent);
        Assert.Equal(0f, func.Offset);
    }

    /// <summary>Proves that the documented defaults of the primitives match the specification.</summary>
    [Fact]
    public void SvgFilterPrimitive_Defaults_MatchTheSpecification()
    {
        // Act / Assert
        Assert.Equal(3, new SvgFeConvolveMatrix().OrderX);
        Assert.Equal(SvgChannel.A, new SvgFeDisplacementMap().XChannel);
        Assert.Equal(2, new SvgFeDropShadow().StdDeviationX);
        Assert.Equal(1, new SvgFeLighting().SurfaceScale);
        Assert.Equal(1, new SvgFeTurbulence().NumOctaves);
        Assert.Equal(SvgFilterInputKind.Previous, new SvgFeFlood().In.Kind);
    }
}
