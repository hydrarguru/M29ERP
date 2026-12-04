using Avalonia.Controls;
using Avalonia.Threading;
using M29.Client.ViewModels;

namespace M29.Client.Views;

public partial class LoginView : UserControl
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(30);

    private readonly DispatcherTimer _poll = new() { Interval = PollInterval };

    public LoginView()
    {
        InitializeComponent();
        _poll.Tick += (_, _) => CheckConnection();
        Loaded += (_, _) =>
        {
            CheckConnection();
            _poll.Start();
        };
        Unloaded += (_, _) => _poll.Stop();
    }

    private void CheckConnection() => (DataContext as LoginViewModel)?.CheckConnectionCommand.Execute(null);
}
