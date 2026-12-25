# Shared Package Integration Design

This document describes how CanvasNet consumes software packages produced by other repositories of the
same program (Shared Packages).

## Overview

A Shared Package is consumed through its advertised features only; CanvasNet keeps no copy of its internal
design or source. Each Shared Package is a NuGet dependency of the package that uses it, is a part of that
package's system in `docs/sysml2/model/shared.sysml`, and has a requirements file
(`docs/reqstream/shared/{package-name}.yaml`), an integration design document
(`docs/design/shared/{package-name}.md`) and a verification document
(`docs/verification/shared/{package-name}.md`). The consuming unit links to the Shared Package requirements as
`children` of its own requirements, so that traceability from system requirement to Shared Package
requirement to downstream test stays complete.

## Shared Packages

- Shared Packages and their use:

  - **DemaConsulting.PdfKit.Core (PdfKit)** is shipped with the Pdf package as a transitive NuGet dependency and is
    used by PdfDocument for all PDF parsing and interpretation.
  - **DemaConsulting.Fonts (Fonts)** (the core package plus the data packages `DemaConsulting.Fonts.Liberation`,
    `.NotoSans`, `.NotoMath`, `.NotoSymbols`, `.NotoEmoji` and `.Montserrat`) is shipped with the core package as
    transitive NuGet
    dependencies and is used by the Fonts subsystem (the internal `FontChain` and `FontFaceCache` units and
    `TrueTypeFont.Load(FontFace)`) and so by every package that draws text, for the font data, the font selection
    and the glyph fallback.

Each package's design document records its Purpose, Features Used and Integration Pattern. Shared Packages are
verified through the downstream tests of the units that use them (see `docs/verification/shared.md`).
