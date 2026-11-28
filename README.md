# LicenseLock

**Catch NuGet license changes before they merge.**

LicenseLock records the license of every package in your restore graph, direct and transitive, in a committed `licenses.lock.json` file. From then on, `licenselock check` fails your CI the moment a package update changes its license, so a Dependabot or Renovate PR can never silently relicense your dependencies.

## Why

In the last year, several popular .NET packages changed their license, and some shipped the change as an ordinary minor or patch update:

| Package | Change | How it shipped |
| --- | --- | --- |
| MediatR, AutoMapper | MIT → paid commercial license (Lucky Penny) | major version |
| MassTransit | Apache-2.0 → commercial | major version |
| FluentAssertions | Apache-2.0 → paid for commercial use (Xceed) | major version |
| PDFsharp | MIT → AGPL-3.0 **or** commercial | **minor update (6.2 → 6.5)** |
| TickerQ | open source → commercial | **minor update** |
| Polly | BSD-3 → Open Source Maintainer Fee | minor update |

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
```

Example `check` output after a Dependabot PR bumps a package whose license went commercial:

```
[FAIL] ! Acme.Pdf 6.2.0 -> 6.5.0: MIT -> AGPL-3.0-or-later
[info] ~ Serilog 4.0.2 -> 4.1.0 (license unchanged: Apache-2.0)

1 license change(s), 1 version change(s), 0 added, 0 removed; 1 failing, 0 warning(s).
```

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
      - uses: AhmedMohamedGaber/LicenseLock@v1
```

The action restores nothing and needs no secrets beyond the default `GITHUB_TOKEN`. It runs `check`, posts or updates one comment on the PR with a diff table, and fails the check run when a license change needs review:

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

### Documented recent changes

Some real license changes never touched the nuspec license field. LicenseLock ships a small list of documented transitions (MediatR 13+, AutoMapper 15+, MassTransit 9+, FluentAssertions 8+, PDFsharp 6.5+, TickerQ 10.5+, Polly's maintainer-fee change) and fails the check when an update crosses one, even if the metadata looks identical. The list lives in [`src/LicenseLock/known-cases.json`](src/LicenseLock/known-cases.json) and is covered by tests; PRs adding documented cases are welcome.

## How it compares

| | LicenseLock | nuget-license | PackageGuard |
| --- | --- | --- | --- |
| Model | **diff against a committed baseline** | snapshot scan | allow/deny policy scan |
| Catches "MIT last week → commercial now" | **yes, automatically** | no (needs you to notice) | only if the new license is already on your deny list |
| PR comment with the license diff | **yes, built in** | no | no |
| Needs configuration | no | optional | yes (allow/deny lists) |
| Transitive packages | yes | yes | yes |
| SBOM | no | no | yes |

The tools complement each other: policy scanners answer "is this license allowed?", LicenseLock answers "**did this update change the deal?**".

## CLI reference

```
licenselock init     Record every package license in licenses.lock.json
licenselock check    Diff the restore graph against the lock file
licenselock update   Accept the current licenses into the lock file

-p, --path <dir>     Project, solution or directory to scan (default: current directory)
--lock <file>        Lock file location (default: licenses.lock.json next to --path)
--format <fmt>       check output: console (default), markdown or json
--output <file>      Write markdown/json output to a file instead of stdout
--fail-on <level>    Exit 1 at this severity: fail (default), warning or info
```

Exit codes: `0` no failing changes, `1` changes at or above `--fail-on`, `2` bad arguments, `3` restore graph or lock file problem.

## Design notes

- **Offline.** Licenses come from the nuspecs in your local package cache, exactly what `dotnet restore` downloaded. If a package cannot be resolved it is reported as `unknown`, never guessed.
- **The lock file is the source of truth.** Reviews happen on `licenses.lock.json` diffs in git, like `packages.lock.json`.
- **Zero dependencies.** The tool is a single self-contained binary.
- **No license verdicts.** LicenseLock reports what changed and its category. Whether a change is acceptable is your (and your lawyer's) call; `licenselock update` is how you record that decision.

## Roadmap

- Renovate support note (it already works: the Action comments on any PR)
- `licenselock list` to print the current license inventory
- Baseline policy file (treat specific packages as accepted)
- npm / central package management parity checks

## Contributing

Issues and PRs welcome, especially documented license transitions for `known-cases.json` (please include a source link). Build and test:

```bash
dotnet build
dotnet test
```

## License

[MIT](LICENSE). And yes, LicenseLock watches its own dependencies in CI.
