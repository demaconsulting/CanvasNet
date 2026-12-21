### PictureCache

#### Verification Approach

`PictureCache` is verified with xUnit unit tests in `PictureCacheTests.cs`
(`test/DemaConsulting.CanvasNet.Tool.Tests/PandocFilter/`). The tests call the internal static members directly.
The key is checked against golden values computed by the Lua filter's own composition in Pandoc (`pandoc.sha1`
of the fields and parts joined with `\n\0\n`, with `canvasnet.lua 17`), so they prove the C# key is the Lua key; the
test's remarks also record the version 16 keys of the same inputs and that a run of the version 16 Lua filter and of
the `pandoc-filter` command built with the key version set to 16 wrote identical cache names. Nothing is stubbed: the
atomic writes and the commit run against real files in a temporary directory created with the `TempDirectory` helper
of the test project. The text writes go through the OTS library FileScope (`Scope.WriteFile`), whose atomic
replacement is evidenced by the effects on the folder; FileScope has no atomic no-clobber publish, so the commit of
a picture (the rename without overwrite) is the unit's own code and is verified here.

#### Test Environment

N/A - standard test environment.

#### Acceptance Criteria

- All unit tests pass with zero failures.
- The key version is 17 and the keys of fixed inputs equal the golden values of the Lua composition.
- The stems and the names of pictures, copies, markers, code block sources, and partial files of pictures follow the Lua
  filter.
- An atomic write of a text file leaves exactly the finished file, an existing file is kept, a failed write leaves no
  temporary file and no new file, a lost race of a picture commit keeps the other copy, and a failed commit with
  nothing there is a `pandoc-filter-error`.

#### Test Scenarios

**PictureCache_ComputeKey_FixedInputs_GiveTheGoldenKeys**: `KeyVersion` is `17`, and four keys over the identity
`1.0.0\ndefault\n` equal their golden SHA-1 values: a Mermaid picture with one part, a flattened `svg` drawing with a
folder, a `--file-access roots` key, and two parts, an OpenSCAD model with three sorted options and two parts, and a
PDF page with no parts.

**PictureCache_Names_FollowTheLuaFilter**: the stem of `My Chart.vl.json` is `My-Chart`, of `a.b.c.pdf` is `a-b-c`, and
of `café.scad` is `caf--` (one dash per UTF-8 byte); in a cache folder the picture is `flow-k.png`, the flattened copy
`d-k.svg`, the markers `k.unsupported` and `k.plain`, the warnings of a copy `k.warnings`, a partial file matches
`k.<9 digits>.partial.png`, and the source
of a journey code block is `cec4b774cf6e92d591d5001e3909f9dc6ca2cdcc.mmd`, the name the old filter wrote for the same
block (also when the kind `mermaid` is named), while a PlantUML block is
`eccade7d2733145c0211b90c5308527baf6876f0.puml`, the SHA-1 of the prefix that names `plantuml` and its text.

**PictureCache_BlockSourceFile_MathMlBlock_HasMmlExtension**: the source of a MathML block in a cache folder is the
SHA-1 of `canvasnet.lua mathml block\n` and its text with `.mml`, and differs from the name of a Mermaid block of the
same text.

**PictureCache_BlockSourceFile_VegaLiteAndScadBlocks_HaveTheirExtensions**: the source of a Vega-Lite block is the
SHA-1 of `canvasnet.lua vegalite block\n` and its text with `.vl.json`, and the source of an OpenSCAD block the SHA-1 of
`canvasnet.lua scad block\n` and its text with `.scad`; `KindOf` reads each name as its kind.
**PictureCache_WriteTextAtomically_NewAndExisting_WritesOnce**: a new file holds the UTF-8 bytes of `é\n` without a byte
order mark, an existing file keeps its text `kept` instead of `replaced`, and the folder holds only the two files, with
no temporary file left.

**PictureCache_WriteTextAtomically_NewFile_LeavesOnlyTheFile**: a text written two missing folder levels deep creates
the folders (FileScope creates them) and the file is the only entry of its folder, so FileScope's atomic write leaves
no temporary file beside the finished one.

**PictureCache_WriteTextAtomically_WriteFails_RaisesAnErrorAndLeavesNothingBehind**: a file standing where a folder of
the target path must be makes the write fail with `pandoc-filter-error`, the message `could not write <path>` (the
target, not a temporary file: texts have no `.partial` of their own any more), and an inner exception; the folder
still holds only the file in the way, so neither a temporary file nor the target is left. The write is real: there is
no write seam, so a failure is provoked with the file system, as for `ImageWriter`.

**PictureCache_Commit_LostRaceKeepsTheOtherCopy_NothingThereThrows**: when the target was written first by another
build, the commit keeps its content and removes the partial file; when the partial file does not exist and neither does
the target, the commit throws `ToolException` with the code `pandoc-filter-error` and the given message
`could not write x`.

**PictureCache_ReadOnlyCacheFile_IsNeverReplacedAndLeavesNothingBehind**: a text file and a picture of the cache that
are read-only are never replaced: `WriteTextAtomically` over the text keeps it (a file that is there is not written
again), and `Commit` of a partial picture over the read-only picture loses to it, removes the partial file and does not
throw. Both files keep their content, the picture is still read-only, and the folder holds only the two cache files. The
attributes are cleared by the test at the end so the temporary folder can be deleted; no clock is used.

**PictureCache_Commit_LostRaceAndPartialCannotBeRemoved_ThrowsAndNamesThePartial** and
**PictureCache_Delete_FileCannotBeRemoved_ThrowsAndRemovePartialSaysSo**: a partial file that cannot be removed (an
exclusive open handle on Windows, a read-only folder elsewhere; skipped where permissions are not enforced) fails the
commit with `pandoc-filter-error` and `could not remove the temporary file <path>` although the other copy is kept,
`Delete` throws the same error, `RemovePartial` returns the sentence (and `null` for an absent file), and the partial
file is still there for the test to find.
