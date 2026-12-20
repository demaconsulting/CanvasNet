---
extends: shares
see-also:
  - pandoc
examples:
  - name: share
    kind: command
    language: shell
    content: 'canvasnet render //server/docs/diagram.svg --allow-root //server/docs -o diagram.png --json'
    description: Render a drawing on a share; its pictures carry the warning image-reduced-guarantees.
  - name: share-no-links
    kind: command
    language: shell
    content: 'canvasnet render //server/docs/diagram.svg --file-access roots,no-symlinks --allow-root //server/docs -o diagram.png'
    description: The same, and a link below the folder of the input is still refused.
---

## Command line

- `--allow-root <share folder>`: Names the share folder, which is the consent;
  it implies --file-access roots. With --file-access roots,no-symlinks the
  links below the folder of the input are still refused.
- `no-symlinks`: --file-access no-symlinks alone denies a share. The hint is to
  name the folder with --file-access roots,no-symlinks --allow-root <folder>,
  or to use --file-access any. --allow-root with --file-access no-symlinks is
  a usage-error, so name the mode roots,no-symlinks.
- `JSON`: The warning is in diagnostics[] with its code (for example
  image-reduced-guarantees), and is written to standard error without --json.
- `Pandoc filter`: Where the filter confines pictures, the roots it passes
  (CANVASNET_ROOTS, or by default the working directory and the folder of the
  picture) name those folders themselves, so a document on a network share is
  read with reduced guarantees. The default mode reads a share like any file;
  CANVASNET_FILE_ACCESS=no-symlinks alone refuses it.
