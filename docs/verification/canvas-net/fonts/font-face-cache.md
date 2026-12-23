### FontFaceCache Unit Verification Design

This document describes the unit-level verification strategy for the internal `FontFaceCache` class.

#### Verification Approach

`FontFaceCacheTests.cs` uses small `FontFaceCache` instances (capacity 1 to 8, and the default capacity for
the standard chain) with a counting parser that reads a face exactly as the shared cache does, over the
twelve real Liberation faces of `DemaConsulting.Fonts.Liberation` (distinct, cheap to parse, and with a real
glyph for `A`). A test therefore observes the number of parser calls, `Count`, and the identity of the
returned fonts, and never depends on the shared process-wide cache (apart from the one test that reads its
capacity) or on the state other tests leave in it. Equal faces are made with `FontFace.FromBytes` from the
same bytes twice. The concurrency tests start real threads together at a `Barrier` and join them; they use
no sleeps and no timing, only counts and identities that are the same however the threads interleave.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Mocking**: A counting parser (a delegate) and a throwing parser; no other double
- **Isolation**: Every test creates its own cache instance

#### Acceptance Criteria

A unit test run passes when every scenario below passes, and when every named test method listed for each
requirement ID passes across every target framework and every operating system in this repository's CI
matrix.

#### Test Scenarios

##### CanvasNet-Fonts-FontFaceCache-Bounded: The Cache Never Holds More Than Its Capacity

**Tests**: `FontFaceCache_Load_MoreFacesThanCapacity_NeverExceedsCapacity`,
`FontFaceCache_Load_ConcurrentRequestsForManyFaces_CountStaysWithinCapacity`,
`FontFaceCache_Shared_HasTheDefaultCapacity`,
`FontFaceCache_Load_StandardChainFaces_AreAllHeldAtOnce`

Asserts that loading the twelve faces one after the other through a cache of three never makes `Count` pass
three (and that it equals the number of faces loaded until it reaches three); that eight threads loading all
faces three times through a cache of four never observe a `Count` above four and always receive a usable
font; that the shared cache has capacity 48; and that a cache of that capacity holds the 17 faces of the
standard chain at once (each parsed once, the same instance on the second pass).

##### CanvasNet-Fonts-FontFaceCache-LeastRecentlyUsed: The Least Recently Used Face Goes First

**Tests**: `FontFaceCache_Load_FullCache_EvictsLeastRecentlyUsedFirst`,
`FontFaceCache_Load_EvictedFace_KeepsHeldFontValidAndParsesAgain`

Asserts, by counting parser calls, that after loading A, B, C into a cache of three, a request for A and then
for a new face D evicts B (A and C are still cached, B is parsed again); and that with a cache of one the font
of an evicted face that the test still holds keeps working, while a new request for that face parses again
and returns a different instance.

##### CanvasNet-Fonts-FontFaceCache-SharedInstance: Equal Faces Share One Font

**Tests**: `FontFaceCache_Load_EqualFaces_ShareOneEntryAndOneInstance`,
`FontFaceCache_Load_DifferentFaces_GiveDifferentFonts`,
`TrueTypeFont_LoadFontFace_EqualFaces_ReturnSameInstance`

Asserts that two faces made from the same bytes are equal but not the same object, and that loading both gives
the same font instance with one parser call; that the package's own Liberation face (fetched twice, once through
the collection) shares its own entry; and that the Regular and Bold faces give different fonts with the
expected style. The public `TrueTypeFont.Load(FontFace)` returns the same instance for equal faces.

##### CanvasNet-Fonts-FontFaceCache-FailedParseNotCached: A Failed Parse Leaves No Entry

**Tests**: `FontFaceCache_Load_ParserThrows_LeavesNoEntryAndTriesAgain`,
`FontFaceCache_Load_ParserAlwaysThrows_CountStaysZero`

Asserts, with a parser that fails twice for one face and then succeeds, that the `InvalidDataException` reaches
the caller, that `Count` does not include the failed face (an unrelated cached face stays), that the third
request parses for real and is then cached; and that with a parser that always throws, no number of requests
leaves an entry.

##### CanvasNet-Fonts-FontFaceCache-ParseOnce: One Parse Per Face Under Concurrency

**Tests**: `FontFaceCache_Load_ConcurrentRequestsForOneFace_ParseOnce`,
`FontFaceCache_Load_ConcurrentRequestsForSeveralFaces_ParseEachFaceOnce`

Asserts that sixteen threads released together and asking for the same face cause exactly one parser call and
all receive the same instance; and that twelve threads each loading all twelve faces (from different starting
points) through a cache with room for all of them cause exactly one parser call per face and receive the same
instance of each face.

##### CanvasNet-Fonts-FontFaceCache-FaceOfFont: The Face Of A Parsed Font Is Known

**Tests**: `FontFaceCache_TryGetFace_FontParsedByCache_ReturnsItsFace`,
`FontFaceCache_TryGetFace_FontLoadedElsewhere_ReturnsFalse`,
`FontFaceCache_TryGetFace_EvictedFace_StillReportsFaceOfHeldFont`

Asserts that the face of a cache-parsed font is returned; that no face is returned for a font loaded from the
same bytes with `TrueTypeFont.Load(Stream)`; and that the face is still reported for a held font after the
face was evicted.

##### CanvasNet-Fonts-FontFaceCache-ArgumentValidation: Invalid Arguments Are Rejected

**Tests**: `FontFaceCache_Constructor_CapacityBelowOne_ThrowsArgumentOutOfRangeException`,
`FontFaceCache_Constructor_NullParser_ThrowsArgumentNullException`,
`FontFaceCache_Load_NullFace_ThrowsArgumentNullException`

Asserts the exception type and parameter name for a capacity of zero, a `null` parser, and a `null` face.

#### Requirements Coverage

The requirements state the behavior that a user or a sibling package sees (a bound on the number of retained
parsed fonts, the font that is given for equal faces, what happens to a face that cannot be read); the exact
values that the tests above assert are stated here and in the unit design: the shared cache retains at most 48
parsed fonts (`DefaultCapacity`), which holds all 17 faces of the standard chain at once; the face that was used
least recently is given up first; and the reader runs once per face, outside the lock. The seven unit requirements
are verified by the scenarios above; the subsystem requirement
`CanvasNet-Fonts-FaceLoading` is verified through them and through the system-integration test of
`TrueTypeFont.Load(FontFace)`.
