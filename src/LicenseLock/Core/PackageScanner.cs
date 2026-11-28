using System.Text.Json;
using System.Xml.Linq;

namespace LicenseLock.Core;

/// <summary>
/// Reads the restore graph (project.assets.json) and resolves each package's
/// license from the nuspec in the local NuGet package cache. Fully offline:
/// it only reads what restore already downloaded.
/// </summary>
internal static class PackageScanner
{
    public static IReadOnlyList<string> FindAssetsFiles(string path)
    {
        if (File.Exists(path))
            return [Path.GetFullPath(path)];

        if (!Directory.Exists(path))
            throw new ScanException($"Path '{path}' does not exist.");

        var root = Path.GetFullPath(path);
        var bin = $"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}";
        return Directory
            .EnumerateFiles(root, "project.assets.json", SearchOption.AllDirectories)
            .Where(f => !f.Contains(bin, StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Scans every project.assets.json under <paramref name="path"/> and merges the result.</summary>
    public static IReadOnlyList<ResolvedPackage> Scan(string path)
    {
        var files = FindAssetsFiles(path);
        if (files.Count == 0)
            throw new ScanException(
                $"No project.assets.json found under '{Path.GetFullPath(path)}'. Run 'dotnet restore' first.");

        var packages = new Dictionary<string, ResolvedPackage>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files)
        foreach (var package in ReadAssetsFile(file))
        {
            // The same package can resolve to different versions in different projects.
            // Keep the highest version so the result does not depend on file order.
            if (packages.TryGetValue(package.Id, out var existing) && !IsNewer(package, existing))
                continue;
            packages[package.Id] = package;
        }

        return packages.Values
            .OrderBy(p => p.Id, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static bool IsNewer(ResolvedPackage candidate, ResolvedPackage existing)
    {
        if (SemanticVersion.TryParse(candidate.Version, out var a) &&
            SemanticVersion.TryParse(existing.Version, out var b))
            return a > b;
        return false;
    }

    private static IEnumerable<ResolvedPackage> ReadAssetsFile(string assetsPath)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(File.ReadAllText(assetsPath));
        }
        catch (JsonException ex)
        {
            throw new ScanException($"Could not parse '{assetsPath}': {ex.Message}");
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (!root.TryGetProperty("libraries", out var libraries))
                yield break;

            var packageFolders = new List<string>();
            if (root.TryGetProperty("packageFolders", out var folders))
                foreach (var folder in folders.EnumerateObject())
                    packageFolders.Add(folder.Name);

            foreach (var entry in libraries.EnumerateObject())
            {
                // Keys look like "MediatR/12.4.1".
                var slash = entry.Name.LastIndexOf('/');
                if (slash <= 0 || slash == entry.Name.Length - 1)
                    continue;

                if (entry.Value.TryGetProperty("type", out var type) &&
                    !string.Equals(type.GetString(), "package", StringComparison.OrdinalIgnoreCase))
                    continue;

                var id = entry.Name[..slash];
                var version = entry.Name[(slash + 1)..];
                var relativePath = entry.Value.TryGetProperty("path", out var p)
                    ? p.GetString()
                    : null;

                var license = ResolveLicense(packageFolders, relativePath, id);
                yield return new ResolvedPackage(id, version, license);
            }
        }
    }

    private static LicenseInfo ResolveLicense(
        IReadOnlyList<string> packageFolders, string? relativePath, string id)
    {
        if (relativePath is null || packageFolders.Count == 0)
            return LicenseInfo.Unknown;

        var nuspecName = id.ToLowerInvariant() + ".nuspec";
        foreach (var folder in packageFolders)
        {
            var candidate = Path.Combine(folder, relativePath.Replace('/', Path.DirectorySeparatorChar), nuspecName);
            if (File.Exists(candidate))
            {
                try
                {
                    return ReadNuspecLicense(candidate);
                }
                catch (Exception ex) when (ex is IOException or System.Xml.XmlException)
                {
                    throw new ScanException($"Could not read nuspec '{candidate}': {ex.Message}");
                }
            }
        }

        // Package not in the local cache: the consuming project was probably not restored here.
        return LicenseInfo.Unknown;
    }

    internal static LicenseInfo ReadNuspecLicense(string nuspecPath)
    {
        var doc = XDocument.Load(nuspecPath);
        var metadata = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "metadata");
        if (metadata is null)
            return LicenseInfo.Unknown;

        var license = metadata.Elements().FirstOrDefault(e => e.Name.LocalName == "license");
        if (license is not null)
        {
            var type = license.Attribute("type")?.Value;
            if (string.Equals(type, "expression", StringComparison.OrdinalIgnoreCase))
            {
                var expression = license.Value.Trim();
                return expression.Length == 0
                    ? LicenseInfo.Unknown
                    : new LicenseInfo(LicenseKind.Spdx, expression);
            }
            if (string.Equals(type, "file", StringComparison.OrdinalIgnoreCase))
                return new LicenseInfo(LicenseKind.File, license.Value.Trim());
        }

        var url = metadata.Elements().FirstOrDefault(e => e.Name.LocalName == "licenseUrl")?.Value.Trim();
        return string.IsNullOrEmpty(url)
            ? LicenseInfo.Unknown
            : new LicenseInfo(LicenseKind.Url, url);
    }
}
