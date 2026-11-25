using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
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
    [NotifyCanExecuteChangedFor(nameof(ShowAdminCommand))]
    public partial UserDto? CurrentUser { get; set; }

    public bool IsAdmin => CurrentUser?.Role == Roles.Admin;

    public void Navigate(ViewModelBase page) => CurrentPage = page;

    [RelayCommand]
    private void ShowBoard() => CurrentPage = new BoardViewModel(_api, TimeProvider.System, OpenJobFrom);

    [RelayCommand]
    private void ShowCustomers()
    {
        CustomerListViewModel? list = null;
        list = new CustomerListViewModel(_api,
            customer => CurrentPage = new CustomerEditViewModel(_api, customer, _ => CurrentPage = list!),
            (job, customerId) => CurrentPage = new JobEditViewModel(_api, job, customerId, _ => CurrentPage = list!, OpenOffers, OpenFiles, OpenFollowUp));
        CurrentPage = list;
    }

    [RelayCommand]
    private void ShowTime() => CurrentPage = new TimeReportViewModel(_api, CurrentUser!, TimeProvider.System);

    [RelayCommand(CanExecute = nameof(IsAdmin))]
    private void ShowAdmin() => CurrentPage = new AdminViewModel(_api);

    [RelayCommand]
    private void Logout()
    {
        _api.Logout();
        CurrentUser = null;
        CurrentPage = new LoginViewModel(_api, OnLoggedIn);
    }

    private void OpenJobFrom(JobDto? job)
    {
        var back = CurrentPage;
        CurrentPage = new JobEditViewModel(_api, job, null, _ => CurrentPage = back, OpenOffers, OpenFiles, OpenFollowUp);
    }

    private void OpenOffers(JobDto job)
    {
        var back = CurrentPage;
        CurrentPage = new OffersViewModel(_api, job, IsAdmin, () => CurrentPage = back);
    }

    private void OpenFiles(JobDto job)
    {
        var back = CurrentPage;
        CurrentPage = new FilesViewModel(_api, job, () => CurrentPage = back);
    }

    private void OpenFollowUp(JobDto job)
    {
        var back = CurrentPage;
        CurrentPage = new FollowUpViewModel(_api, job, CurrentUser!, () => CurrentPage = back);
    }

    private void OnLoggedIn(UserDto user)
    {
        CurrentUser = user;
        ShowBoard();
    }

    private void OnUnauthorized()
    {
        CurrentUser = null;
        CurrentPage = new LoginViewModel(_api, OnLoggedIn, LoggedOutMessage);
    }
}
