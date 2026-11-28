using System.Text.Json;

namespace LicenseLock.Tests;

/// <summary>
/// Builds a throwaway directory that looks like a restored project:
/// a fake global package cache with nuspec files and an obj/project.assets.json
/// pointing at it.
/// </summary>
public sealed class FakeProject : IDisposable
{
    public sealed record PackageSpec(
        string Id,
        string Version,
        string? LicenseExpression = null,
        string? LicenseFile = null,
        string? LicenseUrl = null);

    private readonly List<PackageSpec> _packages = new();

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public string Root { get; } = Path.Combine(
        Path.GetTempPath(), "licenselock-tests", Guid.NewGuid().ToString("N"));

    public string CacheDir => Path.Combine(Root, "cache");
    public string ProjectDir => Path.Combine(Root, "src", "App");
    public string AssetsPath => Path.Combine(ProjectDir, "obj", "project.assets.json");
    public string LockPath => Path.Combine(Root, "licenses.lock.json");

    public FakeProject AddPackage(
        string id, string version,
        string? licenseExpression = null, string? licenseFile = null, string? licenseUrl = null)
    {
        _packages.Add(new PackageSpec(id, version, licenseExpression, licenseFile, licenseUrl));
        WriteNuspec(id, version, licenseExpression, licenseFile, licenseUrl);
        WriteAssetsFile();
        return this;
    }

    public FakeProject RemovePackage(string id)
    {
        var removed = _packages.First(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
        _packages.Remove(removed);
        WriteAssetsFile();
        return this;
    }

    private void WriteNuspec(string id, string version, string? expression, string? file, string? url)
    {
        var dir = Path.Combine(CacheDir, id.ToLowerInvariant(), version);
        Directory.CreateDirectory(dir);

        var licenseElement = expression is not null
            ? $"<license type=\"expression\">{expression}</license>"
            : file is not null
                ? $"<license type=\"file\">{file}</license>"
                : "";
        var urlElement = url is not null ? $"<licenseUrl>{url}</licenseUrl>" : "";

        File.WriteAllText(Path.Combine(dir, id.ToLowerInvariant() + ".nuspec"), $"""
            <?xml version="1.0" encoding="utf-8"?>
            <package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd">
              <metadata>
                <id>{id}</id>
                <version>{version}</version>
                <description>test fixture</description>
                {licenseElement}
                {urlElement}
              </metadata>
            </package>
            """);
    }

    private void WriteAssetsFile()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(AssetsPath)!);

        var libraries = _packages.ToDictionary(
            p => $"{p.Id}/{p.Version}",
            p => (object)new
            {
                sha512 = "",
                type = "package",
                path = $"{p.Id.ToLowerInvariant()}/{p.Version}",
                files = Array.Empty<string>()
            });

        var payload = new
        {
            version = 3,
            targets = new { },
            libraries,
            packageFolders = new Dictionary<string, object>
            {
                [CacheDir.EndsWith(Path.DirectorySeparatorChar) ? CacheDir : CacheDir + Path.DirectorySeparatorChar] = new { }
            },
            project = new { }
        };

        File.WriteAllText(AssetsPath, JsonSerializer.Serialize(payload, JsonOptions));
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Root))
                Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
            // best effort cleanup in tests
        }
    }
}
