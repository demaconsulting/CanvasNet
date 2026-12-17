using System.Numerics;
using DemaConsulting.CanvasNet.Geometry;
using DemaConsulting.CanvasNet.Svg.Model;
using Path = DemaConsulting.CanvasNet.Geometry.Path;

namespace DemaConsulting.CanvasNet.Svg.Tests.Model;

/// <summary>
///     Unit tests for the SvgDocumentModel unit: the value types, the node records, and the document with its
///     id index.
/// </summary>
public class SvgDocumentModelTests
{
    /// <summary>Builds a small path from a start point and a line.</summary>
    /// <param name="x">The x of the line end.</param>
    /// <returns>The path.</returns>
    private static Path Line(float x) => new PathBuilder().MoveTo(Vector2.Zero).LineTo(new Vector2(x, 1)).Build();

    /// <summary>Proves that equatable arrays with the same elements are equal and hash alike.</summary>
    [Fact]
    public void EquatableArray_Equals_SameElements_AreEqualWithSameHash()
    {
        // Arrange: two distinct arrays with the same content, and one that differs
        var a = new EquatableArray<int>([1, 2, 3]);
        var b = new EquatableArray<int>([1, 2, 3]);
        var c = new EquatableArray<int>([1, 2, 4]);

        // Act / Assert
        Assert.Equal(a, b);
        Assert.True(a == b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.NotEqual(a, c);
        Assert.True(a != c);
    }

    /// <summary>Proves that the default array and an empty array are the same empty value.</summary>
    [Fact]
    public void EquatableArray_Empty_DefaultAndEmptyArray_AreEqual()
    {
        // Arrange
        var fromDefault = default(EquatableArray<string>);
        var fromEmpty = new EquatableArray<string>([]);

        // Act / Assert
        Assert.Equal(fromDefault, fromEmpty);
        Assert.True(fromDefault.IsEmpty);
        Assert.Empty(fromEmpty);
        Assert.True(fromEmpty.IsEmpty);
        Assert.Throws<ArgumentNullException>(() => new EquatableArray<string>(null!));
    }

    /// <summary>Proves that the indexer, enumerator, and span expose the elements in order.</summary>
    [Fact]
    public void EquatableArray_Access_ExposesElementsInOrder()
    {
        // Arrange
        var array = EquatableArray<string>.From(["a", "b"]);

        // Act / Assert
        Assert.Equal("b", array[1]);
        Assert.Equal(["a", "b"], array.ToArray());
        Assert.Equal(2, array.AsSpan().Length);
    }

    /// <summary>Proves that path data compares by geometry, not by reference.</summary>
    [Fact]
    public void SvgPathData_Equals_SameGeometry_AreEqualAndDifferentAreNot()
    {
        // Arrange: two builds of the same geometry and one different
        var a = new SvgPathData(Line(5));
        var b = new SvgPathData(Line(5));
        var c = new SvgPathData(Line(6));

        // Act / Assert
        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.NotEqual(a, c);
        Assert.NotEqual(a, SvgPathData.Empty);
        Assert.False(a.Equals(null));
        Assert.Throws<ArgumentNullException>(() => new SvgPathData(null!));
    }

    /// <summary>Proves that path data compares every command field, curves, arcs, and closed flags included.</summary>
    [Fact]
    public void SvgPathData_Equals_CurvesArcsAndClose_CompareEveryField()
    {
        // Arrange
        static Path Build(bool large, bool close)
        {
            var builder = new PathBuilder().MoveTo(Vector2.Zero)
                .QuadraticBezierTo(new Vector2(1, 1), new Vector2(2, 0))
                .CubicBezierTo(new Vector2(3, 1), new Vector2(4, 1), new Vector2(5, 0))
                .ArcTo(new Vector2(2, 2), 10, large, true, new Vector2(9, 0));
            return close ? builder.Close().Build() : builder.Build();
        }

        // Act / Assert
        Assert.Equal(new SvgPathData(Build(true, true)), new SvgPathData(Build(true, true)));
        Assert.NotEqual(new SvgPathData(Build(true, true)), new SvgPathData(Build(false, true)));
        Assert.NotEqual(new SvgPathData(Build(true, true)), new SvgPathData(Build(true, false)));
    }

    /// <summary>Proves that node records with the same content are equal and a with-copy leaves the original unchanged.</summary>
    [Fact]
    public void SvgNode_With_ChangesCopyOnly_AndEqualContentIsEqual()
    {
        // Arrange
        var original = new SvgRect { Id = "r", Width = new SvgLength(10), Class = new EquatableArray<string>(["a"]) };
        var same = new SvgRect { Id = "r", Width = new SvgLength(10), Class = new EquatableArray<string>(["a"]) };

        // Act
        var changed = original with { Width = new SvgLength(20) };

        // Assert
        Assert.Equal(original, same);
        Assert.NotEqual(original, changed);
        Assert.Equal(10, original.Width.Value);
        Assert.Equal(20, changed.Width.Value);
    }

    /// <summary>Proves that the producer tag is ignored by equality.</summary>
    [Fact]
    public void SvgTag_Equals_IgnoresValue()
    {
        // Arrange
        var a = new SvgGroup { Extras = new SvgExtras(Tag: new SvgTag("one")) };
        var b = new SvgGroup { Extras = new SvgExtras(Tag: new SvgTag(42)) };

        // Act / Assert
        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.Equal("one", a.Extras.Tag.Value);
    }

    /// <summary>Proves that the id index returns the first node of an id and resolves typed references tolerantly.</summary>
    [Fact]
    public void SvgDocument_FindAndResolve_FirstIdWinsAndWrongTypeIsNull()
    {
        // Arrange: two nodes share the id "dup"; the first is a rect
        var first = new SvgRect { Id = "dup" };
        var second = new SvgCircle { Id = "dup" };
        var group = new SvgGroup { Id = "g", Children = new EquatableArray<SvgNode>([first, new SvgGroup { Children = new EquatableArray<SvgNode>([second]) }]) };
        var document = new SvgDocument(new SvgRoot { Children = new EquatableArray<SvgNode>([group]) });

        // Act / Assert
        Assert.Same(first, document.Find("dup"));
        Assert.Same(group, document.Resolve(new SvgRef<SvgGroup>("g")));
        Assert.Null(document.Resolve(new SvgRef<SvgCircle>("dup")));
        Assert.Null(document.Find("missing"));
    }

    /// <summary>Proves that documents compare by their root only, so diagnostics do not matter.</summary>
    [Fact]
    public void SvgDocument_Equals_ComparesRootNotDiagnostics()
    {
        // Arrange
        var root = new SvgRoot { Id = "x" };
        var plain = new SvgDocument(root);
        var withFindings = new SvgDocument(
            root,
            new SvgDiagnostics(new EquatableArray<SvgDiagnostic>([new SvgDiagnostic("svg-test", "m", null, 1)]), false));

        // Act / Assert
        Assert.Equal(plain, withFindings);
        Assert.Equal(plain.GetHashCode(), withFindings.GetHashCode());
        Assert.NotEqual(plain, new SvgDocument(new SvgRoot { Id = "y" }));
        Assert.False(plain.Equals((object?)null));
        Assert.Throws<ArgumentNullException>(() => new SvgDocument(null!));
    }

    /// <summary>Proves that href values are classified as fragment, data, or external.</summary>
    [Fact]
    public void SvgHref_Parse_ClassifiesFragmentDataAndExternal()
    {
        // Act / Assert
        Assert.Equal(SvgHrefKind.Fragment, SvgHref.Parse(" #a ").Kind);
        Assert.Equal("#a", SvgHref.Parse(" #a ").Raw);
        Assert.Equal(" #a ", SvgHref.Parse(" #a ").Source);
        Assert.Equal(SvgHrefKind.Data, SvgHref.Parse("DATA:image/png;base64,AA").Kind);
        Assert.Equal(SvgHrefKind.External, SvgHref.Parse("pic.png").Kind);
    }

    /// <summary>Proves that opaque tombstones compare by name and text length.</summary>
    [Fact]
    public void SvgOpaqueElement_Equals_ComparesNameAndTextLength()
    {
        // Act / Assert
        Assert.Equal(new SvgOpaqueElement("foreignObject", 3), new SvgOpaqueElement("foreignObject", 3));
        Assert.NotEqual(new SvgOpaqueElement("foreignObject", 3), new SvgOpaqueElement("foreignObject", 4));
    }

    /// <summary>Proves that the default aspect ratio is xMidYMid meet and that lengths keep their unit.</summary>
    [Fact]
    public void SvgValues_Defaults_AreSpecDefaults()
    {
        // Act / Assert
        Assert.Equal(new SvgAspectRatio(SvgAlign.XMidYMid, false), SvgAspectRatio.Default);
        Assert.Equal(SvgLength.User(2), new SvgLength(2, SvgUnit.None));
        Assert.NotEqual(new SvgLength(2, SvgUnit.Px), new SvgLength(2, SvgUnit.Pt));
        Assert.Equal(new SvgRoot().AspectRatio, SvgAspectRatio.Default);
    }
}
