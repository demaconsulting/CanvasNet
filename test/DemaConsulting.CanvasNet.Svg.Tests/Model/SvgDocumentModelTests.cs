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

    /// <summary>Proves that lists with the same elements are equal and hash alike.</summary>
    [Fact]
    public void SvgList_Equals_SameElements_AreEqualWithSameHash()
    {
        // Arrange: two distinct lists with the same content, and one that differs
        var a = SvgList<int>.From([1, 2, 3]);
        var b = SvgList<int>.From([1, 2, 3]);
        var c = SvgList<int>.From([1, 2, 4]);

        // Act / Assert
        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.NotEqual(a, c);
    }

    /// <summary>Proves that no list, an empty list, and the shared empty list are the same empty value.</summary>
    [Fact]
    public void SvgList_Empty_NullAndEmptyInput_AreTheSharedEmptyList()
    {
        // Act
        var fromNull = SvgList<string>.From(null);
        var fromEmpty = SvgList<string>.From([]);

        // Assert
        Assert.Same(SvgList<string>.Empty, fromNull);
        Assert.Same(SvgList<string>.Empty, fromEmpty);
        Assert.Empty(fromEmpty);
    }

    /// <summary>Proves that the indexer and span expose the elements in order and that a list property compares by content.</summary>
    [Fact]
    public void SvgList_Access_ExposesElementsInOrder_AndListPropertiesCompareByContent()
    {
        // Arrange
        var list = SvgList<string>.From(["a", "b"]);

        // Act / Assert
        Assert.Equal("b", list[1]);
        Assert.Equal(["a", "b"], list.ToArray());
        Assert.Equal(2, list.AsSpan().Length);
        Assert.Equal(new SvgRect { Class = new List<string> { "a", "b" } }, new SvgRect { Class = new[] { "a", "b" } });
    }

    /// <summary>Proves that path data compares by command, not by reference.</summary>
    [Fact]
    public void SvgPathData_Equals_SameCommands_AreEqualAndDifferentAreNot()
    {
        // Arrange: two builds of the same commands and one different
        var a = SvgPathData.FromPath(Line(5));
        var b = SvgPathData.FromPath(Line(5));
        var c = SvgPathData.FromPath(Line(6));

        // Act / Assert
        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.NotEqual(a, c);
        Assert.NotEqual(a, SvgPathData.Empty);
        Assert.False(a.Equals(null));
        Assert.Throws<ArgumentNullException>(() => SvgPathData.FromPath(null!));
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
        Assert.Equal(SvgPathData.FromPath(Build(true, true)), SvgPathData.FromPath(Build(true, true)));
        Assert.NotEqual(SvgPathData.FromPath(Build(true, true)), SvgPathData.FromPath(Build(false, true)));
        Assert.NotEqual(SvgPathData.FromPath(Build(true, true)), SvgPathData.FromPath(Build(true, false)));
    }

    /// <summary>Proves that path data keeps the commands as written and resolves them to absolute geometry.</summary>
    [Fact]
    public void SvgPathData_ToPath_ResolvesRelativeAndShorthandCommands()
    {
        // Arrange: relative moves and lines, a horizontal and a vertical line, and a close, as written
        var data = SvgPathData.Parse("m 10 10 l 5 0 h 5 v 5 z");

        // Act
        var path = data.ToPath();

        // Assert: the commands read back as written; the geometry is absolute
        Assert.Equal("m10 10 l5 0 h5 v5 Z", data.ToString());
        Assert.Equal(5, data.Count);
        Assert.True(data[0].IsRelative);
        Assert.Single(path.Subpaths);
        Assert.Equal(new Vector2(10, 10), path.Subpaths[0].Start);
        Assert.Equal(new Vector2(20, 15), path.Subpaths[0].Commands[2].EndPoint);
        Assert.True(path.Subpaths[0].IsClosed);
    }

    /// <summary>Proves that node records with the same content are equal and a with-copy leaves the original unchanged.</summary>
    [Fact]
    public void SvgNode_With_ChangesCopyOnly_AndEqualContentIsEqual()
    {
        // Arrange
        var original = new SvgRect { Id = "r", Width = new SvgLength(10), Class = ["a"] };
        var same = new SvgRect { Id = "r", Width = new SvgLength(10), Class = ["a"] };

        // Act
        var changed = original with { Width = new SvgLength(20) };

        // Assert
        Assert.Equal(original, same);
        Assert.NotEqual(original, changed);
        Assert.Equal(10, original.Width.Value);
        Assert.Equal(20, changed.Width.Value);
    }

    /// <summary>Proves that an href keeps the text the URL Standard's parser sees.</summary>
    [Fact]
    public void SvgHref_Parse_ClassifiesFragmentDataAndExternal()
    {
        // Act / Assert
        Assert.Equal(SvgHrefKind.Fragment, SvgHref.Parse(" #a ").Kind);
        Assert.Equal("#a", SvgHref.Parse(" #a ").Raw);
        Assert.Equal(SvgHrefKind.Data, SvgHref.Parse("DATA:image/png;base64,AA").Kind);
        Assert.Equal(SvgHrefKind.External, SvgHref.Parse("pic.png").Kind);
    }
    /// <summary>Proves that the id index returns the first node of an id and resolves typed references tolerantly.</summary>
    [Fact]
    public void SvgDocument_FindAndResolve_FirstIdWinsAndWrongTypeIsNull()
    {
        // Arrange: two nodes share the id "dup"; the first is a rect
        var first = new SvgRect { Id = "dup" };
        var second = new SvgCircle { Id = "dup" };
        var group = new SvgGroup { Id = "g", Children = [first, new SvgGroup { Children = [second] }] };
        var document = new SvgDocument(new SvgRoot { Children = [group] });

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
            new SvgDiagnostics([new SvgDiagnostic("svg-test", "m", null, 1)], false));

        // Act / Assert
        Assert.Equal(plain, withFindings);
        Assert.Equal(plain.GetHashCode(), withFindings.GetHashCode());
        Assert.NotEqual(plain, new SvgDocument(new SvgRoot { Id = "y" }));
        Assert.False(plain.Equals((object?)null));
        Assert.Throws<ArgumentNullException>(() => new SvgDocument(null!));
    }

    /// <summary>Proves that the default aspect ratio is xMidYMid meet and that lengths keep their unit.</summary>
    [Fact]
    public void SvgValues_Defaults_AreSpecDefaults()
    {
        // Act / Assert
        Assert.Equal(new SvgAspectRatio(SvgAlign.XMidYMid, false), SvgAspectRatio.Default);
        Assert.Equal(SvgLength.User(2), new SvgLength(2, SvgUnit.None));
        Assert.NotEqual(new SvgLength(2, SvgUnit.Px), new SvgLength(2, SvgUnit.Pt));
        Assert.Null(new SvgRoot().AspectRatio);
        Assert.Equal(SvgAspectRatio.Default, new SvgMarker().AspectRatio);
    }
}
