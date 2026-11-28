namespace LicenseLock.Core;

/// <summary>How a package declares its license in its nuspec.</summary>
internal enum LicenseKind
{
    /// <summary>An SPDX license expression, e.g. MIT or (MIT OR Apache-2.0).</summary>
    Spdx,
    /// <summary>An embedded license file shipped inside the package.</summary>
    File,
    /// <summary>A legacy licenseUrl pointing at custom license text.</summary>
    Url,
    /// <summary>The package declares no license at all.</summary>
    Unknown
}

/// <summary>Risk category a declared license falls into.</summary>
internal enum LicenseCategory
{
    Permissive,
    WeakCopyleft,
    StrongCopyleft,
    Commercial,
    Custom,
    Unknown
}

internal enum ChangeKind
{
    Added,
    Removed,
    VersionChanged,
    LicenseChanged
}

internal enum Severity
{
    Info = 0,
    Warning = 1,
    Fail = 2
}

/// <summary>A license as declared by one package version.</summary>
internal sealed record LicenseInfo(LicenseKind Kind, string Value)
{
    public static readonly LicenseInfo Unknown = new(LicenseKind.Unknown, "");

    public string Display => Kind switch
    {
        LicenseKind.Spdx => Value,
        LicenseKind.File => $"embedded license file ({Value})",
        LicenseKind.Url => $"license URL ({Value})",
        _ => "no license declared"
    };

    /// <summary>Two licenses count as changed only when their fingerprints differ.</summary>
    public string Fingerprint =>
        Kind == LicenseKind.Unknown ? "unknown" : $"{Kind}:{Value.Trim()}";
}

/// <summary>One package resolved from the restore graph, with its license.</summary>
internal sealed record ResolvedPackage(string Id, string Version, LicenseInfo License);

/// <summary>One difference between the lock file and the current restore graph.</summary>
/// <param name="Kind">What kind of change this is.</param>
/// <param name="Severity">How serious the change is.</param>
/// <param name="Id">Package id.</param>
/// <param name="OldVersion">Version in the lock file, or <see langword="null"/> for an added package.</param>
/// <param name="NewVersion">Version in the restore graph, or <see langword="null"/> for a removed package.</param>
/// <param name="OldLicense">License recorded in the lock file, if any.</param>
/// <param name="NewLicense">License in the restore graph, if any.</param>
/// <param name="Note">Extra context such as a documented relicensing or an exception note.</param>
/// <param name="AcceptedReason">Set when an entry in the exceptions file accepted this change; the severity is then <see cref="Severity.Info"/>.</param>
internal sealed record PackageChange(
    ChangeKind Kind,
    Severity Severity,
    string Id,
    string? OldVersion,
    string? NewVersion,
    LicenseInfo? OldLicense,
    LicenseInfo? NewLicense,
    string? Note,
    string? AcceptedReason = null);

/// <summary>Raised when the restore graph cannot be read.</summary>
internal sealed class ScanException : Exception
{
    public ScanException(string message) : base(message) { }
}
