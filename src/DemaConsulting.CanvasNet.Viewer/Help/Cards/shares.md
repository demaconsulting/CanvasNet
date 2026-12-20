---
title: Network shares under allowed roots
summary: Reading a network share under allowed roots.
tags:
  - file-access
  - hosting
see-also:
  - files
  - errors/diagnostics
---

A folder on a network share, or on a file system the system does not know to be
local, cannot give the guarantees of a confined open. What a policy does with it
depends on whether you named the folder.

- `consent`: A folder named in `FileAccessPolicy.UnderRoots(folders)`, alone or
  combined with `NoSymlinks`, is read with reduced guarantees: naming it is the
  consent. The reads stay confined to the allowed folders, but the checks that
  need a local file system (the refusal of a hard link, the guard against a
  link swapped in during the open) may not hold. A local folder keeps every
  guarantee.
- `no-symlinks`: The policy alone names no folder, only where a reference
  starts, so a starting folder on a share is denied, with a hint to allow it as
  a root or to use the default policy. A folder you did not name is never
  accepted on a share.
- `any`: The default policy reads a share like any other file.
- `image-reduced-guarantees`: Warning: a picture read with reduced guarantees.
  It is drawn; the message names the link and no host path (the detail holds
  them), strict mode does not make it an error, and the code is
  `FolderImageResolver.ReducedGuaranteesCode`.
- `macOS`: Only APFS volumes are known to be local, so a folder on any other
  file system there needs the same consent.
