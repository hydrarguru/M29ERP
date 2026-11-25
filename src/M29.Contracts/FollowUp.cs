namespace M29.Contracts;

public static class ExtraWorkStatus
{
    public const string Proposed = "Proposed";
    public const string Approved = "Approved";
    public const string Declined = "Declined";

    public static IReadOnlyList<string> All { get; } = [Proposed, Approved, Declined];
}

public record ExtraWorkDto(
    int Id,
    int JobId,
    string Description,
    decimal Hours,
    decimal Amount,
    string Status,
    int CreatedBy,
    string CreatedByName,
    DateTime CreatedAt,
    int Version);

public record SaveExtraWorkRequest(string Description, decimal Hours, decimal Amount);

public record UpdateExtraWorkRequest(SaveExtraWorkRequest Extra, int Version);

public record SetExtraWorkStatusRequest(string Status, int Version);

public record ClaimDto(
    int Id,
    int JobId,
    string Description,
    string Cause,
    string? Action,
    decimal Cost,
    int CreatedBy,
    string CreatedByName,
    DateTime CreatedAt,
    int Version);

public record SaveClaimRequest(string Description, string Cause, string? Action, decimal Cost);

public record UpdateClaimRequest(SaveClaimRequest Claim, int Version);

public record StatusEntryDto(
    int Id,
    int JobId,
    DateOnly Date,
    string Text,
    int AuthorId,
    string AuthorName,
    IReadOnlyList<string> Images,
    DateTime CreatedAt,
    int Version);

public record SaveStatusEntryRequest(DateOnly Date, string Text);

public record UpdateStatusEntryRequest(SaveStatusEntryRequest Entry, int Version);

public record StatusReportRequest(IReadOnlyList<int> EntryIds);
