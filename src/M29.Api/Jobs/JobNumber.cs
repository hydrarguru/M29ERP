namespace M29.Api.Jobs;

public static class JobNumber
{
    internal static readonly TimeZoneInfo Stockholm = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    public static string YearMonth(DateTimeOffset utcNow) => TimeZoneInfo.ConvertTime(utcNow, Stockholm).ToString("yyMM");

    public static string Format(int customerNumber, string yearMonth, int seq) => $"{customerNumber}-{yearMonth}-{seq:D2}";
}
