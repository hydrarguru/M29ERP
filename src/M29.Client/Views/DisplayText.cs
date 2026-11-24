using Avalonia.Data.Converters;
using M29.Contracts;

namespace M29.Client.Views;

public static class DisplayText
{
    public static readonly FuncValueConverter<string?, string> RoleConverter = new(Role);
    public static readonly FuncValueConverter<bool, string> ActiveConverter = new(Active);

    public static string Role(string? role) => role == Roles.Admin ? "Admin" : "Anställd";

    public static string Active(bool active) => active ? "Aktiv" : "Inaktiv";
}
