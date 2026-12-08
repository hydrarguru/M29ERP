using System.Runtime.InteropServices.JavaScript;
using Avalonia;
using Avalonia.Browser;
using M29.Client;
using M29.Client.Browser;

internal sealed partial class Program
{
    private static Task Main(string[] args)
    {
        var origin = JSHost.GlobalThis.GetPropertyAsJSObject("location")!.GetPropertyAsString("origin");
        App.ThemeStore = new BrowserThemeStore();
        App.SessionStore = new BrowserSessionStore();
        App.ApiBaseAddress = new Uri(origin + "/");
        BrowserLogin.Attach();
        UnsavedChanges.Changed += hasUnsavedChanges => JSHost.GlobalThis.SetProperty("m29HasUnsavedChanges", hasUnsavedChanges);
        return BuildAvaloniaApp().WithInterFont().StartBrowserAppAsync("out");
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>();
}
