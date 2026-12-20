---
title: PowerPoint presentations (.pptx)
summary: 'PowerPoint presentations: each slide drawn as an image.'
tags:
  - pptx
  - hosting
  - diagnostics
aliases:
  - powerpoint
see-also:
  - svg/fragments
  - limits
---

Each slide is a page, drawn as an image.

## Supported

- Slides as pages: `Page` (from 1), every slide with `RenderRequest.AllPages` of
  the Imaging namespace, and `Dpi`.
- Embedding: `<image href="deck.pptx#slide=3" .../>` in an SVG file draws slide
  3 (#page=3 means the same; slide 1 without the fragment); a slide that does
  not exist is image-page-out-of-range. See [[svg]]. The same
  fragment on an input path chooses the slide (it overrides `Page`).
- The shape tree including nested groups; preset and custom geometry with solid,
  linear-gradient, and covered pattern fills, and outlines.
- Connectors (straight, elbow, and curved) with arrowheads.
- Raster pictures (BMP, PNG, TIFF, JPEG, GIF, with srcRect cropping) and
  pictures that only carry an SVG.
- Tables and embedded charts.
- OLE objects (drawn as the preview picture the file carries) and SmartArt
  diagrams (drawn from the cached drawing the file stores).
- Text with placeholder, layout, master, and theme inheritance, wrapping,
  alignment, vertical anchoring, autofit, bullets, and numbering.
- Slide, layout, and master backgrounds.

## Unsupported

- Any element the library cannot draw is skipped and reported (see diagnostics);
  the rest of the slide is drawn, and strict mode turns the first report into an
  error. This covers EMF and WMF pictures (pptx-image-metafile), preset shapes
  or pattern fills the library lacks (pptx-preset-geometry, pptx-pattern-fill),
  radial and path gradients (pptx-gradient-path), linked images that are not
  embedded (pptx-image-link), picture formats it cannot decode
  (pptx-image-format), an OLE object with no preview picture or a SmartArt
  diagram with no cached drawing
  (pptx-graphic-frame-kind), and malformed data in one element
  (pptx-invalid-data). Elements of a layout or master are reported on every
  slide that uses them.
- `pptx-chart-<token>`: A chart feature that cannot be drawn skips the chart;
  the token names the feature.
- A shape, picture, or graphic frame that has no position anywhere in its
  ancestry is skipped silently.
- A slide that cannot be read at all (a broken slide part, or a layout, master,
  or theme it points to that is missing) fails the page, with or without strict
  mode.

## Options

The host chooses these when it renders a slide: the properties of
`ViewerRenderOptions` for `CanvasNetViewer.Render`, or of `SourceOptions` for
the operations of the Imaging namespace.

- `Page`: The slide to draw, counted from 1 (default 1).
- `Dpi`: Resolution in dots per inch (default 96, above 0 and at most
  {{maxDpi}}).
- `Background`: The color the slide is cleared to first (white by
  default); a declared slide background is painted over it.
- `ThrowOnUnsupportedFeature`: Strict mode: fail with unsupported-feature when
  the first element would be skipped (an unsupported shape or fill, an EMF,
  WMF, linked, or undecodable picture, an unsupported chart feature, an OLE
  object with no preview picture, a SmartArt diagram with no cached drawing, or
  malformed element data).

## Diagnostics

- `pptx-*` identifiers such as `pptx-image-metafile`, `pptx-preset-geometry`, or
  `pptx-invalid-data`: {source: pptx, severity: unsupported}: an element was
  skipped; the message names the slide, the element, and the reason. In strict
  mode the first one is an unsupported-feature error.
- `unsupported-feature`: Error code: see the list of failures above.
- `page-out-of-range`: Error code: the page is beyond the last slide.

## Known differences

- Fonts that are not embedded come from the machine, so text can differ between
  machines.
- EMF and WMF pictures are not drawn (a known gap).
- The result is a still picture of one slide.
