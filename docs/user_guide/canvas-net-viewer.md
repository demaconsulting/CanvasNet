# CanvasNet Viewer Package

## API Reference

### CanvasNetViewer

`CanvasNetViewer` is distributed via the separate `DemaConsulting.CanvasNet.Viewer` NuGet package (namespace
`DemaConsulting.CanvasNet.Viewer`), which references the core `DemaConsulting.CanvasNet` package and the Svg, Pdf, Pptx,
Vsdx, Scad, VegaLite, Mermaid, PlantUml, and MathMl packages - see the Installation section of the project README.

> **Breaking change.** The files a document references are no longer confined to its folder by default: links,
> includes and data files are followed the way Pandoc follows them. Set `ViewerRenderOptions.FileAccess` (or
> `SourceOptions.FileAccess` for the `Imaging` operations) to confine them; see *Choosing which linked files may be
> read* below and the core user guide, *Migrating from the Folder Sandbox*.

The viewer is the one place that knows every file format of CanvasNet. It does three things without you wiring each
format package yourself:

- it creates the **image resolver** that lets an SVG document embed 3D models, charts, diagrams, other SVG files,
  document pages, and pictures with `<image href="...">` (`CreateImageResolver`),
- it **renders any file** of those formats as a picture in one call (`Render`), and
- it does **everything the `canvasnet` command-line tool does** with images, from code (`ImageRenderer`,
  `ImageInspector`,
  `ImageComparer`, `MontageBuilder`, `SvgFlattener`, and `SourceLoader` of the
  `DemaConsulting.CanvasNet.Viewer.Imaging` namespace): probe a file, render it through an ordered pipeline of
  transformations, inspect colors and pixels, compare two images, compose a contact sheet, and flatten an SVG drawing -
  see *Doing what the canvasnet commands do, from code* below.

Every example in this guide is a complete program (top-level statements, then any types): copy it into a console
project that references the `DemaConsulting.CanvasNet.Viewer` package and has implicit usings enabled (the .NET
default), and it compiles. The examples are compiled against the current API by the test suite, but never run, so the
files they name (`deck.pptx`, `part.scad`, ...) are placeholders for your own. They list their `using` directives, so
you
can see where each type lives:

- `DemaConsulting.CanvasNet.Viewer` holds `CanvasNetViewer`, `ViewerRenderOptions`, `ViewerImage`, and the exception
  `ViewerException` with its `ErrorCodes`;
- `DemaConsulting.CanvasNet.Viewer.Imaging` holds the operations (`SourceLoader`, `ImageRenderer`, `ImageInspector`,
  `ImageComparer`, `MontageBuilder`, `SvgFlattener`), their requests and results, and the image operations
  (`CropOperation`, ...);
- `DemaConsulting.CanvasNet.Canvas` holds `Surface`, `Rgba32`, `FitMode`, and `ResamplingMode`;
- `DemaConsulting.CanvasNet.Codecs` reads and writes the image files (`PngCodec`), and `DemaConsulting.CanvasNet.Svg`
  holds `SvgCodec` and `SvgLoadOptions`.

An example that catches a `ViewerException` therefore needs both `using DemaConsulting.CanvasNet.Viewer;` and
`using DemaConsulting.CanvasNet.Viewer.Imaging;`.

<!-- signature -->

```csharp
public static class CanvasNetViewer
{
    public static IReadOnlyList<IImageSource> ImageSources { get; }   // raster, svg, pdf, pptx, vsdx, scad, vega-lite,
                                                                      // mermaid, plantuml, mathml
    public static IReadOnlyList<string> Extensions { get; }           // every extension they claim, sorted

    public static FolderImageResolver CreateImageResolver(string folder, FolderImageResolverOptions? options = null);
    public static FolderImageResolver CreateImageResolver(string folder, IEnumerable<IImageSource> extraSources,
        FolderImageResolverOptions? options = null);

    public static ViewerImage Render(string path, ViewerRenderOptions? options = null);
    public static ViewerImage Render(Stream content, string fileName, ViewerRenderOptions? options = null);

    // In memory, through a FileScope resolver (see Rendering from memory)
    public static ViewerPicture RenderPicture(Stream content, ContentLocation location, ViewerRenderOptions? options = null);
    public static ViewerPicture RenderPicture(Stream content, string fileName, ViewerRenderOptions? options = null);
    public static ViewerImage Render(Stream content, ContentLocation location, ViewerRenderOptions? options = null);
    public static ViewerSvg RenderSvg(Stream content, ContentLocation location, ViewerRenderOptions? options = null);
    public static ViewerSvg RenderSvg(Stream content, string fileName, ViewerRenderOptions? options = null);
    public static FolderImageResolver CreateImageResolver(IResourceResolver resources, ContentLocation referrer,
        IEnumerable<IImageSource>? extraSources = null, FolderImageResolverOptions? options = null);
}
```

The list of built-in sources is fixed: there is no discovery, no reflection, and no global registry that can change it.
The entries of `ImageSources` are the viewer's own adapters over the loader that the `canvasnet` tool uses
(`SourceLoader`), so a linked file and a file given to `Render` are drawn by the same code; they have the names,
extensions, and order listed above, and they are not the stand-alone `PdfImageSource`, `SvgImageSource`, ... classes of
the format packages (which stay public for use without the viewer). The file types a link can point to are the
extensions in `CanvasNetViewer.Extensions`: `.png`, `.jpg`, `.jpeg`, `.bmp`,
`.tif`, `.tiff`, `.gif`, `.jp2`, `.j2k`, `.j2c` (rasters), `.svg`, `.scad` (an OpenSCAD model), `.vl.json` and `.vl`
(a Vega-Lite chart), `.mmd` and `.mermaid` (a Mermaid diagram), `.puml`, `.plantuml`, and `.pu` (a PlantUML
diagram), `.mml` (a MathML equation), and `.pdf`, `.pptx`, `.vsdx`, and `.vsdm` (the macro-enabled Visio package, read
like `.vsdx` and never run; a page of the
document: page 1, or the page the fragment of the
link names, see *Choosing a page, slide, or view with a fragment* below). The type is decided by the
file name; a chart in a plain `.json` file is not linked. `SourceLoader` (and so the tool) also reads a file named
`.tex` as an equation written in TeX math: the kind is
`SourceKind.MathMl`, the text is read by `MathMlDocument.ParseTex` (one pair of `$...$`, `$$...$$`, `\(...\)`, or
`\[...\]` around it is allowed and sets the display mode, and no delimiters mean a block equation), and the same
options, notes, and errors apply, with the position of an error in the TeX file. A `.tex` file is an input only: no link
names it, so an `<image href="eq.tex">` is not drawn (see the MathML user guide).

#### Embedding files in an SVG document

Create a resolver for the folder of the document and hand it to the SVG codec:

<!-- compile -->

```csharp
using DemaConsulting.CanvasNet.Svg;
using DemaConsulting.CanvasNet.Viewer;

// diagram.svg contains: <image href="part.scad" x="10" y="10" width="120" height="120"/>
//                       <image href="sales.vl.json" x="140" y="10" width="200" height="120"/>
//                       <image href="logo.png" x="10" y="140" width="64" height="64"/>
var folder = "diagrams";
var resolver = CanvasNetViewer.CreateImageResolver(folder);
var options = new SvgLoadOptions { ImageResolver = resolver };
using var picture = SvgCodec.Load(Path.Combine(folder, "diagram.svg"), 400, 220, null, options);

foreach (var note in resolver.Diagnostics)           // warnings, such as an image that was not drawn
{
    Console.WriteLine($"{note.Code}: {note.Message}");
}

foreach (var image in resolver.Embedded)             // every image that was drawn
{
    Console.WriteLine($"{image.Href} ({image.Format}) {image.Width}x{image.Height}");
}
```

The folder is the **base** of relative links, not a boundary: a relative path is followed from the folder of the file
that contains it (a query after the file name, as in `logo.png?v=2`, is ignored, and a fragment, as in
`report.pdf#page=3`, is read as parameters, see below), and by default an absolute path, a path through `..`, a `file:`
URI without a host, and a symbolic link are followed too, as Pandoc does. Which files may be read is decided by the
file-access policy of the render (`FolderImageResolverOptions.FileAccess`, `ViewerRenderOptions.FileAccess`, see
*Choosing which linked files may be read* below); a link it denies is the warning `image-access-denied` and draws
nothing. A network URL (`http:`, `https:`), a UNC path, and a `file:` URI with a host are never read or fetched,
whatever the policy. A link that is not drawn is a warning with the code `svg-image-unresolved` in `Diagnostics` and
draws nothing; so is a picture that would take more pixels than the render may use
(`FolderImageResolverOptions.MaxDecodedPixels`, 64 million by default, counted before anything is decoded, so a huge
raster in a tiny placement is refused and not decoded), with the code `svg-image-too-large`. A file that is found but is
broken throws `ImageSourceException`, which names the link and the embedding file and keeps the original exception as
its `InnerException`. Models, charts, and diagrams are drawn at the size of their placement over a transparent
background (a chart keeps its own background); a raster keeps its natural size and the SVG codec resamples it. See the
core user guide, *Linked Images*, for every rule.

**A chart can link pictures too.** The `image` mark of a Vega-Lite chart (`"url": "part.scad"`, `"url": "icon.png"`,
`"url": "report.pdf#page=2"`) is drawn through the same resolver and file-access policy: a chart loaded by
`SourceLoader` resolves the files from its own folder, and a chart that an SVG or another document embeds uses the
resolver of that document. The notes, the echo text of a model, the embed operations, and `--strict` work as for an SVG;
the library's own warning for a picture that was not drawn (`vl-mark-image-unresolved`) is dropped because the
resolver's `svg-image-unresolved` already names the link. More pictures than the limit (`MaxImages`, 256) is
`budget-exceeded`, and a picture that is found but is broken fails with the error of its own format. Measuring a chart
(the probe) loads no picture.

**So can a diagram.** The nodes of a Mermaid diagram (`A@{ img: "part.scad", w: 120, h: 120 }`, `<img src="logo.png">`
in a label) load their pictures through the same resolver and file-access policy, from the folder of the diagram, or the
resolver of the document that embeds the diagram. A link that is not drawn is `svg-image-unresolved`, the pictures that
were drawn are listed in `Embedded` (each once per drawing, although the diagram measures a picture before it draws
it), and probing a diagram lays it out without loading any picture. A PlantUML diagram
reads its `!include` files from its own folder under the same file-access policy, so a denied include is
`file-access-denied` (see the PlantUML user guide, *Preprocessor and Includes*). A MathML equation reads no other file:
its links are reported and never followed (see the MathML user guide).

Every note carries an `Origin`, the chain of embedded files that it is about, outermost first: for a link that was not
drawn it is the file that contains the link, and for a note that an embedded model or chart reported it is the embedding
files followed by that file. A note about the top-level document has an empty `Origin`, and the `Message` of a note
about
a link still starts with the href, as written. See *Diagnostics: Code and Origin* below.

**Create a new resolver for every render.** A resolver counts the images of one render and collects its notes, and it is
not thread-safe; creating one is cheap. It never caches a picture, so a live source is asked again every time.

**Position bindings.** The resolver also implements `IImagePositionResolver`, so the SVG codec can bind a point to a
feature of a picture the document embeds: `cn:x2y2="#flow node:send"` on a `<line>` (with
`xmlns:cn="https://demaconsulting.com/canvasnet"`, and `cn:x1y1`, `cn:center`, `cn:xy` for the other shapes) puts the
end of the line where the node `send` of `<image id="flow" href="flow.mmd">` is drawn. A Mermaid diagram and a Vega-Lite
chart report the features their position selectors select, and an OpenSCAD model its anchors as the kind `anchor`;
other kinds report none. The picture is drawn once, and its positions come from that draw. Pass
`SvgLoadOptions.BindingHandler` to see each outcome; a binding that is not resolved keeps the numbers written in the
file. `SourceLoader`, `ImageRenderer`, and `CanvasNetViewer.Render` report a resolved binding as the operation `bind`
and any other as a warning with its `svg-binding-*` code, and with the strict option fail with `svg-binding-failed`
after the pictures that were not drawn (a denied picture is still `file-access-denied`).

`SourceLoader` also passes `SvgLoadOptions.HintHandler` for the SVG file it renders and reports each authoring hint as
an `svg` warning: `svg-arrowhead-shape` (a filled triangle drawn by hand on the end of a connector instead of a
`marker`), whose message ends with `(see 'canvasnet help svg arrows')`. A hint never fails a load, not even with the
strict option; a nested SVG file reports none.

It also passes `SvgLoadOptions.UnsupportedFeatureHandler`, for the SVG file it renders and for every nested SVG file,
and reports each report as an `svg` note of severity `unsupported`: `svg-text-not-drawn` (text that is not drawn, such
as text on a `textPath` or the HTML of a `foreignObject`) and `svg-text-unsupported` (text drawn without a feature it
uses, such as `rotate` or `textLength`). With the strict option either one fails the load with
`unsupported-feature`.

#### Choosing a page, slide, or view with a fragment

The fragment of a link (the text after the first `#`) is a list of `name=value` parameters separated by `&`, in the
style
of RFC 8118 (`report.pdf#page=3`). A document link draws **page 1 unless the fragment says otherwise**:

- `report.pdf#page=3` draws page 3 of a PDF document;
- `deck.pptx#slide=2` draws slide 2 of a presentation (`#page=2` means the same);
- `drawing.vsdx#page=2` draws page 2 of a Visio drawing;
- `part.scad#view=front` draws an OpenSCAD model from a named view (`iso`, `front`, `back`, `left`, `right`, `top`,
  or `bottom`);
- `part.scad#azimuth=30&elevation=20` turns a model like `--azimuth` and `--elevation` of the tool (degrees; the
  elevation from -90 to 90; they replace the angles of the named view, `iso` without one);
- `part.scad#projection=perspective` draws a model with a perspective camera, like `--projection` of the tool
  (`ortho`, `orthographic`, or `perspective`, in any case);
- `part.scad#def.width=20` sets the variable `width` of a model, exactly like `-D width=20` of the tool (a number,
  `true`, `false`,
  or text; `def.label=%22A%22` is the text `A`);
- `chart.vl.json#param.threshold=5` sets the parameter `threshold` of a chart, exactly like `--param threshold=5` (a
  number,
  `true`, `false`, `null`, text, or JSON, so `param.brush={"x":[2,6]}` sets the initial state of an interval selection);
- `flow.mmd#theme=dark` draws a Mermaid diagram in one of Mermaid's themes (`default`, `base`, `dark`, `forest`, or
  `neutral`, in any letter case), like `--theme dark` of the tool; a theme that the diagram sets itself still wins, and
  another name is `image-fragment-invalid`;
- a PlantUML diagram (`flow.puml`) takes no parameter: `flow.puml#theme=dark` is drawn in the default look with the
  warning `image-fragment-unknown-parameter`;
- `eq.mml#display=inline` lays a MathML equation out in inline style (smaller fractions, limits beside a sum) and
  `display=block` in display style, whatever the `display` attribute of its `math` element says (`block` or `inline`, in
  any letter case; another value is `image-fragment-invalid`); the same fragment on an input path `eq.tex` replaces the
  display mode of a TeX math file;
- a raster and an SVG file take no parameter.

The `def.` and `param.` prefixes keep the names a link author chooses from colliding with `view=` and `page=`; the
prefix is not case sensitive and the name after it is. A value that is not usable (a vector that is cut short, a name
that is not an identifier, malformed JSON) is `image-fragment-invalid`, `def.` on a file that is not a model and
`param.` on one that is not a chart is `image-fragment-unknown-parameter`, and a `param.` name that the chart does not
declare is the warning `vl-param-unknown`. The built-in sources declare the prefixes through
`IFragmentImageSource.FragmentParameterPrefixes`.

The grammar is: the first `#` starts the fragment; `&` separates parameters (an empty one, as in `a&&b`, is skipped);
the
first `=` of a parameter splits the name from the value (no `=` means an empty value); `%XX` escapes are decoded after
that split, so `a=%26b` has the value `&b`; `+` is not a space. Names are not case sensitive. A page is a whole number
from 1 (digits only, leading zeros allowed). A fragment is at most 2048 characters with at most 32 parameters
(`ImageFragment.MaxLength` and `MaxParameters`). A `?query` before the fragment is ignored for a file link. In an SVG
file an `&` inside an attribute is written `&amp;` (`href="report.pdf#page=2&amp;page=3"`), as XML requires.

What the resolver reports, as notes in `Diagnostics`:

- `image-fragment-unknown-parameter` (`Warning`): the file does not use the parameter (a typo such as `pag=2`); the
  image is drawn without it.
- `image-fragment-duplicate-parameter` (`Warning`): a parameter has two different values; the last one wins and the
  image is drawn.
- `vl-param-unknown` (`Warning`): a `param.` parameter of a chart link names a parameter the chart does not declare; the
  chart is
  drawn without it (`Strict` does not fail on it).
- `image-fragment-invalid` (`Unsupported`): a value that is not allowed (`page=0`, `page=abc`, `view=` with no value, a
  `def.` vector, malformed `param.` JSON) or
  a fragment over the limits; nothing is drawn.
- `image-page-out-of-range` (`Unsupported`): the page or slide does not exist; the message tells how many there are;
  nothing is drawn.

Behavior change: a fragment on a file that takes no parameter used to be ignored silently; `logo.png#anything` and
`other.svg#top` now draw the picture and add `image-fragment-unknown-parameter`. A model link `part.scad#view` (no
value) is now `image-fragment-invalid`, and a missing `include` or `use` file of a model embedded in an SVG file is an
error as it is for `canvasnet render` (an `ImageSourceException` naming the link, with the `scad-error`
`ViewerException` as its `InnerException`), instead of a warning. An embedded file never inherits the options
of the document that embeds it: the page is the one in its own link.

A link to a page that does not exist leaves the rest of the document drawn:

<!-- compile -->

```csharp
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.Svg;
using DemaConsulting.CanvasNet.Viewer;

// pages.svg contains: <image href="report.pdf#page=2" x="0" y="0" width="200" height="280"/>
//                     <image href="deck.pptx#slide=9" x="220" y="0" width="200" height="150"/>
var folder = "diagrams";
var resolver = CanvasNetViewer.CreateImageResolver(folder);
var options = new SvgLoadOptions { ImageResolver = resolver };
using var picture = SvgCodec.Load(Path.Combine(folder, "pages.svg"), 440, 280, null, options);

foreach (var note in resolver.Diagnostics)
{
    if (note.Code == FolderImageResolver.PageOutOfRangeCode)      // "image-page-out-of-range"
    {
        Console.WriteLine($"{string.Join(" > ", note.Origin)}: {note.Message}");
    }
}
```

With `--strict` on the command line an image that was not drawn (`image-fragment-invalid` or `image-page-out-of-range`,
like `svg-image-unresolved` and `svg-image-too-large`) is an `unsupported-feature` error; the two warnings above stay
warnings. The library never throws for such a note: read `Diagnostics`. Your own source can opt in to parameters by
implementing `IFragmentImageSource` (see the core user guide, *Linked Images*).

#### Rendering any file

`Render` draws one file as a picture, with the same sources, the same file-access policy, and the same limits as
embedding:

<!-- compile -->

```csharp
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Viewer;

using var image = CanvasNetViewer.Render("models/part.scad", new ViewerRenderOptions { Width = 512 });

Console.WriteLine($"{image.Format}: {image.Surface.Width}x{image.Surface.Height}");   // scad: 512x512
PngCodec.Save(image.Surface, "part.png");
```

`ViewerRenderOptions` has `Width` and `Height` (none: natural size; one: keep the aspect ratio; both: a box - a vector
file is drawn at that size and a raster is fitted into it; when given, each must be from 1 to 8192, otherwise `Render`
throws `ArgumentOutOfRangeException` before it reads anything), `Page` (the 1-based page or slide of a PDF, PPTX, or
VSDX file, 1 by default; a page the file does not have is a `ViewerException` with the code `page-out-of-range`, and a
value below 1 throws `ArgumentOutOfRangeException` before the file is read), `Dpi` (the resolution a document page is
sized at, 96 by default, above 0 and at most 2400; a VSDX file takes a whole number), `Background` (the color
transparent areas are flattened over, and the color of the margin when `Width` and `Height` fit the picture into a box,
whose anchors follow the picture; null, when not set, draws a vector picture - an SVG file, a PDF, PPTX, or VSDX page, a
model, a chart, a diagram, or an equation - over opaque white, as the `canvasnet` tool does (a PlantUML diagram and a
Vega-Lite chart keep their own background, white unless the source sets another), and leaves a raster unchanged; set
`new Rgba32(0, 0, 0, 0)` to keep a vector picture transparent, for example to place it on a page of another color;
pictures the file embeds are always drawn transparent, so the file shows through), `Scad` (the `ScadViewOptions` of a
model: the view, angles, projection, `Defines`, time, and triangle limit), `VegaLite` (the `ChartOptions` of a Vega-Lite
chart: the values of its parameters, the option behind `--param`; see below), `Folder` (the base of the relative
references of the rendered file; by default the folder of the file, or none for a stream), `FileAccess` (the file-access
policy for every file the rendered file references, `FileAccessPolicy.AllowAll` by default; see below),
`ThrowOnUnsupportedFeature` (an unsupported feature fails instead of being drawn without it and reported; for an SVG
file it also fails on a link that is not drawn, as `--strict` does: a missing file, a picture too large, an unusable
fragment, or a page that does not exist is a `ViewerException` with the code `unsupported-feature`, while an unknown
fragment parameter stays a warning), `MaxDecodedPixels` (the most pixels the render may decode in total; null keeps the
resolver default of 64,000,000, which refuses a single 8192 x 8192 picture, so set it to render one larger image; when a
raster is resized to the requested size, the final picture is a second buffer that counts against the same budget, so a
10 x 10 picture resized to 1 x 1 needs 101 pixels, and one that does not fit is `budget-exceeded`), `VegaLiteLimits`,
`MermaidLimits`, `PlantUmlLimits`, and `MathMlLimits` (the resource limits of a chart, a diagram, and an equation, at
every level of nesting; null keeps the defaults of each library; see *Limits of charts and diagrams* below),
`ExtraSources` (see *`ExtraSources` or `CreateImageResolver`?* below), and `CancellationToken`. The `ViewerImage` owns
the `Surface` (disposing it disposes the surface) and carries `Format`, `Page` (the page that was drawn) and `PageCount`
(how many the file has, so you can walk a document), `Diagnostics`, `Echo` (the text a model printed with `echo`),
`Anchors` (the named points a model declared, with their pixels; empty for every other file), and `Embedded`. Every
failure of the file is a `ViewerException` with the code the `canvasnet` tool reports for the same file (see *Handling
render errors* below); only a mistake in the options (`ArgumentOutOfRangeException`, `ArgumentNullException`), a stream
that cannot be read (`ArgumentException`), and a cancellation (`OperationCanceledException`) have other types. Render a
file that is not on disk with `Render(stream, fileName)`; the extension of the file name chooses the source. With both
`Width` and `Height`, `Render` fits a raster inside the box over a transparent margin (or the `Background`), whereas
`SourceOptions.Width` and `Height` of the `Imaging` operations stretch a raster (see *Sizes* below). A document or model
that the rendered file embeds chooses its own page or view, and sets its own variables or parameters, with the fragment
of its link; it never inherits `Page`, `Dpi`, `Scad`, or `VegaLite`.

#### Rendering from memory

A host that keeps its documents in memory (a Markdown compiler, a web service, an editor) renders them without a file
system: `RenderPicture` takes the bytes of a source and the **logical location** it has in the document, and returns SVG
text for a source that is vector and pixels for every other. Every file the source names itself (the pictures of a
drawing, an `include` of a model, the `data.url` of a chart, a PlantUML `!include`) is read through a FileScope
`IResourceResolver` that you choose, so you decide what may be read and the file system is never touched unless your
resolver does it.

<!-- compile -->

```csharp
using DemaConsulting.CanvasNet.Viewer;
using DemaConsulting.FileScope;

// The files of the document, as the host holds them, under the logical folder docs/figures
var resources = new MemoryResources()
    .Add("docs/figures/data.csv", "k,v\na,3\nb,5\n")
    .Add("docs/figures/img/photo.png", File.ReadAllBytes("photo.png"));

// A chart that reads data.csv beside it, rendered with the theme of its link
using var chart = CanvasNetViewer.RenderPicture(
    File.OpenRead("chart.vl.json"),
    ContentLocation.Parse("docs/figures/chart.vl.json"),
    new ViewerRenderOptions { Resources = resources, Attributes = [new("param-goal", "180")] });

if (chart.Kind == ViewerPictureKind.Vector)
{
    Console.WriteLine(chart.Svg);                                    // deterministic SVG text, its text kept as text
}
else
{
    Console.WriteLine($"{chart.Surface!.Width}x{chart.Surface.Height}");   // a PDF page, a slide, a model, a raster
}

foreach (var note in chart.Diagnostics)
{
    Console.WriteLine($"{note.Code}: {note.Message}");
}
```

- **`RenderPicture(Stream, ContentLocation, ViewerRenderOptions?)`** (and an overload that takes a file name, for a
  host that has a name and no location: a name that is not a valid location names the file and gives it the root as
  referrer) renders any format and returns a `ViewerPicture`: `Kind` is `Vector` for a Mermaid diagram, a PlantUML
  diagram, a Vega-Lite chart, a MathML equation and an SVG drawing (`Svg` holds the text, which has no XML
  declaration, keeps its text as `<text>`, and is the same on every render, from any current directory and from
  several threads), and `Pixels` for a PDF page, a slide, a Visio page, an OpenSCAD model and a raster file (`Surface`
  holds them and the picture owns it: dispose the picture). The kind follows the format, never the options, so a host
  can rely on it. `Width` and `Height` equal what `Render` gives for the same options, `Format`, `Page`, `PageCount`,
  `Diagnostics` and `Echo` are as for `ViewerImage`. The bytes of the stream are bounded to 16 MiB before they are
  parsed.
- **`RenderSvg`** is the same for the vector formats only and returns a `ViewerSvg` (the text, the size, the format and
  the notes); a format that is pixels is a `ViewerException` with the code `unsupported-format`.
  **`Render(Stream, ContentLocation, ...)`** is the same stream and location rendered always as pixels, with a
  `ViewerImage`.
- **The location** is the name of the file in memory, not a path of the file system: its extension chooses the format
  (the content is not sniffed), its path names the file in every message and in `ViewerException.Location`, and its
  folder is where the links of the file start (`../` and rooted references are resolved by the resolver, which may
  refuse them). Without `Resources` every link is a miss and nothing is read; `Resources` cannot be combined with
  `Folder` or a `FileAccess` other than the default (`ArgumentException`).
- **`Fragment`** is the text after the hash of a link (`page=2`, `slide=3`, `view=front`, `theme=dark`,
  `param.goal=180`) or the Pandoc attribute form in braces (`{page=2 view=front define-width=20}`). **`Attributes`** are
  the attributes of a picture in a Markdown document, already split into pairs: `page`, `slide`, `dpi`, `view`,
  `azimuth`, `elevation`, `projection`, `theme`, `display`, `scale`, `size` (`WxH`), `background`, `define-NAME` and
  `param-NAME`; a host that writes Pandoc attributes (the old `canvasnet.lua` filter understood exactly these) maps them
  onto these pairs, and the names of other attributes of the host (`width`, `height`, `alt`, ...) are the host's own.
  The typed options of `ViewerRenderOptions` come first, then `Attributes`, then `Fragment`: the last one that names a
  choice wins, and a hash fragment always wins. Every value is read with the grammar and the codes of a link
  (case-insensitive names, `%XX` decoded after the split, the last duplicate wins with a warning,
  `image-fragment-unknown-parameter`, `image-fragment-invalid`, `page-out-of-range`), and `size` together with `scale`
  is a `usage-error`. `ViewerRenderOptions.Scale` is the factor on the natural size that the `--scale` option of the
  tool is, `Mermaid` and `MathMl` are the typed options of a diagram and of an equation, and `RasterScale` (1 by
  default) is how sharp the pictures that stay pixels are drawn inside a vector result, as a factor of their placement.
- **An SVG drawing is flattened in memory.** Every `<image href>` is read through `Resources` relative to the location
  of the file that holds it (a nested drawing relative to itself, at most four levels deep, with its own fragment): a
  linked Mermaid, PlantUML, Vega-Lite, MathML or SVG file is spliced in as vector graphics (its text stays text, its ids
  are prefixed `cnv1-`, `cnv2-`, ... so nothing collides), and a PDF page, a slide, a Visio page, an OpenSCAD model and
  a raster file are embedded as a PNG picture at the size of the placement times `RasterScale` (a PNG, JPEG or GIF file
  as its own bytes), so the result is one picture that needs no other file. A link the resolver does not have, or
  refuses, stays as written and is a note with the wording of the file route (`svg-image-unresolved`,
  `image-access-denied`); with `ThrowOnUnsupportedFeature` it is an error. A drawing that links no file and asks for
  no size is returned as it is. The text has the size of the pixel render of the same options: the natural size of the
  drawing without a size, a scale or one dimension, the scaled size with `Scale`, the aspect-preserving size with
  `Width` or `Height` alone, and the box with both; the `viewBox` of the drawing (its natural size when it has none)
  maps its content into that size, and `Width` and `Height` of the picture are that size, so they equal what `Render`
  gives. `Background` applies to the pixels of `Render`, not to the SVG text of a drawing. The limits of the options
  (`MermaidLimits`, `MaxDecodedPixels`, ...) apply to every file it links. The flatten of a file with `SvgFlattener` is
  unchanged, and the in-memory flatten is the same code with a resolver in place of the file system.
- **Confinement.** The resolver is the whole policy. `Scope.Contained(root, [folders], LinkMode.Within)` reads only
  files under the folders and follows a link only when its target is inside them, `LinkMode.Block` refuses every link,
  and a reference outside the roots and a rooted path are refused by the resolver: `image-access-denied` for a picture
  (the error `file-access-denied` for an include or a data file, and with `ThrowOnUnsupportedFeature`). A remote URL
  (`https:`), a network path (`//server/share`, `\\server\share`) and a `file:` URI with a host are never loaded and are
  not a decision of the policy: a picture is the warning `svg-image-unresolved` (the error `unsupported-feature` with
  `ThrowOnUnsupportedFeature`) and an include or a data file is an error. Nothing behind a refused or
  unloaded reference is read. `MemoryResources` serves bytes the host holds and `Overlay` puts one over another, so a
  host can serve the files of the document from memory and the rest from a confined scope.
- **PDF, PPTX and VSDX** are pixels, drawn at the size of the placement of the picture (`Width` and `Height`), a model
  from the view of its fragment; to place them in a vector document the host embeds the pixels or lets a drawing do it
  as above.

<!-- compile -->

```csharp
using DemaConsulting.CanvasNet.Viewer;
using DemaConsulting.FileScope;

// A drawing at docs/figure.svg that links img/photo.png and flow.mmd, confined to the docs folder of a site
var site = "/site";
using var scope = Scope.Contained(site, [Path.Join(site, "docs")], LinkMode.Within);
var recording = scope.Recording();      // what was asked of the resolver, and what it decided

using var figure = CanvasNetViewer.RenderPicture(
    File.OpenRead("figure.svg"),
    ContentLocation.Parse("docs/figure.svg"),
    new ViewerRenderOptions { Resources = recording, RasterScale = 2 });

Console.WriteLine(figure.Kind);          // Vector: the diagram spliced in, the photo embedded as a PNG data URI
foreach (var access in recording.Accesses)
{
    Console.WriteLine($"{access.Reference}: {(access.Decision.IsAllowed ? "read" : "refused")}");
}
```

#### Moving from `FileAccessPolicy` to a resolver

`FileAccessPolicy`, `ViewerRenderOptions.Folder` and `FileAccess`, `SourceOptions.FileAccess`, and the `FileResolver`
callbacks of the OpenSCAD and Vega-Lite options keep working unchanged and are **superseded**: nothing is removed and
nothing is marked obsolete in this version. New code gives the render a resolver. The nearest equivalents:

| Before | Now |
| --- | --- |
| `FileAccess = AllowAll` | `Resources = Scope.Trusted(folder)` |
| `UnderRoots(folders)` | `Scope.Contained(folder, folders, LinkMode.Within)` |
| `NoSymlinks` | `Scope.Contained(folder, [folder], LinkMode.Block)` |
| `FromDelegate(name, check)` | `Scope.Trusted(folder).Filter(deny)` |
| a `FileResolver` callback | an `IResourceResolver` of your own, or `MemoryResources` |
| a `Folder` and a stream | `RenderPicture(stream, location)` with `Resources` |

`FileAccessPolicy.ToResolver(baseDirectory)` returns a resolver (a `PolicyResourceResolver`, which owns the scope it
created: dispose it) that applies a policy you already have, for the policies above; it is an approximation where a
policy depends on the file that is read (`NoSymlinks` anchors each file at its own folder), so prefer a `Scope` for a
new host. The resolver is also available to the lower layers: `CanvasNetViewer.CreateImageResolver(resources, referrer)`
is the image resolver of a drawing that you render yourself (the folder overloads are unchanged), and
`ScadOpenOptions.Resources`, `VegaLiteOpenOptions.Resources` and `PlantUmlOpenOptions.Resources` (with a `Referrer`) are
the same seam for the format packages. The tool and the Pandoc filter stay file to file and keep `--file-access`.

#### Handling render errors

`Render` reports every failure of the input as one exception type, `ViewerException`, so a program can turn it into a
message, or a model can fix the source it wrote, without parsing the text:

- `Code` is the stable code of `ErrorCodes`, the same the `canvasnet` tool prints for the same file: `input-not-found`,
  `unsupported-format`, `input-unreadable` (not a regular file, larger than 16 MiB, or unreadable), `corrupt-input`,
  `scad-error`, `vega-lite-error`, `mermaid-error`, `plantuml-error`, `mathml-error`, `unsupported-feature` (with
  `ThrowOnUnsupportedFeature`), `file-access-denied`, `budget-exceeded` (a limit of a format library, or
  `MaxDecodedPixels`), `page-out-of-range`, `size-limit`, `usage-error`, `positions-unmatched` (with
  `ThrowOnUnsupportedFeature`, a selector of `Positions` that matched nothing), `svg-binding-failed` (with
  `ThrowOnUnsupportedFeature`, an SVG position binding that was not resolved), and `operation-failed` for any other
  failure of a source.
- `Location` (an `ImageDiagnosticLocation`, or null) says where an error in the source is: `File`, `Line` and `Column`
  (1-based, null when unknown) and, for a chart, the JSON `Pointer`. Malformed SVG markup has the line and column of the
  XML error.
- `DetailCode` is the code of the format library, or null: `mermaid-syntax-error`, `plantuml-syntax-error`,
  `mathml-syntax-error`, `scad-syntax-error`, or the feature of an `unsupported-feature` failure (a `vl-*` id for a
  chart). A Vega-Lite specification or render error has none: the library gives it no code.
- `Hint` suggests a fix. Neither it nor the message names an option of the command-line tool.
- `InnerException` is the original exception: the exception of the format library (`MermaidSyntaxException`,
  `VegaLiteRenderException`, ...), or the `ImageSourceBudgetException` with its pixel counts. A denied include or data
  file keeps the `FileReferenceException` in the chain.

`Render(stream, fileName)` refuses a stream that cannot be read (`CanRead` is false) with an `ArgumentException`
before it reads anything; a stream whose reading fails is `input-unreadable`.

<!-- compile -->

```csharp
using System.Text;
using DemaConsulting.CanvasNet.Viewer;
using DemaConsulting.CanvasNet.Viewer.Imaging;

var source = "flowchart LR\n  A -> B\n";
try
{
    using var image = CanvasNetViewer.Render(new MemoryStream(Encoding.UTF8.GetBytes(source)), "diagram.mmd");
    Console.WriteLine($"{image.Surface.Width}x{image.Surface.Height}");
}
catch (ViewerException ex)
{
    // mermaid-error/mermaid-syntax-error at line 2, column 5
    Console.Error.WriteLine($"{ex.Code}/{ex.DetailCode} at line {ex.Location?.Line}, column {ex.Location?.Column}");
    Console.Error.WriteLine(ex.Message);
    if (ex.Hint is { } hint)
    {
        Console.Error.WriteLine(hint);
    }

    Console.Error.WriteLine(ex.InnerException?.GetType().Name);   // MermaidSyntaxException
}
```

A picture that an SVG file embeds and that fails in its own source has the same code, location and detail code, with a
message that names both files (`'doc.svg' embeds 'flow.mmd': ...`). A resolver you drive yourself with
`CreateImageResolver` keeps its own contract: a broken picture throws `ImageSourceException` with the library exception
as its `InnerException`.

#### Limits of charts and diagrams

Every Vega-Lite chart, Mermaid diagram, PlantUML diagram, and MathML equation is drawn under the resource limits of its
library (`VegaLiteLimits`, `MermaidLimits`, `PlantUmlLimits`, `MathMlLimits`: the length of the source, nodes, edges,
elements, data rows, fields, includes, table cells, layout work, painted pixels, and so on), so a hostile source fails
instead of exhausting memory and time. `ViewerRenderOptions.VegaLiteLimits`, `MermaidLimits`, `PlantUmlLimits`, and
`MathMlLimits` set them for one render: tighter for source written by a user or a model, or looser for a large diagram
you trust. They apply to the rendered file and to every chart, diagram, and equation it embeds, at any level, and the
probe of a file uses them as well as its render, so a raised limit is not refused early. Null (the default) keeps the
defaults of the library.

<!-- compile -->

```csharp
using DemaConsulting.CanvasNet.MathMl;
using DemaConsulting.CanvasNet.Mermaid;
using DemaConsulting.CanvasNet.PlantUml;
using DemaConsulting.CanvasNet.VegaLite;
using DemaConsulting.CanvasNet.Viewer;
using DemaConsulting.CanvasNet.Viewer.Imaging;

// Tighter limits for charts, diagrams, and equations that a model writes
var options = new ViewerRenderOptions
{
    VegaLiteLimits = new VegaLiteLimits { MaxDataRows = 10_000, MaxSceneItems = 20_000 },
    MermaidLimits = new MermaidLimits { MaxNodes = 200, MaxEdges = 300 },
    PlantUmlLimits = new PlantUmlLimits { MaxNodes = 200, MaxEdges = 300, MaxIncludes = 4 },
    MathMlLimits = new MathMlLimits { MaxElements = 5_000, MaxNestingDepth = 64 }
};

try
{
    using var image = CanvasNetViewer.Render("chart.vl.json", options);
    Console.WriteLine($"{image.Surface.Width}x{image.Surface.Height}");
}
catch (ViewerException ex) when (ex.Code == ErrorCodes.BudgetExceeded)
{
    Console.Error.WriteLine(ex.Message);   // names the limit, for example MaxDataRows
}
```

> **Warning:** raise a limit only for content you trust. The defaults are what keeps a hostile chart or diagram from
> exhausting memory and time; a raised limit gives that protection up.

Any value the limit types accept may be set, lower or higher than the default. The types check each value when it is
set (a value below 1 throws `ArgumentOutOfRangeException`) and cap the depths that bound recursion, whatever you ask:
`VegaLiteLimits.MaxJsonDepth` and `MaxExpressionDepth` at 256 and `MaxCompositionDepth` at 64,
`MermaidLimits.MaxNestingDepth` and `MaxYamlDepth` at 256, and `PlantUmlLimits.MaxNestingDepth` at 256 and
`MaxIncludeDepth` at 64; `MathMlLimits.MaxNestingDepth` refuses a value above 1,024. A source over a limit is a
`ViewerException` whose message names the limit: `budget-exceeded` for most limits (with the detail code
`mermaid-limit-exceeded`, `plantuml-limit-exceeded`, or `mathml-limit-exceeded` for a diagram or an equation),
`corrupt-input` for a source longer than `MaxTextSize` or `MaxSourceLength`, and `vega-lite-error` for a limit of the
structure met while a specification is read, such as its JSON depth. The triangle limit of a model is
`ScadViewOptions.MaxTriangles` of `ViewerRenderOptions.Scad`; unlike these limits, it applies only to the
rendered model, not to a model the file embeds. The `canvasnet` tool always uses the defaults of the libraries.

#### Choosing which linked files may be read

The file you name is always read: the policy protects against what a document references, not against the file you
asked for. Every file the document references - the links of an SVG file, the includes of a model, the data files of a
chart, the pictures of a diagram, also inside an embedded file - is read under one **file-access policy**. The default,
`FileAccessPolicy.AllowAll`, reads every regular local file, as Pandoc does. To render documents you do not trust,
confine them; this is the old folder sandbox (see the core user guide, *Migrating from the Folder Sandbox*):

<!-- compile -->

```csharp
using DemaConsulting.CanvasNet.Files;
using DemaConsulting.CanvasNet.Viewer;
using DemaConsulting.CanvasNet.Viewer.Imaging;

var folder = Path.GetFullPath("uploads");
var confined = FileAccessPolicy.Combine(FileAccessPolicy.UnderRoots(folder), FileAccessPolicy.NoSymlinks);

try
{
    using var image = CanvasNetViewer.Render(
        Path.Combine(folder, "diagram.svg"),
        new ViewerRenderOptions { FileAccess = confined, ThrowOnUnsupportedFeature = true });
    Console.WriteLine($"{image.Surface.Width}x{image.Surface.Height}");
}
catch (ViewerException ex) when (ex.Code == ErrorCodes.FileAccessDenied)
{
    Console.Error.WriteLine(ex.Message);   // names the link and the policy
}

// The Imaging operations take the same policy: the probe reads the data files of the chart under it
var info = SourceLoader.Probe(Path.Combine(folder, "chart.vl.json"), confined);
ImageRenderer.Execute(info, new RenderRequest("out/chart.png") { Source = new SourceOptions { FileAccess = confined } });
```

A link that the policy denies is the warning `image-access-denied` and draws nothing; with `ThrowOnUnsupportedFeature`
it is a `ViewerException` with the code `file-access-denied`. A denied include of a model or data file of a chart always
fails with `file-access-denied`. The `Imaging` operations carry the policy in `SourceOptions.FileAccess`,
`FlattenRequest.FileAccess`, and `MontageRequest.FileAccess`, and `SourceLoader.Probe(path, policy)` and
`SourceLoader.Probe(input, policy)` apply it to the files a probe reads; the overloads without a policy use
`FileAccessPolicy.AllowAll`. A probe's facts carry the policy it was made under, so pass the same policy to the render
(`SourceOptions.FileAccess`, and the same for `FlattenRequest` and `MontageRequest`): a render given facts probed under
another policy fails with `usage-error`. The policy confines the files a document references; the file you name and the
outputs are used as given. Every resource limit holds whatever the policy.

To render page 2 of a PDF document at 192 dpi, over light gray, in memory:

<!-- compile -->

```csharp
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Viewer;

using var page = CanvasNetViewer.Render(
    "reports/q3.pdf",
    new ViewerRenderOptions { Page = 2, Dpi = 192, Background = new Rgba32(240, 240, 240, 255) });

Console.WriteLine($"page {page.Page} of {page.PageCount}: {page.Surface.Width}x{page.Surface.Height}");
foreach (var note in page.Diagnostics)
{
    Console.WriteLine($"{note.Severity} {note.Code}: {note.Message}");
}
```

A model with anchors, a named view, and its notes (`Detail` is the finer identifier of the library and `Location` the
position in the model file):

<!-- compile -->

```csharp
using DemaConsulting.CanvasNet.Viewer;
using DemaConsulting.CanvasNet.Viewer.Imaging;

using var image = CanvasNetViewer.Render(
    "models/bracket.scad",
    new ViewerRenderOptions { Width = 600, Scad = new ScadViewOptions { View = "front", ViewGiven = true } });

foreach (var anchor in image.Anchors)
{
    Console.WriteLine($"{anchor.Name}: pixel {anchor.PixelX}, {anchor.PixelY}");
}

foreach (var line in image.Echo)
{
    Console.WriteLine($"echo: {line}");
}

foreach (var note in image.Diagnostics)
{
    Console.WriteLine($"{note.Code} {note.Detail} at {note.Location?.File}:{note.Location?.Line}: {note.Message}");
}
```

A Mermaid diagram or a Vega-Lite chart reports where its features land, for callouts and leader lines:
`ViewerRenderOptions.Positions` takes a core `PositionSelection` (see *Feature Positions* in the core user guide, and
the Mermaid and Vega-Lite guides for the kinds and ids), and `ViewerImage.Positions` lists the `ImagePosition` items
the selectors matched, with their boxes and pixels in `Surface` (they follow the fit into a `Width` by `Height` box as
the pixels do). At most 1000 are returned; `ViewerImage.PositionsTruncated` is true when more matched. Every other kind
of file ignores the option, and a picture the rendered file embeds never reports positions. A selector that matches
nothing is the note `positions-unmatched`, which names it; with `ThrowOnUnsupportedFeature` it is a `ViewerException`
with the code `positions-unmatched`. The `Imaging` operations take the selection in `SourceOptions.Positions`:
`SourceLoader.Load` gives the positions in `LoadedSource.Positions` (and `PositionsTruncated`) in the pixels of the
loaded surface, before any pipeline step, and `ImageRenderer` gives them in `RenderedPage.Positions` in the written
image, after the pipeline. To follow the steps of your own `ImagePipeline.Apply`, pass the positions, the size of the
loaded surface, and its `applied` operations to `ImagePipeline.MapPositions`: the steps are combined first, the pixel
and the four corners of each box are moved once (a rotated box is the smallest upright box around its corners), a crop
moves a box but does not cut it, the color steps and the grid change nothing, and after a `deskew` that corrected the
image every box and pixel is `null`.

<!-- compile -->

```csharp
using DemaConsulting.CanvasNet.Positions;
using DemaConsulting.CanvasNet.Viewer;
using DemaConsulting.CanvasNet.Viewer.Imaging;

using var image = CanvasNetViewer.Render(
    "diagrams/flowchart.mmd",
    new ViewerRenderOptions { Width = 800, Positions = PositionSelection.Parse(["node:send", "edge"]) });

foreach (var position in image.Positions)
{
    Console.WriteLine($"{position.Kind} {position.Id}: box {position.Box}, pixel {position.Pixel}");
}

foreach (var note in image.Diagnostics)
{
    Console.WriteLine($"{note.Code}: {note.Message}");   // positions-unmatched names a selector that matched nothing
}

// The same through the operations of the tool: the positions in the written image
var info = SourceLoader.Probe("charts/bar.vl.json");
var request = new RenderRequest("out/bar.png")
{
    Source = new SourceOptions { Width = 600, Positions = PositionSelection.Parse(["mark:x=B", "axis"]) },
};
var page = ImageRenderer.Execute(info, request).Pages[0];
Console.WriteLine($"{page.Positions.Count} positions, truncated: {page.PositionsTruncated}");
```

The parameters of a Vega-Lite chart are set with `ViewerRenderOptions.VegaLite`, a `ChartOptions` whose `Parameters`
take what
`VegaLiteRenderOptions.Parameters` takes (a number, text, a boolean, `null`, a list, or a dictionary, and for a
selection the shape of its
initial state). They are checked before the file is read (`ArgumentOutOfRangeException` for what the library rejects),
the
chart is laid out from them (so its size follows a parameter that changes the layout), and a name the chart does not
declare is a
`ViewerException` with the code `vega-lite-error` that lists the declared ones (`WarnOnUnknownParameters = true` makes
it the
warning `vl-param-unknown` instead, as for a link):

<!-- compile -->

```csharp
using DemaConsulting.CanvasNet.Viewer;
using DemaConsulting.CanvasNet.Viewer.Imaging;

using var chart = CanvasNetViewer.Render(
    "charts/sales.vl.json",
    new ViewerRenderOptions
    {
        VegaLite = new ChartOptions
        {
            Parameters = new Dictionary<string, object?>
            {
                ["threshold"] = 5.0,
                ["brush"] = new Dictionary<string, object?> { ["x"] = new object[] { 2, 6 } }
            }
        }
    });

Console.WriteLine($"{chart.Format}: {chart.Surface.Width}x{chart.Surface.Height}");
```

`Render` returns pixels and writes no file. To save them with a format or a quality, use the writer of the `Imaging`
namespace (the third argument is the file you rendered, which the output may not be):

<!-- compile -->

```csharp
using DemaConsulting.CanvasNet.Viewer;
using DemaConsulting.CanvasNet.Viewer.Imaging;

using var image = CanvasNetViewer.Render("models/part.scad", new ViewerRenderOptions { Width = 512 });
var written = ImageWriter.Write(
    image.Surface, "part.jpg", "models/part.scad", WriteOptions.Default with { Quality = 85 });
Console.WriteLine($"{written.Path}: {written.Width}x{written.Height}, {written.Bytes} bytes");
```

#### Doing what the canvasnet commands do, from code

Everything the `canvasnet` command-line tool does with images is a call of the `Imaging` namespace of the Viewer package
(`DemaConsulting.CanvasNet.Viewer.Imaging`); the tool only parses a command line into the same requests and prints the
results. Each operation takes plain request values and returns plain result values, and every expected failure is a
`ViewerException` (see *Handling errors* below). The paths of the operations are file paths, as on the command line.

Three conventions hold for every request type, so that a request with nothing but its required members does what the
command does without options:

- **The constructor takes only what is required; everything optional is an `init` property whose default is the default
  of the command line.** `new RenderRequest("out.png")`, `new MontageRequest("sheet.png")`, `new SheetOptions()`,
  `new WriteOptions()` (also `WriteOptions.Default`), `new SourceOptions()`, and `new CompareRequest(a, b)` are complete
  requests, and `with` works on them. Set a property only to change it.
- **Pages are numbered from 1**, as `--page` is: `SourceOptions.Page`, `MontageRequest.Page`, `SourcePage.Number`, and
  the
  `{page}` placeholder of an output name all start at 1 (the format packages themselves, such as `PdfDocument.Render`
  and `PptxDocument.Render`, count from 0; do not mix the two). The `Index` and `InputIndex` of a `MontageCell` are
  positions in a list and start at 0.
- **Numbers are in the units of the command line**: sizes in pixels, angles in degrees, and for a comparison the units
  of the table in *`compare`* below.
- **Some requests have a factory.** `InspectRequest.ForColors(count)` and `InspectRequest.ForPixel(point, radius)` build
  the two kinds (a pixel inspection needs a point, which a constructor cannot require). The result is a record, so add
  more with a `with` expression, for example `InspectRequest.ForColors(5) with { Operations = [new TrimOperation(8)] }`.
  An object initializer cannot follow a method call, so `InspectRequest.ForColors(5) { Operations = ... }` does not
  compile; after `new InspectRequest(InspectKind.Colors)` it does.

**Which call do I need: a file or pixels?** `ImageRenderer.Execute` **writes files** and returns where it wrote them
(`RenderedPage.Result` is a `WriteResult` with `Path`, `Format`, `Width`, `Height`, `Bytes`, and `Flattened`; it has no
`Surface`). To get **pixels in memory**, use `CanvasNetViewer.Render` (a `ViewerImage`) for one call without options, or
`SourceLoader.Load` (a `LoadedSource`) with the page, resolution, EXIF, and model options of the tool. Either surface
can
be written with the options of a render by `ImageWriter.Write(surface, path, inputPath, options)`.

- `ImageRenderer.Execute(info, request)` gives files on disk and a `RenderResult` (paths and sizes, no pixels)
- `CanvasNetViewer.Render(path, options)` gives a `ViewerImage`, which you dispose
- `SourceLoader.Load(info, options)` gives a `LoadedSource`, which you dispose

**`formats` - what can be read and written.** The input kinds by extension, and the output formats by extension:

<!-- compile -->

```csharp
using DemaConsulting.CanvasNet.Viewer.Imaging;

foreach (var (extension, kind) in SourceLoader.ExtensionKinds)      // .png, .svg, .pdf, .scad, ... -> SourceKind
{
    Console.WriteLine($"{extension} -> {kind}");
}

foreach (var (extension, format) in ImageWriter.ExtensionFormats)   // .png, .jpg, .bmp, .tif, .svg -> OutputFormat
{
    Console.WriteLine($"{extension} -> {format}");
}
```

**`info` - the facts of a file, without rendering it.** `SourceLoader.Probe` reads the header only: the detected kind,
the size, and for a document every page (a model's modules and functions, a chart's facts, are in the same record):

<!-- compile -->

```csharp
using DemaConsulting.CanvasNet.Viewer;
using DemaConsulting.CanvasNet.Viewer.Imaging;

try
{
    var info = SourceLoader.Probe("deck.pptx");
    Console.WriteLine($"{info.Format}: {info.PageCount} page(s), page 1 is {info.Width}x{info.Height} pixels");
    foreach (var page in info.Pages)
    {
        Console.WriteLine($"  page {page.Number}: {page.Width}x{page.Height}");      // 1, 2, 3, ...
    }
}
catch (ViewerException ex)
{
    Console.Error.WriteLine($"{ex.Code}: {ex.Message}");
}
```

**`render`, `convert`, and the verbs `crop`, `resize`, `rotate`, `flip`, `pad` - load, transform, write.** An
`ImageRenderer` call loads the page (or every page) of a probed source, runs an ordered pipeline of operations over it,
and writes one file for each page. The operations are records, applied in the order of the list, and the output format
is
chosen by the extension of the output, or by `WriteOptions.Format`; `WriteOptions.Quality` is the JPEG quality. All the
files are written together or none:

<!-- compile -->

```csharp
using DemaConsulting.CanvasNet.Viewer;
using DemaConsulting.CanvasNet.Viewer.Imaging;

var info = SourceLoader.Probe("part.scad");
var request = new RenderRequest("out/part.jpg")
{
    // View is iso (the default), front, back, left, right, top, or bottom; naming one is enough
    Source = new SourceOptions { Width = 800, Scad = new ScadViewOptions { View = "front" } },
    Write = WriteOptions.Default with { Quality = 85 },     // JPEG quality 1 to 100, default 90 (PNG, BMP, TIFF: none)
    Operations =
    [
        // Dimension.Percent(10) is 10 percent of the image size at this step; Dimension.Pixels(10) is 10 pixels
        new CropOperation(new GeometrySpec(
            Dimension.Percent(10), Dimension.Percent(10), Dimension.Percent(80), Dimension.Percent(80))),
        new RotateOperation(90),
        new GrayscaleOperation(),
        new GridOperation(50, null)
    ]
};

try
{
    var result = ImageRenderer.Execute(info, request);
    foreach (var page in result.Pages)
    {
        Console.WriteLine($"wrote {page.Result.Path} ({page.Result.Width}x{page.Result.Height})");
        foreach (var step in page.Operations)                 // what was done, in order, with its parameters
        {
            Console.WriteLine($"  {step.Op}");
        }
    }
}
catch (ViewerException ex)
{
    Console.Error.WriteLine($"{ex.Code}: {ex.Message} {ex.Hint}");
}
```

**Writing: `WriteOptions`.** How a file is written is `RenderRequest.Write`: `Quality` (JPEG only, 1 to 100, default
90), `Format` (`OutputFormat.Png`, `Jpeg`, `Bmp`, or `Tiff`; null takes it from the extension of the output, and wins
when set), `NoClobber` (refuse to overwrite), and `FlattenBackground` (the color a JPEG's transparency is flattened
over, white by default). Set them with `with` on the default, `Write = WriteOptions.Default with { Quality = 85 }`, or
with an initializer, `new WriteOptions { Format = OutputFormat.Jpeg, Quality = 85 }`. `MontageRequest.Write` and
`CompareRequest.Write` are the same type (for a comparison they apply to the difference, side-by-side, and overlay
pictures). You never need to render a PNG and re-encode it with a codec to get a JPEG of a given quality.

**Writing SVG.** An output named `*.svg` (or `Format = OutputFormat.Svg`) is the SVG text of the source instead of its
pixels: `ImageRenderer.Execute` writes it for a MathML or TeX math equation (drawn through the typed SVG model at the
size of its raster picture, transparent unless `SourceOptions.Background` is set), for a Mermaid diagram (its paths,
text, shadow filters, and the pictures of its nodes embedded as PNG, at the size of its raster picture, transparent
unless `SourceOptions.Background` is set; feature positions are refused with `usage-error`), for a PlantUML diagram (its
paths and text, at the size of its raster picture, over its own background unless `SourceOptions.Background` replaces
it), for a Vega-Lite chart (its marks, text, clip paths, gradients, and the pictures of its image marks embedded as PNG,
at the size of its raster picture, over the background of the chart unless `SourceOptions.Background` replaces it;
feature positions are refused with `usage-error`), and for an SVG drawing (read and written back through the model; each
element the model does not represent (`foreignObject`, scripts, metadata, animation, an unknown or foreign element) that
is dropped is an `unsupported` note, and an error under `SourceOptions.Strict`). Every other kind fails with
`unsupported-format` before anything is loaded, `Operations` are refused with `usage-error` (they work on pixels),
`WriteResult.Format` is `OutputFormat.Svg`, and the pixel writers (`ImageWriter.Write` and `ImageComparer`) refuse an
`.svg` output or the format `Svg` with `usage-error`. `MontageBuilder` writes an SVG contact sheet instead (see *Contact
sheets as SVG*). `OutputFormat.Svg` is also the `--format svg` name of the tool.

The command verbs are these operations: `crop` is `CropOperation(GeometrySpec)`, `resize` is `ResizeOperation(width,
height)`, `fit` is `FitOperation(width, height)` (add `allowUpscale: true` to enlarge), `rotate` is
`RotateOperation(degrees)` (any angle), `flip` is `FlipOperation(FlipAxis.Horizontal | Vertical)`, and `pad` is
`PadOperation(new PadSpec(left, top, right, bottom), color)`; the others are `GrayscaleOperation`, `InvertOperation`,
`ThresholdOperation`, `LevelsOperation`, `BrightnessOperation`, `ContrastOperation`, `AutoLevelsOperation` (the default
clips 1 percent at each end of the histogram, as the command does), `DeskewOperation`, `TrimOperation`, and
`GridOperation`. `SourceOptions` holds what the command-line options of a source hold (`Page`, `Dpi`, `Scale`, `Width`,
`Height`, `Background`, `Strict`, `AutoOrient`, `Filter`, `Scad` for a model's view and variables, `VegaLite` for a
chart's parameters, and `Mermaid`, a `DiagramOptions` whose `Theme` is the option behind `--theme`). The view of a
model is `ScadViewOptions.View`, one of `iso` (the default), `front`, `back`, `left`, `right`, `top`, or `bottom` (any
case; `SourceLoader.ScadViews` lists them with their angles; another name is a `usage-error`), and `Azimuth` and
`Elevation` replace its angles. Naming a view other than `iso`, or setting an angle, is all it takes: you do **not**
need
`ViewGiven`, which only matters to ask for `iso` on a model that is entirely 2D (see the property's documentation).
With `AllPages` every page of a document is written, to a folder (an output
that ends with a directory separator) or to a name that contains `{page}`, which is replaced by the 1-based page
number. To transform a surface you already have, call
`ImagePipeline.Apply(surface, operations, defaultPadColor, out var applied)`, and to write one,
`ImageWriter.Write(surface, path, inputPathForGuard, options)`; `SourceLoader.Load(path, options)` gives the pixels of
one page as a `LoadedSource` that owns a `Surface`.

**Sizes: `SourceOptions.Width` and `Height`.** Each is 1 to 8192 (a larger value is `size-limit`). With **one** side the
other keeps the aspect ratio of the source (rounded to the nearest pixel; a model is 800 x 800 naturally, so one side
gives a square). With **both**, the loaded picture is always exactly `Width` x `Height`, and the aspect ratio is handled
per kind:

- a **raster** (PNG, JPEG, BMP, TIFF, GIF, JPEG 2000) is resampled to exactly that size, so it is **stretched** when the
  aspect ratio differs (add a `FitOperation` after loading to keep the ratio);
- an **SVG** is drawn at that size and fitted by its own `preserveAspectRatio` (by default the aspect ratio is kept and
  the drawing is centered);
- a **PDF, PPTX, or VSDX** page is fitted inside the box and centered, never stretched, with `Background` in the margin;
- an **OpenSCAD** model is framed to the box (not stretched), and a **Vega-Lite** chart, a **Mermaid** or **PlantUML**
  diagram, or a **MathML** equation is scaled uniformly and centered over its background.

`Scale` takes precedence: when it is set, `Width` and `Height` are ignored (the command line rejects the combination).
`CanvasNetViewer.Render` is different for a raster: with both sizes it fits the picture inside the box over a
transparent margin, unless its `Background` is set (see `ViewerRenderOptions`).

**Cropping.** Every value of a `GeometrySpec` is a non-negative `Dimension` (`Dimension.Pixels(n)` or
`Dimension.Percent(n)`): the origin must be 0 or more, the width and the height must be more than 0, and a percentage
must be at most 100, otherwise the call fails with a `usage-error` before anything is loaded. There is no negative or
"inset" form, so to cut 20 pixels off every side, give the region that is left. A region that extends beyond the right
or the bottom edge is cut at the edge; one that starts at or beyond an edge is a `usage-error`. A percentage is of the
size of the image at that step of the pipeline (after the operations before it):

<!-- compile -->

```csharp
using DemaConsulting.CanvasNet.Viewer;
using DemaConsulting.CanvasNet.Viewer.Imaging;

var info = SourceLoader.Probe("scan.png");
const int inset = 20;

// 20 pixels off every side of the picture: the region starts at (20, 20) and is 40 pixels smaller in each direction
var pixels = new CropOperation(new GeometrySpec(
    Dimension.Pixels(inset), Dimension.Pixels(inset),
    Dimension.Pixels(info.Width - 2 * inset), Dimension.Pixels(info.Height - 2 * inset)));

// when the size is not known (or later steps change it), a percentage works at any size: 5 percent off every side
var percent = new CropOperation(new GeometrySpec(
    Dimension.Percent(5), Dimension.Percent(5), Dimension.Percent(90), Dimension.Percent(90)));

try
{
    ImageRenderer.Execute(info, new RenderRequest("cropped.png") { Operations = [pixels] });
    ImageRenderer.Execute(info, new RenderRequest("cropped-percent.png") { Operations = [percent] });
}
catch (ViewerException ex) when (ex.Code == ErrorCodes.UsageError)
{
    Console.Error.WriteLine($"{ex.Message} {ex.Hint}");    // for example a picture of 40 pixels or less
}
```

The width and the height of `info` are those of page 1 at its natural size; when you set `SourceOptions.Width`,
`Dpi`, or `Scale`, or put a resize in front of the crop, work in percent or take the size from the earlier step.

**Every page of a document.** `AllPages` writes one file for each page; `{page}` in the output name is the page number,
counted from 1:

<!-- compile -->

```csharp
using DemaConsulting.CanvasNet.Viewer;
using DemaConsulting.CanvasNet.Viewer.Imaging;

var info = SourceLoader.Probe("deck.pptx");

try
{
    SourceLoader.CheckPage(info, 99);        // optional: fails now, with page-out-of-range, before any work is done
}
catch (ViewerException ex) when (ex.Code == ErrorCodes.PageOutOfRange)
{
    Console.Error.WriteLine($"The deck has {info.PageCount} slides.");
}

var all = ImageRenderer.Execute(info, new RenderRequest("slides/slide-{page}.png") { AllPages = true });
Console.WriteLine(string.Join(", ", all.Pages.Select(page => $"{page.Page} -> {page.Result.Path}")));   // 1 -> ...

var third = ImageRenderer.Execute(
    info, new RenderRequest("slide3.png") { Source = new SourceOptions { Page = 3, Dpi = 150 } });
Console.WriteLine(third.Pages[0].Result.Path);
```

**`inspect colors` and `inspect pixel` - numbers instead of a picture.** The operations of the request run first, so you
can measure the picture after a trim or a crop:

<!-- compile -->

```csharp
using DemaConsulting.CanvasNet.Viewer.Imaging;

var info = SourceLoader.Probe("photo.jpg");

// The request is a record: the factory gives the kind and `with` sets the rest. This is the same request as
// new InspectRequest(InspectKind.Colors) { Count = 5, Operations = [new TrimOperation(8)] }
var colors = ImageInspector.Execute(
    info, InspectRequest.ForColors(5) with { Operations = [new TrimOperation(8)] });
foreach (var color in colors.Colors!.Colors)              // the dominant colors, largest first
{
    Console.WriteLine($"{color.Color} {color.Fraction:P1}");
}

// A pixel needs a point, so use the factory; the point is in the coordinates after the operations
var pixel = ImageInspector.Execute(
    info, InspectRequest.ForPixel(new PixelPoint(10, 20), radius: 1) with { Operations = [new TrimOperation(8)] });
Console.WriteLine($"{pixel.Pixel!.Pixel} luma {pixel.Pixel.Luma}");
```

**`compare` - how different are two images?** Two inputs are brought to one size (`Resize`), measured, checked against
thresholds, and, if asked, written as a difference picture, a side-by-side picture, or an overlay. A threshold that is
not met is **data** in the result (`Passed` is false), not an exception; you decide what a miss means. The numbers have
fixed scales, and a threshold limit must be given in the same unit as its metric:

| Metric (`ThresholdMetric`) | Unit and range | A threshold is |
| -------------------------- | ---------------------------------------------------------------- | -------------- |
| `Mae`, `Rmse`, `MaxDiff` | the 0 to 255 channel scale (not 0 to 1); 0 is identical | a maximum |
| `CellRmse` | the 0 to 255 scale of the worst cell of the grid | a maximum |
| `DiffRatio` | a fraction from 0 to 1 (not a percent) of the pixels that differ | a maximum |
| `Psnr` | decibels; higher is better, identical images are infinite | a minimum |
| `Ssim` | from -1 to 1; 1 is identical | a minimum |

An RMSE limit of 10 is therefore about 4 percent of full scale. `Tolerance` (0 to 255) only decides which pixels count
as different for `DiffRatio` and the differing-pixel count (a pixel differs when any of its R, G, or B channels differs
by more than `Tolerance`); it does not change the other metrics.

`Resize` chooses the common size: `ResizeTarget.ToInputA` loads the second input at the size of the first,
`ResizeTarget.ToInputB` the reverse, `ResizeTarget.To(width, height)` loads both at an explicit size (1 to 8192), and
null compares the inputs at their own sizes (which must then be equal, otherwise the call fails with `size-mismatch`).
A vector input is drawn at the target size and a raster is fitted into it with `Fit` and `Filter`:

<!-- compile -->

```csharp
using DemaConsulting.CanvasNet.Viewer;
using DemaConsulting.CanvasNet.Viewer.Imaging;

var request = new CompareRequest(
    new CompareInput("a", SourceLoader.Probe("reference.png")),
    new CompareInput("b", SourceLoader.Probe("redraw.svg")))
{
    Resize = ResizeTarget.ToInputA,                  // load b at the size of a
    Tolerance = 8,                                   // 0-255: a pixel differs when a channel differs by more than 8
    Thresholds =
    [
        new ComparisonThreshold(ThresholdMetric.Rmse, 10),        // 0-255 scale: at most about 4% of full scale
        new ComparisonThreshold(ThresholdMetric.DiffRatio, 0.01), // a fraction: at most 1% of the pixels differ
        new ComparisonThreshold(ThresholdMetric.Ssim, 0.95)       // a minimum
    ],
    DiffPath = "diff.png"
};

try
{
    var comparison = ImageComparer.Execute(request);
    Console.WriteLine($"RMSE {comparison.Metrics.Rmse:F2} of 255, SSIM {comparison.Metrics.Ssim:F4}");
    foreach (var cell in comparison.Comparison.WorstCells(3))      // the grid cells that differ most
    {
        Console.WriteLine($"cell {cell.Column},{cell.Row}: RMSE {cell.Rmse:F2}");
    }

    foreach (var check in comparison.Checks)
    {
        var verdict = check.Passed ? "passed" : "failed";
        Console.WriteLine($"{ImageComparison.MetricName(check.Metric)}: {verdict} ({check.Value}, limit {check.Limit})");
    }

    Console.WriteLine(comparison.Checks.All(check => check.Passed) ? "images match" : "images differ");
}
catch (ViewerException ex) when (ex.Code == ErrorCodes.SizeMismatch)
{
    Console.Error.WriteLine($"{ex.Message} {ex.Hint}");
}
```

The result is flat: `comparison.Metrics` holds the numbers (`Mae`, `Rmse`, `Psnr`, `Ssim`, `DiffRatio`, `MaxDiff`,
`Identical`), `comparison.Comparison` is the full measurement (`Cells`, `WorstCells`, `MaxCellRmse`, the tolerance), and
`comparison.A`, `comparison.B`, `comparison.Checks`, and `comparison.Pictures` describe the two sides, the thresholds,
and the pictures written.

**`montage` - a contact sheet.** The sources are opened one at a time, so the memory is the sheet plus one source. The
label under a cell is the file name of the input, followed by `#` and the fragment of the input when it has one, and by
`p{page}` for a page of a document that the fragment does not name (`Labels = true` draws
it, and `MontageCell.Label` is the text). `Page` is 1-based; null shows page 1:

<!-- compile -->

```csharp
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Viewer;
using DemaConsulting.CanvasNet.Viewer.Imaging;

var infos = Directory.GetFiles("assets").Select(SourceLoader.Probe).ToList();   // images, and documents (first page)
var request = new MontageRequest("sheet.png")
{
    Sheet = new SheetOptions
    {
        Columns = 4,                       // 0 chooses a roughly square grid
        CellWidth = 200,
        CellHeight = 150,
        Background = new Rgba32(255, 255, 255, 255),
        Labels = true
    }
};

try
{
    var montage = MontageBuilder.Execute(infos, request);
    Console.WriteLine($"{montage.Layout.Width}x{montage.Layout.Height}, {montage.Cells.Count} cells");
    foreach (var cell in montage.Cells)
    {
        Console.WriteLine($"{cell.Label} at {cell.X},{cell.Y}");
    }
}
catch (ViewerException ex)
{
    Console.Error.WriteLine($"{ex.Code}: {ex.Message}");
}
```

**Contact sheets as SVG.** Name the output `sheet.svg` (or set
`Write = WriteOptions.Default with { Format = OutputFormat.Svg }`) and `MontageBuilder.Execute` writes the same sheet -
the layout, background, labels, and fit above - as one SVG. An input that `SourceLoader.CanWriteSvg` accepts (a MathML
equation, a Mermaid or PlantUML diagram, a Vega-Lite chart, an SVG drawing, which is flattened self-contained first) is
spliced into its cell as vector graphics with its text as text, by the splicer of `SvgFlattener`; every other input (a
raster image, a page of a document, an OpenSCAD model) is a PNG picture of its cell with the pixels the sheet of pixels
has there. A vector input that cannot be spliced (it refers to a file outside itself, or would exceed the elements or
depth an SVG reader accepts) is a PNG picture too, with the warning `MontageBuilder.VectorFallbackCode`
(`svg-montage-vector-fallback`). `MontageCell.Mode` is `SvgFlattener.VectorMode` or `SvgFlattener.RasterMode` (every
cell of a sheet of pixels is raster), the ids of each cell are prefixed (`cell1-`, ...) so two copies of one diagram
never clash, a label is a `text` element at the place of the pixel label, and `MontageRequest.MaxOutputBytes` (64 MiB by
default) bounds the size of the sheet, which must also be a file the SVG reader accepts (at most 5,000,000 characters
that are not embedded image data, and 64 MiB of characters of embedded image data in all, which the PNG cells and the
pictures inside vector cells are charged to): a larger one fails with `size-limit` and nothing is written.
`SvgFlattener` keeps the same budgets for a copy, so every copy and sheet the library writes can be read back, a big
embedded photo included.

**`flatten` - an SVG drawing for other SVG readers.** A browser or WeasyPrint shows nothing for an
`<image href="flow.mmd">` (or a model, a chart, a page of a document, or a nested SVG file that links one).
`SvgFlattener.Execute` writes a copy of the drawing in which each such link is replaced by the picture: a diagram or an
equation (any kind `SourceLoader.CanWriteSvg` accepts) spliced in as vector graphics in place of its `image` element,
and every other kind a PNG picture of its placement size times
`Scale`, as a `data:` URI, drawn with the resolver of `render` (relative to the folder of the drawing, under the policy
of `FlattenRequest.FileAccess`, with the same limits); each `FlattenedImage` reports its `Mode` (`vector`, `raster`, or
`mixed`), and with `SelfContained` an SVG file the drawing links is spliced in too. When the drawing links no
such picture nothing is written and `Flattened` is false, so the original can be used as it is. A link to such a file
that the drawing, or an SVG file it shows, never shows (hidden, or an unused definition) is the warning
`SvgFlattener.ImageNotDrawnCode` (`svg-flatten-image-not-drawn`). The position bindings of the drawing are baked into
the copy with the numbers of the pictures that replace the links (no linked file is drawn twice for them), their `cn:`
attributes are removed, and `ResolvedBindings` and `UnresolvedBindings` count them; a binding that is not resolved stays
as it is and is a warning, or with `Strict` the error `svg-binding-failed`. The copy is written from the same typed SVG
model the renderer draws, as standard SVG: the shapes, text, gradients, patterns, clip paths, masks, markers, filters,
titles, and descriptions of the drawing come back (a style sheet resolved onto the elements it styles), while what the
model does not carry - comments and formatting, `metadata`, `script`, `foreignObject`, and the elements of other
namespaces such as `inkscape:` - is left out, each dropped element a warning in `Diagnostics` with its line, and the
attributes it does not use one warning for each namespace and each kind of element (`svg-dropped-attributes`, with the
count, some names, and the first line; none for `xmlns` declarations and the `version` of the root); all are
`unsupported-feature` with `Strict`:

<!-- compile -->

```csharp
using DemaConsulting.CanvasNet.Viewer;
using DemaConsulting.CanvasNet.Viewer.Imaging;

try
{
    var info = SourceLoader.Probe("dashboard.svg");
    var result = SvgFlattener.Execute(info, new FlattenRequest("print/dashboard.svg") { Scale = 2 });
    if (!result.Flattened)
    {
        Console.WriteLine("nothing to flatten; use dashboard.svg as it is");
    }

    foreach (var image in result.Replaced)
    {
        Console.WriteLine($"{image.Href}: {image.Width}x{image.Height} {image.Format}");
    }

    foreach (var link in result.Rebased)                       // relative links rewritten for the folder of the copy
    {
        Console.WriteLine($"{link.Href} -> {link.NewHref}");
    }

    foreach (var note in result.Diagnostics)
    {
        Console.WriteLine($"{note.Severity} {note.Code}: {note.Message}");
    }
}
catch (ViewerException ex)
{
    Console.Error.WriteLine($"{ex.Code}: {ex.Message}");
}
```

A copy that needs no other file - for a drawing that is itself embedded as a `data:` URI, as Pandoc embeds an SVG
picture, where a relative link finds nothing - is asked for with `FlattenRequest.SelfContained`: the local files the
drawing links are embedded too (a PNG, JPEG, GIF, or WebP file as it is - a PNG, JPEG, or GIF file once it decodes as
in `render`, a WebP file after a check of its signature only - a BMP, TIFF, or JPEG 2000 file as a PNG of its
own size, an SVG file as a `data:image/svg+xml` copy that embeds its own links; the fragment and query of a link are
not kept), `FlattenResult.Inlined` lists them, and nothing is written only when the drawing links no local file. A file
that cannot be embedded keeps its link with the note of `render` (an error with `Strict`):

<!-- compile -->

```csharp
using DemaConsulting.CanvasNet.Viewer.Imaging;

var info = SourceLoader.Probe("board.svg");
var result = SvgFlattener.Execute(info, new FlattenRequest("board-standalone.svg") { SelfContained = true });
foreach (var file in result.Inlined)
{
    Console.WriteLine($"{file.Href}: {file.Format} as {file.MediaType}, {file.Bytes} bytes");
}
```

**Inputs with a fragment - `part.scad#def.width=20`, `report.pdf#page=3`.** The command line accepts the syntax of a
link of an SVG image after the file name, and so does the library: `InputReference.Parse(text)` splits the text (a `#`
starts a fragment only when no file has the name as written; the longest existing file before a `#` is the path), and
`SourceLoader.Probe(InputReference)` reads the fragment with the built-in image source of the kind of the file, so the
parameters and the values are those of a link (`page` and `slide`, `view`, `azimuth`, `elevation`, `projection`,
`theme`, `def.<name>` with a number, `true`, `false`, text, or a vector as a JSON array, and `param.<name>`). The facts
it returns carry the result in `SourceInfo.Selection` (an `InputSelection`) and `SourceInfo.Specifier` (the path, `#`,
and the fragment); `ImageRenderer`, `ImageInspector`, `ImageComparer`, `MontageBuilder`, and `SourceLoader.Load` apply
it over their options, the fragment winning (its page replaces the page, its view, angles, and projection the view,
angles, and projection, and its variables and parameters are merged by name). A value that cannot be used is a
`ViewerException` with `ErrorCodes.ImageFragmentInvalid`, a page the file does not have is `ErrorCodes.PageOutOfRange`,
and a parameter that is unknown or repeated is a warning among the diagnostics of the first page that is loaded
(`image-fragment-unknown-parameter`, `image-fragment-duplicate-parameter`, `vl-param-unknown`; never an error). To draw
several versions of a model at one scale, fix the camera with `$vpd` (and `$vpt` to center it), as a variable of the
command or of each fragment:

<!-- compile -->

```csharp
using DemaConsulting.CanvasNet.Viewer;
using DemaConsulting.CanvasNet.Viewer.Imaging;

string[] inputs =
[
    "assembly.scad#def.explode=0&def.$vpd=360&def.$vpt=[0,0,50]",
    "assembly.scad#def.explode=0.5&def.$vpd=360&def.$vpt=[0,0,50]",
    "assembly.scad#def.explode=1&def.$vpd=360&def.$vpt=[0,0,50]"
];

try
{
    var infos = inputs.Select(text => SourceLoader.Probe(InputReference.Parse(text))).ToList();
    var request = new MontageRequest("explode.png") { Sheet = new SheetOptions { Labels = true } };
    var montage = MontageBuilder.Execute(infos, request);
    foreach (var cell in montage.Cells)
    {
        Console.WriteLine(cell.Label);      // assembly.scad#def.explode=0&def.$vpd=360&def.$vpt=[0,0,50], ...
    }
}
catch (ViewerException ex) when (ex.Code == ErrorCodes.ImageFragmentInvalid)
{
    Console.Error.WriteLine($"{ex.Message} {ex.Hint}");
}
```

**Where do notes, echo, and anchors come from?** A model reports three kinds of data besides its picture: warnings
(diagnostics), the text it printed with `echo`, and its anchors (named points with the pixel they land on). Not every
result carries all three:

| Result | Diagnostics | Echo | Anchors | Diagnostic type |
| ------------------------------------------------- | ----------- | ---- | ------- | ----------------------- |
| `RenderedPage` (of `ImageRenderer`) | yes | yes | yes | `ImageDiagnostic` |
| `LoadedSource` (of `SourceLoader.Load`) | yes | yes | yes | `ImageDiagnostic` |
| `InspectResult`, `CompareSide`, `MontageCell` | yes | yes | no | `ImageDiagnostic` |
| `ViewerImage` (of `CanvasNetViewer.Render`) | yes | yes | yes | `ImageSourceDiagnostic` |
| `FolderImageResolver` (an SVG render) | yes | yes | no | `ImageSourceDiagnostic` |

`ImageRenderer`, `SourceLoader.Load`, and `CanvasNetViewer.Render` give anchors (and, for a diagram or a chart, the
feature positions their options select); the other operations cannot report
them.
The two diagnostic
types carry the same facts: `ImageDiagnostic` (the Imaging namespace) has a string `Severity` and a page, and
`ImageSourceDiagnostic` (the core package) has an `ImageDiagnosticSeverity` and a `Page`; both have `Source`, `Code`,
`Message`, `Detail`, `Location`, and `Origin`. The severity is `unsupported` (a feature the picture was drawn without),
`warning` (a questionable construct), or `info` (`ImageDiagnosticSeverity.Info`: a note for information only, which
never fails strict mode, such as `vega-lite-info` with the detail `vl-type-inferred` for a chart field without a
`type`):

<!-- compile -->

```csharp
using DemaConsulting.CanvasNet.Viewer;
using DemaConsulting.CanvasNet.Viewer.Imaging;

var info = SourceLoader.Probe("bracket.scad");
var page = ImageRenderer.Execute(info, new RenderRequest("bracket.png")).Pages[0];

foreach (var anchor in page.Anchors)                       // anchor("name", ...) calls of the model
{
    Console.WriteLine($"{anchor.Name}: ({anchor.X}, {anchor.Y}, {anchor.Z}) lands on pixel {anchor.PixelX}, {anchor.PixelY}");
}

foreach (var line in page.Echo)                            // echo(...) output, one line each
{
    Console.WriteLine($"echo: {line}");
}

foreach (var note in page.Diagnostics)                     // warnings; an anchor that cannot be read is scad-anchor-invalid
{
    Console.WriteLine($"{note.Severity} {note.Code}: {note.Message}");
}

// the same data of CanvasNetViewer.Render, including the anchors
using var image = CanvasNetViewer.Render("bracket.scad");
foreach (var note in image.Diagnostics)
{
    Console.WriteLine($"{note.Severity} {note.Code} [{string.Join(" > ", note.Origin)}]: {note.Message}");
}
```

**Diagnostics: `Code`, `Detail`, `Location`, and `Origin`.** Test the `Code` of a note, never its message. The code of a
note for a model warning is the generic `scad-warning` (a chart warning is `vega-lite-warning`, a diagram warning
`mermaid-warning` or `plantuml-warning`, and an equation warning `mathml-warning`); the finer identifier of
the library's own warning, such as `scad-anchor-invalid` or `scad-include-not-found`, or the `vl-*` identifier of a
chart
warning, is in `Detail` (it is `null` when the `Code` is already the most specific). `Location` is where the note
points:
`File`, `Line`, and `Column`, and for a chart the JSON `Pointer`; a member the source did not know is `null`, and the
whole `Location` is `null` for a note without a position (a page note has the 1-based `Page` instead). `Origin` names
where the note comes from when the file was embedded in another: for `part.scad` embedded by
`a.svg`, a warning of the model has `Origin` `["a.svg", "part.scad"]`; for a link that did not resolve inside `a.svg` it
is `["a.svg"]`. A file link is shown as its folder-relative file name and a scheme link as its href.

**Who disposes what.**

- **Dispose** a `ViewerImage` (`CanvasNetViewer.Render`) and a `LoadedSource` (`SourceLoader.Load`,
  `PageSource.ReadPage`): each owns one `Surface`, and disposing it disposes the surface. Dispose the owner, not both,
  and use `using var`.
- **Dispose** a `PageSource` (`SourceLoader.OpenPages`) and a `ContactSheet` (or take its pixels with `Detach()` and
  dispose that surface). Pages already read from a `PageSource` stay valid after it is disposed.
- **Dispose** the `Surface` of an `ImageSourceResult` (from `FolderImageResolver.Render` or your own source): the result
  is a record and is **not** `IDisposable`, so it cannot be in a `using`.
- **Nothing to dispose**: a `FolderImageResolver` (not `IDisposable`; it holds no open files, so no `using`), the
  results
  of `ImageRenderer`, `ImageInspector`, `ImageComparer`, `MontageBuilder`, and `SvgFlattener`, a `WriteResult`, and a
  `SourceInfo` (plain
  values, no pixels).
- `ImagePipeline.Apply` returns a **new** surface that you dispose; its input is neither changed nor disposed.

**Handling errors.** An expected failure (a missing, unsupported, or corrupt file, a page that does not exist, a size
beyond 8192 pixels, an output that cannot be written, inputs that cannot be compared) is a `ViewerException` with a
stable `Code` (one of the strings of `ErrorCodes`, the same ones the tool prints), a message, and a hint. Anything else
is a defect and is not caught. The codes are `usage-error`, `operation-failed`, `input-not-found`, `input-unreadable`,
`unsupported-format`, `corrupt-input`, `unsupported-feature`, `page-out-of-range`, `size-limit`, `same-input-output`,
`output-exists`, `output-write-failed`, `scad-error`, `vega-lite-error`, `mermaid-error`, `plantuml-error`,
`mathml-error`, `budget-exceeded`, `file-access-denied` (a referenced file the file-access policy denied),
`size-mismatch`, `threshold-failed`, and `positions-unmatched` (a position selector that matched nothing, in strict
mode), and `pandoc-filter-error` (used only by the `pandoc-filter` command of the tool). `ViewerException` is in
`DemaConsulting.CanvasNet.Viewer` and the operations are in `DemaConsulting.CanvasNet.Viewer.Imaging`, so a program that
catches it lists both:

<!-- compile -->

```csharp
using DemaConsulting.CanvasNet.Viewer;
using DemaConsulting.CanvasNet.Viewer.Imaging;

var path = args.Length > 0 ? args[0] : "photo.png";
try
{
    var info = SourceLoader.Probe(path);
    ImageRenderer.Execute(info, new RenderRequest("out/photo.jpg") { Source = new SourceOptions { Page = 2 } });
}
catch (ViewerException ex) when (ex.Code == ErrorCodes.PageOutOfRange)
{
    Console.Error.WriteLine($"{ex.Message} {ex.Hint}");
}
catch (ViewerException ex) when (ex.Code is ErrorCodes.InputNotFound or ErrorCodes.UnsupportedFormat)
{
    Console.Error.WriteLine($"Cannot read {path}: {ex.Message}");
}
catch (ViewerException ex)
{
    Console.Error.WriteLine($"{ex.Code}: {ex.Message}");
}
```

The operation records you build yourself are checked up front: a value that no command line could produce (a resize to
0x0, a levels black point above the white point, a rotation of NaN) is a `usage-error` `ViewerException` (`size-limit`
above 8192 pixels) whose message names the position and the operation, raised before anything is decoded or written. A
request with a missing member, or a null element in a list, is a defect of the caller and throws
`ArgumentNullException`. The format in `WriteOptions.Format` is used for every output, also for one without an extension
or with a custom one; without it the extension decides.

A note about the two ways to draw a file: `CanvasNetViewer.Render` (above) is the simple way to get a picture of a file
(white background for vector files, as the tool, the fit of a raster into a box, the file-access policy, and the same
`ViewerException` codes with messages and hints that name no option of the tool), and the `Imaging` operations are the
way the `canvasnet` tool works (document pages and resolution, EXIF orientation, a flattened background, the ordered
pipeline, and the `ViewerException` codes). The messages and hints of the operations name no option of the tool (a
hint says, for example, "When rendering all pages, put {page} in the output name"); the tool words the hints again with
its options (`--all-pages`). The `Imaging` operations write files (see *Which call do I
need: a file or pixels?*).

#### Using only some formats, without the Viewer

If you need few formats, skip the Viewer package and compose a resolver from the sources you reference, one line:

<!-- compile -->

```csharp
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.Scad;
using DemaConsulting.CanvasNet.Svg;

var folder = "diagrams";
var resolver = new FolderImageResolver(folder, [new RasterImageSource(), new SvgImageSource(), new ScadImageSource()]);
Console.WriteLine(resolver.Diagnostics.Count);
```

#### Adding your own image source

The Viewer is for library users: a program that uses the library can add file types, override how a built-in type is
drawn, or draw a live picture. The command-line tool has no such plug-in mechanism. A source implements `IImageSource`
(see the core user guide for the whole contract) and claims **file name extensions**, **URI schemes**, or both.

<!-- compile -->

```csharp
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.Svg;
using DemaConsulting.CanvasNet.Viewer;

var folder = "dashboards";
var myCamera = new StubCamera();

// Pass the sources for one render; <image href="grid.dots"/> and <image href="camera://front"/> now draw.
var resolver = CanvasNetViewer.CreateImageResolver(folder, [new DotsSource(), new CameraSource(myCamera)]);
var options = new SvgLoadOptions { ImageResolver = resolver };
using var picture = SvgCodec.Load(Path.Combine(folder, "dashboard.svg"), 800, 600, null, options);

// The same sources work for Render of a single file
using var dots = CanvasNetViewer.Render("grid.dots", new ViewerRenderOptions { ExtraSources = [new DotsSource()] });

// 1. Claimed by extension: the file is found under the file-access policy and the source receives its bytes.
//    The text of a ".dots" file is the number of dots to draw.
sealed class DotsSource : IImageSource
{
    public string Name => "dots";
    public IReadOnlyList<string> Extensions => [".dots"];
    public IReadOnlyList<string> Schemes => [];

    public ImageSourceResult Render(ImageSourceRequest request)
    {
        using var reader = new StreamReader(request.OpenContent());
        var count = int.Parse(reader.ReadToEnd().Trim());
        var (width, height) = request.SizeFor(200, 100);          // the size of the placement, or 200x100
        var surface = new Surface(width, height);
        // ... draw `count` dots ...
        return new ImageSourceResult(surface) { Format = "dots" };
    }
}

// 2. Claimed by URI scheme: "camera://front" is handed to the source as written; there is no file and no policy check.
sealed class CameraSource(ICamera camera) : IImageSource
{
    public string Name => "camera";
    public IReadOnlyList<string> Extensions => [];
    public IReadOnlyList<string> Schemes => ["camera"];

    public ImageSourceResult Render(ImageSourceRequest request)
    {
        // request.Href is "camera://front". Treat it as untrusted: only the cameras you list may be opened.
        var frame = camera.GrabFrame(request.Href);               // a NEW surface on every call
        return new ImageSourceResult(frame) { Format = "camera" };
    }
}

// The device of your application; here a stub that returns a blank frame
interface ICamera
{
    Surface GrabFrame(string href);
}

sealed class StubCamera : ICamera
{
    public Surface GrabFrame(string href) => new(64, 48);
}
```

- **The later source wins.** Extra sources are placed after the built-in ones. When two sources claim the same extension
  or scheme, the later one takes precedence, so a source that claims `.png` replaces the built-in raster source, and a
  second source that claims `camera` replaces the first. Claims are validated up front (an extension is a dot and a
  name, a scheme has two or more characters, and `file` and `data` can never be claimed).
- **Nothing is cached.** The source is called again for every link, and the surface it returns is owned and disposed
  by the caller, so return a new picture on every call. Create a new resolver for every render; a live source gives a
  fresh frame each time.
- **`http` and `https` stay unresolved.** No built-in source claims them, so such a link is only the
  `svg-image-unresolved` warning. A source that claims them takes full responsibility for what it fetches.
- **Security.** A file-based source receives bytes the resolver has already checked against the file-access policy, and
  the policy itself in `request.FileAccess` for the files it reads on its own. A **scheme source
  owns its own access control**: it receives the text of the link as written and decides what that may reach. Validate
  it (a list of allowed cameras, hosts, or paths), never build a file path or a URL from it unchecked, and bound the
  work
  it does; the resolver counts the images and the depth of scheme links like any other, but it cannot confine what the
  source reaches.
- **Charge the pixel budget before you allocate.** A render may allocate only so many pixels in all
  (`MaxDecodedPixels`), from one live budget shared by every picture, nested ones included. Call
  `request.EnsureWithinBudget(width, height)` once for each surface you are about to allocate, before allocating it,
  with the size you will allocate: it takes the pixels from the budget (and records them in `request.ChargedPixels`), or
  throws `ImageSourceBudgetException` and charges nothing, which the resolver turns into an `svg-image-too-large`
  warning (an exception for a direct `Render`). `request.RemainingPixels` always reads what is free right now. The
  resolver reserves nothing for you, charges what you return beyond what you charged, and gives back what you charged
  when you throw. The full contract is in the XML documentation of `ImageSourceRequest`.
- **Throw for a file that cannot be drawn.** Throw for a corrupt file or an unsupported feature when
  `request.ThrowOnUnsupportedFeature` is set; the resolver wraps it in an `ImageSourceException` that names the link and
  the embedding file. Return notes in `ImageSourceResult.Diagnostics` and printed text in `Echo`.

#### `ExtraSources` or `CreateImageResolver`?

Both add your sources to the built-in ones (the later source wins in both), and the choice is only who draws:

- **`ViewerRenderOptions.ExtraSources`** is for `CanvasNetViewer.Render`. `Render` builds its own resolver from the
  built-in sources plus yours, so you never create or see a resolver; use it when you want a picture of one file.
- **`CanvasNetViewer.CreateImageResolver(folder, extraSources)`** is for a render that you drive yourself, such as
  `SvgCodec.Load` with `SvgLoadOptions.ImageResolver`; it gives you the resolver, with its `Diagnostics` and `Embedded`
  lists, for that one render.

<!-- compile -->

```csharp
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.ImageSources;
using DemaConsulting.CanvasNet.Svg;
using DemaConsulting.CanvasNet.Viewer;

IImageSource[] mine = [new StubSource()];

// You draw the SVG yourself: create the resolver, pass it to the codec, and read its notes afterwards
var resolver = CanvasNetViewer.CreateImageResolver("diagrams", mine);
using var svg = SvgCodec.Load("diagrams/overview.svg", 400, 300, null, new SvgLoadOptions { ImageResolver = resolver });
Console.WriteLine($"{resolver.Embedded.Count} image(s) drawn, {resolver.Diagnostics.Count} note(s)");

// The viewer draws a file for you: it makes its own resolver from the built-in sources and ExtraSources
using var image = CanvasNetViewer.Render("diagrams/overview.svg", new ViewerRenderOptions { ExtraSources = mine });
PngCodec.Save(image.Surface, "overview.png");

sealed class StubSource : IImageSource
{
    public string Name => "stub";
    public IReadOnlyList<string> Extensions => [".stub"];
    public IReadOnlyList<string> Schemes => [];

    public ImageSourceResult Render(ImageSourceRequest request) =>
        new(new DemaConsulting.CanvasNet.Canvas.Surface(8, 8)) { Format = "stub" };
}
```

### CanvasNetHelp

The namespace `DemaConsulting.CanvasNet.Viewer.Help` carries the help about the formats the Viewer reads, as data your
program reads: short Markdown cards about what to write in a file (the syntax and what is supported), how to make a
picture look good, how files compose (embedding, fragments, bindings, positions), the diagnostics and error codes, the
limits, what the host controls (the render options and strict mode), and which files a document may read. The cards
ship inside the package and are checked against the code by its tests, so they describe the version you use. They are
the same cards that `canvasnet help` prints; the command-line tool adds its flags and commands to them.

The cards are read, composed, filtered, searched, and rendered by the
[DemaConsulting.HelpCards](https://github.com/demaconsulting/HelpCards) package, which the
Viewer package depends on. `CanvasNetHelp` says which cards there are and what their limits are; the catalog and the
card types are those of HelpCards.

<!-- signature -->

```csharp
public static class CanvasNetHelp
{
    public const string SourceName = "canvasnet-viewer";      // the name of the library source
    public static IReadOnlyList<string> RootIds { get; }      // the root cards, in order
    public static HelpSource Source { get; }                  // the embedded cards, with the live limits as tokens
    public static HelpCatalog Catalog { get; }                // the library cards; built once, immutable
    public static HelpCatalogBuilder Configure(HelpCatalogBuilder builder); // adds Source and the tag vocabulary
}

// DemaConsulting.HelpCards.Catalog.HelpCatalog: Cards, Roots, Find(path), Resolve(path), GetChildren, GetSeeAlso,
//     FindExample, FindExamples, Filter(includeTags, excludeTags), FilterSource, Search, Suggest, Render, RenderIndex,
//     RenderExamples, RenderExample, FormatBody.
// A card (HelpCard): Id, Name, ParentId, SourceName, Title, Summary, Tags, Aliases, Body, ChildIds, SeeAlsoIds,
//     Examples. An example (HelpExample): Name, Kind ("source" or "snippet"), Language, FileName, Description, Content.
// A link a host writes (HelpLink): CardId, ExampleName, ExampleCardId, Title.
```

Every member is safe to call from several threads, and nothing changes a catalog once it is created.

#### Help for agents

The catalog is made for programs that give knowledge to an AI. Choose the cards your agent may read by their tags, then
hand it the index, a card's Markdown, or a card as JSON. Every card has tags from a closed vocabulary, the constants of
`HelpTags`:

- **Format tags** (`HelpTags.FormatTags`): `svg`, `mermaid`, `plantuml`, `mathml`, `scad`, `vega-lite`, `pdf`, `pptx`,
  `vsdx`, and `raster`. A card about one format has the tag of that format (and every card below the root card of a
  format has it); a card without a format tag is general.
- **Scope tags** (`HelpTags.ScopeTags`; every card has at least one): `authoring` (what to write in a file: syntax,
  supported features, examples), `design` (making it look good: style, palettes, arrows, framed figures),
  `composition` (files in files: embedding, fragments, bindings, positions), `diagnostics` (codes, diagnostics,
  differences, unsupported lists), `limits` (resource limits), `hosting` (what the host application controls: render
  options, sizes, strict mode), and `file-access` (file-access policies, roots, and links; the tag a host most often
  leaves out).

`Filter(includeTags, excludeTags)` returns a view: a card is visible when it has any of the included tags (all cards
when nothing is included) and none of the excluded tags. An unknown tag is an `ArgumentException`. A view of a view
keeps only the cards visible in both. A view never points your agent at a card it hides:

- Each card is visible or hidden by its own tags; a hidden card does not hide the cards below it. The visible cards
  below a hidden card move up to its nearest visible ancestor (which is then their `ParentId`), or become roots (with
  no `ParentId`).
- `Find` still walks the full path through hidden cards, so `mermaid/style` is found in a `design` view although
  `mermaid` is hidden, but `Find` returns `null` for a hidden card.
- A hidden card is left out of `ChildIds`, `SeeAlsoIds`, the footers of a rendered card, and the JSON.
- The text of a card links other cards; a link to a visible card reads "the card `a/b`" (or "the example `name` of the
  card `a/b`"), and a link to a hidden card is plain text.

<!-- compile -->

```csharp
using DemaConsulting.CanvasNet.Viewer.Help;
using DemaConsulting.HelpCards.Presentation;

// The cards an agent that draws Mermaid diagrams may read, without what the host controls or which files it may read
var view = CanvasNetHelp.Catalog.Filter(
    [HelpTags.Mermaid, HelpTags.Design, HelpTags.Composition],
    [HelpTags.Hosting, HelpTags.FileAccess]);

// The index of the view, one line per card, so the agent can choose what to read
Console.WriteLine(view.RenderIndex());

// One card by its path (or an alias such as "mmd gantt"); null when it does not exist or the view hides it
var gantt = view.Find("mermaid/gantt");
if (gantt != null)
{
    // The Markdown body, the whole card as text, and the card as JSON with the content of its examples
    Console.WriteLine(gantt.Body);
    Console.WriteLine(view.Render(gantt));
    File.WriteAllText("gantt.json", view.Render(gantt, new HelpRenderOptions { Format = HelpFormat.Json }));

    // The links in your own words, for example as the tool call your agent uses to read a card
    Console.WriteLine(view.FormatBody(gantt, new HelpRenderOptions
    {
        LinkFormatter = link => $"read_help(\"{link.ExampleCardId ?? link.CardId ?? gantt.Id}\")"
    }));

    // The tiny examples, ready to save as files
    foreach (var example in gantt.Examples)
    {
        File.WriteAllText(example.FileName ?? $"{example.Name}.txt", example.Content);
    }
}

// Every card about one format: filter by its format tag
foreach (var card in CanvasNetHelp.Catalog.Filter([HelpTags.Svg]).Cards)
{
    Console.WriteLine($"{card.Id} [{string.Join(", ", card.Tags)}]: {card.Summary}");
}
```

`HelpAgentTool.Create` (namespace `DemaConsulting.HelpCards.Integration`) makes one tool that lets an agent read a view.
Register its `Name`, its `Description` (what the cards cover and how to call the tool), and its `ParametersSchema` (a
JSON schema with the optional `topic`, `example`, `query`, `source`, `tag`, `maxResults`, and `offset`) with your agent
framework, and answer each call with `Invoke` and the JSON arguments of the call. The agent gets plain text: the index
of the view when it sends no arguments, a card in Markdown with its examples in full for `topic`, one example for
`example`, the best cards for `query`, and a message that says what to send instead when nothing matches. An answer
longer than `MaxOutputChars` (16,000 by default) is served in parts, each but the last ending with the call (its
`offset`) that gives the next. The tool answers from the view only, so the agent never reads a card that the view hides.

<!-- compile -->

```csharp
using DemaConsulting.CanvasNet.Viewer.Help;
using DemaConsulting.HelpCards.Integration;

// One tool over the SVG cards, without what the host controls or which files it may read
var tool = HelpAgentTool.Create(
    CanvasNetHelp.Catalog.Filter([HelpTags.Svg], [HelpTags.Hosting, HelpTags.FileAccess]),
    new HelpAgentToolOptions { Name = "canvas_help" });

// What to register with the agent framework
Console.WriteLine(tool.Name);
Console.WriteLine(tool.Description);
Console.WriteLine(tool.ParametersSchema);

// No arguments: the index of the view
Console.WriteLine(tool.Invoke(null));

// A card in Markdown, with its examples in full
Console.WriteLine(tool.Invoke("{\"topic\":\"svg/supported\"}"));

// One example by its name
Console.WriteLine(tool.Invoke("{\"example\":\"shapes\"}"));

// The cards that best match some words
Console.WriteLine(tool.Invoke("{\"query\":\"arrow\"}"));
```

A host can add its own cards: Markdown files with the same front matter in a source of its own that imports
`CanvasNetHelp.Source` (HelpCards embeds them from the `Help` folder of a project that references it). A file with
`extends: <path>` at the path of a library card appends its body, related cards, and examples to that card (the
command-line tool adds its flags this way); any other file is a new root card, listed after the library roots. Compose
the unfiltered catalog, then filter it.

<!-- compile -->

```csharp
using DemaConsulting.CanvasNet.Viewer.Help;
using DemaConsulting.HelpCards.Catalog;
using DemaConsulting.HelpCards.Loading;

// The library cards with this application's own cards and sections, embedded as "MyApp.Help/<path>"
var host = HelpSource.FromAssembly(typeof(Program).Assembly, "MyApp.Help").Imports(CanvasNetHelp.Source);
var catalog = HelpCatalog.Create(builder => CanvasNetHelp.Configure(builder).AddSource(host));
foreach (var root in catalog.Roots)
{
    Console.WriteLine($"{root.Id}: {root.Summary}");
}
```

#### Moving from HelpCatalog to CanvasNetHelp

The help classes of earlier versions (`HelpCatalog`, `HelpCard`, `HelpExample`, and `HelpLink` of
`DemaConsulting.CanvasNet.Viewer.Help`) are replaced by `CanvasNetHelp` and the types of HelpCards. `HelpTags` is
unchanged.

| Before | Now |
| --- | --- |
| `HelpCatalog.Default` | `CanvasNetHelp.Catalog`, a `HelpCatalog` of HelpCards |
| `Cards`, `Roots`, `Find`, `GetChildren` | Unchanged, as is `GetSeeAlso` |
| `Filter(include, exclude)` | `Filter(includeTags, excludeTags)`, with the same meaning |
| `FormatMarkdown(card, formatLink)` | `FormatBody(card, options)` with `options.LinkFormatter` set |
| `RenderText(card)`, `RenderJson(card)` | `Render(card)`, and `Render(card, options)` with `HelpFormat.Json` |
| `RenderIndexText()`, `RenderIndexJson()` | `RenderIndex()`, and `RenderIndex(options)` with `HelpFormat.Json` |
| `Extend(assembly, prefix, tokens)` | A host source that imports `CanvasNetHelp.Source`, as shown above |
| `HelpCard.Markdown` | `HelpCard.Body`; the other members are unchanged |
| `HelpExample`, `HelpLink` | The types of the same names in `DemaConsulting.HelpCards.Catalog` |
| (none) | `Search`, `Suggest`, `FilterSource`, and `HelpAgentTool.Create` |

The new members of a card are `LocalId`, `SourceName`, `Culture`, and `Extensions`; an example adds `SourceName`,
`ExitCode`, and `Expect`, and a link `Title`, `Text`, and `SourceName`.
What reads differently:

- The text and JSON renderings are those of HelpCards: the text adds a line with the tags, the JSON of a card has the
  keys `source`, `culture`, and `links`, and the JSON envelope is `helpSchemaVersion`, `ok`, and `kind` unless you set
  `HelpRenderOptions.JsonEnvelope`.
- In a filtered view, the `ParentId` of a card whose parent is hidden is its nearest visible ancestor, or `null` for a
  card that became a root (it was the parent in the full tree before).
- A link to an example below another card names the card that holds the example, and an example link whose named card
  is hidden but whose example is visible stays a link.
- A host's own root cards follow the library roots; HelpCards orders the roots of each source separately.
- A defective host card fails `HelpCatalog.Create` with a `HelpCatalogException` that lists every problem with its file,
  line, and rule (before: an `InvalidOperationException` for the first problem).

## Changes for Library Hosts

These changes affect a program that renders through this package (`CanvasNetViewer.Render`, `SourceLoader`, or the
image sources); the `canvasnet` tool follows them.

1. **Information notes for Vega-Lite charts.** A chart channel with a `field` but no `type` is still drawn with the
   type Vega-Lite infers (usually `nominal`, so a number field on `x` becomes a row of categories), but it is no
   longer silent: the result carries a note of the new severity `info` (`ImageDiagnosticSeverity.Info`, the string
   `info` in `ImageDiagnostic`), source `vega-lite`, code `vega-lite-info`, detail `vl-type-inferred`, located at the
   channel (for example `/encoding/x`), whose message names the field and the inferred type. An `info` note is never
   a warning and never fails `ThrowOnUnsupportedFeature` or `SourceOptions.Strict`. A host that treats every
   diagnostic as a problem should skip the severity `info`; writing the `type` silences the note. The Vega-Lite
   package delivers the same note to the new `VegaLiteRenderOptions.InfoHandler`.
2. **Breaking change: one exception type for the failures of `Render`.** `CanvasNetViewer.Render` used to throw
   `ImageSourceException` (wrapping the library exception), `ImageSourceBudgetException`, `FileNotFoundException`,
   `NotSupportedException`, `FileReferenceException`, or `InvalidDataException` for a failure of the input. It now
   throws a `ViewerException` for every one of them, with the stable `Code` the `canvasnet` tool reports
   (`mermaid-error`, `budget-exceeded`, `input-not-found`, `unsupported-format`, `input-unreadable`, ...), the new
   `Location` (file, line, column, and JSON pointer of an error in the source, also for malformed SVG markup) and
   `DetailCode` (the code of the format library, such as `mermaid-syntax-error`), and the original exception as its
   `InnerException`. The messages and hints no longer name options of the command-line tool (`--strict` is now
   "strict mode", `--max-triangles` is `ScadViewOptions.MaxTriangles`, and an unmatched selector of `Positions` is "The
   position selector ... matched nothing."). Mistakes in the options still throw
   `ArgumentOutOfRangeException` and `ArgumentNullException`, and a cancellation `OperationCanceledException`.
   `Render(stream, fileName)` refuses a stream that cannot be read with an `ArgumentException` before it reads
   anything, and a stream whose reading fails is `input-unreadable`.
   Migration: catch `ViewerException` and branch on `Code` (see *Handling render errors*); read the pixel counts of a
   budget failure from the `ImageSourceBudgetException` in `InnerException`. A resolver from `CreateImageResolver` is
   unchanged.
3. **Limits of charts and diagrams.** The new `ViewerRenderOptions.VegaLiteLimits`, `MermaidLimits`, and
   `PlantUmlLimits` set the resource limits of the Vega-Lite, Mermaid, and PlantUML libraries for one render, tighter or
   looser, for the rendered file and every file it embeds (see *Limits of charts and diagrams*). They are null by
   default, which keeps the previous behavior. Raise a limit only for content you trust.
4. **Behavior change: vector pictures are opaque white by default.** `CanvasNetViewer.Render` used to return an SVG
   file, a PDF, PPTX, or VSDX page, an OpenSCAD model, and a Mermaid or PlantUML diagram over a transparent background
   when `ViewerRenderOptions.Background` was not set, while the `canvasnet` tool drew them over white. Dark text on a
   transparent background is easy to miss, for example by a person in a viewer without a checkerboard or by a vision
   model. `Render` now uses the tool's default: a vector picture comes back over opaque white (a Vega-Lite chart and a
   PlantUML diagram keep their own background, white unless the source sets another), and so does the margin when
   `Width` and `Height` fit it into a box. A raster (PNG, JPEG, ...) is unchanged and keeps its transparency, and the
   pictures a file embeds are still drawn transparent, so the embedding file shows through. Migration: to keep the old
   behavior, set `Background = new Rgba32(0, 0, 0, 0)`.
5. **New: rendering from memory through a resolver.** `CanvasNetViewer.RenderPicture`, `RenderSvg`, and
   `Render(Stream, ContentLocation)` render a source given as bytes and a logical location, reading the files it names
   through `ViewerRenderOptions.Resources` (a FileScope `IResourceResolver`); `ViewerRenderOptions` gains `Resources`,
   `Fragment`, `Attributes`, `Scale`, `Mermaid`, `MathMl` and `RasterScale`, and `CreateImageResolver` an overload for a
   resolver (see *Rendering from memory*). The format packages gain `Resources` and `Referrer` on `ScadOpenOptions`,
   `VegaLiteOpenOptions` and the new `PlantUmlOpenOptions`, and the core `FileReferenceOptions`, `FolderImageResolver`
   and `ImageSourceRequest` the same seam. Everything is additive: a render without `Resources` is unchanged.
   `FileAccessPolicy`, `Folder`, the `FileResolver` callbacks and `SourceOptions.FileAccess` are superseded by the
   resolver and documented as such, but not removed or marked obsolete (see *Moving from `FileAccessPolicy` to a
   resolver*).
6. **New: SVG drawings are vector from memory.** `RenderPicture` of an `.svg` location returns a vector picture: the
   linked files are flattened in (a diagram, a chart, an equation or a drawing as vector graphics, every other picture
   as a PNG at its placement), which the pixel render of a drawing never was. The flatten of a file is unchanged.
7. **New: `.vsdm`.** The macro-enabled Visio extension is read as `.vsdx` by the loader, the image source, the `formats`
   command and the Pandoc filter; its macros are never read.

## Examples

### Example 1: A Dashboard With a Model, a Chart, and a Picture

<!-- compile -->

```csharp
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Svg;
using DemaConsulting.CanvasNet.Viewer;

var resolver = CanvasNetViewer.CreateImageResolver("dashboard");
var options = new SvgLoadOptions { ImageResolver = resolver };
using var picture = SvgCodec.Load("dashboard/overview.svg", 800, 480, null, options);
PngCodec.Save(picture, "overview.png");

if (resolver.Diagnostics.Count > 0)
{
    Console.Error.WriteLine("Some images were not drawn.");
}
```

### Example 2: Thumbnails of Every File in a Folder

<!-- compile -->

```csharp
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Viewer;

foreach (var path in Directory.EnumerateFiles("assets")
             .Where(p => CanvasNetViewer.Extensions.Any(e => p.EndsWith(e, StringComparison.OrdinalIgnoreCase))))
{
    using var thumbnail = CanvasNetViewer.Render(path, new ViewerRenderOptions { Width = 128, Height = 128 });
    PngCodec.Save(thumbnail.Surface, Path.ChangeExtension(path, ".thumb.png"));
}
```
