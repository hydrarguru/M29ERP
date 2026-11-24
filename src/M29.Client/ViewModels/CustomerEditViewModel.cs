using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using M29.Client.Api;
using M29.Contracts;

namespace M29.Client.ViewModels;

public partial class CustomerEditViewModel : ViewModelBase
{
    private readonly IApiClient _api;
    private readonly CustomerDto? _existing;
    private readonly Action<CustomerDto?> _close;

    public CustomerEditViewModel(IApiClient api, CustomerDto? existing, Action<CustomerDto?> close)
    {
        _api = api;
        _existing = existing;
        _close = close;
        if (existing is null) return;
        Name = existing.Name;
        OrgNo = existing.OrgNo;
        ContactPerson = existing.ContactPerson;
        Email = existing.Email;
        Phone = existing.Phone;
        Address = existing.Address;
    }

    public string Heading => _existing is null ? "Ny kund" : $"Kund {_existing.Number}";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string Name { get; set; } = "";

    [ObservableProperty]
    public partial string? OrgNo { get; set; }

    [ObservableProperty]
    public partial string? ContactPerson { get; set; }

    [ObservableProperty]
    public partial string? Email { get; set; }

    [ObservableProperty]
    public partial string? Phone { get; set; }

    [ObservableProperty]
    public partial string? Address { get; set; }

    [ObservableProperty]
    public partial string? Error { get; set; }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        Error = null;
        try
        {
            var saved = await _api.SaveCustomerAsync(_existing?.Id,
                new SaveCustomerRequest(Name.Trim(), Blank(OrgNo), Blank(ContactPerson), Blank(Email), Blank(Phone), Blank(Address)));
            _close(saved);
        }
        catch (ApiException)
        {
            Error = ErrorMessages.Unexpected;
        }
        catch (HttpRequestException)
        {
            Error = ErrorMessages.Network;
        }
    }

    [RelayCommand]
    private void Cancel() => _close(null);

    private bool CanSave() => !string.IsNullOrWhiteSpace(Name);

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
