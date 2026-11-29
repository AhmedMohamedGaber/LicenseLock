using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace LicenseLock.Core;

/// <summary>Finds restore output and package folders for project and solution files.</summary>
internal static partial class ProjectLocator
{
    private static readonly string[] ProjectExtensions = [".csproj", ".fsproj", ".vbproj"];
    private static readonly string[] PathProperties = ["MSBuildProjectExtensionsPath", "BaseIntermediateOutputPath"];
    private static readonly string[] BuildFiles = ["Directory.Build.props", "Directory.Build.targets"];

    /// <summary>
    /// Returns the project.assets.json of a project, or null when it was not restored.
    /// Honors a literal MSBuildProjectExtensionsPath or BaseIntermediateOutputPath set in the
    /// project, Directory.Build.props or Directory.Build.targets; falls back to obj/.
    /// </summary>
    public static string? FindAssetsFile(string projectFile)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(projectFile))!;
        var candidates = new List<string>();
        foreach (var name in PathProperties)
        {
            var value = ReadLiteralProperty(projectFile, name) ?? ReadBuildPropsProperty(dir, name);
            if (value is not null)
                candidates.Add(Path.GetFullPath(Path.Combine(dir, value.Replace('\\', Path.DirectorySeparatorChar), "project.assets.json")));
        }
        candidates.Add(Path.Combine(dir, "obj", "project.assets.json"));
        return candidates.FirstOrDefault(File.Exists);
    }

    private static string? ReadBuildPropsProperty(string startDir, string name)
    {
        // Directory.Build.props/targets apply to every project below them.
        for (var current = new DirectoryInfo(startDir); current is not null; current = current.Parent)
        {
            foreach (var file in BuildFiles)
            {
                var path = Path.Combine(current.FullName, file);
                if (!File.Exists(path))
                    continue;
                var value = ReadLiteralProperty(path, name);
                if (value is not null)
                    return value;
            }
        }
        return null;
    }

    private static string? ReadLiteralProperty(string file, string name)
    {
        try
        {
            var doc = XDocument.Load(file);
            var value = doc.Descendants().LastOrDefault(e => e.Name.LocalName == name)?.Value.Trim();
            // Skip values that need MSBuild evaluation.
            return string.IsNullOrEmpty(value) || value.Contains("$(") ? null : value;
        }
        catch (Exception ex) when (ex is System.Xml.XmlException or IOException)
        {
            return null;
        }
    }

    /// <summary>Project paths listed in a .sln or .slnx file that exist on disk.</summary>
    public static IReadOnlyList<string> ReadSolutionProjects(string solutionFile)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(solutionFile))!;
        var relative = new List<string>();
        try
        {
            if (string.Equals(Path.GetExtension(solutionFile), ".slnx", StringComparison.OrdinalIgnoreCase))
            {
                relative.AddRange(XDocument.Load(solutionFile).Descendants()
                    .Where(e => e.Name.LocalName == "Project")
                    .Select(e => e.Attribute("Path")?.Value)
                    .OfType<string>());
            }
            else
            {
                foreach (Match m in SolutionProjectLine().Matches(File.ReadAllText(solutionFile)))
                    relative.Add(m.Groups[1].Value);
            }
        }
        catch (Exception ex) when (ex is System.Xml.XmlException or IOException)
        {
            throw new ScanException($"Could not read solution '{solutionFile}': {ex.Message}");
        }

        return relative
            .Select(r => Path.GetFullPath(Path.Combine(dir, r.Replace('\\', Path.DirectorySeparatorChar))))
            .Where(p => File.Exists(p) && ProjectExtensions.Contains(Path.GetExtension(p), StringComparer.OrdinalIgnoreCase))
            .ToList();
    }

    [GeneratedRegex("^Project\\(\"[^\"]*\"\\)\\s*=\\s*\"[^\"]*\"\\s*,\\s*\"([^\"]+)\"", RegexOptions.Multiline)]
    private static partial Regex SolutionProjectLine();

    /// <summary>
    /// Folders that can hold a legacy package: a packages folder next to or above the
    /// config, NUGET_PACKAGES, then the default global cache.
    /// </summary>
    public static IReadOnlyList<string> PackageFoldersFor(string packagesConfig)
    {
        var folders = new List<string>();
        for (var d = new DirectoryInfo(Path.GetDirectoryName(Path.GetFullPath(packagesConfig))!); d is not null; d = d.Parent)
        {
            var candidate = Path.Combine(d.FullName, "packages");
            if (Directory.Exists(candidate))
                folders.Add(candidate);
        }

        var env = Environment.GetEnvironmentVariable("NUGET_PACKAGES");
        if (!string.IsNullOrWhiteSpace(env))
            folders.Add(env);

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(home))
            folders.Add(Path.Combine(home, ".nuget", "packages"));

        return folders;
    }
}
