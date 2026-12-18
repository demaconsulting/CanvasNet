using System.Numerics;
using System.Text;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.Serialization;

namespace DemaConsulting.CanvasNet.Svg.Tests.Serialization;

/// <summary>
///     The load-budget, malformed-input, deferred-fault, and dropped-content tests of the SvgReader unit.
/// </summary>
public partial class SvgReaderTests
{
    /// <summary>Repeats a fragment.</summary>
    /// <param name="fragment">The markup.</param>
    /// <param name="count">The number of copies.</param>
    /// <returns>The concatenation.</returns>
    private static string Repeat(string fragment, int count) => string.Concat(Enumerable.Repeat(fragment, count));

    /// <summary>
    ///     Proves that a number beyond 1,000,000 in magnitude in a number list, a points list, path data, or a transform
    ///     is malformed, as it is for the element renderer, so the fault is deferred to the node, while the bound itself
    ///     is accepted.
    /// </summary>
    [Fact]
    public void SvgReader_Read_CoordinateBeyondBound_IsDeferredFault()
    {
        // Arrange: the same number at the bound and one past it in each coordinate grammar
        var cases = new (string Body, string Attribute)[]
        {
            ("<polygon points=\"0,0 {0},0\"/>", "points"),
            ("<path d=\"M0 0 L{0} 0\"/>", "d"),
            ("<rect width=\"1\" height=\"1\" transform=\"translate({0})\"/>", "transform"),
        };

        foreach (var (body, attribute) in cases)
        {
            // Act
            var atBound = SvgModelTestSupport.LoadBody(string.Format(System.Globalization.CultureInfo.InvariantCulture, body, "1000000"));
            var pastBound = SvgModelTestSupport.LoadBody(string.Format(System.Globalization.CultureInfo.InvariantCulture, body, "1000001"));

            // Assert: the bound is accepted and one past it is a fault on the element
            Assert.Null(atBound.Root.Children[0].Extras?.Fault);
            Assert.Contains(attribute, pastBound.Root.Children[0].Extras!.Fault, StringComparison.Ordinal);
        }

        // Assert: a view box past the bound is a fault of the root, as for the element renderer
        var root = SvgReader.Read("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 1e20 1e20\"/>").Root;
        Assert.Contains("viewBox", root.Extras!.Fault, StringComparison.Ordinal);
    }

    /// <summary>Proves that a document with a DOCTYPE is rejected before any entity can be processed.</summary>
    [Fact]
    public void SvgReader_Read_DocumentWithDtd_ThrowsInvalidData()
    {
        // Arrange: an internal entity declaration, the vehicle for entity-expansion attacks
        const string xml = "<!DOCTYPE svg [<!ENTITY a \"b\">]><svg xmlns=\"http://www.w3.org/2000/svg\">&a;</svg>";

        // Act / Assert
        var ex = Assert.Throws<InvalidDataException>(() => SvgReader.Read(xml));
        Assert.Contains("well-formed XML", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves that a document with an external entity reference is rejected and nothing is fetched.</summary>
    [Fact]
    public void SvgReader_Read_ExternalEntity_ThrowsInvalidData()
    {
        // Arrange
        const string xml = "<!DOCTYPE svg SYSTEM \"http://127.0.0.1:1/x.dtd\"><svg xmlns=\"http://www.w3.org/2000/svg\"/>";

        // Act / Assert
        Assert.Throws<InvalidDataException>(() => SvgReader.Read(xml));
    }

    /// <summary>Proves that malformed XML fails with the line and column in the message.</summary>
    [Fact]
    public void SvgReader_Read_MalformedXml_ThrowsWithLocation()
    {
        // Arrange: the end tag does not match on line 2
        const string xml = "<svg xmlns=\"http://www.w3.org/2000/svg\">\n  <g></rect></svg>";

        // Act
        var ex = Assert.Throws<InvalidDataException>(() => SvgReader.Read(xml));

        // Assert
        Assert.Contains("well-formed XML", ex.Message, StringComparison.Ordinal);
        Assert.Contains("line 2", ex.Message, StringComparison.Ordinal);
        Assert.IsAssignableFrom<System.Xml.XmlException>(ex.InnerException);
    }

    /// <summary>Proves that empty input and a root other than svg are rejected.</summary>
    [Fact]
    public void SvgReader_Read_EmptyInputOrWrongRoot_ThrowsInvalidData()
    {
        // Act / Assert
        Assert.Throws<InvalidDataException>(() => SvgReader.Read(string.Empty));
        var notSvg = Assert.Throws<InvalidDataException>(() => SvgReader.Read("<html/>"));
        Assert.Contains("not an <svg> element", notSvg.Message, StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => SvgReader.Read("<svg xmlns=\"urn:other\"/>"));
    }

    /// <summary>Proves that an svg root without a namespace is accepted, as inline test documents have none.</summary>
    [Fact]
    public void SvgReader_Read_RootWithoutNamespace_IsAccepted()
    {
        // Arrange / Act
        var document = SvgReader.Read("<svg width=\"5\"><rect width=\"1\"/></svg>");

        // Assert
        Assert.Equal(new SvgLength(5), document.Root.Width);
        Assert.IsType<SvgRect>(document.Root.Children[0]);
    }

    /// <summary>Proves that null and unreadable inputs are argument errors.</summary>
    [Fact]
    public void SvgReader_Read_NullOrUnreadableInput_ThrowsArgumentException()
    {
        // Arrange
        using var writeOnly = new WriteOnlyStream();

        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => SvgReader.Read((Stream)null!));
        Assert.Throws<ArgumentNullException>(() => SvgReader.Read((string)null!));
        Assert.Throws<ArgumentException>(() => SvgReader.Read(writeOnly));
    }

    /// <summary>Proves that a document larger than the character cap is rejected.</summary>
    [Fact]
    public void SvgReader_Read_DocumentOverCharacterCap_ThrowsInvalidData()
    {
        // Arrange: a comment pushes the document one character past the cap
        var xml = "<svg><!--" + new string('x', SvgLimits.MaxDocumentCharacters) + "--></svg>";

        // Act / Assert
        Assert.Throws<InvalidDataException>(() => SvgReader.Read(xml));
    }

    /// <summary>Proves that the element budget accepts exactly its limit and rejects one more.</summary>
    [Fact]
    public void SvgReader_Read_ElementCount_AcceptsLimitAndRejectsOneMore()
    {
        // Arrange: the root counts as one element
        var atLimit = Repeat("<g/>", SvgLimits.MaxElements - 1);
        var overLimit = Repeat("<g/>", SvgLimits.MaxElements);

        // Act
        var document = SvgModelTestSupport.LoadBody(atLimit);
        var ex = Assert.Throws<InvalidDataException>(() => SvgModelTestSupport.LoadBody(overLimit));

        // Assert
        Assert.Equal(SvgLimits.MaxElements - 1, document.Root.Children.Count);
        Assert.Contains("more than 100000 elements", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves that the nesting budget accepts exactly its limit and rejects one level more.</summary>
    [Fact]
    public void SvgReader_Read_NestingDepth_AcceptsLimitAndRejectsOneMore()
    {
        // Arrange: the root is depth 1
        static string Nested(int levels) => Repeat("<g>", levels) + Repeat("</g>", levels);

        // Act
        var document = SvgModelTestSupport.LoadBody(Nested(SvgLimits.MaxDepth - 1));
        var ex = Assert.Throws<InvalidDataException>(() => SvgModelTestSupport.LoadBody(Nested(SvgLimits.MaxDepth)));

        // Assert
        Assert.NotNull(document);
        Assert.Contains("nested deeper than 100 levels", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves that the attribute-length budget accepts its limit and rejects one more character.</summary>
    [Fact]
    public void SvgReader_Read_AttributeLength_AcceptsLimitAndRejectsOneMore()
    {
        // Act
        var accepted = SvgModelTestSupport.LoadBody($"<rect id=\"{new string('a', SvgLimits.MaxAttributeLength)}\"/>");
        var ex = Assert.Throws<InvalidDataException>(() => SvgModelTestSupport.LoadBody($"<rect id=\"{new string('a', SvgLimits.MaxAttributeLength + 1)}\"/>"));

        // Assert
        Assert.Equal(SvgLimits.MaxAttributeLength, accepted.Root.Children[0].Id!.Length);
        Assert.Contains("longer than 1000000 characters", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves that the text-run budget accepts its limit and rejects one more character.</summary>
    [Fact]
    public void SvgReader_Read_TextRunLength_AcceptsLimitAndRejectsOneMore()
    {
        // Act
        var accepted = SvgModelTestSupport.LoadBody($"<text>{new string('x', SvgLimits.MaxTextLength)}</text>");
        var ex = Assert.Throws<InvalidDataException>(() => SvgModelTestSupport.LoadBody($"<text>{new string('x', SvgLimits.MaxTextLength + 1)}</text>"));

        // Assert
        Assert.Equal(SvgLimits.MaxTextLength, ((SvgTextRun)((SvgText)accepted.Root.Children[0]).Content[0]).Raw.Length);
        Assert.Contains("text run longer than 100000", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves that text split by CDATA is charged as one run against the text budget.</summary>
    [Fact]
    public void SvgReader_Read_TextMergedFromCData_IsChargedAsOneRun()
    {
        // Arrange: two halves that fit alone but not together
        var half = new string('y', (SvgLimits.MaxTextLength / 2) + 1);

        // Act / Assert
        Assert.Throws<InvalidDataException>(() => SvgModelTestSupport.LoadBody($"<text>{half}<![CDATA[{half}]]></text>"));
    }

    /// <summary>Proves that the document-wide geometry budget fails the load when the totals exceed it.</summary>
    [Fact]
    public void SvgReader_Read_GeometryWork_OverDocumentBudget_ThrowsInvalidData()
    {
        // Arrange: three paths of 400,000 commands each, which fit the attribute limit alone but not the budget together
        var path = $"<path d=\"M0 0 {Repeat("h1", 400_000)}\"/>";

        // Act
        var accepted = SvgModelTestSupport.LoadBody(path + path);
        var ex = Assert.Throws<InvalidDataException>(() => SvgModelTestSupport.LoadBody(path + path + path));

        // Assert
        Assert.Equal(2, accepted.Root.Children.Count);
        Assert.Contains("exceed 1000000 commands and points", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves that a number list over its limit is a deferred fault on its element.</summary>
    [Fact]
    public void SvgReader_Read_NumberListOverLimit_IsDeferredFault()
    {
        // Arrange: a transform function with one more argument than a number list may hold
        var arguments = Repeat("1 ", SvgLimits.MaxNumberListLength + 1);

        // Act
        var document = SvgModelTestSupport.LoadBody($"<rect width=\"1\" height=\"1\" transform=\"translate({arguments})\"/>");

        // Assert
        Assert.Contains("transform", SvgModelTestSupport.First<SvgRect>(document.Root)!.Extras!.Fault, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Proves that a point list has no length limit of its own, as for the element renderer: only the geometry budget
    ///     bounds it, so more points than a number list holds load.
    /// </summary>
    [Fact]
    public void SvgReader_Read_PointsBeyondNumberListLimit_LoadUpToTheGeometryBudget()
    {
        // Arrange: 6,000 points, which is 12,000 numbers
        var points = string.Join(' ', Enumerable.Repeat("1,2", 6_000));

        // Act
        var document = SvgModelTestSupport.LoadBody($"<polyline points=\"{points}\"/>");

        // Assert: the whole list is kept and there is no fault
        var polyline = SvgModelTestSupport.First<SvgPolyline>(document.Root)!;
        Assert.Equal(6_000, polyline.Points.Count);
        Assert.Null(polyline.Extras?.Fault);
    }

    /// <summary>Proves that a malformed geometry attribute does not fail the load but is kept on its node.</summary>
    [Fact]
    public void SvgReader_Read_MalformedGeometry_IsDeferredFaultNotException()
    {
        // Arrange / Act: a bad rect, an unreferenced bad rect inside defs, and a good one
        var document = SvgModelTestSupport.LoadBody(
            "<rect width=\"abc\" height=\"5\"/><defs><circle id=\"unused\" r=\"1 2\"/></defs><rect width=\"1\"/>");
        var bad = (SvgRect)document.Root.Children[0];
        var unused = (SvgCircle)document.Find("unused")!;

        // Assert: the fault names the element and attribute; the malformed value is not kept
        Assert.Contains("width", bad.Extras!.Fault, StringComparison.Ordinal);
        Assert.Contains("<rect>", bad.Extras.Fault, StringComparison.Ordinal);
        Assert.Equal(default(SvgLength), bad.Width);
        Assert.Equal(new SvgLength(5), bad.Height);
        Assert.Contains("r", unused.Extras!.Fault, StringComparison.Ordinal);
        Assert.Null(((SvgRect)document.Root.Children[2]).Extras);
        Assert.Contains(document.Diagnostics.Items, d => d.Code == "svg-deferred-error" && d.Element == "rect");
    }

    /// <summary>Proves that a malformed transform and malformed path data are deferred faults.</summary>
    [Fact]
    public void SvgReader_Read_MalformedTransformAndPath_AreDeferredFaults()
    {
        // Arrange / Act
        var document = SvgModelTestSupport.LoadBody(
            "<g transform=\"rotate(1 2)\"/><g transform=\"wobble(1)\"/><path d=\"M 10\"/><path d=\"L 1 1\"/><path d=\"M0 0 Q 1\"/><path d=\"M0 0 A 1 1 0 2 0 1 1\"/>");
        var faults = document.Root.Children.Select(c => c.Extras?.Fault).ToList();

        // Assert
        Assert.All(faults, fault => Assert.NotNull(fault));
        Assert.Contains("transform", faults[0], StringComparison.Ordinal);
        Assert.Contains("Malformed path data", faults[2], StringComparison.Ordinal);
        Assert.Contains("move-to", faults[3], StringComparison.Ordinal);
        Assert.Contains("arc flag", faults[5], StringComparison.Ordinal);
    }

    /// <summary>Proves that a malformed root viewBox is a fault of the root, while root size is tolerant.</summary>
    [Fact]
    public void SvgReader_Read_RootViewBoxAndSize_FollowTheirErrorClasses()
    {
        // Arrange / Act
        var document = SvgReader.Read("<svg viewBox=\"0 0 -1 5\" width=\"wide\" height=\"7\"/>");

        // Assert: viewBox is strict (fault), width is tolerant (diagnostic and unspecified)
        Assert.Contains("viewBox", document.Root.Extras!.Fault, StringComparison.Ordinal);
        Assert.Null(document.Root.ViewBox);
        Assert.Null(document.Root.Width);
        Assert.Equal(new SvgLength(7), document.Root.Height);
        Assert.Contains(document.Diagnostics.Items, d => d.Code == "svg-invalid-value" && d.Message.Contains("width", StringComparison.Ordinal));
    }

    /// <summary>Proves that tolerant attributes of paint servers and filters fall back with a diagnostic.</summary>
    [Fact]
    public void SvgReader_Read_TolerantAttributes_FallBackWithDiagnostic()
    {
        // Arrange / Act
        var document = SvgModelTestSupport.LoadBody(
            "<linearGradient id=\"g\" x1=\"oops\" gradientUnits=\"nowhere\" spreadMethod=\"pad\"><stop offset=\"x\" stop-color=\"nocolor\"/></linearGradient>"
            + "<filter id=\"f\"><feOffset dx=\"zz\" dy=\"1\"/><feGaussianBlur stdDeviation=\"1 2 3\"/></filter>");
        var gradient = (SvgLinearGradient)document.Find("g")!;
        var offset = SvgModelTestSupport.First<SvgFeOffset>(document.Root)!;

        // Assert
        Assert.Null(gradient.X1);
        Assert.Null(gradient.Units);
        Assert.Equal(SvgSpread.Pad, gradient.Spread);
        Assert.Equal(0, gradient.Stops[0].Offset);
        Assert.Equal(SvgValueKind.Unspecified, gradient.Stops[0].Style.StopColor.Kind);
        Assert.Equal(0, offset.Dx);
        Assert.Equal(1, offset.Dy);
        Assert.Equal(0, SvgModelTestSupport.First<SvgFeGaussianBlur>(document.Root)!.StdDeviationX);
        Assert.True(document.Diagnostics.Items.Count(d => d.Code == "svg-invalid-value") >= 6);
        Assert.All(document.Diagnostics.Items, d => Assert.StartsWith("svg-", d.Code, StringComparison.Ordinal));
    }

    /// <summary>Proves that an invalid style value is dropped with a diagnostic and the lower tier still applies.</summary>
    [Fact]
    public void SvgReader_Read_InvalidStyleValue_LowerTierApplies()
    {
        // Arrange / Act
        var document = SvgModelTestSupport.LoadBody(
            "<rect fill=\"red\" stroke-width=\"3\" style=\"fill: nonsense; stroke-width: -; unknown-property: 1\"/>");
        var style = ((SvgRect)document.Root.Children[0]).Style;

        // Assert: the attribute values win because the inline ones are invalid; unknown properties are silent
        Assert.Equal(SvgValue<SvgPaint>.Of(new SvgPaintColor(new DemaConsulting.CanvasNet.Canvas.Rgba32(255, 0, 0, 255))), style.Fill);
        Assert.Equal(SvgValue<SvgLength>.Of(new SvgLength(3)), style.StrokeWidth);
        Assert.Equal(2, document.Diagnostics.Items.Count(d => d.Code == "svg-invalid-value"));
    }

    /// <summary>Proves that an unknown element is dropped with a diagnostic and a tombstone that counts its text.</summary>
    [Fact]
    public void SvgReader_Read_UnknownElement_DroppedWithDiagnosticAndTombstone()
    {
        // Arrange / Act
        var document = SvgModelTestSupport.LoadBody("<widget><inner>hello</inner></widget><rect width=\"1\"/>");

        // Assert
        var tombstone = Assert.IsType<SvgOpaqueElement>(document.Root.Children[0]);
        Assert.Equal("widget", tombstone.Name);
        Assert.Equal(5, tombstone.TextLength);
        Assert.IsType<SvgRect>(document.Root.Children[1]);
        var finding = Assert.Single(document.Diagnostics.Items);
        Assert.Equal("svg-unknown-element", finding.Code);
        Assert.Equal("widget", finding.Element);
        Assert.Equal(1, finding.Line);
    }

    /// <summary>Proves that foreignObject is reported and leaves a tombstone while an element in a foreign namespace is dropped with its own finding.</summary>
    [Fact]
    public void SvgReader_Read_ForeignObjectAndForeignNamespace_AreHandledDistinctly()
    {
        // Arrange / Act
        var document = SvgReader.Read(
            "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:x=\"urn:x\"><foreignObject><p xmlns=\"http://www.w3.org/1999/xhtml\">hi there</p></foreignObject><x:rect width=\"1\"/><rect width=\"2\"/></svg>");

        // Assert
        var tombstone = Assert.IsType<SvgOpaqueElement>(document.Root.Children[0]);
        Assert.Equal("foreignObject", tombstone.Name);
        Assert.Equal(8, tombstone.TextLength);
        Assert.Equal(2, document.Root.Children.Count);
        Assert.Equal(new SvgLength(2), ((SvgRect)document.Root.Children[1]).Width);
        Assert.Equal(
            ["svg-unsupported-element", "svg-foreign-namespace"],
            document.Diagnostics.Items.Select(d => d.Code).ToArray());
        Assert.Equal("foreignObject", document.Diagnostics.Items[0].Element);
    }

    /// <summary>Proves that known elements outside their parent are findings, that metadata, script, and animation elements are reported as unsupported, and that title, desc, and style are quiet.</summary>
    [Fact]
    public void SvgReader_Read_MisplacedAndIgnoredElements_AreDroppedAsDocumented()
    {
        // Arrange / Act
        var document = SvgModelTestSupport.LoadBody(
            "<stop offset=\"0\"/><feFlood/><metadata/><script/><animate/><set/><title>t</title><desc>d</desc><style>.a{fill:red}</style><text>a<rect/><script/>b</text>");

        // Assert: stops and primitives outside their parents and a rect inside text are unexpected, metadata, script, and
        // animation are unsupported (also inside text), and title, desc, and style are silent
        Assert.Equal(
            [
                "svg-unexpected-element",
                "svg-unexpected-element",
                "svg-unsupported-element",
                "svg-unsupported-element",
                "svg-unsupported-element",
                "svg-unsupported-element",
                "svg-unexpected-element",
                "svg-unsupported-element",
            ],
            document.Diagnostics.Items.Select(d => d.Code).ToArray());
        Assert.Equal(
            ["metadata", "script", "animate", "set", "script"],
            document.Diagnostics.Items.Where(d => d.Code == "svg-unsupported-element").Select(d => d.Element).ToArray());
        Assert.Single(document.Root.Children);
    }

    /// <summary>Proves that script and animation elements are reported wherever they sit, in a group, a gradient, and a filter.</summary>
    [Fact]
    public void SvgReader_Read_UnsupportedElementsInContainers_AreReported()
    {
        // Arrange / Act
        var document = SvgModelTestSupport.LoadBody(
            "<g><script/><animateTransform/></g><linearGradient id=\"g\"><stop offset=\"0\"/><animate/></linearGradient><filter id=\"f\"><set/><feFlood/></filter>");

        // Assert
        Assert.Equal(
            ["script", "animateTransform", "animate", "set"],
            document.Diagnostics.Items.Where(d => d.Code == "svg-unsupported-element").Select(d => d.Element).ToArray());
        Assert.Equal(4, document.Diagnostics.Items.Count);
    }

    /// <summary>Proves that a use href that is not a same-document fragment is dropped with a finding.</summary>
    [Fact]
    public void SvgReader_Read_UseWithExternalHref_DroppedWithDiagnostic()
    {
        // Arrange / Act
        var document = SvgModelTestSupport.LoadBody("<use href=\"other.svg#a\"/>");

        // Assert
        Assert.Null(((SvgUse)document.Root.Children[0]).Href);
        Assert.Equal("svg-unsupported-href", Assert.Single(document.Diagnostics.Items).Code);
    }

    /// <summary>Proves that the findings are capped and the cap is reported.</summary>
    [Fact]
    public void SvgReader_Read_ManyFindings_AreCappedAndFlaggedTruncated()
    {
        // Arrange / Act
        var document = SvgModelTestSupport.LoadBody(Repeat("<widget/>", SvgDiagnostics.MaxItems + 500));

        // Assert
        Assert.Equal(SvgDiagnostics.MaxItems, document.Diagnostics.Items.Count);
        Assert.True(document.Diagnostics.Truncated);
        Assert.False(SvgModelTestSupport.LoadBody("<widget/>").Diagnostics.Truncated);
    }

    /// <summary>Proves that the reader reads a stream and a string identically.</summary>
    [Fact]
    public void SvgReader_Read_StreamAndString_AreEqual()
    {
        // Arrange
        var xml = SvgModelCorpus.Documents["structure"];
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));

        // Act
        var fromStream = SvgReader.Read(stream);
        var fromString = SvgReader.Read(xml);

        // Assert
        Assert.Equal(fromString, fromStream);
    }

    /// <summary>Proves that a numeric attribute with a non-finite or oversized value is rejected.</summary>
    [Fact]
    public void SvgReader_Read_NonFiniteNumbers_AreRejectedAsMalformed()
    {
        // Arrange / Act
        var document = SvgModelTestSupport.LoadBody("<rect width=\"1e999\"/><rect width=\"NaN\"/><rect width=\"1.5e2\"/>");

        // Assert
        Assert.NotNull(document.Root.Children[0].Extras!.Fault);
        Assert.NotNull(document.Root.Children[1].Extras!.Fault);
        Assert.Equal(new SvgLength(150), ((SvgRect)document.Root.Children[2]).Width);
    }

    /// <summary>Proves that the polygon point list drops a trailing unpaired number.</summary>
    [Fact]
    public void SvgReader_Read_PointsWithOddNumberCount_DropsTrailingNumber()
    {
        // Arrange / Act
        var document = SvgModelTestSupport.LoadBody("<polyline points=\"1,2 3,4 5\"/>");

        // Assert
        Assert.Equal<Vector2[]>([new Vector2(1, 2), new Vector2(3, 4)], SvgModelTestSupport.First<SvgPolyline>(document.Root)!.Points.ToArray());
    }

    /// <summary>Proves that a text over the character cap is refused before any copy of it is encoded.</summary>
    [Fact]
    public void SvgReader_Read_OversizedString_IsRefusedBeforeEncoding()
    {
        // Arrange: the text exists already; only what Read itself allocates is measured. It is longer than the two budgets together
        var limits = new SvgReadLimits(1_000_000, 1_000_000);
        var xml = new string(' ', 2_000_001);
        var before = GC.GetAllocatedBytesForCurrentThread();

        // Act
        var ex = Assert.Throws<InvalidDataException>(() => SvgReader.Read(xml, limits));
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        // Assert: far less than the 2 MB (and the 6 MB UTF-8 copy) an encoding step would take
        Assert.Contains("longer than 1000000 characters", ex.Message, StringComparison.Ordinal);
        Assert.True(allocated < 1_000_000, $"Read allocated {allocated} bytes");
    }

    /// <summary>Proves that a stream is read through a byte counter that stops the source at the limit.</summary>
    [Fact]
    public void SvgReader_Read_EndlessStream_StopsAtTheByteLimit()
    {
        // Arrange: a well-formed prefix, then an endless supply of white space
        using var source = new EndlessStream("<svg xmlns=\"http://www.w3.org/2000/svg\">"u8.ToArray());

        // Act
        Assert.Throws<InvalidDataException>(() => SvgReader.Read(source));

        // Assert: the source was never read past the limit plus the one byte that proves the overrun
        Assert.True(source.BytesProduced <= SvgLimits.MaxDocumentInputBytes + 1, $"{source.BytesProduced} bytes were read");
    }

    /// <summary>Proves that the counting wrapper fails once the limit is passed and never asks for more than one extra byte.</summary>
    [Fact]
    public void BoundedReadStream_Read_PastLimit_ThrowsInvalidData()
    {
        // Arrange
        using var source = new EndlessStream([]);
        using var bounded = new BoundedReadStream(source, 100);
        var buffer = new byte[64];

        // Act
        var first = bounded.Read(buffer, 0, buffer.Length);
        var ex = Assert.Throws<InvalidDataException>(() => bounded.Read(buffer, 0, buffer.Length));

        // Assert
        Assert.Equal(64, first);
        Assert.Contains("larger than 100 bytes", ex.Message, StringComparison.Ordinal);
        Assert.Equal(101, source.BytesProduced);
        Assert.False(bounded.CanSeek);
        Assert.False(bounded.CanWrite);
    }

    /// <summary>Proves that path parsing stops before executing a command the remaining budget cannot afford.</summary>
    [Fact]
    public void SvgValueParser_TryParsePathData_OverBudget_StopsBeforeBuildingGeometry()
    {
        // Arrange: 1,000 commands against a budget of 10
        var text = "M0 0 " + Repeat("h1", 1_000);

        // Act
        var ok = SvgValueParser.TryParsePathData(text, 11, out var path, out var work, out var exceeded, out _);

        // Assert: 11 commands (the move and ten lines) were executed, nothing was built
        Assert.False(ok);
        Assert.True(exceeded);
        Assert.Equal(11, work);
        Assert.Empty(path.Subpaths);
        Assert.True(SvgValueParser.TryParsePathData(text, 1_001, out var full, out var fullWork, out var notExceeded, out _));
        Assert.False(notExceeded);
        Assert.Equal(1_001, fullWork);
        Assert.Equal(1_000, full.Subpaths[0].Commands.Count);
    }

    /// <summary>Proves that a path that would pass the document budget makes the whole load fail, not a fault.</summary>
    [Fact]
    public void SvgReader_Read_PathPastDocumentBudget_FailsTheLoadWithTheBudgetMessage()
    {
        // Arrange: 700,000 commands twice; the second cannot be afforded
        var path = $"<path d=\"M0 0 {Repeat("h1", 350_000)}\"/>";

        // Act
        var accepted = SvgModelTestSupport.LoadBody(path + path);
        var ex = Assert.Throws<InvalidDataException>(() => SvgModelTestSupport.LoadBody(path + path + path + path));

        // Assert
        Assert.Equal(2, accepted.Root.Children.Count);
        Assert.Contains("exceed 1000000 commands and points", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves that the attribute size limit also applies to attributes in a foreign namespace.</summary>
    [Fact]
    public void SvgReader_Read_ForeignNamespaceAttributeOverLimit_ThrowsInvalidData()
    {
        // Arrange: such an attribute is never kept, but it is still read in full
        var xml = $"<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:x=\"urn:x\"><rect x:big=\"{new string('a', SvgLimits.MaxAttributeLength + 1)}\"/></svg>";
        var atLimit = $"<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:x=\"urn:x\"><rect x:big=\"{new string('a', SvgLimits.MaxAttributeLength)}\"/></svg>";

        // Act
        var ex = Assert.Throws<InvalidDataException>(() => SvgReader.Read(xml));
        var accepted = SvgReader.Read(atLimit);

        // Assert
        Assert.Contains("'big' is longer than 1000000 characters", ex.Message, StringComparison.Ordinal);
        Assert.Single(accepted.Root.Children);
    }

    /// <summary>Proves that point parsing stops before storing a point the remaining budget cannot afford.</summary>
    [Fact]
    public void SvgValueParser_TryParsePoints_OverBudget_StopsBeforeStoringThePoint()
    {
        // Act
        var over = SvgValueParser.TryParsePoints("1 2 3 4 5 6 7", 2, out var points, out var exceeded);
        var exact = SvgValueParser.TryParsePoints("1 2 3 4 5", 2, out var kept, out var notExceeded);
        var longList = SvgValueParser.TryParsePoints(Repeat("1 ", SvgLimits.MaxNumberListLength + 1), 1_000_000, out var longPoints, out var listExceeded);

        // Assert: the third point is refused and nothing is returned; an odd trailing number is still dropped
        Assert.False(over);
        Assert.True(exceeded);
        Assert.Empty(points);
        Assert.True(exact);
        Assert.False(notExceeded);
        Assert.Equal(2, kept.Length);

        // Assert: a points list has no list limit of its own, so 10,001 numbers are 5,000 points
        Assert.True(longList);
        Assert.False(listExceeded);
        Assert.Equal(SvgLimits.MaxNumberListLength / 2, longPoints.Length);
    }

    /// <summary>Proves that the document geometry budget fails the load for point lists as it does for paths.</summary>
    [Fact]
    public void SvgReader_Read_PointsPastDocumentBudget_FailsTheLoadWithTheBudgetMessage()
    {
        // Arrange: each polygon is 5,000 points, so 200 use the whole budget and the 201st cannot be afforded
        var polygon = $"<polygon points=\"{Repeat("1 ", SvgLimits.MaxNumberListLength)}\"/>";

        // Act
        var accepted = SvgModelTestSupport.LoadBody(Repeat(polygon, 200));
        var ex = Assert.Throws<InvalidDataException>(() => SvgModelTestSupport.LoadBody(Repeat(polygon, 201)));

        // Assert
        Assert.Equal(200, accepted.Root.Children.Count);
        Assert.Contains("exceed 1000000 commands and points", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Proves that a huge points list fails the load with the deterministic budget message, and that the parser
    ///     charges the budget before it allocates anything for the points.
    /// </summary>
    [Fact]
    public void SvgReader_Read_HugePointsList_FailsWithTheBudgetMessageWithoutAllocatingForThePoints()
    {
        // Arrange: each polygon is 245,000 points, so four use 980,000 of the 1,000,000 budget and the fifth cannot be afforded
        var polygon = $"<polygon points=\"{Repeat("1 1 ", 245_000)}\"/>";
        var hugeList = Repeat("1 1 ", 245_000);

        // Act: the fifth polygon exhausts the budget
        var accepted = SvgModelTestSupport.LoadBody(Repeat(polygon, 4));
        var ex = Assert.Throws<InvalidDataException>(() => SvgModelTestSupport.LoadBody(Repeat(polygon, 5)));

        // Act: counting a list the caller cannot afford stores nothing, whatever the list length
        var before = GC.GetAllocatedBytesForCurrentThread();
        var counted = SvgValueParser.TryCountPoints(hugeList, 10, out var count, out var exceeded);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        // Assert
        Assert.Equal(4, accepted.Root.Children.Count);
        Assert.Contains("exceed 1000000 commands and points", ex.Message, StringComparison.Ordinal);
        Assert.False(counted);
        Assert.True(exceeded);
        Assert.Equal(0, count);
        Assert.True(allocated < 4_096, $"Counting allocated {allocated} bytes.");
    }

    /// <summary>
    ///     Proves that an affordable points list is stored in one array of exactly its size, with no growth copies.
    /// </summary>
    [Fact]
    public void SvgValueParser_TryParsePoints_AffordableList_AllocatesOnlyTheExactArray()
    {
        // Arrange
        var list = Repeat("1 1 ", 100_000);

        // Act
        var before = GC.GetAllocatedBytesForCurrentThread();
        var parsed = SvgValueParser.TryParsePoints(list, 1_000_000, out var points, out var exceeded);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        // Assert: 100,000 points of 8 bytes, plus a little slack for the array header
        Assert.True(parsed);
        Assert.False(exceeded);
        Assert.Equal(100_000, points.Length);
        Assert.True(allocated < 100_000 * 8 + 4_096, $"Parsing allocated {allocated} bytes.");
    }

    /// <summary>Proves that the in-place scan reads a list with surrounding white space exactly as a trimmed list.</summary>
    [Fact]
    public void SvgValueParser_TryParsePoints_SurroundingWhiteSpace_IsIgnoredAsIfTrimmed()
    {
        // Arrange / Act
        var padded = SvgValueParser.TryParsePoints(" \t1,2 3 4 \u00a0\n", 10, out var points, out _);
        var commaFirst = SvgValueParser.TryParsePoints(" ,1 2", 10, out _, out _);
        var midNoBreak = SvgValueParser.TryParsePoints("1 2\u00a03 4", 10, out _, out _);
        var blank = SvgValueParser.TryParsePoints(" \u00a0 ", 10, out var none, out _);

        // Assert: white space around the list is ignored, but a leading comma or an interior no-break space is malformed
        Assert.True(padded);
        Assert.Equal([new Vector2(1, 2), new Vector2(3, 4)], points);
        Assert.False(commaFirst);
        Assert.False(midNoBreak);
        Assert.True(blank);
        Assert.Empty(none);
    }

    /// <summary>
    ///     Proves that every place a child element can be dropped reports it: foreign-namespace children of gradients,
    ///     filters, merges, transfers, lights, and leaf elements, and known or unknown children where none is allowed.
    /// </summary>
    [Fact]
    public void SvgReader_Read_DroppedChildren_AreAlwaysReported()
    {
        // Arrange: each construct holds one foreign child and, where it applies, one stray SVG child
        const string Foreign = "<x:foo/>";
        var document = SvgReader.Read(
            "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:x=\"urn:x\">"
            + $"<linearGradient id=\"g\">{Foreign}<stop offset=\"0\">{Foreign}<rect/></stop><rect/></linearGradient>"
            + $"<filter id=\"f\">{Foreign}<rect/>"
            + $"<feMerge>{Foreign}<rect/><feMergeNode in=\"a\">{Foreign}<rect/></feMergeNode></feMerge>"
            + $"<feComponentTransfer>{Foreign}<rect/><feFuncR type=\"identity\">{Foreign}<rect/></feFuncR></feComponentTransfer>"
            + $"<feDiffuseLighting>{Foreign}<rect/><feDistantLight azimuth=\"1\">{Foreign}<rect/></feDistantLight><fePointLight/></feDiffuseLighting>"
            + $"<feFlood>{Foreign}<rect/></feFlood>"
            + "</filter>"
            + $"<circle r=\"1\">{Foreign}<rect/></circle>"
            + "</svg>");

        // Act
        var foreign = document.Diagnostics.Items.Count(d => d.Code == "svg-foreign-namespace");
        var stray = document.Diagnostics.Items.Where(d => d.Code == "svg-unexpected-element").Select(d => d.Message).ToList();

        // Assert: 11 foreign children (gradient, stop, filter, merge, merge node, transfer, func, lighting, light, flood, circle)
        Assert.Equal(11, foreign);

        // Assert: the stray SVG children and the second light are all reported, and nothing is silently skipped
        Assert.Equal(12, stray.Count);
        Assert.Contains(stray, m => m.Contains("inside a gradient", StringComparison.Ordinal));
        Assert.Contains(stray, m => m.Contains("inside <stop>", StringComparison.Ordinal));
        Assert.Contains(stray, m => m.Contains("inside a filter", StringComparison.Ordinal));
        Assert.Contains(stray, m => m.Contains("inside <feMerge>", StringComparison.Ordinal));
        Assert.Contains(stray, m => m.Contains("inside <feMergeNode>", StringComparison.Ordinal));
        Assert.Contains(stray, m => m.Contains("inside <feComponentTransfer>", StringComparison.Ordinal));
        Assert.Contains(stray, m => m.Contains("inside <feFuncR>", StringComparison.Ordinal));
        Assert.Contains(stray, m => m.Contains("inside <feDiffuseLighting>", StringComparison.Ordinal));
        Assert.Contains(stray, m => m.Contains("inside <feDistantLight>", StringComparison.Ordinal));
        Assert.Contains(stray, m => m.Contains("inside <feFlood>", StringComparison.Ordinal));
        Assert.Contains(stray, m => m.Contains("inside <circle>", StringComparison.Ordinal));
        Assert.IsType<SvgDistantLight>(SvgModelTestSupport.First<SvgFeLighting>(document.Root)!.Light);
    }

    /// <summary>Proves that font-family reading honors quotes, escapes, and unquoted multi-word names.</summary>
    [Fact]
    public void SvgReader_Read_FontFamily_IsQuoteAndEscapeAware()
    {
        // Arrange
        var cases = new (string Text, string[] Expected)[]
        {
            ("'Acme, Sans', serif", ["Acme, Sans", "serif"]),
            ("\"It's\", 'say \"hi\"'", ["It's", "say \"hi\""]),
            ("Open   Sans,Arial", ["Open Sans", "Arial"]),
            ("Acme\\, Sans, 'a\\'b'", ["Acme, Sans", "a'b"]),
            ("'back\\\\slash', '\\41 B'", ["back\\slash", "AB"]),
            (", ,'' , x", ["x"]),
        };

        foreach (var (text, expected) in cases)
        {
            // Act
            var ok = SvgValueParser.TryParseFontFamily(text, out var families);

            // Assert
            Assert.True(ok, text);
            Assert.Equal(expected, families);
        }

        Assert.False(SvgValueParser.TryParseFontFamily(" , ", out _));
    }

    /// <summary>A stream that yields a prefix and then white space without end, counting what it produced.</summary>
    private sealed class EndlessStream : Stream
    {
        /// <summary>The bytes yielded first.</summary>
        private readonly byte[] _prefix;

        /// <summary>Initializes a stream.</summary>
        /// <param name="prefix">The bytes yielded before the endless white space.</param>
        public EndlessStream(byte[] prefix) => _prefix = prefix;

        /// <summary>Gets the number of bytes handed out.</summary>
        public long BytesProduced { get; private set; }

        /// <inheritdoc/>
        public override bool CanRead => true;

        /// <inheritdoc/>
        public override bool CanSeek => false;

        /// <inheritdoc/>
        public override bool CanWrite => false;

        /// <inheritdoc/>
        public override long Length => throw new NotSupportedException();

        /// <inheritdoc/>
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count)
        {
            for (var i = 0; i < count; i++)
            {
                buffer[offset + i] = BytesProduced < _prefix.Length ? _prefix[BytesProduced] : (byte)' ';
                BytesProduced++;
            }

            return count;
        }

        /// <inheritdoc/>
        public override void Flush()
        {
        }

        /// <inheritdoc/>
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>A stream that cannot be read, to prove the argument check.</summary>
    private sealed class WriteOnlyStream : Stream
    {
        /// <inheritdoc/>
        public override bool CanRead => false;

        /// <inheritdoc/>
        public override bool CanSeek => false;

        /// <inheritdoc/>
        public override bool CanWrite => true;

        /// <inheritdoc/>
        public override long Length => throw new NotSupportedException();

        /// <inheritdoc/>
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        /// <inheritdoc/>
        public override void Flush()
        {
        }

        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void Write(byte[] buffer, int offset, int count)
        {
        }
    }
}
