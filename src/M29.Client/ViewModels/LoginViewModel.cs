using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using M29.Client.Api;
using M29.Contracts;

namespace M29.Client.ViewModels;

public partial class LoginViewModel(IApiClient api, Action<UserDto> onLoggedIn, string? message = null) : ViewModelBase
{
    private readonly IApiClient _api = api;
    private readonly Action<UserDto> _onLoggedIn = onLoggedIn;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoginCommand))]
    public partial string Email { get; set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoginCommand))]
    public partial string Password { get; set; } = "";

    [ObservableProperty]
    public partial string? Error { get; set; } = message;

    [RelayCommand(CanExecute = nameof(CanLogin))]
    private async Task LoginAsync()
    {
        Error = null;
        try
        {
            var login = await _api.LoginAsync(new LoginRequest(Email.Trim(), Password));
            _onLoggedIn(login.User);
        }
        catch (ApiException e) when (e.Status == System.Net.HttpStatusCode.Unauthorized)
        {
            Error = "Fel e-post eller lösenord.";
        }
        catch (HttpRequestException)
        {
            Error = "Kunde inte nå servern.";
        }
    }

    private bool CanLogin() => !string.IsNullOrWhiteSpace(Email) && !string.IsNullOrEmpty(Password);
}
