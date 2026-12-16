using System.Text.Json;

namespace DemaConsulting.CanvasNet.Tool.Tests;

/// <summary>
///     Describes the shape of a JSON value for the tests of the tool's <c>--json</c> documents: the kind of the value
///     and, for an object, the properties it must have and, for an array, the shape of every item.
/// </summary>
/// <remarks>
///     <para>
///         A shape fails on a missing property, on a property of the wrong kind, and on an array item of the wrong shape.
///         It tolerates a property that the shape does not name, so that a document can grow compatibly: only removing or
///         renaming a property, or changing its kind, breaks the shape.
///     </para>
///     <para>
///         The kinds are the JSON kinds, with <see cref="Int"/> for a number that has no fraction and
///         <see cref="Num"/> for any number (a value such as <c>1</c> that the tool writes without a decimal point for a
///         fractional quantity is still a <see cref="Num"/>).
///     </para>
/// </remarks>
internal sealed class JsonShape
{
    /// <summary>
    ///     The check of the shape: gets the value and its path, and returns a description of the first mismatch, or
    ///     <see langword="null"/> when the value has the shape.
    /// </summary>
    private readonly Func<JsonElement, string, string?> _check;

    /// <summary>
    ///     Initializes a new instance of the <see cref="JsonShape"/> class.
    /// </summary>
    /// <param name="check">The check of the shape.</param>
    private JsonShape(Func<JsonElement, string, string?> check)
    {
        _check = check;
    }

    /// <summary>
    ///     Gets the shape of any value.
    /// </summary>
    public static JsonShape Any { get; } = new((_, _) => null);

    /// <summary>
    ///     Gets the shape of a string.
    /// </summary>
    public static JsonShape Str { get; } = OfKind(JsonValueKind.String, "a string");

    /// <summary>
    ///     Gets the shape of a boolean.
    /// </summary>
    public static JsonShape Bool { get; } = new((value, path) =>
        value.ValueKind is JsonValueKind.True or JsonValueKind.False ? null : Mismatch(path, "a boolean", value));

    /// <summary>
    ///     Gets the shape of any number.
    /// </summary>
    public static JsonShape Num { get; } = OfKind(JsonValueKind.Number, "a number");

    /// <summary>
    ///     Gets the shape of a number without a fraction.
    /// </summary>
    public static JsonShape Int { get; } = new((value, path) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _) ? null : Mismatch(path, "an integer", value));

    /// <summary>
    ///     Gets the shape of an object that has any properties.
    /// </summary>
    public static JsonShape AnyObject { get; } = OfKind(JsonValueKind.Object, "an object");

    /// <summary>
    ///     Creates the shape of an object with required properties.
    /// </summary>
    /// <param name="required">The names and shapes of the properties that must be present.</param>
    /// <returns>The shape.</returns>
    public static JsonShape ObjectOf(params (string Name, JsonShape Shape)[] required)
    {
        return ObjectOf(required, []);
    }

    /// <summary>
    ///     Creates the shape of an object with required and optional properties.
    /// </summary>
    /// <param name="required">The names and shapes of the properties that must be present.</param>
    /// <param name="optional">The names and shapes of the properties that may be present, and then have the shape.</param>
    /// <returns>The shape.</returns>
    public static JsonShape ObjectOf(
        IReadOnlyList<(string Name, JsonShape Shape)> required,
        IReadOnlyList<(string Name, JsonShape Shape)> optional)
    {
        return new JsonShape((value, path) =>
        {
            if (value.ValueKind != JsonValueKind.Object)
            {
                return Mismatch(path, "an object", value);
            }

            foreach (var (name, shape) in required)
            {
                if (!value.TryGetProperty(name, out var property))
                {
                    return $"{path}.{name} is missing";
                }

                if (shape._check(property, $"{path}.{name}") is { } mismatch)
                {
                    return mismatch;
                }
            }

            foreach (var (name, shape) in optional)
            {
                if (value.TryGetProperty(name, out var property) && shape._check(property, $"{path}.{name}") is { } mismatch)
                {
                    return mismatch;
                }
            }

            return null;
        });
    }

    /// <summary>
    ///     Creates the shape of an array whose items all have one shape.
    /// </summary>
    /// <param name="item">The shape of every item.</param>
    /// <returns>The shape.</returns>
    public static JsonShape ArrayOf(JsonShape item)
    {
        return new JsonShape((value, path) =>
        {
            if (value.ValueKind != JsonValueKind.Array)
            {
                return Mismatch(path, "an array", value);
            }

            var index = 0;
            foreach (var element in value.EnumerateArray())
            {
                if (item._check(element, $"{path}[{index}]") is { } mismatch)
                {
                    return mismatch;
                }

                index++;
            }

            return null;
        });
    }

    /// <summary>
    ///     Creates the shape of an array of a fixed length whose items all have one shape, such as a point.
    /// </summary>
    /// <param name="length">The number of items.</param>
    /// <param name="item">The shape of every item.</param>
    /// <returns>The shape.</returns>
    public static JsonShape TupleOf(int length, JsonShape item)
    {
        var items = ArrayOf(item);
        return new JsonShape((value, path) =>
            items._check(value, path) ?? (value.GetArrayLength() == length ? null : $"{path} has {value.GetArrayLength()} items, not {length}"));
    }

    /// <summary>
    ///     Creates the shape of a value that is either JSON <c>null</c> or has another shape.
    /// </summary>
    /// <param name="shape">The shape of the value when it is not <c>null</c>.</param>
    /// <returns>The shape.</returns>
    public static JsonShape NullOr(JsonShape shape)
    {
        return new JsonShape((value, path) => value.ValueKind == JsonValueKind.Null ? null : shape._check(value, path));
    }

    /// <summary>
    ///     Creates the shape of a string with one of the given values.
    /// </summary>
    /// <param name="values">The accepted values.</param>
    /// <returns>The shape.</returns>
    public static JsonShape OneOf(params string[] values)
    {
        return new JsonShape((value, path) =>
            value.ValueKind == JsonValueKind.String && values.Contains(value.GetString())
                ? null
                : $"{path} is {value.GetRawText()}, not one of {string.Join(", ", values)}");
    }

    /// <summary>
    ///     Creates the shape of an object whose property has one value.
    /// </summary>
    /// <typeparam name="T">The type of the value: a string, an integer, or a boolean.</typeparam>
    /// <param name="name">The name of the property.</param>
    /// <param name="expected">The value of the property.</param>
    /// <returns>The shape.</returns>
    public static JsonShape Constant<T>(string name, T expected)
    {
        var expectedText = JsonSerializer.Serialize(expected);
        return new JsonShape((value, path) =>
            value.ValueKind == JsonValueKind.Object && value.TryGetProperty(name, out var property) && property.GetRawText() == expectedText
                ? null
                : $"{path}.{name} is not {expectedText}");
    }

    /// <summary>
    ///     Creates the shape of a value that has every one of the given shapes.
    /// </summary>
    /// <param name="shapes">The shapes, checked in order.</param>
    /// <returns>The shape.</returns>
    public static JsonShape AllOf(params JsonShape[] shapes)
    {
        return new JsonShape((value, path) => shapes.Select(s => s._check(value, path)).FirstOrDefault(m => m != null));
    }

    /// <summary>
    ///     Parses the standard output of a command as exactly one JSON document.
    /// </summary>
    /// <param name="stdOut">The captured standard output.</param>
    /// <returns>The document; the caller disposes it.</returns>
    public static JsonDocument ParseSingleDocument(string stdOut)
    {
        var text = stdOut.TrimEnd('\r', '\n');
        Assert.False(string.IsNullOrWhiteSpace(text), "The command wrote no document to standard output.");
        Assert.False(text.Contains('\n'), "The command wrote more than one line to standard output.");
        return JsonDocument.Parse(text);
    }

    /// <summary>
    ///     Gets the first mismatch between a value and the shape.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>A description of the first mismatch, naming the path of the value, or <see langword="null"/> when the value has the shape.</returns>
    public string? FirstMismatch(JsonElement value)
    {
        return _check(value, "$");
    }

    /// <summary>
    ///     Asserts that a value has the shape.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="what">What the value is, for the failure message.</param>
    public void AssertMatches(JsonElement value, string what)
    {
        if (FirstMismatch(value) is { } mismatch)
        {
            Assert.Fail($"The {what} document does not have the expected shape: {mismatch}. Document: {Truncate(value.GetRawText())}");
        }
    }

    /// <summary>
    ///     Creates the shape of a value of one JSON kind.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <param name="description">The kind for a message.</param>
    /// <returns>The shape.</returns>
    private static JsonShape OfKind(JsonValueKind kind, string description)
    {
        return new JsonShape((value, path) => value.ValueKind == kind ? null : Mismatch(path, description, value));
    }

    /// <summary>
    ///     Describes a value that is not of the expected kind.
    /// </summary>
    /// <param name="path">The path of the value.</param>
    /// <param name="expected">What was expected.</param>
    /// <param name="actual">The value.</param>
    /// <returns>The description.</returns>
    private static string Mismatch(string path, string expected, JsonElement actual)
    {
        return $"{path} is {actual.ValueKind}, not {expected}";
    }

    /// <summary>
    ///     Shortens a long document for a failure message.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The text, cut at 600 characters.</returns>
    private static string Truncate(string text)
    {
        return text.Length <= 600 ? text : text[..600] + "...";
    }
}
