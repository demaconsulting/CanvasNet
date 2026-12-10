### SystemFontCatalog

`SystemFontCatalog` is the second public software unit in the `Fonts` subsystem, added this
phase alongside the unchanged `TrueTypeFont`. It provides directory-scan-only discovery of fonts
installed on the host operating system, best-effort family-name/style matching against that
discovered catalog, and a bundled, always-available Liberation Sans/Serif/Mono last-resort
fallback font shipped as an embedded resource of this assembly.

#### Purpose

`SystemFontCatalog` lets a caller (today, `DemaConsulting.CanvasNet.Pdf`'s `PdfDocument`)
substitute a font it needs to render but does not have embedded font bytes for. It answers three
distinct questions: what fonts does this process consider "installed" (`Fonts`), which one of
those best matches a requested family name and bold/italic/serif/fixed-pitch style
(`FindBestMatch`), and, when nothing on the host machine matches at all, which bundled font
should be used instead (`LoadBundledFallback`). The unit is deliberately format-agnostic: it has
no knowledge of any particular document format's font-naming conventions (for example a PDF
subset tag or a Standard-14 name) - a caller is responsible for reducing a format-specific font
reference to a plain family-name hint and a set of style booleans before calling `FindBestMatch`.

#### Data Model

- **`SystemFontInfo`** - a `readonly record struct` recording one discovered font file's (or,
  for a `.ttc` collection, one discovered face's) identity and metadata: `FamilyName`,
  `SubfamilyName`, `Bold`, `Italic`, `FixedPitch` (all resolved via `TrueTypeFont.GetNameInfo()`
  and the `IsBold`/`IsItalic`/`IsFixedPitch` properties already exposed by the unchanged
  `TrueTypeFont` unit), plus `FilePath` and `FaceIndex` so the exact face can be reloaded later.
  `FamilyName` falls back to the font file's own name (without its extension) when the font has
  no usable `name` table, so every catalog entry always has a non-null, non-empty family name.
- **`Fonts`** - an `IReadOnlyList<SystemFontInfo>` backed by a `Lazy<IReadOnlyList<SystemFontInfo>>`
  built exactly once per process, on first access, using `LazyThreadSafetyMode.ExecutionAndPublication`.
  It is never scanned again: installing or removing a font on the host machine while the
  process is running is not detected.
- **Well-known generic-family lists** - three hand-maintained, priority-ordered `string[]`
  constants (`GenericSansFamilies`, `GenericSerifFamilies`, `GenericMonospaceFamilies`), each
  listing common cross-platform family names (for example `Arial`, `Helvetica`, `Liberation
  Sans`, `DejaVu Sans`, `Nimbus Sans`, `Segoe UI` for the sans-serif bucket) most likely to
  actually be installed on a given operating system, in the order they are tried.
- **`BundledFontCache`** - a `Dictionary<string, TrueTypeFont>` (guarded by a plain
  `private static readonly object` lock, since the core package multi-targets `net8.0` and
  therefore cannot rely on the newer `System.Threading.Lock` type) caching every bundled Liberation
  style loaded so far by its bundled file name (for example `"LiberationSans-Bold.ttf"`), plus
  every bundled Noto substitute font loaded cross-assembly by `DemaConsulting.CanvasNet.Pdf`'s own
  symbolic-font fallback (see `LoadBundledFallbackCore` below) - at most 16 entries are ever
  created (12 Liberation Sans/Serif/Mono style variants plus 4 Noto substitute fonts), each
  created at most once, for the process lifetime.

#### Key Methods

##### Fonts

A property returning `LazyFonts.Value`. Building the catalog scans every well-known font directory for the current
operating system (see Dependencies/Platform Scan Roots below) with `FontDirectoryScanner.Scan` (see
*FontDirectoryScanner Unit Design*, `font-directory-scanner.md`), passing `trustLinkedFiles: true` (a system font
directory commonly holds linked fonts and may itself be a link; linked subdirectories are still never followed) and
generous `FontScanLimits` (100,000 directories, 2,000,000 entries, 50,000 font files, 200,000 faces - the limits only
keep a pathological tree from running without end). The scan is deterministic (alphabetical order, matching a
case-insensitive file system's listing), so which of several equally good faces `FindBestMatch` returns no longer
depends on the order the operating system lists files in. The scanner recursively enumerates `.ttf`/`.otf`/`.ttc`/`.otc`
candidate files (case-insensitive extension match) and reads every face of every candidate through the internal
`SfntHeaderReader`. The reader opens one `FileStream` per file and reads only the headers it needs (the 12-byte offset
table, the table directory, the fixed prefix of `head`/`maxp`, the `name` table, and the leading bytes of `OS/2`/`post`;
for a `.ttc`, the face offset table), never the glyph/outline/metrics data - a cold scan of the host fonts therefore no
longer reads every font file fully. It applies the same structural checks as `SfntContainer.Parse` (every directory
entry within the file; `OTTO` requires `CFF`) plus presence-only checks for `head`/`maxp`/`hhea`/`hmtx` and
`loca`+`glyf` or `CFF`, a non-zero `head.unitsPerEm`, a `maxp` version consistent with the outline flavor, and (for
glyf-flavored faces) a valid `head.indexToLocFormat` (matching `TrueTypeFont.Load`), and delegates to the same
`NameTable`/`StyleTable` parsers `TrueTypeFont` uses, so a valid font yields identical metadata. The `name` table is
read whole, so a face whose `name` table declares more than 1 MiB (the largest among the bundled and the Windows fonts
is about 26 KB) is treated as malformed and skipped: a declared length only has to lie within the file, so without the
cap a crafted (or sparse) font could force a huge allocation. Behavioral difference: a face with valid headers but
corrupt glyph data is now listed (it only fails when actually loaded), and a standalone Type 1 program with a
`.ttf`/`.otf` extension is no longer cataloged. A missing or inaccessible directory, an unparseable candidate file, or a
single corrupt face within an otherwise well-formed `.ttc` is silently skipped (by the scanner, at the narrowest
possible scope; see `font-directory-scanner.md`) rather than aborting the whole scan - an empty result is a valid,
expected outcome (for example on a minimal container image with no fonts installed at all), never an error.

##### FindBestMatch(familyNameHint, bold, italic, serif, fixedPitch)

Implements a two-tier scoring algorithm over `Fonts`:

1. **Tier 1 - exact family match.** Every candidate whose `FamilyName` case-insensitively equals
   `familyNameHint` is considered; among them, the one minimizing the count of mismatched
   bold/italic flags wins (a tie is broken by first-encountered order). If any exact-family
   candidate exists, its best style match is returned immediately - tier 2 is never consulted.
2. **Tier 2 - generic-bucket fallback.** Only when tier 1 finds nothing, the appropriate
   generic-family list is selected (`GenericMonospaceFamilies` when `fixedPitch` is
   `true` - taking priority over `serif` - otherwise `GenericSerifFamilies` when `serif` is
   `true`, otherwise `GenericSansFamilies`), and each name in that list is tried, in order, as an
   exact-family search of its own; the first name in the list that actually has at least one
   candidate in `Fonts` wins (again resolved to its own best style match).

Returns `null` when `Fonts` is empty, or genuinely has no exact family match and no
generic-bucket match either. `FindBestMatch` never itself consults `LoadBundledFallback` -
composing "system match, else bundled fallback" is left to the caller.

##### FindInFamily(faces, family, bold, italic)

The exact-family building block both tiers of `FindBestMatch` are made of, public so that a
caller can ask "is this family available, in the closest style" without the generic-bucket
substitution, and over any list of faces (for example the result of `FontDirectoryScanner.Scan`).
Among the faces whose `FamilyName` case-insensitively equals `family`, the one with the fewest
differing bold/italic flags wins and the first of equally good faces wins a tie; `null` when no
face has the family. Throws `ArgumentNullException` for a `null` list or family (`FindBestMatch`
itself stays tolerant of a `null` hint: it has no exact match and falls through to the generic tier).

##### Load(info)

Loads the font a `SystemFontInfo` describes through `TrueTypeFont.Load(FilePath, FaceIndex)`,
remembering the outcome in a process-lifetime `ConcurrentDictionary` of `Lazy<TrueTypeFont?>`
(`ExecutionAndPublication`) keyed by file path and face index: a face is read at most once however
many threads ask, every caller receives the same immutable instance, and a failure is remembered
too. A file that has vanished, cannot be read, or is damaged (a face the headers-only scan listed
can still fail to load) yields `null` rather than an exception - catching `InvalidDataException`,
`IOException`, `UnauthorizedAccessException`, `ArgumentException`, `NotSupportedException`,
`OverflowException` and `SecurityException`. This replaces the per-consumer font caches that
`PdfDocument`, `PptxDocument`, `VsdxDocument` and `SvgCodec` each kept; every loaded font stays in
memory for the process lifetime, so a consumer uses it for the faces it selects, not to examine a
whole catalog.

##### LoadBundledFallback(serif, fixedPitch, bold, italic)

Derives a bundled file name of the form `"{Family}-{Style}.ttf"` (`Family` one of
`LiberationSans`/`LiberationSerif`/`LiberationMono`, mirroring `FindBestMatch`'s own
`fixedPitch`-over-`serif` priority; `Style` one of `Regular`/`Bold`/`Italic`/`BoldItalic`), then
loads (or returns the process-lifetime-cached) `TrueTypeFont` for that resource via
`Assembly.GetManifestResourceStream("DemaConsulting.CanvasNet.Fonts.BundledFonts.{fileName}")`.
Never consults `Fonts` or the host operating system's installed fonts at all, so it is available
even when the host machine has no fonts installed whatsoever.

##### Internal Test-Support Entry Points

- **`FindBestMatchCore(candidates, ...)`** - the scoring algorithm above, exposed over an
  injectable candidate list so its tier-1/tier-2/no-match correctness can be tested
  deterministically, without depending on what happens to be installed on the machine running
  the tests.
- **`LoadBundledFallbackCore(bundledFileName)`** - the embedded-resource load/cache logic above,
  exposed by explicit bundled file name so a test can exercise the missing-resource defensive
  guard with a deliberately wrong name, and so a test can load every one of the 16 real bundled
  files individually (the 12 Liberation style variants plus the 4 Noto substitute fonts reused
  cross-assembly by `DemaConsulting.CanvasNet.Pdf`).
- **`BuildCatalogFromRoots(roots)`** - the directory-scan/tolerance logic above, exposed over an
  explicit, caller-supplied set of directory roots so the "missing root"/"unparseable file"
  tolerance behavior can be tested against controlled temporary directories, without depending on
  the real host machine's fonts. This entry point is a deliberate addition beyond this phase's
  original plan text (which specified only an internal scoring entry point), added because it is
  necessary to exercise `Fonts`'s own tolerance behavior deterministically.

All three internal entry points are visible to `DemaConsulting.CanvasNet.Tests` through the
`InternalsVisibleTo` attributes of the core project. Those attributes also make them visible to the
other friend assemblies of the core, of which two call `LoadBundledFallbackCore`:
`DemaConsulting.CanvasNet.Pdf` (its Noto substitute fonts) and `DemaConsulting.CanvasNet.MathMl` (the
Noto Sans Math font of its `MathFont` unit); see *Callers*.

#### Error Handling

`SystemFontCatalog`'s public surface never throws for a normal "nothing matched" or "nothing
installed" outcome - `Fonts` returns an empty list, `FindBestMatch` and `FindInFamily` return
`null`, and `Load` reports a missing, unreadable, or damaged font file as `null` (a null
`familyNameHint` to `FindBestMatch` is tolerated and simply has no exact family match). The unit
throws exactly two exception types:

- `ArgumentNullException` from `FindInFamily`, when `faces` or `family` is `null` (a caller
  programming error; an empty `faces` list or an unknown family is not an error and returns
  `null`).
- `InvalidOperationException` from `LoadBundledFallback` (via `LoadBundledFallbackCore`), and only
  when the expected embedded resource is unexpectedly absent -
  a defensive, effectively-unreachable packaging-integrity guard under normal operation, since all
  16 bundled files (the 12 Liberation Sans/Serif/Mono style variants `LoadBundledFallback` itself
  can request, plus the 4 Noto substitute fonts `DemaConsulting.CanvasNet.Pdf` requests
  cross-assembly through the same `LoadBundledFallbackCore` entry point, Noto Sans Math of which
  `DemaConsulting.CanvasNet.MathMl` also requests through it) are guaranteed present at build time as
  embedded resources of this assembly. The callers from other assemblies are therefore Pdf and MathMl.

#### Dependencies

`SystemFontCatalog` depends on `FontDirectoryScanner` (the directory scan behind `Fonts`), on the
internal `SfntHeaderReader` (which the scanner uses for header-only face count and
name/style metadata; it reuses `SfntContainer`'s byte readers and the `NameTable`/`StyleTable`
parsers), on `TrueTypeFont` (`Load(Stream)` for the bundled fallback fonts and `Load(string, int)` for
`Load(SystemFontInfo)`) within the same `Fonts`
subsystem, and on
`System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform` to select this process's
well-known font-directory scan roots:

| Operating System | Scan Roots |
| --- | --- |
| Windows | `Environment.SpecialFolder.Fonts`; `%LOCALAPPDATA%\Microsoft\Windows\Fonts` (per-user), when set |
| macOS | `/System/Library/Fonts`; `/Library/Fonts`; `~/Library/Fonts`, when the user profile path is set |
| Linux (and other) | `/usr/share/fonts`; `/usr/local/share/fonts`; `~/.local/share/fonts`, `~/.fonts`, when set |

No Windows registry access is used anywhere in this unit; discovery is directory-scan-only on
every supported operating system, matching this repository's existing CI OS matrix.
`LoadBundledFallback` additionally depends on this assembly's own embedded `BundledFonts/*.ttf`
resources (see the `Fonts` subsystem's Purpose section and `BundledFonts/README.md` for their
sourcing/licensing provenance).

#### Callers

`SystemFontCatalog` is called by `DemaConsulting.CanvasNet.Pdf`'s `PdfDocument` (`PdfDocument.FontFallback.cs`'s
`ResolveFallbackFont`) when resolving a `/Subtype /TrueType` simple font lacking an embedded `/FontFile2` stream; see
*PdfDocument Unit Design* (`../../canvas-net-pdf/pdf-document.md`). `Load` is also what `PptxDocument` and
`VsdxDocument` (text-font resolution and, for Visio, the per-code-point glyph fallback) and `SvgCodec` (installed-font
lookup, which uses `FindInFamily` to match the family exactly) use to load a matched face. The internal
`LoadBundledFallbackCore` is also called, through friend access, by the `MathFont` unit of
`DemaConsulting.CanvasNet.MathMl`, which takes the shared cached Noto Sans Math as its math font. The unit's public API
is intentionally format-agnostic and generic, so a future non-PDF document-format consumer could call it directly
without any change to this unit.
