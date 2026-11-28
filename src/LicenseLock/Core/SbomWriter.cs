using System.Text.Json;
using System.Text.Json.Nodes;

namespace LicenseLock.Core;

/// <summary>
/// Writes the restore graph as a CycloneDX 1.5 JSON bill of materials. The output has no
/// timestamp or serial number, so the same restore graph always produces the same file.
/// It lists components only; it does not describe the dependency tree between them.
/// </summary>
internal static class SbomWriter
{
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    /// <summary>Package URL for a NuGet package, e.g. <c>pkg:nuget/Newtonsoft.Json@13.0.3</c>.</summary>
    internal static string PackageUrl(string id, string version) =>
        $"pkg:nuget/{Uri.EscapeDataString(id)}@{Uri.EscapeDataString(version)}";

    /// <summary>Builds the CycloneDX document.</summary>
    /// <param name="packages">The resolved packages, already sorted.</param>
    /// <param name="toolVersion">The licenselock version, recorded as the generating tool.</param>
    public static string Render(IReadOnlyList<ResolvedPackage> packages, string toolVersion)
    {
        var components = new JsonArray();
        foreach (var package in packages)
        {
            var purl = PackageUrl(package.Id, package.Version);
            var component = new JsonObject
            {
                ["type"] = "library",
                ["bom-ref"] = purl,
                ["name"] = package.Id,
                ["version"] = package.Version,
                ["purl"] = purl
            };

            var licenses = Licenses(package.License);
            if (licenses is not null)
                component["licenses"] = licenses;

            components.Add(component);
        }

        var document = new JsonObject
        {
            ["bomFormat"] = "CycloneDX",
            ["specVersion"] = "1.5",
            ["version"] = 1,
            ["metadata"] = new JsonObject
            {
                ["tools"] = new JsonObject
                {
                    ["components"] = new JsonArray(new JsonObject
                    {
                        ["type"] = "application",
                        ["name"] = "licenselock",
                        ["version"] = toolVersion
                    })
                }
            },
            ["components"] = components
        };

        return document.ToJsonString(WriteOptions) + Environment.NewLine;
    }

    private static JsonArray? Licenses(LicenseInfo license)
    {
        switch (license.Kind)
        {
            case LicenseKind.Spdx:
                // An expression covers both a single id and compound forms like (MIT OR Apache-2.0).
                return new JsonArray(new JsonObject { ["expression"] = license.Value });
            case LicenseKind.File:
                return new JsonArray(new JsonObject
                {
                    ["license"] = new JsonObject { ["name"] = $"Embedded license file: {license.Value}" }
                });
            case LicenseKind.Url:
                var entry = new JsonObject { ["name"] = "Custom license (see URL)" };
                if (Uri.TryCreate(license.Value, UriKind.Absolute, out var uri) &&
                    uri.Scheme is "http" or "https")
                    entry["url"] = uri.AbsoluteUri;
                return new JsonArray(new JsonObject { ["license"] = entry });
            default:
                return null;
        }
    }
}
