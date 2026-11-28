using System.Text.Json;
using LicenseLock.Cli;
using LicenseLock.Core;
using Xunit;

namespace LicenseLock.Tests;

/// <summary>Tests for SARIF output, the accepted-exceptions file and the CycloneDX SBOM.</summary>
public class FeatureTests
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

    /// <summary>A project whose Alpha package moved from MIT to GPL after the baseline was recorded.</summary>
    private static FakeProject ProjectWithLicenseDrift()
    {
        var project = new FakeProject();
        project.AddPackage("Alpha", "1.0.0", licenseExpression: "MIT");
        project.AddPackage("Steady", "1.0.0", licenseExpression: "Apache-2.0");
        RunOn(project, "init");
        project.RemovePackage("Alpha");
        project.AddPackage("Alpha", "2.0.0", licenseExpression: "GPL-3.0-only");
        return project;
    }

    private static string Write(FakeProject project, string json)
    {
        var path = Path.Combine(project.Root, ExceptionsFile.DefaultFileName);
        File.WriteAllText(path, json);
        return path;
    }

    // ---- SARIF ----

    [Fact]
    public void Sarif_Reports_A_License_Change_As_An_Error_With_A_Lock_File_Location()
    {
        using var project = ProjectWithLicenseDrift();

        var (exit, output, _) = RunOn(project, "check", "--format", "sarif");

        Assert.Equal(1, exit);
        using var doc = JsonDocument.Parse(output);
        var root = doc.RootElement;
        Assert.Equal("2.1.0", root.GetProperty("version").GetString());
        var run = root.GetProperty("runs")[0];
        Assert.Equal("LicenseLock", run.GetProperty("tool").GetProperty("driver").GetProperty("name").GetString());

        var result = Assert.Single(run.GetProperty("results").EnumerateArray());
        Assert.Equal("LL001", result.GetProperty("ruleId").GetString());
        Assert.Equal("error", result.GetProperty("level").GetString());
        Assert.Contains("Alpha", result.GetProperty("message").GetProperty("text").GetString());
        Assert.EndsWith("licenses.lock.json", result.GetProperty("locations")[0]
            .GetProperty("physicalLocation").GetProperty("artifactLocation").GetProperty("uri").GetString());
        Assert.Equal("GPL-3.0-only", result.GetProperty("properties").GetProperty("newLicense").GetString());
    }

    [Fact]
    public void Sarif_Rule_Index_Points_At_The_Matching_Rule()
    {
        using var project = ProjectWithLicenseDrift();
        var (_, output, _) = RunOn(project, "check", "--format", "sarif");

        using var doc = JsonDocument.Parse(output);
        var run = doc.RootElement.GetProperty("runs")[0];
        var rules = run.GetProperty("tool").GetProperty("driver").GetProperty("rules");
        foreach (var result in run.GetProperty("results").EnumerateArray())
        {
            var index = result.GetProperty("ruleIndex").GetInt32();
            Assert.Equal(result.GetProperty("ruleId").GetString(), rules[index].GetProperty("id").GetString());
        }
    }

    [Fact]
    public void Sarif_Is_Valid_And_Empty_When_Nothing_Changed()
    {
        using var project = new FakeProject();
        project.AddPackage("Alpha", "1.0.0", licenseExpression: "MIT");
        RunOn(project, "init");

        var (exit, output, _) = RunOn(project, "check", "--format", "sarif");

        Assert.Equal(0, exit);
        using var doc = JsonDocument.Parse(output);
        Assert.Equal(0, doc.RootElement.GetProperty("runs")[0].GetProperty("results").GetArrayLength());
    }

    [Theory]
    [InlineData("list")]
    [InlineData("init")]
    [InlineData("update")]
    [InlineData("sbom")]
    public void Sarif_Is_Rejected_For_Other_Commands(string command)
    {
        var (exit, _, error) = Run(command, "--format", "sarif");

        Assert.Equal(2, exit);
        Assert.Contains("only available for 'check'", error);
    }

    [Fact]
    public void Sarif_Output_Can_Be_Written_To_A_File()
    {
        using var project = ProjectWithLicenseDrift();
        var target = Path.Combine(project.Root, "out.sarif");

        var (exit, output, _) = RunOn(project, "check", "--format", "sarif", "--output", target);

        Assert.Equal(1, exit);
        Assert.Contains("Wrote report", output);
        using var doc = JsonDocument.Parse(File.ReadAllText(target));
        Assert.Equal("2.1.0", doc.RootElement.GetProperty("version").GetString());
    }

    // ---- Exceptions ----

    [Fact]
    public void Default_Exceptions_File_Next_To_The_Lock_File_Accepts_A_Reviewed_Change()
    {
        using var project = ProjectWithLicenseDrift();
        Write(project, """
            { "version": 1, "exceptions": [
              { "id": "alpha", "version": "2.0.0", "reason": "Legal approved GPL use in an internal tool, ticket 123" } ] }
            """);

        var (exit, output, _) = RunOn(project, "check");

        Assert.Equal(0, exit);
        Assert.Contains("[ACCEPTED]", output);
        Assert.Contains("Legal approved", output);
        Assert.Contains("1 accepted by exception", output);
    }

    [Fact]
    public void Exception_For_A_Different_Version_Does_Not_Apply()
    {
        using var project = ProjectWithLicenseDrift();
        Write(project, """{ "version": 1, "exceptions": [ { "id": "Alpha", "version": "1.5.0", "reason": "old review" } ] }""");

        var (exit, output, _) = RunOn(project, "check");

        Assert.Equal(1, exit);
        Assert.Contains("[FAIL]", output);
    }

    [Fact]
    public void Exception_Without_A_Version_Accepts_Any_Version_Of_The_Package()
    {
        using var project = ProjectWithLicenseDrift();
        Write(project, """{ "version": 1, "exceptions": [ { "id": "Alpha", "reason": "accepted for all versions" } ] }""");

        var (exit, _, _) = RunOn(project, "check");

        Assert.Equal(0, exit);
    }

    [Fact]
    public void Explicit_Exceptions_Path_Is_Used_And_Must_Exist()
    {
        using var project = ProjectWithLicenseDrift();

        var (exit, _, error) = RunOn(project, "check", "--exceptions", Path.Combine(project.Root, "nope.json"));

        Assert.Equal(3, exit);
        Assert.Contains("not found", error);

        var custom = Path.Combine(project.Root, "custom.json");
        File.WriteAllText(custom, """{ "version": 1, "exceptions": [ { "id": "Alpha", "reason": "custom file" } ] }""");
        var (okExit, _, _) = RunOn(project, "check", "--exceptions", custom);
        Assert.Equal(0, okExit);
    }

    [Fact]
    public void Accepted_Change_Is_Marked_In_Json_Markdown_And_Sarif()
    {
        using var project = ProjectWithLicenseDrift();
        Write(project, """{ "version": 1, "exceptions": [ { "id": "Alpha", "reason": "reviewed" } ] }""");

        var (_, json, _) = RunOn(project, "check", "--format", "json");
        using (var doc = JsonDocument.Parse(json))
        {
            var change = doc.RootElement.GetProperty("changes")[0];
            Assert.Equal("reviewed", change.GetProperty("acceptedReason").GetString());
            Assert.Equal("Info", change.GetProperty("severity").GetString());
        }

        var (_, markdown, _) = RunOn(project, "check", "--format", "markdown");
        Assert.Contains(":white_check_mark: accepted", markdown);

        var (_, sarif, _) = RunOn(project, "check", "--format", "sarif");
        using var sarifDoc = JsonDocument.Parse(sarif);
        var result = sarifDoc.RootElement.GetProperty("runs")[0].GetProperty("results")[0];
        Assert.Equal("note", result.GetProperty("level").GetString());
        var suppression = result.GetProperty("suppressions")[0];
        Assert.Equal("external", suppression.GetProperty("kind").GetString());
        Assert.Equal("reviewed", suppression.GetProperty("justification").GetString());
    }

    [Fact]
    public void Expired_Exception_Is_Ignored_And_Says_So()
    {
        var change = new PackageChange(
            ChangeKind.LicenseChanged, Severity.Fail, "Alpha", "1.0.0", "2.0.0",
            new LicenseInfo(LicenseKind.Spdx, "MIT"), new LicenseInfo(LicenseKind.Spdx, "GPL-3.0-only"), null);
        var exceptions = new[] { new AcceptedException("Alpha", null, "temporary", new DateOnly(2026, 1, 31)) };

        var applied = ExceptionsFile.Apply([change], exceptions, new DateOnly(2026, 2, 1));

        var result = Assert.Single(applied);
        Assert.Equal(Severity.Fail, result.Severity);
        Assert.Null(result.AcceptedReason);
        Assert.Contains("expired on 2026-01-31", result.Note);
    }

    [Fact]
    public void Exception_Is_Still_Valid_On_Its_Last_Day()
    {
        var change = new PackageChange(
            ChangeKind.Added, Severity.Warning, "Alpha", null, "2.0.0", null,
            new LicenseInfo(LicenseKind.Spdx, "LGPL-3.0-only"), "New package.");
        var exceptions = new[] { new AcceptedException("Alpha", "2.0.0", "ok", new DateOnly(2026, 1, 31)) };

        var applied = ExceptionsFile.Apply([change], exceptions, new DateOnly(2026, 1, 31));

        var result = Assert.Single(applied);
        Assert.Equal(Severity.Info, result.Severity);
        Assert.Equal("ok", result.AcceptedReason);
        Assert.StartsWith("New package. Accepted by exception", result.Note);
    }

    [Fact]
    public void Info_Changes_Are_Left_Alone()
    {
        var change = new PackageChange(
            ChangeKind.VersionChanged, Severity.Info, "Alpha", "1.0.0", "1.1.0",
            new LicenseInfo(LicenseKind.Spdx, "MIT"), new LicenseInfo(LicenseKind.Spdx, "MIT"), null);

        var applied = ExceptionsFile.Apply([change], [new AcceptedException("Alpha", null, "x", null)], new DateOnly(2026, 1, 1));

        Assert.Null(Assert.Single(applied).AcceptedReason);
    }

    [Theory]
    [InlineData("""{ "version": 1, "exceptions": [ { "reason": "r" } ] }""", "'id' is required")]
    [InlineData("""{ "version": 1, "exceptions": [ { "id": "A" } ] }""", "'reason' is required")]
    [InlineData("""{ "version": 1, "exceptions": [ { "id": "A", "reason": "r", "expires": "next week" } ] }""", "'expires' must be a date")]
    [InlineData("""{ "version": 9, "exceptions": [] }""", "format version 9")]
    [InlineData("{ not json", "Could not parse")]
    public void Invalid_Exceptions_Files_Exit_Three_With_A_Clear_Message(string content, string expected)
    {
        using var project = ProjectWithLicenseDrift();
        Write(project, content);

        var (exit, _, error) = RunOn(project, "check");

        Assert.Equal(3, exit);
        Assert.Contains(expected, error);
    }

    [Fact]
    public void Update_Ignores_The_Exceptions_File_Even_When_It_Is_Invalid()
    {
        using var project = ProjectWithLicenseDrift();
        Write(project, "{ not json");

        var (exit, _, _) = RunOn(project, "update");

        Assert.Equal(0, exit);
    }

    // ---- SBOM ----

    [Fact]
    public void Sbom_Is_A_CycloneDx_Document_With_Purls_And_Licenses()
    {
        using var project = new FakeProject();
        project
            .AddPackage("Alpha", "1.0.0", licenseExpression: "MIT")
            .AddPackage("Beta", "2.1.0+build5", licenseExpression: "(MIT OR Apache-2.0)")
            .AddPackage("Gamma", "3.0.0", licenseFile: "LICENSE.md")
            .AddPackage("Delta", "4.0.0", licenseUrl: "https://example.com/license")
            .AddPackage("Epsilon", "5.0.0");

        var (exit, output, _) = RunOn(project, "sbom");

        Assert.Equal(0, exit);
        using var doc = JsonDocument.Parse(output);
        var root = doc.RootElement;
        Assert.Equal("CycloneDX", root.GetProperty("bomFormat").GetString());
        Assert.Equal("1.5", root.GetProperty("specVersion").GetString());
        Assert.False(root.TryGetProperty("serialNumber", out _));
        Assert.False(root.GetProperty("metadata").TryGetProperty("timestamp", out _));

        var components = root.GetProperty("components").EnumerateArray().ToDictionary(c => c.GetProperty("name").GetString()!);
        Assert.Equal(5, components.Count);

        var alpha = components["Alpha"];
        Assert.Equal("library", alpha.GetProperty("type").GetString());
        Assert.Equal("pkg:nuget/Alpha@1.0.0", alpha.GetProperty("purl").GetString());
        Assert.Equal(alpha.GetProperty("purl").GetString(), alpha.GetProperty("bom-ref").GetString());
        Assert.Equal("MIT", alpha.GetProperty("licenses")[0].GetProperty("expression").GetString());

        Assert.Equal("pkg:nuget/Beta@2.1.0%2Bbuild5", components["Beta"].GetProperty("purl").GetString());
        Assert.Equal("(MIT OR Apache-2.0)", components["Beta"].GetProperty("licenses")[0].GetProperty("expression").GetString());
        Assert.Contains("LICENSE.md", components["Gamma"].GetProperty("licenses")[0].GetProperty("license").GetProperty("name").GetString());
        Assert.Equal("https://example.com/license", components["Delta"].GetProperty("licenses")[0].GetProperty("license").GetProperty("url").GetString());
        Assert.False(components["Epsilon"].TryGetProperty("licenses", out _));
    }

    [Fact]
    public void Sbom_Is_Deterministic()
    {
        using var project = new FakeProject();
        project.AddPackage("Alpha", "1.0.0", licenseExpression: "MIT");

        var first = RunOn(project, "sbom").Out;
        var second = RunOn(project, "sbom").Out;

        Assert.Equal(first, second);
    }

    [Fact]
    public void Sbom_Can_Be_Written_To_A_File_And_Needs_No_Lock_File()
    {
        using var project = new FakeProject();
        project.AddPackage("Alpha", "1.0.0", licenseExpression: "MIT");
        var target = Path.Combine(project.Root, "bom.json");

        var (exit, _, _) = Run("sbom", "--path", project.Root, "--output", target);

        Assert.Equal(0, exit);
        Assert.False(File.Exists(project.LockPath));
        using var doc = JsonDocument.Parse(File.ReadAllText(target));
        Assert.Equal(1, doc.RootElement.GetProperty("components").GetArrayLength());
    }

    [Fact]
    public void Sbom_Without_A_Restore_Exits_Three()
    {
        using var empty = new FakeProject();
        Directory.CreateDirectory(empty.Root);

        var (exit, _, error) = Run("sbom", "--path", empty.Root);

        Assert.Equal(3, exit);
        Assert.Contains("dotnet restore", error);
    }
}
