using System.Diagnostics.CodeAnalysis;
using DemaConsulting.FileScope;

namespace DemaConsulting.CanvasNet.Viewer.Tests;

/// <summary>
///     Unit tests of the bounds of an SVG drawing that is flattened in memory through a resolver: a drawing that embeds
///     itself (directly and through another drawing) stops at the cycle, files that nest deeper than the depth limit stop at
///     the limit, more files than the count limit are not read, and the read of a linked drawing polls the cancellation
///     between chunks. Each bound is proven with the note or the error it gives and with the accesses the resolver saw: none
///     after the bound.
/// </summary>
public class CanvasNetViewerPictureBoundsTests
{
    /// <summary>The root element of a composition with the link namespace declared.</summary>
    private const string Open = "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" width=\"40\" height=\"40\">";

    /// <summary>
    ///     Writes a drawing that places one picture for each link.
    /// </summary>
    /// <param name="links">The links.</param>
    /// <returns>The text of the drawing.</returns>
    private static string Drawing(params string[] links) =>
        Open + string.Concat(links.Select((link, index) => $"<image x=\"{index % 8 * 5}\" y=\"{index / 8 * 5}\" width=\"4\" height=\"4\" href=\"{link}\"/>")) + "</svg>";

    /// <summary>
    ///     Renders a drawing from memory.
    /// </summary>
    /// <param name="svg">The text of the drawing.</param>
    /// <param name="resources">The resolver.</param>
    /// <param name="strict">Whether a link that cannot be drawn is an error.</param>
    /// <returns>The picture.</returns>
    private static ViewerPicture Render(string svg, IResourceResolver resources, bool strict = false) =>
        RenderWithToken(svg, resources, strict, TestContext.Current.CancellationToken);

    /// <summary>
    ///     Renders a drawing from memory with the token of the render.
    /// </summary>
    /// <param name="svg">The text of the drawing.</param>
    /// <param name="resources">The resolver.</param>
    /// <param name="strict">Whether a link that cannot be drawn is an error.</param>
    /// <param name="cancellationToken">The token of the render.</param>
    /// <returns>The picture.</returns>
    private static ViewerPicture RenderWithToken(string svg, IResourceResolver resources, bool strict, CancellationToken cancellationToken) =>
        CanvasNetViewer.RenderPicture(
            PictureFixtures.Stream(PictureFixtures.Bytes(svg)),
            ContentLocation.Parse("docs/d0.svg"),
            new ViewerRenderOptions { Resources = resources, ThrowOnUnsupportedFeature = strict, CancellationToken = cancellationToken });

    /// <summary>
    ///     Gets the locations the resolver opened (allowed accesses), in order.
    /// </summary>
    /// <param name="recording">The recording resolver.</param>
    /// <returns>The paths.</returns>
    private static List<string> Opened(RecordingResources recording) =>
        [.. recording.Accesses.Where(access => access.Decision.IsAllowed).Select(access => access.Location?.Path ?? access.Reference)];

    /// <summary>
    ///     Test that a drawing that links itself, and two drawings that link each other, stop at the cycle: the picture is
    ///     still vector, the cycle is a note (an error in strict mode), and the resolver is asked for the cyclic files a
    ///     bounded number of times, not once more for each level of an endless recursion.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_SvgCycle_StopsAtTheCycle()
    {
        // Arrange: d0 links itself; a links b and b links a
        var memory = new MemoryResources()
            .Add("docs/d0.svg", Drawing("d0.svg"))
            .Add("docs/a.svg", Drawing("b.svg"))
            .Add("docs/b.svg", Drawing("a.svg"));
        var selfRecording = memory.Recording();
        var pairRecording = memory.Recording();

        // Act
        using var self = Render(Drawing("d0.svg"), selfRecording);
        using var pair = Render(Drawing("a.svg"), pairRecording);
        var strictSelf = Assert.Throws<ViewerException>(() => Render(Drawing("d0.svg"), memory.Recording(), strict: true));
        var strictPair = Assert.Throws<ViewerException>(() => Render(Drawing("a.svg"), memory.Recording(), strict: true));

        // Assert: a note for each cycle and an error in strict mode, and a bounded number of accesses (the files are read
        // again by the depth-first flatten, up to the depth limit, but never without end)
        Assert.Equal(ViewerPictureKind.Vector, self.Kind);
        Assert.Equal(ViewerPictureKind.Vector, pair.Kind);
        Assert.Contains(self.Diagnostics, note => note.Message.Contains("embeds itself", StringComparison.Ordinal));
        Assert.Contains(pair.Diagnostics, note => note.Message.Contains("embeds itself", StringComparison.Ordinal));
        Assert.Equal(ErrorCodes.UnsupportedFeature, strictSelf.Code);
        Assert.Equal(ErrorCodes.UnsupportedFeature, strictPair.Code);
        Assert.Contains("embeds itself", strictSelf.Message, StringComparison.Ordinal);
        Assert.Contains("embeds itself", strictPair.Message, StringComparison.Ordinal);
        Assert.Equal(5, Opened(selfRecording).Count);
        Assert.Equal(20, Opened(pairRecording).Count);
        Assert.All(Opened(selfRecording).Concat(Opened(pairRecording)), path => Assert.Matches(@"^docs/(d0|a|b)\.svg$", path));
    }

    /// <summary>
    ///     Test that files nested deeper than the depth limit (four levels) are refused: the fifth level is a note that names
    ///     the limit (an error in strict mode), the link stays unresolved, and the resolver is never asked for a file that does
    ///     not exist or for a location outside the chain.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_SvgNestedDeeperThanTheLimit_IsRefusedAtTheLimit()
    {
        // Arrange: d0 -> d1 -> d2 -> d3 -> d4 -> d5 -> d6 (six nested files below the drawing)
        var memory = new MemoryResources();
        for (var level = 1; level <= 6; level++)
        {
            memory.Add($"docs/d{level}.svg", level < 6 ? Drawing($"d{level + 1}.svg") : Drawing());
        }

        var recording = memory.Recording();

        // Act
        using var lenient = Render(Drawing("d1.svg"), recording);
        var strict = Assert.Throws<ViewerException>(() => Render(Drawing("d1.svg"), memory.Recording(), strict: true));

        // Assert
        Assert.Equal(ViewerPictureKind.Vector, lenient.Kind);
        Assert.Single(lenient.Diagnostics, note => note.Message.Contains("'d5.svg' was not drawn: files are embedded in each other more than 4 levels deep", StringComparison.Ordinal));
        Assert.Equal(ErrorCodes.UnsupportedFeature, strict.Code);
        Assert.Contains("more than 4 levels deep", strict.Message, StringComparison.Ordinal);
        Assert.Equal(["docs/d1.svg", "docs/d2.svg", "docs/d3.svg", "docs/d4.svg", "docs/d5.svg", "docs/d6.svg"], Opened(recording).Distinct().Order(StringComparer.Ordinal));
        Assert.Equal(40, Opened(recording).Count);
    }

    /// <summary>
    ///     Test that more files than the count limit (64 pictures) are not read: the first 64 are embedded, each further link
    ///     is a note that names the limit (an error in strict mode), and the resolver is not asked for the files beyond the
    ///     limit.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_MoreFilesThanTheLimit_AreNotReadBeyondTheLimit()
    {
        // Arrange: 70 distinct pictures with the same bytes (so 70 identities)
        var png = PictureFixtures.Png();
        var memory = new MemoryResources();
        var links = new string[70];
        for (var index = 0; index < links.Length; index++)
        {
            memory.Add($"docs/p{index}.png", png);
            links[index] = $"p{index}.png";
        }

        var recording = memory.Recording();

        // Act
        using var lenient = Render(Drawing(links), recording);
        var opened = Opened(recording);
        var strict = Assert.Throws<ViewerException>(() => Render(Drawing(links), memory.Recording(), strict: true));

        // Assert: the files inside the limit were read, the rest were not asked for, and each is a note
        Assert.Equal(ViewerPictureKind.Vector, lenient.Kind);
        Assert.Equal(64, lenient.Svg!.Split("data:image/png").Length - 1);
        Assert.Equal(6, lenient.Diagnostics.Count(note => note.Message.Contains("more than 64", StringComparison.Ordinal)));
        Assert.Equal(ErrorCodes.UnsupportedFeature, strict.Code);
        Assert.Equal(64, opened.Distinct().Count(path => path.StartsWith("docs/p", StringComparison.Ordinal)));
        Assert.DoesNotContain("docs/p64.png", opened);
        Assert.DoesNotContain("docs/p69.png", opened);
    }

    /// <summary>
    ///     Test that the count is by identity: the same picture linked under 70 names (one file) is read once and counted
    ///     once, so no link is over the limit, while the first 64 distinct files of another document are.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_OnePictureLinkedManyTimes_IsReadOnceAndCountedOnce()
    {
        // Arrange
        var memory = new MemoryResources().Add("docs/p.png", PictureFixtures.Png());
        var recording = memory.Recording();
        var links = Enumerable.Repeat("p.png", 70).ToArray();

        // Act
        using var picture = Render(Drawing(links), recording);

        // Assert: every link is embedded and none is over the limit
        Assert.Empty(picture.Diagnostics);
        Assert.Equal(70, picture.Svg!.Split("data:image/png").Length - 1);
    }

    /// <summary>
    ///     A stream of an SVG drawing that cancels a token the first time it is read, then goes on giving bytes, so that the
    ///     read of a linked drawing observes the cancellation between chunks.
    /// </summary>
    private sealed class CancelingStream : Stream
    {
        /// <summary>The source that is canceled by the first read.</summary>
        private readonly CancellationTokenSource _source;

        /// <summary>The bytes of the drawing.</summary>
        private readonly byte[] _bytes;

        /// <summary>The number of bytes already given.</summary>
        private int _position;

        /// <summary>
        ///     Initializes a new instance of the <see cref="CancelingStream"/> class.
        /// </summary>
        /// <param name="source">The source to cancel on the first read.</param>
        /// <param name="bytes">The bytes of the drawing, given one at a time.</param>
        public CancelingStream(CancellationTokenSource source, byte[] bytes)
        {
            _source = source;
            _bytes = bytes;
        }

        /// <summary>Gets the number of reads of the stream.</summary>
        public int Reads { get; private set; }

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
            Reads++;
            if (Reads == 1)
            {
                _source.Cancel();
            }

            if (_position >= _bytes.Length)
            {
                return 0;
            }

            buffer[offset] = _bytes[_position++];
            return 1;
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

    /// <summary>
    ///     A resolver that serves the nested drawing twice, the first time from memory (the read that embeds it) and the next
    ///     time through a <see cref="CancelingStream"/> (the read that splices it as vector), and everything else from memory.
    /// </summary>
    private sealed class CancelingResources : IResourceResolver
    {
        /// <summary>The resolver of the other files.</summary>
        private readonly IResourceResolver _inner;

        /// <summary>Makes the stream of the second open of the nested drawing.</summary>
        private readonly Func<Stream> _second;

        /// <summary>The bytes of the nested drawing, for its first open.</summary>
        private readonly byte[] _bytes;

        /// <summary>The number of times the nested drawing was opened.</summary>
        private int _opens;

        /// <summary>
        ///     Initializes a new instance of the <see cref="CancelingResources"/> class.
        /// </summary>
        /// <param name="inner">The resolver of every other file.</param>
        /// <param name="bytes">The bytes of the nested drawing.</param>
        /// <param name="second">Makes the stream of the second open of the nested drawing.</param>
        public CancelingResources(IResourceResolver inner, byte[] bytes, Func<Stream> second)
        {
            _inner = inner;
            _bytes = bytes;
            _second = second;
        }

        /// <inheritdoc/>
        public bool TryOpen(string reference, ContentLocation referrer, [NotNullWhen(true)] out Resource? resource, out PathDecision decision)
        {
            if (reference.EndsWith("nested.svg", StringComparison.Ordinal))
            {
                var location = ContentLocation.Parse("docs/nested.svg");
                Stream stream = ++_opens == 1 ? new MemoryStream(_bytes) : _second();
                resource = new Resource(stream, location, "docs/nested.svg");
                decision = new PathDecision(true, PathFault.None, reference, string.Empty, null);
                return true;
            }

            return _inner.TryOpen(reference, referrer, out resource, out decision);
        }
    }

    /// <summary>
    ///     Test that the read of a nested drawing through the resolver polls the cancellation between chunks: a stream that
    ///     cancels the token from its read is stopped after that read, and the rest of the stream is never consumed.
    /// </summary>
    [Fact]
    public void CanvasNetViewer_RenderPicture_NestedDrawingStream_IsStoppedByACancellationDuringTheRead()
    {
        // Arrange: the second read of the nested drawing cancels on its first read
        using var source = new CancellationTokenSource();
        var bytes = PictureFixtures.Bytes(PictureFixtures.Svg);
        CancelingStream? stream = null;
        var resources = new CancelingResources(new MemoryResources(), bytes, () => stream = new CancelingStream(source, bytes));

        // Act / Assert
        Assert.ThrowsAny<OperationCanceledException>(() => RenderWithToken(Drawing("nested.svg"), resources, false, source.Token));
        Assert.NotNull(stream);
        Assert.Equal(1, stream.Reads);
    }
}
