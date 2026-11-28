using LicenseLock.Core;

namespace LicenseLock.Cli;

/// <summary>Output formats for <c>check</c> and <c>list</c>.</summary>
internal enum OutputFormat
{
    /// <summary>Human readable text (default).</summary>
    Console,

    /// <summary>GitHub flavoured Markdown, used for pull request comments.</summary>
    Markdown,

    /// <summary>Machine readable JSON.</summary>
    Json
}

/// <summary>Parsed command line options shared by all commands.</summary>
/// <param name="Path">Project, solution or directory to scan.</param>
/// <param name="LockPath">Location of the lock file.</param>
/// <param name="Format">Output format.</param>
/// <param name="OutputFile">Optional file to write Markdown or JSON output to.</param>
/// <param name="FailOn">Lowest severity that makes <c>check</c> exit with 1.</param>
internal sealed record Options(
    string Path,
    string LockPath,
    OutputFormat Format,
    string? OutputFile,
    Severity FailOn)
{
    /// <summary>Parses the arguments that follow the command name.</summary>
    /// <exception cref="ScanException">An option is unknown, missing a value or has an invalid value.</exception>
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
            var option = list[i];
            string Next()
            {
                if (i + 1 >= list.Count)
                    throw new ScanException($"Option '{option}' needs a value.");
                return list[++i];
            }

            switch (option)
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
                default:
                    throw new ScanException($"Unknown option '{option}'.");
            }
        }

        return new Options(path, lockPath ?? LockFile.DefaultPathFor(path), format, outputFile, failOn);
    }
}
