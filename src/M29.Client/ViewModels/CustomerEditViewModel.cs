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

    public const string DeleteRefusedMessage = "Kunden har uppdrag och kan inte raderas. Arkivera kunden i stället.";

    private readonly bool _isAdmin;

    public CustomerEditViewModel(IApiClient api, CustomerDto? existing, Action<CustomerDto?> close, bool isAdmin = false)
    {
        _api = api;
        _existing = existing;
        _close = close;
        _isAdmin = isAdmin;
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

    public bool IsArchived => _existing?.Archived == true;

    public bool CanArchive => _existing is not null && !IsArchived;

    public bool CanDelete => _isAdmin && _existing is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DeleteLabel))]
    public partial bool ConfirmingDelete { get; set; }

    public string DeleteLabel => ConfirmingDelete ? "Radera permanent?" : "Radera";

    [RelayCommand(CanExecute = nameof(CanArchive))]
    private Task ArchiveAsync() => ChangeAsync(() => _api.ArchiveCustomerAsync(_existing!.Id));

    [RelayCommand(CanExecute = nameof(IsArchived))]
    private Task RestoreAsync() => ChangeAsync(() => _api.RestoreCustomerAsync(_existing!.Id));

    [RelayCommand(CanExecute = nameof(CanDelete))]
    private async Task DeleteAsync()
    {
        if (!ConfirmingDelete)
        {
            ConfirmingDelete = true;
            return;
        }

        ConfirmingDelete = false;
        await ChangeAsync(() => _api.DeleteCustomerAsync(_existing!.Id));
    }

    private async Task ChangeAsync(Func<Task> action)
    {
        Error = await ErrorMessages.RunAsync(action, status => status == System.Net.HttpStatusCode.Conflict ? DeleteRefusedMessage : null);
        if (Error is null) _close(null);
    }

    private bool CanSave() => !string.IsNullOrWhiteSpace(Name);

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
