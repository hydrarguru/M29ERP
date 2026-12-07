using System.Net;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using M29.Client.Api;
using M29.Contracts;

namespace M29.Client.ViewModels;

public partial class LoginViewModel(IApiClient api, Action<UserDto> onLoggedIn, string? message = null) : ViewModelBase
{
    private readonly IApiClient _api = api;
    private readonly Action<UserDto> _onLoggedIn = onLoggedIn;

    public const string TooManyAttempts = "För många inloggningsförsök. Vänta en minut och försök igen.";

    public static LoginRequest? DevCredentials { get; set; }

    public bool HasDevLogin => DevCredentials is not null;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoginCommand))]
    public partial string Username { get; set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoginCommand))]
    public partial string Password { get; set; } = "";

    [ObservableProperty]
    public partial string? Error { get; set; } = message;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConnectionText), nameof(IsConnected), nameof(IsOffline), nameof(IsChecking))]
    public partial bool? IsOnline { get; set; }

    public string VersionText => AppVersion.Text;

    public bool IsConnected => IsOnline == true;

    public bool IsOffline => IsOnline == false;

    public bool IsChecking => IsOnline is null;

    public string ConnectionText => IsOnline switch
    {
        null => "Ansluter till servern…",
        true => "Ansluten till servern",
        false => "Servern kan inte nås",
    };

    [RelayCommand]
    private async Task CheckConnectionAsync()
    {
        IsOnline = await _api.IsServerReachableAsync();
    }

    [RelayCommand(CanExecute = nameof(CanLogin))]
    private async Task LoginAsync()
    {
        Error = null;
        Error = await ErrorMessages.RunAsync(async () =>
        {
            var login = await _api.LoginAsync(new LoginRequest(Username.Trim(), Password));
            _onLoggedIn(login.User);
        }, status => status switch
        {
            HttpStatusCode.Unauthorized => "Fel användarnamn eller lösenord.",
            HttpStatusCode.TooManyRequests => TooManyAttempts,
            HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout => ErrorMessages.Network,
            _ => null,
        });
    }

    [RelayCommand]
    private Task DevLoginAsync()
    {
        (Username, Password) = (DevCredentials!.Username, DevCredentials.Password);
        return LoginAsync();
    }

    private bool CanLogin() => !string.IsNullOrWhiteSpace(Username) && !string.IsNullOrEmpty(Password);
}
