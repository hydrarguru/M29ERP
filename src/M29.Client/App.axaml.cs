using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using M29.Client.Api;
using M29.Client.ViewModels;
using M29.Client.Views;

namespace M29.Client;

public partial class App : Application
{
    public static Uri ApiBaseAddress { get; set; } = new("http://localhost:5080/");

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
#if DEBUG
        this.AttachDeveloperTools();
#endif
    }

    public override void OnFrameworkInitializationCompleted()
    {
        var main = new MainViewModel(new HttpApiClient(new HttpClient { BaseAddress = ApiBaseAddress }));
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