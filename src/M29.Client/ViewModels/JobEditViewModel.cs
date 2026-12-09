using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using M29.Client.Api;
using M29.Contracts;

namespace M29.Client.ViewModels;

public partial class JobEditViewModel(IApiClient api, JobDto? existing, int? customerId, Action<JobDto?> close, Action<JobTab>? showTab = null, bool isAdmin = false) : ViewModelBase, IJobPage, IUnsavedGuard
{
    private readonly IApiClient _api = api;
    private readonly JobDto? _existing = existing;
    private readonly int? _customerId = customerId;
    private readonly Action<JobDto?> _close = close;
    private readonly Action<JobTab>? _showTab = showTab;
    private readonly bool _isAdmin = isAdmin;

    public JobDto? Job => _existing;

    public JobTab Tab => JobTab.Overview;

    [RelayCommand(CanExecute = nameof(CanShowTab))]
    private void ShowTab(JobTab tab) => _showTab!(tab);

    private bool CanShowTab(JobTab tab) => _existing is not null && _showTab is not null;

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
    [NotifyPropertyChangedFor(nameof(HoursText), nameof(Level), nameof(BudgetPercent))]
    public partial JobHoursDto? Hours { get; set; }

    public string? HoursText => BudgetText.Describe(Hours);

    public string Level => Hours?.Level ?? BudgetLevel.None;

    public double? BudgetPercent => BudgetText.Percent(Hours);

    public string Heading => _existing is null ? "Nytt uppdrag" : $"Uppdrag {_existing.Number}";

    private static readonly string[] FormFields =
    [
        nameof(SelectedCustomer), nameof(Title), nameof(Description), nameof(SelectedCategory),
        nameof(SelectedResponsible), nameof(StartDate), nameof(DeliveryDate),
    ];

    private bool _loaded;
    private bool _formLoaded;
    private TaskCompletionSource<bool>? _leaving;

    [ObservableProperty]
    public partial bool IsDirty { get; set; }

    [ObservableProperty]
    public partial bool HasLeavePrompt { get; set; }

    public bool HasUnsavedChanges => IsDirty && !IsArchived;

    partial void OnIsDirtyChanged(bool value) => UnsavedChanges.Set(value);

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_formLoaded && e.PropertyName is { } name && FormFields.Contains(name)) IsDirty = true;
    }

    public Task<bool> ConfirmLeaveAsync()
    {
        if (!HasUnsavedChanges) return Task.FromResult(true);
        _leaving?.TrySetResult(false);
        _leaving = new TaskCompletionSource<bool>();
        HasLeavePrompt = true;
        return _leaving.Task;
    }

    [RelayCommand]
    private void LeaveAnyway() => ResolveLeaving(true);

    [RelayCommand]
    private void Stay() => ResolveLeaving(false);

    private void ResolveLeaving(bool leave)
    {
        HasLeavePrompt = false;
        var leaving = _leaving;
        _leaving = null;
        leaving?.TrySetResult(leave);
    }

    public async Task LoadAsync()
    {
        // The view reloads when it is shown again after the offers page; keep what the user has typed.
        if (!_loaded) await LoadFormAsync();
        if (_existing is not null && _loaded) Error = await ErrorMessages.RunAsync(LoadHoursAsync);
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
            var customerId = _existing?.CustomerId ?? _customerId;

            Replace(CustomerOptions, customers.Where(c => !c.Archived || c.Id == customerId));
            Replace(CategoryOptions, [NoCategory, .. categories]);
            Replace(ResponsibleOptions, [NoResponsible, .. users.Where(u => u.Active || u.Id == responsibleId)]);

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
        IsDirty = false;
        _formLoaded = _loaded;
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
            var saved = _existing is null
                ? await _api.CreateJobAsync(request)
                : await _api.UpdateJobAsync(_existing.Id, new UpdateJobRequest(request, _existing.Version));
            IsDirty = false;
            _close(saved);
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


    private bool CanSave() => SelectedCustomer is not null && !string.IsNullOrWhiteSpace(Title) && !IsArchived;

    public const string DeleteRefusedMessage = "Uppdraget kan inte raderas eftersom det har tidrader eller en godkänd offert. Arkivera det i stället.";

    public bool IsArchived => _existing?.Archived == true;

    public bool CanArchive => _existing is not null && !IsArchived;

    public bool CanDelete => _isAdmin && _existing is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DeleteLabel))]
    public partial bool ConfirmingDelete { get; set; }

    public string DeleteLabel => ConfirmingDelete ? "Radera permanent?" : "Radera";

    public const string DeleteFolderFailedMessage = "Nextcloud svarar inte, så uppdraget raderades inte. Försök igen, eller radera utan att ta bort mappen.";

    [ObservableProperty]
    public partial bool DeleteFolder { get; set; }

    [RelayCommand(CanExecute = nameof(CanArchive))]
    private Task ArchiveAsync() => ChangeAsync(() => _api.ArchiveJobAsync(_existing!.Id, _existing.Version), ConflictMessage);

    [RelayCommand(CanExecute = nameof(IsArchived))]
    private Task RestoreAsync() => ChangeAsync(() => _api.RestoreJobAsync(_existing!.Id, _existing.Version), ConflictMessage);

    [RelayCommand(CanExecute = nameof(CanDelete))]
    private async Task DeleteAsync()
    {
        if (!ConfirmingDelete)
        {
            ConfirmingDelete = true;
            return;
        }

        ConfirmingDelete = false;
        Error = await ErrorMessages.RunAsync(() => _api.DeleteJobAsync(_existing!.Id, DeleteFolder), status => status switch
        {
            System.Net.HttpStatusCode.Conflict => DeleteRefusedMessage,
            System.Net.HttpStatusCode.BadGateway => DeleteFolderFailedMessage,
            _ => null,
        });
        if (Error is null) CloseClean();
    }

    private async Task ChangeAsync(Func<Task> action, string conflictMessage)
    {
        Error = await ErrorMessages.RunAsync(action, status => status == System.Net.HttpStatusCode.Conflict ? conflictMessage : null);
        if (Error is null) CloseClean();
    }

    private void CloseClean()
    {
        IsDirty = false;
        _close(null);
    }
}
