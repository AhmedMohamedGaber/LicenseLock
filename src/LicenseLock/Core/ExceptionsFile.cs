using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LicenseLock.Core;

/// <summary>One reviewed and accepted license change, read from the exceptions file.</summary>
/// <param name="Id">Package id, compared case-insensitively.</param>
/// <param name="Version">The version being accepted, or <see langword="null"/> to accept any version.</param>
/// <param name="Reason">Why the change is acceptable. Required, so every exception is auditable.</param>
/// <param name="Expires">Last day the exception applies, or <see langword="null"/> for no expiry.</param>
internal sealed record AcceptedException(string Id, string? Version, string Reason, DateOnly? Expires);

/// <summary>
/// The optional <c>licenselock.exceptions.json</c> file. It lets a team accept a specific
/// reviewed change without rewriting the baseline, and keeps the reason in version control.
/// </summary>
internal static class ExceptionsFile
{
    public const string DefaultFileName = "licenselock.exceptions.json";
    public const int CurrentVersion = 1;
    private const string DateFormat = "yyyy-MM-dd";

    private sealed record Dto(
        [property: JsonPropertyName("version")] int Version,
        [property: JsonPropertyName("exceptions")] List<EntryDto>? Exceptions);

    private sealed record EntryDto(
        [property: JsonPropertyName("id")] string? Id,
        [property: JsonPropertyName("version")] string? Version,
        [property: JsonPropertyName("reason")] string? Reason,
        [property: JsonPropertyName("expires")] string? Expires);

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    /// <summary>The default exceptions file location: next to the lock file.</summary>
    public static string DefaultPathFor(string lockPath) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(lockPath))!, DefaultFileName);

    /// <summary>Reads and validates an exceptions file.</summary>
    /// <exception cref="ScanException">The file is missing, malformed or contains an invalid entry.</exception>
    public static IReadOnlyList<AcceptedException> Read(string path)
    {
        if (!File.Exists(path))
            throw new ScanException($"Exceptions file '{path}' not found.");

        Dto? dto;
        try
        {
            dto = JsonSerializer.Deserialize<Dto>(File.ReadAllText(path), Options);
        }
        catch (JsonException ex)
        {
            throw new ScanException($"Could not parse exceptions file '{path}': {ex.Message}");
        }

        if (dto is null)
            throw new ScanException($"Exceptions file '{path}' is empty.");
        if (dto.Version > CurrentVersion)
            throw new ScanException(
                $"Exceptions file '{path}' uses format version {dto.Version}, but this licenselock only understands up to {CurrentVersion}. Upgrade licenselock.");

        var result = new List<AcceptedException>();
        var entries = dto.Exceptions ?? [];
        for (var i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            var where = $"Exceptions file '{path}', entry {i + 1}";
            if (string.IsNullOrWhiteSpace(e.Id))
                throw new ScanException($"{where}: 'id' is required.");
            if (string.IsNullOrWhiteSpace(e.Reason))
                throw new ScanException($"{where} ({e.Id}): 'reason' is required so the exception can be audited.");

            DateOnly? expires = null;
            if (!string.IsNullOrWhiteSpace(e.Expires))
            {
                if (!DateOnly.TryParseExact(e.Expires, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                    throw new ScanException($"{where} ({e.Id}): 'expires' must be a date like 2027-01-31.");
                expires = date;
            }

            var version = string.IsNullOrWhiteSpace(e.Version) ? null : e.Version.Trim();
            result.Add(new AcceptedException(e.Id.Trim(), version, e.Reason.Trim(), expires));
        }

        return result;
    }

    /// <summary>
    /// Applies the exceptions to a computed diff. A matching, unexpired exception turns a
    /// warning or failure into an accepted info entry. An expired exception is ignored and
    /// says so in the change note.
    /// </summary>
    /// <param name="changes">The diff produced by <see cref="DiffEngine"/>.</param>
    /// <param name="exceptions">Entries read from the exceptions file.</param>
    /// <param name="today">The current date, passed in so expiry is testable.</param>
    public static IReadOnlyList<PackageChange> Apply(
        IReadOnlyList<PackageChange> changes,
        IReadOnlyList<AcceptedException> exceptions,
        DateOnly today)
    {
        if (exceptions.Count == 0)
            return changes;

        var result = new List<PackageChange>(changes.Count);
        foreach (var change in changes)
        {
            if (change.Severity == Severity.Info)
            {
                result.Add(change);
                continue;
            }

            var match = exceptions.FirstOrDefault(e => Matches(e, change));
            if (match is null)
            {
                result.Add(change);
            }
            else if (match.Expires is { } expires && expires < today)
            {
                var expired = $"An exception for this change expired on {expires:yyyy-MM-dd}: {match.Reason}";
                result.Add(change with { Note = Join(change.Note, expired) });
            }
            else
            {
                var accepted = $"Accepted by exception: {match.Reason}";
                result.Add(change with
                {
                    Severity = Severity.Info,
                    Note = Join(change.Note, accepted),
                    AcceptedReason = match.Reason
                });
            }
        }

        return result;
    }

    private static bool Matches(AcceptedException exception, PackageChange change) =>
        string.Equals(exception.Id, change.Id, StringComparison.OrdinalIgnoreCase) &&
        (exception.Version is null ||
         string.Equals(exception.Version, change.NewVersion, StringComparison.OrdinalIgnoreCase));

    private static string Join(string? note, string addition) =>
        note is null ? addition : $"{note} {addition}";
}
