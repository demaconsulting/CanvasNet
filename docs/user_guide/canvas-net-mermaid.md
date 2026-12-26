# CanvasNet Mermaid Package

## API Reference

### MermaidDocument

`MermaidDocument` (namespace `DemaConsulting.CanvasNet.Mermaid`) is distributed via the separate
`DemaConsulting.CanvasNet.Mermaid` NuGet package, whose dependencies are the core `DemaConsulting.CanvasNet` package,
the shared graph layout `DemaConsulting.CanvasNet.Layout` (installed with it; it has no public API), and the
`DemaConsulting.CanvasNet.Svg` package (the SVG document model of the SVG export; installed with it) - see the
Installation section of the project README. It reads diagrams written in the Mermaid v11 text
language and draws them as **static pictures** with Mermaid's own layout: a flowchart, a class diagram, a state
diagram, and an entity relationship diagram are laid out by a port of the dagre layout that Mermaid uses, a sequence
diagram by a port of Mermaid's sequence renderer, a pie chart and a gantt chart by ports of Mermaid's pie and gantt
renderers, a mindmap by a port of Mermaid's mindmap renderer and of the cose-bilkent layout it uses, and a packet
diagram and a git graph by ports of Mermaid's packet and git graph renderers, so the nodes, edges, classes, states,
entities, participants, messages, slices, tasks, blocks, commits, and labels land where Mermaid 11 puts them.
This version draws **flowcharts** (the `flowchart` and `graph` keywords), **sequence diagrams** (the `sequenceDiagram`
keyword), **class diagrams** (the `classDiagram` keyword), **state diagrams** (the `stateDiagram-v2` and `stateDiagram`
keywords), **entity relationship diagrams** (the `erDiagram` keyword), **pie charts** (the `pie` keyword), **gantt
charts** (the `gantt` keyword), **mindmaps** (the `mindmap` keyword), **packet diagrams** (the `packet` and
`packet-beta` keywords), and **git graphs** (the `gitGraph` keyword). Every other diagram type that Mermaid knows is
recognized and reported, never drawn wrongly. The
package is derived with attribution from the Mermaid project and the libraries it uses,
and it is **not affiliated with or endorsed by** the Mermaid project (see *Mermaid Third-Party Attribution*). A document
is **immutable and thread-safe**: it is read and validated once and can then be measured and rendered any number of
times, from several threads at once, each call giving the same result for the same options.

```csharp
public sealed partial class MermaidDocument
{
    public static MermaidDocument Parse(string text, MermaidOpenOptions? options = null);
    public static MermaidDocument Open(string path, MermaidOpenOptions? options = null);
    public static MermaidDocument Open(Stream stream, MermaidOpenOptions? options = null);

    public string? SourceName { get; }
    public string DiagramType { get; }      // "flowchart" (also graph), "sequence", "pie", "packet", "gitGraph", ...
    public bool IsSupported { get; }        // true when this version draws the type
    public string? Title { get; }           // the title statement, else the frontmatter title
    public string? AccTitle { get; }        // accTitle, metadata only
    public string? Direction { get; }       // TB, TD, BT, LR, or RL; null for a sequence, chart, or mindmap
    public int NodeCount { get; }           // participants, classes, states, entities, slices, tasks, blocks, or commits
    public int EdgeCount { get; }           // the messages, relations, transitions, relationships, or parent links
    public int SubgraphCount { get; }       // the boxes, namespaces, composite states, subgraphs, or gantt sections

    public MermaidSize Measure(
        MermaidRenderOptions? options = null,
        CancellationToken cancellationToken = default);

    public Surface Render(
        MermaidRenderOptions? options = null,
        CancellationToken cancellationToken = default);

    public Surface Render(
        int width,
        int height,
        MermaidRenderOptions? options = null,
        CancellationToken cancellationToken = default);
}
```

- `Parse` and the two `Open` overloads read the text as Mermaid reads it: the YAML frontmatter, the `%%{init: ...}%%`
  directives, and the `%%` comments are taken out, the diagram type is detected with Mermaid's own detectors, and a
  supported diagram is parsed with a port of its grammar. A file or stream is read as strict UTF-8 (a byte order mark
  is removed, invalid UTF-8 is rejected). Reading fails fast with a located `MermaidSyntaxException` and never opens
  another file or uses the network. `Open(Stream)` reads from the current position and leaves the stream open.
- The descriptive properties come from the text only. For a sequence diagram, `NodeCount` is the number of
  participants, `EdgeCount` the number of messages, and `SubgraphCount` the number of boxes. For a class diagram,
  `NodeCount` is the number of classes (notes and lollipop interfaces are not counted), `EdgeCount` the number of
  relations (the links of notes are not counted), `SubgraphCount` the number of namespaces drawn (with
  `class.hierarchicalNamespaces: false` in the text, only the declared ones), and `Direction` the
  `direction` statement, else `TB`. For a state diagram, `NodeCount` is the number of states (the start, end, fork,
  join, and choice states included; notes are not counted), `EdgeCount` the number of transitions (the links of notes
  are not counted), and `SubgraphCount` the number of composite states (their concurrent regions are not counted). For
  an entity relationship diagram, `NodeCount` is the number of entities drawn, `EdgeCount` the number of
  relationships, and `SubgraphCount` the number of subgraphs. For both, `Direction` is the direction the diagram is
  laid out in: the last top-level `direction` statement, else `TB`. For a pie chart, `NodeCount` is the number of
  slices (the legend entries, a label seen before not counted), and `EdgeCount` and `SubgraphCount` are zero. For a
  gantt chart, `NodeCount` is the number of tasks (vertical markers included), `SubgraphCount` the number of sections
  drawn (a section without tasks is not drawn), and `EdgeCount` is zero. For a mindmap, `NodeCount` is the number of
  nodes, `EdgeCount` one fewer (zero for a mindmap without nodes), and `SubgraphCount` zero. For a packet diagram,
  `NodeCount` is the number of blocks as written (a block split across two rows counts once), and `EdgeCount` and
  `SubgraphCount` are zero. A pie chart, a gantt chart, a mindmap, or a packet diagram has no `Direction`. For a git
  graph, `NodeCount` is the number of commits (merges and cherry-picks included), `EdgeCount` the number of links from a
  commit to its parents, `SubgraphCount` zero, and `Direction` the direction of the header (`LR`, `TB`, or `BT`; `LR`
  when the header has none). For a type that is not drawn, `IsSupported` is `false`, the counts are zero, and
  `Direction` and `AccTitle` are `null`.
- `Measure` lays the diagram out and returns the size that `Render` produces for the same options, without drawing. It
  delivers the same reports as `Render`.
- `Render()` draws the diagram onto a new `Surface` at its **natural size** (the view box of Mermaid's SVG, rounded up
  to whole pixels as `mmdc` does) multiplied by `MermaidRenderOptions.Scale`. The diagram is drawn sharply at the final
  size, not enlarged afterwards. The caller owns, and must dispose, the returned surface.
- `Render(width, height)` draws onto a surface of exactly that size: the diagram is scaled uniformly to fit and
  centered, and the margins take the background. `Scale` is not used.
- A known type that this version does not draw (`journey`, `timeline`, ...) opens without error.
  Measuring or rendering it reports the unsupported feature `mermaid-diagram-unsupported` and gives an empty,
  transparent picture of 16 by 16 pixels (twice Mermaid's diagram padding), or throws in strict mode.

**Exceptions** (`Measure` and both `Render` overloads):

- `ArgumentOutOfRangeException`: the explicit size or the scaled natural size is outside 1 to `Surface.MaxDimension`
  (8192) on a side. A diagram larger than that needs a smaller `Scale` or the sized overload.
- `MermaidRenderException`: a limit of `MermaidLimits` was met while the diagram was laid out or painted
  (`mermaid-limit-exceeded`), or the diagram cannot be laid out (`mermaid-render-failed`, for example a subgraph that
  contains itself, an empty sequence block, two composite states that contain each other, or a gantt task whose date
  is invalid or whose `after` and `until` references go in a circle). An unexpected internal
  error of the layout is reported the same way (`mermaid-render-failed` at the diagram keyword, with the original
  exception as the inner exception); an exception of your image resolver reaches you unchanged.
- `MermaidUnsupportedFeatureException`: the first unsupported feature when `ThrowOnUnsupportedFeature` is set.
- `OperationCanceledException`: the token was canceled before or during the work.

`Parse` and `Open` throw `MermaidSyntaxException` (a `FormatException`) for text that is not a Mermaid diagram, invalid
frontmatter or shape data, a grammar error, or a structural limit (`MaxEdges`, `MaxNodes`, `MaxNestingDepth`,
`MaxLabelLength`, `MaxYamlDepth`), and `InvalidDataException` for text longer than `MaxTextSize`.

Every exception and report carries a stable **code** (the constants of `MermaidDiagnosticCodes`), a **location**, and,
where one helps, a **hint**. A `MermaidLocation` is the `File` (the source name), and the one-based `Line` and `Column`
in the original text, frontmatter and directive lines included, so an editor can go straight to the character.
`ToString()` gives `file:line:column`. A syntax error also lists the `Expected` tokens, as Mermaid's parser does:

```text
bad.mmd:2:9: mermaid-syntax-error: expected 'SQE', 'DOUBLECIRCLEEND', 'PE', ... or 'TAGSTART', found 'SQS' ('[')
Hint: close the label with the bracket that matches its opening bracket, or quote text that contains brackets:
A["a [b] c"]
```

### MermaidOpenOptions and MermaidRenderOptions

Both classes are immutable; every property is init-only and validated when it is set, so one instance can be shared
between threads and calls.

The `MermaidOpenOptions` properties:

- **`SourceName`** (default `null` (the path for `Open(string)`)): The name shown in locations and messages.
- **`Limits`** (default `null` (`MermaidLimits.Default`)): The limits checked while the text is read.

The `MermaidRenderOptions` properties:

- **`Scale`** (default 1): The factor by which the natural size is multiplied, text included; finite, greater than zero.
- **`Background`** (default `null`): The color under the diagram; `null` is transparent, as Mermaid's SVG is.
- **`Now`** (default `null`): The time a gantt chart takes as now (its UTC date and time), for the today line and the
  dates that need today; `null` draws no today line and takes 1970-01-01 as today (see *Fonts, Determinism, and Known
  Differences*).
- **`Config`** (default `null`): A Mermaid site configuration as JSON object text, like the argument of
  `mermaid.initialize` or the file of `mmdc -c`.
- **`Theme`** (default `null` (`default`)): The site theme, one of `MermaidRenderOptions.ThemeNames` (`default`, `base`,
  `dark`, `forest`, `neutral`), like `mmdc -t`.
- **`ImageResolver`** (default `null`): A core `IImageResolver` that loads the pictures of the nodes (see *Pictures in
  Nodes*); `null` draws none.
- **`Limits`** (default `MermaidLimits.Default`): The resource limits of the call.
- **`WarningHandler`** (default `null`): Receives each `MermaidDiagnostic` (a warning); `null` drops them.
- **`UnsupportedFeatureHandler`** (default `null`): Receives each `MermaidUnsupportedFeature`; `null` drops them.
- **`ThrowOnUnsupportedFeature`** (default `false`): Turns the first unsupported feature into a
  `MermaidUnsupportedFeatureException` (strict mode).
- **`PositionHandler`** (default `null`): Receives each feature of the diagram as a core `ImagePosition` (kind, id, box,
  and attach pixel in the returned surface) before it is painted; `null` reports none (see *Mermaid Feature Positions*).
- **`PositionKindFilter`** (default `null`): Says which position kinds `PositionHandler` wants; a kind it rejects is not
  built at all. `null` wants every kind.

Reports are delivered once, in the order they were found, on the calling thread, after the work and before the method
returns or throws. A warning that is reported several times at the same place is delivered once.

### MermaidLimits

Mermaid text is untrusted input, so every resource a call can use is limited, and exceeding a limit fails closed with a
message that names the property. The limits bound the work, not the clock: the cancellation token is the only
wall-clock bound.

The limits, with their defaults, what they bound, and what is thrown when one is exceeded:

- **`MaxTextSize`** (default 50,000): The diagram text without frontmatter, directives, and comments (Mermaid's
  `maxTextSize`); the whole text may be four times as long.
  - When it is exceeded: `InvalidDataException`.
- **`MaxEdges`** (default 500): The links of a flowchart (Mermaid's `maxEdges`, which Mermaid checks for a flowchart
  only), the relations of a class diagram, the transitions of a state diagram, or the relationships of an entity
  relationship diagram.
  - When it is exceeded: `MermaidSyntaxException`.
- **`MaxNodes`** (default 2,000): The nodes, subgraphs included, the participants and boxes of a sequence diagram, the
  classes, notes, lollipop interfaces, and namespaces (implicit dotted parents included) of a class diagram, the states,
  composite states, concurrent regions, notes, and note groups of a state diagram, the entities (those named after a
  subgraph included) and subgraphs of an entity relationship diagram, the slices of a pie chart (every slice statement),
  the task and section statements of a gantt chart, the block statements of a packet diagram and, when it is drawn, the
  parts its rows split them into, or the main branch, the branches, and the commits of a git graph.
  - When it is exceeded: `MermaidSyntaxException` (`MermaidRenderException` for the parts of a packet diagram).
- **`MaxLabelLength`** (default 4,096): One label or member, in UTF-16 characters (a sequence participant's metadata
  type and alias once converted to text, a class label with its generic type, the dotted name of a nested class
  namespace, the CSS classes and styles a class, a state, an entity, or a style class collects, joined, the descriptions
  of a state joined with line breaks, the legend text of a pie slice with its value, every text of a gantt chart, every
  label, title, and accessibility text of a packet diagram, and every text of a git graph, with the messages and tags
  that Mermaid composes for its merges and cherry-picks, included; an axis label of a gantt chart, which is only known
  when it is laid out, is checked then).
  - When it is exceeded: `MermaidSyntaxException` (`MermaidRenderException` for a gantt axis label).
- **`MaxNestingDepth`** (default 32): Subgraphs inside subgraphs, namespaces inside namespaces (each dotted part of a
  namespace name, such as `a.b.c`, counts as a level), composite states inside composite states (a concurrent region
  counts as a level too), subgraphs of an entity relationship diagram, or the blocks and boxes of a sequence diagram (at
  most 256).
  - When it is exceeded: `MermaidSyntaxException` (`MermaidRenderException` for flowchart subgraphs, namespaces,
    composite states, or entity relationship subgraphs nested through their names, found when laid out).
- **`MaxYamlDepth`** (default 32): Nested YAML collections of the frontmatter and the shape data (at most 256).
  - When it is exceeded: `MermaidSyntaxException`.
- **`MaxLayoutWork`** (default 50,000,000): The metered steps of the layout (ranking, ordering, positioning; the text
  measurement of a class box; the text measurement and placement of a sequence diagram and a pie chart; the date passes,
  the days of the excluded-day loops, and the ticks of a gantt chart; the blocks, the parts of the rows, and the texts
  of a packet diagram; the branches, the commits of both passes, the arrows with their search for a free lane, and the
  texts of a git graph).
  - When it is exceeded: `MermaidRenderException`.
- **`MaxImages`** (default 256): The calls of the resolver in one render (a picture counts when measured and again when
  drawn).
  - When it is exceeded: `MermaidRenderException`.
- **`MaxPaintedPixels`** (default 250,000,000): The device pixels one render paints (after `Scale`).
  - When it is exceeded: `MermaidRenderException`.
- **`MaxDiagnostics`** (default 1,000): The reports kept per call; the rest become one `mermaid-diagnostics-suppressed`
  warning.
  - When it is exceeded: nothing is thrown; rendering continues.

`MaxTextSize` and `MaxEdges` are Mermaid's own limits with Mermaid's defaults. The others are CanvasNet additions, so
a very large but valid diagram that Mermaid draws can fail here; raise the limit when you trust the text. The open
limits come from `MermaidOpenOptions.Limits` and the render limits from `MermaidRenderOptions.Limits`. For
`CanvasNetViewer.Render`, `ViewerRenderOptions.MermaidLimits` of the Viewer package sets both, for the rendered diagram
and every diagram it embeds.

### Configuration and Themes

The effective configuration is built as Mermaid builds it, from lowest to highest precedence:

1. the built-in defaults of Mermaid 11;
2. the site configuration: `MermaidRenderOptions.Theme`, then `MermaidRenderOptions.Config` (a `theme` in `Config`
   wins over `Theme`);
3. the `config:` of the YAML frontmatter;
4. the `%%{init: ...}%%` directives of the text.

So a theme that the diagram sets itself always wins over the caller's theme, exactly as with `mmdc -t`. The text can
never change a **secure** key (`securityLevel`, `maxTextSize`, `maxEdges`, and so on): such a change is ignored with
the warning `mermaid-config-secure-key`. A key that Mermaid does not define is the warning `mermaid-config-unknown-key`
(its hint names the nearest key when one is close), and a value of the wrong type or range is `mermaid-config-invalid`,
which keeps the value of the lower layer.

The five built-in themes are `default`, `base`, `dark`, `forest`, and `neutral`. Each is derived as Mermaid derives
it, so `themeVariables` (such as `primaryColor`, `primaryTextColor`, `primaryBorderColor`, `lineColor`,
`secondaryColor`, `tertiaryColor`, `fontFamily`, and `fontSize`) change the colors that depend on them too. Use the
`base` theme to start from your own colors. The newer `neo`, `neo-dark`, and `redux` themes are not available; they are
reported as `mermaid-config-invalid` and the theme stays as it was.

```text
---
title: Release
config:
  theme: forest
  flowchart:
    curve: linear
    nodeSpacing: 40
---
flowchart LR
    build --> test --> ship
```

The flowchart settings follow Mermaid: `nodeSpacing`, `rankSpacing`, `curve` (`basis` by default; `linear`,
`natural`, `step`, `stepBefore`, `stepAfter`, `monotoneX`, `monotoneY`, `cardinal`, `catmullRom`, `bumpX`, `bumpY`, and
`rounded`), `padding`, `diagramPadding`, `wrappingWidth`, `htmlLabels`, `titleTopMargin`, `subGraphTitleMargin`, and
`inheritDir`, with the global `fontFamily`, `fontSize`, and `markdownAutoWrap`. The sequence settings are listed under
*Supported Sequence Syntax*, the class settings under *Supported Class Syntax*, the state settings under *Supported
State Syntax*, the entity relationship settings under *Supported Entity Relationship Syntax*, the pie settings under
*Supported Pie Syntax*, the gantt settings under *Supported Gantt Syntax*, the mindmap settings under *Supported
Mindmap Syntax*, the packet settings under *Supported Packet Syntax*, and the git graph settings under *Supported Git
Graph Syntax*.

### Supported Flowchart Syntax

- **Header**: `flowchart` and `graph` with the directions `TB`, `TD`, `BT`, `LR`, and `RL`.
- **Node shapes**: Every bracket form (`[ ]`, `( )`, `([ ])`, `[[ ]]`, `[( )]`, `(( ))`, `((( )))`, `> ]`, `{ }`,
  `{{ }}`, `[/ /]`, `[\ \]`, `[/ \]`, `[\ /]`) and the `@{ shape: ... }` syntax with all of Mermaid's named shapes
  (`rect`, `rounded`, `stadium`, `cyl`, `diam`, `hex`, `doc`, `docs`, `fork`, `delay`, and so on).
- **Links**: Arrows, open links, dotted (`-.->`) and thick (`==>`) links, circle (`--o`) and cross (`--x`) heads,
  two-headed links, longer links (`--->`), labels (`-- text -->` and `-->|text|`), chains and `&` groups, invisible
  links (`~~~`), self-loops, and edge ids (`e1@-->`) with `curve` and `animate` shape data.
- **Subgraphs**: Titles, nesting, their own `direction`, and links to and from a subgraph.
- **Labels**: Quoted text, Markdown strings (``"`**bold** and *italic*`"``), `<br>` and the common inline tags (`b`,
  `strong`, `i`, `em`, `u`, `ins`, `span` with a style, `img`), entity codes (`#quot;`, `#35;`), and wrapping at
  `wrappingWidth`.
- **Styles**: `style`, `classDef` (including `classDef default`), `class`, `:::`, and `linkStyle` (including `default`
  and `interpolate`), with `fill`, `stroke`, `stroke-width`, `stroke-dasharray`, `color`, `font-weight`, `font-style`,
  `font-size`, `font-family`, and `opacity`.
- **Configuration**: YAML frontmatter (`title`, `config`), `%%{init: ...}%%` directives, the five themes (`default`,
  `base`, `dark`, `forest`, `neutral`), `themeVariables`, and the flowchart settings (`nodeSpacing`, `rankSpacing`,
  `curve`, `padding`, `wrappingWidth`, and so on), with Mermaid's precedence.
- **Pictures**: `@{ img: "part.png", label, pos, w, h, constraint }` nodes and `<img>` in labels, through the caller's
  resolver.
- **Titles**: The frontmatter `title` is drawn above the diagram; `accTitle` and `accDescr` are read as metadata.

### Supported Sequence Syntax

A sequence diagram starts with `sequenceDiagram`. It is laid out by a port of Mermaid's sequence renderer: the
participants stand in a row in the order they appear, and every message, note, activation, and block is placed below
the one before it, where Mermaid 11 puts it.

- **Header**: `sequenceDiagram`.
- **Participants**: `participant` and `actor`, aliases (`participant Bank as Payment provider`), and participants named
  only by a message.
- **Participant types**: The eight types of `@{ type: ... }`: `participant`, `actor`, `boundary`, `control`, `entity`,
  `database`, `collections`, and `queue`, with the `alias` key.
- **Boxes**: `box` with a color and a title (`box LightBlue Front end` ... `end`), with a color only, or with a title
  only.
- **Create and destroy**: `create participant` and `create actor` just before the first message of the participant, and
  `destroy` just before its last message.
- **Messages**: The arrows `->`, `-->`, `->>`, `-->>`, `<<->>`, `<<-->>`, `-x`, `--x`, `-)`, and `--)`, the half-arrow
  heads, self messages, and central connections (`A->>()B`, `A()->>B`, `A()->>()B`).
- **Activations**: `activate` and `deactivate`, and the `+` and `-` shorthands on a message, nested.
- **Notes**: `Note left of`, `right of`, and `over` one or two participants.
- **Blocks**: `loop`, `alt` and `else`, `opt`, `par` and `and`, `par_over`, `critical` and `option`, and `break`,
  nested; `rect` backgrounds with a CSS color.
- **Numbers**: `autonumber`, with a start and a step, and `autonumber off`; the `showSequenceNumbers` setting.
- **Text**: `<br>` line breaks, the `wrap:` and `nowrap:` prefixes, wrapping when `wrap` is on (a word wider than the
  line is hyphenated), and entity codes.
- **Menus and properties**: `link`, `links`, and `properties`; a menu is drawn only with `forceMenus`, and a `class` in
  `properties` changes the paint of the participant.
- **Titles**: The `title` statement, else the frontmatter `title`, is drawn above the diagram; `accTitle` and `accDescr`
  are read as metadata.
- **Configuration**: YAML frontmatter, `%%{init: ...}%%` directives, the five themes, `themeVariables`, and the sequence
  settings (`actorMargin`, `mirrorActors`, `rightAngles`, `messageAlign`, `noteAlign`, `wrap`, and so on), with
  Mermaid's precedence.

| Arrow | Line | End |
| --- | --- | --- |
| `->` | Solid | None |
| `-->` | Dotted | None |
| `->>` | Solid | Arrowhead |
| `-->>` | Dotted | Arrowhead |
| `<<->>` | Solid | Arrowheads at both ends |
| `<<-->>` | Dotted | Arrowheads at both ends |
| `-x` | Solid | Cross |
| `--x` | Dotted | Cross |
| `-)` | Solid | Open arrowhead (asynchronous) |
| `--)` | Dotted | Open arrowhead (asynchronous) |

The half-arrow heads draw one side of a head: `-|\` and `-|/` draw a solid half head at the top or at the bottom, and
`-\\` and `-//` a stick half head; with `--` the line is dotted (`--|\`, `--//`, and so on). Written before the line,
they point back at the sender: `/|-`, `\|-`, `//-`, and `\\-`, and the dotted `/|--`, `\|--`, `//--`, and `\\--`.

The sequence settings follow Mermaid (`config.sequence` in the frontmatter, a directive, or
`MermaidRenderOptions.Config`):

- **`mirrorActors`** (default `true`): Draws the participants again below the diagram.
- **`actorMargin`** (default 50): The least space between two participants.
- **`width`, `height`** (default 150, 65): The size of a participant box.
- **`boxMargin`, `boxTextMargin`** (default 10, 5): The margins around blocks and boxes, and around their text.
- **`noteMargin`** (default 10): The margin around a note.
- **`activationWidth`** (default 10): The width of an activation.
- **`diagramMarginX`, `diagramMarginY`** (default 50, 10): The margins around the diagram.
- **`bottomMarginAdj`** (default 1): The extra space below the diagram.
- **`messageAlign`** (default `center`): The alignment of message text: `left`, `center`, or `right` (also `start`,
  `middle`, and `end`).
- **`noteAlign`** (default `center`): The alignment of note text, with the same values.
- **`rightAngles`** (default `false`): Draws a self message with right angles.
- **`showSequenceNumbers`** (default `false`): Numbers the messages without `autonumber`.
- **`hideUnusedParticipants`** (default `false`): Leaves out the participants that no message, note, or activation
  names.
- **`forceMenus`** (default `false`): Draws the menus of `link` and `links`.
- **`wrap`** (default `false`): Wraps every text without a `nowrap:` prefix; a top-level `wrap: true` does the same.
- **`wrapPadding`** (default 10): The padding of wrapped text.
- **`labelBoxWidth`, `labelBoxHeight`** (default 50, 20): The size of the label box of a block.
- **`textPlacement`** (default (none)): `old` draws the participant labels with Mermaid's older text placement; `fo` is
  reported and drawn with the default placement.
- **`actorFontWeight`, `noteFontWeight`, `messageFontWeight`** (default 400): The weight of the participant, note, and
  message text.
- **`actorFontSize`, `noteFontSize`, `messageFontSize`, and the three font families** (default 14, 14, 16): Replaced by
  the top-level `fontSize` and `fontFamily`, as in Mermaid.
- **`useMaxWidth`, `arrowMarkerAbsolute`**: No meaning for a picture.

As in Mermaid, the top-level `fontFamily` and `fontSize` replace the font families and sizes of the sequence settings,
so every sequence text is 16 pixels in the theme's font by default; set the top-level `fontSize` to change it. A
top-level `fontWeight` replaces the three weights in the same way. Other behaviors that follow Mermaid:

- A hidden menu still takes its room: the diagram is as large as if the menu panel below the participant (20 pixels
  plus 30 per link, and as wide as its widest label) were drawn.
- The lines of a menu link label are drawn on one baseline when the participant font size has a unit, such as an
  `actorFontSize` of `18px` with the top-level `fontSize` set to 0, because Mermaid spaces them by the size as a number.
- A participant with a `class` in `properties` is filled `#EDF2AE` and stroked `#666`, unless the class names a rule of
  the style sheet, such as `note`.
- The color of a `rect` or a `box` can be a CSS color, a color keyword, or a system color. A box gets the theme's
  `nodeBorder` stroke and `dropShadow`; a `rect` background gets neither.
- The `boundary`, `entity`, and `database` participants are `labelBoxHeight` taller than their figure, and `control`
  twice that.
- A participant type that Mermaid does not define draws nothing, and is reported as `mermaid-participant-type-unknown`.
- Note text is drawn in normal weight whatever `noteFontWeight` says, while the note is sized for that weight.

### Supported Class Syntax

A class diagram starts with `classDiagram`. It is laid out with the same port of Mermaid's dagre layout as a
flowchart, so the class boxes, relations, namespaces, and notes land where Mermaid 11 puts them.

- **Header**: `classDiagram` and `classDiagram-v2`, and `direction` with `TB`, `BT`, `LR`, or `RL`.
- **Classes**: `class Name`, a body in braces (`class Name { ... }`), member lines (`Name : +int id`), a label
  (`class Order["Purchase order"]`), names written in backticks, and classes named only by a relation.
- **Members**: Attributes and methods with the visibility `+`, `-`, `#`, or `~`, parameters, return types, and the
  classifiers `$` (static, underlined) and `*` (abstract, italic).
- **Generics**: `~T~` in class names, members, and methods, drawn as `<T>`, also nested (`List~List~int~~`).
- **Annotations**: `<<interface>>`, `<<enumeration>>`, and any other annotation, in a body, after the class name, or as
  a statement (`<<service>> Service`); only the first annotation of a class is drawn, as in Mermaid.
- **Relations**: The eight kinds of relation in both directions, two-way relations, lollipop interfaces, labels
  (`A --> B : uses`), and cardinalities (`A "1" --> "*" B`).
- **Namespaces**: `namespace Name { ... }`, nested, dotted names (`namespace Geo.Plane`), and a label
  (`namespace Utils["Utility types"]`).
- **Notes**: `note "text"` and `note for Name "text"`, with `\n` and `<br>` line breaks.
- **Styles**: `classDef` (including `classDef default`), `cssClass "A,B" name`, `:::`, and `style`, with the
  declarations of a flowchart style; as in Mermaid, a style cannot start with a key that holds a dash, so write
  `fill:#f9f,stroke-width:2px`, not `stroke-width:2px,fill:#f9f`.
- **Interaction**: `click`, `link`, and `callback` are read and ignored, because a picture is static.
- **Titles**: The frontmatter `title` is drawn above the diagram; `accTitle` and `accDescr` are read as metadata.
- **Configuration**: YAML frontmatter, `%%{init: ...}%%` directives, the five themes, `themeVariables`, and the class
  settings below, with Mermaid's precedence.

The relations name their ends with markers. Each kind can be written in both directions, the marker standing at the
end that the arrow points to:

- **`<|--` and `--|>`**: Inheritance: a solid line with a hollow triangle.
- **`*--` and `--*`**: Composition: a solid line with a filled diamond.
- **`o--` and `--o`**: Aggregation: a solid line with a hollow diamond.
- **`<--` and `-->`**: Association: a solid line with an arrowhead.
- **`--`**: Link: a solid line without markers.
- **`<..` and `..>`**: Dependency: a dashed line with an arrowhead.
- **`<|..` and `..|>`**: Realization: a dashed line with a hollow triangle.
- **`..`**: Dashed link: a dashed line without markers.
- **`()--` and `--()`**: Lollipop interface: a solid line to a small circle labeled with the name of the interface
  (`Engine --() Runnable`).
- **`<|--|>`, `*--*`, `o--o`, `<-->`, `<..>`, `*--o`**: Two-way: a marker at both ends; any two ends combine, on a solid
  (`--`) or a dashed (`..`) line.
- **`A "1" --> "*" B`**: Cardinality: a quoted text before or after the line (`"1"`, `"0..1"`, `"1..*"`, `"many"`) is
  drawn small next to that end.
- **`A --> B : text`**: Label: the text after the colon is drawn at the middle of the line.

The class settings follow Mermaid. As in Mermaid, the class renderer takes its spacing and its title margin from the
`state` section, so `class.nodeSpacing` changes nothing and `state.nodeSpacing` spaces the classes:

- **`class.hideEmptyMembersBox`** (default `false`): Leaves out the empty member compartment of a class that has no
  members and no methods.
- **`class.hierarchicalNamespaces`** (default `true`): Makes a dotted namespace name (`Geo.Plane`) a namespace inside
  another; `false` draws one namespace of that name.
- **`class.padding`** (default 12): The padding of a class box, and when it is set, of the namespaces and the notes too,
  which otherwise pad by 16 and 6.
- **`class.defaultRenderer`** (default `dagre-wrapper`): Another value selects Mermaid's legacy `class` diagram, which
  is drawn the same way.
- **`state.nodeSpacing`** (default 50): The space between the classes of a rank.
- **`state.rankSpacing`** (default 50): The space between the ranks.
- **`state.titleTopMargin`** (default 25): The margin above the title.
- **`htmlLabels`** (default unset): `false` draws the texts of the class boxes as SVG text instead of HTML labels; such
  a box is within a pixel of Mermaid's.
- **`flowchart.curve`** (default `basis`): The curve of the relation lines.
- **`class.nodeSpacing`, `class.rankSpacing`, `class.titleTopMargin`** (default unset): Accepted, and without effect as
  in Mermaid; the `state` keys above apply instead.
- **`class.htmlLabels`, `class.diagramPadding`, `class.useMaxWidth`** (default unset): Accepted, and without effect as
  in Mermaid.

Other behaviors that follow Mermaid:

- A class box has three compartments: the annotation and the name, the attributes, and the methods. A class without
  members has an empty member compartment unless `hideEmptyMembersBox` is set.
- A member that holds `)` is a method; any other member is an attribute.
- Notes are drawn in the theme's note colors, and a note for a class is linked to it by a dotted line.
- A class named `o` cannot stand next to a relation (`o --> Order`), because Mermaid's grammar reads it as an
  aggregation end; write the name in backticks.

### Supported State Syntax

A state diagram starts with `stateDiagram-v2` or `stateDiagram`. It is laid out with the same port of Mermaid's dagre
layout as a flowchart, so the states, transitions, composite states, and notes land where Mermaid 11 puts them.

- **Header**: `stateDiagram-v2` and `stateDiagram`, and `direction` with `TB`, `BT`, `LR`, or `RL`; the last top-level
  `direction` lays the diagram out.
- **States**: An id (`Idle`), a description after a colon (`Idle : waiting for input`), several descriptions,
  `state "Waiting for input" as Waiting`, and states named only by a transition.
- **Transitions**: `A --> B`, a label after a colon (`A --> B : start`), self transitions, and `[*]` as the start or the
  end state.
- **Composite states**: `state Name { ... }`, nested, with their own `direction` and their own `[*]`, and transitions to
  and from a composite state or a state inside it.
- **Concurrency**: `--` inside a composite state divides it into concurrent regions, drawn with dashed borders.
- **Pseudo-states**: `<<fork>>`, `<<join>>`, and `<<choice>>`, and the forms `[[fork]]`, `[[join]]`, and `[[choice]]`
  (`state split <<fork>>`).
- **Notes**: `note left of` and `note right of` a state, with the text after a colon or on the lines up to `end note`,
  and `<br>` line breaks; a floating note (`note "text" as N`) is read and not drawn, as in Mermaid.
- **Styles**: `classDef` (but not `classDef default`, which Mermaid's grammar refuses), `class A,B name`, `:::`, and
  `style`, with the declarations of a flowchart style.
- **Interaction**: `click` and `click ... href` are read and ignored, because a picture is static.
- **Titles**: The frontmatter `title` is drawn above the diagram; `accTitle` and `accDescr` are read as metadata;
  `hide empty description` and `scale` are read and ignored, as in Mermaid's renderer.
- **Configuration**: YAML frontmatter, `%%{init: ...}%%` directives, the five themes, `themeVariables`, and the state
  settings below, with Mermaid's precedence.

The state settings follow Mermaid (`config.state` in the frontmatter, a directive, or `MermaidRenderOptions.Config`):

- **`state.nodeSpacing`** (default 50): The space between the states of a rank.
- **`state.rankSpacing`** (default 50): The space between the ranks.
- **`state.titleTopMargin`** (default 25): The margin above the title.
- **`state.defaultRenderer`** (default `dagre-wrapper`): Another value selects Mermaid's legacy renderer for a
  `stateDiagram`; it is reported as `mermaid-layout-unsupported` and drawn the same way.
- **`htmlLabels`** (default unset): `false` draws the texts of the states as SVG text instead of HTML labels.
- **`flowchart.curve`** (default `basis`): The curve of the transition lines.
- **`flowchart.padding`** (default 15): The padding of a note.
- **`state.padding`, `state.radius`, and the other legacy keys** (default as in Mermaid): Accepted, and without effect
  as in Mermaid's renderer.
- **`state.useMaxWidth`** (default `true`): No meaning for a picture.

Other behaviors that follow Mermaid:

- A state with one description is a rounded box with that text. A state with more descriptions, or with a description
  given by `state "text" as Id` and another after a colon, is drawn with the first as its title above a line and the
  others below it.
- A composite state is drawn with its name in a title band. The levels of nested composite states and concurrent
  regions are filled in turn with the theme's background and its alternate background. A composite state's own
  `direction` applies when no transition links a state inside it to a state outside it.
- A note is drawn in the theme's note colors next to its state, and linked to it by a dashed line.
- A state id cannot hold a dash (`first-state` is a syntax error); write `state "first-state" as first`.

### Supported Entity Relationship Syntax

An entity relationship diagram starts with `erDiagram`. It is laid out with the same port of Mermaid's dagre layout as
a flowchart, so the entities, relationships, and subgraphs land where Mermaid 11 puts them.

- **Header**: `erDiagram`, and `direction` with `TB`, `BT`, `LR`, or `RL`; the last top-level `direction` lays the
  diagram out.
- **Entities**: Names, quoted names with spaces (`"Entry Log"`), an alias in brackets (`p["Person"]` or `p[Person]`; the
  first alias is kept), and entities named only by a relationship.
- **Relationships**: `A ||--o{ B : places`: an entity, a cardinality, a line, a cardinality, an entity, and after the
  colon a role of one word or a quoted text; the cardinalities and lines are listed below.
- **Attributes**: A block in braces after the entity (`CUSTOMER { ... }`), one attribute per line: a type, a name, keys
  (`PK`, `FK`, `UK`, several with commas, such as `PK, FK`), and a quoted comment; types such as `varchar(255)`,
  `string[]`, and `decimal?`; names and types in backticks; repeated blocks add to the attributes.
- **Generics**: `~T~` in an attribute type, drawn as `<T>` (`List~int~` is `List<int>`).
- **Subgraphs**: `subgraph Id["Title"] ... end`, nested, with their own `direction`; the subgraphs are laid out in
  Mermaid's order, the last one first.
- **Styles**: `classDef` (including `classDef default`), `class A,B name`, `:::` on an entity or a relationship end, and
  `style`, with the declarations of a flowchart style.
- **Titles**: The frontmatter `title` is drawn above the diagram; `accTitle` and `accDescr` are read as metadata.
- **Configuration**: YAML frontmatter, `%%{init: ...}%%` directives, the five themes, `themeVariables`, and the entity
  relationship settings below, with Mermaid's precedence.

A relationship names the cardinality of each end with a marker. A symbol pair is written against the line, the first
of the pair before it and the second after it (`A |o--o{ B`); the words are written with spaces around them and can
stand on either side (`A one or more to zero or many B`):

- **`|o` and `o|`, or the words `zero or one` and `one or zero`**: Zero or one: a circle and a bar.
- **`||`, or the words `only one`, `one`, and `1`**: Exactly one: two bars.
- **`}o` and `o{`, or the words `zero or more`, `zero or many`, `many(0)`, `0+`, and `many`**: Zero or more: a circle
  and a crow's foot.
- **`}|` and `|{`, or the words `one or more`, `one or many`, `many(1)`, and `1+`**: One or more: a bar and a crow's
  foot.
- **`u`, before the line only (`A u--o{ B`)**: Parent: no marker at that end, as in Mermaid.
- **`--` and `to`**: Identifying: a solid line.
- **`..`, `.-`, `-.`, and `optionally to`**: Non-identifying: a dashed line.
- **`A ||--o{ B : places`**: Role: the word or the quoted text after the colon is drawn at the middle of the line.

The entity relationship settings follow Mermaid (`config.er` in the frontmatter, a directive, or
`MermaidRenderOptions.Config`). As in Mermaid, a top-level `nodeSpacing` or `rankSpacing` wins over the `er` key:

- **`er.nodeSpacing`** (default 140): The space between the entities of a rank.
- **`er.rankSpacing`** (default 80): The space between the ranks.
- **`er.titleTopMargin`** (default 25): The margin above the title.
- **`er.diagramPadding`** (default 20): The padding added to the width of each column of a table, and around the name of
  an entity without attributes.
- **`er.entityPadding`** (default 15): The padding added to the height of each row of a table.
- **`er.minEntityWidth`** (default 100): The least width of an entity without attributes.
- **`htmlLabels`** (default unset): `false` draws the texts of the entities as SVG text instead of HTML labels; `true`
  leaves out the quarter that Mermaid adds to the paddings of a table otherwise.
- **`er.minEntityHeight`, `er.layoutDirection`, `er.fill`, `er.stroke`, `er.fontSize`** (default as in Mermaid):
  Accepted, and without effect as in Mermaid's renderer.
- **`er.useMaxWidth`** (default `true`): No meaning for a picture.

Other behaviors that follow Mermaid:

- An entity without attributes is a rectangle around its name (or its alias). An entity with attributes is a table: the
  name in the top row, then one row per attribute with its type, name, keys, and comment in columns, the rows filled in
  turn with the theme's two row colors. A keys or comment column that no attribute uses is left out.
- The words `one`, `many`, and `to` are keywords, so a role that holds one of them must be quoted
  (`A ||--o{ B : "one each"`).

### Supported Pie Syntax

A pie chart starts with `pie`. It is drawn by a port of Mermaid's pie renderer, so the slices, the percentage labels,
the legend, and the title land where Mermaid 11 puts them.

- **Header**: `pie`, optionally followed by `showData` (the legend shows each value after its label) and a `title` on
  the same line.
- **Slices**: `"label" : value`, one per line: a label in double or single quotes, with backslash escapes, and a value
  that is a whole or a decimal number (`42`, `42.96`); a label seen before is ignored, and a negative value is a
  `mermaid-syntax-error`, as in Mermaid.
- **Drawing**: The slices in the order of the text, clockwise from the top, each labeled with its percentage rounded to
  a whole number; a slice under 1% of the total is left out of the pie and kept in the legend; the theme colors `pie1`
  to `pie12` repeat after twelve slices.
- **Legend**: A colored square and the label of each slice, at the right of the pie unless `pie.legendPosition` says
  otherwise.
- **Titles**: `title` (on its own line or after `pie`), else the frontmatter `title`, is drawn above the pie; `accTitle`
  and `accDescr` (on one line, or in braces over several lines) are read as metadata.
- **Comments**: `%%` comments, on their own line or after a slice.
- **Colors**: The theme variables `pie1` to `pie12`, `pieTitleTextSize`, `pieTitleTextColor`, `pieSectionTextSize`,
  `pieSectionTextColor`, `pieLegendTextSize`, `pieLegendTextColor`, `pieStrokeColor`, `pieStrokeWidth`,
  `pieOuterStrokeColor`, `pieOuterStrokeWidth`, and `pieOpacity`.
- **Configuration**: YAML frontmatter, `%%{init: ...}%%` directives, the five themes, `themeVariables`, and the pie
  settings below, with Mermaid's precedence.

The pie settings follow Mermaid (`config.pie` in the frontmatter, a directive, or `MermaidRenderOptions.Config`):

- **`pie.textPosition`** (default 0.75): Where the percentage labels are, as a part of the radius (0 is the center, 1
  the edge).
- **`pie.donutHole`** (default 0): The size of a hole in the middle, as a part of the radius; a value above 0 and at
  most 0.9 draws a donut.
- **`pie.legendPosition`** (default `right`): Where the legend is: `right`, `left`, `top`, `bottom`, or `center` (over
  the pie); any other value is `right`.
- **`pie.highlightSlice`** (default empty): The label of a slice that is drawn enlarged and opaque; `hover`, which
  enlarges the slice under the pointer in Mermaid, enlarges none in a picture.
- **`pie.useMaxWidth`** (default `true`): No meaning for a picture.

Other behaviors that follow Mermaid:

- The chart is 450 pixels high and the pie 450 pixels wide, with a radius of 185; the legend widens or heightens the
  chart, and a title wider than the chart widens it on both sides.
- A total of zero draws the outer circle and the legend without slices.

### Supported Gantt Syntax

A gantt chart starts with `gantt`. It is drawn by a port of Mermaid's gantt renderer, with the time scale and the axis
of d3, so the bars, the texts, the section rows, and the ticks land where Mermaid 11 puts them. The dates are in UTC
(see *Fonts, Determinism, and Known Differences*).

- **Header**: `gantt`; the keywords of the statements are case-insensitive.
- **Tasks**: `Name : data`, one per line; after the tags, the data is up to three fields separated by commas: an id, a
  start, and an end (`Design :des, 2024-06-03, 5d`); with two fields, a start and an end; with one field, an end, the
  task starting where the task before it ends.
- **Tags**: `done`, `active`, `crit`, `milestone`, and `vert` before the fields, in any combination; they are listed
  below.
- **Starts**: A date, or `after id1 id2` (the latest end of the named tasks, which may come later in the text).
- **Ends**: A date, a duration (a number, with a fraction if needed, and one of the units `ms`, `s`, `m`, `h`, `d`, `w`,
  `M`, and `y`, such as `1.5d`), or `until id1 id2` (the earliest start of the named tasks).
- **Dates**: `dateFormat` with the dayjs tokens Mermaid loads (`YYYY`, `MM`, `DD`, `HH`, `mm`, `X`, `x`, and so on),
  read strictly; a start that does not match it, or any start without a `dateFormat` (Mermaid's default is empty), is
  read in the ISO forms (`2024-06-03`, `2024-06-03T09:30`), and with `dateFormat x` or `X` a start of digits only is
  milliseconds; an end that does not match the `dateFormat` and is no duration ends the task at its start, as in Mermaid
  (ends have no ISO forms), and an end in `X` is seconds; `inclusiveEndDates` makes an end date part of its task.
- **Sections**: `section Name` groups the tasks that follow it; the sections take the theme's section colors in turn,
  and `<br>` breaks a section name into lines.
- **Excluded days**: `excludes` with `weekends`, day names (`monday`), and dates; `includes` with dates that are worked
  anyway; `weekend friday` or `weekend saturday` (the default) for the first day of the weekend; a task whose end is a
  duration grows over the excluded days, which are shaded.
- **Axis**: `axisFormat` with the d3 time format directives (`%b %e`, `%H:%M`, and so on), `tickInterval` (a number and
  one of `millisecond`, `second`, `minute`, `hour`, `day`, `week`, and `month`, such as `1week`), and `weekday` (the
  first day of the week for weekly ticks); `gantt.topAxis` draws a second axis at the top (the `topAxis` statement fails
  in Mermaid, and is a `mermaid-syntax-error` here); the grid lines are black at 0.8 opacity and their labels 10 px, as
  in Mermaid 11, and `themeCSS` changes them: `.grid .tick { color: #999999; }` for the lines and
  `.grid .tick text { font-size: 14px; }` for the labels.
- **Compact mode**: `displayMode: compact` in the frontmatter, or `gantt.displayMode`, puts the tasks of a section on as
  few rows as keep them apart.
- **Today**: `todayMarker off`, or `todayMarker` with a style (`stroke-width:5px,stroke:#0f0`); the today line is drawn
  only when the caller gives the time (`MermaidRenderOptions.Now`).
- **Interaction**: `click id href "url"` and `click id call fn(args)` are read and never drawn as links, because a
  picture is static; the text of a task with a click is drawn bold, as in Mermaid.
- **Titles**: `title`, else the frontmatter `title`, is drawn above the chart; `accTitle` and `accDescr` are read as
  metadata.
- **Colors**: The theme variables `taskBkgColor`, `taskBorderColor`, `taskTextColor`, `taskTextDarkColor`,
  `taskTextOutsideColor`, `taskTextClickableColor`, `activeTaskBkgColor`, `activeTaskBorderColor`, `doneTaskBkgColor`,
  `doneTaskBorderColor`, `critBkgColor`, `critBorderColor`, `sectionBkgColor`, `sectionBkgColor2`, `altSectionBkgColor`,
  `excludeBkgColor`, `todayLineColor`, `vertLineColor`, and `titleColor`; `gridColor` is accepted and, as in Mermaid 11,
  colors no grid line (see Axis).
- **Configuration**: YAML frontmatter, `%%{init: ...}%%` directives, the five themes, `themeVariables`, and the gantt
  settings below, with Mermaid's precedence.

The tags of a task change how it is drawn; `crit` combines with `done` or `active`:

- **`done`**: A finished task: a bar in the theme's `doneTaskBkgColor`.
- **`active`**: A task in progress: a bar in `activeTaskBkgColor`.
- **`crit`**: A critical task: a bar in `critBkgColor` with a `critBorderColor` border, or with `done` or `active`, in
  their color with that border.
- **`milestone`**: A diamond the height of a bar at the middle of the task, so a milestone of `0d` is at its start.
- **`vert`**: A vertical line over every row at the start of the task, with its name below the rows.

The gantt settings follow Mermaid (`config.gantt` in the frontmatter, a directive, or `MermaidRenderOptions.Config`):

- **`gantt.barHeight`** (default 20): The height of a bar.
- **`gantt.barGap`** (default 4): The space between two rows.
- **`gantt.topPadding`** (default 50): The space above the first row and below the last.
- **`gantt.leftPadding`** (default 75): The space left of the time axis, where the section names are.
- **`gantt.rightPadding`** (default 75): The space right of the time axis.
- **`gantt.gridLineStartPadding`** (default 35): The top of the grid lines and of a vertical marker.
- **`gantt.titleTopMargin`** (default 25): The baseline of the title.
- **`gantt.fontSize`** (default 11): The font size of the task texts.
- **`gantt.sectionFontSize`** (default 11): The font size of the section names.
- **`gantt.numberSectionStyles`** (default 4): The number of section colors that repeat.
- **`gantt.axisFormat`** (default `%Y-%m-%d`): The format of the axis labels of a chart without `axisFormat`.
- **`gantt.tickInterval`** (default unset): The interval of the ticks of a chart without `tickInterval`.
- **`gantt.topAxis`** (default `false`): `true` draws a second axis at the top.
- **`gantt.displayMode`** (default empty): `compact` puts the tasks of a section on as few rows as keep them apart.
- **`gantt.useWidth`** (default unset): The width of the chart; unset is 784, the width Mermaid takes in the page of
  `mmdc`.
- **`gantt.weekday`** (default `sunday`): Accepted, and without effect as in Mermaid; the `weekday` statement applies.
- **`gantt.useMaxWidth`** (default `true`): No meaning for a picture.

Other behaviors that follow Mermaid:

- The chart is as high as its rows (a bar and a gap each) between two top paddings. The time scale runs from the
  earliest start to the latest end, rounded to whole pixels, and the ticks are chosen by d3 unless `tickInterval` sets
  them.
- The text of a task is drawn inside its bar when it fits, else to the right of the bar, or to its left when it would
  leave the chart.
- A task without an id gets the id `taskN`; a task `after` an id that no task has starts today at midnight.

### Supported Mindmap Syntax

A mindmap starts with `mindmap`. It is drawn by a port of Mermaid's mindmap renderer and laid out with a port of
cose-bilkent, the force-directed layout Mermaid uses for a mindmap, so the nodes and the branches land where Mermaid 11
puts them.

- **Header**: `mindmap` on its own line.
- **Nodes**: One node per line; the first node is the root, and each other node is a child of the nearest node above it
  that is indented less; a node that no node can take as its parent (a second root) is a `mermaid-syntax-error`, as in
  Mermaid.
- **Shapes**: `id[text]` a rectangle, `id(text)` a rounded rectangle, `id((text))` a circle, `id)text(` a cloud,
  `id))text((` a bang, the text between two braces on each side a hexagon, and a node without brackets the default
  shape, a box with a line under it.
- **Texts**: A node's text is its id when it has no brackets; in brackets it can be quoted (`id["text"]`), also as a
  Markdown string (a backtick inside each quote); every text is Markdown (`**bold**`, `*italic*`) and wraps at
  `mindmap.maxNodeWidth`.
- **Icons**: `::icon(fa fa-book)` on the line after a node is read and reported (`mermaid-icon-unsupported`), and the
  node keeps its shape and text; Mermaid 11 does not draw it either.
- **Classes**: `:::urgent large` on the line after a node gives it classes, which only `themeCSS` can style, with a rule
  for one of them and an element the node draws (`rect`, `path`, `circle`, or `polygon` for its shape, `line` for the
  line under a default node, `text` or `span` for its text), such as `.urgent rect`.
- **Sections**: Each child of the root starts a section that its whole branch shares; the sections take the theme's
  section colors in turn, eleven before they repeat, and the root has a color of its own.
- **Edges**: A curve from each node to each of its children, in the color of the section, thinner the further its node
  is indented, as in Mermaid.
- **Layout**: cose-bilkent, Mermaid's default for a mindmap: the root's children around it, and each branch pushed away
  from the others; a `layout` other than `cose-bilkent` is reported (`mermaid-layout-unsupported`), and the mindmap is
  laid out with cose-bilkent.
- **Comments**: `%%` comments on their own line.
- **Colors**: The theme variables `cScale0` to `cScale11` (the section fills and edges), `cScaleLabel0` to
  `cScaleLabel11` (the section texts), `cScaleInv0` to `cScaleInv11` (the line under a default node, which the base,
  dark, forest, and neutral themes leave out), `git0` (the root's fill), and `gitBranchLabel0` (the root's text).
- **Configuration**: YAML frontmatter, `%%{init: ...}%%` directives, the five themes, `themeVariables`, `themeCSS`, and
  the mindmap settings below, with Mermaid's precedence.

The mindmap settings follow Mermaid (`config.mindmap` in the frontmatter, a directive, or
`MermaidRenderOptions.Config`):

- **`mindmap.padding`** (default 10): The space between a node's text and its outline (twice as much in a hexagon; a
  rectangle and a rounded rectangle keep Mermaid's own space), and the margin around the mindmap.
- **`mindmap.maxNodeWidth`** (default 200): The width at which a node's text wraps (a rectangle, a rounded rectangle,
  and a hexagon wrap at `flowchart.wrappingWidth`, as in Mermaid).
- **`mindmap.layoutAlgorithm`** (default `cose-bilkent`): Accepted, and without effect as in Mermaid; the top-level
  `layout` selects the layout.
- **`mindmap.useMaxWidth`** (default `true`): No meaning for a picture.

Other behaviors that follow Mermaid:

- A mindmap draws no title: a frontmatter `title` is only the document's title.
- The layout makes no random choice, so a mindmap is laid out the same way on every machine and in every render.
- A mindmap of the keyword alone draws nothing.

### Supported Packet Syntax

A packet diagram starts with `packet` or `packet-beta`. It is drawn by a port of Mermaid's packet renderer, so the
blocks, the bit numbers, and the title land where Mermaid 11 puts them.

- **Header**: `packet` or `packet-beta`; the first statement can follow on the same line.
- **Blocks**: `0-15: "label"` (the bits 0 to 15), `16: "label"` (one bit), or `+8: "label"` (the next 8 bits), one per
  line; each block starts at the bit after the block before it, the first at bit 0, and a gap, an overlap, an end before
  the start, or `+0` is a `mermaid-syntax-error` with Mermaid's message.
- **Labels**: In double or single quotes, with backslash escapes; a label is SVG text, so entity codes (`#35;`) are
  drawn as their characters, HTML tags as written, and every run of white space as one space.
- **Rows**: `packet.bitsPerRow` bits to a row; a block that crosses the end of a row is split there, and both parts show
  its label.
- **Bit numbers**: The first and the last bit of each block above its left and right edges (one number in the middle of
  a block of one bit), unless `packet.showBits` is `false`.
- **Titles**: `title`, else the frontmatter `title`, is drawn centered in a row of its own below the blocks; `accTitle`
  and `accDescr` (on one line, or in braces over several lines) are read as metadata.
- **Comments**: `%%` comments, on their own line or after a block.
- **Colors**: The theme variable `packet`, an object with `startByteColor`, `endByteColor`, `byteFontSize`,
  `labelColor`, `labelFontSize`, `titleColor`, `titleFontSize`, `blockStrokeColor`, `blockStrokeWidth`, and
  `blockFillColor`; it replaces the object of the dark and forest themes, so a key it leaves out takes the default black
  or `#efefef`; the frontmatter and a directive keep only `labelColor`, `titleColor`, `labelFontSize`, and
  `titleFontSize`, as Mermaid does, and report the others as `mermaid-config-unknown-key`.
- **Configuration**: YAML frontmatter, `%%{init: ...}%%` directives, the five themes, `themeVariables`, `themeCSS` (the
  selectors `.packetBlock`, `.packetLabel`, `.packetTitle`, `.packetByte`, `.packetByte.start`, and `.packetByte.end`),
  and the packet settings below, with Mermaid's precedence.

The packet settings follow Mermaid (`config.packet` in the frontmatter, a directive, or `MermaidRenderOptions.Config`):

- **`packet.rowHeight`** (default 32): The height of a row of blocks.
- **`packet.bitWidth`** (default 32): The width of one bit.
- **`packet.bitsPerRow`** (default 32): The number of bits in a row.
- **`packet.showBits`** (default `true`): `false` draws no bit numbers and takes away the 10 pixels above each row that
  they need.
- **`packet.paddingX`** (default 5): The space between two blocks of a row.
- **`packet.paddingY`** (default 5): The space above each row (10 pixels more when the bit numbers are drawn).
- **`packet.useMaxWidth`** (default `true`): No meaning for a picture.

Other behaviors that follow Mermaid:

- The diagram is `bitWidth` times `bitsPerRow` wide, plus 2 pixels; each row is `rowHeight` plus the padding above it
  high, and a title adds one more row.
- A packet diagram of the keyword alone draws no block: an empty picture as high as the padding of one row, 1026 by 15
  pixels at the default settings.
- A block that is not wider than `paddingX` (its bits times `bitWidth`) draws its texts without a rectangle.

### Supported Git Graph Syntax

A git graph starts with `gitGraph`. It is drawn by a port of Mermaid's git graph renderer, so the commits, the branch
lines and labels, the arrows, the commit ids, the tags, and the title land where Mermaid 11 puts them.

- **Header**: `gitGraph`, `gitGraph:`, or `gitGraph` with a direction and a colon (`gitGraph LR:`, `gitGraph TB:`, or
  `gitGraph BT:`), left to right when no direction is given; the first statement can follow on the same line, and a
  direction without its colon is a `mermaid-syntax-error`.
- **Commits**: `commit`, with the options `id: "..."`, `msg: "..."` (or the message alone, in quotes), `tag: "..."`, and
  `type: NORMAL`, `REVERSE`, or `HIGHLIGHT`, in any order; a repeated option keeps its last value and the tags add up; a
  commit without an `id` is given one such as `0-eb28011`.
- **Branches**: `branch name`, the name written with letters, digits, `_`, `-`, `.`, and `/`, or in quotes, with an
  optional `order: 2`; the branch starts at the current commit and is checked out; the branches are drawn sorted by
  their order (0 when it is not given), in the order they were made where it is the same.
- **Checkouts**: `checkout name` or `switch name`.
- **Merges**: `merge name`, with the options `id: "..."`, `tag: "..."`, and `type: ...`; a merge commit shows its id
  only when it is given.
- **Cherry-picks**: `cherry-pick id: "..."`, with the options `tag: "..."` (by default the tag is `cherry-pick:` and the
  id; an empty tag draws none) and `parent: "..."` (the parent to take, which a merge commit needs).
- **Errors**: An operation that Mermaid's git database rejects (a merge of a branch into itself, of a branch that does
  not exist or has no commits, a `checkout` of a branch that does not exist, a second `branch` of the same name, a
  `cherry-pick` of a commit that does not exist or is on the current branch, and so on) is a `mermaid-syntax-error` with
  Mermaid's message, located at the statement.
- **Titles**: `title`, else the frontmatter `title`, is drawn centered above the graph; `accTitle` and `accDescr` (on
  one line, or in braces over several lines) are read as metadata.
- **Texts**: The commit ids, the tags, and the branch names are SVG text, cleaned as Mermaid cleans them, so entity
  codes (`#35;`) are drawn as their characters and `<`, `>`, and `=` as written; a branch name is split into rows at
  `<br>` and `\n` and keeps its spaces; the message of a commit is not drawn.
- **Comments**: `%%` comments, on their own line or after a statement.
- **Colors**: The theme variables `git0` to `git7` (the commits, branch lines, and arrows), `gitInv0` to `gitInv7`
  (highlighted commits), `gitBranchLabel0` to `gitBranchLabel7`, `commitLabelColor`, `commitLabelBackground`,
  `commitLabelFontSize`, `tagLabelColor`, `tagLabelBackground`, `tagLabelBorder`, and `tagLabelFontSize`; the ninth
  branch takes the colors of the first again.
- **Configuration**: YAML frontmatter, `%%{init: ...}%%` directives, the five themes, `themeVariables`, `themeCSS` (the
  git graph's own classes, such as `.commit0`, `.branch-label0`, `.arrow0`, `.commit-label`, and `.tag-label`),
  `look: neo` (a shadow under the branch labels), and the git graph settings below, with Mermaid's precedence.

The git graph settings follow Mermaid (`config.gitGraph` in the frontmatter, a directive, or
`MermaidRenderOptions.Config`):

- **`gitGraph.showBranches`** (default `true`): `false` draws neither the branch lines nor their labels.
- **`gitGraph.showCommitLabel`** (default `true`): `false` draws no commit ids (the tags are still drawn).
- **`gitGraph.rotateCommitLabel`** (default `true`): Turns the commit ids by 45 degrees; `false` draws them level under
  the commits.
- **`gitGraph.parallelCommits`** (default `false`): `true` places each commit one step after its parent, so commits made
  on different branches can stand side by side.
- **`gitGraph.mainBranchName`** (default `main`): The name of the first branch.
- **`gitGraph.mainBranchOrder`** (default 0): The `order` of the main branch among the other branches.
- **`gitGraph.titleTopMargin`** (default 25): How far above the graph the title is drawn.
- **`gitGraph.diagramPadding`** (default 8): The margin around the graph.
- **`gitGraph.useMaxWidth`** (default `true`): No meaning for a picture.

Other behaviors that follow Mermaid:

- The commits are 50 pixels apart, in the order they were made; the branches are 90 pixels apart when the commit ids
  are turned and 50 when they are not, plus half the width of the branch label from top to bottom and from bottom to
  top.
- An arrow that would pass over a commit made on the branch it runs along is moved to a lane of its own, with rounded
  corners.
- A git graph of the keyword alone draws the label of the main branch only: 104 by 37 pixels at the default settings.
- `gitGraph.nodeLabel` and `gitGraph.arrowMarkerAbsolute` are read but change nothing in the drawing, as in Mermaid.

### Mermaid Unsupported Features and Strict Mode

A construct that Mermaid defines but this package does not draw is reported as a `MermaidUnsupportedFeature` with a
stable `Feature` code, a message, a location, and a hint, and the rest of the diagram is still drawn.
`ThrowOnUnsupportedFeature` turns the first one into a `MermaidUnsupportedFeatureException`. A **warning**
(`MermaidDiagnostic`) is a questionable construct that still renders as Mermaid would render it; strict mode does not
fail on a warning.

The codes, with their kind and when each is reported:

- **`mermaid-diagram-unsupported`**: Unsupported: The diagram type is not drawn by this version (every type but
  `flowchart`, `graph`, `sequenceDiagram`, `classDiagram`, `stateDiagram`, `erDiagram`, `pie`, `gantt`, `mindmap`,
  `packet`, and `gitGraph`); the picture is empty.
- **`mermaid-icon-unsupported`**: Unsupported: An icon (`fa:fa-car` in a label, an `@{ icon: ... }` node, an `icon` in
  the `properties` of a sequence participant, an `::icon(...)` of a mindmap node); the node or participant keeps its
  shape and label without the icon.
- **`mermaid-math-unsupported`**: Unsupported: Math (`$$...$$`, drawn by KaTeX in Mermaid) in a sequence diagram; the
  text is drawn as written.
- **`mermaid-look-unsupported`**: Unsupported: A `look` other than `classic` (`handDrawn`, `neo`); the diagram is drawn
  classic.
- **`mermaid-layout-unsupported`**: Unsupported: A `layout` other than `dagre` (`elk`, also the `flowchart-elk` keyword)
  or, for a mindmap, other than `cose-bilkent`, or a `state.defaultRenderer` that selects Mermaid's legacy state
  renderer; the diagram is laid out with dagre (a mindmap with cose-bilkent), and a legacy state diagram is drawn as a
  `stateDiagram-v2`.
- **`mermaid-theme-css-unsupported`**: Unsupported: A `themeCSS` rule whose selector is not one of the diagram's own
  (such as `.node rect` in a flowchart), an at-rule, or a nested rule; the rule is not applied.
- **`mermaid-config-unknown-key`**: Warning: A configuration key Mermaid does not define; it is ignored.
- **`mermaid-config-invalid`**: Warning: A configuration value of the wrong type or range, or a theme that is not
  available; it is ignored (`sequence.textPlacement: fo` is drawn with the default placement).
- **`mermaid-participant-type-unknown`**: Warning: A sequence participant has a type Mermaid does not define; it is not
  drawn, as in Mermaid, and the hint names the nearest type.
- **`mermaid-config-secure-key`**: Warning: The text tried to change a secure key (`securityLevel`, `maxTextSize`,
  `maxEdges`, and so on); the change is ignored.
- **`mermaid-style-ignored`**: Warning: A style declaration outside the supported subset; it is ignored.
- **`mermaid-html-tag-ignored`**: Warning: An HTML tag outside the supported label subset; the tag is dropped and its
  text is kept.
- **`mermaid-image-unresolved`**: Warning: A picture the resolver did not give; the node keeps its frame.
- **`mermaid-text-missing-glyph`**: Warning: A character that no font of the standard chain has (for example CJK); it is
  drawn as the missing-glyph box.
- **`mermaid-gantt-today-unavailable`**: Warning: A gantt chart needs today (a `todayMarker` style, an `after` or
  `until` id that no task has, or a date without a year, month, or day) and `MermaidRenderOptions.Now` is not set; the
  today line is not drawn and 1970-01-01 is taken as today.
- **`mermaid-gantt-ticks-skipped`**: Warning: The `tickInterval` of a gantt chart spans more than 10,000 of its
  intervals (Mermaid's estimate of the ticks; exactly 10,000 draws 10,001 ticks, both ends included); the default ticks
  are drawn, as in Mermaid.
- **`mermaid-gantt-excludes-skipped`**: Warning: The tasks of a gantt chart with excluded days span more than five
  years; the excluded days are not shaded, as in Mermaid.
- **`mermaid-diagnostics-suppressed`**: Warning: More reports than `MaxDiagnostics`; the rest are dropped.

The codes of the exceptions are `mermaid-syntax-error` (the grammar), `mermaid-unknown-diagram` (no diagram keyword;
the hint names the nearest one), `mermaid-shape-unknown` (a shape name Mermaid does not define; the hint names the
nearest one), `mermaid-yaml-invalid` and `mermaid-yaml-unsupported` (frontmatter or shape data; YAML anchors, aliases,
and tags are refused), `mermaid-limit-exceeded`, and `mermaid-render-failed`. Interaction (`click`, `href`, `call`, and
tooltips) is read and ignored without a report, because a picture is static.

### Pictures in Nodes

A node can show a picture: `@{ img: "part.png", label: "Part", pos: "t", w: 120, h: 120, constraint: "on" }`, or an
`<img src="part.png">` in a label. The library never opens a file or the network for a picture: the link is handed, as
text, to `MermaidRenderOptions.ImageResolver`, and the resolver decides what it may refer to. Without a resolver no
picture is drawn and the warning `mermaid-image-unresolved` is reported. `CanvasNetViewer.CreateImageResolver(folder)`
of the `DemaConsulting.CanvasNet.Viewer` package resolves the links relative to that folder under the file-access
policy of its options (every regular local file by default; never the network; see the core user guide, *Migrating
from the Folder Sandbox*) and draws every CanvasNet format, so a
node can show a raster, an SVG file, an OpenSCAD model, a Vega-Lite chart, a page of a PDF, PPTX, or VSDX document, or
another diagram. A link may carry the fragments of an SVG link, such as `part.scad#def.width=20` or
`flow.mmd#theme=dark`. `MaxImages` bounds the calls of the resolver in one render: a picture counts when it is
measured and again when it is drawn.

The size of a picture node follows Mermaid: `w` and `h` set the picture size, and with `constraint: "on"` the picture
keeps its aspect ratio. Give a picture node its `w` and `h` so that the layout does not depend on the picture: the
`canvasnet info` command and the Viewer's probe lay a diagram out without loading its pictures. A Viewer load at the
natural size (`CanvasNetViewer.Render` without `Width` and `Height`; a document that embeds the diagram always gives it
a size) reports the size of the diagram it drew, with its pictures, and charges `MaxDecodedPixels` for it.

### Mermaid Feature Positions

`MermaidRenderOptions.PositionHandler` tells where the features of a diagram land, for callouts and leader lines drawn
over the picture: both `Render` overloads call it once per feature with a core `ImagePosition` (see *Feature
Positions* in the core user guide), on the calling thread, after the layout and the placement are known and before the
diagram is painted. The handler never changes the pixels, and `Measure` never calls it; an exception it throws reaches
the caller, and the warnings recorded before it are still delivered once. `PositionKindFilter` names the kinds the
handler wants: a kind it rejects is not built, so asking for a few kinds of a large diagram costs little.

**Kinds per diagram type.**

- Flowchart, class, state, and entity relationship diagrams: `title`, `group` (a subgraph, namespace, or composite
  state), `node` (a vertex, class, state, or entity), `note`, and `edge`.
- Sequence diagram: `title`, `participant` (the top box), `message`, and `note`.
- Gantt chart: `title`, `task`, `milestone`, and `section` (all its rows).
- Pie chart: `title` and `slice`, with `Values` holding `value`.
- Mindmap: `node`. Packet diagram: `title` and `block`. Git graph: `title`, `commit`, `branch`, and `tag`.

The positions come in a fixed order: titles, groups, nodes, participants, tasks, milestones, sections, slices, blocks,
commits, branches, and tags, then edges, messages, and notes; the items of one kind come in source order.

**Ids.** A feature the text names has that id: node `send` (not its SVG id), the subgraph id, the class, state,
entity, participant, branch, and tag name, the task and commit id, and the mindmap node id (its text when it has none).
The others get synthetic ids, the same for the same text: an edge's own id (`e1@-->`), else the id Mermaid gives it
(`L_pack_send_0`, `id_Item_Book_1`, `edge3`); a message `1`, `2`, ... in drawing order; a sequence note `note1`, ...; a
task without an id `task1`, ...; a commit without an id the id it is drawn with; a packet block its bits, `0-7` (one
item per row when it wraps); a pie slice its label; a title `title`. A state diagram's start and end are `root_start`
and `root_end`. An edge and a message have `From` and `To` (the ids of their ends) and `Index` (0 for the first between
the same two, in source order); `Text` is the label and `Line` the source line.

**Box and attach pixel.** The coordinates are in the pixels of the returned surface, so they follow `Scale` or the
exact size of the sized `Render`. `Box` is the bounds of the geometry (the stroke is not included), and `Pixel` is the
attach point of the kind:

- `node`, `group`, `participant`, `task`, `milestone`, `section`, `block`, `branch`, `tag`, `note`, and `title`: the
  center of the box.
- `edge` and `message`: the middle of the path by length (a self-loop counts all its pieces). The arrowhead and the
  label are not part of the path, and the point may sit under the label.
- `slice`: the middle angle at the middle radius.
- `commit`: the center of its bullet; the box is the bullet, not the label.

The pixel is an attach point, not a promise that the feature can be seen there: a label or another feature may cover
it. A core `PositionCollector` selects the features with the selector grammar of the core package and keeps at most
1000 of them:

```csharp
using DemaConsulting.CanvasNet.Mermaid;
using DemaConsulting.CanvasNet.Positions;

var collector = new PositionCollector(PositionSelection.Parse(["node:send", "edge:@from=pack"]));
var diagram = MermaidDocument.Open("flowchart.mmd");
using var picture = diagram.Render(430, 280, new MermaidRenderOptions
{
    PositionHandler = position => collector.Offer(position),
    PositionKindFilter = collector.IncludesKind,   // build only the kinds a selector can match
});

foreach (var position in collector.Positions)
{
    Console.WriteLine($"{position.Kind} {position.Id} ({position.From} -> {position.To}): pixel {position.Pixel}");
}
```

On the command line, `canvasnet render flowchart.mmd --positions node:send --json` gives the same positions in the
written picture (`canvasnet help positions mermaid`).

### Fonts, Determinism, and Known Differences

Rendering is **deterministic**: two renders of one document with the same options give identical pixels, for every
degree of parallelism, on every machine, and in every culture. The package reads no clock, environment variable, locale,
or installed font, runs no script, and never uses the network: the only "now" a gantt chart knows is
`MermaidRenderOptions.Now`, and its dates are in UTC. Text is measured and drawn with the fonts of DemaConsulting.Fonts
only: Mermaid's default `"trebuchet ms", verdana, arial, sans-serif` resolves to Liberation Sans, a family that the
standard fonts do not have falls back to it (but a list that names Noto Sans or Montserrat resolves to that family), and
the fallback fonts of DemaConsulting.Fonts (Noto Sans, Math, Symbols, and Emoji) draw the characters it lacks. A **font
weight** selects the face of the family by its number: with `fontFamily: Montserrat` a `font-weight` of 300 or 800 in a
`style`, `classDef`, `themeCSS` rule, or a span of an HTML label draws the Light or the ExtraBold face, a weight that
the family lacks takes the nearest face by the rule of CSS Fonts 4 (Liberation has Regular and Bold, so it draws Regular
up to 500 and Bold from 501), `bolder` and `lighter` are relative to the weight around them (the table of CSS Fonts 4;
`<b>` and `<strong>` are `bolder`), and the weights 400 and 700 draw what they always drew. Compare the pixels of two
surfaces, not the bytes of two PNG files, because the PNG encoder of .NET 9 and later writes a different stream for the
same pixels.

The layout is checked against Mermaid itself: a set of reference diagrams is drawn by the Mermaid version pinned in the
repository's `package.json` (with the same Liberation Sans font) and every node, edge, and subgraph of the CanvasNet
layout matches within a hundredth of a pixel, as does every participant, message, note, activation, block, and box of a
sequence diagram (text boxes within two hundredths), every class box with its compartments, relation, cardinality,
namespace, and note of a class diagram drawn with HTML labels, every state, transition, composite state, concurrent
region, and note of a state diagram, and every entity with its rows and cells, relationship, and subgraph of an entity
relationship diagram, with HTML or SVG labels, every slice, percentage label, legend entry, and title of a pie chart,
every bar, task text, section row and title, axis tick, excluded day, and today line of a gantt chart (drawn with `Now`
set to the clock of the reference renderer, `tools/visual-diff/`), every block, label, bit number, and title of a packet
diagram, and every branch line and label, arrow, commit, commit id, tag, and title of a git graph (drawn with the commit
ids that Mermaid generates from the same fixed sequence). A mindmap is laid out bit for bit as Mermaid lays it out when
it is given Mermaid's node sizes, and its drawing is checked against Mermaid's in the same way (see *Mindmaps: layout*
below). The known differences from Mermaid are:

- **Fonts.** Mermaid uses the fonts of the browser, so its pictures differ from these where Trebuchet MS is installed.
  Against Mermaid drawn with Liberation Sans the text widths agree to a fraction of a pixel.
- **Labels.** HTML labels are emulated with Mermaid's rules (a line box of 1.5 em, wrapping at `wrappingWidth`). Only
  the tags `b`, `strong`, `i`, `em`, `u`, `ins` (underlined), `br`, `img`, and `span` with a style are drawn; other
  tags are dropped with their
  text kept (`mermaid-html-tag-ignored`). Markdown labels support paragraphs, strong, and emphasis; links, tables, and
  strikethrough are plain text.
- **Icons, looks, and layouts.** Icons are not drawn, the `handDrawn` and `neo` looks are drawn classic (a mindmap
  too), and `elk` is laid out with dagre (each is reported, see the list above). A git graph draws the shadow of the
  `neo` look under its branch labels, as Mermaid does.
- **Interaction and animation.** `click`, `href`, `call`, tooltips, the `link` and `callback` of a class diagram, and
  the `click` of a state diagram or a gantt chart are ignored (the text of a gantt task with a `click` is still drawn
  bold, as in Mermaid); an animated edge is drawn as its first frame.
- **CSS.** `classDef`, `style`, `linkStyle`, and `themeCSS` honor only the declarations listed under *Styles*; there are
  no CSS animations. A `font-size` that text cannot be drawn at (zero, or more than 32768 pixels) is ignored with a
  `mermaid-style-ignored` warning and the inherited size is kept, and a `stroke-dasharray` with a dash longer than
  32768 pixels is drawn solid. A corner radius (`rx` or `ry`) in a `style`, a `classDef`, or `themeCSS` is ignored with
  a `mermaid-style-ignored` warning; the radii of Mermaid's own style sheet are drawn.
- **Security.** `securityLevel` changes nothing (no script ever runs), and the texts of class and state diagrams are
  always cleaned as at Mermaid's `strict` level. The links a diagram keeps as data (the `link` and `click ... href` of
  a class diagram, the `link` and `links` of a sequence participant, the `click` and `click ... href` of a state
  diagram, the `click ... href` of a gantt chart) are always checked as Mermaid's `strict` level checks them, with
  Mermaid's own link check (sanitize-url),
  even when the configuration asks for `loose`: a
  `javascript:`, `data:`, or `vbscript:` link, however it is encoded (character references, tabs or control characters
  inside the scheme, percent escapes), is kept only as `about:blank`. YAML anchors, aliases, and tags are refused,
  although Mermaid's YAML reader accepts them.
- **Errors.** For invalid text Mermaid draws an error picture; this package throws a located `MermaidSyntaxException`.
  A few graphs on which Mermaid itself fails (a subgraph that contains itself, a link to a subgraph that has no node, a
  subgraph also used as a node of another subgraph, a self-loop on a subgraph next to links into the subgraphs around
  it, two composite states that contain each other, a note on a state that appears nowhere before it, where Mermaid
  fails with "No such shape: undefined", a relationship to an entity named like a subgraph declared after it, and a
  relationship from a subgraph to an entity inside it) are a located `mermaid-render-failed`. The legacy `A(-text-)`
  shape, which Mermaid 11 cannot draw, is drawn as an ellipse.
- **Shapes.** The circles of the newer shapes are true circles where Mermaid draws rough.js curves (a few hundredths
  of a pixel).
- **Sequence diagrams.** Mermaid draws a broken sequence diagram or fails for an empty block (a block with no message
  or note inside), for `link` or `links` on an `actor`, `boundary`, `control`, or `entity` participant, and for a
  `properties` icon that is not text; these are a located `mermaid-render-failed` instead. `$$` math is drawn and
  measured as written (`mermaid-math-unsupported`), and `textPlacement: fo` (HTML labels) is drawn with the default
  placement. The color keywords and system colors of a `box` or a `rect` background take the values of headless Chrome
  in the light scheme (system colors depend on the platform in a browser). The width of a text is the advance of its
  glyphs grown to the pixels its first and last glyphs reach, as Chrome measures it; for fonts or sizes other than those
  of the reference diagrams, a width can differ by a pixel, which can move the margins by up to a pixel.
- **Class diagrams.** With `htmlLabels: false` the texts of a class box are SVG text, measured as Chrome measures
  them; Chrome's box of a few glyphs at the end of a text is a pixel wider, so such a class box can differ from
  Mermaid's by up to a pixel.
  Mermaid's fix-up of an SVG text that holds `&gt` (a generic) is not ported; the entities are decoded instead, which
  gives the same characters for a text of one line. `$$` math in a class text is drawn and measured as written, without
  a report. A `style` declaration outside the supported subset is reported at the first mention of the class, not at
  the `style` statement.
- **State diagrams.** Mermaid's legacy state renderer (`state.defaultRenderer` other than `dagre-wrapper` for a
  `stateDiagram`) is not ported: the diagram is drawn with the current renderer and reported as
  `mermaid-layout-unsupported` at the `state` key of the configuration. `Direction` is the last top-level `direction`
  statement, the one the diagram is laid out in, where Mermaid's `getDirection` gives the first. The last concurrent
  region of a composite state has the id `id-random-N` where Mermaid's id holds a random number; the id is never
  drawn. A `style` declaration outside the supported subset is reported at the first mention of the state.
- **Entity relationship diagrams.** Mermaid's markers clip the line at the edge of their view port, which hides half of
  the stroke at the tip; the clip is not modeled, so a tip can be half a stroke longer. With `htmlLabels: false` the
  texts of a table take the style sheet's label color (`nodeTextColor`, else `textColor`), where Chrome uses
  `textColor`; the two are the same in the built-in themes. The marker shapes of the `neo` look and the entity colors
  of the `redux` themes are not drawn (the look is reported, and the themes are not available). A `style` declaration
  outside the supported subset is reported at the first mention of the entity.
- **Pie charts.** The opacity of a slice (`pieOpacity`) is folded into its colors, so where the stroke of one slice
  overlaps another the colors can differ slightly; the enlargement of a highlighted slice is applied to its outline.
  A character that no font of the standard chain has is drawn as the missing-glyph box without the warning
  `mermaid-text-missing-glyph`.
- **Gantt charts: today.** Mermaid reads the clock of the browser; this package never reads a clock, and today is
  `MermaidRenderOptions.Now`. Without it the today line is not drawn (Mermaid draws it unless the chart says
  `todayMarker off`), and
  1970-01-01 is taken as today where a date needs it (an `after` or `until` id that no task has, a date without a
  year, month, or day); `mermaid-gantt-today-unavailable` reports it where it changes the picture. The `canvasnet`
  tool, the Viewer, and the Pandoc filter never set `Now`, so their gantt charts have no today line; give the dates in
  full to keep the warning away.
- **Gantt charts: dates.** Every date is in UTC, the same as Mermaid in a browser whose time zone is UTC, where
  Mermaid uses the time zone of the browser (with its daylight saving time), so a chart never changes with the
  machine. A start date that matches neither the `dateFormat` nor an ISO form (`2024-1-5` or `Jan 5 2024`, which
  browsers read in their own ways) is a located `mermaid-render-failed` "Invalid date", with a hint to write it as the
  `dateFormat` says; an end date that does not match the `dateFormat` is read as a duration, or else ends the task at
  its start, as in Mermaid, whose `getEndDate` has no ISO fallback. A `dateFormat` with the week (`w`, `ww`, `wo`,
  `gggg`) or zone name (`z`, `zzz`) tokens, whose dayjs plugins Mermaid does not load, fails as it does in Mermaid, as
  a located `mermaid-render-failed`.
- **Gantt charts: errors.** Mermaid fails, or draws a broken chart, for the `topAxis` statement, a task whose data
  holds only tags, a first task without a start, a task with more than three fields, `after` or `until` references
  that go in a circle (Mermaid draws its bars at no place), excluded days that never end (more than 10,000 in a row),
  and a section named like a JavaScript object member (`constructor`, `toString`) in compact mode; these are a
  located `mermaid-syntax-error` or `mermaid-render-failed` instead.
- **Gantt charts: drawing.** The chart is 784 pixels wide, the width Mermaid takes in the page of `mmdc`, unless
  `gantt.useWidth` is set; in a browser Mermaid takes the width of the page. The ticks keep d3's half-pixel offset at
  every scale. The opacity of the section rows and of the grid is folded into their colors, the turn of a milestone is
  applied to its outline, and the crisp edges of the grid are drawn antialiased. Mermaid's console warnings for a
  `tickInterval` that spans more than 10,000 of its intervals (the default ticks are drawn; exactly 10,000 draws
  10,001 ticks) and for excluded days over more
  than five years (they are not shaded) are reported as `mermaid-gantt-ticks-skipped` and
  `mermaid-gantt-excludes-skipped`. A character that no font of the standard chain has is drawn as the missing-glyph box
  without the warning `mermaid-text-missing-glyph`.
- **Mindmaps: layout.** A mindmap is laid out by a port of Mermaid's cose-bilkent layout, which is chaotic: a node
  size that differs in its last bit can move every node by hundreds of pixels. The layout makes no random choice
  (Mermaid's mindmap layout never draws a random number either), so there is no tie to settle differently, and it is
  the same on every machine. Given Mermaid's own node sizes it is bit-identical to Mermaid's, up to 1,016 nodes; from
  1,017 nodes a few node counts differ, because Chrome's `Math.pow` is not correctly rounded for them. The library's
  node sizes are Mermaid's in almost every case, but the arcs of a cloud or a bang node, which Chrome bounds in single
  precision, and the height of a multi-line SVG label can differ in the last bit, and then other nodes can move far.
- **Mindmaps: icons.** The icon of a node (`::icon(...)`) and a Font Awesome icon in a label (`fa:fa-...`) are not
  drawn and are reported (`mermaid-icon-unsupported`); Mermaid 11 does not draw mindmap icons either. An icon still
  gives an SVG label its background, as in Mermaid.
- **Mindmaps: other layouts.** A `layout` of `dagre`, `elk`, `tidy-tree`, or any other value, which `mmdc` can load as
  an extra layout, is reported (`mermaid-layout-unsupported`), and the mindmap is laid out with cose-bilkent.
  `mindmap.layoutAlgorithm` is accepted and has no effect, as in Mermaid.
- **Mindmaps: the empty mindmap.** A mindmap of the keyword alone has no view box in Mermaid; here it is the empty box
  grown by `mindmap.padding`, an empty picture of 20 by 20 pixels at the default padding.
- **Mindmaps: failures.** An `::icon(...)` or a `:::` class before the first node, where Mermaid fails with a script
  error, is a located `mermaid-syntax-error`; a layout that Mermaid's cose-bilkent cannot complete (huge node sizes)
  is a located `mermaid-render-failed`.
- **Mindmaps: limits.** The depth of a mindmap is bounded by `MaxNestingDepth`, where Mermaid has no limit, and the
  work of its layout by `MaxLayoutWork`: a mindmap of about 1,000 nodes or more can reach the default limit.
- **Packet diagrams: limits.** `MaxNodes` bounds the blocks and the parts that the rows split them into, so a range
  that Mermaid splits into thousands of rows (such as `0-99999999`) fails with `mermaid-limit-exceeded` at the default
  limits; with a raised limit, Mermaid's own cap of 10,000 rows is kept.
- **Packet diagrams: settings.** A packet setting of the wrong type is `mermaid-config-invalid` and ignored, where
  Mermaid computes with it (a string `paddingY` is joined as text). A fractional, zero, or negative `bitsPerRow` splits
  the blocks exactly as Mermaid splits them, and where Mermaid then fails with "Block start ... is greater than block
  end ...", the render is a located `mermaid-render-failed`. Every block is checked when the text is read, so an
  invalid block is always the `mermaid-syntax-error`, where Mermaid, which checks each block just before it splits
  it, can fail at an earlier split first.
- **Packet diagrams: texts.** A character that no font of the standard chain has is drawn as the missing-glyph box
  without the warning `mermaid-text-missing-glyph`.
- **Git graphs: commit ids.** A commit without an `id` is given an id of the same form as Mermaid's (its number, a
  dash, and seven hexadecimal digits, such as `0-eb28011`), but the digits come from a fixed pseudo-random sequence
  that starts again for every diagram, where Mermaid draws random digits in every render, so the picture is the same
  every time. The width of such an id, and so the place of its label, follows its digits.
- **Git graphs: limits.** `MaxNodes` counts the main branch, the branches, and the commits; `MaxLabelLength` also
  bounds the messages and tags that Mermaid composes for merges and cherry-picks (a chain of cherry-picks of
  cherry-picks makes them longer each time) and the cleaned texts; `MaxLayoutWork` bounds the search of every arrow for
  the commits it passes. A git graph of more than about 650 commits in one direction is larger than
  `Surface.MaxDimension` at its natural size, so it needs a smaller `Scale` or the sized `Render` overload.
- **Git graphs: settings and failures.** A git graph setting of the wrong type is `mermaid-config-invalid` and
  ignored. The main branch name and order of the text's own configuration are used when the text is read; a site
  configuration (`MermaidRenderOptions.Config`) that changes them runs the statements again when the diagram is drawn,
  and an operation that then fails is a located `mermaid-render-failed` with Mermaid's message (a text that checks out
  a main branch named only by the site configuration fails when it is read). Where Mermaid's renderer fails
  ("Closest parent not found for commit ...", for a commit id used twice in a bottom-to-top graph with
  `parallelCommits`), the render is a located `mermaid-render-failed`.
- **Git graphs: texts.** A character that no font of the standard chain has is drawn as the missing-glyph box without
  the warning `mermaid-text-missing-glyph`. The width of a commit id or tag follows the rule of *Labels* above, which
  differs from Chrome's by up to a pixel for a few glyphs at a few sizes (such as a 10-pixel id that ends in `D`), so
  its label or tag can be up to a pixel narrower. A branch name keeps its spaces, and an empty row of a branch name
  takes no room, as in Chrome.
- **Git graphs: repeated commit ids.** A commit whose `id` is used again replaces the earlier commit, as in Mermaid,
  which only logs a warning; nothing is reported.
- **Pictures.** A picture that cannot be loaded leaves the node's frame (Mermaid fails the whole render).
- **Background and size.** The background is transparent by default (as the SVG is), and `useMaxWidth` has no meaning
  for a picture of a fixed size.
- **Themes.** `neo`, `neo-dark`, and `redux` are not available.
- **Limits.** `MaxNodes`, `MaxNestingDepth`, `MaxLabelLength`, `MaxLayoutWork`, `MaxImages`, and `MaxPaintedPixels`
  have no Mermaid equivalent; a gantt chart's date passes, excluded days, and ticks, a mindmap's layout steps, a
  packet diagram's blocks, row parts, and texts, and a git graph's commits, arrows, lanes, and texts are charged to
  `MaxLayoutWork`.
- **Version.** The target is the Mermaid version pinned in the repository's `package.json`; later Mermaid versions are
  not followed automatically.

### Mermaid Third-Party Attribution

`DemaConsulting.CanvasNet.Mermaid` is **derived with attribution**: to draw diagrams the way Mermaid draws them, its
preprocessing, diagram detection, flowchart, sequence, class, state, entity relationship, pie, gantt, mindmap, packet,
and git graph parsers and models, configuration defaults, themes, shapes, edges, labels, time axes, and layouts are
ports of these projects (all MIT unless stated):

- **mermaid** (Copyright (c) 2014 - 2022 Knut Sveidqvist): the preprocessing, detectors, flowchart grammar and
  database, configuration and the five themes, the shapes, clusters, edges, markers, and label rules of its renderer,
  the sequence grammar, database, renderer, drawing functions, and style sheet, the class grammar, database, class box,
  markers, and style sheet, the state grammar, database, data fetcher, state shapes, and style sheet, the entity
  relationship grammar, database, entity box, markers, and style sheet, the pie database, renderer, and style sheet,
  the gantt grammar, database, renderer, and style sheet, the mindmap grammar, database, renderer, shapes, style sheet,
  and cose-bilkent setup, the packet database, renderer, and style sheet, the git graph database, renderer, and style
  sheet, and the text utilities they use;
- **@mermaid-js/parser** (Copyright (c) 2023 Yokozuna59): the pie, packet, and git graph grammars, the git graph token
  builder, and their value converters;
- **Langium** (Copyright 2021 TypeFox GmbH): the token order and the string and number conversion of the pie, packet,
  and git graph parsers;
- **dagre-d3-es**, derived from **dagre** and **graphlib** (Copyright (c) 2012-2014 Chris Pettitt and the dagre-es
  contributors): the graph and the layered layout (in the `DemaConsulting.CanvasNet.Layout` package that this package
  uses) and the node intersections;
- **layout-base** (Copyright (c) 2019 iVis@Bilkent) and **cose-base** (Copyright (c) 2019 - present, iVis@Bilkent):
  the force-directed layout of mindmaps;
- **cytoscape-cose-bilkent** (Copyright (c) 2016-2018, The Cytoscape Consortium) and **cytoscape** (Copyright (c)
  2016-2026, The Cytoscape Consortium): the layout options of mindmaps and the points of their edges;
- **js-yaml** (Copyright (C) 2011-2015 by Vitaly Puzrin): the YAML reader of the frontmatter and shape data;
- **khroma** (Copyright (c) 2019-present Fabio Spampinato, Andrew Maney): the color functions of the themes;
- **lodash** (Copyright OpenJS Foundation and other contributors): the sort and extremum rules the layout depends on
  (in the `DemaConsulting.CanvasNet.Layout` package) and the merge of the configuration;
- **marked** (Copyright (c) 2018+, MarkedJS; Copyright (c) 2011-2018, Christopher Jeffrey): the Markdown of labels;
- **dayjs** (Copyright (c) 2018-present, iamkun): the date parsing, formatting, and arithmetic of gantt charts;
- **d3** (ISC, Copyright 2010-2023 Mike Bostock): d3-shape and d3-path for the edge curves and the pie slices,
  d3-scale for the pie colors and the gantt time scale, and d3-time, d3-time-format, d3-array, d3-interpolate, and
  d3-axis for the gantt time axis;
- **sanitize-url** (`@braintree/sanitize-url`, Copyright (c) 2017 Braintree): the check of the links that class,
  sequence, state, and gantt diagrams keep, which are never drawn.

The license texts ship in the NuGet packages under `licenses/` (also for the `canvasnet` tool, which bundles the
assembly), and `src/DemaConsulting.CanvasNet.Mermaid/third-party/README.md` records what was ported, from which version,
and by which unit (for the graph and the layered layout, `src/DemaConsulting.CanvasNet.Layout/third-party/README.md`).
The package is **not affiliated with, endorsed by, or promoted by** the Mermaid project or the authors of these
libraries; the names are used only to describe the language that is implemented.

### SVG Output

A diagram of any drawn type can also be written as **SVG** instead of pixels: `canvasnet render flow.mmd -o flow.svg`
(the extension selects it; see *Writing SVG* in the tool guide). The package builds the scene that `Render` paints into
the public SVG document model of the `DemaConsulting.CanvasNet.Svg` package (see *SVG document model* in the SVG
package guide), which this package now references, and writes it with `SvgDocument.ToSvgString`; the export itself
(`MermaidDocument.RenderSvg`) is `internal`, so the tool is the way to reach it today.

- **Paths.** Every shape, edge, and marker that the renderer fills or strokes is a `path` with its geometry, `fill`,
  `fill-rule` (when even-odd), `stroke`, `stroke-width`, `stroke-linecap` and `stroke-linejoin` (where they are not the
  defaults of SVG), and `stroke-dasharray` and `stroke-dashoffset` (in the units of the diagram; a pattern that the
  painter draws solid, because it is finer than a quarter pixel or would make too many dashes, is written solid too),
  and its role as the class (`mermaid-node`, `mermaid-edge`, and so on); a group of the scene is a `g` with its
  `translate`. What the painter does not draw (a transparent paint, a stroke of no width, a coordinate that is not
  finite or beyond 32,768 pixels) is not written either.
- **Text.** A line of text is a `text` element on its baseline with `xml:space="preserve"`; a line of one run keeps the
  anchor of the diagram as `text-anchor`, and a line of several runs has one `tspan` per run with an explicit `x` (the
  start that the measured advances give), the font, and the color of the run, so the consumer's kerning and shaping
  cannot move a run. The `font-family` is the face the text was measured with (Mermaid's default stack resolves to
  Liberation Sans), then its usual installed equivalents, then a CSS generic family:
  `'Liberation Sans', Arial, Helvetica, sans-serif`, `'Liberation Serif', 'Times New Roman', Times, serif`,
  `'Liberation Mono', 'Courier New', Courier, monospace`, or, for a list that names Montserrat or Noto Sans, that family
  first and then the Liberation Sans chain, with `font-size`, `font-weight` (the weight of the face that was drawn: 700
  for Bold, 300 for the Light face of Montserrat), `font-style`, and `fill`; the stroke of a line is the stroke of its
  runs. An underline is a thin `path` bar of the geometry the painter draws, not a `text-decoration`, whose position is
  the consumer's choice; a rotated line (the commit labels of a git graph) is a `g` that turns about its pivot. A
  character that XML cannot carry (a control character or an unpaired surrogate), in a line of text or in the title, is
  written as U+FFFD and reported as `mermaid-text-missing-glyph`.
- **Shadows.** The drop shadow of a box (the boxes of a sequence diagram, the neo look of a git graph) is an
  `feDropShadow` filter in a `defs` that the path refers to, with the offset, the blur, and the color of the diagram and
  a region that holds the shape and its shadow.
- **Pictures.** The pictures of the nodes (see *Pictures in Nodes*) are embedded as PNG `data:` images of the device
  size of their box, so the SVG does not depend on a file next to it; the pixels of the pictures count against
  `MermaidLimits.MaxPaintedPixels`, and a picture that cannot be written is reported as `mermaid-image-unresolved` and
  not written.
- **Document.** The root is `width` by `height` pixels with a matching `viewBox`, the size `Render` gives the surface
  for the same options (`Scale` or an exact size). The diagram's coordinates are kept inside one `g` whose `transform`
  is the placement of the picture (omitted when it is the identity). The picture is **transparent** unless the options
  give a background, as Mermaid's own SVG is, in which case it is the first rectangle. The accessibility title of the
  diagram (else its title) is the `title` of the SVG. Feature positions are not reported (they are positions in the
  pixels of a surface).
- **Reports and limits.** The reports of the call, the strict policy, and the limits of the layout are those of `Render`
  (the export lays the diagram out and reports exactly as a render does); the limit on painted pixels counts only the
  embedded pictures. A scene item of a kind with no SVG form would fail with `mermaid-render-failed` rather than be
  dropped; every item this version draws has a form.
- **Fonts.** The text is real text in the named fonts, so its appearance in another viewer depends on the fonts
  installed there: the position of every run of a line of several runs is kept, but another font has other shapes and
  widths. The SVG renderer of CanvasNet resolves the Liberation names to the standard fonts, so it draws what `Render`
  draws.
- **Parity.** A test draws every diagram of the test corpus (the reference fixtures of the ten drawn diagram types, 179
  in all, and the 24 diagrams of the gallery) the raster way, writes the SVG, draws it with `SvgCodec`, and compares the
  pixels at the natural scale, at scale 2.5 over a background, and fitted into a box. With the same curve flattening in
  both renderers, no more than one pixel in a thousand differs by more than two levels of a color channel, with one
  stated exception: the SVG renderer blurs a drop shadow about twice as wide as Mermaid and the painter do (it takes
  the box size of the specification's approximation as a radius), so the four diagrams that have a shadow are compared
  without it. The production painter flattens curves at 0.1
  pixel and the SVG renderer at 0.25 pixel, so the glyph edges and the rounded corners of the two pictures differ by up
  to about 75 levels on the edge pixels (at most about 4% of the pixels of a picture); a second test bounds that
  difference.

### Using As An Embedded Image

`MermaidImageSource` is the image source of this package for `.mmd` and `.mermaid` files. With it a document that links
to a diagram (an SVG `<image href="flow.mmd">`, a picture of a Markdown document) draws the diagram through a
`FolderImageResolver` of the core package, or `CanvasNetViewer.CreateImageResolver` of the Viewer package, which
includes it. The diagram is laid out afresh at the size of its placement, on a transparent background, and its own
pictures load through the resolver of the diagram's own file, so they share the budgets and the file-access policy of
the whole render. Warnings are returned as notes of the source `mermaid` with the code `mermaid-warning` (the specific
`mermaid-*` code is in `Detail`), and unsupported features as notes whose code is the feature.

The source declares one fragment parameter, `theme`: `flow.mmd#theme=dark` sets the site theme like
`MermaidRenderOptions.Theme` (a theme the diagram sets itself still wins). A value that is not a theme refuses the
link with `image-fragment-invalid`, and any other parameter is the warning `image-fragment-unknown-parameter`.

```csharp
// An SVG document that links to diagrams, drawn through the resolver
var resolver = new FolderImageResolver("assets", [new MermaidImageSource()]);
var options = new SvgLoadOptions { ImageResolver = resolver };
using var surface = SvgCodec.Load("assets/diagram.svg", 800, 600, fonts: null, options);
```

## Examples

### Example 52: Rendering a Mermaid Flowchart

```csharp
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Mermaid;

// MermaidDocument.Open("order.mmd") would read the same text from a file
var diagram = MermaidDocument.Parse("""
    ---
    title: Order flow
    ---
    flowchart LR
        start([New order]) --> stock{In stock?}
        stock -- yes --> pack[Pack the order]
        stock -- no --> reorder[/Reorder/]
        reorder --> stock
        subgraph ship [Shipping]
            pack --> send((Send))
        end
    """);

// The document describes the text
Console.WriteLine($"{diagram.DiagramType} {diagram.Direction}");     // Output: flowchart LR
Console.WriteLine(diagram.Title);                                     // Output: Order flow
Console.WriteLine($"{diagram.NodeCount} nodes, {diagram.EdgeCount} edges, {diagram.SubgraphCount} subgraph");
                                                                      // Output: 5 nodes, 5 edges, 1 subgraph

// Measure lays the diagram out without drawing; Render draws it sharply at twice the size over white
MermaidSize natural = diagram.Measure();
Console.WriteLine($"{natural.Width}x{natural.Height}");               // Output: 674x286
var white = new Rgba32(255, 255, 255, 255);
using var picture = diagram.Render(new MermaidRenderOptions { Scale = 2, Background = white });
PngCodec.Save(picture, "order-flow.png");                             // 1348x572 pixels

// Fit the diagram into a fixed box: it is scaled uniformly and centered
using var thumbnail = diagram.Render(320, 160, new MermaidRenderOptions { Background = white });
PngCodec.Save(thumbnail, "order-flow-thumbnail.png");
```

### Example 53: Mermaid Errors, Unsupported Features, and Strict Mode

```csharp
using DemaConsulting.CanvasNet.Mermaid;

// A grammar error is located in the original text and carries a hint
try
{
    MermaidDocument.Parse("flowchart LR\n    A[a [b] c] --> B\n", new MermaidOpenOptions { SourceName = "bad.mmd" });
}
catch (MermaidSyntaxException ex)
{
    Console.WriteLine($"{ex.Code} at {ex.Location}");  // Output: mermaid-syntax-error at bad.mmd:2:9
    Console.WriteLine(ex.Hint);                        // Output: close the label with the bracket that matches ...
}

// A known type that this version does not draw opens, is reported, and gives an empty picture
var journey = MermaidDocument.Parse("journey\n    title Ducks\n");
Console.WriteLine($"{journey.DiagramType} {journey.IsSupported}");    // Output: journey False
var reports = new List<MermaidUnsupportedFeature>();
using var empty = journey.Render(new MermaidRenderOptions { UnsupportedFeatureHandler = reports.Add });
Console.WriteLine($"{reports[0].Feature} {empty.Width}x{empty.Height}");
                                                                      // Output: mermaid-diagram-unsupported 16x16

// An icon is left out and reported; strict mode makes it an error
var icons = MermaidDocument.Parse("flowchart LR\n    car[fa:fa-car Car] --> road[Road]\n");
try
{
    using var strict = icons.Render(new MermaidRenderOptions { ThrowOnUnsupportedFeature = true });
}
catch (MermaidUnsupportedFeatureException ex)
{
    Console.WriteLine(ex.Feature);                                    // Output: mermaid-icon-unsupported
}
```

### Example 54: Themes, Configuration, and Limits for a Mermaid Diagram

```csharp
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Mermaid;

var diagram = MermaidDocument.Open("pipeline.mmd");
var options = new MermaidRenderOptions
{
    Theme = "dark",                                                    // like mmdc -t dark
    Config = """{ "flowchart": { "curve": "linear", "nodeSpacing": 30 } }""",   // like mmdc -c
    Background = new Rgba32(0x33, 0x33, 0x33, 255),
    Limits = new MermaidLimits { MaxNodes = 200, MaxLayoutWork = 5_000_000 },
    WarningHandler = warning => Console.Error.WriteLine(warning),     // file:line:column: code: message
};
using var picture = diagram.Render(options);
PngCodec.Save(picture, "pipeline-dark.png");
```

A key that Mermaid does not define is a warning (its `Hint` names the nearest key when one is close), and the rest of
the configuration still applies:

```text
flow.mmd:4:5: mermaid-config-unknown-key: 'flowchart.nodeSpace' in the frontmatter is not a configuration key Mermaid
accepts there; it is ignored
```

### Example 55: A Mermaid Diagram with Pictures

A diagram whose nodes show an OpenSCAD model, an SVG picture, and a Vega-Lite chart that lie next to it
(`examples/mermaid-pictures.mmd`, `bracket.scad`, `swatch.svg`, and `stall-sales.vl.json`). The library asks the
resolver for each link; the tool, the Viewer, and the Pandoc filter wire the same resolver rooted at the folder of the
diagram.

```csharp
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Mermaid;
using DemaConsulting.CanvasNet.Viewer;

var diagram = MermaidDocument.Open("examples/mermaid-pictures.mmd");
var options = new MermaidRenderOptions
{
    ImageResolver = CanvasNetViewer.CreateImageResolver("examples"),  // links resolve relative to this folder
    WarningHandler = warning => Console.WriteLine(warning),          // a picture that was not drawn is a warning
};
using var picture = diagram.Render(options);
PngCodec.Save(picture, "pictures.png");
```

```markdown
![Pictures in nodes](examples/mermaid-pictures.mmd){scale=2 width=80%}
```

![Pictures in nodes](examples/mermaid-pictures.mmd){scale=2 width=80%}

### Example 56: Embedding a Mermaid Diagram in an SVG

Example 55 in the other direction: an SVG document shows diagrams next to a model and a chart. Any SVG
`<image href>` can name a `.mmd` or `.mermaid` file, and a fragment such as `#theme=dark` chooses the diagram's theme
(see *Using As An Embedded Image*). The pictures inside a diagram are found relative to the `.mmd` file, not to the
SVG. All the nesting goes through the one resolver of the render: every link is resolved relative to the file that
contains it, under the file-access policy of the render, and shares its budgets, nesting is limited in depth, and a file
that embeds itself is cut as a cycle.

`examples/composition-dashboard.svg` has four panels: the flowchart of Example 55 (which itself shows `bracket.scad`,
`swatch.svg`, and `stall-sales.vl.json`), the OpenSCAD model `bracket.scad`, the sequence diagram
`mermaid-sequence-blocks.mmd` in the forest theme, and the Vega-Lite chart `stall-sales.vl.json`:

```xml
<image x="30" y="92" width="500" height="190" href="mermaid-pictures.mmd"/>
<image x="570" y="92" width="300" height="190" href="bracket.scad"/>
<image x="30" y="342" width="500" height="190" href="mermaid-sequence-blocks.mmd#theme=forest"/>
<image x="570" y="342" width="300" height="190" href="stall-sales.vl.json"/>
```

The tool and the Viewer draw it through that resolver, with no warning even under `--strict`:

```text
canvasnet render docs/user_guide/examples/composition-dashboard.svg --strict --scale 2 -o dashboard.png
```

In a Pandoc document, link the SVG as a picture. The Pandoc filter sees that it links diagrams, models, and charts that
the writer cannot draw, and runs `canvasnet flatten`: the copy it links replaces only those links with the pictures,
diagrams (this one included) as vector graphics spliced in with their text as text and the rest as PNG pictures
drawn at the size of their placement in the drawing at its natural size, times `scale` (the width the picture takes on
the page does not change them), so the frame, the panels, and the titles stay vector. An SVG that links no such file is
left to the writer as before.

```markdown
![Release dashboard](examples/composition-dashboard.svg){scale=2 width=100%}
```

PrintMark, which compiles this guide, can draw this composite drawing only as pixels, so the picture below is the PNG
that `canvasnet render` draws from it at scale 2.

![Release dashboard](generated/composition-dashboard.png){width=100%}

### Example 57: Drawing a Mermaid Diagram in a Pandoc Document

The Pandoc filter `docs/filters/canvasnet.lua` draws a picture whose file is a `.mmd` or `.mermaid` diagram, and a
fenced code block of class `mermaid` written in the document itself. The block reads the attributes of a `.mmd` picture
(`size`, `scale`, `background`, and `theme`); `caption` makes it a figure, and every other attribute stays on the
picture:

````markdown
```{.mermaid caption="A deployment, drawn from a code block" theme=forest scale=2 width=60%}
flowchart LR
    commit[Commit] --> ci{CI green?}
    ci -- yes --> deploy([Deploy])
    ci -- no --> fix[Fix] --> commit
```
````

```{.mermaid caption="A deployment, drawn from a code block" theme=forest scale=2 width=60%}
flowchart LR
    commit[Commit] --> ci{CI green?}
    ci -- yes --> deploy([Deploy])
    ci -- no --> fix[Fix] --> commit
```

A plain ` ```mermaid ` block works the same way, without a caption. The text of a block is written to the filter's
cache folder and drawn from there, so a diagram that shows pictures must be a `.mmd` file of its own (as in Example
55). A block or a `.mmd` picture of a type that this version does not draw (`journey`, `timeline`, ...) is
left as written, so the document shows its code, and the tool's message is a Pandoc warning; no other filter draws it.

### Example 58: The Mermaid Gallery

The gallery is a set of small flowcharts, sequence diagrams, class diagrams, state diagrams, entity relationship
diagrams, pie charts, gantt charts, mindmaps, packet diagrams, and git graphs that together use the major features of
the package.
Every diagram is **original to this repository**, lies in `docs/user_guide/examples` as `mermaid-*.mmd`, and is drawn
below by the Pandoc filter, so the pictures are always those of the version of the library that built this guide. A
test (`MermaidGalleryTests`) renders every file with `ThrowOnUnsupportedFeature = true` and fails on any warning, so a
diagram of the gallery cannot use a feature that is only reported. The same files can be drawn with the tool, for
example `canvasnet render docs/user_guide/examples/mermaid-shapes.mmd --strict --scale 2 -o shapes.png`.

*Shapes.* The bracket shapes and two named shapes, with a frontmatter title and labeled links:

![Shapes of a release](examples/mermaid-shapes.mmd){scale=2 width=100%}

*Links.* Open, dotted, and thick links, circle and cross heads, two heads, a longer link, a self-loop, and an invisible
link that keeps two nodes in one rank:

![Kinds of links](examples/mermaid-links.mmd){scale=2 width=80%}

*Subgraphs.* Nested subgraphs, one with its own direction, and links to and from a subgraph:

![Nested subgraphs](examples/mermaid-subgraphs.mmd){scale=2 width=60%}

*Styles.* `classDef`, `class`, `:::`, `style`, and `linkStyle` with a color, a width, and a dash pattern:

![Styled nodes and links](examples/mermaid-styles.mmd){scale=2 width=70%}

*Labels.* A Markdown label, a long label wrapped at `wrappingWidth`, a two-line edge label, and entity codes:

![Labels](examples/mermaid-labels.mmd){scale=2 width=40%}

*A theme of your own.* The `base` theme with `themeVariables` and a `stepAfter` curve, all from the frontmatter:

![A custom theme](examples/mermaid-theme.mmd){scale=2 width=90%}

*The same diagram in another theme.* The `theme` attribute of the filter (the `--theme` option of the tool) applies
the `dark` theme to the subgraphs diagram, over a dark background:

![The dark theme](examples/mermaid-subgraphs.mmd){theme=dark background=#333333 scale=2 width=60%}

*Sequence blocks.* A frontmatter title, an activation, `loop`, `alt` and `else`, `opt`, `par` and `and`, a `rect`
background inside a loop, an asynchronous message, and a note over two participants:

![Sequence blocks](examples/mermaid-sequence-blocks.mmd){scale=2 width=80%}

*Participant types.* The eight participant types, two boxes with a color and a title, a self message, and a
participant that is created and destroyed. PrintMark, which compiles this guide, draws the shadows of the participants
only as pixels, so the picture is the PNG that `canvasnet render` draws at scale 2:

![Participant types](generated/mermaid-sequence-participants.png){width=100%}

*Sequence arrows.* `autonumber`, solid and dotted arrows, open, cross, and two-headed arrows, a half arrowhead, central
connections, and a note that wraps, in the `forest` theme without the mirrored participants:

![Sequence arrows](examples/mermaid-sequence-arrows.mmd){scale=2 width=70%}

*Class relations.* Every kind of relation with a label, a two-way relation, a cardinality at both ends, and a lollipop
interface, from left to right:

![Kinds of relations](examples/mermaid-class-relations.mmd){scale=2 width=100%}

*Namespaces, notes, and styles.* A dotted namespace name (two nested namespaces), a namespace with a label, an
annotation, the visibilities, a generic, a static and an abstract method, a note, `classDef` with `:::`, `style`, and
`hideEmptyMembersBox`:

![Namespaces and styles](examples/mermaid-class-namespaces.mmd){scale=2 width=70%}

*Composite states.* A choice, a composite state with its own direction and a fork and a join inside, and a composite
state with two concurrent regions:

![Composite states](examples/mermaid-state-composite.mmd){scale=2 width=70%}

*Notes, descriptions, and styles.* A state with a title and a description, a self transition, a note on one line and a
note of two lines, `classDef` with `:::` and `class`, and `style`, in the `forest` theme:

![Notes and styles](examples/mermaid-state-notes.mmd){scale=2 width=80%}

*Keys and attributes.* Tables with types, keys (`PK`, `FK`, `UK`, and `PK, FK`), and comments, an alias, a generic
type, `classDef` with `:::`, and `style`:

![Keys and attributes](examples/mermaid-er-keys.mmd){scale=2 width=70%}

*Cardinalities.* Every cardinality as symbols on identifying and non-identifying lines, and as words with `to` and
`optionally to`, in two subgraphs, from left to right (Mermaid lays the last subgraph out first):

![Cardinalities](examples/mermaid-er-cardinality.mmd){scale=2 width=90%}

*A pie chart.* `showData`, a title, accessibility texts, decimal values, and a slice under 1% that only the legend
shows:

![A pie chart](examples/mermaid-pie.mmd){scale=2 width=70%}

*A donut.* The `base` theme with its own slice colors and strokes, a hole in the middle, the labels moved out, the
legend at the bottom, and a highlighted slice, all from the frontmatter:

![A donut](examples/mermaid-pie-donut.mmd){scale=2 width=50%}

*A project plan.* Three sections, `done`, `active`, and `crit` tasks, `after` and `until` references, a milestone, a
vertical marker, excluded weekends, and weekly ticks on Mondays with an `axisFormat` of their own:

![A project plan](examples/mermaid-gantt.mmd){scale=2 width=100%}

*Compact mode.* Times of day with a `dateFormat` and an `axisFormat`, durations in minutes and hours, the tasks of
each room on as few rows as keep them apart, a top axis, and a task with a link (drawn bold), in the `forest` theme:

![Compact mode](examples/mermaid-gantt-compact.mmd){scale=2 width=100%}

*A mindmap.* A circle root, four branches in the colors of their sections, default nodes with the line under them,
three levels of indentation, and a Markdown label in bold:

![A mindmap](examples/mermaid-mindmap.mmd){scale=2 width=90%}

*Mindmap shapes.* A hexagon root and every other node shape (a rectangle, a rounded rectangle, a circle, a cloud, a
bang, and a default node), with a Markdown string in a rectangle:

![Mindmap shapes](examples/mermaid-mindmap-shapes.mmd){scale=2 width=90%}

*A packet diagram.* A message header of sixteen bits to a row, from the frontmatter: ranges, `+N` blocks, single bits,
a block split across two rows, a comment, accessibility texts, and the frontmatter title drawn below the rows:

![A packet diagram](examples/mermaid-packet.mmd){scale=2 width=60%}

*A git graph.* Two features made side by side from top to bottom, from the frontmatter: a renamed main branch, branch
orders, parallel commits, a highlighted and a reversed commit, a cherry-pick, merges with tags, a generated commit id,
and the frontmatter title:

![A git graph](examples/mermaid-gitgraph.mmd){scale=2 width=50%}

### Example 59: Rendering a Mermaid Sequence Diagram

A sequence diagram is opened, measured, and drawn exactly like a flowchart. Its counts are the participants, the
messages, and the boxes, and it has no direction:

```csharp
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Mermaid;

var diagram = MermaidDocument.Parse("""
    ---
    title: Checkout
    ---
    sequenceDiagram
        autonumber
        actor Buyer
        participant Shop
        participant Bank as Payment provider
        Buyer->>+Shop: Place the order
        Shop->>Bank: Charge the card
        alt Card accepted
            Bank-->>Shop: Approved
            Shop-->>Buyer: Order confirmed
        else Card declined
            Bank-->>Shop: Declined
            Shop-->>Buyer: Try another card
        end
        deactivate Shop
        Note over Buyer,Shop: The receipt is sent by email
    """);

Console.WriteLine($"{diagram.DiagramType} {diagram.Direction ?? "-"}");   // Output: sequence -
Console.WriteLine(diagram.Title);                                         // Output: Checkout
Console.WriteLine($"{diagram.NodeCount} participants, {diagram.EdgeCount} messages, {diagram.SubgraphCount} boxes");
                                                                          // Output: 3 participants, 6 messages, 0 boxes

MermaidSize natural = diagram.Measure();
Console.WriteLine($"{natural.Width}x{natural.Height}");                   // Output: 650x622
var white = new Rgba32(255, 255, 255, 255);
using var picture = diagram.Render(new MermaidRenderOptions { Theme = "forest", Scale = 2, Background = white });
PngCodec.Save(picture, "checkout.png");                                   // 1300x1244 pixels
```

The same text in a Pandoc document, drawn by the filter in the `forest` theme:

```{.mermaid caption="A checkout, drawn from a code block" theme=forest scale=2 width=70%}
---
title: Checkout
---
sequenceDiagram
    autonumber
    actor Buyer
    participant Shop
    participant Bank as Payment provider
    Buyer->>+Shop: Place the order
    Shop->>Bank: Charge the card
    alt Card accepted
        Bank-->>Shop: Approved
        Shop-->>Buyer: Order confirmed
    else Card declined
        Bank-->>Shop: Declined
        Shop-->>Buyer: Try another card
    end
    deactivate Shop
    Note over Buyer,Shop: The receipt is sent by email
```

### Example 60: Rendering a Mermaid Class Diagram

A class diagram is opened, measured, and drawn exactly like a flowchart. Its counts are the classes, the relations,
and the namespaces; a note is not counted:

```csharp
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Mermaid;

var diagram = MermaidDocument.Parse("""
    ---
    title: Library
    ---
    classDiagram
        class Item {
            <<abstract>>
            +String title
            +int year
            +isAvailable() bool
            +describe()* String
        }
        class Book {
            +String isbn
            +int pages
        }
        class Member {
            +String name
            -List~Loan~ loans
            +borrow(Item item) Loan
        }
        class Loan {
            +Date due
            +renew(int days) bool
            +count()$ int
        }
        Item <|-- Book
        Member "1" --> "*" Loan : holds
        Loan "*" --> "1" Item : lends
        note for Loan "Due in three weeks"
    """);

Console.WriteLine($"{diagram.DiagramType} {diagram.Direction}");          // Output: class TB
Console.WriteLine(diagram.Title);                                         // Output: Library
Console.WriteLine($"{diagram.NodeCount} classes, {diagram.EdgeCount} relations, {diagram.SubgraphCount} namespaces");
                                                                          // Output: 4 classes, 3 relations, 0 namespaces

MermaidSize natural = diagram.Measure();
Console.WriteLine($"{natural.Width}x{natural.Height}");                   // Output: 454x957
var white = new Rgba32(255, 255, 255, 255);
using var picture = diagram.Render(new MermaidRenderOptions { Scale = 2, Background = white });
PngCodec.Save(picture, "library.png");                                    // 908x1914 pixels
```

The same text is the `class` example of the help cards (the library's `CanvasNetHelp`, and
`canvasnet help mermaid --example class`), and the Pandoc filter draws it from a code block:

```{.mermaid caption="A library, drawn from a code block" scale=2 width=50%}
---
title: Library
---
classDiagram
    class Item {
        <<abstract>>
        +String title
        +int year
        +isAvailable() bool
        +describe()* String
    }
    class Book {
        +String isbn
        +int pages
    }
    class Member {
        +String name
        -List~Loan~ loans
        +borrow(Item item) Loan
    }
    class Loan {
        +Date due
        +renew(int days) bool
        +count()$ int
    }
    Item <|-- Book
    Member "1" --> "*" Loan : holds
    Loan "*" --> "1" Item : lends
    note for Loan "Due in three weeks"
```

### Example 61: Rendering a Mermaid State Diagram

A state diagram is opened, measured, and drawn exactly like a flowchart. Its counts are the states (the start and end
states included), the transitions, and the composite states; a note is not counted:

```csharp
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Mermaid;

var diagram = MermaidDocument.Parse("""
    ---
    title: Order
    ---
    stateDiagram-v2
        [*] --> Placed
        Placed --> Paid : pay
        Placed --> Cancelled : cancel
        state Shipping {
            [*] --> Packed
            Packed --> Sent
            Sent --> [*]
        }
        Paid --> Shipping : ship
        Shipping --> Delivered
        Delivered --> [*]
        Cancelled --> [*]
        note right of Paid : confirmed by the bank
    """);

Console.WriteLine($"{diagram.DiagramType} {diagram.Direction}");          // Output: state TB
Console.WriteLine(diagram.Title);                                         // Output: Order
Console.WriteLine($"{diagram.NodeCount} states, {diagram.EdgeCount} transitions, {diagram.SubgraphCount} composite");
                                                                          // Output: 10 states, 10 transitions, 1 composite

MermaidSize natural = diagram.Measure();
Console.WriteLine($"{natural.Width}x{natural.Height}");                   // Output: 558x969
var white = new Rgba32(255, 255, 255, 255);
using var picture = diagram.Render(new MermaidRenderOptions { Scale = 2, Background = white });
PngCodec.Save(picture, "order-states.png");                               // 1116x1938 pixels
```

The same text is the `state` example of the help cards (the library's `CanvasNetHelp`, and
`canvasnet help mermaid --example state`), and the Pandoc filter draws it from a code block:

```{.mermaid caption="The states of an order, drawn from a code block" scale=2 width=50%}
---
title: Order
---
stateDiagram-v2
    [*] --> Placed
    Placed --> Paid : pay
    Placed --> Cancelled : cancel
    state Shipping {
        [*] --> Packed
        Packed --> Sent
        Sent --> [*]
    }
    Paid --> Shipping : ship
    Shipping --> Delivered
    Delivered --> [*]
    Cancelled --> [*]
    note right of Paid : confirmed by the bank
```

### Example 62: Rendering a Mermaid Entity Relationship Diagram

An entity relationship diagram is opened, measured, and drawn exactly like a flowchart. Its counts are the entities,
the relationships, and the subgraphs:

```csharp
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Mermaid;

var diagram = MermaidDocument.Parse("""
    ---
    title: Lending
    ---
    erDiagram
        MEMBER ||--o{ LOAN : borrows
        BOOK ||--o{ LOAN : "lent in"
        AUTHOR }|--|{ BOOK : writes
        MEMBER {
            int id PK
            string name
            string email UK "for reminders"
        }
        LOAN {
            int member FK
            string isbn FK
            date due
        }
        BOOK {
            string isbn PK "the book number"
            string title
        }
    """);

Console.WriteLine($"{diagram.DiagramType} {diagram.Direction}");          // Output: er TB
Console.WriteLine(diagram.Title);                                         // Output: Lending
Console.WriteLine($"{diagram.NodeCount} entities, {diagram.EdgeCount} relationships, {diagram.SubgraphCount} subgraphs");
                                                                          // Output: 4 entities, 3 relationships, 0 subgraphs

MermaidSize natural = diagram.Measure();
Console.WriteLine($"{natural.Width}x{natural.Height}");                   // Output: 762x691
var white = new Rgba32(255, 255, 255, 255);
using var picture = diagram.Render(new MermaidRenderOptions { Scale = 2, Background = white });
PngCodec.Save(picture, "lending.png");                                    // 1524x1382 pixels
```

The same text is the `er` example of the help cards (the library's `CanvasNetHelp`, and
`canvasnet help mermaid --example er`), and the Pandoc filter draws it from a code block:

```{.mermaid caption="A lending model, drawn from a code block" scale=2 width=70%}
---
title: Lending
---
erDiagram
    MEMBER ||--o{ LOAN : borrows
    BOOK ||--o{ LOAN : "lent in"
    AUTHOR }|--|{ BOOK : writes
    MEMBER {
        int id PK
        string name
        string email UK "for reminders"
    }
    LOAN {
        int member FK
        string isbn FK
        date due
    }
    BOOK {
        string isbn PK "the book number"
        string title
    }
```

### Example 63: Rendering a Mermaid Pie Chart

A pie chart is opened, measured, and drawn exactly like a flowchart. Its node count is the number of slices (the
legend entries), and it has no direction, edges, or subgraphs:

```csharp
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Mermaid;

var diagram = MermaidDocument.Parse("""
    pie showData
        title Pets adopted by volunteers
        "Dogs" : 386
        "Cats" : 85.5
        "Rats" : 15
    """);

Console.WriteLine($"{diagram.DiagramType} {diagram.Direction ?? "-"}");   // Output: pie -
Console.WriteLine(diagram.Title);                                         // Output: Pets adopted by volunteers
Console.WriteLine($"{diagram.NodeCount} slices");                         // Output: 3 slices

MermaidSize natural = diagram.Measure();
Console.WriteLine($"{natural.Width}x{natural.Height}");                   // Output: 595x450
var white = new Rgba32(255, 255, 255, 255);
using var picture = diagram.Render(new MermaidRenderOptions { Scale = 2, Background = white });
PngCodec.Save(picture, "pets.png");                                       // 1190x900 pixels
```

The same text is the `pie` example of the help cards (the library's `CanvasNetHelp`, and
`canvasnet help mermaid --example pie`), and the Pandoc filter draws it from a code block:

```{.mermaid caption="Pets adopted by volunteers, drawn from a code block" scale=2 width=60%}
pie showData
    title Pets adopted by volunteers
    "Dogs" : 386
    "Cats" : 85.5
    "Rats" : 15
```

### Example 64: Rendering a Mermaid Gantt Chart

A gantt chart is opened, measured, and drawn exactly like a flowchart. Its counts are the tasks (a milestone
included) and the sections. The library never reads the clock: give `Now` to draw the today line
(a render without it draws none, as the tool, the Viewer, and the Pandoc filter do):

```csharp
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Mermaid;

var diagram = MermaidDocument.Parse("""
    gantt
        title Release plan
        dateFormat YYYY-MM-DD
        axisFormat %b %e
        excludes weekends
        section Build
        Design          :done, des, 2024-06-03, 5d
        Implement       :active, imp, after des, 8d
        Code freeze     :milestone, frz, after imp, 0d
        section Test
        System test     :crit, tst, after imp, 5d
        Release         :rel, after tst, 2d
    """);

Console.WriteLine(diagram.DiagramType);                                   // Output: gantt
Console.WriteLine($"{diagram.NodeCount} tasks, {diagram.SubgraphCount} sections");
                                                                          // Output: 5 tasks, 2 sections

MermaidSize natural = diagram.Measure();
Console.WriteLine($"{natural.Width}x{natural.Height}");                   // Output: 784x220
var options = new MermaidRenderOptions
{
    Scale = 2,
    Background = new Rgba32(255, 255, 255, 255),
    Now = new DateTimeOffset(2024, 6, 14, 9, 0, 0, TimeSpan.Zero),     // the today line on June 14
};
using var picture = diagram.Render(options);
PngCodec.Save(picture, "release-plan.png");                               // 1568x440 pixels
```

The same text is the `gantt` example of the help cards (the library's `CanvasNetHelp`, and
`canvasnet help mermaid --example gantt`), and the Pandoc filter draws it from a code block, without a today line:

```{.mermaid caption="A release plan, drawn from a code block" scale=2 width=100%}
gantt
    title Release plan
    dateFormat YYYY-MM-DD
    axisFormat %b %e
    excludes weekends
    section Build
    Design          :done, des, 2024-06-03, 5d
    Implement       :active, imp, after des, 8d
    Code freeze     :milestone, frz, after imp, 0d
    section Test
    System test     :crit, tst, after imp, 5d
    Release         :rel, after tst, 2d
```

### Example 65: Rendering a Mermaid Mindmap

A mindmap is opened, measured, and drawn exactly like a flowchart. Its counts are the nodes and the edges (one fewer
than the nodes), and it has no direction or subgraphs. The layout makes no random choice, so every render, on every
machine, puts the nodes in the same places:

```csharp
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Mermaid;

var diagram = MermaidDocument.Parse("""
    mindmap
      root((Release))
        Build
          compile[Compile]
          tests(Unit tests)
        Docs
          User guide
          notes))Release notes((
        Ship
          pkg{{Package}}
          news)Announce(
          party["`**Celebrate**`"]
    """);

Console.WriteLine($"{diagram.DiagramType} {diagram.Direction ?? "-"}");   // Output: mindmap -
Console.WriteLine($"{diagram.NodeCount} nodes, {diagram.EdgeCount} edges");
                                                                          // Output: 11 nodes, 10 edges

MermaidSize natural = diagram.Measure();
Console.WriteLine($"{natural.Width}x{natural.Height}");                   // Output: 600x488
var white = new Rgba32(255, 255, 255, 255);
using var picture = diagram.Render(new MermaidRenderOptions { Scale = 2, Background = white });
PngCodec.Save(picture, "release.png");                                    // 1200x976 pixels
```

The same text is the `mindmap` example of the help cards (the library's `CanvasNetHelp`, and
`canvasnet help mermaid --example mindmap`), and the Pandoc filter draws it from a code block:

```{.mermaid caption="A release, drawn from a code block" scale=2 width=80%}
mindmap
  root((Release))
    Build
      compile[Compile]
      tests(Unit tests)
    Docs
      User guide
      notes))Release notes((
    Ship
      pkg{{Package}}
      news)Announce(
      party["`**Celebrate**`"]
```

### Example 66: Rendering a Mermaid Packet Diagram

A packet diagram is opened, measured, and drawn exactly like a flowchart. Its node count is the number of blocks as
written (a block split across two rows counts once), and it has no direction, edges, or subgraphs:

```csharp
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Mermaid;

var diagram = MermaidDocument.Parse("""
    packet
        title A sensor frame
        0-7: "Start"
        8-15: "Device"
        16-23: "Command"
        24-27: "Flags"
        28: "A"
        29: "B"
        30-31: "Spare"
        +16: "Length"
        +24: "Payload"
        +16: "Checksum"
        +8: "End"
    """);

Console.WriteLine($"{diagram.DiagramType} {diagram.Direction ?? "-"}");   // Output: packet -
Console.WriteLine($"{diagram.NodeCount} blocks");                         // Output: 11 blocks

MermaidSize natural = diagram.Measure();
Console.WriteLine($"{natural.Width}x{natural.Height}");                   // Output: 1026x188
var white = new Rgba32(255, 255, 255, 255);
using var picture = diagram.Render(new MermaidRenderOptions { Scale = 2, Background = white });
PngCodec.Save(picture, "sensor-frame.png");                               // 2052x376 pixels
```

The 96 bits fill three rows of 32: the `Payload` block, bits 48 to 71, crosses the end of the second row, so it is drawn
in two parts, each with its label, and the title takes a fourth row. The same text is the `packet` example of the help
cards (the library's `CanvasNetHelp`, and `canvasnet help mermaid --example packet`), and the Pandoc filter draws it
from a code block:

```{.mermaid caption="A sensor frame, drawn from a code block" scale=2 width=100%}
packet
    title A sensor frame
    0-7: "Start"
    8-15: "Device"
    16-23: "Command"
    24-27: "Flags"
    28: "A"
    29: "B"
    30-31: "Spare"
    +16: "Length"
    +24: "Payload"
    +16: "Checksum"
    +8: "End"
```

### Example 67: Rendering a Mermaid Git Graph

A git graph is opened, measured, and drawn exactly like a flowchart. Its node count is the number of commits (the merge
and the cherry-pick included), its edge count the number of links from a commit to its parents, and its direction is
the one of the header (`LR` when it has none):

```csharp
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Mermaid;

var diagram = MermaidDocument.Parse("""
    gitGraph
        title A release history
        commit id: "init"
        commit id: "readme"
        branch develop
        commit id: "api"
        commit id: "tests" type: HIGHLIGHT
        checkout main
        commit id: "hotfix" type: REVERSE
        merge develop id: "merge"
        checkout develop
        cherry-pick id: "hotfix"
        commit id: "docs"
        checkout main
        branch release order: 1
        commit id: "notes" tag: "v1.1.0"
    """);

Console.WriteLine($"{diagram.DiagramType} {diagram.Direction}");          // Output: gitGraph LR
Console.WriteLine($"{diagram.NodeCount} commits, {diagram.EdgeCount} links"); // Output: 9 commits, 10 links

MermaidSize natural = diagram.Measure();
Console.WriteLine($"{natural.Width}x{natural.Height}");                   // Output: 576x277
var white = new Rgba32(255, 255, 255, 255);
using var picture = diagram.Render(new MermaidRenderOptions { Scale = 2, Background = white });
PngCodec.Save(picture, "release-history.png");                            // 1152x554 pixels
```

The arrows from `readme` to `api`, from `tests` to `merge`, and from `merge` to `notes` turn with rounded corners, the
reversed commit is drawn crossed and the highlighted one as a square, and the cherry-pick carries its default tag,
`cherry-pick:hotfix`. The same text is the `gitgraph` example of the help cards (the library's `CanvasNetHelp`, and
`canvasnet help mermaid --example gitgraph`), and the Pandoc filter draws it from a code block:

```{.mermaid caption="A release history, drawn from a code block" scale=2 width=100%}
gitGraph
    title A release history
    commit id: "init"
    commit id: "readme"
    branch develop
    commit id: "api"
    commit id: "tests" type: HIGHLIGHT
    checkout main
    commit id: "hotfix" type: REVERSE
    merge develop id: "merge"
    checkout develop
    cherry-pick id: "hotfix"
    commit id: "docs"
    checkout main
    branch release order: 1
    commit id: "notes" tag: "v1.1.0"
```
