namespace LicenseLock.Core;

/// <summary>How a package declares its license in its nuspec.</summary>
public enum LicenseKind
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
public enum LicenseCategory
{
    Permissive,
    WeakCopyleft,
    StrongCopyleft,
    Commercial,
    Custom,
    Unknown
}

public enum ChangeKind
{
    Added,
    Removed,
    VersionChanged,
    LicenseChanged
}

public enum Severity
{
    Info = 0,
    Warning = 1,
    Fail = 2
}

/// <summary>A license as declared by one package version.</summary>
public sealed record LicenseInfo(LicenseKind Kind, string Value)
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
public sealed record ResolvedPackage(string Id, string Version, LicenseInfo License);

/// <summary>One difference between the lock file and the current restore graph.</summary>
public sealed record PackageChange(
    ChangeKind Kind,
    Severity Severity,
    string Id,
    string? OldVersion,
    string? NewVersion,
    LicenseInfo? OldLicense,
    LicenseInfo? NewLicense,
    string? Note);

/// <summary>Raised when the restore graph cannot be read.</summary>
public sealed class ScanException : Exception
{
    public ScanException(string message) : base(message) { }
}
