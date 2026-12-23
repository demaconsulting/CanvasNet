## SbomMark

### Purpose

SbomMark (`DemaConsulting.SbomMark.MSBuild` and `DemaConsulting.SbomMark.Tool`) is chosen to give every CanvasNet
package its software bill of materials (SBOM): a CycloneDX 1.6 and an SPDX 2.3 document that describe the package, the
components it contains, and the files it ships. Consumers of the packages can use them to inventory their dependencies
and match them against vulnerability data. The SBOMs also state the third-party content that the packages bundle or port
(the code of Mermaid, Vega-Lite, and d3, the color maps, and the Unicode and W3C data), and the fonts of the
DemaConsulting.Fonts packages that the core package depends on, so every consumer inherits its licenses through the
embedded SBOM. Shipped third-party packages carry reviewed concluded licenses (`SbomMarkConclude`) in the SBOMs.

### Features Used

- Generation of the SBOMs during `dotnet pack`, embedded in each package at
  `_manifest/cyclonedx_1.6/manifest.cdx.json` and `_manifest/spdx_2.3/manifest.spdx.json`
- Decoration files, which add the bundled and ported third-party content as components with a supplier,
  version, license, and source, and conclude the license of the package as a whole
- Package verification (`sbommark verify`), which compares every file of the package with the files that the
  SBOM lists
- Conformance checking (`sbommark check --profile ntia-2021`), which evaluates the SBOM against the NTIA 2021
  minimum elements
- Dependency reports (`sbommark report`), which list the shipped components of a package grouped by license
- Built-in self-validation suite (`--validate`)

### Integration Pattern

The MSBuild extension is a build-time package reference of every packable project
(`PrivateAssets="all"`), so it never becomes a dependency of a package. The projects set no SBOM identity or
supplier properties: the identity of each SBOM comes from the nuspec of the package, and its supplier defaults
to the package authors. `src/Directory.Build.props` sets the properties that all packages share:
`SbomMarkConformance` as `ntia-2021`, so that `dotnet pack` evaluates the same conformance profile as the CI
gate; `SbomMarkPublishedProjects`, the ids of the packages that are published in the same release, so that the
tool, which bundles the libraries, keeps their package identity and the version of the release in its SBOM; the
reviewed license conclusion of System.Numerics.Tensors, which the core library depends on at run time; and the
warnings of a stale review (SBM3046 and SBM3049), which stay visible warnings so that a dependency bump does not
fail the build.

The third-party content that no package of the restore graph describes is recorded in decoration files that sit
next to the projects (`sbom-decoration.yaml`, named by `SbomMarkDecorationFile`):

- the core library embeds no third-party content: the Liberation and Noto fonts come from the DemaConsulting.Fonts
  packages that it depends on, which the restore graph describes, so it needs no decoration file
- the Mermaid, Vega-Lite, shared layout, and PlantUML libraries port code of other projects to C#, and the
  Vega-Lite library compiles color-map data (components derived from the upstream projects); the D3 modules that
  the Mermaid and Vega-Lite libraries share are in `src/sbom-decoration-d3.yaml`, so a package that bundles both
  records each module once
- the MathML library derives five tables from the W3C and Unicode data files (components of the kind `data`,
  derived from the upstream data)

Where the third-party content adds licenses to the MIT license that a package declares, the decoration
concludes the license of the package as an `AND` expression (for example `MIT AND OFL-1.1-RFN AND
OFL-1.1-no-RFN` for the core library), while the nuspec keeps the declared MIT expression, which the package
gallery accepts. The license text of the one license without an SPDX identifier
(`LicenseRef-cmaputil-Battelle`, the cividis color map) is in the Vega-Lite decoration. The tool package
bundles every library, so it names all of these decoration files, followed by its own, which concludes the
license of the tool as the `AND` of everything that it bundles.

The `sbommark` command is also consumed as a dotnet tool restored from the tool manifest. The CI build job
runs `dotnet sbommark --validate --results artifacts/sbommark-self-validation-{os}.trx` before the build. After
all packages are packed it loops over the packages in `packages/*.nupkg` and, for each one, runs
`dotnet sbommark verify <package>` and `dotnet sbommark check <package> --profile ntia-2021`, which fail the
build on any finding. A further informational step runs
`dotnet sbommark check <package> --profile bsi-tr-03183-2` for each package and never fails the job. The build
job also runs `dotnet fileassert --results artifacts/fileassert-sbommark-{os}.trx sbommark`, which asserts that
each package contains both SBOMs and stores the results as OTS evidence. The build-docs job runs
`dotnet sbommark report` for each package and adds the reports to the build notes, one section per package.
Each invocation is a single process call with no persistent state.
