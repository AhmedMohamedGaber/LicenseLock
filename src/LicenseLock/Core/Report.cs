using System.Text.Json;
using System.Text.Json.Serialization;

namespace LicenseLock.Core;

/// <summary>Renders a diff as console text, Markdown (for PR comments) or JSON.</summary>
internal static class Report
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
            var tag = change.AcceptedReason is not null
                ? "ACCEPTED"
                : change.Severity switch
                {
                    Severity.Fail => "FAIL",
                    Severity.Warning => "WARN",
                    _ => "info"
                };

            var line = $"[{tag}] {Headline(change)}";
            writer.WriteLine(line);
            if (change.Note is not null)
                writer.WriteLine($"       {change.Note}");
        }

        writer.WriteLine();
        writer.WriteLine(SummaryLine(changes));
    }

    /// <summary>One-line description of a change without its severity tag, e.g. <c>! MediatR 12.4.1 -> 13.0.0: MIT -> custom</c>.</summary>
    internal static string Headline(PackageChange change) => change.Kind switch
    {
        ChangeKind.Added =>
            $"+ {change.Id} {change.NewVersion} ({Describe(change.NewLicense)})",
        ChangeKind.Removed =>
            $"- {change.Id} {change.OldVersion}",
        ChangeKind.VersionChanged =>
            $"~ {change.Id} {change.OldVersion} -> {change.NewVersion} (license unchanged: {Describe(change.NewLicense)})",
        _ =>
            $"! {change.Id} {change.OldVersion} -> {change.NewVersion}: {Describe(change.OldLicense)} -> {Describe(change.NewLicense)}"
    };

    public static string SummaryLine(IReadOnlyList<PackageChange> changes)
    {
        var failures = changes.Count(c => c.Severity == Severity.Fail);
        var warnings = changes.Count(c => c.Severity == Severity.Warning);
        var licenseChanges = changes.Count(c => c.Kind == ChangeKind.LicenseChanged);
        var versionChanges = changes.Count(c => c.Kind == ChangeKind.VersionChanged);
        var added = changes.Count(c => c.Kind == ChangeKind.Added);
        var removed = changes.Count(c => c.Kind == ChangeKind.Removed);
        var accepted = changes.Count(c => c.AcceptedReason is not null);
        var summary = $"{licenseChanges} license change(s), {versionChanges} version change(s), " +
                      $"{added} added, {removed} removed; {failures} failing, {warnings} warning(s)";
        return accepted > 0 ? $"{summary}, {accepted} accepted by exception." : summary + ".";
    }

    /// <summary>Renders the full license inventory as JSON.</summary>
    internal static string InventoryToJson(IReadOnlyList<ResolvedPackage> packages) =>
        JsonSerializer.Serialize(
            packages.Select(p => new
            {
                id = p.Id,
                version = p.Version,
                license = p.License.Display,
                category = CategoryOf(p.License)
            }),
            JsonOptions);

    /// <summary>Renders the full license inventory as a Markdown table.</summary>
    internal static string InventoryToMarkdown(IReadOnlyList<ResolvedPackage> packages)
    {
        var writer = new StringWriter();
        writer.WriteLine("| Package | Version | License | Category |");
        writer.WriteLine("| --- | --- | --- | --- |");
        foreach (var p in packages)
            writer.WriteLine($"| {Cell(p.Id)} | {Cell(p.Version)} | {Cell(p.License.Display)} | {CategoryOf(p.License)} |");
        return writer.ToString();
    }

    /// <summary>Renders the full license inventory as aligned console text.</summary>
    internal static void WriteInventory(TextWriter writer, IReadOnlyList<ResolvedPackage> packages)
    {
        var width = packages.Count == 0 ? 0 : packages.Max(p => p.Id.Length + p.Version.Length + 1);
        foreach (var p in packages)
        {
            var name = $"{p.Id} {p.Version}".PadRight(width);
            writer.WriteLine($"{name}  {p.License.Display} ({CategoryOf(p.License)})");
        }
        writer.WriteLine();
        writer.WriteLine($"{packages.Count} package(s).");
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
                var severity = change.AcceptedReason is not null
                    ? ":white_check_mark: accepted"
                    : change.Severity switch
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
                writer.WriteLine($"| {Cell(change.Id)} | {Cell(what)} | {Cell(license)} | {severity} |");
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
                note = c.Note,
                acceptedReason = c.AcceptedReason
            })
        };

        return JsonSerializer.Serialize(payload, JsonOptions);
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>Escapes characters that would break a Markdown table cell.</summary>
    internal static string Cell(string value) =>
        value.Replace("|", "\\|", StringComparison.Ordinal).Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);
}
