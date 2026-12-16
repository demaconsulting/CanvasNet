using System.Text.Json;
using static DemaConsulting.CanvasNet.Tool.Tests.JsonShape;

namespace DemaConsulting.CanvasNet.Tool.Tests;

/// <summary>
///     Unit tests for the JsonShape test helper: the shapes that pin the <c>--json</c> documents must fail on a missing or
///     wrongly typed property and tolerate an added one, or they would pin nothing.
/// </summary>
public class JsonShapeTests
{
    /// <summary>
    ///     The shape used by the tests: a nested object with an array, an optional property, and a nullable one.
    /// </summary>
    private static readonly JsonShape Sample = ObjectOf(
        [
            ("name", Str),
            ("count", Int),
            ("size", ObjectOf(("width", Num))),
            ("items", ArrayOf(ObjectOf(("id", Str)))),
            ("point", NullOr(TupleOf(2, Num)))
        ],
        [("note", Str)]);

    /// <summary>
    ///     Gets the first mismatch of a document with the sample shape.
    /// </summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The mismatch, or <see langword="null"/> when the document has the shape.</returns>
    private static string? Mismatch(string json)
    {
        using var document = JsonDocument.Parse(json);
        return Sample.FirstMismatch(document.RootElement);
    }

    /// <summary>
    ///     Test that a document with every property and more is accepted: the output may grow.
    /// </summary>
    [Fact]
    public void JsonShape_FirstMismatch_AddedProperties_AreTolerated()
    {
        // Arrange / Act: a document with extra properties at every level
        var mismatch = Mismatch(
            """{"name":"a","count":1,"size":{"width":2.5,"extra":1},"items":[{"id":"x","more":true}],"point":null,"added":{"x":1}}""");

        // Assert
        Assert.Null(mismatch);
    }

    /// <summary>
    ///     Test that a missing property fails at the top level and in a nested object and an array item, and that a
    ///     property of the wrong kind fails (including a fraction where an integer is required and an optional property
    ///     that is present but wrongly typed), each naming its path.
    /// </summary>
    [Theory]
    [InlineData("""{"count":1,"size":{"width":2},"items":[],"point":null}""", "$.name is missing")]
    [InlineData("""{"name":"a","count":1,"size":{},"items":[],"point":null}""", "$.size.width is missing")]
    [InlineData("""{"name":"a","count":1,"size":{"width":2},"items":[{"id":"x"},{}],"point":null}""", "$.items[1].id is missing")]
    [InlineData("""{"name":"a","count":1,"size":{"width":2},"items":[]}""", "$.point is missing")]
    [InlineData("""{"name":1,"count":1,"size":{"width":2},"items":[],"point":null}""", "$.name is Number, not a string")]
    [InlineData("""{"name":"a","count":1.5,"size":{"width":2},"items":[],"point":null}""", "$.count is Number, not an integer")]
    [InlineData("""{"name":"a","count":"1","size":{"width":2},"items":[],"point":null}""", "$.count is String, not an integer")]
    [InlineData("""{"name":"a","count":1,"size":[],"items":[],"point":null}""", "$.size is Array, not an object")]
    [InlineData("""{"name":"a","count":1,"size":{"width":2},"items":{},"point":null}""", "$.items is Object, not an array")]
    [InlineData("""{"name":"a","count":1,"size":{"width":2},"items":[{"id":3}],"point":null}""", "$.items[0].id is Number, not a string")]
    [InlineData("""{"name":"a","count":1,"size":{"width":2},"items":[],"point":[1]}""", "$.point has 1 items, not 2")]
    [InlineData("""{"name":"a","count":1,"size":{"width":2},"items":[],"point":null,"note":false}""", "$.note is False, not a string")]
    public void JsonShape_FirstMismatch_MissingOrWrongKind_FailsWithThePath(string json, string expected)
    {
        // Act
        var mismatch = Mismatch(json);

        // Assert
        Assert.Equal(expected, mismatch);
    }

    /// <summary>
    ///     Test that the value of a constant property and a closed list of strings are checked, and that a document that
    ///     is not an object fails.
    /// </summary>
    [Fact]
    public void JsonShape_ConstantAndOneOf_RejectOtherValues()
    {
        // Arrange
        using var document = JsonDocument.Parse("""{"ok":true,"kind":"card"}""");
        var root = document.RootElement;

        // Act / Assert: the right values match, the others do not
        Assert.Null(Constant("ok", true).FirstMismatch(root));
        Assert.NotNull(Constant("ok", false).FirstMismatch(root));
        Assert.Null(ObjectOf(("kind", OneOf("card", "index"))).FirstMismatch(root));
        Assert.NotNull(ObjectOf(("kind", OneOf("topics"))).FirstMismatch(root));
        using var notAnObject = JsonDocument.Parse("[]");
        Assert.NotNull(ObjectOf(("ok", Bool)).FirstMismatch(notAnObject.RootElement));
    }

    /// <summary>
    ///     Test that a failed shape is reported as a test failure that names the document.
    /// </summary>
    [Fact]
    public void JsonShape_AssertMatches_Mismatch_FailsTheTest()
    {
        // Arrange
        using var document = JsonDocument.Parse("""{"name":"a"}""");

        // Act
        var failure = Record.Exception(() => Sample.AssertMatches(document.RootElement, "sample"));

        // Assert: the failure names the document, the path, and the text
        Assert.NotNull(failure);
        Assert.Contains("The sample document does not have the expected shape: $.count is missing", failure.Message);
    }

    /// <summary>
    ///     Test that an object shape that no value has matched is reported, and is no longer reported once one has.
    /// </summary>
    [Fact]
    public void JsonShape_Unexercised_ReportsShapesNoValueMatched()
    {
        // Arrange: a shape with a nested object shape that the first value does not have
        var nested = ObjectOf(("id", Str));
        var shape = ObjectOf([("name", Str)], [("nested", ArrayOf(nested))]);
        using var first = JsonDocument.Parse("""{"name":"a"}""");
        using var second = JsonDocument.Parse("""{"name":"a","nested":[{"id":"x"}]}""");

        // Act
        Assert.Null(shape.FirstMismatch(first.RootElement));
        var afterFirst = Unexercised([shape]);
        Assert.Null(shape.FirstMismatch(second.RootElement));
        var afterSecond = Unexercised([shape]);

        // Assert: only the nested shape was left over, and then nothing
        Assert.Equal(["id"], afterFirst);
        Assert.Empty(afterSecond);
    }

    /// <summary>
    ///     Test that a shape selected by a property is used for the values it names, and that a value it does not name
    ///     only has to carry the property.
    /// </summary>
    [Fact]
    public void JsonShape_SwitchOn_SelectsTheShapeByTheProperty()
    {
        // Arrange
        var shape = SwitchOn("op", new Dictionary<string, JsonShape> { ["crop"] = ObjectOf(("x", Int)) });
        using var known = JsonDocument.Parse("""{"op":"crop","x":1}""");
        using var wrong = JsonDocument.Parse("""{"op":"crop"}""");
        using var unknown = JsonDocument.Parse("""{"op":"new"}""");
        using var noOp = JsonDocument.Parse("""{"x":1}""");

        // Act / Assert
        Assert.Null(shape.FirstMismatch(known.RootElement));
        Assert.Equal("$.x is missing", shape.FirstMismatch(wrong.RootElement));
        Assert.Null(shape.FirstMismatch(unknown.RootElement));
        Assert.Equal("$.op is missing", shape.FirstMismatch(noOp.RootElement));
    }

    /// <summary>
    ///     Test that standard output must be exactly one line holding one document.
    /// </summary>
    [Fact]
    public void JsonShape_ParseSingleDocument_MoreThanOneLine_Fails()
    {
        // Act
        using var single = ParseSingleDocument("""{"a":1}""" + Environment.NewLine);
        var empty = Record.Exception(() => ParseSingleDocument(string.Empty));
        var two = Record.Exception(() => ParseSingleDocument("{}\n{}\n"));

        // Assert
        Assert.Equal(1, single.RootElement.GetProperty("a").GetInt32());
        Assert.NotNull(empty);
        Assert.NotNull(two);
    }
}
