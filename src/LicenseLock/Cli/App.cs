using LicenseLock.Core;

namespace LicenseLock.Cli;

/// <summary>Command line entry point: init, check, update.</summary>
public static class App
{
    public const string Version = "0.1.0";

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
        if (command is not ("init" or "check" or "update"))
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

        try
        {
            return command switch
            {
                "init" => Init(options, outWriter),
                "check" => Check(options, outWriter),
                "update" => Update(options, outWriter),
                _ => 2
            };
        }
        catch (ScanException ex)
        {
            errWriter.WriteLine($"error: {ex.Message}");
            return 3;
        }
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
        var changes = DiffEngine.Compute(baseline.Packages, packages);
        var failAt = options.FailOn;

        switch (options.Format)
        {
            case OutputFormat.Markdown:
                WriteOutput(options, Report.ToMarkdown(changes), output);
                break;
            case OutputFormat.Json:
                WriteOutput(options, Report.ToJson(changes), output);
                break;
            default:
                Report.WriteConsole(output, changes);
                break;
        }

        var worst = changes.Count == 0 ? Severity.Info : changes.Max(c => c.Severity);
        return worst >= failAt ? 1 : 0;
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

            Options:
              -p, --path <dir>     Project, solution or directory to scan (default: current directory).
                                   Reads project.assets.json, so run 'dotnet restore' first.
              --lock <file>        Lock file location (default: licenses.lock.json next to --path).
              --format <fmt>       check output: console (default), markdown or json.
              --output <file>      Write markdown/json output to a file instead of stdout.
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

    public enum OutputFormat { Console, Markdown, Json }

    public sealed record Options(
        string Path,
        string LockPath,
        OutputFormat Format,
        string? OutputFile,
        Severity FailOn)
    {
        public static Options Parse(IEnumerable<string> args)
        {
            var path = ".";
            string? lockPath = null;
            var format = OutputFormat.Console;
            string? outputFile = null;
            var failOn = Severity.Fail;

            var list = args.ToList();
            for (var i = 0; i < list.Count; i++)
            {
                string Next() => i + 1 < list.Count
                    ? list[++i]
                    : throw new ScanException($"Option '{list[i]}' needs a value.");

                switch (list[i])
                {
                    case "-p":
                    case "--path":
                        path = Next();
                        break;
                    case "--lock":
                        lockPath = Next();
                        break;
                    case "--format":
                        format = Enum.TryParse<OutputFormat>(Next(), ignoreCase: true, out var f)
                            ? f
                            : throw new ScanException("--format must be console, markdown or json.");
                        break;
                    case "--output":
                        outputFile = Next();
                        break;
                    case "--fail-on":
                        failOn = Enum.TryParse<Severity>(Next(), ignoreCase: true, out var s)
                            ? s
                            : throw new ScanException("--fail-on must be fail, warning or info.");
                        break;
                    case var unknown:
                        throw new ScanException($"Unknown option '{unknown}'.");
                }
            }

            return new Options(
                path,
                lockPath ?? LockFile.DefaultPathFor(path),
                format,
                outputFile,
                failOn);
        }
    }
                         }
