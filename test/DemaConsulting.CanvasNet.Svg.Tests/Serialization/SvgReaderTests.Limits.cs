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
        // Arrange
        var points = Repeat("1 ", SvgLimits.MaxNumberListLength + 1);

        // Act
        var document = SvgModelTestSupport.LoadBody($"<polygon points=\"{points}\"/>");

        // Assert
        Assert.Contains("points", SvgModelTestSupport.First<SvgPolygon>(document.Root)!.Extras!.Fault, StringComparison.Ordinal);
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

    /// <summary>Proves that foreignObject is a silent tombstone while an element in a foreign namespace is dropped with a finding.</summary>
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
            ["svg-foreign-namespace"],
            document.Diagnostics.Items.Select(d => d.Code).ToArray());
    }

    /// <summary>Proves that known elements outside their parent and ignorable metadata elements are handled quietly.</summary>
    [Fact]
    public void SvgReader_Read_MisplacedAndIgnoredElements_AreDroppedAsDocumented()
    {
        // Arrange / Act
        var document = SvgModelTestSupport.LoadBody(
            "<stop offset=\"0\"/><feFlood/><metadata/><script/><animate/><set/><text>a<rect/>b</text>");

        // Assert: stops and primitives outside their parents and a rect inside text are findings; metadata is silent
        Assert.Equal(
            ["svg-unexpected-element", "svg-unexpected-element", "svg-unexpected-element"],
            document.Diagnostics.Items.Select(d => d.Code).ToArray());
        Assert.Single(document.Root.Children);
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
