# CanvasNet PPTX Package

## API Reference

### PptxDocument

`PptxDocument` is distributed via the separate `DemaConsulting.CanvasNet.Pptx` NuGet package
(namespace `DemaConsulting.CanvasNet.Pptx`), which references the core `DemaConsulting.CanvasNet`
package - see the Installation section of the project README.

The `PptxDocument` sealed class opens a PowerPoint (`.pptx`) presentation - an OPC (Open Packaging Conventions) ZIP
package - and rasterizes individual slides onto a `Surface`. Opening buffers the whole package in memory (up to 256
MiB), so the caller's stream need not stay open. A slide is rendered by walking its shape tree in document order,
including nested groups, and painting: auto shapes (preset and custom geometry) with solid, linear-gradient and covered
pattern fills and outlines; connectors (straight, elbow and curved, with arrowheads); raster pictures (BMP, PNG, TIFF,
JPEG and GIF, with `srcRect` cropping and `alphaModFix` transparency), SVG pictures (the SVG of a picture's
`asvg:svgBlip` extension, drawn in preference to its PNG fallback) and SVG-only picture blips; tables; embedded charts;
and text with placeholder, layout, master and theme inheritance, word wrap, alignment, vertical anchoring, autofit,
bullets and numbering. The slide's own background fill (falling back to its layout's, then its master's) is painted
before the shapes. Footer, date and slide-number placeholders inherit from the master like any other placeholder, and a
master's non-placeholder date or slide-number text box honors its own list style, so its size is not replaced by the 18
pt default. Text is drawn per character: a character that a run's font lacks is first looked up in a Liberation font and
then in the rest of the standard font chain of the DemaConsulting.Fonts packages (Noto Sans, Noto Sans Math, Noto Sans
Symbols and Symbols 2, and the monochrome Noto Emoji; so `∝` and `≫` are drawn, never from another installed font); a
character that no font of the chain covers is drawn as the run's own missing-glyph box, silently (there is no
diagnostics channel for it). `PptxDocument` is not thread-safe: open one instance per thread, or synchronize access
externally.

```csharp
using DemaConsulting.CanvasNet.Pptx;

using var deck = PptxDocument.Open("slides.pptx");
Console.WriteLine($"{deck.SlideCount} slides, {deck.SlideSize.WidthEmu}x{deck.SlideSize.HeightEmu} EMU");

// Render the first slide at 96 DPI (the surface size follows the slide's aspect ratio).
using var slide = deck.Render(0, 96f);
var (width, height) = deck.GetSlideSizeInPixels(96f);
Console.WriteLine($"{width}x{height}"); // Output: the pixel size of the surface returned above
```

#### PptxDocument Members

- `PptxDocument.Open(Stream stream)` / `PptxDocument.Open(string path)`: Opens and parses a
  presentation. Throws `ArgumentNullException` for a null argument, `ArgumentException` for an empty
  path or a stream that cannot be read, and `InvalidDataException` when the package is not a readable
  ZIP archive, is missing a
  required part, is malformed, or is not a navigable presentation (a slide size and at least one slide
  are required).
- `PptxDocument.SlideCount`: The number of slides declared by the presentation.
- `PptxDocument.SlideSize`: The slide size as a `PptxSlideSize` (`WidthEmu` and `HeightEmu`, in EMU,
  English Metric Units; 914,400 EMU per inch).
- `PptxDocument.GetSlideSizeInPixels(float dpi)`: The slide size in pixels at `dpi`, each dimension
  rounded to the nearest pixel.
- `PptxDocument.Render(int slideIndex, int width, int height, PptxRenderOptions? options = null)`:
  Renders the slide into a new `width` x `height` `Surface`.
- `PptxDocument.Render(int slideIndex, float dpi, PptxRenderOptions? options = null)`: Renders the
  slide at `dpi`, preserving the slide's aspect ratio.
- `PptxDocument.Dispose()`: Releases the document; idempotent. Every other member then throws
  `ObjectDisposedException`.

`Render` throws `ArgumentOutOfRangeException` for an invalid slide index, `dpi` or surface size,
and `InvalidDataException` when the slide itself cannot be read (a slide part that is malformed, or a
layout, master or theme relationship that cannot be resolved). A shape, picture or graphic frame that
declares no position anywhere in its ancestry is skipped silently.

#### PptxRenderOptions

`PptxRenderOptions` is a sealed class with `init`-only properties (`PptxRenderOptions.Default` holds
the defaults):

- `BackgroundColor`: The color the surface is cleared to first (opaque white by default). A slide,
  layout or master `<p:bg>` fill, when declared, is painted over it.
- `StrictUnsupportedElements`: `false` by default (tolerant). See *Skipped Elements* below.
- `OnElementSkipped`: See *Skipped Elements* and the SVG section below.
- `PreferSvgPictures`: See the SVG pictures section below (`true` by default).

`PptxUnsupportedFeatureException` is an `IOException` whose `Feature` property carries a stable token; the tokens that
`OnElementSkipped` reports are listed once, in the table of *PPTX Skipped Elements* below. A chart that cannot be
rendered is reported as `pptx-chart-` followed by the chart feature token.

### PPTX Skipped Elements

A real deck often holds one element that `PptxDocument.Render` cannot draw: an OLE object, a SmartArt
diagram, an unsupported chart kind, a shape with a preset geometry or a radial gradient the library does not
implement, an EMF/WMF picture, or one malformed image or guide reference. By default (tolerant mode) that one
element is **skipped** - nothing at all is drawn for it, not even a part of it, and no placeholder box - and
the rest of the slide renders normally. This applies to every element of the slide, of its layout, and of its
master, and inside a group a failing child skips only that child. An OLE object and a SmartArt diagram are not
skipped when the file carries a fallback: the OLE object's preview picture (`p:oleObj/p:pic`, also inside
`mc:AlternateContent`) is drawn in the frame's rectangle, and the SmartArt diagram is drawn from the cached
drawing the file stores (`ppt/diagrams/drawingN.xml`); only one without a fallback, or whose fallback fails, is
skipped and reported (`pptx-graphic-frame-kind` when there is none). SmartArt text is laid out in each
shape's frame (`dsp:txXfrm` is not applied).

To learn what was skipped, set `PptxRenderOptions.OnElementSkipped`. It receives a `PptxSkippedElement` for
each skipped element:

- `SlideIndex`: The zero-based index of the slide being rendered.
- `ShapeId`, `Name`: The `id` and `name` of the element's `<p:cNvPr>`, or `null`.
- `Kind`: A `PptxElementKind`: `GraphicFrame`, `Shape`, `Picture`, `Group` (a group whose own transform is
  unreadable) or `Connector`.
- `Frame`: A `PptxFrameEmu` (EMU, from the slide's top-left corner; the bounding box after rotation and group
  transforms), or `null` when the element has no readable frame.
- `Source`: A `PptxSourcePart`: `Slide`, `Layout` or `Master`.
- `Exception`: The `PptxUnsupportedFeatureException` (unsupported feature) or `InvalidDataException` (or image
  decoder exception) that describes the cause.
- `Feature`: A stable code for the cause; the complete list is the table below.
- `Name` is text taken from the presentation file, so it is controlled by whoever wrote the document. Treat it as
  **untrusted**: escape or encode it before it goes into HTML, a log line, a command, or a path, and do not rely on its
  length or content.

The `Feature` codes that `OnElementSkipped` can report are these, and this table is the only list:

| `Feature` | Reported when |
| --- | --- |
| `pptx-preset-geometry` | A shape uses a preset geometry the library does not implement. |
| `pptx-gradient-path` | A fill is a radial or path gradient. |
| `pptx-pattern-fill` | A fill is a pattern fill with a preset the library does not implement. |
| `pptx-picture-fill` | A fill is a picture fill (`<a:blipFill>` as a shape fill). |
| `pptx-color-kind` | A color is defined in a kind the library does not implement (a preset color). |
| `pptx-image-link` | A picture has only an external link and no embedded image. |
| `pptx-image-format` | A picture's media part is not a raster format the library decodes. |
| `pptx-image-metafile` | A picture is an EMF/WMF vector metafile (a known gap). |
| `pptx-graphic-frame-kind` | A graphic frame (OLE object, SmartArt) has no fallback to draw. |
| `pptx-chart-` + the chart feature | A chart that cannot be rendered; the suffix names the chart feature. |
| `pptx-chart-feature` | An unsupported chart feature that carries no token of its own. |
| `pptx-image-feature` | An image feature a codec does not support. |
| `pptx-invalid-data` | The element's data is malformed (a bad guide reference, an undecodable image). |
| `pptx-unsupported-feature` | An unsupported feature that carries no code of its own. |
| `pptx-svg-picture-fallback` | Not a skip: an SVG picture was drawn from its PNG fallback (see PPTX SVG Pictures). |

An element of a layout or master is reported **again on every slide that uses it**, and on every render of that slide,
because each render is independent: a deck whose layout holds one unsupported element reports it once per slide. A
placeholder of a layout or master is never drawn and never reported.

To make `Render` fail instead, set `PptxRenderOptions.StrictUnsupportedElements = true`: the first such element
makes it throw its exception, as before this option existed. Some failures are never contained, in either mode:
a slide part that cannot be read, a layout, master or theme relationship that cannot be resolved (nothing
can be drawn without them), cancellation, a resource limit (the group nesting depth, the render-wide SVG
budget), and out-of-memory.

```csharp
using DemaConsulting.CanvasNet.Pptx;

using var document = PptxDocument.Open("slides.pptx");
var options = new PptxRenderOptions
{
    OnElementSkipped = e => Console.WriteLine(
        $"Slide {e.SlideIndex + 1}: {e.Kind} '{e.Name}' was not drawn ({e.Feature}): {e.Exception.Message}"),
};
using var surface = document.Render(0, 96f, options);
```

Rendering EMF/WMF vector metafile pictures is a known gap: such a picture is skipped and reported with the
feature code `"pptx-image-metafile"`.

### PPTX SVG Pictures

PowerPoint stores an inserted SVG picture twice: a PNG fallback (sized for the slide at 96 DPI) and the
original SVG (the `asvg:svgBlip` extension of the picture's blip). By default (`PreferSvgPictures` is
`true`) `PptxDocument.Render` draws the SVG, rendered at the picture's device resolution, so icons,
diagrams and logos stay crisp at any render scale; the PNG fallback is not decoded. The picture's
`srcRect` crop, rotation and flip, clip geometry and `alphaModFix` transparency apply to the SVG as to a
raster picture. Other picture color effects (`duotone`, `biLevel`, `lum`, `clrChange`) are
applied to neither; `alphaModFix` now also applies to raster pictures. The SVG is rendered without an image
resolver, so it can draw `data:` images but never reads a file or the network.

The PNG fallback is drawn instead when the SVG part is missing, is not declared as `image/svg+xml`, is malformed
or exceeds the SVG
renderer's limits, when the render-wide SVG budget (128 megapixels per `Render` call) is used up, or when the SVG
renderer reports an unsupported feature (for example `textPath` text).
For a picture the callback `OnElementSkipped` then receives a `PptxSkippedElement` whose `Feature` is
`"pptx-svg-picture-fallback"` and whose `Exception` message gives the reason; nothing is thrown and the
picture is still drawn (also with `StrictUnsupportedElements`).
Set `PreferSvgPictures = false` to always draw the raster fallback, as legacy viewers do (no note is
recorded). A picture with no raster fallback at all is always drawn from its SVG.

```csharp
using DemaConsulting.CanvasNet.Pptx;

using var document = PptxDocument.Open("slides.pptx");

// SVG pictures render crisp at 3x (288 DPI); report any that fell back to their PNG.
var options = new PptxRenderOptions
{
    OnElementSkipped = e => Console.WriteLine($"{e.Feature}: {e.Exception.Message}"),
};
using var surface = document.Render(3, 288f, options);

// Raster parity with legacy viewers: draw the PNG fallbacks instead.
using var legacy = document.Render(3, 288f, new PptxRenderOptions { PreferSvgPictures = false });
```

### Using As An Embedded Image

`PptxImageSource` is the image source of this package for `.pptx` files. With it a document that links to a presentation
draws **slide 1, or the slide the fragment of the link names** (`deck.pptx#slide=3`, or `#page=3`, counted from 1; if
both are given the last one wins), through a `FolderImageResolver` of the core package (or
`CanvasNetViewer.CreateImageResolver` of the Viewer package). The slide is fitted, without distortion, inside the size
of its placement (its natural size is the slide size at 96 dots per inch) over a transparent background; an element the
renderer skips is returned as a note of the source `pptx`, or fails when `ThrowOnUnsupportedFeature` is set. The source
implements `IFragmentImageSource` and declares `page` and `slide`; a slide that does not exist is reported as
`image-page-out-of-range` and a value that is not a whole number from 1 as `image-fragment-invalid` (nothing is drawn),
and any other parameter is the warning `image-fragment-unknown-parameter` (see the core user guide, *Linked Images*).

```csharp
// An SVG document that links to files of this kind, drawn through the resolver
var resolver = new FolderImageResolver("assets", [new PptxImageSource()]);
var options = new SvgLoadOptions { ImageResolver = resolver };
using var surface = SvgCodec.Load("assets/diagram.svg", 800, 600, fonts: null, options);
```

## Examples

### Example 18: Rendering a PowerPoint (.pptx) Slide

```csharp
using DemaConsulting.CanvasNet.Canvas;
using DemaConsulting.CanvasNet.Codecs;
using DemaConsulting.CanvasNet.Pptx;

using var deck = PptxDocument.Open("slides.pptx");

// Render the first slide at 96 DPI, reporting any element that had to be skipped.
var options = new PptxRenderOptions
{
    OnElementSkipped = e => Console.WriteLine($"Skipped {e.Kind} '{e.Name}': {e.Exception.Message}"),
};
using var slide = deck.Render(0, 96f, options);
PngCodec.Save(slide, "slide1.png");
```

### Example 41: Drawing a Slide in a Pandoc Document

The Pandoc filter `docs/filters/canvasnet.lua` draws one slide of a `.pptx` file; `page` counts from 1 and `dpi`
sets the resolution. The slide below is the original `docs/images/showcase/slide.pptx` of this repository.
This guide is compiled with PrintMark, which has CanvasNet built in and draws the slide at its own resolution, so
the picture below is written without `dpi`.

```markdown
![The showcase slide](slide.pptx){page=1 dpi=80 width=60%}
```

![The showcase slide](slide.pptx){page=1 width=60%}
