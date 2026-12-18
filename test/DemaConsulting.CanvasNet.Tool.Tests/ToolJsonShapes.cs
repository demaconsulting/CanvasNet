using static DemaConsulting.CanvasNet.Tool.Tests.JsonShape;

namespace DemaConsulting.CanvasNet.Tool.Tests;

/// <summary>
///     The shapes of the documents that the <c>canvasnet</c> command writes with <c>--json</c>: the properties every
///     consumer may rely on, with their kinds. A document may carry more properties than a shape names.
/// </summary>
/// <remarks>
///     The shapes are the contract of the user guide section <c>Reading the JSON Output</c> (<c>docs/user_guide/canvas-net-tool.md</c>)
///     and of the help topics <c>json</c>, <c>json/results</c>, <c>json/diagnostics</c>, and <c>json/help</c>; change them together
///     with a breaking-change note and an increment of the schema version.
/// </remarks>
internal static partial class ToolJsonShapes
{
    /// <summary>
    ///     The shape of the <c>tool</c> object: the name and the version of the tool.
    /// </summary>
    public static readonly JsonShape Tool = ObjectOf(("name", Str), ("version", Str));

    /// <summary>
    ///     The shape of the size of a picture: a width and a height in pixels.
    /// </summary>
    public static readonly JsonShape Size = ObjectOf(("width", Int), ("height", Int));

    /// <summary>
    ///     The shape of the <c>input</c> object of the commands that draw: the file, its format, and its natural size.
    /// </summary>
    public static readonly JsonShape DrawnInput = ObjectOf(
        [("path", Str), ("format", Str), ("natural", Size)],
        [("pageCount", Int), ("page", Int), ("fragment", Str)]);

    /// <summary>
    ///     The shape of a step of <c>operations</c>: the name of the step, <c>op</c>, and for the steps that the tests
    ///     exercise the fields that step always has. The set of operations grows, so a step with another <c>op</c> only has
    ///     to name it.
    /// </summary>
    public static readonly JsonShape Operation = SwitchOn(
        "op",
        new Dictionary<string, JsonShape>
        {
            ["render"] = ObjectOf(("width", Int), ("height", Int)),
            ["flatten"] = ObjectOf(("background", Str)),
            ["embed"] = ObjectOf(("href", Str), ("format", Str), ("width", Int), ("height", Int)),
            ["bind"] = ObjectOf(
                [("element", Str), ("attribute", Str), ("selector", Str), ("x", Num), ("y", Num)],
                [("id", Str), ("image", Str)]),
            ["resize"] = ObjectOf([("width", Int), ("height", Int)], [("filter", Str)]),
            ["crop"] = ObjectOf(("x", Int), ("y", Int), ("width", Int), ("height", Int), ("clamped", Bool)),
            ["rotate"] = ObjectOf(("degrees", Num), ("width", Int), ("height", Int)),
            ["flip"] = ObjectOf(("axis", OneOf("horizontal", "vertical", "both")), ("width", Int), ("height", Int)),
            ["pad"] = ObjectOf(
                ("left", Int), ("top", Int), ("right", Int), ("bottom", Int), ("color", Str), ("width", Int), ("height", Int))
        });

    /// <summary>
    ///     The shape of an entry of <c>outputs</c> of a command that writes a picture.
    /// </summary>
    public static readonly JsonShape PictureOutput = ObjectOf(
        [("path", Str), ("format", Str), ("width", Int), ("height", Int), ("bytes", Int)],
        [("page", Int), ("kind", Str)]);

    /// <summary>
    ///     The shape of an entry of <c>outputs</c> of a command that writes a file that is not a picture.
    /// </summary>
    public static readonly JsonShape FileOutput = ObjectOf(
        [("path", Str), ("format", Str), ("bytes", Int)],
        [("kind", Str)]);

    /// <summary>
    ///     The shape of an entry of <c>diagnostics</c>.
    /// </summary>
    public static readonly JsonShape Diagnostic = ObjectOf(
        [("source", Str), ("severity", OneOf("unsupported", "warning", "info")), ("code", Str), ("message", Str)],
        [
            ("detail", Str),
            ("location", ObjectOf([], [("file", Str), ("line", Int), ("column", Int), ("pointer", Str)])),
            ("origin", ArrayOf(Str)),
            ("page", Int)
        ]);

    /// <summary>
    ///     The shape of an entry of <c>anchors</c> of an OpenSCAD model.
    /// </summary>
    public static readonly JsonShape Anchor = ObjectOf(
        ("name", Str),
        ("point", TupleOf(3, Num)),
        ("pixel", NullOr(TupleOf(2, Num))),
        ("inside", Bool));

    /// <summary>
    ///     The shape of an entry of <c>positions</c> of a diagram or a chart.
    /// </summary>
    public static readonly JsonShape Position = ObjectOf(
        [
            ("kind", Str),
            ("box", NullOr(ObjectOf(("x", Num), ("y", Num), ("width", Num), ("height", Num)))),
            ("pixel", NullOr(TupleOf(2, Num))),
            ("inside", Bool)
        ],
        [("id", Str), ("text", Str), ("line", Int), ("view", Str), ("name", Str), ("mark", Str)]);

    /// <summary>
    ///     The shape of the <c>error</c> object of a failure document.
    /// </summary>
    public static readonly JsonShape Error = ObjectOf(
        [("code", Str), ("message", Str)],
        [("hint", Str)]);

    /// <summary>
    ///     The shape of the fields that every success document of a command that draws has after the envelope, and that
    ///     <c>render</c>, <c>convert</c>, <c>crop</c>, <c>resize</c>, <c>rotate</c>, <c>flip</c>, and <c>pad</c> share.
    /// </summary>
    public static readonly JsonShape Render = ObjectOf(
        [
            ("tool", Tool),
            ("input", DrawnInput),
            ("operations", ArrayOf(Operation)),
            ("outputs", ArrayOf(PictureOutput)),
            ("diagnostics", ArrayOf(Diagnostic)),
            ("echo", ArrayOf(Str))
        ],
        [
            ("anchors", ArrayOf(Anchor)),
            ("positions", ArrayOf(Position)),
            ("positionsTruncated", Bool)
        ]);

    /// <summary>
    ///     The shape of the <c>formats</c> document.
    /// </summary>
    public static readonly JsonShape Formats = ObjectOf(
        ("tool", Tool),
        ("library", Tool),
        (
            "inputs",
            ArrayOf(ObjectOf(
                ("format", Str),
                ("kind", Str),
                ("extensions", ArrayOf(Str)),
                ("multiPage", Bool),
                ("vector", Bool),
                ("helpTopic", Str)))
        ),
        (
            "outputs",
            ArrayOf(ObjectOf(("format", Str), ("extensions", ArrayOf(Str)), ("alpha", Bool), ("lossy", Bool)))
        ),
        ("quality", ObjectOf(("min", Int), ("max", Int), ("default", Int))),
        ("maxDimension", Int));

    /// <summary>
    ///     The shape of the <c>image</c> object of <c>info</c>.
    /// </summary>
    public static readonly JsonShape InfoImage = ObjectOf(
        ("width", Int), ("height", Int), ("channels", Int), ("hasAlpha", Bool), ("canDecode", Bool), ("frameCount", Int));

    /// <summary>
    ///     The shape of the <c>input</c> object of <c>info</c>.
    /// </summary>
    private static readonly JsonShape InfoInput = ObjectOf(
        [("path", Str), ("format", Str), ("bytes", Int)],
        [("fragment", Str)]);

    /// <summary>
    ///     The shape of the <c>info</c> document of a raster picture or of a drawing: the input and its <c>image</c>.
    /// </summary>
    public static readonly JsonShape InfoImageDocument = ObjectOf(
        [("input", InfoInput), ("image", InfoImage)],
        [("exifOrientation", Int)]);

    /// <summary>
    ///     The shape of the <c>info</c> document of a document with pages (PDF, PPTX, VSDX).
    /// </summary>
    public static readonly JsonShape InfoDocument = ObjectOf(
        ("input", InfoInput),
        (
            "document",
            ObjectOf(
                ("pageCount", Int),
                (
                    "pages",
                    ArrayOf(ObjectOf(
                        [("page", Int), ("width", Int), ("height", Int), ("widthPt", Num), ("heightPt", Num)],
                        [("rotation", Int), ("name", Str)]))
                ))
        ));

    /// <summary>
    ///     The shape of the <c>info</c> document of an OpenSCAD model.
    /// </summary>
    public static readonly JsonShape InfoModel = ObjectOf(
        ("input", InfoInput),
        (
            "model",
            ObjectOf(
                ("modules", ArrayOf(Str)),
                ("functions", ArrayOf(Str)),
                ("directives", ArrayOf(ObjectOf(("kind", OneOf("include", "use")), ("path", Str), ("line", Int))))
            )
        ));

    /// <summary>
    ///     The shape of the <c>info</c> document of a Vega-Lite chart.
    /// </summary>
    public static readonly JsonShape InfoChart = ObjectOf(
        ("input", InfoInput),
        ("image", InfoImage),
        (
            "chart",
            ObjectOf(
                [
                    ("marks", ArrayOf(Str)),
                    (
                        "dataReferences",
                        ArrayOf(ObjectOf([("kind", OneOf("inline", "url", "name", "sequence")), ("line", Int)], [("url", Str), ("rows", Int)]))
                    ),
                    ("parameters", ArrayOf(Str))
                ],
                [("title", Str), ("schemaMajorVersion", Int)])
        ));

    /// <summary>
    ///     The shape of the <c>info</c> document of a Mermaid or PlantUML diagram.
    /// </summary>
    public static readonly JsonShape InfoDiagram = ObjectOf(
        ("input", InfoInput),
        ("image", InfoImage),
        (
            "diagram",
            ObjectOf(
                [("type", Str), ("supported", Bool), ("nodes", Int), ("edges", Int), ("subgraphs", Int)],
                [("direction", Str), ("title", Str), ("accTitle", Str)])
        ));

    /// <summary>
    ///     The shape of the <c>info</c> document of a MathML equation.
    /// </summary>
    public static readonly JsonShape InfoEquation = ObjectOf(
        ("input", InfoInput),
        ("image", InfoImage),
        (
            "equation",
            ObjectOf(
                [("display", OneOf("block", "inline")), ("elements", Int), ("baseline", Int), ("annotations", ArrayOf(Str))],
                [("altText", Str)])
        ));

    /// <summary>
    ///     The shape of one of the two inputs, <c>a</c> and <c>b</c>, of <c>compare</c>.
    /// </summary>
    private static readonly JsonShape CompareSide = ObjectOf(
        ("path", Str),
        ("format", Str),
        ("loadedWidth", Int),
        ("loadedHeight", Int),
        ("width", Int),
        ("height", Int),
        ("operations", ArrayOf(Operation)));

    /// <summary>
    ///     The shape of the fields of a <c>compare</c> document: the result of the comparison. A failure document of a
    ///     threshold that was not met carries them too.
    /// </summary>
    public static readonly JsonShape Compare = ObjectOf(
        [
            ("tool", Tool),
            ("a", CompareSide),
            ("b", CompareSide),
            ("size", Size),
            ("options", ObjectOf(("tolerance", Num), ("background", Str), ("gridColumns", Int), ("gridRows", Int))),
            (
                "metrics",
                ObjectOf(
                    ("identical", Bool),
                    ("mae", Num),
                    ("rmse", Num),
                    ("rmseNormalized", Num),
                    ("psnrDb", NullOr(Num)),
                    ("ssim", Num),
                    ("maxChannelDiff", Num),
                    ("diffPixels", Int),
                    ("diffPixelRatio", Num))
            ),
            (
                "grid",
                ObjectOf(
                    ("columns", Int),
                    ("rows", Int),
                    (
                        "cells",
                        ArrayOf(ObjectOf(
                            ("column", Int),
                            ("row", Int),
                            ("x", Int),
                            ("y", Int),
                            ("width", Int),
                            ("height", Int),
                            ("mae", Num),
                            ("rmse", Num),
                            ("diffPixelRatio", Num)))
                    ))
            ),
            ("worstCells", ArrayOf(ObjectOf(("column", Int), ("row", Int), ("rmse", Num)))),
            (
                "thresholds",
                ObjectOf(
                    ("passed", Bool),
                    (
                        "checks",
                        ArrayOf(ObjectOf(
                            ("metric", Str), ("comparison", Str), ("limit", Num), ("value", NullOr(Num)), ("passed", Bool)))
                    ))
            ),
            ("outputs", ArrayOf(PictureOutput)),
            ("diagnostics", ArrayOf(Diagnostic)),
            ("echo", ArrayOf(Str))
        ],
        [("resize", ObjectOf(("to", Str), ("fit", Str)))]);

    /// <summary>
    ///     The shape of the fields of a <c>montage</c> document.
    /// </summary>
    public static readonly JsonShape Montage = ObjectOf(
        ("tool", Tool),
        (
            "sheet",
            ObjectOf(
                ("width", Int),
                ("height", Int),
                ("columns", Int),
                ("rows", Int),
                ("cellWidth", Int),
                ("cellHeight", Int),
                ("labelHeight", Int),
                ("spacing", Int),
                ("padding", Int),
                ("fit", Str),
                ("labels", Bool),
                ("background", Str))
        ),
        (
            "cells",
            ArrayOf(ObjectOf(
                [
                    ("index", Int),
                    ("column", Int),
                    ("row", Int),
                    ("x", Int),
                    ("y", Int),
                    ("input", Str),
                    ("format", Str),
                    ("loadedWidth", Int),
                    ("loadedHeight", Int),
                    ("mode", OneOf("vector", "raster"))
                ],
                [("page", Int), ("label", Str)]))
        ),
        ("outputs", ArrayOf(PictureOutput)),
        ("diagnostics", ArrayOf(Diagnostic)),
        ("echo", ArrayOf(Str)));

    /// <summary>
    ///     The shape of the fields that <c>inspect colors</c> and <c>inspect pixel</c> share.
    /// </summary>
    public static readonly JsonShape InspectCommon = ObjectOf(
        ("subcommand", OneOf("colors", "pixel")),
        ("tool", Tool),
        ("input", DrawnInput),
        ("operations", ArrayOf(Operation)),
        ("image", ObjectOf(("width", Int), ("height", Int), ("pixels", Int))),
        ("diagnostics", ArrayOf(Diagnostic)),
        ("echo", ArrayOf(Str)));

    /// <summary>
    ///     The shape of the fields of an <c>inspect colors</c> document, after <see cref="InspectCommon"/>.
    /// </summary>
    public static readonly JsonShape InspectColors = ObjectOf(
        ("background", Str),
        (
            "colors",
            ArrayOf(ObjectOf(
                ("hex", Str), ("r", Int), ("g", Int), ("b", Int), ("pixels", Int), ("fraction", Num)))
        ),
        (
            "luma",
            ObjectOf(
                ("mean", Num),
                ("min", Num),
                ("max", Num),
                ("p1", Num),
                ("p50", Num),
                ("p99", Num),
                ("otsu", Num),
                ("histogram", ArrayOf(Int)))
        ));

    /// <summary>
    ///     The shape of the fields of an <c>inspect pixel</c> document, after <see cref="InspectCommon"/>.
    /// </summary>
    public static readonly JsonShape InspectPixel = ObjectOf(
        ("point", ObjectOf(("x", Int), ("y", Int))),
        ("pixel", ObjectOf(("r", Int), ("g", Int), ("b", Int), ("a", Int), ("hex", Str), ("luma", Num))));

    /// <summary>
    ///     The shape of the fields of a <c>flatten</c> document.
    /// </summary>
    public static readonly JsonShape Flatten = ObjectOf(
        [
            ("tool", Tool),
            ("input", DrawnInput),
            ("scale", Num),
            ("flattened", Bool),
            (
                "replaced",
                ArrayOf(ObjectOf(
                    ("href", Str), ("format", Str), ("width", Int), ("height", Int), ("elements", Int), ("bytes", Int)))
            ),
            ("rebased", ArrayOf(ObjectOf(("href", Str), ("newHref", Str)))),
            ("outputs", ArrayOf(FileOutput)),
            ("diagnostics", ArrayOf(Diagnostic)),
            ("echo", ArrayOf(Str))
        ],
        [
            (
                "inlined",
                ArrayOf(ObjectOf(("href", Str), ("format", Str), ("mediaType", Str), ("elements", Int), ("bytes", Int)))
            ),
            ("bindings", ObjectOf(("resolved", Int), ("unresolved", Int)))
        ]);

    /// <summary>
    ///     The shape of the fields of a <c>pandoc-filter --write-shim</c> document.
    /// </summary>
    public static readonly JsonShape PandocFilterShim = ObjectOf(
        ("tool", Tool),
        ("protocol", Int),
        ("outputs", ArrayOf(FileOutput)));

    /// <summary>
    ///     The shape of the fields of the <c>version</c> document of <c>canvasnet --version --json</c>: the tool object
    ///     with the version that <c>--version</c> prints.
    /// </summary>
    public static readonly JsonShape VersionDocument = ObjectOf(("tool", Tool));

    /// <summary>
    ///     The shape of the failure document of a command whose name is not canonical or not known, such as an unknown
    ///     command: <c>command</c> is a string or <c>null</c>.
    /// </summary>
    public static readonly JsonShape AnyFailure = AllOf(
        ObjectOf(("schemaVersion", Int), ("ok", Bool), ("command", NullOr(Str)), ("error", Error)),
        Constant("schemaVersion", ResultWriter.SchemaVersion),
        Constant("ok", false));

    /// <summary>
    ///     The shape of a success document: the envelope of every document, with <c>ok</c> true, and the given fields.
    /// </summary>
    /// <param name="command">The canonical name of the command.</param>
    /// <param name="fields">The shape of the fields of the command, which the document may carry more of.</param>
    /// <returns>The shape.</returns>
    public static JsonShape Success(string command, JsonShape fields)
    {
        return AllOf(Envelope(command, true), fields);
    }

    /// <summary>
    ///     The shape of a failure document: the envelope of every document, with <c>ok</c> false, and the <c>error</c> object.
    /// </summary>
    /// <param name="command">The canonical name of the command, or <see langword="null"/> for a failure before a command was selected.</param>
    /// <returns>The shape.</returns>
    public static JsonShape Failure(string? command)
    {
        return AllOf(Envelope(command, false), ObjectOf(("error", Error)));
    }

    /// <summary>
    ///     The shape of the envelope that starts every document.
    /// </summary>
    /// <param name="command">The canonical name of the command, or <see langword="null"/> when none was selected.</param>
    /// <param name="ok">Whether the document reports success.</param>
    /// <returns>The shape.</returns>
    private static JsonShape Envelope(string? command, bool ok)
    {
        return AllOf(
            ObjectOf(("schemaVersion", Int), ("ok", Bool), ("command", command == null ? NullOr(Str) : Str)),
            Constant("schemaVersion", ResultWriter.SchemaVersion),
            Constant("ok", ok),
            command == null ? Any : Constant("command", command));
    }
}
