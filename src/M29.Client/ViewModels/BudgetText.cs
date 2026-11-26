using M29.Contracts;

namespace M29.Client.ViewModels;

public static class BudgetText
{
    public static string? Describe(JobHoursDto? hours) => hours switch
    {
        null => null,
        { BudgetHours: null } => $"Tid: {TimeBudget.Hours(hours.ReportedHours)} (ingen godkänd offert)",
        { BudgetHours: 0 } => $"Tid: {TimeBudget.Hours(hours.ReportedHours)} av {TimeBudget.Hours(0)}",
        { BudgetHours: { } budget } => $"Tid: {TimeBudget.Hours(hours.ReportedHours)} av {TimeBudget.Hours(budget)} ({Math.Floor(hours.ReportedHours / budget * 100)} %)",
    };

    public static double? Percent(JobHoursDto? hours) =>
        hours?.BudgetHours is > 0 and { } budget ? Math.Min(100, (double)(hours.ReportedHours / budget * 100)) : null;
}
