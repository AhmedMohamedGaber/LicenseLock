using LicenseLock.Core;

namespace LicenseLock.Cli;

/// <summary>Command line entry point: init, check, update, list and sbom.</summary>
internal static class App
{
    /// <summary>The tool version, read from the assembly so it always matches the package.</summary>
    public static readonly string Version = ReadVersion();

    private static string ReadVersion()
    {
        var informational = typeof(App).Assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>()
            .FirstOrDefault()?.InformationalVersion;
        var plus = informational?.IndexOf('+', StringComparison.Ordinal) ?? -1;
        return informational is null ? "0.0.0" : plus >= 0 ? informational[..plus] : informational;
    }

    /// <summary>Runs the CLI and returns the process exit code (0 ok, 1 failing changes, 2 bad arguments, 3 scan or file problem).</summary>
    public static int Run(string[] args, TextWriter? stdout = null, TextWriter? stderr = null)
    {
        var outWriter = stdout ?? Console.Out;
        var errWriter = stderr ?? Console.Error;

        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            PrintHelp(outWriter);
            return 0;
        }

        if (args[0] is "-v" or "--version" or "version")
        {
            outWriter.WriteLine($"licenselock {Version}");
            return 0;
        }

        var command = args[0].ToLowerInvariant();
        if (command is not ("init" or "check" or "update" or "list" or "sbom"))
        {
            errWriter.WriteLine($"error: unknown command '{args[0]}'.");
            PrintHelp(errWriter);
            return 2;
        }

        Options options;
        try
        {
            options = Options.Parse(args.Skip(1));
        }
        catch (ScanException ex)
        {
            errWriter.WriteLine($"error: {ex.Message}");
            return 2;
        }

        if (options.Format == OutputFormat.Sarif && command != "check")
        {
            errWriter.WriteLine("error: --format sarif is only available for 'check'.");
            return 2;
        }

        try
        {
            return command switch
            {
                "init" => Init(options, outWriter),
                "check" => Check(options, outWriter),
                "update" => Update(options, outWriter),
                "list" => List(options, outWriter),
                "sbom" => Sbom(options, outWriter),
                _ => 2
            };
        }
        catch (ScanException ex)
        {
            errWriter.WriteLine($"error: {ex.Message}");
            return 3;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            errWriter.WriteLine($"error: {ex.Message}");
            return 3;
        }
    }

    private static int List(Options options, TextWriter output)
    {
        var packages = PackageScanner.Scan(options.Path);
        switch (options.Format)
        {
            case OutputFormat.Markdown:
                WriteOutput(options, Report.InventoryToMarkdown(packages), output);
                break;
            case OutputFormat.Json:
                WriteOutput(options, Report.InventoryToJson(packages), output);
                break;
            default:
                Report.WriteInventory(output, packages);
                break;
        }
        return 0;
    }

    private static int Sbom(Options options, TextWriter output)
    {
        var packages = PackageScanner.Scan(options.Path);
        WriteOutput(options, SbomWriter.Render(packages, Version), output);
        return 0;
    }

    private static int Init(Options options, TextWriter output)
    {
        var packages = PackageScanner.Scan(options.Path);
        var lockPath = options.LockPath;
        LockFile.Write(lockPath, packages, Version);

        output.WriteLine($"Scanned {packages.Count} package(s) (direct and transitive).");
        output.WriteLine($"Wrote {lockPath}.");
        var risky = packages
            .Select(p => (p, Category: LicenseClassifier.Categorize(p.License)))
            .Where(x => x.Category is not LicenseCategory.Permissive)
            .ToList();
        if (risky.Count > 0)
        {
            output.WriteLine("Non-permissive licenses recorded as your baseline:");
            foreach (var (p, category) in risky)
                output.WriteLine($"  {p.Id} {p.Version}: {p.License.Display} ({category.ToString().ToLowerInvariant()})");
        }
        output.WriteLine("Commit this file. From now on 'licenselock check' fails CI when an update changes a license.");
        return 0;
    }

    private static int Check(Options options, TextWriter output)
    {
        var packages = PackageScanner.Scan(options.Path);
        var baseline = LockFile.Read(options.LockPath);
        var changes = ApplyExceptions(options, DiffEngine.Compute(baseline.Packages, packages));
        var failAt = options.FailOn;

        switch (options.Format)
        {
            case OutputFormat.Markdown:
                WriteOutput(options, Report.ToMarkdown(changes), output);
                break;
            case OutputFormat.Json:
                WriteOutput(options, Report.ToJson(changes), output);
                break;
            case OutputFormat.Sarif:
                WriteOutput(options, SarifReport.Render(changes, Version, LockUri(options.LockPath)), output);
                break;
            default:
                Report.WriteConsole(output, changes);
                break;
        }

        var worst = changes.Count == 0 ? Severity.Info : changes.Max(c => c.Severity);
        return worst >= failAt ? 1 : 0;
    }

    /// <summary>Applies the exceptions file: the explicit --exceptions path (which must exist) or the default next to the lock file (optional).</summary>
    private static IReadOnlyList<PackageChange> ApplyExceptions(Options options, IReadOnlyList<PackageChange> changes)
    {
        var path = options.ExceptionsPath ?? ExceptionsFile.DefaultPathFor(options.LockPath);
        if (options.ExceptionsPath is null && !File.Exists(path))
            return changes;

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        return ExceptionsFile.Apply(changes, ExceptionsFile.Read(path), today);
    }

    /// <summary>Lock file path for SARIF locations: relative to the working directory when inside it, with forward slashes.</summary>
    private static string LockUri(string lockPath)
    {
        var relative = Path.GetRelativePath(Directory.GetCurrentDirectory(), Path.GetFullPath(lockPath));
        if (relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative))
            relative = Path.GetFileName(lockPath);
        return relative.Replace('\\', '/');
    }

    private static int Update(Options options, TextWriter output)
    {
        var packages = PackageScanner.Scan(options.Path);
        var baseline = LockFile.Read(options.LockPath);
        var changes = DiffEngine.Compute(baseline.Packages, packages);

        LockFile.Write(options.LockPath, packages, Version);

        if (changes.Count == 0)
        {
            output.WriteLine("Nothing changed. The lock file already matches the restore graph.");
            return 0;
        }

        output.WriteLine($"Accepted {changes.Count} change(s) into {options.LockPath}:");
        Report.WriteConsole(output, changes);
        return 0;
    }

    private static void WriteOutput(Options options, string content, TextWriter output)
    {
        if (options.OutputFile is null)
        {
            output.Write(content);
            return;
        }
        File.WriteAllText(options.OutputFile, content);
        output.WriteLine($"Wrote report to {options.OutputFile}.");
    }

    private static void PrintHelp(TextWriter output)
    {
        output.WriteLine("""
            LicenseLock - catch NuGet license changes before they merge.

            Usage:
              licenselock init     Record every package license in licenses.lock.json
              licenselock check    Diff the restore graph against the lock file
              licenselock update   Accept the current licenses into the lock file
              licenselock list     Print every package license in the restore graph
              licenselock sbom     Write a CycloneDX 1.5 JSON bill of materials

            Options:
              -p, --path <dir>     Project, solution or directory to scan (default: current directory).
                                   Reads project.assets.json, so run 'dotnet restore' first.
              --lock <file>        Lock file location (default: licenses.lock.json next to --path).
              --format <fmt>       check/list output: console (default), markdown or json.
                                   check also accepts sarif (SARIF 2.1.0).
              --exceptions <file>  Accepted-exceptions file for check (default: licenselock.exceptions.json
                                   next to the lock file, used only if it exists).
              --output <file>      Write markdown/json/sarif/sbom output to a file instead of stdout.
              --fail-on <level>    Exit 1 at this severity: fail (default), warning or info.
              -h, --help           Show this help.
              -v, --version        Show the version.

            Exit codes:
              0  no failing changes
              1  changes at or above --fail-on severity
              2  bad arguments
              3  restore graph or lock file problem
            """);
    }
}
