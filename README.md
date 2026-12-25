# ![CanvasNet: Every format in, crisp pictures out][hero]

<!-- IMPORTANT: All links in this file must be absolute URLs.
     This file is distributed in packages and relative links will not resolve. -->

[![GitHub forks][badge-forks]][link-forks]
[![GitHub stars][badge-stars]][link-stars]
[![GitHub contributors][badge-contributors]][link-contributors]
[![License][badge-license]][link-license]
[![Build][badge-build]][link-build]
[![Quality Gate][badge-quality]][link-quality]
[![Security][badge-security]][link-security]
[![NuGet][badge-nuget]][link-nuget]

CanvasNet draws SVG, PDF, PowerPoint, Visio, OpenSCAD 3D models, Vega-Lite charts, Mermaid and PlantUML diagrams, and
MathML and TeX math equations to pixels or SVG in pure .NET, with no browser, Java, TeX installation, native libraries,
or network. It is a family of libraries and the `canvasnet` command-line tool, built for people, scripts, and AI agents;
the banner above is itself one SVG file that CanvasNet drew from the files it shows.

The diagram shows the packages: a core canvas, a package for each format, a Viewer that opens any of them, and the
`canvasnet` tool that bundles them all.

![CanvasNet package architecture: applications use the Viewer and the canvasnet tool uses it too; the Viewer opens the nine format packages (PDF, SVG, PowerPoint, Visio, OpenSCAD, Vega-Lite, Mermaid, PlantUML, and MathML); PowerPoint also uses the SVG and Charts packages, OpenSCAD uses the Render3D package, Mermaid and PlantUML use the Layout package (the shared graph layout, which needs only .NET), and MathML uses the core alone; the format packages build on the DemaConsulting.CanvasNet core with its canvas, codecs, drawing, fonts, and file access][architecture]

## Features

CanvasNet provides:

- 🖌️ **Canvas and Drawing**: RGBA surface, image operations, antialiased paths, and TrueType text
- 🎞️ **Image Codecs**: PNG, JPEG, TIFF, and BMP in and out; GIF and JPEG 2000 in
- 📄 **Documents and Drawings**: SVG, PDF pages, PowerPoint slides with charts, and Visio pages
- 🧊 **OpenSCAD and 3D**: `.scad` models with a clean-room interpreter, CSG engine, and 3D renderer
- 📊 **Charts and Diagrams**: Vega-Lite charts, and Mermaid and PlantUML diagrams, with no browser or Java
- 🧮 **MathML and TeX Equations**: MathML Core laid out as a browser does, and TeX math (`.tex`, or `ParseTex`), with
  the Noto Sans Math font, as pixels or as SVG
- 🧩 **Composition**: Any format can be a picture in an SVG, a Mermaid node, or a Vega-Lite chart
- 🔭 **Viewer**: One library call renders any supported file, page, slide, or view
- 🧠 **Render from Memory**: Bytes and a logical location in; vector SVG or pixels out, with every linked file read
  through a FileScope resolver you control
- 🖥️ **Command-Line Tool**: `canvasnet` renders, converts, compares, montages, inspects, and flattens
- 🤖 **AI Agent Friendly**: Help cards with worked examples, JSON results, and stable error codes
- 📝 **Pandoc Filter**: Draws diagrams, models, charts, and equations while a document builds
- 🔐 **Security Controls**: Opt-in file-access policies, resource limits, the same fonts everywhere, no network access
- 📖 **API Reference Included**: Library packages with public APIs ship a Markdown API reference in `api/`
- 💻 **Cross-Platform**: Runs on Windows, Linux, and macOS
- 🛡️ **Continuous Compliance**: CI generates evidence using [Continuous Compliance][link-continuous-compliance]

## Installation

Install the `canvasnet` tool, which bundles every library. Requires the .NET 10 SDK or later.

```bash
dotnet tool install --global DemaConsulting.CanvasNet.Tool
```

To draw from code, add the Viewer, which opens every format, or only the core and the format packages you need (see
the [package list][link-guide-packages]). The libraries require .NET 10 or later.

```bash
dotnet add package DemaConsulting.CanvasNet.Viewer
```

## Getting Started

```bash
canvasnet render flow.mmd --theme dark --scale 2 -o flow.png   # a Mermaid diagram
canvasnet render part.scad --view iso -o part.png              # an OpenSCAD model
canvasnet render report.pdf --page 2 --dpi 150 -o page2.png    # a document page
canvasnet render quadratic.mml --scale 3 -o quadratic.png      # a MathML equation
canvasnet render euler.tex --scale 3 -o euler.png              # a TeX math equation
canvasnet compare ref.png redraw.svg --resize-to a --json      # how close is a redraw?
canvasnet help topics                                          # everything else, with examples
```

Or from code, with the `DemaConsulting.CanvasNet.Viewer` package:

```csharp
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Viewer;

// Draw any file CanvasNet reads; an SVG may link models, charts, diagrams, and pages beside it
using var image = CanvasNetViewer.Render("diagrams/overview.svg", new ViewerRenderOptions { Width = 1200 });
PngCodec.Save(image.Surface, "overview.png");

// A chosen page of a document, at 150 dpi
using var page2 = CanvasNetViewer.Render("reports/q3.pdf", new ViewerRenderOptions { Page = 2, Dpi = 150 });
PngCodec.Save(page2.Surface, "q3-page2.png");
```

Or render from memory, with no file system: the bytes of a source, the location it has in your document, and a resolver
for the files it links (here the folder `docs` of a site, with links followed only inside it):

```csharp
using DemaConsulting.CanvasNet.Viewer;
using DemaConsulting.FileScope;

using var scope = Scope.Contained("/site", ["/site/docs"], LinkMode.Within);
using var figure = CanvasNetViewer.RenderPicture(
    File.OpenRead("figure.svg"),
    ContentLocation.Parse("docs/figure.svg"),
    new ViewerRenderOptions { Resources = scope });

// Vector SVG text for a diagram, chart, equation, or drawing (linked files flattened in); pixels for a PDF page or a model
Console.WriteLine(figure.Kind == ViewerPictureKind.Vector ? figure.Svg : $"{figure.Surface!.Width} px wide");
```

## API Reference

Each library NuGet package with a public API (all but `DemaConsulting.CanvasNet.Layout`) includes a Markdown API
reference, generated by [ApiMark][link-apimark] from the XML documentation comments. It is in the `api/` folder at the
root of the package: start at `api/api.md` (the index), open a namespace page for an overview and a usage example, then
follow the links to the type and member pages you need. After a restore, the files are in the NuGet global-packages
folder, for example `~/.nuget/packages/<package-id>/<version>/api/api.md` (the package id in lowercase; run
`dotnet nuget locals global-packages --list` to find the folder), so an IDE or a coding agent can read them without
network access.

## Learn More

The [User Guide][link-guide] covers everything else:

- [Why CanvasNet, the packages, and installation][link-guide-intro]
- [Gallery of rendered pictures][link-guide-gallery]
- [Composing pictures: links, fragments, and bound callouts][link-guide-composition]
- [The core: canvas, codecs, drawing, fonts, and file access][link-guide-core]
- Formats: [SVG][link-guide-svg], [PDF][link-guide-pdf], [PowerPoint][link-guide-pptx], [Visio][link-guide-vsdx],
  [Charts][link-guide-charts], [3D][link-guide-render3d], [OpenSCAD][link-guide-scad],
  [Vega-Lite][link-guide-vegalite], [Mermaid][link-guide-mermaid], [PlantUML][link-guide-plantuml], and
  [MathML][link-guide-mathml]
- [The Viewer and the help cards from code][link-guide-viewer]
- [The `canvasnet` tool: commands, JSON output, and error codes][link-guide-tool]
- [Quick start for AI agents][link-guide-agents]
- [Embedding pictures in Markdown with Pandoc][link-guide-pandoc]
- [Migrating from the folder sandbox][link-guide-migrating]

## Self-Validation

Run the tool's built-in validation tests, and optionally save the results as TRX or JUnit:

```bash
canvasnet --validate
canvasnet --validate --results results.trx
```

## Documentation

Each release on the [releases page][link-releases] includes the User Guide as a PDF, with the Build Notes, the Code
Quality Report, the Requirements, and the Trace Matrix.

## Contributing

Contributions are welcome. See [CONTRIBUTING.md][link-contributing] for development setup, coding
standards, and the pull request process.

## License

Copyright (c) DEMA Consulting. Licensed under the MIT License. See [LICENSE][link-license] for details.

By contributing to this project, you agree that your contributions will be licensed under the MIT License.

The fonts (Liberation, Noto, and Montserrat, SIL Open Font License 1.1) come from the DemaConsulting.Fonts packages,
which carry their own license texts, and the VegaLite, Mermaid, Layout, PlantUml, and MathMl packages contain code or
data ported, with attribution, from third-party projects; the license texts ship in the packages under `licenses/`. See
the [third-party notices][link-guide-notices] for the details.

## Support

- [Report a bug or request a feature][link-issues]
- [Ask a question or start a discussion][link-discussions]

<!-- Image References -->
[hero]: https://raw.githubusercontent.com/demaconsulting/CanvasNet/main/docs/images/hero.png
[architecture]: https://raw.githubusercontent.com/demaconsulting/CanvasNet/main/docs/images/architecture.png

<!-- Badge References -->
[badge-forks]: https://img.shields.io/github/forks/demaconsulting/CanvasNet?style=plastic
[badge-stars]: https://img.shields.io/github/stars/demaconsulting/CanvasNet?style=plastic
[badge-contributors]: https://img.shields.io/github/contributors/demaconsulting/CanvasNet?style=plastic
[badge-license]: https://img.shields.io/github/license/demaconsulting/CanvasNet?style=plastic
[badge-build]: https://img.shields.io/github/actions/workflow/status/demaconsulting/CanvasNet/build_on_push.yaml?style=plastic
[badge-quality]: https://sonarcloud.io/api/project_badges/measure?project=demaconsulting_CanvasNet&metric=alert_status
[badge-security]: https://sonarcloud.io/api/project_badges/measure?project=demaconsulting_CanvasNet&metric=security_rating
[badge-nuget]: https://img.shields.io/nuget/v/DemaConsulting.CanvasNet?style=plastic

<!-- Link References -->
[link-forks]: https://github.com/demaconsulting/CanvasNet/network/members
[link-stars]: https://github.com/demaconsulting/CanvasNet/stargazers
[link-contributors]: https://github.com/demaconsulting/CanvasNet/graphs/contributors
[link-license]: https://github.com/demaconsulting/CanvasNet/blob/main/LICENSE
[link-build]: https://github.com/demaconsulting/CanvasNet/actions/workflows/build_on_push.yaml
[link-quality]: https://sonarcloud.io/dashboard?id=demaconsulting_CanvasNet
[link-security]: https://sonarcloud.io/dashboard?id=demaconsulting_CanvasNet
[link-nuget]: https://www.nuget.org/packages/DemaConsulting.CanvasNet
[link-continuous-compliance]: https://github.com/demaconsulting/ContinuousCompliance
[link-apimark]: https://github.com/demaconsulting/ApiMark
[link-contributing]: https://github.com/demaconsulting/CanvasNet/blob/main/CONTRIBUTING.md
[link-releases]: https://github.com/demaconsulting/CanvasNet/releases
[link-guide]: https://github.com/demaconsulting/CanvasNet/blob/main/docs/user_guide/introduction.md
[link-guide-intro]: https://github.com/demaconsulting/CanvasNet/blob/main/docs/user_guide/introduction.md#why-canvasnet
[link-guide-packages]: https://github.com/demaconsulting/CanvasNet/blob/main/docs/user_guide/introduction.md#packages
[link-guide-gallery]: https://github.com/demaconsulting/CanvasNet/blob/main/docs/user_guide/introduction.md#gallery
[link-guide-composition]: https://github.com/demaconsulting/CanvasNet/blob/main/docs/user_guide/introduction.md#composing-pictures
[link-guide-notices]: https://github.com/demaconsulting/CanvasNet/blob/main/docs/user_guide/introduction.md#third-party-notices
[link-guide-core]: https://github.com/demaconsulting/CanvasNet/blob/main/docs/user_guide/canvas-net.md
[link-guide-svg]: https://github.com/demaconsulting/CanvasNet/blob/main/docs/user_guide/canvas-net-svg.md
[link-guide-pdf]: https://github.com/demaconsulting/CanvasNet/blob/main/docs/user_guide/canvas-net-pdf.md
[link-guide-pptx]: https://github.com/demaconsulting/CanvasNet/blob/main/docs/user_guide/canvas-net-pptx.md
[link-guide-vsdx]: https://github.com/demaconsulting/CanvasNet/blob/main/docs/user_guide/canvas-net-vsdx.md
[link-guide-charts]: https://github.com/demaconsulting/CanvasNet/blob/main/docs/user_guide/canvas-net-charts.md
[link-guide-render3d]: https://github.com/demaconsulting/CanvasNet/blob/main/docs/user_guide/canvas-net-render3d.md
[link-guide-scad]: https://github.com/demaconsulting/CanvasNet/blob/main/docs/user_guide/canvas-net-scad.md
[link-guide-vegalite]: https://github.com/demaconsulting/CanvasNet/blob/main/docs/user_guide/canvas-net-vega-lite.md
[link-guide-mermaid]: https://github.com/demaconsulting/CanvasNet/blob/main/docs/user_guide/canvas-net-mermaid.md
[link-guide-plantuml]: https://github.com/demaconsulting/CanvasNet/blob/main/docs/user_guide/canvas-net-plant-uml.md
[link-guide-mathml]: https://github.com/demaconsulting/CanvasNet/blob/main/docs/user_guide/canvas-net-math-ml.md
[link-guide-viewer]: https://github.com/demaconsulting/CanvasNet/blob/main/docs/user_guide/canvas-net-viewer.md
[link-guide-tool]: https://github.com/demaconsulting/CanvasNet/blob/main/docs/user_guide/canvas-net-tool.md
[link-guide-agents]: https://github.com/demaconsulting/CanvasNet/blob/main/docs/user_guide/canvas-net-tool.md#quick-start-for-ai-agents
[link-guide-pandoc]: https://github.com/demaconsulting/CanvasNet/blob/main/docs/user_guide/embedding-pictures-in-markdown.md
[link-guide-migrating]: https://github.com/demaconsulting/CanvasNet/blob/main/docs/user_guide/canvas-net.md#migrating-from-the-folder-sandbox
[link-issues]: https://github.com/demaconsulting/CanvasNet/issues
[link-discussions]: https://github.com/demaconsulting/CanvasNet/discussions
