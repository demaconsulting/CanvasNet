### FontFaceCache

`FontFaceCache` is an internal sealed software unit in the `Fonts` subsystem. It is the bridge from
a `FontFace` (the identity and the bytes of a font, from the `DemaConsulting.Fonts` Shared Package)
to the parsed `TrueTypeFont` that every text path of CanvasNet draws with: a thread-safe cache that
holds a bounded number of parsed fonts, least recently used first out. The public
`TrueTypeFont.Load(FontFace)` is a one-line call of the process-wide instance,
`FontFaceCache.Shared`.

#### Purpose

CanvasNet no longer embeds any font; it receives faces from the Fonts packages (and, when a caller
opts in, from installed fonts or additional directories) and must parse each face before it can
measure or draw with it. Parsing a font is not free, and the same face is asked for by many callers
(every text run, every renderer), so the parsed font is kept and shared. The cache must also be
safe against input that names many faces: the opt-in system-font option makes every installed font
reachable, and an untrusted document (the Viewer renders untrusted SVG) can name many families, so
an unbounded cache would let such input grow memory without limit. The unit therefore bounds the
number of faces it holds, and it replaces the several process-wide caches of bundled and installed
fonts that the code had before.

#### Data Model

- **Capacity** - the largest number of faces the cache holds. The shared cache uses
  `DefaultCapacity` (48), which holds the 17 faces of the standard chain and many more.
- **Entries** - a dictionary from `FontFace` to a linked-list node. `FontFace` is a value-equal key
  (equal faces have the same index, family, style, and font data), so two equal faces are one entry.
  Each entry holds its face and a `Lazy<TrueTypeFont>` created with
  `LazyThreadSafetyMode.ExecutionAndPublication`.
- **Recency list** - the linked list orders the entries by use; the first node is the most recently
  used and the last is the next to be evicted.
- **Face table** - a `ConditionalWeakTable<TrueTypeFont, FontFace>` that records which face each
  parsed font came from, without keeping the font alive, so a font that nobody uses is collected.
- **Parser** - the `Func<FontFace, TrueTypeFont>` that reads a face: `ParseFace` (open the face,
  `TrueTypeFont.Load(stream, face.FaceIndex)`) for the shared cache, and a counting double in tests.

#### Key Methods

- **`Load(face)`** - finds or creates the entry of the face under the lock, makes it the most
  recently used, and, when the cache is then over capacity, removes the entries from the end of the
  recency list until it is not; the lock is then released and the font is obtained from the entry's
  `Lazy`, so the parse runs outside the lock, once, by the first thread that asks; the others that
  ask for the same face wait for that parse, and requests for other faces are not blocked by it.
  When the parse throws, the entry is removed if it is still the entry that is cached for the face
  (the `Lazy` would otherwise remember the exception), so no failed entry stays and the next
  request parses again.
- **`TryGetFace(font, out face)`** - the face that the cache parsed the font from; `false` for a font
  that was loaded elsewhere (a user-supplied font, a font embedded in a document). The answer stays
  true after the face was evicted, for as long as the font is alive.
- **`Count`** and **`Capacity`** - the number of faces held now (a face being parsed counts) and the
  bound.
- **`Shared`** - the process-wide instance that `TrueTypeFont.Load(FontFace)` and `FontChain` use.

An evicted font that a caller still holds stays valid; it is only parsed again, to a new instance, if
the face is requested again. Two lookups of equal faces that are close together therefore return the
same instance, which `FontChain.Resolve` relies on to skip the primary font.

#### Error Handling

The constructor throws `ArgumentOutOfRangeException` for a capacity below 1 and
`ArgumentNullException` for a `null` parser. `Load` throws `ArgumentNullException` for a `null`
face, and lets the exceptions of the parser through: `InvalidDataException` when the face's data is
not a font this library can read, `IOException` (and `UnauthorizedAccessException`) when it cannot be
read. No entry is left behind for a face that failed.

#### Dependencies

`TrueTypeFont` (`Load(Stream, int)`) and `DemaConsulting.Fonts.FontFace`; the BCL
(`Dictionary<TKey, TValue>`, `LinkedList<T>`, `Lazy<T>`, `ConditionalWeakTable<TKey, TValue>`).

#### Callers

`TrueTypeFont.Load(FontFace)` and `FontChain` (through `FontFaceCache.Shared`); the unit tests, which
use small instances with a counting parser so that none depends on the shared cache or on timing.

#### Thread Safety

Every member is safe to call concurrently. The lock guards only the dictionary and the recency list;
the parse itself runs outside it. The shared cache is process-wide and bounded.
