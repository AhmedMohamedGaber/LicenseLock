using System.Text.Json;
using System.Text.Json.Serialization;

namespace LicenseLock.Core;

/// <summary>Renders a diff as console text, Markdown (for PR comments) or JSON.</summary>
public static class Report
{
    public const string MarkdownMarker = "<!-- licenselock-report -->";

    public static void WriteConsole(TextWriter writer, IReadOnlyList<PackageChange> changes)
    {
        var actionable = changes.Where(c => c.Kind is ChangeKind.Added or ChangeKind.Removed
            or ChangeKind.VersionChanged or ChangeKind.LicenseChanged).ToList();

        if (actionable.Count == 0)
        {
            writer.WriteLine("No package or license changes. The lock file matches the restore graph.");
            return;
        }

        foreach (var change in actionable)
        {
            var tag = change.Severity switch
            {
                Severity.Fail => "FAIL",
                Severity.Warning => "WARN",
                _ => "info"
            };

            var line = change.Kind switch
            {
                ChangeKind.Added =>
                    $"[{tag}] + {change.Id} {change.NewVersion} ({Describe(change.NewLicense)})",
                ChangeKind.Removed =>
                    $"[{tag}] - {change.Id} {change.OldVersion}",
                ChangeKind.VersionChanged =>
                    $"[{tag}] ~ {change.Id} {change.OldVersion} -> {change.NewVersion} (license unchanged: {Describe(change.NewLicense)})",
                _ =>
                    $"[{tag}] ! {change.Id} {change.OldVersion} -> {change.NewVersion}: {Describe(change.OldLicense)} -> {Describe(change.NewLicense)}"
            };
            writer.WriteLine(line);
            if (change.Note is not null)
                writer.WriteLine($"       {change.Note}");
        }

        writer.WriteLine();
        writer.WriteLine(SummaryLine(changes));
    }

    public static string SummaryLine(IReadOnlyList<PackageChange> changes)
    {
        var failures = changes.Count(c => c.Severity == Severity.Fail);
        var warnings = changes.Count(c => c.Severity == Severity.Warning);
        var licenseChanges = changes.Count(c => c.Kind == ChangeKind.LicenseChanged);
        var versionChanges = changes.Count(c => c.Kind == ChangeKind.VersionChanged);
        var added = changes.Count(c => c.Kind == ChangeKind.Added);
        var removed = changes.Count(c => c.Kind == ChangeKind.Removed);
        return $"{licenseChanges} license change(s), {versionChanges} version change(s), " +
               $"{added} added, {removed} removed; {failures} failing, {warnings} warning(s).";
    }

    public static string Describe(LicenseInfo? license) => license?.Display ?? "unknown";

    public static string CategoryOf(LicenseInfo? license) =>
        license is null
            ? "unknown"
            : LicenseClassifier.Categorize(license).ToString().ToLowerInvariant();

    public static string ToMarkdown(IReadOnlyList<PackageChange> changes)
    {
        var failures = changes.Count(c => c.Severity == Severity.Fail);
        var warnings = changes.Count(c => c.Severity == Severity.Warning);
        var writer = new StringWriter();

        writer.WriteLine(MarkdownMarker);
        writer.WriteLine("## LicenseLock report");
        writer.WriteLine();

        if (changes.Count == 0)
        {
            writer.WriteLine("No package or license changes. The lock file matches the restore graph.");
        }
        else
        {
            writer.WriteLine(failures > 0
                ? $"**{failures} license change(s) need review before this pull request merges.**"
                : "**No failing license changes.**");
            if (warnings > 0)
                writer.WriteLine($"{warnings} change(s) flagged as warnings.");
            writer.WriteLine();

            writer.WriteLine("| Package | Change | License | Severity |");
            writer.WriteLine("| --- | --- | --- | --- |");
            foreach (var change in changes)
            {
                var severity = change.Severity switch
                {
                    Severity.Fail => ":x: fail",
                    Severity.Warning => ":warning: warning",
                    _ => "info"
                };
                var what = change.Kind switch
                {
                    ChangeKind.Added => $"added {change.NewVersion}",
                    ChangeKind.Removed => $"removed {change.OldVersion}",
                    _ => $"{change.OldVersion} → {change.NewVersion}"
                };
                var license = change.Kind switch
                {
                    ChangeKind.Added => Describe(change.NewLicense),
                    ChangeKind.Removed => Describe(change.OldLicense),
                    _ => $"{Describe(change.OldLicense)} → {Describe(change.NewLicense)}"
                };
                writer.WriteLine($"| {change.Id} | {what} | {license} | {severity} |");
            }

            var noted = changes.Where(c => c.Note is not null).ToList();
            if (noted.Count > 0)
            {
                writer.WriteLine();
                foreach (var change in noted)
                    writer.WriteLine($"- **{change.Id}**: {change.Note}");
            }
        }

        writer.WriteLine();
        writer.WriteLine("---");
        writer.WriteLine("Generated by [LicenseLock](https://github.com/AhmedMohamedGaber/LicenseLock). " +
                         "Run `licenselock update` and commit `licenses.lock.json` to accept these changes.");
        return writer.ToString();
    }

    public static string ToJson(IReadOnlyList<PackageChange> changes)
    {
        var payload = new
        {
            generatedAtUtc = DateTimeOffset.UtcNow.ToString("O"),
            summary = new
            {
                licenseChanges = changes.Count(c => c.Kind == ChangeKind.LicenseChanged),
                versionChanges = changes.Count(c => c.Kind == ChangeKind.VersionChanged),
                added = changes.Count(c => c.Kind == ChangeKind.Added),
                removed = changes.Count(c => c.Kind == ChangeKind.Removed),
                failures = changes.Count(c => c.Severity == Severity.Fail),
                warnings = changes.Count(c => c.Severity == Severity.Warning)
            },
            changes = changes.Select(c => new
            {
                kind = c.Kind.ToString(),
                severity = c.Severity.ToString(),
                id = c.Id,
                oldVersion = c.OldVersion,
                newVersion = c.NewVersion,
                oldLicense = c.OldLicense is null ? null : c.OldLicense.Display,
                newLicense = c.NewLicense is null ? null : c.NewLicense.Display,
                oldCategory = c.OldLicense is null ? null : CategoryOf(c.OldLicense),
                newCategory = c.NewLicense is null ? null : CategoryOf(c.NewLicense),
                note = c.Note
            })
        };

        return JsonSerializer.Serialize(payload, new JsonSerializerOptions
        {
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        });
    }
}
