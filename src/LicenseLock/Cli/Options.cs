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
    Json,

    /// <summary>SARIF 2.1.0, for GitHub code scanning and other SARIF viewers (<c>check</c> only).</summary>
    Sarif
}

/// <summary>Parsed command line options shared by all commands.</summary>
/// <param name="Path">Project, solution or directory to scan.</param>
/// <param name="LockPath">Location of the lock file.</param>
/// <param name="Format">Output format.</param>
/// <param name="OutputFile">Optional file to write Markdown or JSON output to.</param>
/// <param name="FailOn">Lowest severity that makes <c>check</c> exit with 1.</param>
/// <param name="ExceptionsPath">Explicit exceptions file, or <see langword="null"/> to use the default next to the lock file.</param>
internal sealed record Options(
    string Path,
    string LockPath,
    OutputFormat Format,
    string? OutputFile,
    Severity FailOn,
    string? ExceptionsPath = null)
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
        string? exceptionsPath = null;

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
                        : throw new ScanException("--format must be console, markdown, json or sarif.");
                    break;
                case "--output":
                    outputFile = Next();
                    break;
                case "--fail-on":
                    failOn = Enum.TryParse<Severity>(Next(), ignoreCase: true, out var s)
                        ? s
                        : throw new ScanException("--fail-on must be fail, warning or info.");
                    break;
                case "--exceptions":
                    exceptionsPath = Next();
                    break;
                default:
                    throw new ScanException($"Unknown option '{option}'.");
            }
        }

        return new Options(path, lockPath ?? LockFile.DefaultPathFor(path), format, outputFile, failOn, exceptionsPath);
    }
}
