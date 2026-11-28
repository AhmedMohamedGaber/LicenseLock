using System.Text.Json;
using System.Text.Json.Serialization;

namespace LicenseLock.Core;

/// <summary>The committed licenses.lock.json file.</summary>
public static class LockFile
{
    public const string DefaultFileName = "licenses.lock.json";
    public const int CurrentVersion = 1;

    public sealed record Entry(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("version")] string Version,
        [property: JsonPropertyName("licenseKind")] string LicenseKind,
        [property: JsonPropertyName("license")] string License)
    {
        public LicenseInfo ToLicenseInfo() =>
            Enum.TryParse<Core.LicenseKind>(LicenseKind, ignoreCase: true, out var kind)
                ? new LicenseInfo(kind, License)
                : LicenseInfo.Unknown;
    }

    public sealed record Data(
        [property: JsonPropertyName("version")] int Version,
        [property: JsonPropertyName("generatedBy")] string GeneratedBy,
        [property: JsonPropertyName("generatedAtUtc")] string GeneratedAtUtc,
        [property: JsonPropertyName("packages")] List<Entry> Packages);

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static string DefaultPathFor(string scanPath)
    {
        var directory = File.Exists(scanPath)
            ? Path.GetDirectoryName(Path.GetFullPath(scanPath))!
            : Path.GetFullPath(scanPath);
        return Path.Combine(directory, DefaultFileName);
    }

    public static void Write(string path, IEnumerable<ResolvedPackage> packages, string toolVersion)
    {
        var data = new Data(
            CurrentVersion,
            $"licenselock/{toolVersion}",
            DateTimeOffset.UtcNow.ToString("O"),
            packages
                .OrderBy(p => p.Id, StringComparer.OrdinalIgnoreCase)
                .Select(p => new Entry(p.Id, p.Version, p.License.Kind.ToString(), p.License.Value))
                .ToList());

        var json = JsonSerializer.Serialize(data, Options);
        File.WriteAllText(path, json + Environment.NewLine);
    }

    public static Data Read(string path)
    {
        if (!File.Exists(path))
            throw new ScanException(
                $"Lock file '{path}' not found. Run 'licenselock init' first.");

        try
        {
            var data = JsonSerializer.Deserialize<Data>(File.ReadAllText(path), Options);
            if (data is null || data.Packages is null)
                throw new ScanException($"Lock file '{path}' is empty or malformed.");
            return data;
        }
        catch (JsonException ex)
        {
            throw new ScanException($"Could not parse lock file '{path}': {ex.Message}");
        }
    }
}
