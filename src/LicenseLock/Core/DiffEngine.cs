namespace LicenseLock.Core;

/// <summary>Diffs the committed lock file against the current restore graph.</summary>
internal static class DiffEngine
{
    public static IReadOnlyList<PackageChange> Compute(
        IReadOnlyList<LockFile.Entry> baseline,
        IReadOnlyList<ResolvedPackage> current)
    {
        var oldById = baseline.ToDictionary(e => e.Id, StringComparer.OrdinalIgnoreCase);
        var newById = current.ToDictionary(p => p.Id, StringComparer.OrdinalIgnoreCase);
        var changes = new List<PackageChange>();

        foreach (var cur in current)
        {
            if (!oldById.TryGetValue(cur.Id, out var old))
            {
                changes.Add(ClassifyAdded(cur));
                continue;
            }

            if (string.Equals(old.Version, cur.Version, StringComparison.OrdinalIgnoreCase))
                continue;

            var oldLicense = old.ToLicenseInfo();
            var known = KnownCases.FindTransition(cur.Id, old.Version, cur.Version);
            if (oldLicense.Fingerprint != cur.License.Fingerprint)
            {
                changes.Add(new PackageChange(
                    ChangeKind.LicenseChanged,
                    ClassifyLicenseChange(oldLicense, cur.License),
                    cur.Id,
                    old.Version,
                    cur.Version,
                    oldLicense,
                    cur.License,
                    known is null ? null : DocumentedNote(known)));
                continue;
            }

            // The license string did not move, but a documented change may sit between the two versions.
            if (known is not null)
            {
                changes.Add(new PackageChange(
                    ChangeKind.LicenseChanged,
                    Severity.Fail,
                    cur.Id,
                    old.Version,
                    cur.Version,
                    oldLicense,
                    new LicenseInfo(LicenseKind.Url, known.License),
                    DocumentedNote(known)));
                continue;
            }

            changes.Add(new PackageChange(
                ChangeKind.VersionChanged,
                Severity.Info,
                cur.Id,
                old.Version,
                cur.Version,
                oldLicense,
                cur.License,
                null));
        }

        foreach (var old in baseline)
        {
            if (!newById.ContainsKey(old.Id))
            {
                changes.Add(new PackageChange(
                    ChangeKind.Removed,
                    Severity.Info,
                    old.Id,
                    old.Version,
                    null,
                    old.ToLicenseInfo(),
                    null,
                    null));
            }
        }

        return changes
            .OrderByDescending(c => c.Severity)
            .ThenBy(c => c.Id, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string DocumentedNote(KnownCase known) =>
        $"{known.Note} (documented change: {known.Source})";

    private static PackageChange ClassifyAdded(ResolvedPackage package)
    {
        // A new dependency can already sit on the changed side of a documented relicensing.
        var known = KnownCases.FindTransition(package.Id, null, package.Version);
        if (known is not null)
        {
            return new PackageChange(
                ChangeKind.Added, Severity.Fail, package.Id, null, package.Version, null,
                new LicenseInfo(LicenseKind.Url, known.License),
                DocumentedNote(known));
        }

        var category = LicenseClassifier.Categorize(package.License);
        var severity = category switch
        {
            LicenseCategory.Permissive => Severity.Info,
            LicenseCategory.Commercial => Severity.Fail,
            _ => Severity.Warning
        };
        var note = category == LicenseCategory.Permissive
            ? null
            : $"New package with a {category.ToString().ToLowerInvariant()} license.";

        return new PackageChange(
            ChangeKind.Added, severity, package.Id, null, package.Version, null, package.License, note);
    }

    /// <summary>Permissive to permissive is informational; anything else fails.</summary>
    private static Severity ClassifyLicenseChange(LicenseInfo oldLicense, LicenseInfo newLicense)
    {
        var from = LicenseClassifier.Categorize(oldLicense);
        var to = LicenseClassifier.Categorize(newLicense);

        if (to == LicenseCategory.Permissive)
            return Severity.Info;
        if (from == LicenseCategory.Permissive && to == LicenseCategory.WeakCopyleft)
            return Severity.Warning;
        return Severity.Fail;
    }
}
