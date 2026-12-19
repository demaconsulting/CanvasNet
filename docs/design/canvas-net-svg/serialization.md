## Serialization

![Serialization Structure](CanvasNetSvgSerializationView.svg)

The `Serialization` subsystem turns SVG text into the typed model and the typed model back into SVG text.

### Overview

Reading is two phases. Phase A streams the document through a hardened XML reader into a flat arena of raw
elements while the load budgets are charged; phase B binds the arena to typed nodes with the CSS cascade resolved.
The arena exists because a `style` element may follow the content it styles and a stream cannot be read twice, and
because selector matching needs ancestor links. No `XElement` is ever built. Writing walks the model with an
`XmlWriter` and emits the resolved style as presentation attributes, so the written document needs no style sheet.

Round-trip fidelity is semantic, not textual: loading the written text yields a model equal to the one written, but
the text differs from the original (the cascade becomes attributes, relative path commands become absolute, white
space between elements is normalized). Content the model does not represent is dropped with a finding, not kept.

The subsystem is internal, except `SvgWriterOptions`, which the public `SvgDocument.ToSvgString` and `SvgDocument.Save`
take; the public entry points of `SvgDocument` call the reader and the writer, and `SvgCodec` reads through the reader
too.

### Units

- **SvgReader** - the entry point, the raw arena (phase A), the binder (phase B), the value parsers, and the load
  budgets; see *SvgReader Unit Design* (`serialization/svg-reader.md`).
- **SvgCssCascade** - style sheet parsing, selector matching, and cascade order; see *SvgCssCascade Unit Design*
  (`serialization/svg-css-cascade.md`).
- **SvgWriter** - the `XmlWriter` based emitter and the value formatter; see *SvgWriter Unit Design*
  (`serialization/svg-writer.md`).

### Interfaces

Consumed: a `Stream` or a string of SVG text (reader), an `SvgDocument` and `SvgWriterOptions` (writer).
Produced: an `SvgDocument` with its `SvgDiagnostics`, or `InvalidDataException`; SVG text as UTF-8 without a byte order
mark and without an XML declaration. The subsystem consumes the `Model` subsystem, the core `SafeXml`, `CssColor`,
and `Path`/`PathBuilder`.

### Design

`SvgReader` depends on `SvgCssCascade` (the binder asks it which declarations apply to an element); `SvgCssCascade`
depends on nothing of the reader, only on the small `ICssElementSource` view of an element tree that the arena
implements. `SvgWriter` depends only on the `Model` subsystem and its keyword tables, never on the reader, so a model
built by a producer can be written without any reading code.

**Error classes of the reader.** A document is failed (`InvalidDataException` naming the limit) only when it is not
well-formed, declares a DTD, has a root other than `svg`, or exceeds a budget. A malformed attribute never fails the
load: a *strict* one (geometry, `d`, `points`, `transform`, the root `viewBox`) is kept as a deferred fault of its node
in the side table of the document (not on the node) because the renderer throws only for elements it reaches, a
*tolerant* one (root size, paint servers,
filters, markers, text lists) falls back to its default with an `svg-invalid-value` finding, and an invalid
presentation value is dropped with the same finding so the next lower cascade tier applies.

**Findings.** Codes are stable and prefixed `svg-`: `svg-unknown-element`, `svg-unsupported-element`,
`svg-foreign-namespace`, `svg-unexpected-element`, `svg-invalid-value`, `svg-unsupported-href`, and
`svg-deferred-error`. They are the document's public `Diagnostics`, not data of the nodes.

**Intentional deviations from the renderer.** Elements outside the SVG namespace are dropped (the renderer matches
local names only); `flood-color`, `flood-opacity`, and `lighting-color` honor the CSS cascade (the renderer reads them
from attributes only); limits apply to all content, referenced or not (the renderer charges only what it draws).
