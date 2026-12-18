using System.Text;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Svg.Model;
using DemaConsulting.CanvasNet.Svg.Serialization;

namespace DemaConsulting.CanvasNet.Svg.Tests.Serialization;

/// <summary>
///     The tests of the image-data budget of the SvgReader unit: the characters of the attribute values that are <c>data:</c>
///     URIs are charged to a budget of their own, and the rest of the document keeps the document budget.
/// </summary>
public partial class SvgReaderTests
{
    /// <summary>The namespace declaration of the test documents.</summary>
    private const string DataNs = "xmlns=\"http://www.w3.org/2000/svg\"";

    /// <summary>
    ///     Makes a data URI of the given length that is not a picture.
    /// </summary>
    /// <param name="length">The number of characters of the whole URI.</param>
    /// <returns>The URI.</returns>
    private static string DataUri(int length)
    {
        const string prefix = "data:image/png;base64,";
        return prefix + new string('A', length - prefix.Length);
    }

    /// <summary>
    ///     Makes a PNG of noise, which does not compress, as a data URI.
    /// </summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <returns>The URI.</returns>
    private static string NoisePngDataUri(int width, int height)
    {
        using var surface = new Surface(width, height);
        var random = new Random(7);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                surface[x, y] = new Rgba32((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256), 255);
            }
        }

        using var png = new MemoryStream();
        PngCodec.Save(surface, png);
        return "data:image/png;base64," + Convert.ToBase64String(png.ToArray());
    }

    /// <summary>
    ///     Proves that a document with a picture of about six million characters, more than the document budget, is read and
    ///     drawn, because the data URI is charged to the image budget.
    /// </summary>
    [Fact]
    public void SvgReader_Read_EmbeddedPictureOverTheDocumentBudget_IsReadAndDrawn()
    {
        // Arrange: a 1400 by 1100 picture of noise whose data URI is about 8 million characters
        var uri = NoisePngDataUri(1400, 1100);
        var svg = $"<svg {DataNs} width=\"40\" height=\"30\" viewBox=\"0 0 40 30\"><image href=\"{uri}\" width=\"40\" height=\"30\"/></svg>";

        // Act
        var document = SvgReader.Read(svg);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(svg));
        using var drawn = SvgCodec.Load(stream, 40, 30);

        // Assert: the document is over the budget of the rest of a document, the picture is in the model and on the surface
        Assert.True(svg.Length > SvgLimits.MaxDocumentCharacters);
        var image = Assert.IsType<SvgImage>(Assert.Single(document.Root.Children));
        Assert.Equal(SvgHrefKind.Data, image.Href!.Value.Kind);
        Assert.Equal(uri.Length, image.Href.Value.Raw.Length);
        Assert.Equal(255, drawn[20, 15].A);
    }

    /// <summary>
    ///     Proves that content that is not image data is still refused over the document budget, with or without a picture in
    ///     the same document, and that a picture does not pay for it.
    /// </summary>
    [Fact]
    public void SvgReader_Read_ContentOverTheDocumentBudget_IsRefusedWhateverTheImageData()
    {
        // Arrange: a comment of 6 million characters, alone and beside a picture
        var comment = "<!--" + new string('x', 6_000_000) + "-->";
        var alone = $"<svg {DataNs}>{comment}</svg>";
        var beside = $"<svg {DataNs}>{comment}<image href=\"{DataUri(1_000_000)}\"/></svg>";

        // Act
        var first = Assert.Throws<InvalidDataException>(() => SvgReader.Read(alone));
        var second = Assert.Throws<InvalidDataException>(() => SvgReader.Read(beside));

        // Assert
        Assert.Contains("longer than 5000000 characters", first.Message, StringComparison.Ordinal);
        Assert.Contains("not counting embedded image data", second.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Proves, with lowered budgets, that the document budget excludes exactly the data URI values, and the image budget
    ///     accepts its limit and rejects one more character.
    /// </summary>
    [Fact]
    public void SvgReader_Read_ImageDataBudget_AcceptsLimitAndRejectsOneMore()
    {
        // Arrange: 2000 characters of document and 5000 of image data
        var limits = new SvgReadLimits(2000, 5000);
        string Document(int dataLength) => $"<svg {DataNs}><image href=\"{DataUri(dataLength)}\"/></svg>";

        // Act: a picture of exactly the image budget (more than the document budget), one character more, and a picture whose
        // value starts with white space and an upper case scheme
        var accepted = SvgReader.Read(Document(5000), limits);
        var over = Assert.Throws<InvalidDataException>(() => SvgReader.Read(Document(5001), limits));
        var spaced = SvgReader.Read($"<svg {DataNs}><image href=\" DATA:image/png;base64,{new string('A', 4000)}\"/></svg>", limits);

        // Assert
        Assert.Single(accepted.Root.Children);
        Assert.Contains("more than 5000 characters of image data", over.Message, StringComparison.Ordinal);
        Assert.Single(spaced.Root.Children);
    }

    /// <summary>
    ///     Proves that many small data URIs that together pass the image budget fail the load, deterministically, and that the
    ///     same number within it load.
    /// </summary>
    [Fact]
    public void SvgReader_Read_ManySmallDataUris_SumAgainstTheImageBudget()
    {
        // Arrange: 100 pictures of 100 characters under a budget of 9999 characters, and 99 of them
        var limits = new SvgReadLimits(100_000, 9999);
        string Many(int count) => $"<svg {DataNs}>{string.Concat(Enumerable.Repeat($"<image href=\"{DataUri(100)}\"/>", count))}</svg>";

        // Act
        var over = Assert.Throws<InvalidDataException>(() => SvgReader.Read(Many(100), limits));
        var again = Assert.Throws<InvalidDataException>(() => SvgReader.Read(Many(100), limits));
        var within = SvgReader.Read(Many(99), limits);

        // Assert: the same document fails the same way, at the same total
        Assert.Equal(over.Message, again.Message);
        Assert.Contains("more than 9999 characters", over.Message, StringComparison.Ordinal);
        Assert.Equal(99, within.Root.Children.Count);
    }

    /// <summary>
    ///     Proves that a value that is not a data URI, however large, is charged to the attribute and document budgets and not
    ///     to the image budget, and that the stream is bounded by both budgets together.
    /// </summary>
    [Fact]
    public void SvgReader_Read_HugeNonImageAttributeAndOversizedStream_FailDeterministically()
    {
        // Arrange: an attribute of 2 million characters that is not a data URI, and a stream over both budgets together
        var huge = $"<svg {DataNs}><rect id=\"{new string('a', 2_000_000)}\"/></svg>";
        var limits = new SvgReadLimits(100, 1000);
        var stream = $"<svg {DataNs}><text>{new string('\u20AC', 480)}</text></svg>";

        // Act
        var attribute = Assert.Throws<InvalidDataException>(() => SvgReader.Read(huge));
        var streamed = Assert.Throws<InvalidDataException>(() => SvgReader.Read(new MemoryStream(Encoding.UTF8.GetBytes(stream)), limits));
        var text = Assert.Throws<InvalidDataException>(() => SvgReader.Read(new string(' ', 1101), limits));

        // Assert: the attribute limit, the byte bound of the stream (4 per document character and 1 per image character:
        // 1400), and the character bound of a text (the two budgets together: 1100)
        Assert.Contains("longer than 1000000 characters", attribute.Message, StringComparison.Ordinal);
        Assert.Contains("larger than 1400 bytes", streamed.Message, StringComparison.Ordinal);
        Assert.Contains("longer than 100 characters, not counting 1000 characters", text.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Proves that a document with a byte order mark and non-ASCII characters is counted in characters, not bytes, against
    ///     the document budget, so a limit in characters accepts it.
    /// </summary>
    [Fact]
    public void SvgReader_Read_NonAsciiText_IsCountedInCharacters()
    {
        // Arrange: 600 two-byte characters, which are 1200 bytes, under a document budget of 1000 characters
        var svg = $"<svg {DataNs}><text>{new string('\u00E9', 600)}</text></svg>";
        var limits = new SvgReadLimits(1000, 0);

        // Act
        using var stream = new MemoryStream([.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(svg)]);
        var document = SvgReader.Read(stream, limits);

        // Assert
        Assert.IsType<SvgText>(Assert.Single(document.Root.Children));
    }
}
