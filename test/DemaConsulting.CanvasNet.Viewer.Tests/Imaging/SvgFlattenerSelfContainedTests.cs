using System.Text;
using System.Text.RegularExpressions;
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Files;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.Svg;
using DemaConsulting.CanvasNet.Viewer.Imaging;

namespace DemaConsulting.CanvasNet.Viewer.Tests.Imaging;

/// <summary>
///     Unit tests for the self-contained copies of the SvgFlattener unit: the local files a drawing links embedded as
///     <c>data:</c> URIs, the links that stay as written, and the limits and notes of the embedding.
/// </summary>
public class SvgFlattenerSelfContainedTests
{
    /// <summary>The pattern of the value of every link attribute of a copy, in either quote.</summary>
    private static readonly Regex HrefValue = new("href=(['\"])(?<value>.*?)\\1", RegexOptions.Singleline, TimeSpan.FromSeconds(5));

    /// <summary>
    ///     Writes an SVG drawing of 100 by 100 units with the given markup.
    /// </summary>
    /// <param name="directory">The folder of the drawing.</param>
    /// <param name="name">The file name, relative to the folder.</param>
    /// <param name="body">The markup inside the root element.</param>
    /// <returns>The path of the file.</returns>
    private static string WriteSvg(string directory, string name, string body)
    {
        return FixtureFactory.WriteText(
            directory,
            name,
            "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 100 100' width='100' height='100'>"
            + $"<text x='5' y='20'>Board</text>{body}</svg>");
    }

    /// <summary>
    ///     Writes a small PNG file.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    private static void WritePng(string path, int width = 4, int height = 4)
    {
        using var surface = FixtureFactory.CreateGradient(width, height);
        PngCodec.Save(surface, path);
    }

    /// <summary>
    ///     Flattens a drawing into a self-contained copy, or a default copy.
    /// </summary>
    /// <param name="input">The path of the drawing.</param>
    /// <param name="output">The path of the copy.</param>
    /// <param name="selfContained">Whether the copy is self-contained.</param>
    /// <param name="strict">Whether the strict policy applies.</param>
    /// <param name="policy">The file-access policy, or <see langword="null"/> for the default.</param>
    /// <param name="maxBytes">The output limit, or <see langword="null"/> for the default.</param>
    /// <returns>The result.</returns>
    private static FlattenResult Flatten(
        string input, string output, bool selfContained = true, bool strict = false, FileAccessPolicy? policy = null, long? maxBytes = null)
    {
        var fileAccess = policy ?? FileAccessPolicy.AllowAll;
        var request = new FlattenRequest(output)
        {
            SelfContained = selfContained,
            Strict = strict,
            FileAccess = fileAccess,
            MaxOutputBytes = maxBytes ?? FlattenRequest.DefaultMaxOutputBytes
        };
        return SvgFlattener.Execute(SourceLoader.Probe(input, fileAccess), request);
    }

    /// <summary>
    ///     Gets the value of every link attribute of a text, in order.
    /// </summary>
    /// <param name="text">The text of a drawing.</param>
    /// <returns>The values as written.</returns>
    private static List<string> Hrefs(string text)
    {
        return [.. HrefValue.Matches(text).Select(m => m.Groups["value"].Value)];
    }

    /// <summary>
    ///     Decodes a base64 data URI.
    /// </summary>
    /// <param name="uri">The URI.</param>
    /// <param name="mediaType">The media type it must have.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Decode(string uri, string mediaType)
    {
        var prefix = $"data:{mediaType};base64,";
        Assert.StartsWith(prefix, uri, StringComparison.Ordinal);
        return Convert.FromBase64String(uri[prefix.Length..]);
    }

    /// <summary>
    ///     Makes the bytes of a small WebP file: the RIFF header, the WEBP form type, and a lossless chunk.
    /// </summary>
    /// <returns>The bytes.</returns>
    private static byte[] WebPBytes()
    {
        byte[] chunk = [.. "VP8L"u8, 5, 0, 0, 0, 0x2F, 0, 0, 0, 0, 0];
        var size = BitConverter.GetBytes(4 + chunk.Length);
        return [.. "RIFF"u8, .. size, .. "WEBP"u8, .. chunk];
    }

    /// <summary>
    ///     Makes the 54-byte header of a 24-bit BMP file of the given size, with no pixel data.
    /// </summary>
    /// <param name="width">The declared width.</param>
    /// <param name="height">The declared height.</param>
    /// <returns>The bytes.</returns>
    private static byte[] BmpHeader(int width, int height)
    {
        var header = new byte[54];
        header[0] = (byte)'B';
        header[1] = (byte)'M';
        BitConverter.GetBytes(54).CopyTo(header, 2);
        BitConverter.GetBytes(54).CopyTo(header, 10);
        BitConverter.GetBytes(40).CopyTo(header, 14);
        BitConverter.GetBytes(width).CopyTo(header, 18);
        BitConverter.GetBytes(height).CopyTo(header, 22);
        BitConverter.GetBytes((short)1).CopyTo(header, 26);
        BitConverter.GetBytes((short)24).CopyTo(header, 28);
        return header;
    }
    /// <summary>
    ///     Test that a linked PNG, JPEG, or GIF file is embedded as its own bytes with its media type.
    /// </summary>
    /// <param name="key">The kind of the linked file.</param>
    /// <param name="mediaType">The media type of the data URI.</param>
    [Theory]
    [InlineData("png", "image/png")]
    [InlineData("jpeg", "image/jpeg")]
    [InlineData("gif", "image/gif")]
    public void SvgFlattener_Execute_SelfContainedPngJpegGif_EmbeddedAsOriginalBytes(string key, string mediaType)
    {
        // Arrange: a drawing that links the raster twice
        using var directory = new TempDirectory();
        var raster = FixtureFactory.WriteSource(directory.Path, key);
        var name = Path.GetFileName(raster);
        var input = WriteSvg(directory.Path, "board.svg", $"<image href='{name}' width='40' height='40'/><image href=\"{name}\" x='50' width='40' height='40'/>");
        var output = directory.Combine("flat.svg");

        // Act
        var result = Flatten(input, output);

        // Assert: both links are the data URI of the unchanged bytes, and the embedding is reported once
        Assert.True(result.Flattened);
        var inlined = Assert.Single(result.Inlined);
        Assert.Equal((name, key, mediaType, 2), (inlined.Href, inlined.Format, inlined.MediaType, inlined.Elements));
        var original = File.ReadAllBytes(raster);
        Assert.Equal(original.LongLength, inlined.Bytes);
        var hrefs = Hrefs(File.ReadAllText(output));
        Assert.Equal(2, hrefs.Count);
        Assert.All(hrefs, href => Assert.Equal(original, Decode(href, mediaType)));
        Assert.Empty(result.Replaced);
        Assert.Empty(result.Diagnostics);
    }

    /// <summary>
    ///     Test that a linked BMP, TIFF, or JPEG 2000 file is embedded as a PNG picture of its own size.
    /// </summary>
    /// <param name="key">The kind of the linked file.</param>
    /// <param name="format">The format name of the linked file.</param>
    [Theory]
    [InlineData("bmp", "bmp")]
    [InlineData("tiff", "tiff")]
    [InlineData("jpeg2000", "jpeg2000")]
    public void SvgFlattener_Execute_SelfContainedBmpTiffJpeg2000_EmbeddedAsPngAtNativeSize(string key, string format)
    {
        // Arrange: the raster is placed much smaller than its own size
        using var directory = new TempDirectory();
        var raster = FixtureFactory.WriteSource(directory.Path, key);
        var name = Path.GetFileName(raster);
        var info = SourceLoader.Probe(raster);
        var input = WriteSvg(directory.Path, "board.svg", $"<image href='{name}' width='3' height='2'/>");
        var output = directory.Combine("flat.svg");

        // Act
        var result = Flatten(input, output);

        // Assert: a PNG picture of the file's own size, not of its placement
        var inlined = Assert.Single(result.Inlined);
        Assert.Equal((name, format, "image/png"), (inlined.Href, inlined.Format, inlined.MediaType));
        var png = Decode(Assert.Single(Hrefs(File.ReadAllText(output))), "image/png");
        Assert.Equal(png.LongLength, inlined.Bytes);
        using var stream = new MemoryStream(png);
        var picture = PngCodec.GetInfo(stream);
        Assert.Equal((info.Width, info.Height), (picture.Width, picture.Height));
    }

    /// <summary>
    ///     Test that a linked SVG file that links a PNG file is spliced into the copy as vector graphics, with the PNG file
    ///     embedded in it as its own bytes: one SVG, no relative link left at any level.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_SelfContainedNestedSvgLinkingPng_SplicedWithPngEmbedded()
    {
        // Arrange: board.svg links parts/panel.svg, which links photo.png beside it
        using var directory = new TempDirectory();
        WriteSvg(directory.Path, "parts/panel.svg", "<image href='photo.png' width='50' height='50'/>");
        WritePng(directory.Combine("parts", "photo.png"));
        var input = WriteSvg(directory.Path, "board.svg", "<image href='parts/panel.svg' width='80' height='80'/>");
        var output = directory.Combine("flat.svg");

        // Act
        var result = Flatten(input, output);

        // Assert: the nested file is part of the copy, and it embeds the photo as its own bytes
        var replaced = Assert.Single(result.Replaced);
        Assert.Equal(("parts/panel.svg", "svg", SvgFlattener.VectorMode), (replaced.Href, replaced.Format, replaced.Mode));
        Assert.Empty(result.Inlined);
        var copy = File.ReadAllText(output);
        Assert.Contains(">Board</text>", copy, StringComparison.Ordinal);
        Assert.DoesNotContain("data:image/svg+xml", copy, StringComparison.Ordinal);
        Assert.Equal(File.ReadAllBytes(directory.Combine("parts", "photo.png")), Decode(Assert.Single(Hrefs(copy)), "image/png"));
        Assert.Empty(result.Diagnostics);
    }

    /// <summary>
    ///     Test that data URIs, same-document links, and network links are never changed, while a local link beside them
    ///     is embedded.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_SelfContainedDataFragmentAndNetworkLinks_LeftAsWritten()
    {
        // Arrange
        using var directory = new TempDirectory();
        WritePng(directory.Combine("logo.png"));
        const string data = "data:image/png;base64,AAAA";
        var input = WriteSvg(
            directory.Path,
            "board.svg",
            $"<image href='{data}'/><image href='#mark'/><image href='https://example.com/a.png'/><image href='//server/share/a.png'/>"
            + "<image href='file://server/share/a.png'/><image href='logo.png' width='9' height='9'/>");
        var output = directory.Combine("flat.svg");

        // Act
        var result = Flatten(input, output);

        // Assert: only the local link changed, and nothing was reported
        var hrefs = Hrefs(File.ReadAllText(output));
        Assert.Equal([data, "#mark", "https://example.com/a.png", "//server/share/a.png", "file://server/share/a.png"], hrefs.Take(5));
        Assert.StartsWith("data:image/png;base64,", hrefs[5], StringComparison.Ordinal);
        Assert.Equal("logo.png", Assert.Single(result.Inlined).Href);
        Assert.Empty(result.Diagnostics);
    }

    /// <summary>
    ///     Test that a picture only CanvasNet draws is still replaced by a PNG picture of its placement, and a raster beside
    ///     it is embedded as it is.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_SelfContainedWithDiagram_DiagramReplacedAndRasterEmbedded()
    {
        // Arrange
        using var directory = new TempDirectory();
        File.Copy(FixtureFactory.FixturePath("mermaid/flow.mmd"), directory.Combine("flow.mmd"));
        WritePng(directory.Combine("logo.png"));
        var input = WriteSvg(directory.Path, "board.svg", "<image href='flow.mmd' width='60' height='40'/><image href='logo.png' y='50' width='9' height='9'/>");
        var output = directory.Combine("flat.svg");

        // Act
        var result = Flatten(input, output);

        // Assert
        var replaced = Assert.Single(result.Replaced);
        Assert.Equal(("flow.mmd", 60, 40), (replaced.Href, replaced.Width, replaced.Height));
        Assert.Equal("logo.png", Assert.Single(result.Inlined).Href);
        var text = File.ReadAllText(output);
        Assert.DoesNotContain("flow.mmd", text, StringComparison.Ordinal);
        Assert.DoesNotContain("logo.png", text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Test that a drawing without any local link has nothing to flatten in a self-contained copy, and nothing is
    ///     written.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_SelfContainedNoLocalLinks_NothingWritten()
    {
        // Arrange: only a data URI, a same-document link, and a network link
        using var directory = new TempDirectory();
        var input = WriteSvg(directory.Path, "board.svg", "<image href='data:image/png;base64,AAAA'/><image href='#m'/><image href='https://example.com/a.png'/>");
        var output = directory.Combine("flat.svg");

        // Act
        var result = Flatten(input, output);

        // Assert
        Assert.False(result.Flattened);
        Assert.Null(result.Output);
        Assert.Empty(result.Inlined);
        Assert.Empty(result.Diagnostics);
        Assert.False(File.Exists(output));
    }

    /// <summary>
    ///     Test that, without the self-contained option, a drawing that links only a raster is still left alone: nothing is
    ///     embedded and nothing is written.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_DefaultModeRasterOnly_UnchangedNothingWritten()
    {
        // Arrange: the same drawing the self-contained copy embeds
        using var directory = new TempDirectory();
        WritePng(directory.Combine("logo.png"));
        var input = WriteSvg(directory.Path, "board.svg", "<image href='logo.png' width='40' height='40'/><image href='missing.png' width='9' height='9'/>");
        var output = directory.Combine("flat.svg");

        // Act
        var result = Flatten(input, output, selfContained: false);

        // Assert
        Assert.False(result.Flattened);
        Assert.Empty(result.Inlined);
        Assert.Empty(result.Diagnostics);
        Assert.False(File.Exists(output));
    }

    /// <summary>
    ///     Test that a missing raster is reported as render reports it and its link is left as written, while the copy is
    ///     still written for the rest of the drawing.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_SelfContainedMissingRaster_WarnsAndLeavesLink()
    {
        // Arrange
        using var directory = new TempDirectory();
        WritePng(directory.Combine("logo.png"));
        var input = WriteSvg(directory.Path, "board.svg", "<image href='gone.png' width='9' height='9'/><image href='logo.png' width='9' height='9'/>");
        var output = directory.Combine("flat.svg");

        // Act
        var result = Flatten(input, output);

        // Assert
        Assert.True(result.Flattened);
        var note = Assert.Single(result.Diagnostics);
        Assert.Equal((FolderImageResolver.UnresolvedCode, "warning"), (note.Code, note.Severity));
        Assert.Equal("image 'gone.png' was not drawn: the file was not found", note.Message);
        Assert.Equal("gone.png", Hrefs(File.ReadAllText(output))[0]);
        Assert.Equal("logo.png", Assert.Single(result.Inlined).Href);
    }

    /// <summary>
    ///     Test that a missing raster is an error with the strict policy, and nothing is written.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_SelfContainedMissingRasterStrict_ThrowsUnsupportedFeature()
    {
        // Arrange
        using var directory = new TempDirectory();
        var input = WriteSvg(directory.Path, "board.svg", "<image href='gone.png' width='9' height='9'/>");
        var output = directory.Combine("flat.svg");

        // Act
        var ex = Assert.Throws<ViewerException>(() => Flatten(input, output, strict: true));

        // Assert
        Assert.Equal(ErrorCodes.UnsupportedFeature, ex.Code);
        Assert.Contains("'board.svg' embeds 'gone.png'", ex.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(output));
    }

    /// <summary>
    ///     Test that a raster the file-access policy denies is not read: it is the warning image-access-denied, and with the
    ///     strict policy the error file-access-denied.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_SelfContainedDeniedRaster_WarnsAndStrictThrowsFileAccessDenied()
    {
        // Arrange: the raster is beside the only folder the policy allows
        using var directory = new TempDirectory();
        WritePng(directory.Combine("logo.png"));
        var input = WriteSvg(directory.Path, "sub/board.svg", "<image href='../logo.png' width='9' height='9'/>");
        var policy = FileAccessPolicy.UnderRoots(directory.Combine("sub"));

        // Act
        var result = Flatten(input, directory.Combine("sub", "flat.svg"), policy: policy);
        var ex = Assert.Throws<ViewerException>(() => Flatten(input, directory.Combine("sub", "strict.svg"), strict: true, policy: policy));

        // Assert
        var note = Assert.Single(result.Diagnostics);
        Assert.Equal(FolderImageResolver.AccessDeniedCode, note.Code);
        Assert.Contains("'../logo.png'", note.Message, StringComparison.Ordinal);
        Assert.Empty(result.Inlined);
        Assert.Equal(ErrorCodes.FileAccessDenied, ex.Code);
        Assert.False(File.Exists(directory.Combine("sub", "strict.svg")));
    }

    /// <summary>
    ///     Test that an SVG file that links itself is embedded once with the link that closes the cycle left as written, and
    ///     the cycle is reported once.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_SelfContainedSvgCycle_StopsWithWarning()
    {
        // Arrange
        using var directory = new TempDirectory();
        WriteSvg(directory.Path, "loop.svg", "<image href='loop.svg' width='50' height='50'/>");
        var input = WriteSvg(directory.Path, "board.svg", "<image href='loop.svg' width='50' height='50'/>");

        // Act
        var result = Flatten(input, directory.Combine("flat.svg"));

        // Assert
        Assert.Equal("svg", Assert.Single(result.Replaced).Format);
        var note = Assert.Single(result.Diagnostics, d => d.Code == FolderImageResolver.UnresolvedCode);
        Assert.Contains("cycle", note.Message, StringComparison.Ordinal);
        Assert.Equal(["loop.svg"], note.Origin);

        // A file that still links something outside itself is not spliced: it is embedded as a PNG picture, with a note
        Assert.Equal(SvgFlattener.VectorFallbackCode, Assert.Single(result.Diagnostics, d => d.Code != FolderImageResolver.UnresolvedCode).Code);
        Assert.StartsWith(SvgFlattener.DataUriPrefix, Assert.Single(Hrefs(File.ReadAllText(directory.Combine("flat.svg")))), StringComparison.Ordinal);
    }

    /// <summary>
    ///     Test that a missing raster linked by a nested SVG file that the drawing shows is reported once, although the
    ///     resolver that drew the nested file and the embedding both find it.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_SelfContainedMissingRasterInNestedSvg_ReportedOnce()
    {
        // Arrange
        using var directory = new TempDirectory();
        WriteSvg(directory.Path, "panel.svg", "<image href='gone.png' width='50' height='50'/>");
        var input = WriteSvg(directory.Path, "board.svg", "<image href='panel.svg' width='50' height='50'/>");

        // Act
        var result = Flatten(input, directory.Combine("flat.svg"));

        // Assert
        var note = Assert.Single(result.Diagnostics, d => d.Code == FolderImageResolver.UnresolvedCode);
        Assert.Equal(["panel.svg"], note.Origin);
        Assert.Contains(result.Diagnostics, d => d.Code == SvgFlattener.VectorFallbackCode);
    }

    /// <summary>
    ///     Test that embedded files over the output limit are refused before the copy is written.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_SelfContainedOverOutputLimit_ThrowsSizeLimitAndWritesNothing()
    {
        // Arrange: a raster larger than the limit
        using var directory = new TempDirectory();
        WritePng(directory.Combine("logo.png"), 64, 64);
        var input = WriteSvg(directory.Path, "board.svg", "<image href='logo.png' width='9' height='9'/>");
        var output = directory.Combine("flat.svg");

        // Act
        var ex = Assert.Throws<ViewerException>(() => Flatten(input, output, maxBytes: 2000));

        // Assert
        Assert.Equal(ErrorCodes.SizeLimit, ex.Code);
        Assert.False(File.Exists(output));
    }

    /// <summary>
    ///     Test that a self-contained copy that embeds a photo of about 7.7 million characters, more than the SVG reader's
    ///     document budget, is written and read back, because embedded image data has a budget of its own.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_SelfContainedBigPhotoOverTheDocumentBudget_IsWrittenAndReadBack()
    {
        // Arrange: a picture of noise whose data URI is about 7.7 million characters
        using var directory = new TempDirectory();
        using (var noise = new Surface(1600, 1200))
        {
            var random = new Random(7);
            for (var y = 0; y < noise.Height; y++)
            {
                for (var x = 0; x < noise.Width; x++)
                {
                    noise[x, y] = new Rgba32((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256), 255);
                }
            }

            PngCodec.Save(noise, directory.Combine("noise.png"));
        }

        var input = WriteSvg(directory.Path, "board.svg", "<image href='noise.png' width='90' height='90'/>");
        var output = directory.Combine("flat.svg");

        // Act
        var result = Flatten(input, output);
        using var stream = File.OpenRead(output);
        using var drawn = SvgCodec.Load(stream, 100, 100);

        // Assert: the copy is over the budget of the rest of a document, is written, and is read and drawn by the library
        Assert.True(new FileInfo(output).Length > 5_000_000);
        Assert.Equal("noise.png", Assert.Single(result.Inlined).Href);
        Assert.Equal(255, drawn[50, 50].A);
    }
    /// <summary>
    ///     Test that a raster whose bytes are not of its kind is the error corrupt-input naming both files, as render
    ///     reports a broken linked file.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_SelfContainedRasterWithWrongSignature_ThrowsCorruptInput()
    {
        // Arrange
        using var directory = new TempDirectory();
        File.WriteAllText(directory.Combine("logo.png"), "this is not a picture");
        var input = WriteSvg(directory.Path, "board.svg", "<image href='logo.png' width='9' height='9'/>");
        var output = directory.Combine("flat.svg");

        // Act
        var ex = Assert.Throws<ViewerException>(() => Flatten(input, output));

        // Assert
        Assert.Equal(ErrorCodes.CorruptInput, ex.Code);
        Assert.StartsWith("'board.svg' embeds 'logo.png': ", ex.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(output));
    }

    /// <summary>
    ///     Test that a PNG, JPEG, or GIF file that starts with the signature of its kind but is cut off after it is decoded,
    ///     not embedded: it is the error corrupt-input naming both files, as render reports a broken linked file.
    /// </summary>
    /// <param name="key">The kind of the linked file.</param>
    [Theory]
    [InlineData("png")]
    [InlineData("jpeg")]
    [InlineData("gif")]
    public void SvgFlattener_Execute_SelfContainedTruncatedRaster_ThrowsCorruptInput(string key)
    {
        // Arrange: a valid file cut to its first half, which keeps its signature and header
        using var directory = new TempDirectory();
        var raster = FixtureFactory.WriteSource(directory.Path, key);
        var bytes = File.ReadAllBytes(raster);
        File.WriteAllBytes(raster, bytes[..(bytes.Length / 2)]);
        var name = Path.GetFileName(raster);
        var input = WriteSvg(directory.Path, "board.svg", $"<image href='{name}' width='40' height='40'/>");
        var output = directory.Combine("flat.svg");

        // Act
        var ex = Assert.Throws<ViewerException>(() => Flatten(input, output));

        // Assert
        Assert.Equal(ErrorCodes.CorruptInput, ex.Code);
        Assert.StartsWith($"'board.svg' embeds '{name}': ", ex.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(output));
    }

    /// <summary>
    ///     Test that a PNG file cut off after its signature and linked from a nested SVG file is decoded, not embedded, in
    ///     the copy of that file: it is the error corrupt-input naming the nested file and the link it holds, and nothing
    ///     is written. The link is in an unused definition of the nested file, so the drawing pass never decodes it and
    ///     only the decode of the embedding can find the damage.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_SelfContainedTruncatedPngInNestedSvg_ThrowsCorruptInput()
    {
        // Arrange: board.svg links parts/panel.svg, which defines photo.png beside it, cut to its first half
        using var directory = new TempDirectory();
        WriteSvg(directory.Path, "parts/panel.svg", "<defs><image id='photo' href='photo.png' width='50' height='50'/></defs>");
        var photo = directory.Combine("parts", "photo.png");
        WritePng(photo);
        var bytes = File.ReadAllBytes(photo);
        File.WriteAllBytes(photo, bytes[..(bytes.Length / 2)]);
        var input = WriteSvg(directory.Path, "board.svg", "<image href='parts/panel.svg' width='80' height='80'/>");
        var output = directory.Combine("flat.svg");

        // Act
        var ex = Assert.Throws<ViewerException>(() => Flatten(input, output));

        // Assert
        Assert.Equal(ErrorCodes.CorruptInput, ex.Code);
        Assert.StartsWith("'parts/panel.svg' embeds 'photo.png': ", ex.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(output));
    }

    /// <summary>
    ///     Test that a GIF file whose header declares more pixels than the budget of 64,000,000 is not decoded to be
    ///     checked: its link stays as written with the warning svg-image-too-large, as for a file converted to PNG.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_SelfContainedGifOverPixelBudget_WarnsTooLargeWithoutDecoding()
    {
        // Arrange: a GIF header of 9000 by 9000 pixels with nothing after it, linked from an unused definition
        using var directory = new TempDirectory();
        File.WriteAllBytes(directory.Combine("big.gif"), [.. "GIF89a"u8, 0x28, 0x23, 0x28, 0x23, 0, 0, 0]);
        var input = WriteSvg(directory.Path, "board.svg", "<defs><image id='big' href='big.gif' width='9' height='9'/></defs>");
        var output = directory.Combine("flat.svg");

        // Act
        var result = Flatten(input, output);

        // Assert: nothing was decoded (the file has no picture, so a decode would be corrupt-input)
        Assert.Empty(result.Inlined);
        Assert.Equal(["big.gif"], Hrefs(File.ReadAllText(output)));
        var note = Assert.Single(result.Diagnostics);
        Assert.Equal(
            (FolderImageResolver.TooLargeCode, "image 'big.gif' was not drawn: it needs 81000000 pixels but only 64000000 of the budget of 64000000 pixels remain"),
            (note.Code, note.Message));
    }

    /// <summary>
    ///     Test that a WebP file, which CanvasNet cannot draw but the readers of the copy can, is embedded as its own bytes
    ///     with the media type image/webp, without the resolver's note that it cannot draw it, also with the strict policy.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_SelfContainedWebp_EmbeddedAsOriginalBytes()
    {
        // Arrange
        using var directory = new TempDirectory();
        var webp = WebPBytes();
        File.WriteAllBytes(directory.Combine("photo.webp"), webp);
        var input = WriteSvg(directory.Path, "board.svg", "<image href='photo.webp' width='9' height='9'/>");

        // Act
        var result = Flatten(input, directory.Combine("flat.svg"));
        var strict = Flatten(input, directory.Combine("strict.svg"), strict: true);

        // Assert: the bytes are embedded unchanged and nothing is reported
        var inlined = Assert.Single(result.Inlined);
        Assert.Equal(("photo.webp", "webp", "image/webp", 1, webp.LongLength), (inlined.Href, inlined.Format, inlined.MediaType, inlined.Elements, inlined.Bytes));
        Assert.Equal(webp, Decode(Assert.Single(Hrefs(File.ReadAllText(directory.Combine("flat.svg")))), "image/webp"));
        Assert.Empty(result.Diagnostics);
        Assert.Single(strict.Inlined);
        Assert.Empty(strict.Diagnostics);
    }

    /// <summary>
    ///     Test that a WebP file linked by a nested SVG file is embedded in the nested copy, without the note the resolver
    ///     gave while it drew the nested file.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_SelfContainedWebpInNestedSvg_EmbeddedWithoutWarning()
    {
        // Arrange
        using var directory = new TempDirectory();
        var webp = WebPBytes();
        File.WriteAllBytes(directory.Combine("photo.webp"), webp);
        WriteSvg(directory.Path, "panel.svg", "<image href='photo.webp' width='50' height='50'/>");
        var input = WriteSvg(directory.Path, "board.svg", "<image href='panel.svg' width='80' height='80'/>");

        // Act
        var result = Flatten(input, directory.Combine("flat.svg"), strict: true);

        // Assert
        Assert.Equal("panel.svg", Assert.Single(result.Replaced).Href);
        var webpHref = Assert.Single(Hrefs(File.ReadAllText(directory.Combine("flat.svg"))));
        Assert.Equal(webp, Decode(webpHref, "image/webp"));
        Assert.Empty(result.Diagnostics);
    }

    /// <summary>
    ///     Test that a missing WebP file is reported as missing (not as a format that cannot be drawn) and its link stays
    ///     as written.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_SelfContainedMissingWebp_WarnsNotFound()
    {
        // Arrange
        using var directory = new TempDirectory();
        var input = WriteSvg(directory.Path, "board.svg", "<image href='gone.webp' width='9' height='9'/>");
        var output = directory.Combine("flat.svg");

        // Act
        var result = Flatten(input, output);

        // Assert
        var note = Assert.Single(result.Diagnostics);
        Assert.Equal((FolderImageResolver.UnresolvedCode, "image 'gone.webp' was not drawn: the file was not found"), (note.Code, note.Message));
        Assert.Empty(result.Inlined);
        Assert.Equal(["gone.webp"], Hrefs(File.ReadAllText(output)));
    }

    /// <summary>
    ///     Test that a file named .webp whose bytes are not a WebP file is the error corrupt-input naming both files, as
    ///     for the other linked rasters.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_SelfContainedWebpWithWrongSignature_ThrowsCorruptInput()
    {
        // Arrange: a PNG file named .webp
        using var directory = new TempDirectory();
        WritePng(directory.Combine("photo.webp"));
        var input = WriteSvg(directory.Path, "board.svg", "<image href='photo.webp' width='9' height='9'/>");
        var output = directory.Combine("flat.svg");

        // Act
        var ex = Assert.Throws<ViewerException>(() => Flatten(input, output));

        // Assert
        Assert.Equal(ErrorCodes.CorruptInput, ex.Code);
        Assert.StartsWith("'board.svg' embeds 'photo.webp': ", ex.Message, StringComparison.Ordinal);
        Assert.Contains("WebP signature", ex.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(output));
    }

    /// <summary>
    ///     Test that at most 64 different files are embedded: of 65 different PNG files, the last keeps its link with the
    ///     note that more than 64 files are embedded, and with the strict policy it is the error unsupported-feature.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_SelfContainedTooManyFiles_LeavesTheRestWithWarning()
    {
        // Arrange: 65 different tiny PNG files, each linked once from an unused definition, so the drawing shows none of
        // them and the limit met is the embedding's own (the resolver of render has its own limit of 64 images drawn)
        using var directory = new TempDirectory();
        var body = new StringBuilder();
        for (var i = 0; i < 65; i++)
        {
            WritePng(directory.Combine($"p{i}.png"), 1, 1);
            body.Append($"<image id='p{i}' href='p{i}.png' width='1' height='1'/>");
        }

        var input = WriteSvg(directory.Path, "board.svg", $"<defs>{body}</defs>");
        var output = directory.Combine("flat.svg");

        // Act
        var result = Flatten(input, output);
        var ex = Assert.Throws<ViewerException>(() => Flatten(input, directory.Combine("strict.svg"), strict: true));

        // Assert: the first 64 are embedded, the 65th keeps its link with the note of the limit
        Assert.Equal(64, result.Inlined.Count);
        var hrefs = Hrefs(File.ReadAllText(output));
        Assert.All(hrefs.Take(64), href => Assert.StartsWith("data:image/png;base64,", href, StringComparison.Ordinal));
        Assert.Equal("p64.png", hrefs[64]);
        var note = Assert.Single(result.Diagnostics);
        Assert.Equal(FolderImageResolver.UnresolvedCode, note.Code);
        Assert.Equal("image 'p64.png' was not drawn: more than 64 different files are embedded", note.Message);
        Assert.Equal(ErrorCodes.UnsupportedFeature, ex.Code);
        Assert.Contains("'p64.png'", ex.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(directory.Combine("strict.svg")));
    }

    /// <summary>
    ///     Test that a BMP file whose header declares more pixels than the budget of 64,000,000 is not decoded: its link
    ///     stays as written with the warning svg-image-too-large, and with the strict policy it is the error
    ///     unsupported-feature. The drawing does not show the file, so the note is the embedding's own.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_SelfContainedOverPixelBudget_WarnsTooLarge()
    {
        // Arrange: a BMP header of 9000 by 9000 pixels with no pixel data, linked from an unused definition
        using var directory = new TempDirectory();
        File.WriteAllBytes(directory.Combine("big.bmp"), BmpHeader(9000, 9000));
        var input = WriteSvg(directory.Path, "board.svg", "<defs><image id='big' href='big.bmp' width='9' height='9'/></defs>");
        var output = directory.Combine("flat.svg");

        // Act
        var result = Flatten(input, output);
        var ex = Assert.Throws<ViewerException>(() => Flatten(input, directory.Combine("strict.svg"), strict: true));

        // Assert: nothing was decoded (the file has no pixels, so a decode would be corrupt-input)
        Assert.Empty(result.Inlined);
        Assert.Equal(["big.bmp"], Hrefs(File.ReadAllText(output)));
        var note = Assert.Single(result.Diagnostics);
        Assert.Equal((FolderImageResolver.TooLargeCode, "warning"), (note.Code, note.Severity));
        Assert.Equal(
            "image 'big.bmp' was not drawn: it needs 81000000 pixels but only 64000000 of the budget of 64000000 pixels remain",
            note.Message);
        Assert.Equal(ErrorCodes.UnsupportedFeature, ex.Code);
        Assert.Contains("'big.bmp'", ex.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(directory.Combine("strict.svg")));
    }

    /// <summary>
    ///     Test that a chain of SVG files deeper than four levels stops: the file at the fifth level is left as a link
    ///     in the copy of the fourth, with a warning.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_SelfContainedDeepNesting_StopsAtFourLevels()
    {
        // Arrange: board.svg -> l1.svg -> l2.svg -> l3.svg -> l4.svg -> l5.svg
        using var directory = new TempDirectory();
        WriteSvg(directory.Path, "l5.svg", string.Empty);
        for (var level = 4; level >= 1; level--)
        {
            WriteSvg(directory.Path, $"l{level}.svg", $"<image href='l{level + 1}.svg' width='50' height='50'/>");
        }

        var input = WriteSvg(directory.Path, "board.svg", "<image href='l1.svg' width='50' height='50'/>");

        // Act
        var result = Flatten(input, directory.Combine("flat.svg"));

        // Assert
        Assert.Contains(result.Diagnostics, d => d.Code == FolderImageResolver.UnresolvedCode && d.Message.Contains("more than 4 levels deep", StringComparison.Ordinal));
        Assert.Equal("l1.svg", Assert.Single(result.Replaced).Href);
    }

    /// <summary>
    ///     Test that an embedded file is not rebased when the copy goes to another folder, while a link that cannot be
    ///     embedded still is.
    /// </summary>
    [Fact]
    public void SvgFlattener_Execute_SelfContainedOutputInOtherFolder_EmbedsInsteadOfRebasing()
    {
        // Arrange
        using var directory = new TempDirectory();
        WritePng(directory.Combine("logo.png"));
        var input = WriteSvg(directory.Path, "board.svg", "<image href='logo.png' width='9' height='9'/><image href='gone.png' width='9' height='9'/>");
        var output = directory.Combine("out", "flat.svg");

        // Act
        var result = Flatten(input, output);

        // Assert
        Assert.Equal("logo.png", Assert.Single(result.Inlined).Href);
        Assert.Equal(new RebasedLink("gone.png", "../gone.png"), Assert.Single(result.Rebased));
    }
}
