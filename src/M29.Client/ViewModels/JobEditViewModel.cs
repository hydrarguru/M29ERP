using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using M29.Client.Api;
using M29.Contracts;

namespace M29.Client.ViewModels;

public partial class JobEditViewModel(IApiClient api, JobDto? existing, int? customerId, Action<JobDto?> close, Action<JobDto>? openOffers = null, Action<JobDto>? openFiles = null) : ViewModelBase
{
    private readonly IApiClient _api = api;
    private readonly JobDto? _existing = existing;
    private readonly int? _customerId = customerId;
    private readonly Action<JobDto?> _close = close;
    private readonly Action<JobDto>? _openOffers = openOffers;
    private readonly Action<JobDto>? _openFiles = openFiles;

    public ObservableCollection<CustomerDto> CustomerOptions { get; } = [];
    public ObservableCollection<CategoryDto> CategoryOptions { get; } = [];
    public ObservableCollection<UserDto> ResponsibleOptions { get; } = [];

    public bool CanChangeCustomer => _existing is null;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial CustomerDto? SelectedCustomer { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string Title { get; set; } = "";

    [ObservableProperty]
    public partial string? Description { get; set; }

    [ObservableProperty]
    public partial CategoryDto? SelectedCategory { get; set; }

    [ObservableProperty]
    public partial UserDto? SelectedResponsible { get; set; }

    [ObservableProperty]
    public partial DateTime? StartDate { get; set; }

    [ObservableProperty]
    public partial DateTime? DeliveryDate { get; set; }

    [ObservableProperty]
    public partial string? Error { get; set; }

    public const string ConflictMessage = "Uppdraget har ändrats av någon annan. Stäng och öppna det igen.";
    private static readonly CategoryDto NoCategory = new(0, "Ingen kategori");
    private static readonly UserDto NoResponsible = new(0, "", "Ingen ansvarig", Roles.Employee, true);

    public ObservableCollection<TimeEntryDto> TimeEntries { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HoursText), nameof(Level))]
    public partial JobHoursDto? Hours { get; set; }

    public string? HoursText => Hours switch
    {
        null => null,
        { BudgetHours: null } => $"Tid: {TimeBudget.Hours(Hours.ReportedHours)} (ingen godkänd offert)",
        { BudgetHours: 0 } => $"Tid: {TimeBudget.Hours(Hours.ReportedHours)} av {TimeBudget.Hours(0)}",
        { BudgetHours: { } budget } => $"Tid: {TimeBudget.Hours(Hours.ReportedHours)} av {TimeBudget.Hours(budget)} ({Math.Floor(Hours.ReportedHours / budget * 100)} %)",
    };

    public string Level => Hours?.Level ?? BudgetLevel.None;

    public string Heading => _existing is null ? "Nytt uppdrag" : $"Uppdrag {_existing.Number}";

    private bool _loaded;

    public async Task LoadAsync()
    {
        // The view reloads when it is shown again after the offers page; keep what the user has typed.
        if (!_loaded) await LoadFormAsync();
        if (_existing is not null) Error ??= await ErrorMessages.RunAsync(LoadHoursAsync);
    }

    private async Task LoadHoursAsync()
    {
        Hours = (await _api.GetJobHoursAsync(_existing!.Id)).FirstOrDefault();
        Replace(TimeEntries, await _api.GetTimeEntriesAsync(null, _existing.Id, null, null));
    }

    private async Task LoadFormAsync()
    {
        Error = await ErrorMessages.RunAsync(async () =>
        {
            var customers = await _api.GetCustomersAsync();
            var categories = await _api.GetCategoriesAsync();
            var users = await _api.GetUsersAsync(activeOnly: false);
            var responsibleId = _existing?.ResponsibleUserId;

            Replace(CustomerOptions, customers);
            Replace(CategoryOptions, [NoCategory, .. categories]);
            Replace(ResponsibleOptions, [NoResponsible, .. users.Where(u => u.Active || u.Id == responsibleId)]);

            var customerId = _existing?.CustomerId ?? _customerId;
            SelectedCustomer = CustomerOptions.FirstOrDefault(c => c.Id == customerId);
            SelectedCategory = CategoryOptions.FirstOrDefault(c => c.Id == (_existing?.CategoryId ?? 0));
            SelectedResponsible = ResponsibleOptions.FirstOrDefault(u => u.Id == (responsibleId ?? 0));
            if (_existing is null) return;
            Title = _existing.Title;
            Description = _existing.Description;
            StartDate = _existing.StartDate?.ToDateTime(TimeOnly.MinValue);
            DeliveryDate = _existing.DeliveryDate?.ToDateTime(TimeOnly.MinValue);
        });
        _loaded = Error is null;
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        Error = null;
        if (StartDate > DeliveryDate)
        {
            Error = "Leveransdatum kan inte vara före startdatum.";
            return;
        }

        var request = new SaveJobRequest(
            SelectedCustomer!.Id,
            Title.Trim(),
            string.IsNullOrWhiteSpace(Description) ? null : Description.Trim(),
            SelectedCategory is { Id: > 0 } category ? category.Id : null,
            SelectedResponsible is { Id: > 0 } user ? user.Id : null,
            StartDate is { } start ? DateOnly.FromDateTime(start) : null,
            DeliveryDate is { } delivery ? DateOnly.FromDateTime(delivery) : null);
        try
        {
            _close(_existing is null
                ? await _api.CreateJobAsync(request)
                : await _api.UpdateJobAsync(_existing.Id, new UpdateJobRequest(request, _existing.Version)));
        }
        catch (ApiException e) when (e.Status == System.Net.HttpStatusCode.Conflict)
        {
            Error = ConflictMessage;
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

    [RelayCommand(CanExecute = nameof(CanOpenOffers))]
    private void OpenOffers() => _openOffers!(_existing!);

    private bool CanOpenOffers() => _existing is not null && _openOffers is not null;

    [RelayCommand(CanExecute = nameof(CanOpenFiles))]
    private void OpenFiles() => _openFiles!(_existing!);

    private bool CanOpenFiles() => _existing is not null && _openFiles is not null;

    private bool CanSave() => SelectedCustomer is not null && !string.IsNullOrWhiteSpace(Title);
}
