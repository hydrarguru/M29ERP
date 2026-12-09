using M29.Client.Api;
using M29.Client.Theme;
using M29.Client.ViewModels;
using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;
using Microsoft.JSInterop;

namespace M29.Web.Services;

public sealed class WebApp
{
    private const string SessionKey = "m29.session";
    private const string ThemeKey = "m29.theme";

    private WebApp(MainViewModel main) => Main = main;

    public MainViewModel Main { get; }

    public static async Task<WebApp> CreateAsync(Uri apiAddress, string? clientAddress, IJSRuntime js, ProtectedLocalStorage protectedStorage, Func<Action, Task> onUiThread)
    {
        var session = new PrimedStore(await ReadSessionAsync(protectedStorage), value => _ = WriteSessionAsync(protectedStorage, value));
        var storedTheme = await js.InvokeAsync<string?>("localStorage.getItem", ThemeKey);
        var themeStore = new PrimedStore(storedTheme, value => _ = js.InvokeVoidAsync("localStorage.setItem", ThemeKey, value));
        var systemIsDark = await js.InvokeAsync<bool>("m29.systemIsDark");
        var theme = new ThemeService(themeStore, variant => _ = js.InvokeVoidAsync("m29.setTheme", ThemeAttribute.From(variant)), () => systemIsDark);
        theme.Load();

        var busy = new BusyTracker { InnerHandler = new HttpClientHandler() };
        var api = new HttpApiClient(CreateApiHttp(apiAddress, clientAddress, busy), session);
        var main = new MainViewModel(api, theme);
        busy.Changed += () => _ = onUiThread(() => main.ShowBusy(busy.IsBusy, busy.Percent));
        return new WebApp(main);
    }

    public static HttpClient CreateApiHttp(Uri apiAddress, string? clientAddress, HttpMessageHandler handler)
    {
        var http = new HttpClient(handler) { BaseAddress = apiAddress };
        // The API limits logins per client address, and every call reaches it from this server.
        if (clientAddress is not null) http.DefaultRequestHeaders.Add("X-Forwarded-For", clientAddress);
        return http;
    }

    public void Shutdown() => Main.Shutdown();

    private static async Task<string?> ReadSessionAsync(ProtectedLocalStorage storage)
    {
        try
        {
            var result = await storage.GetAsync<string>(SessionKey);
            return result.Success ? result.Value : null;
        }
        catch (Exception ex) when (ex is System.Security.Cryptography.CryptographicException or JSException or InvalidOperationException)
        {
            return null;
        }
    }

    private static async Task WriteSessionAsync(ProtectedLocalStorage storage, string? value)
    {
        try
        {
            if (value is null) await storage.DeleteAsync(SessionKey);
            else await storage.SetAsync(SessionKey, value);
        }
        catch (Exception ex) when (ex is JSDisconnectedException or InvalidOperationException)
        {
            // The circuit is already gone, so there is no browser left to write to.
        }
    }
}
