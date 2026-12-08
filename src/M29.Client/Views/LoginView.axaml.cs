using Avalonia.Controls;
using Avalonia.Threading;
using M29.Client.ViewModels;

namespace M29.Client.Views;

public partial class LoginView : UserControl
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(30);

    public static event Action<LoginViewModel>? Shown;

    public static event Action<LoginViewModel>? Hidden;

    private readonly DispatcherTimer _poll = new() { Interval = PollInterval };

    public LoginView()
    {
        InitializeComponent();
        _poll.Tick += (_, _) => CheckConnection();
        Loaded += (_, _) =>
        {
            CheckConnection();
            _poll.Start();
            if (DataContext is LoginViewModel login) Shown?.Invoke(login);
        };
        Unloaded += (_, _) =>
        {
            _poll.Stop();
            if (DataContext is LoginViewModel login) Hidden?.Invoke(login);
        };
    }

    private void CheckConnection() => (DataContext as LoginViewModel)?.CheckConnectionCommand.Execute(null);
}
