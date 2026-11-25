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
