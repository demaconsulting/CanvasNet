using DemaConsulting.CanvasNet.Fonts;
using DemaConsulting.Fonts;
using DemaConsulting.Fonts.Liberation;

namespace DemaConsulting.CanvasNet.Tests.Fonts;

/// <summary>
///     Unit tests for the internal <see cref="FontFaceCache"/> unit: the bounded, least-recently-used, thread-safe cache
///     of parsed fonts behind <see cref="TrueTypeFont.Load(FontFace)"/>. Every test uses a small instance with a counting
///     parser, so none depends on the shared process-wide cache or on timing.
/// </summary>
public class FontFaceCacheTests
{
    /// <summary>
    ///     Gets the twelve Liberation faces, which are cheap to parse and distinct from each other.
    /// </summary>
    private static FontFace[] Faces { get; } = [.. LiberationFonts.Collection.Faces];

    /// <summary>
    ///     Proves that a capacity below one is rejected.
    /// </summary>
    [Fact]
    public void FontFaceCache_Constructor_CapacityBelowOne_ThrowsArgumentOutOfRangeException()
    {
        // Act / Assert
        Assert.Throws<ArgumentOutOfRangeException>("capacity", () => new FontFaceCache(0, new CountingParser().Parse));
    }

    /// <summary>
    ///     Proves that a null parser is rejected.
    /// </summary>
    [Fact]
    public void FontFaceCache_Constructor_NullParser_ThrowsArgumentNullException()
    {
        // Act / Assert
        Assert.Throws<ArgumentNullException>("parser", () => new FontFaceCache(2, null!));
    }

    /// <summary>
    ///     Proves that a null face is rejected.
    /// </summary>
    [Fact]
    public void FontFaceCache_Load_NullFace_ThrowsArgumentNullException()
    {
        // Arrange
        var cache = new FontFaceCache(2, new CountingParser().Parse);

        // Act / Assert
        Assert.Throws<ArgumentNullException>("face", () => cache.Load(null!));
    }

    /// <summary>
    ///     Proves that the shared cache is the default one: 48 faces, which hold the 17 faces of the standard chain.
    /// </summary>
    [Fact]
    public void FontFaceCache_Shared_HasTheDefaultCapacity()
    {
        // Assert
        Assert.Equal(FontFaceCache.DefaultCapacity, FontFaceCache.Shared.Capacity);
        Assert.Equal(48, FontFaceCache.DefaultCapacity);
        Assert.True(FontChain.Standard.Faces.Count <= FontFaceCache.DefaultCapacity);
    }

    /// <summary>
    ///     Proves that loading more faces than the capacity never makes the cache hold more than its capacity.
    /// </summary>
    [Fact]
    public void FontFaceCache_Load_MoreFacesThanCapacity_NeverExceedsCapacity()
    {
        // Arrange: room for three of the twelve faces
        var parser = new CountingParser();
        var cache = new FontFaceCache(3, parser.Parse);

        // Act / Assert: the count follows the number of faces loaded, up to the capacity, and stays there
        for (var i = 0; i < Faces.Length; i++)
        {
            cache.Load(Faces[i]);
            Assert.Equal(Math.Min(i + 1, 3), cache.Count);
            Assert.True(cache.Count <= cache.Capacity);
        }

        Assert.Equal(Faces.Length, parser.Calls);
    }

    /// <summary>
    ///     Proves that a full cache evicts the least recently used face first, and that a request for a cached face
    ///     makes it the most recently used one.
    /// </summary>
    [Fact]
    public void FontFaceCache_Load_FullCache_EvictsLeastRecentlyUsedFirst()
    {
        // Arrange: a cache of three faces holding A, B, C
        var parser = new CountingParser();
        var cache = new FontFaceCache(3, parser.Parse);
        FontFace a = Faces[0], b = Faces[1], c = Faces[2], d = Faces[3];
        cache.Load(a);
        cache.Load(b);
        cache.Load(c);
        Assert.Equal(3, parser.Calls);

        // Act: use A again (B is now the least recently used), then add D
        cache.Load(a);
        cache.Load(d);

        // Assert: A and C are still cached (no parse); B was evicted and is parsed again
        Assert.Equal(4, parser.Calls);
        cache.Load(a);
        cache.Load(c);
        Assert.Equal(4, parser.Calls);
        cache.Load(b);
        Assert.Equal(5, parser.Calls);
        Assert.Equal(3, cache.Count);
    }

    /// <summary>
    ///     Proves that a font that a caller still holds stays valid after its face is evicted, and that the face is
    ///     parsed again, to a new instance, when it is requested again.
    /// </summary>
    [Fact]
    public void FontFaceCache_Load_EvictedFace_KeepsHeldFontValidAndParsesAgain()
    {
        // Arrange: a cache of one face
        var parser = new CountingParser();
        var cache = new FontFaceCache(1, parser.Parse);
        var held = cache.Load(Faces[0]);

        // Act: another face evicts the first one, which is then requested again
        cache.Load(Faces[1]);
        var again = cache.Load(Faces[0]);

        // Assert
        Assert.NotSame(held, again);
        Assert.Equal(3, parser.Calls);
        Assert.NotEqual(0, held.GetGlyphIndex('A'));
        Assert.Equal(held.GetGlyphIndex('A'), again.GetGlyphIndex('A'));
    }

    /// <summary>
    ///     Proves that equal faces (the same bytes and name read twice, and the Liberation face fetched twice) share one
    ///     entry and one parsed font instance, parsed once, while a face with other data does not.
    /// </summary>
    [Fact]
    public void FontFaceCache_Load_EqualFaces_ShareOneEntryAndOneInstance()
    {
        // Arrange: two equal faces made from the bytes of Liberation Sans Regular, and the package's own face of it
        var parser = new CountingParser();
        var cache = new FontFaceCache(8, parser.Parse);
        var bytes = LiberationFonts.SansRegular.ReadAllBytes();
        var first = FontFace.FromBytes(bytes, "first.ttf");
        var second = FontFace.FromBytes(bytes, "second.ttf");
        Assert.Equal(first, second);
        Assert.NotSame(first, second);

        // Act
        var fromFirst = cache.Load(first);
        var fromSecond = cache.Load(second);
        var fromLiberation = cache.Load(LiberationFonts.SansRegular);
        var fromLiberationAgain = cache.Load(LiberationFonts.Collection.Find(LiberationFonts.SansFamily, bold: false, italic: false)!);

        // Assert: the equal faces share one entry and one font, and so does the package's face (one entry each)
        Assert.Same(fromFirst, fromSecond);
        Assert.Same(fromLiberation, fromLiberationAgain);
        Assert.Equal(2, cache.Count);
        Assert.Equal(2, parser.Calls);
    }

    /// <summary>
    ///     Proves that different faces do not share an entry.
    /// </summary>
    [Fact]
    public void FontFaceCache_Load_DifferentFaces_GiveDifferentFonts()
    {
        // Arrange
        var cache = new FontFaceCache(4, new CountingParser().Parse);

        // Act
        var regular = cache.Load(LiberationFonts.SansRegular);
        var bold = cache.Load(LiberationFonts.SansBold);

        // Assert
        Assert.NotSame(regular, bold);
        Assert.Equal(2, cache.Count);
        Assert.False(regular.IsBold);
        Assert.True(bold.IsBold);
    }

    /// <summary>
    ///     Proves that a parser that throws leaves no entry behind, so that the next request parses the face again.
    /// </summary>
    [Fact]
    public void FontFaceCache_Load_ParserThrows_LeavesNoEntryAndTriesAgain()
    {
        // Arrange: a parser that fails for the first two requests for face 0 and then succeeds
        var failures = 0;
        var cache = new FontFaceCache(4, face =>
        {
            if (face.Equals(Faces[0]) && Interlocked.Increment(ref failures) <= 2)
            {
                throw new InvalidDataException("not a font");
            }

            return new CountingParser().Parse(face);
        });
        cache.Load(Faces[1]);

        // Act / Assert: the failure is reported to the caller and no entry for the face is left (the other face stays)
        Assert.Throws<InvalidDataException>(() => cache.Load(Faces[0]));
        Assert.Equal(1, cache.Count);
        Assert.Throws<InvalidDataException>(() => cache.Load(Faces[0]));
        Assert.Equal(1, cache.Count);

        // Assert: the third request parses the face for real and caches it
        var font = cache.Load(Faces[0]);
        Assert.NotEqual(0, font.GetGlyphIndex('A'));
        Assert.Equal(2, cache.Count);
        Assert.Same(font, cache.Load(Faces[0]));
        Assert.Equal(3, failures);
    }

    /// <summary>
    ///     Proves that a face that no parser can read never takes a slot of the cache.
    /// </summary>
    [Fact]
    public void FontFaceCache_Load_ParserAlwaysThrows_CountStaysZero()
    {
        // Arrange
        var cache = new FontFaceCache(2, _ => throw new InvalidDataException("not a font"));

        // Act / Assert
        foreach (var face in Faces)
        {
            Assert.Throws<InvalidDataException>(() => cache.Load(face));
            Assert.Equal(0, cache.Count);
        }
    }

    /// <summary>
    ///     Proves that the parser is called once per face when many threads ask for the same face at the same time, and
    ///     that every thread gets the same instance.
    /// </summary>
    [Fact]
    public void FontFaceCache_Load_ConcurrentRequestsForOneFace_ParseOnce()
    {
        // Arrange
        const int threadCount = 16;
        var parser = new CountingParser();
        var cache = new FontFaceCache(4, parser.Parse);
        var fonts = new TrueTypeFont[threadCount];

        // Act: all threads start together and ask for the same face
        RunConcurrently(threadCount, index => fonts[index] = cache.Load(Faces[0]));

        // Assert
        Assert.Equal(1, parser.Calls);
        Assert.Equal(1, cache.Count);
        Assert.All(fonts, font => Assert.Same(fonts[0], font));
    }

    /// <summary>
    ///     Proves that the parser is called once per face when many threads ask for several faces at the same time (the
    ///     capacity holds them all, so nothing is evicted).
    /// </summary>
    [Fact]
    public void FontFaceCache_Load_ConcurrentRequestsForSeveralFaces_ParseEachFaceOnce()
    {
        // Arrange: room for all twelve faces
        const int threadCount = 12;
        var parser = new CountingParser();
        var cache = new FontFaceCache(Faces.Length, parser.Parse);
        var fonts = new TrueTypeFont[threadCount, Faces.Length];

        // Act: every thread loads every face, each starting at a different one
        RunConcurrently(threadCount, index =>
        {
            for (var i = 0; i < Faces.Length; i++)
            {
                var faceIndex = (index + i) % Faces.Length;
                fonts[index, faceIndex] = cache.Load(Faces[faceIndex]);
            }
        });

        // Assert: one parse per face, and every thread got the same instance of each face
        Assert.Equal(Faces.Length, parser.Calls);
        Assert.Equal(Faces.Length, cache.Count);
        for (var faceIndex = 0; faceIndex < Faces.Length; faceIndex++)
        {
            for (var index = 1; index < threadCount; index++)
            {
                Assert.Same(fonts[0, faceIndex], fonts[index, faceIndex]);
            }
        }
    }

    /// <summary>
    ///     Proves that concurrent requests for more faces than the capacity never make the cache hold more than its
    ///     capacity, and that every request gets a usable font.
    /// </summary>
    [Fact]
    public void FontFaceCache_Load_ConcurrentRequestsForManyFaces_CountStaysWithinCapacity()
    {
        // Arrange: room for four of the twelve faces
        const int threadCount = 8;
        const int capacity = 4;
        var cache = new FontFaceCache(capacity, new CountingParser().Parse);
        var largestCount = new int[threadCount];
        var glyphs = new int[threadCount];

        // Act: every thread loads all faces several times, each starting at a different one
        RunConcurrently(threadCount, index =>
        {
            for (var round = 0; round < 3; round++)
            {
                for (var i = 0; i < Faces.Length; i++)
                {
                    var font = cache.Load(Faces[(index + i) % Faces.Length]);
                    glyphs[index] += font.GetGlyphIndex('A') == 0 ? 0 : 1;
                    largestCount[index] = Math.Max(largestCount[index], cache.Count);
                }
            }
        });

        // Assert
        Assert.All(largestCount, count => Assert.True(count <= capacity, $"the cache held {count} faces"));
        Assert.True(cache.Count <= capacity);
        Assert.All(glyphs, count => Assert.Equal(3 * Faces.Length, count));
    }

    /// <summary>
    ///     Proves that the face of a font that the cache parsed is reported.
    /// </summary>
    [Fact]
    public void FontFaceCache_TryGetFace_FontParsedByCache_ReturnsItsFace()
    {
        // Arrange
        var cache = new FontFaceCache(4, new CountingParser().Parse);
        var font = cache.Load(LiberationFonts.SerifBoldItalic);

        // Act
        var found = cache.TryGetFace(font, out var face);

        // Assert
        Assert.True(found);
        Assert.Equal(LiberationFonts.SerifBoldItalic, face);
    }

    /// <summary>
    ///     Proves that no face is reported for a font that was loaded elsewhere (a user-supplied font), even when its
    ///     data is the data of a face that the cache holds.
    /// </summary>
    [Fact]
    public void FontFaceCache_TryGetFace_FontLoadedElsewhere_ReturnsFalse()
    {
        // Arrange
        var cache = new FontFaceCache(4, new CountingParser().Parse);
        cache.Load(LiberationFonts.SansRegular);
        using var stream = new MemoryStream(LiberationFonts.SansRegular.ReadAllBytes());
        var elsewhere = TrueTypeFont.Load(stream);

        // Act
        var found = cache.TryGetFace(elsewhere, out var face);

        // Assert
        Assert.False(found);
        Assert.Null(face);
    }

    /// <summary>
    ///     Proves that the face of a font stays known after the face was evicted, for as long as the font is alive.
    /// </summary>
    [Fact]
    public void FontFaceCache_TryGetFace_EvictedFace_StillReportsFaceOfHeldFont()
    {
        // Arrange
        var cache = new FontFaceCache(1, new CountingParser().Parse);
        var held = cache.Load(Faces[0]);
        cache.Load(Faces[1]);

        // Act
        var found = cache.TryGetFace(held, out var face);

        // Assert
        Assert.True(found);
        Assert.Equal(Faces[0], face);
    }

    /// <summary>
    ///     Proves that the cache of the default capacity holds the 17 faces of the standard chain at once.
    /// </summary>
    [Fact]
    public void FontFaceCache_Load_StandardChainFaces_AreAllHeldAtOnce()
    {
        // Arrange
        var parser = new CountingParser();
        var cache = new FontFaceCache(FontFaceCache.DefaultCapacity, parser.Parse);
        var faces = FontChain.Standard.Faces;

        // Act: load every face of the chain twice
        var first = faces.Select(cache.Load).ToArray();
        var second = faces.Select(cache.Load).ToArray();

        // Assert: parsed once each, and nothing evicted
        Assert.Equal(17, faces.Count);
        Assert.Equal(17, parser.Calls);
        Assert.Equal(17, cache.Count);
        for (var i = 0; i < first.Length; i++)
        {
            Assert.Same(first[i], second[i]);
        }
    }

    /// <summary>
    ///     Runs a body on several threads that are all started and released together.
    /// </summary>
    /// <param name="threadCount">The number of threads.</param>
    /// <param name="body">The work of a thread, given its index.</param>
    private static void RunConcurrently(int threadCount, Action<int> body)
    {
        var token = TestContext.Current.CancellationToken;
        using var barrier = new Barrier(threadCount);
        var failures = new Exception?[threadCount];
        var threads = new Thread[threadCount];
        for (var i = 0; i < threadCount; i++)
        {
            var index = i;
            threads[i] = new Thread(() =>
            {
                try
                {
                    barrier.SignalAndWait(token);
                    body(index);
                }
                catch (Exception e)
                {
                    failures[index] = e;
                }
            });
            threads[i].Start();
        }

        foreach (var thread in threads)
        {
            thread.Join();
        }

        Assert.All(failures, failure => Assert.Null(failure));
    }

    /// <summary>
    ///     A parser that reads a face the way the shared cache does and counts its calls.
    /// </summary>
    private sealed class CountingParser
    {
        /// <summary>
        ///     The number of calls so far.
        /// </summary>
        private int _calls;

        /// <summary>
        ///     Gets the number of calls so far.
        /// </summary>
        public int Calls => Volatile.Read(ref _calls);

        /// <summary>
        ///     Parses a face.
        /// </summary>
        /// <param name="face">The face.</param>
        /// <returns>The parsed font.</returns>
        public TrueTypeFont Parse(FontFace face)
        {
            Interlocked.Increment(ref _calls);
            using var stream = face.Open();
            return TrueTypeFont.Load(stream, face.FaceIndex);
        }
    }
}
