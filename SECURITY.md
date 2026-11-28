# Security policy

## Supported versions

Only the latest release receives security fixes.

## Reporting a vulnerability

Please do not open a public issue. Use GitHub's private vulnerability reporting on this repository (Security tab, "Report a vulnerability"). Include the version, a description, and steps to reproduce.

You can expect an acknowledgement within a few days and a fix or a clear answer after triage.

## What LicenseLock touches

LicenseLock reads `project.assets.json` and `.nuspec` files from your local NuGet cache and writes `licenses.lock.json` (and an optional report file). It makes no network calls. The GitHub Action posts a pull request comment using the workflow's `GITHUB_TOKEN`.
