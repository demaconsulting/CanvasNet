### DependencyHasher

#### Verification Approach

`DependencyHasher` is verified with unit tests in `DependencyHasherTests.cs` (xUnit). The tests call the internal entry
points `ForPicture` and `ForSvg` directly on real files: each test writes its models, charts, diagrams, drawings, data
files, and pictures to a temporary directory (`TempDirectory`) and passes the collapsed path of the picture
(`FilterPaths.Collapse`) and the file-access policy (`null` for the default mode, or a core `FileAccessPolicy`). Nothing
is stubbed: the walks read the file system, and `FilterPaths` and `PictureAttributes` are the real units. The assertions
read the label of each part (the text before its first line feed), the full bytes of a part where the format matters,
the flag that the drawing links a local file, and the code and exact message of each `ToolException`. The block check
`FindBlockReference` is called with the text of a code block written in the test and needs no file; its result is
compared as a whole `BlockReference`.

#### Test Environment

N/A - standard test environment. The tests only need a writable temporary directory.

#### Acceptance Criteria

- All unit tests pass with zero failures.
- The parts are labeled from the picture's folder, hold the file's bytes after a line feed, and come in the
  documented order, each file once; a missing linked file is a `missing` part.
- The model, chart, diagram, and drawing walks find every documented link form and ignore the documented decoys.
- A drawing is composite only when it links, directly or through a nested drawing, a file only the tool draws, or in a
  restrictive mode a file the mode denies; a chart's picture link is also taken percent-decoded.
- The 64-level and 512-file limits stop the build with `pandoc-filter-error` and the exact messages of the Lua filter.
- In a restrictive mode a file outside the folders, a file behind a link that leads outside them, and under
  `no-symlinks` a file reached through any link are not hashed, an allowed file is hashed exactly as in the default
  mode, and an unreadable document is the `cannot read` error.
- The block check finds the first local file a Vega-Lite or OpenSCAD block names, with its action and line, and none
  for a remote link, a `data:` URI, a comment, an import, unreadable text, or another kind.
- The block check finds exactly what the walks follow, with the action and line of the value or directive that names
  the file.

#### Test Scenarios

**DependencyHasher_ForPicture_ModelIncludes_AreHashedOnceInOrder**: a model `a.scad` that includes `lib/b.scad`, which
uses `../a.scad` back and `c.scad` with spaces inside the brackets, and an include of a missing file in a comment, gives
the labels `a.scad`, `lib/b.scad`, `lib/c.scad` in that order (the cycle ends, the missing file is skipped), and the
first part is exactly `a.scad`, a line feed, and the model's text.

**DependencyHasher_ForPicture_ModelLimits_StopTheBuild**: a chain of 66 models fails with `'<f65.scad path>' is
included more than 64 levels deep`, and a model that includes 512 others fails with `the model and the files it
includes are more than 512 files; the limit is 512, counting the model (every file must be hashed so that a changed one
is drawn again)` and the code `pandoc-filter-error`.

**DependencyHasher_ForPicture_Chart_HashesDataPicturesAndNestedCharts**: a chart with a byte order mark, a data URL with
a backslash (`data\x.csv`), one with a literal `%20`, a remote URL, a `mark` with a `url` naming a nested chart, and a
`url` channel `field` whose inline rows name one picture twice gives `a.vl.json`, `b%20c.csv`, `data/x.csv`,
`img/q.png`, `b.vl.json`, `d.csv`: the data files sorted, the remote URL skipped, the picture once, and the nested chart
with its own data file labeled from its own folder while its link back to the outer chart is not hashed again.

**DependencyHasher_ForPicture_ChartPercentEncodedPicture_ChangesTheKey**: a chart whose image mark links
`pic%20name.png`, with the picture saved as `pic name.png`, gives the labels `a.vl.json`, `pic name.png`, and the key
computed from its parts changes when the picture's content changes.

**DependencyHasher_ForPicture_ChartLimits_StopTheBuild**: a specification nested 66 arrays deep fails with `the chart
specification is nested more than 64 levels deep; every data url must be hashed so that a changed data file is drawn
again`, and one that names 513 existing data files fails with `'many.vl.json' names 513 data files; the limit is 512
(every data file must be hashed so that a changed one is drawn again)`.

**DependencyHasher_ForPicture_Diagram_HashesEveryPictureForm**: a diagram with `img: "p.png"`, `img: 'q%20r.png'`
(percent-decoded to `q r.png`), unquoted `img: s.png , h: 3`, `<img src='t.png'>`, and `<IMG SRC=u.png/>` gives
`flow.mmd` and the five pictures sorted (`u.png/` collapses to `u.png`).

**DependencyHasher_ForPicture_PlantUml_HashesEveryLocalInclude**: a PlantUML diagram that includes `parts/people.iuml`
(which includes `more/extra.iuml`), `"parts/style.iuml"` with `!include_once` (which includes the diagram back), and
`parts/people.iuml` again with `!include_many`, and that names the standard library, a URL, a `[named]` block, a
`file!part`, and a missing file, gives `seq.puml`, `parts/people.iuml`, `parts/more/extra.iuml`, and
`parts/style.iuml` in that order; an SVG drawing that links the diagram is composite and hashes its includes too.

**DependencyHasher_CollectPlantUmlIncludes_KeepsOnlyLocalFiles**: the scanner keeps `a.iuml` (trailing space trimmed),
`b c.iuml` (quotes removed, after a tab), and `C:/d.iuml`, and skips a directive that is not at the start of a line,
`!includeurl`, and `<std>`.

**DependencyHasher_Hash_MathMlPicture_HashesItsContentOnly**: an equation whose text names `other.mml` and `p.png`,
which exist beside it, gives the one part `eq.mml` holding its label and bytes (no name in its text is followed); a
drawing that links the equation is composite and gives `page.svg` and `eq.mml`, nothing else.

**DependencyHasher_ForSvg_Scanner_FindsOnlyRealImageLinks**: in a drawing with an XML declaration, a DOCTYPE whose
internal subset holds an image, an image in a comment, in CDATA, and in a processing instruction, a `>` inside a quoted
attribute, an `l:href` bound to the XLink namespace, an `x:href` bound to another namespace, an entity-encoded href with
surrounding spaces, and a missing diagram with a fragment, only the real links count: the drawing links a local file and
the labels are `drawing.svg`, `missing gone.mmd`, `a&b.png`, `flow.mmd`, `flow2.mmd` (the missing part first, then the
existing files sorted, with no decoy as a missing entry).

**DependencyHasher_ForSvg_LocalLinks_DecideTheCopy**: a drawing that links only a PNG picture links a local file, with
the labels `raster.svg`, `a.png`; a drawing whose links are a data URI, a `#` link, and an `https:` link does not, with
only its own label; a drawing that links an inner drawing that links a Mermaid diagram and the PNG links a local file,
with the labels `outer.svg`, `inner.svg`, `a.png`, `flow.mmd`.

**DependencyHasher_ForSvg_MissingRaster_IsAMissingPart**: a drawing that links the missing `photos/gone.png` links a
local file and has the part `missing photos/gone.png`; once the file is created the part is `photos/gone.png`, so the
key changes and the copy is drawn again.

**DependencyHasher_ForPicture_Roots_SkipFilesOutside**: a model in `docs` that includes `../outside/b.scad` gives only
`a.scad` under the policy `roots` of `docs`, and `a.scad`, `../outside/b.scad` without a policy.

**DependencyHasher_ForPicture_RootsLinkLeadingOutside_IsNotHashed**: a model in `docs` that includes `lib/b.scad`,
where `docs/lib` is a directory link (a symbolic link, or a junction on Windows without the privilege) to a folder
outside `docs`, and `c.scad`, gives `a.scad`, `c.scad` under the policy `roots` of `docs` (the file behind the link is
not read), and `a.scad`, `lib/b.scad`, `c.scad` without a policy. The test is skipped when no directory link can be
created.

**DependencyHasher_ForSvg_NoSymlinksLinkedFile_IsNotHashed**: a drawing in `docs` that links `flow.mmd` and
`alias/inner.mmd`, where `docs/alias` is a directory link to `docs/real`, links a local file and gives `d.svg`,
`missing alias/inner.mmd`, `flow.mmd` under `no-symlinks` and under `roots,no-symlinks` (the linked diagram is not
read), and `d.svg`, `alias/inner.mmd`, `flow.mmd` under `roots` alone (the link stays inside the folder). The test is
skipped when no directory link can be created.

**DependencyHasher_ForSvg_DeniedOrMissingNestedDrawing_LinksLocalFile**: a drawing in `docs` that links a plain
drawing outside `docs` links a local file under the policy `roots` of `docs`, with only its own part (the nested drawing
is not read), and without a policy too, with the nested drawing and its picture hashed; a drawing in `docs` that links a
nested drawing that does not exist links a local file under `roots`, with the part `missing inner.svg`.

**DependencyHasher_ForSvg_NoSymlinksLinkedNestedDrawing_LinksLocalFile**: a drawing that links a plain drawing through
a directory link inside its folder links a local file under `no-symlinks`, with only its own part, and without a policy
too, with the labels `outer.svg`, `alias/inner.svg`, `alias/a.png`. The test is skipped when no directory link can be
created.

**DependencyHasher_ForPicture_RestrictiveMode_HashesAllowedFilesIdentically**: under `roots,no-symlinks` of `docs`, a
model with an include and a chart with a data file and a nested diagram with a picture give the same parts, byte for
byte, as without a policy (the chart's labels `c.vl.json`, `d.csv`, `f.mmd`, `p.png`).

**DependencyHasher_ForPicture_DenyAll_ReadsOnlyTheSource**: under `DenyAll` a model that includes an existing file gives
only the model's part.

**DependencyHasher_ForPicture_MissingDocument_ThrowsCannotRead**: a `pdf` picture whose file does not exist fails with
`cannot read 'gone.pdf'`.

**DependencyHasher_FindBlockReference_VegaLite_FindsLocalDataAndPicturesOnly**: a chart whose data URL is `sales.csv`
gives `reads the data file 'sales.csv'` on line 1; a chart whose image mark links `logo.png` on line 3 gives
`draws the picture 'logo.png'` on line 3; a chart with a byte order mark whose url channel names the field `img`, whose
inline row holds `pics/a%20b.png` on line 2 and whose layer reads `later.csv` on line 5, gives the picture on line 2
(the first in the text). An `https` or `//` data URL, a `data:` URI image, a file name that is only a value or a title,
a JSON string, text that is not JSON, and empty text give none.

**DependencyHasher_FindBlockReference_OpenScad_FindsIncludeAndUseWithLine**: a model that includes `lib/shapes.scad` on
line 2 and uses `more.scad` on line 3 gives `includes 'lib/shapes.scad'` on line 2, and a model that starts with
`use <more.scad>` gives `uses 'more.scad'` on line 1. Directives in a line or block comment, a comparison
`a < b && d > c`, `import("part.stl")`, a syntax error, and empty text give none, and so do a PlantUML block with an
`!include` and a Mermaid block with an `<img>`, whose kinds keep their own behavior.

**DependencyHasher_FindBlockReference_VegaLite_SameTextInEarlierTitle_ReportsLineOfDataUrl**: a chart whose `title`
`sales.csv` on line 2 comes before its data URL `sales.csv` on line 3 gives `reads the data file 'sales.csv'` on line 3.

**DependencyHasher_FindBlockReference_VegaLite_SameTextInEarlierTitle_ReportsLineOfImageMarkUrl**: a chart whose
`title` `logo.png` on line 2 comes before its image mark's link `logo.png` on line 4 gives
`draws the picture 'logo.png'` on line 4.

**DependencyHasher_FindBlockReference_VegaLite_SameNameReadAndDrawn_ReportsActionOfFirstMember**: a chart whose image
mark links `shared.png` on line 2 and whose data URL is `shared.png` on line 3 gives `draws the picture 'shared.png'`
on line 2.

**DependencyHasher_FindBlockReference_OpenScad_SameNameInEarlierCommentAndString_ReportsLineOfDirective**: a model that
names `shapes.scad` in a line comment, a block comment, and a string on lines 1 to 3, then includes it on line 4, gives
`includes 'shapes.scad'` on line 4.
