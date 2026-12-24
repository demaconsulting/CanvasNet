### FileAccessPolicy Unit Verification Design

This document describes the unit-level verification strategy for the `FileAccessPolicy` unit: the public
`FileAccessPolicy` with its built-in policies and the `FileAccessRequest` and `FileAccessDecision` types, in the
`DemaConsulting.CanvasNet.Files` namespace.

#### Verification Approach

The policies are asked directly (`Check`, and the internal `PreCheck` and `RequiresRealPath` through the core
assembly's `InternalsVisibleTo` grant) with `FileAccessRequest`s that the test builds over real temporary folders,
because roots and anchors are compared in their real location: the real path in a request is the real location of a
folder (from the `RealPath` unit, a documented dependency) joined with the file name. A link that exists only in the
request (a real path that differs from the written one) needs no link on disk; the scenarios that need a real link
above the anchor use a directory link or, on Windows, a junction. No mocking is needed.

The confinement of the open that a policy asks for (the internal `PlanFor`) is verified through the resolver, because it
only has an effect on a real open: see `CanvasNet-Files-FileReferenceResolver-ConfinedOpen` in *FileReferenceResolver
Unit Verification Design*, whose scenarios run `UnderRoots` (within mode) and `NoSymlinks` (block mode) over real trees
with a link swapped in below the allowed folder, and `CanvasNet-Files-RealPath-ContainedOpen` in *RealPath Unit
Verification Design*, which verifies the open of both modes directly.

Unit tests reside in `FileAccessPolicyTests.cs` in the `Files` folder of the `DemaConsulting.CanvasNet.Tests`
project.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline on Windows, Linux, and macOS
- **Files**: per-test temporary directories, deleted by the test
- **Operating-system scenarios**: the letter-case scenario of a real path asserts the same denial on
  every system and the platform rule of the written path; scenarios that need a temporary folder that ignores letter
  case (Windows, macOS) or compares it (Linux) probe the folder and skip elsewhere, and are linked with source filters;
  a volume GUID real path is matched as text on Windows; no test changes a setting of the file system

#### Acceptance Criteria

A unit-level test run passes when every scenario below passes. An allowed file outside a root, a denied file whose real
path equals its written path below the anchor, a wrong name, or an accepted invalid argument constitutes a failure.

#### Unit-Level Test Scenarios

##### CanvasNet-Files-FileAccessPolicy-AllowAll: The Default Allows Everything

**Tests**: `FileAccessPolicy_AllowAll_AnyRequest_IsAllowedAndNamedAny`

Any request is allowed; the name is `any` (also as `ToString`); no real path and no pre-check are needed.

##### CanvasNet-Files-FileAccessPolicy-UnderRoots: Confinement to Folders

**Tests**: `FileAccessPolicy_UnderRoots_RealPathInsideOrEqualToARoot_IsAllowed`,
`FileAccessPolicy_UnderRoots_SiblingWithSharedPrefix_IsDenied`,
`FileAccessPolicy_UnderRoots_RealPathOutsideEveryRoot_IsDeniedWithReasonAndHint`,
`FileAccessPolicy_UnderRoots_RootCreatedAfterThePolicy_AllowsNothing`,
`FileAccessPolicy_UnderRoots_OneExistingAndOneMissingRoot_DeniesTheMissingRootBeforeTheOpen`,
`FileAccessPolicy_UnderRoots_WrittenPathOutsideEveryRoot_IsDeniedByThePreCheck`,
`FileAccessPolicy_UnderRoots_InvalidRoots_Throw`,
`FileAccessPolicy_UnderRoots_RealPathDifferingFromARootInLetterCase_IsDenied`,
`FileAccessPolicy_UnderRoots_RootWrittenInAnotherLetterCase_AllowsFilesInside` (Windows, macOS),
`FileReferenceResolver_Resolve_OutsideLinkUnderUnderRoots_IsRefusedByTheOpenItself`

A file inside the second of two roots and the root itself are allowed; a sibling folder that shares the root's name as
a prefix is denied before and after the open; a written path inside whose real path is outside is denied with the
documented reason and a hint; a root created only after the policy passes the pre-check but is denied after the open
with the "did not exist when the policy was created" reason and a hint, because its real location is captured only at
creation, and the pre-check already denies a path in such a root (every root was missing at creation) so that nothing is
opened to find out; a written path outside is denied by the pre-check, a written path inside passes it, and
an outside written path whose real path is inside is still denied; a null list, a null, empty, white-space or invalid
root, and no root at all are rejected, and on Windows a `\\?\GLOBALROOT\` or `\\.\` root is rejected while an
extended-length drive root is accepted. A real path that spells the root in upper case is denied on every system (the
real path is compared exactly): with the reason "its real path is outside the allowed roots" on Windows and macOS,
where the upper-case written path passes the pre-check, and by the written-path test on Linux, where it does not. In
a folder that ignores letter case, a root given in upper case allows a file inside it, because its real location is
captured in the stored letter case. That the open itself is confined to the roots (an outside link swapped in below a
root is refused at the open) is verified with the resolver by
`FileReferenceResolver_Resolve_OutsideLinkUnderUnderRoots_IsRefusedByTheOpenItself`.

##### CanvasNet-Files-FileAccessPolicy-NoSymlinks: No Links Below the Anchor

**Tests**: `FileAccessPolicy_NoSymlinks_RealPathMatchesTheWrittenPath_IsAllowed`,
`FileAccessPolicy_NoSymlinks_RealPathDiffersBelowTheAnchor_IsDenied`,
`FileAccessPolicy_NoSymlinks_LinkAboveTheAnchor_IsTrusted`,
`FileAccessPolicy_NoSymlinks_RealPathDifferingInLetterCaseBelowTheAnchor_IsDenied`,
`FileAccessPolicy_NoSymlinks_WrittenPathInAnotherLetterCase_IsAllowed` (Windows, macOS),
`FileAccessPolicy_NoSymlinks_LinkNamedLikeItsTargetInAnotherCase_IsDenied` (Linux),
`FileAccessPolicy_NoSymlinks_AnchorInAnotherLetterCaseThanTheBase_IsNotTrusted` (Linux),
`FileAccessPolicy_MatchesWithoutLinks_VolumeGuidAnchorAndRealPath_Match` (Windows),
`FileReferenceResolver_Resolve_OutsideLinkUnderNoSymlinks_IsRefusedByTheOpenItself`

A real path equal to the written path below the base directory is allowed and the name is `no-symlinks`; a different
real path below the anchor is denied with a reason naming a symbolic link or junction and a hint; a base directory that
is itself a link is trusted. A real path that spells an existing folder below the anchor (`sub`) in another letter case
(`SUB`) is denied; a path written as
`SUB/A.TXT` whose stored spelling is `sub/a.txt` is allowed in a case-insensitive folder (compared in its on-disk
spelling). In a case-sensitive folder a link `Docs` to `docs` is denied, and a link `ALLOWED` next to the base directory
`allowed` is not trusted as the anchor, so a file reached through it is denied. On Windows the link match accepts an
anchor location and a real path on a volume without a drive letter (both `\\?\Volume{GUID}\...`): the anchor followed by
the path as written matches, and another folder of that volume does not. That the base directory a resolver passes is
the trusted chain origin, never a referring document's folder, is verified with the resolver
(`CanvasNet-Files-FileReferenceResolver-ChainOrigin`).

##### CanvasNet-Files-FileAccessPolicy-AnchoredAt: A Nested Request Is Judged From the Outer Origin

**Tests**: `FileAccessPolicy_AnchoredAt_NoSymlinks_JudgesFromTheOuterOrigin`,
`FileAccessPolicy_AnchoredAt_AllowAllAndAnchored_ReturnTheSameInstance`,
`FileAccessPolicy_AnchoredAt_AnchorsOf_NamesTheAnchorOfTheOuterOrigin`

These tests verify the internal `AnchoredAt` that a resolver uses to give a source the policy of its chain
(`CanvasNet-ImageSources-FolderImageResolver-PolicyPropagation`). With `outer/lib` a directory link (a junction on
Windows, so the test never skips), a nested request whose base directory is `outer/lib` is allowed by plain
`NoSymlinks` and denied, with a reason naming a symbolic link or junction, once the policy is anchored at `outer`; the
anchored policy keeps the name `no-symlinks` and needs a real path. Anchoring `AllowAll`, or a policy that is already
anchored, returns the same instance (the outermost origin wins); the pre-check of an anchored `roots` policy is that of
the inner one; a null origin is rejected. An anchored `roots+no-symlinks` policy names, for a nested request whose base
directory is a folder below `outer`, the anchor of `outer` as the only folder to capture before the open, where plain
`NoSymlinks` names the nested folder, so the nested resolver captures exactly what the anchored check compares against.

##### CanvasNet-Files-FileAccessPolicy-NetworkShares: Named Roots Consent to a Share

**Tests**: `FileAccessPolicy_PlanFor_CarriesTheConsentOfTheRootsOnly`

The plan of `UnderRoots` carries the consent to read with reduced guarantees; the plan of `NoSymlinks` alone and the
absent plan of `AllowAll` do not; the plan of `roots+no-symlinks` carries it when its merged root lies inside an allowed
root, and not when the folder a reference starts from is outside every allowed root.

##### CanvasNet-Files-FileAccessPolicy-Combine: Composition

**Tests**: `FileAccessPolicy_Combine_FirstDenialWinsAndNamesAreJoined`,
`FileAccessPolicy_Combine_InvalidArguments_Throw`

A nested combination is flattened (`third+first+second`) and returns the first denial's reason; `roots+no-symlinks`
allows a plain inside file and pre-checks an outside path; a single policy is returned as it is; the need for a real
path follows the parts; a null, empty, or null-holding list is rejected.

##### CanvasNet-Files-FileAccessPolicy-FromDelegate: A Policy From a Function

**Tests**: `FileAccessPolicy_FromDelegate_UsesNameAndCheckAndRejectsInvalidArguments`

The function receives the very request and its decision is returned under the given name; the policy needs a real path;
a null or white-space name and a null function are rejected.

##### CanvasNet-Files-FileAccessPolicy-Decision: Decisions

**Tests**: `FileAccessDecision_Deny_KeepsReasonAndHintAndRejectsAnEmptyReason`

A denial keeps its reason and hint, a white-space hint becomes none, the allow decision is one instance without a
reason, and a null or empty reason is rejected.

##### CanvasNet-Files-FileAccessPolicy-ToResolver: Policy as a Resolver

**Tests**: `FileAccessPolicy_ToResolver_AllowAll_ReadsInsideAndOutsideTheBase`,
`FileAccessPolicy_ToResolver_UnderRoots_ConfinesToTheRoots`,
`FileAccessPolicy_ToResolver_NoSymlinks_RefusesALinkBelowTheBase`,
`FileAccessPolicy_ToResolver_Combine_RootsAndNoLinks`,
`FileAccessPolicy_ToResolver_CombineOfTwoRootSets_IsTheIntersection`,
`FileAccessPolicy_ToResolver_CustomPolicy_IsAskedAfterTheOpenWithTheRealPath`,
`FileAccessPolicy_ToResolver_FailingPolicy_Denies`,
`FileAccessPolicy_ToResolver_RootsThatDoNotExist_AllowNothing`,
`FileAccessPolicy_ToResolver_BuiltIns_AgreeWithTheFileMode`,
`FileAccessPolicy_ToResolver_ReducedGuarantees_AreAcceptedOnlyForNamedRoots`,
`FileAccessPolicy_ToResolver_NoSymlinks_RefusesANetworkBaseAsTheFileModeDoes`,
`FileAccessPolicy_ToResolver_NullBaseDirectory_ThrowsAndDisposeIsIdempotent`

The scenarios are in `FileAccessPolicyResolverTests.cs` and read a real temporary tree through the resolver mode of
`FileReferenceResolver`. Each built-in policy reads what it allows and refuses what it does not (a sibling folder, `..`,
a rooted path, a directory link), a custom policy receives the reference as written, the logical referrer and the real
path of the open file, a throwing or silent policy denies, a roots policy without an existing root allows nothing, and
the allowed and denied sets of all four built-in policies are compared with the file mode over the same references (the
single documented difference, `..` above the base directory under no-symlinks, is asserted explicitly). The scope that
each policy maps to accepts reduced guarantees only for a policy that names its roots (no-symlinks never does, alone or
in a combination without a roots policy), and where the machine has an administrative network share of its own temporary
folder (Windows) the no-symlinks resolver refuses a reference under that share exactly as the file mode does, while a
root the host named there is read by both; the scenario is skipped where there is no such share.
