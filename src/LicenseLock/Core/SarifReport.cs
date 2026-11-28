using System.Text.Json;
using System.Text.Json.Nodes;

namespace LicenseLock.Core;

/// <summary>Renders a diff as SARIF 2.1.0 so it can feed GitHub code scanning and other SARIF viewers.</summary>
internal static class SarifReport
{
    private const string SchemaUri = "https://json.schemastore.org/sarif-2.1.0.json";
    private const string InformationUri = "https://github.com/AhmedMohamedGaber/LicenseLock";

    private sealed record RuleDefinition(string Id, string Name, string Description);

    private static readonly Dictionary<ChangeKind, RuleDefinition> Rules = new()
    {
        [ChangeKind.LicenseChanged] = new("LL001", "LicenseChanged",
            "A package license changed, or a documented relicensing applies, since the lock file was written."),
        [ChangeKind.Added] = new("LL002", "PackageAdded",
            "A package that is not in the lock file entered the restore graph."),
        [ChangeKind.VersionChanged] = new("LL003", "VersionChanged",
            "A package changed version and its license did not."),
        [ChangeKind.Removed] = new("LL004", "PackageRemoved",
            "A package in the lock file left the restore graph.")
    };

    private static readonly ChangeKind[] RuleOrder =
        [ChangeKind.LicenseChanged, ChangeKind.Added, ChangeKind.VersionChanged, ChangeKind.Removed];

    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    /// <summary>Builds the SARIF document.</summary>
    /// <param name="changes">The diff to report.</param>
    /// <param name="toolVersion">The licenselock version, recorded in the tool driver.</param>
    /// <param name="lockFileUri">Forward-slash path of the lock file, relative to the repository root where possible.</param>
    public static string Render(IReadOnlyList<PackageChange> changes, string toolVersion, string lockFileUri)
    {
        var rules = new JsonArray();
        foreach (var kind in RuleOrder)
        {
            var rule = Rules[kind];
            rules.Add(new JsonObject
            {
                ["id"] = rule.Id,
                ["name"] = rule.Name,
                ["shortDescription"] = new JsonObject { ["text"] = rule.Description },
                ["helpUri"] = InformationUri
            });
        }

        var results = new JsonArray();
        foreach (var change in changes)
            results.Add(ToResult(change, lockFileUri));

        var document = new JsonObject
        {
            ["$schema"] = SchemaUri,
            ["version"] = "2.1.0",
            ["runs"] = new JsonArray(new JsonObject
            {
                ["tool"] = new JsonObject
                {
                    ["driver"] = new JsonObject
                    {
                        ["name"] = "LicenseLock",
                        ["version"] = toolVersion,
                        ["informationUri"] = InformationUri,
                        ["rules"] = rules
                    }
                },
                ["results"] = results
            })
        };

        return document.ToJsonString(WriteOptions) + Environment.NewLine;
    }

    private static JsonObject ToResult(PackageChange change, string lockFileUri)
    {
        var rule = Rules[change.Kind];
        var result = new JsonObject
        {
            ["ruleId"] = rule.Id,
            ["ruleIndex"] = Array.IndexOf(RuleOrder, change.Kind),
            ["level"] = Level(change.Severity),
            ["message"] = new JsonObject { ["text"] = Message(change) },
            ["locations"] = new JsonArray(new JsonObject
            {
                ["physicalLocation"] = new JsonObject
                {
                    ["artifactLocation"] = new JsonObject { ["uri"] = lockFileUri },
                    ["region"] = new JsonObject { ["startLine"] = 1 }
                }
            })
        };

        var properties = new JsonObject { ["package"] = change.Id };
        if (change.OldVersion is not null) properties["oldVersion"] = change.OldVersion;
        if (change.NewVersion is not null) properties["newVersion"] = change.NewVersion;
        if (change.OldLicense is not null) properties["oldLicense"] = change.OldLicense.Display;
        if (change.NewLicense is not null) properties["newLicense"] = change.NewLicense.Display;
        result["properties"] = properties;

        if (change.AcceptedReason is not null)
        {
            result["suppressions"] = new JsonArray(new JsonObject
            {
                ["kind"] = "external",
                ["status"] = "accepted",
                ["justification"] = change.AcceptedReason
            });
        }

        return result;
    }

    private static string Level(Severity severity) => severity switch
    {
        Severity.Fail => "error",
        Severity.Warning => "warning",
        _ => "note"
    };

    private static string Message(PackageChange change) =>
        change.Note is null ? Report.Headline(change) : $"{Report.Headline(change)}. {change.Note}";
}
