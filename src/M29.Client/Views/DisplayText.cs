using Avalonia.Data.Converters;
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

    public static string RowKind(string kind) => kind == OfferRowKind.Labour ? "Arbete" : "Material";
}
