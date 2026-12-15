using System.Numerics;
using DemaConsulting.CanvasNet.Svg.Model;

namespace DemaConsulting.CanvasNet.Svg.Tests.Model;

/// <summary>
///     Subsystem tests of the Model subsystem: the document model, the style model, and the filter model working
///     together as one immutable, value-comparable tree.
/// </summary>
public class ModelTests
{
    /// <summary>Builds the same small document each call, from independent instances.</summary>
    /// <returns>A document using shapes, a gradient, a filter, text, and a use.</returns>
    private static SvgDocument BuildDocument()
    {
        var style = new SvgStyle { Fill = SvgValue<SvgPaint>.Of(new SvgPaintReference(new SvgRef<SvgPaintServer>("grad"), null)) };
        var gradient = new SvgLinearGradient
        {
            Id = "grad",
            Stops = new EquatableArray<SvgStop>([new SvgStop { Id = "s0", Offset = 0 }, new SvgStop { Id = "s1", Offset = 1 }]),
        };
        var filter = new SvgFilter
        {
            Id = "fx",
            Primitives = new EquatableArray<SvgFilterPrimitive>([new SvgFeMerge { Id = "merge", Nodes = new EquatableArray<SvgFeMergeNode>([new SvgFeMergeNode(default)]) }]),
        };
        var children = new SvgNode[]
        {
            new SvgDefs { Children = new EquatableArray<SvgNode>([gradient, filter]) },
            new SvgRect { Id = "r", Style = style, Width = new SvgLength(10), Transform = Matrix3x2.CreateTranslation(1, 2) },
            new SvgText { Id = "t", Content = new EquatableArray<SvgNode>([new SvgTextRun("hi"), new SvgTspan { Id = "ts" }]) },
            new SvgUse { Href = new SvgRef<SvgNode>("r") },
        };
        return new SvgDocument(new SvgRoot { Children = new EquatableArray<SvgNode>(children) });
    }

    /// <summary>Proves that two documents built independently with the same content are equal.</summary>
    [Fact]
    public void Model_Equality_IndependentlyBuiltDocuments_AreEqual()
    {
        // Arrange / Act
        var a = BuildDocument();
        var b = BuildDocument();

        // Assert
        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    /// <summary>Proves that a change anywhere in the tree makes the documents differ.</summary>
    [Fact]
    public void Model_Equality_ChangeDeepInTree_MakesDocumentsDiffer()
    {
        // Arrange
        var a = BuildDocument();
        var defs = (SvgDefs)a.Root.Children[0];
        var gradient = (SvgLinearGradient)defs.Children[0];
        var changedGradient = gradient with { Stops = new EquatableArray<SvgStop>([new SvgStop { Id = "s0", Offset = 0.5f }, gradient.Stops[1]]) };
        var changedRoot = a.Root with
        {
            Children = new EquatableArray<SvgNode>([defs with { Children = new EquatableArray<SvgNode>([changedGradient, defs.Children[1]]) }, a.Root.Children[1], a.Root.Children[2], a.Root.Children[3]]),
        };

        // Act
        var b = new SvgDocument(changedRoot);

        // Assert
        Assert.NotEqual(a, b);
    }

    /// <summary>Proves that the id index reaches nodes in every kind of container: stops, primitives, and merge nodes' parents.</summary>
    [Fact]
    public void Model_IdIndex_ReachesStopsPrimitivesAndTextSpans()
    {
        // Arrange
        var document = BuildDocument();

        // Act / Assert
        Assert.IsType<SvgStop>(document.Find("s1"));
        Assert.IsType<SvgFeMerge>(document.Find("merge"));
        Assert.IsType<SvgTspan>(document.Find("ts"));
        Assert.NotNull(document.Resolve(new SvgRef<SvgFilter>("fx")));
        Assert.Null(document.Resolve(new SvgRef<SvgFilter>("grad")));
    }

    /// <summary>Proves that styles built separately but equal compare equal inside nodes.</summary>
    [Fact]
    public void Model_StyleEquality_EqualStylesInNodes_CompareEqual()
    {
        // Arrange
        var a = new SvgRect { Style = new SvgStyle { Opacity = SvgValue<float>.Of(0.5f) } };
        var b = new SvgRect { Style = new SvgStyle { Opacity = SvgValue<float>.Of(0.5f) } };

        // Act / Assert
        Assert.Equal(a, b);
        Assert.NotSame(a.Style, b.Style);
    }
}
