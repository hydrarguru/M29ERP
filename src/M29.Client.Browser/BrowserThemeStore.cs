using System.Runtime.InteropServices.JavaScript;
using M29.Client.Theme;

namespace M29.Client.Browser;

internal sealed partial class BrowserThemeStore : IThemeStore
{
    public string? Load() => GetTheme();

    public void Save(string value) => SetTheme(value);

    [JSImport("globalThis.m29GetTheme")]
    private static partial string? GetTheme();

    [JSImport("globalThis.m29SetTheme")]
    private static partial void SetTheme(string value);
}
