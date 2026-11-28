using Xunit;
using LicenseLock.Cli;
using LicenseLock.Core;

namespace LicenseLock.Tests;

public class EndToEndTests
{
    private static (int Exit, string Out, string Err) Run(FakeProject project, params string[] args)
    {
        var outWriter = new StringWriter();
        var errWriter = new StringWriter();
        var fullArgs = args.Concat(new[] { "--path", project.Root, "--lock", project.LockPath }).ToArray();
        var exit = App.Run(fullArgs, outWriter, errWriter);
        return (exit, outWriter.ToString(), errWriter.ToString());
    }

    [Fact]
    public void Init_Records_All_Packages_Including_Transitive()
    {
        using var project = new FakeProject();
        project
            .AddPackage("MediatR", "12.4.1", licenseExpression: "MIT")
            .AddPackage("Newtonsoft.Json", "13.0.3", licenseExpression: "MIT")
            .AddPackage("Some.Transitive", "1.0.0", licenseExpression: "Apache-2.0");

        var (exit, output, _) = Run(project, "init");

        Assert.Equal(0, exit);
        Assert.True(File.Exists(project.LockPath));
        var data = LockFile.Read(project.LockPath);
        Assert.Equal(3, data.Packages.Count);
        Assert.Contains(data.Packages, p => p.Id == "Some.Transitive");
        Assert.Contains("3 package(s)", output);
    }

    [Fact]
    public void Check_With_No_Changes_Exits_Zero()
    {
        using var project = new FakeProject();
        project.AddPackage("MediatR", "12.4.1", licenseExpression: "MIT");
        Run(project, "init");

        var (exit, output, _) = Run(project, "check");

        Assert.Equal(0, exit);
        Assert.Contains("No package or license changes", output);
    }

    [Fact]
    public void Permissive_To_Commercial_Url_Fails()
    {
        using var project = new FakeProject();
        project.AddPackage("Acme.Widget", "1.0.0", licenseExpression: "MIT");
        Run(project, "init");

        project.AddPackage("Acme.Widget", "2.0.0",
            licenseUrl: "https://acme.example.com/commercial-license");
        var (exit, output, _) = Run(project, "check");

        Assert.Equal(1, exit);
        Assert.Contains("Acme.Widget", output);
        Assert.Contains("FAIL", output);
    }

    [Fact]
    public void Permissive_To_Copyleft_Fails()
    {
        using var project = new FakeProject();
        project.AddPackage("Acme.Pdf", "6.2.0", licenseExpression: "MIT");
        Run(project, "init");

        // mirrors the real PDFsharp 6.5.0 change
        project.AddPackage("Acme.Pdf", "6.5.0", licenseExpression: "AGPL-3.0-or-later");
        var (exit, output, _) = Run(project, "check");

        Assert.Equal(1, exit);
        Assert.Contains("MIT -> AGPL-3.0-or-later", output);
    }

    [Fact]
    public void Permissive_To_Permissive_Is_Info_And_Passes()
    {
        using var project = new FakeProject();
        project.AddPackage("Acme.Lib", "1.0.0", licenseExpression: "MIT");
        Run(project, "init");

        project.AddPackage("Acme.Lib", "2.0.0", licenseExpression: "Apache-2.0");
        var (exit, output, _) = Run(project, "check");

        Assert.Equal(0, exit);
        Assert.Contains("1 license change(s)", output);
        Assert.Contains("0 failing", output);
    }

    [Fact]
    public void License_Removed_Entirely_Fails()
    {
        using var project = new FakeProject();
        project.AddPackage("Acme.Lib", "1.0.0", licenseExpression: "MIT");
        Run(project, "init");

        project.AddPackage("Acme.Lib", "2.0.0"); // nuspec now declares nothing
        var (exit, _, _) = Run(project, "check");

        Assert.Equal(1, exit);
    }

    [Fact]
    public void Fail_On_Warning_Escalates()
    {
        using var project = new FakeProject();
        project.AddPackage("Acme.Lib", "1.0.0", licenseExpression: "MIT");
        Run(project, "init");

        project.AddPackage("Acme.Lib", "2.0.0", licenseExpression: "LGPL-3.0-only");

        var (exitDefault, _, _) = Run(project, "check");
        Assert.Equal(0, exitDefault); // permissive -> weak copyleft is a warning by default

        var (exitStrict, _, _) = Run(project, "check", "--fail-on", "warning");
        Assert.Equal(1, exitStrict);
    }

    [Fact]
    public void Update_Accepts_Changes()
    {
        using var project = new FakeProject();
        project.AddPackage("Acme.Lib", "1.0.0", licenseExpression: "MIT");
        Run(project, "init");

        project.AddPackage("Acme.Lib", "2.0.0", licenseExpression: "Apache-2.0");
        var (updateExit, updateOut, _) = Run(project, "update");
        Assert.Equal(0, updateExit);
        Assert.Contains("Accepted 1 change(s)", updateOut);

        var (checkExit, _, _) = Run(project, "check");
        Assert.Equal(0, checkExit);
    }

    [Fact]
    public void Check_Without_Lock_File_Explains_Init()
    {
        using var project = new FakeProject();
        project.AddPackage("Acme.Lib", "1.0.0", licenseExpression: "MIT");

        var (exit, _, error) = Run(project, "check");

        Assert.Equal(3, exit);
        Assert.Contains("licenselock init", error);
    }

    [Fact]
    public void New_Commercial_Package_Fails_Even_Without_Baseline()
    {
        using var project = new FakeProject();
        project.AddPackage("Acme.Lib", "1.0.0", licenseExpression: "MIT");
        Run(project, "init");

        project.AddPackage("Acme.NewPaid", "1.0.0", licenseExpression: "Commercial");
        var (exit, output, _) = Run(project, "check");

        Assert.Equal(1, exit);
        Assert.Contains("Acme.NewPaid", output);
    }

    [Fact]
    public void Markdown_Report_Has_Marker_And_Table()
    {
        using var project = new FakeProject();
        project.AddPackage("Acme.Lib", "1.0.0", licenseExpression: "MIT");
        Run(project, "init");
        project.AddPackage("Acme.Lib", "2.0.0", licenseExpression: "AGPL-3.0-only");

        var (exit, output, _) = Run(project, "check", "--format", "markdown");

        Assert.Equal(1, exit);
        Assert.Contains(Report.MarkdownMarker, output);
        Assert.Contains("| Package | Change | License | Severity |", output);
        Assert.Contains("Acme.Lib", output);
    }

    [Fact]
    public void Json_Report_Is_Valid_And_Complete()
    {
        using var project = new FakeProject();
        project.AddPackage("Acme.Lib", "1.0.0", licenseExpression: "MIT");
        Run(project, "init");
        project.AddPackage("Acme.Lib", "2.0.0", licenseExpression: "AGPL-3.0-only");

        var (exit, output, _) = Run(project, "check", "--format", "json");

        Assert.Equal(1, exit);
        using var doc = System.Text.Json.JsonDocument.Parse(output);
        Assert.Equal(1, doc.RootElement.GetProperty("summary").GetProperty("licenseChanges").GetInt32());
        Assert.Equal(1, doc.RootElement.GetProperty("summary").GetProperty("failures").GetInt32());
        var change = doc.RootElement.GetProperty("changes")[0];
        Assert.Equal("Acme.Lib", change.GetProperty("id").GetString());
        Assert.Equal("LicenseChanged", change.GetProperty("kind").GetString());
        Assert.Equal("Fail", change.GetProperty("severity").GetString());
    }

    [Fact]
    public void Output_Goes_To_File_When_Requested()
    {
        using var project = new FakeProject();
        project.AddPackage("Acme.Lib", "1.0.0", licenseExpression: "MIT");
        Run(project, "init");
        project.AddPackage("Acme.Lib", "2.0.0", licenseExpression: "AGPL-3.0-only");
        var reportPath = Path.Combine(project.Root, "report.md");

        var (exit, _, _) = Run(project, "check", "--format", "markdown", "--output", reportPath);

        Assert.Equal(1, exit);
        Assert.True(File.Exists(reportPath));
        Assert.Contains(Report.MarkdownMarker, File.ReadAllText(reportPath));
    }
}
