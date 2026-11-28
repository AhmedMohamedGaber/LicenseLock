using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LicenseLock.Core;

/// <summary>A documented recent license change, used to catch changes that never touch the nuspec license field.</summary>
public sealed record KnownCase(
    string Id,
    string MinVersion,
    LicenseCategory Category,
    string License,
    string Note,
    string Source);

public static class KnownCases
{
    public static readonly IReadOnlyList<KnownCase> All = Load();

    private static IReadOnlyList<KnownCase> Load()
    {
        var assembly = typeof(KnownCases).Assembly;
        using var stream = assembly.GetManifestResourceStream("LicenseLock.known-cases.json")
            ?? throw new InvalidOperationException("Embedded resource 'known-cases.json' is missing.");

        var cases = JsonSerializer.Deserialize<List<KnownCaseDto>>(stream, SerializerOptions)
            ?? new List<KnownCaseDto>();

        return cases
            .Where(c => c.Id is not null && c.MinVersion is not null)
            .Select(c => new KnownCase(
                c.Id!,
                c.MinVersion!,
                Enum.TryParse<LicenseCategory>(c.Category, ignoreCase: true, out var category)
                    ? category
                    : LicenseCategory.Unknown,
                c.License ?? "",
                c.Note ?? "",
                c.Source ?? ""))
            .ToList();
    }

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip
    };

    /// <summary>
    /// Returns the known case that starts applying at <paramref name="newVersion"/>,
    /// i.e. the old version is below the threshold and the new one is at or above it.
    /// </summary>
    public static KnownCase? FindTransition(string packageId, string? oldVersion, string newVersion)
    {
        if (!SemanticVersion.TryParse(newVersion, out var to))
            return null;

        SemanticVersion from = default;
        var hasFrom = SemanticVersion.TryParse(oldVersion, out from);

        foreach (var knownCase in All)
        {
            if (!string.Equals(knownCase.Id, packageId, StringComparison.OrdinalIgnoreCase))
                continue;
            if (!SemanticVersion.TryParse(knownCase.MinVersion, out var threshold))
                continue;
            if (to < threshold)
                continue;
            if (hasFrom && from >= threshold)
                continue; // already on the changed side before this update
            return knownCase;
        }
        return null;
    }

    private sealed class KnownCaseDto
    {
        [JsonPropertyName("id")] public string? Id { get; set; }
        [JsonPropertyName("minVersion")] public string? MinVersion { get; set; }
        [JsonPropertyName("category")] public string? Category { get; set; }
        [JsonPropertyName("license")] public string? License { get; set; }
        [JsonPropertyName("note")] public string? Note { get; set; }
        [JsonPropertyName("source")] public string? Source { get; set; }
    }
}
