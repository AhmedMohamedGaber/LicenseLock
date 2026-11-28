using System.Text.Json;
using LicenseLock.Cli;
using LicenseLock.Core;
using Xunit;

namespace LicenseLock.Tests;

public class CliTests
{
    private static (int Exit, string Out, string Err) Run(params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var exit = App.Run(args, output, error);
        return (exit, output.ToString(), error.ToString());
    }

    private static (int Exit, string Out, string Err) RunOn(FakeProject project, params string[] args) =>
        Run(args.Concat(["--path", project.Root, "--lock", project.LockPath]).ToArray());

    [Fact]
    public void Version_Is_Printed_And_Matches_The_Assembly()
    {
        var (exit, output, _) = Run("--version");

        Assert.Equal(0, exit);
        Assert.Equal($"licenselock {App.Version}", output.Trim());
        Assert.NotEqual("0.0.0", App.Version);
    }

    [Fact]
    public void No_Arguments_Prints_Help()
    {
        var (exit, output, _) = Run();

        Assert.Equal(0, exit);
        Assert.Contains("licenselock list", output);
    }

    [Theory]
    [InlineData("frobnicate")]
    public void Unknown_Command_Exits_Two(string command)
    {
        var (exit, _, error) = Run(command);

        Assert.Equal(2, exit);
        Assert.Contains("unknown command", error);
    }

    [Theory]
    [InlineData("--format", "yaml")]
    [InlineData("--fail-on", "catastrophe")]
    [InlineData("--bogus", "x")]
    [InlineData("--path")]
    public void Bad_Options_Exit_Two(params string[] args)
    {
        var (exit, _, error) = Run(["check", .. args]);

        Assert.Equal(2, exit);
        Assert.StartsWith("error:", error);
    }

    [Fact]
    public void List_Prints_Inventory_In_Every_Format()
    {
        using var project = new FakeProject();
        project
            .AddPackage("Alpha", "1.0.0", licenseExpression: "MIT")
            .AddPackage("Beta", "2.0.0", licenseExpression: "GPL-3.0-only");

        var (exit, console, _) = RunOn(project, "list");
        Assert.Equal(0, exit);
        Assert.Contains("Alpha 1.0.0", console);
        Assert.Contains("(strongcopyleft)", console);
        Assert.Contains("2 package(s).", console);

        var (_, markdown, _) = RunOn(project, "list", "--format", "markdown");
        Assert.Contains("| Alpha | 1.0.0 | MIT | permissive |", markdown);

        var (_, json, _) = RunOn(project, "list", "--format", "json");
        using var doc = JsonDocument.Parse(json);
        Assert.Equal(2, doc.RootElement.GetArrayLength());
    }

    [Fact]
    public void Unwritable_Lock_Path_Exits_Three_Instead_Of_Crashing()
    {
        using var project = new FakeProject();
        project.AddPackage("Alpha", "1.0.0", licenseExpression: "MIT");
        var badLock = Path.Combine(project.Root, "missing-dir", "licenses.lock.json");

        var (exit, _, error) = Run("init", "--path", project.Root, "--lock", badLock);

        Assert.Equal(3, exit);
        Assert.StartsWith("error:", error);
    }

    [Fact]
    public void Lock_File_Is_Deterministic_So_Update_Creates_No_Diff()
    {
        using var project = new FakeProject();
        project.AddPackage("Alpha", "1.0.0", licenseExpression: "MIT");
        RunOn(project, "init");
        var first = File.ReadAllText(project.LockPath);

        RunOn(project, "update");

        Assert.Equal(first, File.ReadAllText(project.LockPath));
    }

    [Fact]
    public void Lock_File_From_A_Newer_Format_Is_Rejected()
    {
        using var project = new FakeProject();
        project.AddPackage("Alpha", "1.0.0", licenseExpression: "MIT");
        File.WriteAllText(project.LockPath, """{"version": 99, "generatedBy": "x", "packages": []}""");

        var (exit, _, error) = RunOn(project, "check");

        Assert.Equal(3, exit);
        Assert.Contains("format version 99", error);
    }

    [Fact]
    public void Corrupt_Lock_File_Exits_Three()
    {
        using var project = new FakeProject();
        project.AddPackage("Alpha", "1.0.0", licenseExpression: "MIT");
        File.WriteAllText(project.LockPath, "{ not json");

        var (exit, _, error) = RunOn(project, "check");

        Assert.Equal(3, exit);
        Assert.Contains("Could not parse", error);
    }

    [Fact]
    public void Markdown_Cells_Escape_Pipes()
    {
        Assert.Equal("a\\|b", Report.Cell("a|b"));
        Assert.Equal("a b", Report.Cell("a\nb"));
    }

    [Fact]
    public void Scan_Keeps_The_Highest_Version_Across_Projects_Regardless_Of_Order()
    {
        using var project = new FakeProject();
        project.AddPackage("Shared.Lib", "1.0.0", licenseExpression: "MIT");
        var otherAssets = Path.Combine(project.Root, "src", "Other", "obj", "project.assets.json");
        Directory.CreateDirectory(Path.GetDirectoryName(otherAssets)!);
        File.Copy(project.AssetsPath, otherAssets);

        project.AddPackage("Shared.Lib", "2.0.0", licenseExpression: "MIT");

        var scanned = PackageScanner.Scan(project.Root);

        Assert.Single(scanned, p => p.Id == "Shared.Lib" && p.Version == "2.0.0");
    }

    [Fact]
    public void Check_Exits_Zero_And_Reports_Nothing_When_Graph_Matches()
    {
        using var project = new FakeProject();
        project.AddPackage("Alpha", "1.0.0", licenseExpression: "MIT");
        RunOn(project, "init");

        var (exit, output, _) = RunOn(project, "check", "--format", "json");

        Assert.Equal(0, exit);
        using var doc = JsonDocument.Parse(output);
        Assert.Equal(0, doc.RootElement.GetProperty("summary").GetProperty("failures").GetInt32());
    }
}
