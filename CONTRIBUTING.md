# Contributing to LicenseLock

Thanks for helping. Small, focused pull requests are easiest to review.

## Setup

You need the .NET 8 SDK.

```bash
git clone https://github.com/AhmedMohamedGaber/LicenseLock
cd LicenseLock
dotnet build
dotnet test
```

The build treats warnings as errors and runs the .NET analyzers, so a clean build is part of the review. `.editorconfig` holds the style rules.

## Layout

- `src/LicenseLock/Core` holds the logic: scanning, classification, diffing, reports, lock file.
- `src/LicenseLock/Cli` holds argument parsing and the commands.
- `src/LicenseLock/known-cases.json` holds documented relicensing events.
- `tests/LicenseLock.Tests` holds the tests. `FakeProject` builds a fake restore graph and NuGet cache so tests never touch the network.

## Adding a documented license change

Add an entry to `known-cases.json` with the package id, the first affected version (`minVersion`), a category, the new license, a one-line note, and a **source link to the vendor or project announcement**. Entries without a verifiable source will not be merged. Add a test case in `KnownCasesTests`.

## Pull requests

- Add or update tests for behavior changes.
- Update `CHANGELOG.md` under Unreleased.
- Keep claims in the README accurate. If you cannot verify a statement about another tool, leave it out.

## Reporting bugs

Use the issue templates. For security problems, follow [SECURITY.md](SECURITY.md) instead of opening a public issue.
