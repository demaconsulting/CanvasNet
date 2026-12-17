---
title: PDF documents (.pdf)
summary: 'PDF documents: a page drawn as an image.'
tags:
  - pdf
  - hosting
  - diagnostics
see-also:
  - svg/fragments
  - limits
---

Multi-page documents; a page is drawn as an image, as large as the page's crop
box (clipped to its media box), the area a viewer shows. A page is drawn as far
as it can be: a malformed operator, an undefined font, or a damaged stream is
skipped, not an error, and so is an object the renderer cannot read or does not
support. Only that image, shading, pattern fill, or run of text is left out.

## Supported

- Pages: one page per render (`Page`, from 1), or every page with
  `RenderRequest.AllPages` of the Imaging namespace; the page rotation is
  applied.
- Embedding: `<image href="report.pdf#page=3" .../>` in an SVG file draws page 3
  (page 1 without the fragment); a page that does not exist is
  image-page-out-of-range. See [[svg]]. The same fragment on an
  input path chooses the page (it overrides `Page`; a page that does not exist
  is page-out-of-range).
- Resolution: `Dpi`, default 96, at most {{maxDpi}}.
- Paths, fills, strokes, clipping, and images (resampled once to the size they
  cover).
- Color spaces Device, Cal, Lab, ICCBased (chosen by component count; the
  profile is not applied), Indexed, Separation, DeviceN, and Pattern.
- Axial, radial, and mesh shadings (types 2 to 7) and tiling patterns.
- Text with embedded or substituted fonts: simple TrueType and Type 1 (including
  Type 1C), composite Type0 (Identity-H) with CIDFontType2 or CIDFontType0
  descendants, and Type 3. An embedded font is used; a simple font that is not
  embedded is substituted silently by an installed font, else by the bundled
  Liberation fonts (Symbol and ZapfDingbats use bundled Noto fonts).
- Transparency groups: a Form XObject with a transparency `/Group` is composited
  as one object with the opacity and blend mode in effect where it is drawn
  (isolated and non-knockout); the `/BBox` of every Form XObject clips its
  content.
- Soft masks: an ExtGState `/SMask` (luminosity or alpha, with `/BC` and `/TR`)
  scales the opacity of everything painted while it is in effect.

## Unsupported

- These are left out, and the rest of the page is still drawn: function-based
  shadings (type 1), JBIG2 symbol, text, halftone and refinement segments and
  other image filters no decoder supports,
  symbolic fonts that are not embedded and have no substitute, and any
  malformed image, color space, function, shading, pattern, or font program.
  A color space that cannot be read becomes the device space with the same
  number of components (gray, RGB, or CMYK) when those are device colors, else
  nothing is painted with it; a soft mask that cannot be read is ignored (the
  content is painted as if no mask were set).
- `pdf-image-lab-decode`: An image in a Lab color space with a Decode array.
- `pdf-image-tint-budget`: A DeviceN image with more distinct pixels than the
  tint-evaluation budget allows.
- ICC profile data is ignored silently.
- Knockout (`/K`) and non-isolated (`/I false`) transparency groups and masks
  are drawn as non-knockout and isolated, and a page-level `/Group` is ignored.
- Inline images and `/UserUnit` are not drawn or applied.
- There is no option to supply a password, a font folder, or a page range other
  than one page or all pages; an encrypted document opens when its empty
  password works as the user or the owner password, else it is an
  unsupported-feature error.

## Options

The host chooses these when it renders a page: the properties of
`ViewerRenderOptions` for `CanvasNetViewer.Render`, or of `SourceOptions` for
the operations of the Imaging namespace.

- `Page`: The page to draw, counted from 1 (default 1); a page beyond the last
  is page-out-of-range. `ViewerImage.PageCount` tells how many pages there are.
- `Dpi`: Resolution in dots per inch (default 96, above 0 and at most
  {{maxDpi}}). A 72 by 48 point page is 96 by 64 pixels at 96 dpi.
- `Scale`: Multiply the natural size by a factor; a `Width` and a `Height` also
  size the page, fitted inside the box and never stretched.
- `Background`: The color the page is flattened over (white by default);
  a transparent color keeps alpha.
- `ThrowOnUnsupportedFeature`: Accepted, but a PDF page rendered directly
  carries no diagnostics, so strict mode changes nothing for it.

## Diagnostics

- None for a PDF opened directly: its diagnostics are always empty, because an
  object the renderer cannot read is left out without a note. A PDF embedded by
  an image link reports each such object as a note of that link (an
  unsupported feature keeps its name as the code, such as
  pdf-image-lab-decode; malformed data is a warning), and strict mode makes
  that link fail at the first unsupported feature.
- `unsupported-feature`: Error code: the message names the feature, for example
  an encrypted document whose security handler is not supported.
- `corrupt-input`: Error code: a file that is not a readable PDF, a document
  without any page, or content that exceeds a limit.
- `page-out-of-range`: Error code: the page is beyond the last page.

## Known differences

- ICC profiles are not applied, so colors in ICCBased spaces can differ slightly
  from a viewer.
- A substituted font is chosen from the installed fonts, so text with fonts that
  are not embedded can differ between machines.
- Mesh shadings in DeviceCMYK, Separation, and DeviceN spaces are approximated:
  each vertex is converted to RGB first and the result is blended.
- Images are resampled once, so thin one pixel rules are attenuated rather than
  dropped.
