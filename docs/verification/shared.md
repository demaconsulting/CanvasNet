# Shared Package Verification Evidence

This document describes the overall verification strategy for the Shared Packages that CanvasNet consumes
(packages produced by other repositories of the same program).

## Overview

A Shared Package is verified in the consuming repository through its advertised features: the downstream tests
of the unit that uses it exercise each advertised feature through the unit's public API, and so transitively
prove that the package provides it. The Shared Package's own internal test suite is owned by the repository
that produces it.

Each package's individual verification document records the detailed approach and named test scenarios.

## Shared Packages

- **DemaConsulting.PdfKit.Core (PdfKit)**: verified by downstream evidence via `PdfDocument` tests that open, decode,
  interpret and render real and synthesized PDF documents.
- **DemaConsulting.Fonts (Fonts)**: verified by downstream evidence via the `FontsPackageTests` of the core test
  project, which resolve family lists, walk the fallback chain, compare face coverage with the glyph mapping of the
  parsed fonts and measure fallback text with `TextRenderer`.
