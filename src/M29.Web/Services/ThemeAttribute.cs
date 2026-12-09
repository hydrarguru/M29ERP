using Avalonia.Styling;

namespace M29.Web.Services;

public static class ThemeAttribute
{
    public static string? From(ThemeVariant variant) =>
        variant == ThemeVariant.Light ? "light" : variant == ThemeVariant.Dark ? "dark" : null;
}
