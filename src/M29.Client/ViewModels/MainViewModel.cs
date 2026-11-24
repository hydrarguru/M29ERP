using CommunityToolkit.Mvvm.ComponentModel;
using M29.Client.Api;
using M29.Contracts;

namespace M29.Client.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    public const string LoggedOutMessage = "Du har loggats ut. Logga in igen.";

    private readonly IApiClient _api;

    public MainViewModel(IApiClient api)
    {
        _api = api;
        _api.Unauthorized += OnUnauthorized;
        CurrentPage = new LoginViewModel(api, OnLoggedIn);
    }

    [ObservableProperty]
    public partial ViewModelBase CurrentPage { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAdmin))]
    public partial UserDto? CurrentUser { get; set; }

    public bool IsAdmin => CurrentUser?.Role == Roles.Admin;

    public void Navigate(ViewModelBase page) => CurrentPage = page;

    private void OnLoggedIn(UserDto user)
    {
        CurrentUser = user;
        CurrentPage = new BoardViewModel(_api, TimeProvider.System, _ => { });
    }

    private void OnUnauthorized()
    {
        CurrentUser = null;
        CurrentPage = new LoginViewModel(_api, OnLoggedIn, LoggedOutMessage);
    }
}
