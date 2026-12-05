# Changelog

All notable changes to this project are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses
[Semantic Versioning](https://semver.org/).

## [Unreleased]

### Fixed
- An SPDX expression with an exception, such as `Apache-2.0 WITH LLVM-exception`, is now classified by its base license. Before, it was `Unknown` and failed the check.
- `Unicode-3.0`, `Unicode-DFS-2016`, `BlueOak-1.0.0`, `X11` and `Apache-1.1` are recognized as permissive instead of `Unknown`.

## [0.1.2] - 2026-11-29

### Fixed
- `--path` now accepts the project, solution or file types the help text always promised. Before, passing a `.csproj` or `.sln` failed with a JSON parse error.

### Added
- Scan a `.csproj`, `.fsproj`, `.vbproj`, `.sln` or `.slnx` directly. Solutions scan only the projects they list.
- Honors a literal `MSBuildProjectExtensionsPath` or `BaseIntermediateOutputPath` (in the project or a `Directory.Build.props`) when locating the restore graph.
- Legacy `packages.config` projects, which have no restore graph: licenses are read from the solution `packages` folder, `NUGET_PACKAGES` or the global cache. A `packages.config` next to a restored PackageReference project is ignored.
- Tests for MAUI multi-targeting, solution files, custom intermediate paths and `packages.config`. Central package management and `Directory.Build.props` were verified against a real `dotnet restore`.

## [0.1.1] - 2026-11-29

### Fixed
- README renders on nuget.org: the icon is a Markdown image with an absolute URL instead of raw HTML.

### Added
- NuGet version and downloads badges.

## [0.1.0] - 2026-11-29

First public release.

### Added
- `init`, `check` and `update` commands, license classification, documented relicensing cases, Markdown and JSON reports, and a GitHub Action with a pull request comment.
- `licenselock check --format sarif`: SARIF 2.1.0 output for GitHub code scanning, with suppressions for accepted changes.
- Accepted-exceptions file (`licenselock.exceptions.json`, `--exceptions`): accept a reviewed change with a required reason and an optional version and expiry.
- `licenselock sbom`: deterministic CycloneDX 1.5 JSON bill of materials.
- `licenselock list` prints the license and category of every package in the restore graph (console, Markdown, JSON).
- Documented relicensing cases now also fail when the package is newly added at an affected version.
- The documented-change note is shown whenever a known case applies, not only when the nuspec license text is unchanged.
- Markdown report escapes pipe characters in table cells.
- Job summary output in the GitHub Action.
- `.editorconfig`, analyzers with warnings as errors, XML documentation, coverage collection.
- CONTRIBUTING, SECURITY, issue templates and a pull request template.

### Changed
- The lock file is deterministic: no timestamp, so `update` on an unchanged graph produces no diff.
- Lock files from a newer format version are rejected with a clear message.
- Scanning several projects keeps the highest version of a package, independent of file order.
- Tool version is read from the assembly instead of a hard-coded constant.
- File system errors (unwritable lock or output path) exit with code 3 instead of crashing.
- Known cases re-sourced: MediatR and AutoMapper are RPL-1.5 or commercial (previously Apache-2.0), TickerQ and FluentAssertions notes corrected.

### Fixed
- `ECL-2.0` is classified as permissive.

### Removed
- The Polly entry: its Open Source Maintenance Fee applies only to a future major version, so no released version is affected yet.
