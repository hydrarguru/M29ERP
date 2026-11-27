namespace M29.Contracts;

public static class BudgetLevel
{
    public const string None = "None";
    public const string Ok = "Ok";
    public const string Warning = "Warning";
    public const string Over = "Over";
}

public static class TimeBudget
{
    public const decimal WarningRatio = 0.8m;

    public static string Level(decimal reported, decimal? budget) => budget switch
    {
        null => BudgetLevel.None,
        0 => reported > 0 ? BudgetLevel.Over : BudgetLevel.Ok,
        { } hours when reported >= hours => BudgetLevel.Over,
        { } hours when reported >= hours * WarningRatio => BudgetLevel.Warning,
        _ => BudgetLevel.Ok,
    };

    public static decimal? Budget(decimal? offered, decimal extra) => offered + extra;

    public static string Hours(decimal value) => value.ToString("N2", OfferMath.SwedishNumbers) + " h";
}

public record TimeEntryDto(
    int Id,
    int UserId,
    string UserName,
    int JobId,
    string JobNumber,
    string JobTitle,
    DateOnly Date,
    decimal Hours,
    string Activity,
    string? Comment,
    int Version);

public record SaveTimeEntryRequest(int? UserId, int JobId, DateOnly Date, decimal Hours, string Activity, string? Comment);

public record UpdateTimeEntryRequest(SaveTimeEntryRequest Entry, int Version);

public record JobHoursDto(int JobId, decimal ReportedHours, decimal? OfferedHours, decimal ExtraHours, decimal? BudgetHours, string Level);

public record ActivityDto(int Id, string Name);
