![LicenseLock icon](https://raw.githubusercontent.com/AhmedMohamedGaber/LicenseLock/main/icon.png)

# LicenseLock

[![NuGet](https://img.shields.io/nuget/v/LicenseLock.svg)](https://www.nuget.org/packages/LicenseLock)
[![NuGet downloads](https://img.shields.io/nuget/dt/LicenseLock.svg)](https://www.nuget.org/packages/LicenseLock)
[![CI](https://github.com/AhmedMohamedGaber/LicenseLock/actions/workflows/ci.yml/badge.svg)](https://github.com/AhmedMohamedGaber/LicenseLock/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/AhmedMohamedGaber/LicenseLock/blob/main/LICENSE)
[![.NET 8](https://img.shields.io/badge/.NET-8.0-512bd4.svg)](https://dotnet.microsoft.com/)

**Catch NuGet license changes before they merge.**

> **Status:** 0.1.2. Install with `dotnet tool install --global LicenseLock`.

LicenseLock records the license of every package in your restore graph, direct and transitive, in a committed `licenses.lock.json` file. From then on, `licenselock check` fails your CI the moment a package update changes its license, so a Dependabot or Renovate PR can never silently relicense your dependencies.

## Why

In the last year, several popular .NET packages changed their license, and some shipped the change as an ordinary minor or patch update:

| Package | Change | How it shipped |
| --- | --- | --- |
| MediatR, AutoMapper | Apache-2.0 → RPL-1.5 or paid commercial license (Lucky Penny Software) | major version |
| MassTransit | Apache-2.0 → commercial | major version |
| FluentAssertions | Apache-2.0 → paid for commercial use (Xceed) | major version |
| PDFsharp | MIT → AGPL **or** commercial | **minor update (6.2 → 6.5)** |
| TickerQ | MIT or Apache-2.0 → source-available (Community or Commercial subscription) | **minor update (10.4 → 10.5)** |

When the change ships in a minor update, automated dependency PRs merge it without anyone noticing. NuGet itself does not warn you: this is [NuGet/Home#11520](https://github.com/NuGet/Home/issues/11520), open since 2022, which proposes exactly this design (a committed licenses file, diffed on restore). LicenseLock is that design as a tool you can use today.

## How it works

```
┌─────────────────────┐      ┌──────────────────────┐
│ licenses.lock.json  │      │ current restore graph │
│ (committed baseline)│      │ (project.assets.json) │
└─────────┬───────────┘      └──────────┬───────────┘
          │                             │
          └──────────────┬──────────────┘
                         ▼
                    diff + classify
                         │
          permissive → permissive   → info
          permissive → copyleft     → warn/fail
          anything   → commercial/custom/unknown → fail
```

Everything is read offline from the nuspec files already in your local NuGet cache. No network calls, no account, no telemetry.

## Quick start

```bash
dotnet tool install --global LicenseLock

cd your-project
dotnet restore

licenselock init     # writes licenses.lock.json — commit it
licenselock check    # diffs restore graph vs lock file, exit 1 on failing changes
licenselock update   # accept the current licenses into the lock file
licenselock list     # print the license of every package in the restore graph
licenselock sbom     # write a CycloneDX 1.5 bill of materials
```

Real output from this repository's test bench: a project on MediatR 12.4.1 and Serilog 4.0.2, then a Dependabot-style bump to MediatR 13.0.0 and Serilog 4.1.0:

```
$ licenselock init
Scanned 4 package(s) (direct and transitive).
Wrote licenses.lock.json.

$ licenselock check
[FAIL] ! MediatR 12.4.1 -> 13.0.0: Apache-2.0 -> embedded license file (LICENSE.md)
       MediatR 13.0.0 and later is dual-licensed under RPL-1.5 or the Lucky Penny Software commercial license. Earlier versions stay under Apache-2.0. (documented change: https://luckypennysoftware.com/faq)
[info] + Microsoft.Extensions.DependencyInjection 8.0.0 (MIT)
[info] + Microsoft.Extensions.Logging 8.0.0 (MIT)
  ... (7 more transitive packages added by MediatR 13, all MIT)
[info] ~ Serilog 4.0.2 -> 4.1.0 (license unchanged: Apache-2.0)

1 license change(s), 1 version change(s), 9 added, 0 removed; 1 failing, 0 warning(s).
exit code: 1
```

Serilog is a plain version bump and passes. MediatR fails: its nuspec switched from an SPDX expression to an embedded license file, and the documented-change list names the relicensing.

### GitHub Action

```yaml
name: licenses
on:
  pull_request:

jobs:
  licenselock:
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v4
      - uses: AhmedMohamedGaber/LicenseLock@v0.1.2
```

The action runs `dotnet restore` for you and needs no secrets beyond the default `GITHUB_TOKEN`. Commenting needs `pull-requests: write`, so give the job that permission:

```yaml
permissions:
  contents: read
  pull-requests: write
```

Pull requests from forks get a read-only token, so there the comment is skipped and the check still fails the run. The report is also written to the job summary. It runs `check`, posts or updates one comment on the PR with a diff table, and fails the check run when a license change needs review:

| Package | Change | License | Severity |
| --- | --- | --- | --- |
| Acme.Pdf | 6.2.0 → 6.5.0 | MIT → AGPL-3.0-or-later | :x: fail |

To accept a change, run `licenselock update` locally and commit the updated `licenses.lock.json`.

## What counts as a change

| Change | Severity | Fails CI? |
| --- | --- | --- |
| permissive → permissive (MIT → Apache-2.0) | info | no |
| permissive → weak copyleft (LGPL, MPL) | warning | no (configurable) |
| permissive → strong copyleft (GPL, AGPL) | fail | yes |
| anything → commercial, custom EULA, embedded license file | fail | yes |
| anything → no declared license | fail | yes |
| new package with a commercial license | fail | yes |
| new package with copyleft / unknown license | warning | no (configurable) |
| version bump, same license | info | no |
| package removed | info | no |

Tune with `--fail-on warning` or `--fail-on info`.

### Accepting a reviewed change

`licenselock update` accepts every current change into the baseline. When you want to accept one specific change and keep the reason in git, add an exceptions file. `check` reads `licenselock.exceptions.json` next to the lock file automatically (or pass `--exceptions <file>`):

```json
{
  "version": 1,
  "exceptions": [
    {
      "id": "MediatR",
      "version": "13.0.0",
      "reason": "Legal approved the RPL-1.5 option for this internal tool (ticket LEGAL-123)",
      "expires": "2027-06-30"
    }
  ]
}
```

- `id` and `reason` are required, so every exception is auditable. `version` and `expires` are optional; without `version` the exception covers any version of that package.
- A matching change is shown as `ACCEPTED` with the reason and no longer fails the check. It stays visible in the console, Markdown, JSON and SARIF output.
- An exception stops applying the day after `expires`. The change fails again and its note says the exception expired.
- Exceptions only cover changes that would warn or fail. They never hide anything, and `update` ignores the file.

### SARIF and GitHub code scanning

`licenselock check --format sarif --output licenselock.sarif` writes SARIF 2.1.0. Failing changes are errors, warnings are warnings, info changes are notes, and exception-accepted changes carry a SARIF suppression with the reason. Results point at `licenses.lock.json`.

```yaml
- run: dotnet restore
- run: dotnet tool install --global LicenseLock
- run: licenselock check --format sarif --output licenselock.sarif
  continue-on-error: true
- uses: github/codeql-action/upload-sarif@v4
  with:
    sarif_file: licenselock.sarif
```

Code scanning needs GitHub Advanced Security on private repositories and `security-events: write` on the job. The output validates against the official SARIF 2.1.0 JSON schema.

### SBOM

`licenselock sbom --output bom.json` writes a CycloneDX 1.5 JSON bill of materials for the restore graph: one component per package with its purl (`pkg:nuget/...`), version and declared license. It needs no lock file, has no timestamp or serial number so the same graph always gives the same file, and validates against the official CycloneDX 1.5 JSON schema. It lists components only; it does not describe the dependency tree between them.

### Documented recent changes

Some real license changes never touched the nuspec license field. LicenseLock ships a small list of documented transitions (MediatR 13+, AutoMapper 15+, MassTransit 9+, FluentAssertions 8+, PDFsharp 6.5+, TickerQ 10.5+; each entry links its source) and fails the check when an update crosses one, even if the metadata looks identical. The list lives in [`src/LicenseLock/known-cases.json`](src/LicenseLock/known-cases.json) and is covered by tests; PRs adding documented cases are welcome.

## How it compares

LicenseLock is not a replacement for a license policy scanner. It answers a different question: did an update change a license I had already accepted?

| | LicenseLock | [nuget-license](https://github.com/sensslen/nuget-license) | [PackageGuard](https://github.com/dennisdoomen/packageguard) |
| --- | --- | --- | --- |
| Core approach | Diff against a committed baseline | Analyze, print and validate licenses | Scan against a deny or allow list |
| Allow/deny license policy | no (the baseline and exceptions file are the policy) | yes, optional allowed list | yes |
| Fails when a license changed since an accepted state | yes | not described in its README | not described in its README |
| Built-in pull request comment | yes (GitHub Action) | not described in its README | not described in its README |
| Documented relicensing list | yes, each entry with a source | not described in its README | not described in its README |
| SARIF output | yes (`check`) | not described in its README | yes, for its risk reports |
| SBOM | CycloneDX 1.5 (`sbom`) | not described in its README | not described in its README |

"Not described in its README" means the feature is not mentioned there; it does not prove the feature is absent. This table reflects each project's README as read on 2026-11-28, so check their current docs. Use a policy scanner to decide which licenses you accept. Use LicenseLock to be told the moment an update moves a package out from under that decision.

## CLI reference

```
licenselock init     Record every package license in licenses.lock.json
licenselock check    Diff the restore graph against the lock file
licenselock update   Accept the current licenses into the lock file
licenselock list     Print every package license in the restore graph
licenselock sbom     Write a CycloneDX 1.5 JSON bill of materials

-p, --path <path>    Directory, .csproj/.fsproj/.vbproj, .sln/.slnx or project.assets.json (default: current directory)
--lock <file>        Lock file location (default: licenses.lock.json next to --path)
--format <fmt>       check/list output: console (default), markdown or json; check also sarif
--exceptions <file>  Accepted-exceptions file for check (default: licenselock.exceptions.json
                     next to the lock file, used only if it exists)
--output <file>      Write markdown/json/sarif/sbom output to a file instead of stdout
--fail-on <level>    Exit 1 at this severity: fail (default), warning or info
```

Exit codes: `0` no failing changes, `1` changes at or above `--fail-on`, `2` bad arguments, `3` restore graph or lock file problem.

## Design notes

- **Offline.** Licenses come from the nuspecs in your local package cache, exactly what `dotnet restore` downloaded. If a package cannot be resolved it is reported as `unknown`, never guessed.
- **The lock file is the source of truth.** Reviews happen on `licenses.lock.json` diffs in git, like `packages.lock.json`. The file is deterministic (sorted, no timestamp), so `update` on an unchanged graph changes nothing.
- **No runtime dependencies.** The tool uses only the .NET 8 SDK/runtime and the BCL, with no third-party NuGet packages.
- **No license verdicts.** LicenseLock reports what changed and its category. Whether a change is acceptable is your (and your lawyer's) call; `licenselock update` is how you record that decision.

## Limitations

Stated plainly, so you can judge fit:

- **What it reads.** The restore graph (`obj/project.assets.json`) of every project, which already includes central package management (`Directory.Packages.props`), `PackageReference` items from `Directory.Build.props` or `.targets`, and every target framework of a multi-targeted project such as .NET MAUI. Legacy `packages.config` projects are read from the `packages` folder or global cache. Not read: Paket, and MSBuild properties that need evaluation (only literal `BaseIntermediateOutputPath` values are followed).
- **It reads what restore downloaded.** Run `dotnet restore` first. Packages missing from the local cache are recorded as `unknown`, never guessed.
- **It trusts the nuspec.** If a package declares the wrong license, or a license change is only in a README or website, LicenseLock cannot see it. The documented-changes list covers a few well-known cases and is not exhaustive.
- **One version per package.** If projects in a solution resolve different versions of the same package, the highest version is recorded.
- **Classification is a heuristic.** An `A OR B` expression takes the stricter side. Unrecognized SPDX ids are `unknown` and fail on a change. It is not legal advice.
- **No policy file, no vulnerability data.** There is no allow or deny list; the baseline and the exceptions file are the policy. Use a dedicated tool for vulnerabilities.
- **The SBOM lists components only.** No dependency relationships, hashes or supplier data.

## Roadmap

- An allow/deny license policy, if there is demand.
- Dependency relationships in the SBOM.
- More documented transitions, each with a source link (PRs welcome).

## Contributing

Issues and PRs welcome, especially documented license transitions for `known-cases.json` (please include a source link). Build and test:

```bash
dotnet build          # warnings are errors (analyzers on)
dotnet test
dotnet test --collect:"XPlat Code Coverage"
```

Current test suite: 90 tests, 95% line and 84% branch coverage (coverlet, measured locally). See [CONTRIBUTING.md](CONTRIBUTING.md), [CHANGELOG.md](CHANGELOG.md) and [SECURITY.md](SECURITY.md).

## License

[MIT](LICENSE). And yes, LicenseLock watches its own dependencies in CI.

