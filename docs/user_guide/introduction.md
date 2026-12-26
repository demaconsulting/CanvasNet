# Introduction

## Purpose

This document is the user guide for CanvasNet, a .NET library providing a
canvas-based drawing and rendering API.

CanvasNet is a family of packages. The diagram below shows them and how they fit together: install the core package
alone for images and drawing, add the format packages you need, use the Viewer to open any supported file, or run the
`canvasnet` command-line tool, which bundles all of them.

![CanvasNet package architecture: applications use the Viewer and the canvasnet tool uses it too; the Viewer opens
the nine format packages (PDF, SVG, PowerPoint, Visio, OpenSCAD, Vega-Lite, Mermaid, PlantUML, and MathML); PowerPoint
also uses the SVG and Charts packages, OpenSCAD uses the Render3D package, Mermaid and PlantUML use the Layout package
(the shared graph layout, which needs only .NET), and MathML uses the core alone; the format packages build on the
DemaConsulting.CanvasNet core with its canvas, codecs, drawing, fonts, and file access](architecture.svg)

## Why CanvasNet

**Every format in. Crisp pictures out.** CanvasNet draws SVG, PDF, PowerPoint, Visio, OpenSCAD 3D models, Vega-Lite
charts, Mermaid and PlantUML diagrams, and MathML equations to pixels in pure .NET, as a library and as the `canvasnet`
command-line tool, built for people, scripts, and AI agents.

- **One renderer for every format** - no browser, no Node.js, no OpenSCAD, no Java, no TeX, no native libraries:
  managed .NET code only.
- **Composition** - any file can be a picture in another: an SVG page embeds a Mermaid diagram whose nodes show a 3D
  model and a chart, with fragments (`#page=2`, `#view=front`, `#theme=dark`, `#def.explode=1`) choosing what to draw
  and bindings landing arrows on embedded nodes at any size (see *Composing Pictures*).
- **Made for AI agents** - built-in help cards with worked examples, one JSON document per command, stable error
  codes, and `compare`, `montage`, `inspect`, and `--grid` so an agent can look at, measure, and check what it draws.
  The same help about the formats is a tag-filterable library API (`CanvasNetHelp` in the Viewer, built on
  DemaConsulting.HelpCards) for agent toolkits that give the knowledge to an AI from code.
- **The same pixels everywhere** - the same fonts on every machine (the DemaConsulting.Fonts packages), no network
  access, documented resource limits, and file-access
  policies for documents you do not trust.
- **Documents that draw themselves** - the Pandoc filter turns `![Flow](flow.mmd)`, `![Part](part.scad)`,
  `![Roots](quadratic.mml)`, and `mermaid`, `mathml`, `vega-lite`, and `{.openscad .draw}` code blocks into pictures
  when the document is built (see *Embedding Pictures in Markdown*).

## Scope

This user guide covers:

- Installation of the library and of the `canvasnet` command-line tool
- Basic usage and examples
- API reference
- Rendering Mermaid flowcharts, sequence diagrams, class diagrams, state diagrams, entity relationship diagrams, pie
  charts, gantt charts, mindmaps, packet diagrams, and git graphs (`DemaConsulting.CanvasNet.Mermaid`), with a gallery
  of original diagrams
- Rendering PlantUML sequence, activity, class, object, state, use case, component, and deployment diagrams
  (`DemaConsulting.CanvasNet.PlantUml`) with
  PlantUML's default look, local `!include` files, and a gallery of original diagrams
- Rendering MathML Core equations (`DemaConsulting.CanvasNet.MathMl`) as a browser lays them out, with the Noto
  Sans Math font, advice on writing good-looking equations, and a gallery of original equations
- The `canvasnet` command-line tool: its commands, options, JSON output, error codes, and self-validation
- Embedding pictures in Markdown documents built with Pandoc: every format the Pandoc filter draws, as the Markdown
  that is written and the picture it gives

## References

- [REF-1] Continuous Compliance Methodology (<https://github.com/demaconsulting/ContinuousCompliance>)

# Gallery

Every picture in this chapter was drawn by CanvasNet, in pure .NET, from files of this repository. The scripts and the
sources that make them are described in the `README.md` of the `docs/images` folder of the repository.

![CanvasNet showcase: an SVG dashboard, an OpenSCAD 3D model, a Vega-Lite bar chart, a Mermaid flowchart, a PDF page
with mesh shadings, a PowerPoint slide with a chart, a PlantUML sequence diagram, and an SVG page that composes several
of them, all rendered by CanvasNet](../images/showcase.png)

*Rendered with the `canvasnet` tool: SVG, OpenSCAD 3D, Vega-Lite, Mermaid, PDF, PowerPoint, PlantUML, and a composition
of them (see *Composing Pictures*).*

![The Vega-Lite gallery: a line chart, stacked bars, a binned heat map, a donut, a density estimate, and a dark-themed
chart, all rendered by CanvasNet](../images/vegalite-gallery.png)

*Six of the 18 charts of the Vega-Lite gallery in this guide; every chart of the gallery is an original specification
and is rendered, in strict mode, by a test.*

![Six Mermaid diagram types: a sequence diagram, a class diagram, a state diagram, a gantt chart, a mindmap, and a git
graph, all rendered by CanvasNet](../images/mermaid-gallery.png)

*Six of the ten Mermaid diagram types CanvasNet draws (sequence, class, state, gantt, mindmap, and git graph), each
from the examples of this guide, rendered in strict mode with ports of Mermaid's own layouts.*

![Six PlantUML diagram types: a sequence diagram of a web shop checkout, an activity diagram with a three-way fork and a
decision, a class diagram of library loans, a state diagram with a composite state, a use case diagram of a smart home,
and a component diagram of a web backend, all rendered by CanvasNet](../images/plantuml-gallery.png)

*Six of the eight PlantUML diagram types CanvasNet draws (sequence, activity, class, state, use case, and component),
in PlantUML's default look, rendered in strict mode in pure .NET with no Java, Graphviz, or network.*

![Six equations: the quadratic formula, the binomial theorem with a sum and a binomial coefficient, the Fourier
transform with an integral, a transfer function with nested fractions and scripts, Maxwell's equations aligned at the
equals signs, and a state-space model with matrices, all rendered by CanvasNet](../images/mathml-gallery.png)

*Six equations drawn in strict mode from MathML Core with Noto Sans Math, laid out as a browser lays them
out, with no browser, no TeX, and no network; every equation is linked from one SVG page and drawn as vector at four
times its natural size.*

![A product sheet for a planetary gearbox drawn by CanvasNet from a single OpenSCAD file. A large view shows the
assembled gearbox: an orange sun gear and three blue herringbone planet gears inside a ring gear cut into a gray housing
with a rounded flange, screws and engraved lettering. Callouts name the OpenSCAD construct behind each feature:
linear_extrude with twist, polygon with a list comprehension, difference, a for loop, minkowski, text and
rotate_extrude. A round inset shows the gears meshing from above. Two side panels show the same file as an exploded
view (#def.explode=1), with the hull-shaped carrier and the bearing balls labeled, and as a cutaway (#def.cutaway=1),
with the cut faces painted red](../images/gearbox.png)

*One OpenSCAD file, four views: CanvasNet runs the model with its own OpenSCAD interpreter, CSG engine, and 3D
renderer, in pure .NET with no OpenSCAD install. The exploded and cutaway views are the same file with a variable
set by the link (`gearbox.scad#def.explode=1`), and every callout is bound to a named point of the model.*

# Composing Pictures

Any format CanvasNet reads can be a picture inside another. An SVG `<image href>` names any such file, a Mermaid node
shows one (`part@{ img: "part.scad" }`, or `<img src="part.scad">` in a label), and a Vega-Lite `image` mark can too.
Links are read the way Pandoc reads them, relative to the document, under a file-access policy that the host chooses
(by default every local file; confine untrusted documents to chosen folders), and never from the network. A URL fragment
passes options to the linked file: `#page=` or `#slide=` (PDF, PowerPoint, Visio), `#view=`, `#azimuth=`, `#elevation=`,
`#projection=`, and `def.<name>=` (OpenSCAD views, camera angles, projection, and variables), `param.<name>=` (Vega-Lite
parameters), `#theme=` (Mermaid), and `#display=` (`block` or `inline`, MathML equations); join several with
`&amp;` in XML.

![How CanvasNet composition works. On the left, an exploded view stacks three layers: the SVG page page.svg on top, the
Mermaid diagram flow.mmd it embeds in the middle, and a PlantUML state diagram, an OpenSCAD model, and a Vega-Lite chart
that the diagram's nodes embed at the bottom. Dashed lines show where each picture lands one layer up, and a pink line
shows an annotation arrow of the page bound to a node of the diagram. Numbered cards show the markup behind each link:
an SVG image href with #theme=dark, a cn:x2y2 binding, and Mermaid picture nodes that link release.puml,
part.scad#def.explode=1, and chart.vl.json#param.goal=180, plus the same link in Markdown through the Pandoc filter. A
curved arrow labeled renders to points to the finished page, and a card lists fragments such as #page=2, #view=front,
#theme=dark and #param.goal=180](../images/composition-explained.png)

```xml
<svg xmlns="http://www.w3.org/2000/svg" width="960" height="720">
  <image href="pipeline.mmd" x="32" y="128" width="896" height="164"/> <!-- its nodes show .scad and .vl.json -->
  <image href="explode.scad#def.explode=1" x="250" y="416" width="210" height="230"/>
  <image href="release.mmd#theme=dark" x="504" y="416" width="424" height="250"/>
</svg>
```

`canvasnet flatten overview.svg -o overview-flat.svg` turns such a composite SVG into one whose links to those files are
replaced by the pictures (diagrams, charts, and equations spliced in as vector graphics, the rest embedded PNG
pictures), so a browser, WeasyPrint, or any other PDF pipeline shows it; with `--self-contained` the copy also embeds
the local photos and SVG files it links, so it needs no other file at all.

A callout can be bound to a feature of an embedded picture: `cn:x2y2="#flow node:send"` on a `<line>` (with
`xmlns:cn="https://demaconsulting.com/canvasnet"`) ends the arrow where the node `send` of `<image id="flow">` is drawn,
at any size, and `flatten` bakes the numbers in (`canvasnet help svg bindings`).

The SVG package chapter (*Embedding External Images* and *Position Bindings*), the Viewer chapter (*Embedding files in
an SVG document*, *Choosing a page, slide, or view with a fragment*, and *Choosing which linked files may be read*),
and the command-line tool chapter (*Fragments on Input Paths* and *flatten*) describe the links, the fragments, the
bindings, and the file-access policies in full.

# Continuous Compliance

CanvasNet follows the
[Continuous Compliance](https://github.com/demaconsulting/ContinuousCompliance) methodology, which ensures
compliance evidence is generated automatically on every CI run.

## Key Practices

- **Requirements Traceability**: Every requirement is linked to passing tests, and a trace matrix is
  auto-generated on each release
- **Linting Enforcement**: LintMark, TextLint, and YamlLint are enforced before any build proceeds
- **Automated Audit Documentation**: Each release ships with generated requirements, justifications,
  trace matrix, and quality reports
- **CodeQL and SonarCloud**: Security and quality analysis runs on every build
- **API Documentation**: Markdown API reference for all public types and members is generated
  automatically and distributed in the `api/` folder of the NuGet package

# Installation

Install the library using the .NET CLI:

```bash
dotnet add package DemaConsulting.CanvasNet
```

To use CanvasNet from the command line instead (to inspect, render, convert, and transform images, documents, OpenSCAD
models, Vega-Lite charts, Mermaid and PlantUML diagrams, and MathML equations, from scripts or AI agents), install the
`canvasnet` .NET tool, which bundles the libraries. The chapter on the command-line tool describes it in full:

```bash
dotnet tool install --global DemaConsulting.CanvasNet.Tool
```

## Packages

Each optional file-format or rendering feature ships as its own package; install only the ones you need, with
`dotnet add package` as above:

| Package | Adds |
| --- | --- |
| `DemaConsulting.CanvasNet` | The core: canvas, image codecs, drawing, fonts, and file access |
| `DemaConsulting.CanvasNet.Svg` | SVG rasterization |
| `DemaConsulting.CanvasNet.Pdf` | PDF document rendering |
| `DemaConsulting.CanvasNet.Charts` | Chart building/rendering and OOXML chart parsing |
| `DemaConsulting.CanvasNet.Pptx` | PowerPoint (`.pptx`) document rendering |
| `DemaConsulting.CanvasNet.Vsdx` | Visio (`.vsdx`) diagram rendering |
| `DemaConsulting.CanvasNet.Render3D` | 3D mesh/scene rasterization |
| `DemaConsulting.CanvasNet.Scad` | OpenSCAD-language model rendering |
| `DemaConsulting.CanvasNet.VegaLite` | Vega-Lite static chart rendering |
| `DemaConsulting.CanvasNet.Layout` | Shared graph layout (dagre); used by Mermaid and PlantUml, no public API |
| `DemaConsulting.CanvasNet.Mermaid` | Mermaid diagrams, mindmaps, packets, git graphs |
| `DemaConsulting.CanvasNet.PlantUml` | PlantUML sequence/activity/class/object/state/use case/component/deployment |
| `DemaConsulting.CanvasNet.MathMl` | MathML Core equations, laid out as a browser lays them out |
| `DemaConsulting.CanvasNet.Viewer` | The `canvasnet` operations and the help cards as library calls |
| `DemaConsulting.CanvasNet.Tool` | The `canvasnet` command-line tool (dotnet tool) |

The libraries and the `canvasnet` tool require .NET 10 or later (.NET 10 and 11 are supported).

**Upgrading from an earlier version?** Linked files are no longer confined to the document's folder by default; see
*Migrating from the Folder Sandbox* in the chapter on the core package.

**Upgrading from 0.3?** Version 0.4.0 is a breaking release: the font selection moved to the DemaConsulting.Fonts
packages and the font types were removed from the core package; see *Migrating from 0.3* in the chapter on the core
package.

# Third-Party Notices

The `DemaConsulting.CanvasNet` package depends on the `DemaConsulting.Fonts` NuGet package and its six font data
packages (`DemaConsulting.Fonts.Liberation`, `.NotoSans`, `.NotoMath`, `.NotoSymbols`, `.NotoEmoji`, and `.Montserrat`),
produced by a
sibling repository of the same program, which supply the fonts, the font selection, and the glyph fallback of every
text path. The core package itself contains no font. The Fonts core package is MIT licensed; the fonts are the
Liberation Sans, Liberation Serif, and Liberation Mono fonts (Copyright (c) 2012 Red Hat, Inc.), the Noto Sans,
Noto Sans Math, Noto Sans Symbols, Noto Sans Symbols 2, and Noto Emoji fonts of the Noto Project, and the Montserrat
fonts (Copyright 2011 The Montserrat Project Authors), all licensed under
the SIL Open Font License, Version 1.1. They are ordinary package dependencies restored by NuGet, so each data
package ships the license text, the provenance of its font files, and its own SBOM, and an application can read the
license text at run time (`FontCollection.LicenseText` and `Provenance` of each collection, for example
`LiberationFonts.Collection`); the license texts are not repeated here.

The `DemaConsulting.CanvasNet.Pdf` package depends on the `DemaConsulting.PdfKit.Core` NuGet package (PdfKit, MIT
licensed, produced by a sibling repository of the same program), which it uses as its PDF parser. PdfKit is an
ordinary package dependency restored by NuGet, not code ported into this repository, so its license and the notices of
the Adobe font-metric and glyph-list data it bundles ship with that package; the PdfKit license is not repeated here.

The `DemaConsulting.CanvasNet.VegaLite` package (and the `canvasnet` tool, which bundles it) implements the public
Vega-Lite specification language and contains a small number of values and algorithms that were ported, with
attribution, from the Vega and Vega-Lite projects (BSD-3-Clause, Copyright (c) University of Washington Interactive
Data Lab) and from the d3 libraries d3-array, d3-format, d3-scale, d3-time, d3-time-format, d3-scale-chromatic,
d3-interpolate, d3-color, d3-shape, and d3-path (ISC,
Copyright Mike Bostock), and its color schemes include the ColorBrewer colors (Apache-2.0, Copyright Cynthia Brewer,
Mark Harrower, and The Pennsylvania State University), the Turbo color map (Apache-2.0, Copyright Google LLC), the
cividis color map (Battelle Memorial Institute license), and the matplotlib colormaps viridis, magma, inferno, and
plasma (CC0, by Nathaniel J. Smith, Stefan van der Walt, and Eric Firing). The license texts ship in the packages under
`licenses/`; see
the third-party notice in `src/DemaConsulting.CanvasNet.VegaLite/third-party` for the
license texts and the record of what was ported from where. The package is not affiliated with or endorsed by the
Vega project, the Vega-Lite project, the d3 project, or the University of Washington Interactive Data Lab.

The `DemaConsulting.CanvasNet.Mermaid` package (and the `canvasnet` tool, which bundles it) implements the Mermaid text
language and contains code ported, with attribution, from mermaid (MIT, Copyright (c) 2014 - 2022 Knut Sveidqvist),
dagre-d3 (MIT, Copyright (c) 2013 Chris Pettitt and the dagre-es contributors), js-yaml (MIT, Copyright (C) 2011-2015 by
Vitaly Puzrin), khroma (MIT, Copyright (c) 2019-present Fabio Spampinato, Andrew Maney), lodash (MIT, Copyright OpenJS
Foundation and other contributors), marked (MIT, Copyright (c) 2018+, MarkedJS; Copyright (c) 2011-2018, Christopher
Jeffrey), @mermaid-js/parser (MIT, Copyright (c) 2023 Yokozuna59), Langium (MIT, Copyright 2021 TypeFox GmbH), dayjs
(MIT, Copyright (c) 2018-present, iamkun), sanitize-url (MIT, Copyright (c) 2017 Braintree), layout-base (MIT,
Copyright (c) 2019 iVis@Bilkent), cose-base (MIT, Copyright (c) 2019 - present, iVis@Bilkent), cytoscape (MIT,
Copyright (c) 2016-2026, The Cytoscape Consortium), cytoscape-cose-bilkent (MIT, Copyright (c) 2016-2018, The Cytoscape
Consortium), and the d3 modules d3-shape, d3-path, d3-scale, d3-time, d3-time-format, d3-array, d3-interpolate, and
d3-axis (ISC, Copyright 2010-2023 Mike Bostock). The license texts ship in the packages under `licenses/`; see
the third-party notice in `src/DemaConsulting.CanvasNet.Mermaid/third-party` for the record
of what was ported from where. The package is not affiliated with or endorsed by the Mermaid project or the authors of
these libraries.

The `DemaConsulting.CanvasNet.Layout` package (installed with the Mermaid and PlantUml packages, and bundled in the
`canvasnet` tool) is the shared graph layout of the diagram packages and contains code ported, with attribution, from
dagre-d3-es and the dagre and graphlib libraries it derives from (MIT, Copyright (c) 2012-2014 Chris Pettitt and the
dagre-es contributors) and from lodash (MIT, Copyright OpenJS Foundation and other contributors). The license texts ship
in the package under `licenses/`; see the third-party notice in `src/DemaConsulting.CanvasNet.Layout/third-party` for
the record of what was ported from where. The package is not affiliated with or endorsed by the authors of these
libraries.

The `DemaConsulting.CanvasNet.PlantUml` package (and the `canvasnet` tool, which bundles it) implements a subset of
the PlantUML text language and is derived, with attribution, from the MIT-licensed distribution of PlantUML (MIT,
Copyright (C) 2009-2024 Arnaud Roques): its default look, the layout geometry of its sequence and activity diagram
engines, and the spacing, symbols, and decorations of its class, object, state, use case, component, and deployment
diagrams are reimplemented in C#; those graph diagrams are laid out by the shared Layout package instead of Graphviz,
and no Java runs. The license text ships in the packages under `licenses/`; see
the third-party notice in `src/DemaConsulting.CanvasNet.PlantUml/third-party` for the
record of what was ported from where. The package is not affiliated with or endorsed by the PlantUML project.

The `DemaConsulting.CanvasNet.MathMl` package (and the `canvasnet` tool, which bundles it) implements MathML Core from
the text of the specification; its code is original, and five generated data tables are derived, with attribution,
from W3C and Unicode data: the 2125 named character references of the W3C *XML Entity Definitions for Characters*, and
the italic mapping, the operator dictionary, and the glyph assemblies of *MathML Core* (W3C Software and Document
License, Copyright (c) World Wide Web Consortium), and the `mathvariant` mappings from the Unicode Character Database
(Unicode License v3, Copyright (c) 1991-2026 Unicode, Inc.). Equations are drawn with the Noto Sans Math font of the
`DemaConsulting.Fonts.NotoMath` package (SIL Open Font License, Version 1.1, see above). The license texts ship in the
packages under
`licenses/`; see
the third-party notice in `src/DemaConsulting.CanvasNet.MathMl/third-party`
for the sources, their versions, and the generator. The package is not affiliated with, endorsed by, or promoted by the
W3C or Unicode, Inc.
