### LabelBuilder Unit Verification Design

This document describes the unit-level verification strategy for the `LabelBuilder` unit in the
`DemaConsulting.CanvasNet.Mermaid.Rendering` namespace: the internal `LabelBuilder` class (the entry point and metrics
in `LabelBuilder.cs`, HTML labels in `LabelBuilder.Html.cs`, markdown and plain strings in `LabelBuilder.Markdown.cs`
and `LabelBuilder.MarkdownLexer.cs`, SVG labels in `LabelBuilder.Svg.cs`, and the text utilities in
`LabelBuilder.TextDimensions.cs`) and its records `LabelRequest`, `LabelLayout`, and `TextDimensions`.

#### Verification Approach

The unit is verified at two levels. The vector tests take the label cases of the upstream vectors
`Fixtures/upstream-vectors/shapes.json` (recorded from the pinned Mermaid in headless Chrome with the Liberation
Sans; the fixture is described in the *ShapeLibrary Unit Verification Design*) and assert that every HTML label breaks
into Mermaid's lines with the same line tops and starts (within 0.02 pixel) and every SVG label into lines with the
same text. The other tests are analytic: the markdown and plain-string functions are compared with the HTML and the
lines Mermaid makes of the same text, and the layout rules are checked with numbers derived from the CSS and the font
metrics (a 16 pixel font gives 24 pixel HTML line boxes and SVG baselines 17.6 pixels apart; a lone picture of natural
size 40 by 30 is 80 by 60 pixels); the bold weight an SVG label inherits for the name of a class box is checked by
building the same label with and without it; the run grid of SVG text is checked against Chrome's
`getComputedTextLength` of the reference (`waiting for the bank` at 16 pixels: 140.766 pixels as word runs, 140.75 as
one run); and the background of an SVG label whose own size differs from the one it inherits is checked by building
the same label with the two root sizes and against the label in the inherited size. The text utilities are checked the
same way, with numbers derived from
Mermaid's `utils.ts` and the font metrics and confirmed against the boxes of the reference's `getBBox` (a line of
Liberation Sans at 16 pixels is 17 pixels high; `Async to itself` is 100.258 pixels wide). The builder is created with
the font resolver of the painter (the standard fonts), a
report sink whose warnings are delivered to a list, and, for pictures, a `NodeImages` over a test resolver; no mocking
of the unit's own collaborators is required, and the internal types are reached through the test assembly's
`InternalsVisibleTo` access.

Unit tests reside in `LabelBuilderTests.cs` within the `DemaConsulting.CanvasNet.Mermaid.Tests` project, in the
`Rendering` folder.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Mocking**: A test image resolver that returns pictures of a fixed size for the label picture
- **Fonts**: The Liberation fonts
- **Files**: `Fixtures/upstream-vectors/shapes.json` of the test project (copied to the output folder)
- **Isolation**: Each test creates its own builder and sink; the vectors are read once and not changed

#### Acceptance Criteria

A unit-level test run passes when every scenario below passes without error or exception beyond those explicitly
asserted. A line break, line position, box, run style, decoded text, or report that differs from Mermaid's or from the
hand-derived value constitutes a failure.

#### Unit-Level Test Scenarios

##### CanvasNetMermaid-Rendering-LabelBuilder-HtmlLayout: HTML Labels Lay Out As Mermaid's Labels

**Tests**: `LabelBuilderTests.LabelBuilder_Build_UpstreamVectorHtml_MatchesLines`,
`LabelBuilderTests.LabelBuilder_Build_HtmlLabelWiderThanWrappingWidth_WrapsAtWidth`,
`LabelBuilderTests.LabelBuilder_Build_HtmlLabelWithLongWord_WidensToTheWord`,
`LabelBuilderTests.LabelBuilder_Build_EmptyLabel_HasEmptyBox`,
`LabelBuilderTests.LabelBuilder_ToScene_HtmlLabel_GivesTextLines`

Asserts that every HTML label of the vectors has Mermaid's line tops and starts; that a label wider than the wrapping
width is laid out in a box of exactly 200 pixels, three lines of 24 pixels, each centered; that a word longer than the
wrapping width widens the box to the word and breaks after a hyphen; that an empty label, HTML or SVG, measures an
empty box; and that the lines of an HTML label become scene text on their baselines with the id of their element.

##### CanvasNetMermaid-Rendering-LabelBuilder-SvgLayout: SVG Labels Lay Out As Mermaid's Text Lines

**Tests**: `LabelBuilderTests.LabelBuilder_Build_UpstreamVectorSvg_MatchesLines`,
`LabelBuilderTests.LabelBuilder_Build_SvgLabel_FollowsTspanRules`,
`LabelBuilderTests.LabelBuilder_Build_SvgLabelWithLongWord_SplitsAtCharacters`,
`LabelBuilderTests.LabelBuilder_Build_SvgLabelWithBackground_GrowsTheBox`

Asserts that every SVG label of the vectors breaks into Mermaid's lines with the same text; that the lines of a 16 pixel
SVG label have baselines at 16 and 33.6 pixels, are centered on x 0, and have a box from the rounded ascent to the
rounded descent; that a word wider than the wrapping width is split at characters with every piece kept; and that a
background grows the box by 2 pixels on every side.

##### CanvasNetMermaid-Rendering-LabelBuilder-Markdown: Markdown And Plain Strings Become Mermaid's Text

**Tests**: `LabelBuilderTests.LabelBuilder_MarkdownToHtml_Markdown_GivesMermaidHtml`,
`LabelBuilderTests.LabelBuilder_MarkdownToHtml_NoAutoWrap_UsesNoBreakSpaces`,
`LabelBuilderTests.LabelBuilder_MarkdownToLines_StyledText_GivesStyledWords`,
`LabelBuilderTests.LabelBuilder_NonMarkdownToHtml_PlainText_GivesParagraph`,
`LabelBuilderTests.LabelBuilder_NonMarkdownToLines_TagsAndBreaks_SplitAsMermaid`,
`LabelBuilderTests.LabelBuilder_Dedent_IndentedLines_RemovesCommonIndentation`

Asserts that markdown becomes the HTML Mermaid makes of it, with no-break spaces when it does not wrap automatically;
that markdown becomes lines of styled words for SVG labels (escapes not drawn); that a plain string becomes a paragraph
whose new lines are line breaks (and an empty string nothing) and lines of words with the tags kept as words; and that
the common indentation is removed as `ts-dedent` removes it.

##### CanvasNetMermaid-Rendering-LabelBuilder-HtmlSubset: The HTML Subset Is Styled And The Rest Reported

**Tests**: `LabelBuilderTests.LabelBuilder_Build_StyledElements_StyleTheRuns`,
`LabelBuilderTests.LabelBuilder_Build_UnderlineElements_UnderlineTheRuns`,
`LabelBuilderTests.LabelBuilder_Build_UnsupportedElement_ReportsAndKeepsText`,
`LabelBuilderTests.LabelBuilder_Build_HtmlIcon_IsRemovedSilently`

Asserts that `b`, `i`, and a span with a color and a 20 pixel size style their runs (the line box growing to 30
pixels), that `u` and `ins` underline their runs and no other run, on one line and after wrapping, and keep the
underline in the scene text without a report, that two `s` elements are dropped with their text kept and reported once
as `mermaid-html-tag-ignored` at the label's location, and that an icon name is removed from an HTML label without a
report.

##### CanvasNetMermaid-Rendering-LabelBuilder-Entities: Entities Are Decoded Before Measuring

**Tests**: `LabelBuilderTests.LabelBuilder_DecodeEntities_Placeholders_BecomeReferences`,
`LabelBuilderTests.LabelBuilder_Build_HtmlLabelWithReferences_DecodesThem`

Asserts that Mermaid's entity placeholders become character references, and that the references of an HTML label are
decoded and measured as characters on one line of 24 pixels.

##### CanvasNetMermaid-Rendering-LabelBuilder-MissingGlyphs: Missing Glyphs Are Reported Once

**Tests**: `LabelBuilderTests.LabelBuilder_Build_MissingGlyph_ReportsOnce`,
`LabelBuilderTests.LabelBuilder_Face_NotoSansAndEmoji_UseTheStandardChain`

Asserts that a label with a character from a private use plane, twice, is reported once as
`mermaid-text-missing-glyph`, naming the code point and located at the label's line; and that a family list that names
Noto Sans measures with the real Noto Sans face while an emoji, which the standard chain covers, is not reported.

##### CanvasNetMermaid-Rendering-LabelBuilder-LabelImages: A Lone Label Picture Is Five Font Sizes Wide

**Tests**: `LabelBuilderTests.LabelBuilder_Build_LoneImage_IsFiveEmWide`

Asserts that a picture alone in an HTML label at a 16 pixel configured font size, with a natural size of 40 by 30, is
80 by 60 pixels, is the label's box, and is part of the label's scene with its link.

##### CanvasNetMermaid-Rendering-LabelBuilder-TextDimensions: Texts Measure As The Browser's SVG Text

**Tests**: `LabelBuilderTests.LabelBuilder_ParseFontSize_Number_IsPixels`,
`LabelBuilderTests.LabelBuilder_ParseFontSize_Text_FollowsParseInt`,
`LabelBuilderTests.LabelBuilder_FontPixels_CssSize_GivesBrowserPixels`,
`LabelBuilderTests.LabelBuilder_SplitBreaks_SplitsAtBreakTags`,
`LabelBuilderTests.LabelBuilder_CalculateTextDimensions_OneLine_IsRoundedSvgBox`,
`LabelBuilderTests.LabelBuilder_SvgLineExtent_GlyphBoxesAtTheEnds_GrowTheAdvance`,
`LabelBuilderTests.LabelBuilder_XHeight_IsTheTopOfTheX`,
`LabelBuilderTests.LabelBuilder_CalculateTextDimensions_Lines_WidestAndSummed`,
`LabelBuilderTests.LabelBuilder_CalculateTextDimensions_ZeroSizeAndMeter_FailAndCharge`

Asserts that `parseFontSize` of a number is pixels (`16px`, `14.5px`) and of a string is its `parseInt` value with the
string as the CSS size (`px` added to `16` and `-3` alone; `1.5em`, `14.5`, and `12` after a space kept; nothing for
`abc`) (two theories); that the browser draws the inline size of an SVG text `16px` at 16 pixels, `1.5em` at 24, `12pt`
at 16, the unitless `14.5`, `18`, `+18` with spaces around it, `.5`, `1e1`, and `0` at those pixels, and `18.`, `-3`,
`abc`, and no size at the inherited 16 (a theory); that `splitBreaks` splits at `<br>` in any case with spaces and a
slash, keeps empty lines, and leaves the malformed `<br/ >` in the text (a theory); that one line measures as its SVG
label box rounded to whole pixels and 17 high (14 ascent and 3 descent at 16 pixels), and an empty text as nothing; that
the box of `Async to itself` reaches 1 pixel left of its start and is 100.258 pixels wide, and that of `Dock` 1 pixel
past its advance, as the reference's `getBBox` gives them; that the x-height is Liberation Sans's 1082 units of 2048 and
zero for a size of zero; that a text of three lines (one empty) is as wide as its widest line and 51 high, and that bold
is wider; and that a font size of zero fails with `mermaid-render-failed` while measuring charges 8 units to the meter.

##### CanvasNetMermaid-Rendering-LabelBuilder-WrapLabel: Texts Wrap As Mermaid's WrapLabel

**Tests**: `LabelBuilderTests.LabelBuilder_WrapLabel_Words_BreakBeforeWidth`,
`LabelBuilderTests.LabelBuilder_WrapLabel_LongWord_Hyphenated`,
`LabelBuilderTests.LabelBuilder_BreakString_SurrogatePairs_KeptWhole`,
`LabelBuilderTests.LabelBuilder_WrapLabel_LineBreakRegexState_FollowsMermaid`,
`LabelBuilderTests.LabelBuilder_CalculateTextDimensions_FirstMeasurement_ResetsLineBreakSearch`,
`LabelBuilderTests.LabelBuilder_WrapLabel_LongWord_StopsAtWorkLimit`

Asserts that a label that fits is kept, that `abc  abc abc abc` wraps into two lines of two words at a width that holds
two words but not three (joined with `<br/>`, or with a given separator), and that an empty label stays empty; that a
word wider than the width is hyphenated where a line reaches it (`mmmm-`, `mmmm-`, `mm`), alone or after a word, with
`breakString` giving the hyphenated lines and the rest; that hyphenation splits at code points, never inside a
surrogate pair; that after a label with a break the next label is tested from where that break ended, so its earlier
break is missed and it is wrapped, that the miss resets the search, that a wrapped label is memoized, and that a fresh
builder finds the break; that the first measurement of a text resets the search while a repeated measurement does not;
and that hyphenating a word of 1,000 characters under a work limit of 10,000 fails with
`mermaid-limit-exceeded` at the meter's location.

##### CanvasNetMermaid-Rendering-LabelBuilder-InheritedWeight: An SVG Label Inherits The Weight When Asked, And The Weight Selects The Face

**Tests**: `LabelBuilderTests.LabelBuilder_Build_SvgInheritsWeight_DrawsTheLabelBold`,
`LabelBuilderTests.LabelBuilder_Build_SvgInheritsWeight_TakesTheWeightOfTheFont`,
`LabelBuilderTests.LabelBuilder_Face_MontserratWeight_ResolvesTheFaceOfTheWeight`,
`LabelBuilderTests.LabelBuilder_Build_HtmlWeights_MeasureTheFaceOfTheWeight`

Builds the SVG label `Name` in a bold font, not centered, once with `SvgInheritsWeight` (as a class box draws its name)
and once without, and asserts that the run of the first is bold and that of the second is not (only strong markdown is
bold there), that the bold line is wider than the regular one, and that the line starts at x = 0. The same label in a
Montserrat font of weight 300 has, with `SvgInheritsWeight`, the weight 300 measured with the Light face (the advance
equals the core text renderer's with that face), without it 400, and a strong word 700. `Face_MontserratWeight` asserts
that the weights 100 to 900 resolve to the Light (up to 300), Regular (400 and 500), Bold (600 and 700), and ExtraBold
(800 and 900) face (the same cached font), that the bold-flag overload is the weights 700 and 400, and that the `Bold`
property is a weight of 600 or more. `Html_Weights` asserts, for the word `Hamburg` at 20 pixels, that a span of
`font-weight:300` and `800` has the weight and the measured width of the Light and ExtraBold faces (computed with the
core text renderer), that `<b>` is 700 and `<b><strong>` is 900, that `<b>` in a label of weight 300 is 400, that
`bolder` of 700 is 900, `lighter` of 700 is 400, `lighter` of 400 is 100, and `lighter` inside `<b>` is 400, and that
the four faces have four different widths, so the equalities prove the face.

##### CanvasNetMermaid-Rendering-LabelBuilder-SvgRunGrid: SVG Text Runs Advance On The Browser's Grid

**Tests**: `LabelBuilderTests.LabelBuilder_SvgRunAdvance_RoundsUpToTheLayoutUnit`

Asserts that a run advance of 3187.5 / 64 pixels is rounded up to 3188 / 64 and that an advance on the grid (1.5
pixels) stays; builds the SVG label `waiting for the bank` (markdown, not wrapped, not centered) at 16 pixels, whose
words are runs of their own, and asserts that it is 140.766 pixels wide (140.765625 to three decimals), while the same
text measured as one run by `SvgLineExtent` has a glyph box 140.75 pixels wide, the widths of the reference.

##### CanvasNetMermaid-Rendering-LabelBuilder-SvgBackgroundSize: An SVG Background Is Measured In The Inherited Size

**Tests**: `LabelBuilderTests.LabelBuilder_Build_SvgBackgroundInAnInheritedSize_IsMeasuredInThatSize`

Builds the SVG label `has` in a 14 pixel font with a background, centered, three times: with a root font size of 16
(the inherited size differs), with a root font size of 14, and in a 16 pixel font with a root font size of 16. Asserts
that the first is drawn in its own size (its line has the 14 pixel font and the same box as the second's), that the
second's box is its text box grown by 2 pixels on every side, that the first's box has the width and height of the
third's (the background measured in the inherited 16 pixels, to the ninth decimal), and that it is taller than the
second's.

##### CanvasNetMermaid-Rendering-LabelBuilder-FontAwesome: Font Awesome Icons Are Found As Mermaid Finds Them

**Tests**: `LabelBuilderTests.LabelBuilder_ContainsFontAwesome_Label_FindsIcons`

Asserts (a theory with eight cases) that `fa:fa-car Car`, `fab:fa-github`, and `see fas:fa-x-y here` hold a Font
Awesome icon, and that `fa:fa-` (no icon name), `fax:fa-car` (an unknown prefix), `fa:car` (no `fa-`), a plain text,
and no text do not, as Mermaid's expression decides; the flowchart and the mindmap report an icon with this one test.
