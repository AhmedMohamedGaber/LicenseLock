using Xunit;
using LicenseLock.Cli;
using LicenseLock.Core;

namespace LicenseLock.Tests;

public class ProjectFileTests
{
    private static (int Exit, string Out, string Err) Run(string scanPath, string lockPath, params string[] args)
    {
        var outWriter = new StringWriter();
        var errWriter = new StringWriter();
        var exit = App.Run(args.Concat(new[] { "--path", scanPath, "--lock", lockPath }).ToArray(), outWriter, errWriter);
        return (exit, outWriter.ToString(), errWriter.ToString());
    }

    private static string WriteProject(FakeProject fake, string name = "App.csproj", string body = "")
    {
        var path = Path.Combine(fake.ProjectDir, name);
        File.WriteAllText(path, $"<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFrameworks>net8.0-android;net8.0-ios</TargetFrameworks>{body}</PropertyGroup></Project>");
        return path;
    }

    [Fact]
    public void Project_File_Path_Scans_Its_Restore_Graph()
    {
        using var fake = new FakeProject();
        fake.AddPackage("Microsoft.Maui.Controls", "8.0.100", licenseExpression: "MIT");
        var csproj = WriteProject(fake);

        var (exit, output, _) = Run(csproj, fake.LockPath, "init");

        Assert.Equal(0, exit);
        Assert.Contains("1 package(s)", output);
    }

    [Fact]
    public void Project_File_Not_Restored_Says_Run_Restore()
    {
        using var fake = new FakeProject();
        Directory.CreateDirectory(fake.ProjectDir);
        var csproj = WriteProject(fake);

        var (exit, _, err) = Run(csproj, fake.LockPath, "list");

        Assert.Equal(3, exit);
        Assert.Contains("dotnet restore", err);
    }

    [Fact]
    public void Solution_File_Scans_Only_Its_Projects()
    {
        using var fake = new FakeProject();
        fake.AddPackage("Newtonsoft.Json", "13.0.3", licenseExpression: "MIT");
        WriteProject(fake);
        var sln = Path.Combine(fake.Root, "All.sln");
        File.WriteAllText(sln,
            "Project(\"{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}\") = \"App\", \"src\\App\\App.csproj\", \"{11111111-1111-1111-1111-111111111111}\"\nEndProject\n");

        var (exit, output, _) = Run(sln, fake.LockPath, "init");

        Assert.Equal(0, exit);
        Assert.Contains("1 package(s)", output);
    }

    [Fact]
    public void Slnx_File_Scans_Its_Projects()
    {
        using var fake = new FakeProject();
        fake.AddPackage("Newtonsoft.Json", "13.0.3", licenseExpression: "MIT");
        WriteProject(fake);
        var slnx = Path.Combine(fake.Root, "All.slnx");
        File.WriteAllText(slnx, "<Solution><Project Path=\"src/App/App.csproj\" /></Solution>");

        var (exit, output, _) = Run(slnx, fake.LockPath, "init");

        Assert.Equal(0, exit);
        Assert.Contains("1 package(s)", output);
    }

    [Fact]
    public void Custom_BaseIntermediateOutputPath_Is_Honored()
    {
        using var fake = new FakeProject();
        fake.AddPackage("Newtonsoft.Json", "13.0.3", licenseExpression: "MIT");
        var moved = Path.Combine(fake.ProjectDir, "artifacts");
        Directory.CreateDirectory(moved);
        File.Move(fake.AssetsPath, Path.Combine(moved, "project.assets.json"));
        var csproj = WriteProject(fake, body: "<MSBuildProjectExtensionsPath>artifacts\\</MSBuildProjectExtensionsPath>");

        var (exit, output, _) = Run(csproj, fake.LockPath, "init");

        Assert.Equal(0, exit);
        Assert.Contains("1 package(s)", output);
    }

    [Fact]
    public void Unsupported_File_Type_Is_Rejected_With_Hint()
    {
        using var fake = new FakeProject();
        Directory.CreateDirectory(fake.Root);
        var file = Path.Combine(fake.Root, "notes.txt");
        File.WriteAllText(file, "x");

        var (exit, _, err) = Run(file, fake.LockPath, "list");

        Assert.Equal(3, exit);
        Assert.Contains("Unsupported file", err);
    }

    [Fact]
    public void Multi_Target_Graph_Lists_Each_Package_Once()
    {
        using var fake = new FakeProject();
        fake.AddPackage("Microsoft.Maui.Core", "8.0.100", licenseExpression: "MIT");
        // Same package in both TFM targets still appears once under libraries.
        var packages = PackageScanner.Scan(fake.Root);
        Assert.Single(packages);
    }

    private static void WriteLegacyNuspec(string folder, string id, string version, string license)
    {
        var dir = Path.Combine(folder, $"{id}.{version}");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, $"{id}.nuspec"), $"""
            <?xml version="1.0"?>
            <package xmlns="http://schemas.microsoft.com/packaging/2010/07/nuspec.xsd">
              <metadata><id>{id}</id><version>{version}</version>
              <licenseUrl>{license}</licenseUrl></metadata>
            </package>
            """);
    }

    [Fact]
    public void Packages_Config_Reads_License_From_Solution_Packages_Folder()
    {
        using var fake = new FakeProject();
        Directory.CreateDirectory(fake.ProjectDir);
        File.WriteAllText(Path.Combine(fake.ProjectDir, "packages.config"),
            "<packages><package id=\"Newtonsoft.Json\" version=\"12.0.3\" targetFramework=\"net48\" /><package id=\"Missing.Pkg\" version=\"1.0.0\" targetFramework=\"net48\" /></packages>");
        WriteLegacyNuspec(Path.Combine(fake.Root, "packages"), "Newtonsoft.Json", "12.0.3", "https://licenses.example/mit");

        var packages = PackageScanner.Scan(fake.Root);

        Assert.Equal(2, packages.Count);
        var json = packages.Single(p => p.Id == "Newtonsoft.Json");
        Assert.Equal(LicenseKind.Url, json.License.Kind);
        Assert.Equal(LicenseInfo.Unknown, packages.Single(p => p.Id == "Missing.Pkg").License);
    }

    [Fact]
    public void Packages_Config_Next_To_Restored_Project_Is_Ignored()
    {
        using var fake = new FakeProject();
        fake.AddPackage("Newtonsoft.Json", "13.0.3", licenseExpression: "MIT");
        File.WriteAllText(Path.Combine(fake.ProjectDir, "packages.config"),
            "<packages><package id=\"Stale.Pkg\" version=\"1.0.0\" /></packages>");

        var packages = PackageScanner.Scan(fake.Root);

        Assert.Single(packages);
        Assert.Equal("Newtonsoft.Json", packages[0].Id);
    }

    [Fact]
    public void Project_With_Packages_Config_Only_Scans_The_Config()
    {
        using var fake = new FakeProject();
        Directory.CreateDirectory(fake.ProjectDir);
        var csproj = WriteProject(fake);
        File.WriteAllText(Path.Combine(fake.ProjectDir, "packages.config"),
            "<packages><package id=\"Log4Net\" version=\"2.0.15\" /></packages>");
        WriteLegacyNuspec(Path.Combine(fake.Root, "packages"), "Log4Net", "2.0.15", "https://www.apache.org/licenses/LICENSE-2.0");

        var packages = PackageScanner.Scan(csproj);

        Assert.Single(packages);
        Assert.Equal("Log4Net", packages[0].Id);
    }
}
