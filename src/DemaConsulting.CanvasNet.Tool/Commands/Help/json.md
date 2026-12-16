---
title: The --json result documents
summary: The --json result documents and their fields.
tags:
  - hosting
children:
  - results
  - diagnostics
  - help
see-also:
  - errors
examples:
  - name: render
    kind: command
    language: shell
    content: 'canvasnet render shapes.svg -o shapes.png --json'
    description: Render and read the result document.
  - name: formats
    kind: command
    language: shell
    content: 'canvasnet formats --json'
    description: Discover the formats and limits of the installed tool.
---

With --json every command writes exactly one JSON document, on one line, to
standard output.

## Envelope

- `schemaVersion`: The version of the document layout, {{schemaVersion}}. It
  changes only when a document changes incompatibly; adding a key is not a
  change, so ignore keys and operations you do not know.
- `ok`: true for a result, false for a failure.
- `command`: The canonical name of the command that ran (render for convert);
  the name as typed for an unknown command; null only when the command line was
  rejected before a command was known (a bad global option). `canvasnet
  --version --json` is the command version, and `canvasnet --json` with no
  command is the help command (the index document).
- The document is deterministic: fixed key order, invariant-culture numbers, one
  line, ASCII only (other characters are written as \uXXXX). Standard error is
  not part of it.

## Documents of the global options

- `canvasnet --version --json` writes the `version` document: the envelope with
  command `version`, and `tool` {name, version}, the version that `--version`
  prints. The exit code is 0.
- `canvasnet --json` with no command writes the index document of the help
  command; the text form prints the banner and a usage line. The exit code is
  0, as without --json.

## Failure documents

- `error`: {code, message, hint}: code is one of the stable codes of the errors
  topic ([[errors]]); hint is omitted when there is none. The
  document has no exit-code field: the exit code of every failure is 1.
- A failure document is written whenever --json is given, also with --silent: a
  JSON document is data, and --silent silences only human-readable output. A
  failed compare gate also carries the fields of the comparison.

## Stability

- The shape of every document (the properties, their kinds, and the nesting) is
  pinned by tests: a property is not removed or renamed, and its kind does not
  change, without a breaking-change note and a new schemaVersion.
- A release may add properties to any object and values to an open list (an op,
  a code, a kind): read the properties you need by name and ignore the others.
- Branch on error.code and on the code of a diagnostic, never on a message.
