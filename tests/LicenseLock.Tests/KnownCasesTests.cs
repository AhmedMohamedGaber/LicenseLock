using Xunit;
using LicenseLock.Core;

namespace LicenseLock.Tests;

/// <summary>
/// Fixture tests for the documented real-world license changes shipped in
/// known-cases.json. These guard the guard: if someone edits the known cases,
/// these tests make sure the transitions still fire.
/// </summary>
public class KnownCasesTests
{
    public static IEnumerable<object[]> DocumentedCases()
    {
        yield return new object[] { "MediatR", "12.4.1", "13.0.0", "MIT", "https://luckypennysoftware.com/commercial-license" };
        yield return new object[] { "AutoMapper", "14.0.0", "15.0.0", "MIT", "https://luckypennysoftware.com/commercial-license" };
        yield return new object[] { "PDFsharp", "6.2.0", "6.5.0", "MIT", null! }; // expression changes instead
    }

    [Theory]
    [MemberData(nameof(DocumentedCases))]
    public void Documented_Transition_Is_Caught(
        string id, string oldVersion, string newVersion, string oldLicense, string? newLicenseUrl)
    {
        using var project = new FakeProject();
        project.AddPackage(id, oldVersion, licenseExpression: oldLicense);
        LicenseLock.Cli.App.Run(new[] { "init", "--path", project.Root, "--lock", project.LockPath },
            new StringWriter(), new StringWriter());

        if (newLicenseUrl is not null)
            project.AddPackage(id, newVersion, licenseUrl: newLicenseUrl);
        else
            project.AddPackage(id, newVersion, licenseExpression: "AGPL-3.0-or-later");

        var output = new StringWriter();
        var exit = LicenseLock.Cli.App.Run(
            new[] { "check", "--path", project.Root, "--lock", project.LockPath },
            output, new StringWriter());

        Assert.Equal(1, exit);
        Assert.Contains(id, output.ToString());
        if (newLicenseUrl is not null)
            Assert.Contains("documented change", output.ToString());
    }

    [Fact]
    public void Known_Case_Fires_Even_When_Nuspec_License_String_Does_Not_Change()
    {
        // TickerQ's change shipped as a minor bump without an obvious nuspec signal.
        using var project = new FakeProject();
        project.AddPackage("TickerQ", "10.4.0", licenseUrl: "https://tickerq.example.com/license");
        LicenseLock.Cli.App.Run(new[] { "init", "--path", project.Root, "--lock", project.LockPath },
            new StringWriter(), new StringWriter());

        project.AddPackage("TickerQ", "10.5.0", licenseUrl: "https://tickerq.example.com/license");

        var output = new StringWriter();
        var exit = LicenseLock.Cli.App.Run(
            new[] { "check", "--path", project.Root, "--lock", project.LockPath },
            output, new StringWriter());

        Assert.Equal(1, exit);
        Assert.Contains("TickerQ", output.ToString());
    }

    [Fact]
    public void Known_Case_Does_Not_Fire_Below_Threshold()
    {
        using var project = new FakeProject();
        project.AddPackage("MediatR", "12.3.0", licenseExpression: "MIT");
        LicenseLock.Cli.App.Run(new[] { "init", "--path", project.Root, "--lock", project.LockPath },
            new StringWriter(), new StringWriter());

        project.AddPackage("MediatR", "12.4.1", licenseExpression: "MIT");

        var exit = LicenseLock.Cli.App.Run(
            new[] { "check", "--path", project.Root, "--lock", project.LockPath },
            new StringWriter(), new StringWriter());

        Assert.Equal(0, exit);
    }

    [Fact]
    public void Every_Known_Case_Has_A_Parsable_Threshold()
    {
        Assert.NotEmpty(KnownCases.All);
        foreach (var knownCase in KnownCases.All)
        {
            Assert.True(SemanticVersion.TryParse(knownCase.MinVersion, out _),
                $"{knownCase.Id}: minVersion '{knownCase.MinVersion}' does not parse");
            Assert.False(string.IsNullOrWhiteSpace(knownCase.Note));
            Assert.False(string.IsNullOrWhiteSpace(knownCase.Source));
        }
    }

    [Fact]
    public void Newly_Added_Package_On_The_Changed_Side_Of_A_Known_Case_Fails()
    {
        using var project = new FakeProject();
        project.AddPackage("Newtonsoft.Json", "13.0.3", licenseExpression: "MIT");
        LicenseLock.Cli.App.Run(new[] { "init", "--path", project.Root, "--lock", project.LockPath },
            new StringWriter(), new StringWriter());

        project.AddPackage("MediatR", "13.0.0", licenseExpression: "MIT");

        var output = new StringWriter();
        var exit = LicenseLock.Cli.App.Run(
            new[] { "check", "--path", project.Root, "--lock", project.LockPath },
            output, new StringWriter());

        Assert.Equal(1, exit);
        Assert.Contains("MediatR", output.ToString());
    }
}
