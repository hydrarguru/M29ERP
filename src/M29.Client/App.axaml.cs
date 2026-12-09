using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using M29.Client.Api;
using M29.Client.Theme;
using M29.Client.ViewModels;
using M29.Client.Views;

namespace M29.Client;

public partial class App : Application
{
    public static IThemeStore ThemeStore { get; set; } = new MemoryThemeStore();

    public static ISessionStore? SessionStore { get; set; }

    public static Uri ApiBaseAddress { get; set; } = new("http://localhost:5080/");

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
#if DEBUG
        this.AttachDeveloperTools();
#endif
    }

    private void OnAboutClick(object? sender, EventArgs e)
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { MainWindow: { } owner }) _ = new AboutWindow().ShowDialog(owner);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        var theme = new ThemeService(ThemeStore, variant => RequestedThemeVariant = variant,
            () => PlatformSettings?.GetColorValues().ThemeVariant == Avalonia.Platform.PlatformThemeVariant.Dark);
        theme.Load();
        var busy = new BusyTracker { InnerHandler = new HttpClientHandler() };
        var main = new MainViewModel(new HttpApiClient(new HttpClient(busy) { BaseAddress = ApiBaseAddress }, SessionStore), theme);
        busy.Changed += () => Dispatcher.UIThread.Post(() => main.ShowBusy(busy.IsBusy, busy.Percent));
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow
            {
                DataContext = main
            };
        }
        else if (ApplicationLifetime is IActivityApplicationLifetime singleViewFactoryApplicationLifetime)
        {
            singleViewFactoryApplicationLifetime.MainViewFactory = () => new MainView { DataContext = main };
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime singleViewPlatform)
        {
            singleViewPlatform.MainView = new MainView
            {
                DataContext = main
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}