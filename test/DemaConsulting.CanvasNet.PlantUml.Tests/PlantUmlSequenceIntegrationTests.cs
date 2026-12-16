using DemaConsulting.CanvasNet.PlantUml.Scenegraph;

namespace DemaConsulting.CanvasNet.PlantUml.Tests;

/// <summary>
///     System integration tests for sequence diagrams: the public API from text to pixels.
/// </summary>
public class PlantUmlSequenceIntegrationTests
{
    /// <summary>
    ///     Gets the names of the sequence fixtures.
    /// </summary>
    /// <returns>The names, without extension.</returns>
    public static TheoryData<string> Fixtures() => PlantUmlReferenceLayoutTests.SequenceFixtures();

    /// <summary>
    ///     Validates that a sequence diagram is painted with PlantUML's default colors: a white background, grey-blue
    ///     participants outlined in #181818, and pale yellow notes.
    /// </summary>
    [Fact]
    [Trait("Category", "Platform")]
    public void CanvasNetPlantUml_Sequence_DefaultSkin_PaintsPlantUmlColors()
    {
        // Arrange
        var document = PlantUmlDocument.Parse("@startuml\nparticipant Alice\nparticipant Bob\nAlice -> Bob : hello\nnote over Alice : remember\n@enduml\n");
        var scene = document.LayoutScene(cancellationToken: TestContext.Current.CancellationToken);
        var head = scene.Items.OfType<ScenePath>().First(p => p.Role == "participant-head" && p.Id == "Alice");
        var note = scene.Items.OfType<ScenePath>().First(p => p.Role == "note");
        var headBox = Scene.BoundsOf([head])!.Value;
        var noteBox = Scene.BoundsOf([note])!.Value;

        // Act
        using var surface = document.Render(cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SkinColors.White, surface.GetRowSpan(1)[1]);
        Assert.Equal(SkinColors.GreyBlue, surface.GetRowSpan((int)(headBox.Y + headBox.Height - 4))[(int)headBox.X + 3]);
        Assert.Equal(SkinColors.Note, surface.GetRowSpan((int)(noteBox.Y + noteBox.Height - 3))[(int)noteBox.X + 2]);
    }

    /// <summary>
    ///     Validates that a sequence diagram with a skin parameter block (<c>skinparam participant { ... }</c>) is read as
    ///     a sequence diagram, with or without a participant declaration, and fills every participant head with the
    ///     block's color, without reports.
    /// </summary>
    /// <param name="declaration">The statements between the block and the message.</param>
    [Theory]
    [InlineData("participant A\n")]
    [InlineData("")]
    public void CanvasNetPlantUml_Sequence_SkinParamBlock_ColorsTheParticipants(string declaration)
    {
        // Arrange
        var document = PlantUmlDocument.Parse($"@startuml\nskinparam participant {{\n  BackgroundColor #DBEAFE\n}}\n{declaration}A -> B : x\n@enduml\n");
        var (options, warnings, unsupported) = PlantUmlTestHelpers.Collecting(strict: true);

        // Act
        var scene = document.LayoutScene(options, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("sequence", document.DiagramType);
        Assert.Empty(warnings);
        Assert.Empty(unsupported);
        var heads = scene.Items.OfType<ScenePath>().Where(p => p.Role == "participant-head").ToList();
        Assert.NotEmpty(heads);
        Assert.All(heads, head => Assert.Equal(new Canvas.Rgba32(0xDB, 0xEA, 0xFE, 255), head.Fill));
    }

    /// <summary>
    ///     Validates that the sequence skin parameters (<c>sequenceParticipantBackgroundColor</c>,
    ///     <c>sequenceParticipantBorderColor</c>, <c>sequenceActorBackgroundColor</c>, <c>sequenceActorBorderColor</c>,
    ///     and <c>sequenceArrowColor</c>), written on one line in any case or in a <c>skinparam sequence { ... }</c>
    ///     block, color the participant box, the actor figure, and the message line and head, with no report.
    /// </summary>
    /// <param name="skin">The skin parameters.</param>
    [Theory]
    [InlineData("skinparam sequenceParticipantBackgroundColor #112233\nskinparam SequenceParticipantBorderColor #223344\nskinparam sequenceActorBackgroundColor #334455\nskinparam SequenceActorBorderColor #445566\nskinparam sequenceArrowColor #556677\n")]
    [InlineData("skinparam sequence {\n  ParticipantBackgroundColor #112233\n  ParticipantBorderColor #223344\n  ActorBackgroundColor #334455\n  ActorBorderColor #445566\n  ArrowColor #556677\n}\n")]
    public void CanvasNetPlantUml_Sequence_SequenceSkinParams_ColorParticipantsActorsAndArrows(string skin)
    {
        // Arrange
        var document = PlantUmlDocument.Parse($"@startuml\n{skin}participant P\nactor A\nP -> A\n@enduml\n");
        var (options, warnings, unsupported) = PlantUmlTestHelpers.Collecting(strict: true);

        // Act
        var scene = document.LayoutScene(options, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(warnings);
        Assert.Empty(unsupported);
        var paths = scene.Items.OfType<ScenePath>().ToList();
        var box = paths.Single(p => p.Role == "participant-head" && p.Id == "P");
        Assert.Equal(new Canvas.Rgba32(0x11, 0x22, 0x33, 255), box.Fill);
        Assert.Equal(new Canvas.Rgba32(0x22, 0x33, 0x44, 255), box.Stroke!.Color);
        var figure = paths.Where(p => p.Role == "participant-head" && p.Id == "A").ToList();
        Assert.Equal(new Canvas.Rgba32(0x33, 0x44, 0x55, 255), figure.Single(p => p.Fill is not null).Fill);
        Assert.All(figure, p => Assert.Equal(new Canvas.Rgba32(0x44, 0x55, 0x66, 255), p.Stroke!.Color));
        var arrow = new Canvas.Rgba32(0x55, 0x66, 0x77, 255);
        Assert.Equal(arrow, paths.Single(p => p.Role == "message").Stroke!.Color);
        var head = paths.Single(p => p.Role == "message-head");
        Assert.Equal((arrow, arrow), (head.Fill, head.Stroke!.Color));
    }

    /// <summary>
    ///     Validates that the <c>sequence</c> forms of the boundary, control, entity, database, collections, and queue
    ///     parameters (<c>BackgroundColor</c>, <c>BorderColor</c>, and <c>FontColor</c>), written on one line in mixed
    ///     case or in a <c>skinparam sequence { ... }</c> block, color the fill, the lines, and the text of a participant
    ///     of that kind and no other, with no report.
    /// </summary>
    /// <param name="kind">The participant kind, which is also the name of its element.</param>
    /// <param name="block">Whether the parameters are written as a <c>skinparam sequence</c> block.</param>
    [Theory]
    [InlineData("boundary", false)]
    [InlineData("boundary", true)]
    [InlineData("control", false)]
    [InlineData("control", true)]
    [InlineData("entity", false)]
    [InlineData("entity", true)]
    [InlineData("database", false)]
    [InlineData("database", true)]
    [InlineData("collections", false)]
    [InlineData("collections", true)]
    [InlineData("queue", false)]
    [InlineData("queue", true)]
    public void CanvasNetPlantUml_Sequence_SequenceSkinParams_ColorEveryParticipantKind(string kind, bool block)
    {
        // Arrange
        var name = char.ToUpperInvariant(kind[0]) + kind[1..];
        var skin = block
            ? $"skinparam sequence {{\n  {name}BackgroundColor #112233\n  {name}BorderColor #223344\n  {name}FontColor #334455\n}}\n"
            : $"skinparam sequence{name}BackgroundColor #112233\nskinparam Sequence{name}BorderColor #223344\nskinparam sequence{name}FontColor #334455\n";
        var document = PlantUmlDocument.Parse($"@startuml\n{skin}{kind} K\nparticipant P\nK -> P\n@enduml\n");
        var (options, warnings, unsupported) = PlantUmlTestHelpers.Collecting(strict: true);

        // Act
        var scene = document.LayoutScene(options, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(warnings);
        Assert.Empty(unsupported);
        var background = new Canvas.Rgba32(0x11, 0x22, 0x33, 255);
        var border = new Canvas.Rgba32(0x22, 0x33, 0x44, 255);
        var paths = scene.Items.OfType<ScenePath>().Where(p => p.Role == "participant-head" && p.Id == "K").ToList();
        Assert.NotEmpty(paths);
        Assert.All(paths, p => Assert.Equal(border, p.Stroke!.Color));
        Assert.All(paths.Where(p => p.Fill is not null), p => Assert.Contains(p.Fill!.Value, new[] { background, border }));
        Assert.Contains(paths, p => p.Fill == background);
        var runs = scene.Items.OfType<SceneText>().Where(t => t.Role == "participant-head" && t.Id == "K").SelectMany(t => t.Runs).ToList();
        Assert.NotEmpty(runs);
        Assert.All(runs, r => Assert.Equal(new Canvas.Rgba32(0x33, 0x44, 0x55, 255), r.Color));

        // The other participant keeps its default look
        var other = scene.Items.OfType<ScenePath>().First(p => p.Role == "participant-head" && p.Id == "P");
        Assert.Equal(SkinColors.GreyBlue, other.Fill);
    }

    /// <summary>
    ///     Validates that the <c>sequence</c> forms of the boundary, control, entity, database, collections, and queue
    ///     parameters change nothing outside sequence diagrams: a class diagram and a description diagram keep their
    ///     colors, and each parameter is reported as <c>plantuml-skinparam-ignored</c>.
    /// </summary>
    /// <param name="kind">The participant kind, which is also the name of its element.</param>
    /// <param name="body">The statements of the diagram.</param>
    [Theory]
    [InlineData("boundary", "class A\nclass B\nA --> B")]
    [InlineData("control", "class A\nclass B\nA --> B")]
    [InlineData("entity", "class A\nclass B\nA --> B")]
    [InlineData("database", "class A\nclass B\nA --> B")]
    [InlineData("collections", "class A\nclass B\nA --> B")]
    [InlineData("queue", "class A\nclass B\nA --> B")]
    [InlineData("boundary", "boundary K\nrectangle R\nK --> R")]
    [InlineData("control", "control K\nrectangle R\nK --> R")]
    [InlineData("entity", "entity K\nrectangle R\nK --> R")]
    [InlineData("database", "database K\nrectangle R\nK --> R")]
    [InlineData("collections", "collections K\nrectangle R\nK --> R")]
    [InlineData("queue", "queue K\nrectangle R\nK --> R")]
    public void CanvasNetPlantUml_SequenceSkinParams_ParticipantKinds_OtherDiagramTypes_AreUnchanged(string kind, string body)
    {
        // Arrange
        var name = char.ToUpperInvariant(kind[0]) + kind[1..];
        var skin = $"skinparam sequence{name}BackgroundColor #112233\nskinparam sequence{name}BorderColor #223344\nskinparam sequence{name}FontColor #334455\n";
        var plain = PlantUmlDocument.Parse($"@startuml\n{body}\n@enduml\n");
        var styled = PlantUmlDocument.Parse($"@startuml\n{skin}{body}\n@enduml\n");
        var (options, warnings, _) = PlantUmlTestHelpers.Collecting();

        // Act
        var expected = plain.LayoutScene(cancellationToken: TestContext.Current.CancellationToken);
        var scene = styled.LayoutScene(options, TestContext.Current.CancellationToken);

        // Assert
        Assert.NotEqual("sequence", styled.DiagramType);
        Assert.Equal(3, warnings.Count(w => w.Code == PlantUmlDiagnosticCodes.SkinParamIgnored));
        static List<(Canvas.Rgba32? Fill, Canvas.Rgba32? Line)> Colors(Scene scene) =>
            [.. scene.Items.OfType<ScenePath>().Select(p => (p.Fill, p.Stroke?.Color))];
        Assert.NotEmpty(Colors(expected));
        Assert.Equal(Colors(expected), Colors(scene));
    }

    /// <summary>
    ///     Validates that the sequence skin parameters change nothing outside sequence diagrams: a use case diagram's
    ///     actor and links, an activity diagram's arrows, and a class diagram's links keep their default colors, and each
    ///     of the five parameters is reported as <c>plantuml-skinparam-ignored</c>.
    /// </summary>
    /// <param name="body">The statements of the diagram.</param>
    [Theory]
    [InlineData("actor A\nusecase U\nA --> U\nU --> A")]
    [InlineData("start\n:one;\n:two;\nstop")]
    [InlineData("class A\nclass B\nA --> B")]
    public void CanvasNetPlantUml_SequenceSkinParams_OtherDiagramTypes_AreUnchanged(string body)
    {
        // Arrange
        const string skin = "skinparam sequenceParticipantBackgroundColor #112233\nskinparam sequenceParticipantBorderColor #223344\nskinparam sequenceActorBackgroundColor #334455\nskinparam sequenceActorBorderColor #445566\nskinparam sequenceArrowColor #556677\n";
        var plain = PlantUmlDocument.Parse($"@startuml\n{body}\n@enduml\n");
        var styled = PlantUmlDocument.Parse($"@startuml\n{skin}{body}\n@enduml\n");
        var (options, warnings, _) = PlantUmlTestHelpers.Collecting();

        // Act
        var expected = plain.LayoutScene(cancellationToken: TestContext.Current.CancellationToken);
        var scene = styled.LayoutScene(options, TestContext.Current.CancellationToken);

        // Assert
        Assert.NotEqual("sequence", styled.DiagramType);
        Assert.Equal(5, warnings.Count(w => w.Code == PlantUmlDiagnosticCodes.SkinParamIgnored));
        static List<(Canvas.Rgba32? Fill, Canvas.Rgba32? Line)> Colors(Scene scene) =>
            [.. scene.Items.OfType<ScenePath>().Select(p => (p.Fill, p.Stroke?.Color))];
        Assert.NotEmpty(Colors(expected));
        Assert.Equal(Colors(expected), Colors(scene));
    }

    /// <summary>
    ///     Validates that the sequence skin parameters change the pixels: the participant box is filled with the
    ///     background color, and the message line and the inside of its head are the arrow color; and that a sequence
    ///     diagram without them keeps the default colors.
    /// </summary>
    [Fact]
    [Trait("Category", "Platform")]
    public void CanvasNetPlantUml_Sequence_SequenceSkinParams_PaintTheirColors()
    {
        // Arrange
        const string body = "participant P\nparticipant Q\nP -> Q\n@enduml\n";
        var styled = PlantUmlDocument.Parse("@startuml\nskinparam sequenceParticipantBackgroundColor #FF0000\nskinparam sequenceArrowColor #0000FF\nskinparam sequenceArrowThickness 3\n" + body);
        var plain = PlantUmlDocument.Parse("@startuml\nskinparam sequenceArrowThickness 3\n" + body);
        var sceneStyled = styled.LayoutScene(cancellationToken: TestContext.Current.CancellationToken);
        var scenePlain = plain.LayoutScene(cancellationToken: TestContext.Current.CancellationToken);

        // Act
        using var surfaceStyled = styled.Render(cancellationToken: TestContext.Current.CancellationToken);
        using var surfacePlain = plain.Render(cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var red = new Canvas.Rgba32(255, 0, 0, 255);
        var blue = new Canvas.Rgba32(0, 0, 255, 255);
        foreach (var (scene, surface, fill, line) in new[]
        {
            (sceneStyled, surfaceStyled, red, blue),
            (scenePlain, surfacePlain, SkinColors.GreyBlue, new Canvas.Rgba32(0x18, 0x18, 0x18, 255)),
        })
        {
            var headBox = Scene.BoundsOf([scene.Items.OfType<ScenePath>().First(p => p.Role == "participant-head" && p.Id == "P")])!.Value;
            Assert.Equal(fill, surface.GetRowSpan((int)(headBox.Y + headBox.Height - 4))[(int)headBox.X + 3]);
            var message = Scene.BoundsOf([scene.Items.OfType<ScenePath>().Single(p => p.Role == "message")])!.Value;
            Assert.Equal(line, surface.GetRowSpan((int)(message.Y + (message.Height / 2)))[(int)(message.X + (message.Width / 2))]);
            var head = Scene.BoundsOf([scene.Items.OfType<ScenePath>().Single(p => p.Role == "message-head")])!.Value;
            Assert.Equal(line, surface.GetRowSpan((int)(head.Y + (head.Height / 2)))[(int)(head.X + (head.Width / 2))]);
        }
    }

    /// <summary>
    ///     Validates that the labels of thick arrows in a large font (<c>sequenceArrowThickness 4</c>,
    ///     <c>arrowFontSize 30</c>) clear the arrows: no label box comes within 1 pixel of the band of a message line or
    ///     the box of an arrow head, each grown by half its stroke width, whether the response label is above or below
    ///     its arrow.
    /// </summary>
    /// <param name="setting">An extra skin parameter.</param>
    [Theory]
    [InlineData("")]
    [InlineData("skinparam responseMessageBelowArrow true\n")]
    public void CanvasNetPlantUml_Sequence_ThickArrowsAndLargeLabels_LabelsClearTheArrows(string setting)
    {
        // Arrange
        var document = PlantUmlDocument.Parse($"@startuml\nskinparam sequenceArrowThickness 4\nskinparam arrowFontSize 30\n{setting}A -> B : render\nB --> A : PNG\n@enduml\n");

        // Act
        var scene = document.LayoutScene(cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        static SceneRect Grown(ScenePath path)
        {
            var box = Scene.BoundsOf([path])!.Value;
            var grow = ((path.Stroke?.Width ?? 0) / 2) + 1;
            return new SceneRect(box.X - grow, box.Y - grow, box.Width + (2 * grow), box.Height + (2 * grow));
        }

        static bool Overlap(SceneRect a, SceneRect b) =>
            a.X < b.X + b.Width && b.X < a.X + a.Width && a.Y < b.Y + b.Height && b.Y < a.Y + a.Height;

        var labels = scene.Items.OfType<SceneText>().Where(t => t.Role == "message-text").ToList();
        var arrows = scene.Items.OfType<ScenePath>().Where(p => p.Role is "message" or "message-head").Select(Grown).ToList();
        Assert.Equal(2, labels.Count);
        Assert.Equal(4, arrows.Count);
        Assert.All(labels, label => Assert.All(arrows, arrow => Assert.False(Overlap(label.Box, arrow), $"'{label.Text}' {label.Box} meets {arrow}")));
    }

    /// <summary>
    ///     Validates that every original fixture renders with the features it uses drawn: no unsupported feature, no
    ///     warning, a picture of its natural size.
    /// </summary>
    /// <param name="name">The fixture name.</param>
    [Theory]
    [MemberData(nameof(Fixtures))]
    public void CanvasNetPlantUml_Sequence_Fixtures_RenderWithoutReports(string name)
    {
        // Arrange
        var document = PlantUmlDocument.Open(Path.Join(AppContext.BaseDirectory, "Fixtures", "sequence", name + ".puml"));
        var (options, warnings, unsupported) = PlantUmlTestHelpers.Collecting(strict: true);

        // Act
        var size = document.Measure(options, TestContext.Current.CancellationToken);
        using var surface = document.Render(options, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("sequence", document.DiagramType);
        Assert.True(document.IsSupported);
        Assert.Empty(warnings);
        Assert.Empty(unsupported);
        Assert.Equal((size.Width, size.Height), (surface.Width, surface.Height));
    }

    /// <summary>
    ///     Validates the facts of a sequence diagram: participants are nodes, messages are edges, boxes are subgraphs,
    ///     and the title.
    /// </summary>
    [Fact]
    public void CanvasNetPlantUml_Sequence_Facts_CountParticipantsMessagesAndBoxes()
    {
        // Act
        var document = PlantUmlDocument.Open(Path.Join(AppContext.BaseDirectory, "Fixtures", "sequence", "07-page.puml"));

        // Assert
        Assert.Equal("Order Flow", document.Title);
        Assert.Equal(3, document.NodeCount);
        Assert.Equal(4, document.EdgeCount);
        Assert.Equal(1, document.SubgraphCount);
    }

    /// <summary>
    ///     Validates that two renders of the same document have identical pixels, and that the diagram's scale
    ///     multiplies the scale of the call.
    /// </summary>
    [Fact]
    public void CanvasNetPlantUml_Sequence_Render_IsDeterministicAndScaled()
    {
        // Arrange
        var text = File.ReadAllText(Path.Join(AppContext.BaseDirectory, "Fixtures", "sequence", "05-groups.puml"));
        var document = PlantUmlDocument.Parse(text);
        var scaled = PlantUmlDocument.Parse(text.Replace("@startuml\n", "@startuml\nscale 2\n", StringComparison.Ordinal));

        // Act
        using var first = document.Render(cancellationToken: TestContext.Current.CancellationToken);
        using var second = document.Render(cancellationToken: TestContext.Current.CancellationToken);
        var size = scaled.Measure(cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.True(PlantUmlTestHelpers.PixelsEqual(first, second));
        Assert.Equal((first.Width * 2, first.Height * 2), (size.Width, size.Height));
    }

    /// <summary>
    ///     Validates that statements that are not drawn are reported at their lines, drawn without them, and fail in
    ///     strict mode.
    /// </summary>
    [Fact]
    public void CanvasNetPlantUml_Sequence_UnsupportedStatements_AreReported()
    {
        // Arrange
        var document = PlantUmlDocument.Parse("@startuml\nA -> B : one\nnewpage\nref over A, B : other\nA -> B : two\n@enduml\n");
        var (options, _, unsupported) = PlantUmlTestHelpers.Collecting();
        var (strict, _, _) = PlantUmlTestHelpers.Collecting(strict: true);

        // Act
        using var surface = document.Render(options, TestContext.Current.CancellationToken);
        var ex = Assert.Throws<PlantUmlUnsupportedFeatureException>(() => document.Render(strict, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal([3, 4], unsupported.Select(u => u.Location.Line));
        Assert.All(unsupported, u => Assert.Equal(PlantUmlDiagnosticCodes.StatementUnsupported, u.Feature));
        Assert.Equal(PlantUmlDiagnosticCodes.StatementUnsupported, ex.Feature);
        Assert.True(surface.Width > 20);
    }

    /// <summary>
    ///     Validates that a diagram with messages to or from the diagram border is a sequence diagram whose border
    ///     messages are reported at their lines and whose other statements are drawn.
    /// </summary>
    /// <param name="body">The statements.</param>
    /// <param name="lines">The expected lines of the reports.</param>
    [Theory]
    [InlineData("participant A\n[-> A : in\nA ->] : out", new[] { 3, 4 })]
    [InlineData("A -> B\n[o-> A", new[] { 3 })]
    [InlineData("A ->] : out", new[] { 2 })]
    public void CanvasNetPlantUml_Sequence_BorderMessages_AreReported(string body, int[] lines)
    {
        // Arrange
        var document = PlantUmlDocument.Parse($"@startuml\n{body}\n@enduml\n");
        var (options, _, unsupported) = PlantUmlTestHelpers.Collecting();

        // Act
        using var surface = document.Render(options, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("sequence", document.DiagramType);
        Assert.Equal(lines, unsupported.Select(u => u.Location.Line));
        Assert.All(unsupported, u => Assert.Equal(PlantUmlDiagnosticCodes.StatementUnsupported, u.Feature));
        Assert.True(surface.Width >= 1);
    }

    /// <summary>
    ///     Validates that a layout over the work limit fails with plantuml-limit-exceeded.
    /// </summary>
    [Fact]
    public void CanvasNetPlantUml_Sequence_LayoutWorkLimit_Fails()
    {
        // Arrange
        var document = PlantUmlDocument.Open(Path.Join(AppContext.BaseDirectory, "Fixtures", "sequence", "05-groups.puml"));
        var options = new PlantUmlRenderOptions { Limits = new PlantUmlLimits { MaxLayoutWork = 20 } };

        // Act
        var ex = Assert.Throws<PlantUmlRenderException>(() => document.Measure(options, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(PlantUmlDiagnosticCodes.LimitExceeded, ex.Code);
    }
}
