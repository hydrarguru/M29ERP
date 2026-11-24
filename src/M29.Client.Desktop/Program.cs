using Avalonia;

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

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
