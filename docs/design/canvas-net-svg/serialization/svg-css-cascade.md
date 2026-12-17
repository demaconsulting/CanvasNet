### SvgCssCascade Unit Design

![Serialization Structure](CanvasNetSvgSerializationView.svg)

`SvgCssCascade` is the second unit of the `Serialization` subsystem: the CSS engine of the reader.

#### Purpose

Resolve which style declarations apply to an element, in cascade order, with the same dialect and the same limits as
the renderer's own engine today, so that resolving the cascade at load equals resolving it at render.

#### Data Model

- **Rules.** A rule is a list of supported selectors, a list of declarations, and its source order across all style
  sheets. A selector is a chain of compound selectors (type or `*`, an optional id, classes) joined by the descendant
  or child combinator, with a specificity of id, class, and type counts.
- **Dialect.** Type, universal, class, id, compounds, selector lists, descendant and child combinators. Attribute
  selectors, pseudo-classes, and sibling combinators drop that one selector; at-rules (`@media`, `@import`) are
  skipped whole; comments are stripped; `!important` is stripped and the declaration has normal precedence; a rule
  body ends at the brace that balances its opening brace; a rule body without its closing brace is dropped and the
  sheet resumes at the one selector token that stands directly before the next opening brace (the sheet ends when
  there is no next brace), as the renderer's own parser does. Only a `style` element with no type, an empty type, or
  `text/css` is a style sheet.
- **Budgets.** 2,000 rules in the document (exceeding it fails the load), 64 selectors per rule and 16 compound
  segments per selector (the excess is dropped), 256 declarations per rule or `style` attribute (the excess is
  dropped), and 2,000,000 selector-matching steps in the document (exceeding it fails the load).
- **ICssElementSource.** The view of a tree the engine needs: an element's name, parent, and attributes.

#### Key Methods

##### Build(sheets)

Parses each sheet into rules numbered in source order across sheets.

##### AppendMatches(source, element, output)

For each rule, finds the highest specificity among its selectors that match the element, orders the matching rules by
that specificity and then by source order, and appends their declarations to `output`, so a later entry has higher
precedence. Matching walks the compound chain from the right, charging one step per compound tested; a descendant
combinator tries every ancestor, which is why the work budget exists.

##### ParseDeclarations(text)

Splits a rule body or a `style` attribute at top-level semicolons (a semicolon inside parentheses stays), trims,
lower-cases the name, strips `!important`, and skips an entry without a name, a colon, or a value.

#### Error Handling

Malformed CSS never fails a load: it narrows what is recovered. Only the two budgets above throw
`InvalidDataException`, with a message naming the limit.

#### Dependencies

`SvgLimits` of the `SvgReader` unit for the budgets; no other unit. The element tree arrives through
`ICssElementSource`, which the reader's arena implements.

#### Callers

`SvgReader` (the binder builds one cascade per load and asks it for every element).

#### Thread Safety

Not thread-safe: an instance counts match work. One instance serves one load.
