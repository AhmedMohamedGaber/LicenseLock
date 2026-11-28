namespace LicenseLock.Core;

/// <summary>
/// Minimal NuGet-style semantic version: numeric major.minor.patch plus an
/// optional prerelease label. Enough for threshold comparisons.
/// </summary>
internal readonly struct SemanticVersion : IComparable<SemanticVersion>
{
    public SemanticVersion(int major, int minor, int patch, string prerelease)
    {
        Major = major;
        Minor = minor;
        Patch = patch;
        Prerelease = prerelease;
    }

    public int Major { get; }
    public int Minor { get; }
    public int Patch { get; }

    /// <summary>Empty for a stable release. A stable release sorts after any prerelease.</summary>
    public string Prerelease { get; }

    public static bool TryParse(string? text, out SemanticVersion version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var span = text.Trim();
        var plus = span.IndexOf('+');
        if (plus >= 0)
            span = span[..plus]; // build metadata does not affect precedence

        var dash = span.IndexOf('-');
        var core = dash >= 0 ? span[..dash] : span;
        var prerelease = dash >= 0 ? span[(dash + 1)..] : "";

        var parts = core.Split('.');
        if (parts.Length is < 1 or > 4)
            return false;

        var numbers = new int[3];
        for (var i = 0; i < parts.Length; i++)
        {
            // NuGet normalizes a fourth (revision) segment of 0 away; nonzero revisions are unsupported.
            if (!int.TryParse(parts[i], out var n) || n < 0)
                return false;
            if (i < 3)
                numbers[i] = n;
            else if (n != 0)
                return false;
        }

        version = new SemanticVersion(numbers[0], numbers[1], numbers[2], prerelease);
        return true;
    }

    public int CompareTo(SemanticVersion other)
    {
        var core = Major.CompareTo(other.Major);
        if (core != 0) return core;
        core = Minor.CompareTo(other.Minor);
        if (core != 0) return core;
        core = Patch.CompareTo(other.Patch);
        if (core != 0) return core;
        return ComparePrerelease(Prerelease, other.Prerelease);
    }

    private static int ComparePrerelease(string a, string b)
    {
        if (a.Length == 0 && b.Length == 0) return 0;
        if (a.Length == 0) return 1;  // stable > prerelease
        if (b.Length == 0) return -1;

        var x = a.Split('.');
        var y = b.Split('.');
        for (var i = 0; i < Math.Max(x.Length, y.Length); i++)
        {
            if (i >= x.Length) return -1;
            if (i >= y.Length) return 1;
            var xNum = int.TryParse(x[i], out var xn);
            var yNum = int.TryParse(y[i], out var yn);
            int c;
            if (xNum && yNum) c = xn.CompareTo(yn);
            else if (xNum) c = -1; // numeric identifiers sort before alphanumeric
            else if (yNum) c = 1;
            else c = string.CompareOrdinal(x[i], y[i]);
            if (c != 0) return c;
        }
        return 0;
    }

    public static bool operator <(SemanticVersion a, SemanticVersion b) => a.CompareTo(b) < 0;
    public static bool operator >(SemanticVersion a, SemanticVersion b) => a.CompareTo(b) > 0;
    public static bool operator <=(SemanticVersion a, SemanticVersion b) => a.CompareTo(b) <= 0;
    public static bool operator >=(SemanticVersion a, SemanticVersion b) => a.CompareTo(b) >= 0;

    public override string ToString() =>
        Prerelease.Length == 0 ? $"{Major}.{Minor}.{Patch}" : $"{Major}.{Minor}.{Patch}-{Prerelease}";
}
