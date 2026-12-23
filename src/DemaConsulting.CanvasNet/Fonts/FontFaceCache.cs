using System.Runtime.CompilerServices;
using DemaConsulting.Fonts;

namespace DemaConsulting.CanvasNet.Fonts;

/// <summary>
///     The bridge from a <see cref="FontFace"/> (the identity and the bytes of a font, from DemaConsulting.Fonts) to the
///     parsed <see cref="TrueTypeFont"/> that every text path of CanvasNet draws with: a thread-safe cache that holds a
///     bounded number of parsed fonts, least recently used first out.
/// </summary>
/// <remarks>
///     <para>
///     <see cref="FontFace"/> is a value-equal key (equal faces have the same index, family, style, and data), so two
///     equal faces share one entry and one parsed font. The cache holds at most <see cref="Capacity"/> faces: a request
///     for a face that is not cached when the cache is full evicts the face that was used least recently, so a source
///     that names many faces (installed system fonts, which the opt-in <c>UseSystemFonts</c> options make reachable, or
///     an untrusted document that names many families) can never grow the cache without bound. An evicted font that a
///     caller still holds stays valid; it is only parsed again if the face is requested again. The default capacity (48)
///     holds the 17 faces of the standard fallback chain and many more.
///     </para>
///     <para>
///     Every member is safe to call concurrently. The cache lock guards only the bookkeeping; the font is parsed outside
///     of it, by one thread per face (the others that ask for the same face wait for that parse), so a slow parse of a
///     large font does not block requests for other faces. A face that fails to parse leaves no entry behind, and
///     every request for it parses it again and fails again. The cache also remembers which face each font it parsed
///     came from (<see cref="TryGetFace"/>), without keeping the font alive.
///     </para>
/// </remarks>
internal sealed class FontFaceCache
{
    /// <summary>
    ///     The number of faces the shared cache holds.
    /// </summary>
    public const int DefaultCapacity = 48;

    /// <summary>
    ///     The reader that parses a face; <see cref="ParseFace"/> in the shared cache, and a counting double in tests.
    /// </summary>
    private readonly Func<FontFace, TrueTypeFont> _parser;

    /// <summary>
    ///     Guards <see cref="_entries"/> and <see cref="_recent"/>.
    /// </summary>
    private readonly object _lock = new();

    /// <summary>
    ///     The cached entries by face (value equality).
    /// </summary>
    private readonly Dictionary<FontFace, LinkedListNode<Entry>> _entries = [];

    /// <summary>
    ///     The entries in order of use; the first is the most recently used.
    /// </summary>
    private readonly LinkedList<Entry> _recent = new();

    /// <summary>
    ///     The face of each parsed font, held weakly so a font that nobody uses is collected with its entry.
    /// </summary>
    private readonly ConditionalWeakTable<TrueTypeFont, FontFace> _faces = new();

    /// <summary>
    ///     Initializes a new instance of the <see cref="FontFaceCache"/> class.
    /// </summary>
    /// <param name="capacity">The number of faces that the cache holds. Must be at least 1.</param>
    /// <param name="parser">The reader that parses a face, which may throw for a face that is not a valid font.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="capacity"/> is less than 1.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="parser"/> is <see langword="null"/>.</exception>
    public FontFaceCache(int capacity, Func<FontFace, TrueTypeFont> parser)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        ArgumentNullException.ThrowIfNull(parser);

        Capacity = capacity;
        _parser = parser;
    }

    /// <summary>
    ///     Gets the process-wide cache that every text path shares.
    /// </summary>
    public static FontFaceCache Shared { get; } = new(DefaultCapacity, ParseFace);

    /// <summary>
    ///     Gets the largest number of faces the cache holds.
    /// </summary>
    public int Capacity { get; }

    /// <summary>
    ///     Gets the number of faces that the cache holds now (a face being parsed counts).
    /// </summary>
    public int Count
    {
        get
        {
            lock (_lock)
            {
                return _entries.Count;
            }
        }
    }

    /// <summary>
    ///     Gets the parsed font of a face, parsing it on the first request.
    /// </summary>
    /// <param name="face">The face. Must not be <see langword="null"/>.</param>
    /// <returns>
    ///     The parsed font; the same instance for every equal face while the face stays cached, which makes
    ///     <see cref="object.ReferenceEquals"/> a valid test for "the same face" between two lookups that are close
    ///     together.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="face"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidDataException">Thrown when the data of the face is not a font this library can read.</exception>
    /// <exception cref="IOException">Thrown when the data of the face cannot be read.</exception>
    public TrueTypeFont Load(FontFace face)
    {
        ArgumentNullException.ThrowIfNull(face);

        var entry = GetOrAddEntry(face);
        var parsed = false;
        try
        {
            var font = entry.Font.Value;
            parsed = true;
            return font;
        }
        finally
        {
            // A failed parse must not stay cached (Lazy keeps the exception): drop this entry, if it is still the
            // one that is cached for the face, so that a later request tries again. The exception itself propagates.
            if (!parsed)
            {
                Remove(face, entry);
            }
        }
    }

    /// <summary>
    ///     Gets the face that a font, which this cache parsed, was parsed from.
    /// </summary>
    /// <param name="font">The font.</param>
    /// <param name="face">The face, when the cache parsed <paramref name="font"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="font"/> came from <see cref="Load"/>.</returns>
    public bool TryGetFace(TrueTypeFont font, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out FontFace? face) =>
        _faces.TryGetValue(font, out face);

    /// <summary>
    ///     Parses a face into a font with the default parser.
    /// </summary>
    /// <param name="face">The face to parse.</param>
    /// <returns>The parsed font.</returns>
    private static TrueTypeFont ParseFace(FontFace face)
    {
        using var stream = face.Open();
        return TrueTypeFont.Load(stream, face.FaceIndex);
    }

    /// <summary>
    ///     Finds or creates the entry of a face, makes it the most recently used, and evicts the least recently used
    ///     entry when the cache is over capacity.
    /// </summary>
    /// <param name="face">The face.</param>
    /// <returns>The entry of the face; its font is not parsed yet when the entry is new.</returns>
    private Entry GetOrAddEntry(FontFace face)
    {
        lock (_lock)
        {
            if (_entries.TryGetValue(face, out var existing))
            {
                _recent.Remove(existing);
                _recent.AddFirst(existing);
                return existing.Value;
            }

            var entry = new Entry(face, new Lazy<TrueTypeFont>(() => Parse(face), LazyThreadSafetyMode.ExecutionAndPublication));
            _entries[face] = _recent.AddFirst(entry);
            while (_entries.Count > Capacity)
            {
                var last = _recent.Last!;
                _recent.RemoveLast();
                _entries.Remove(last.Value.Face);
            }

            return entry;
        }
    }

    /// <summary>
    ///     Parses a face and remembers which face the font came from.
    /// </summary>
    /// <param name="face">The face.</param>
    /// <returns>The parsed font.</returns>
    private TrueTypeFont Parse(FontFace face)
    {
        var font = _parser(face);
        _faces.AddOrUpdate(font, face);
        return font;
    }

    /// <summary>
    ///     Removes the entry of a face when it is still the given entry.
    /// </summary>
    /// <param name="face">The face.</param>
    /// <param name="entry">The entry that failed.</param>
    private void Remove(FontFace face, Entry entry)
    {
        lock (_lock)
        {
            if (_entries.TryGetValue(face, out var node) && ReferenceEquals(node.Value, entry))
            {
                _recent.Remove(node);
                _entries.Remove(face);
            }
        }
    }

    /// <summary>
    ///     One cached face with its lazily parsed font.
    /// </summary>
    /// <param name="Face">The face.</param>
    /// <param name="Font">The font, parsed on first use by one thread.</param>
    private sealed record Entry(FontFace Face, Lazy<TrueTypeFont> Font);
}
