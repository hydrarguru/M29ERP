using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;
using M29.Contracts;

namespace M29.Client.Views;

public static class DisplayText
{
    public static readonly FuncValueConverter<string?, string> RoleConverter = new(Role);
    public static readonly FuncValueConverter<bool, string> ActiveConverter = new(Active);

    public static string Role(string? role) => role == Roles.Admin ? "Admin" : "Anställd";

    public static string Active(bool active) => active ? "Aktiv" : "Inaktiv";

    public static readonly FuncValueConverter<string?, string> OfferStatusConverter = new(OfferStatus);
    public static readonly FuncValueConverter<decimal, string> MoneyConverter = new(OfferMath.Sek);
    public static readonly FuncValueConverter<decimal, string> HoursConverter = new(TimeBudget.Hours);

    public static string OfferStatus(string? status) => status switch
    {
        Contracts.OfferStatus.Draft => "Utkast",
        Contracts.OfferStatus.Sent => "Skickad",
        Contracts.OfferStatus.Approved => "Godkänd",
        Contracts.OfferStatus.Rejected => "Avböjd",
        _ => status ?? "",
    };

    public static readonly FuncValueConverter<string?, string> ExtraWorkConverter = new(ExtraWork);

    public static string ExtraWork(string? status) => status switch
    {
        ExtraWorkStatus.Proposed => "Föreslagen",
        ExtraWorkStatus.Approved => "Godkänd",
        ExtraWorkStatus.Declined => "Avböjd",
        _ => status ?? "",
    };

    public static readonly FuncValueConverter<int, string?, bool> StepConverter = new((step, parameter) => step.ToString(CultureInfo.InvariantCulture) == parameter);

    public static readonly FuncValueConverter<string?, IBrush?> BudgetBrushConverter = new(level => Token(BudgetBrushKey(level)));

    public static string BudgetBrushKey(string? level) => level switch
    {
        BudgetLevel.Warning => "M29.WarningText",
        BudgetLevel.Over => "M29.DangerText",
        _ => "M29.TextMuted",
    };

    public static readonly FuncValueConverter<string?, Geometry?> IconConverter = new(key =>
        key is not null && Application.Current is { } app && app.TryGetResource(key, app.ActualThemeVariant, out var value) ? value as Geometry : null);

    public static IBrush? Token(string key) =>
        Application.Current is { } app && app.TryGetResource(key, app.ActualThemeVariant, out var value) ? value as IBrush : null;

    public static readonly FuncValueConverter<long, string> FileSizeConverter = new(FileSize);

    public static string FileSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{(bytes / 1024.0).ToString("0.#", OfferMath.SwedishNumbers)} kB",
        _ => $"{(bytes / 1048576.0).ToString("0.#", OfferMath.SwedishNumbers)} MB",
    };

    public static string RowKind(string kind) => kind == OfferRowKind.Labour ? "Arbete" : "Material";
}
