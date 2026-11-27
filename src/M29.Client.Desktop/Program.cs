using Avalonia;
using M29.Client.ViewModels;
using M29.Contracts;

namespace M29.Client.Desktop;

internal sealed class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (Environment.GetEnvironmentVariable("M29_API_URL") is { Length: > 0 } url)
        {
            App.ApiBaseAddress = new Uri(url.EndsWith('/') ? url : url + "/");
        }

#if DEBUG
        if (Environment.GetEnvironmentVariable("M29_DEV_USERNAME") is { Length: > 0 } username
            && Environment.GetEnvironmentVariable("M29_DEV_PASSWORD") is { Length: > 0 } password)
        {
            LoginViewModel.DevCredentials = new LoginRequest(username, password);
        }
#endif

        App.ThemeStore = new FileThemeStore();
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
