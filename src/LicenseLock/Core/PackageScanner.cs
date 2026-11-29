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
    private static readonly string[] ProjectExtensions = [".csproj", ".fsproj", ".vbproj"];

    /// <summary>
    /// Resolves what to scan. <paramref name="path"/> can be a directory, a
    /// project file (.csproj, .fsproj, .vbproj), a solution (.sln, .slnx) or a
    /// project.assets.json file itself.
    /// </summary>
    public static ScanSources FindSources(string path)
    {
        if (File.Exists(path))
        {
            var full = Path.GetFullPath(path);
            var ext = Path.GetExtension(full).ToLowerInvariant();
            if (ext == ".json")
                return new ScanSources([full], []);
            if (ProjectExtensions.Contains(ext))
                return ForProjects([full]);
            if (ext is ".sln" or ".slnx")
                return ForProjects(ProjectLocator.ReadSolutionProjects(full));
            if (string.Equals(Path.GetFileName(full), "packages.config", StringComparison.OrdinalIgnoreCase))
                return new ScanSources([], [full]);
            throw new ScanException(
                $"Unsupported file '{path}'. Pass a directory, a project (.csproj, .fsproj, .vbproj), " +
                "a solution (.sln, .slnx) or a project.assets.json file.");
        }

        if (!Directory.Exists(path))
            throw new ScanException($"Path '{path}' does not exist.");

        var root = Path.GetFullPath(path);
        var sep = Path.DirectorySeparatorChar;
        var bin = $"{sep}bin{sep}";
        var assets = Directory
            .EnumerateFiles(root, "project.assets.json", SearchOption.AllDirectories)
            .Where(f => !f.Contains(bin, StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var configs = Directory
            .EnumerateFiles(root, "packages.config", SearchOption.AllDirectories)
            .Where(f => !f.Contains(bin, StringComparison.OrdinalIgnoreCase) &&
                        !f.Contains($"{sep}obj{sep}", StringComparison.OrdinalIgnoreCase) &&
                        !f.Contains($"{sep}node_modules{sep}", StringComparison.OrdinalIgnoreCase))
            .Where(f => !HasSiblingAssets(f, assets))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new ScanSources(assets, configs);
    }

    private static bool HasSiblingAssets(string packagesConfig, List<string> assets)
    {
        // A project that restored with PackageReference does not use packages.config.
        var dir = Path.GetDirectoryName(packagesConfig)!;
        var expected = Path.Combine(dir, "obj", "project.assets.json");
        return assets.Contains(expected, StringComparer.OrdinalIgnoreCase);
    }

    private static ScanSources ForProjects(IEnumerable<string> projects)
    {
        var assets = new List<string>();
        var configs = new List<string>();
        var missing = new List<string>();
        foreach (var project in projects.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var dir = Path.GetDirectoryName(project)!;
            var found = ProjectLocator.FindAssetsFile(project);
            if (found is not null)
            {
                assets.Add(found);
                continue;
            }
            var config = Path.Combine(dir, "packages.config");
            if (File.Exists(config))
                configs.Add(config);
            else
                missing.Add(project);
        }

        if (assets.Count == 0 && configs.Count == 0 && missing.Count > 0)
            throw new ScanException(
                $"No project.assets.json found for '{missing[0]}'. Run 'dotnet restore' first.");

        return new ScanSources(assets, configs);
    }

    public static IReadOnlyList<string> FindAssetsFiles(string path) => FindSources(path).AssetsFiles;

    /// <summary>
    /// Scans every restore graph (project.assets.json) and packages.config project
    /// under <paramref name="path"/> and merges the result.
    /// </summary>
    public static IReadOnlyList<ResolvedPackage> Scan(string path)
    {
        var sources = FindSources(path);
        if (sources.AssetsFiles.Count == 0 && sources.PackagesConfigs.Count == 0)
            throw new ScanException(
                $"No project.assets.json or packages.config found under '{Path.GetFullPath(path)}'. Run 'dotnet restore' first.");

        var packages = new Dictionary<string, ResolvedPackage>(StringComparer.OrdinalIgnoreCase);
        void Add(ResolvedPackage package)
        {
            // The same package can resolve to different versions in different projects.
            // Keep the highest version so the result does not depend on file order.
            if (packages.TryGetValue(package.Id, out var existing) && !IsNewer(package, existing))
                return;
            packages[package.Id] = package;
        }

        foreach (var file in sources.AssetsFiles)
        foreach (var package in ReadAssetsFile(file))
            Add(package);

        foreach (var file in sources.PackagesConfigs)
        foreach (var package in ReadPackagesConfig(file))
            Add(package);

        return packages.Values
            .OrderBy(p => p.Id, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Reads a legacy packages.config. These projects have no restore graph, so the
    /// license comes from the solution-level packages folder or the global cache.
    /// </summary>
    private static IEnumerable<ResolvedPackage> ReadPackagesConfig(string configPath)
    {
        XDocument doc;
        try
        {
            doc = XDocument.Load(configPath);
        }
        catch (System.Xml.XmlException ex)
        {
            throw new ScanException($"Could not parse '{configPath}': {ex.Message}");
        }

        var folders = ProjectLocator.PackageFoldersFor(configPath);
        foreach (var element in doc.Descendants().Where(e => e.Name.LocalName == "package"))
        {
            var id = element.Attribute("id")?.Value;
            var version = element.Attribute("version")?.Value;
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(version))
                continue;

            yield return new ResolvedPackage(id, version, ResolveLegacyLicense(folders, id, version));
        }
    }

    private static LicenseInfo ResolveLegacyLicense(IReadOnlyList<string> folders, string id, string version)
    {
        var lower = id.ToLowerInvariant();
        foreach (var folder in folders)
        {
            var candidates = new[]
            {
                // Global cache layout: <folder>/id/version/id.nuspec
                Path.Combine(folder, lower, version, lower + ".nuspec"),
                // packages.config layout: <folder>/Id.Version/Id.Version.nuspec or Id.nuspec
                Path.Combine(folder, $"{id}.{version}", $"{id}.{version}.nuspec"),
                Path.Combine(folder, $"{id}.{version}", $"{id}.nuspec"),
            };
            foreach (var candidate in candidates)
            {
                if (!File.Exists(candidate))
                    continue;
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

        return LicenseInfo.Unknown;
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
        List<string> packageFolders, string? relativePath, string id)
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
