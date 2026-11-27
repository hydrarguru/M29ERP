using System.Collections.ObjectModel;
using System.Net;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using M29.Client.Api;
using M29.Contracts;

namespace M29.Client.ViewModels;

public partial class TimeReportViewModel : ViewModelBase
{
    public const string ConflictMessage = "Tidraden har ändrats av någon annan. Dagen har laddats om.";
    public const string NotFoundMessage = "Raden finns inte längre. Dagen har laddats om.";
    public const string BadRequestMessage = "Kontrollera uppdrag, timmar och aktivitet. Högst 24 timmar per dag och inget datum framåt i tiden.";

    private readonly IApiClient _api;
    private readonly TimeProvider _time;
    private readonly UserDto _currentUser;
    private bool _loaded;
    private int _reloads;

    public TimeReportViewModel(IApiClient api, UserDto currentUser, TimeProvider time)
    {
        _api = api;
        _currentUser = currentUser;
        _time = time;
        Date = Today;
    }

    public DateTime Today => _time.GetLocalNow().Date;

    public bool CanPickPerson => _currentUser.Role == Roles.Admin;

    public ObservableCollection<UserDto> People { get; } = [];
    public ObservableCollection<JobDto> JobOptions { get; } = [];
    public ObservableCollection<string> ActivityOptions { get; } = [];
    public ObservableCollection<TimeEntryDto> Entries { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextDayCommand))]
    public partial DateTime Date { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial UserDto? SelectedPerson { get; set; }

    [ObservableProperty] public partial decimal DayTotal { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial JobDto? SelectedJob { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial decimal? Hours { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string Activity { get; set; } = "";

    [ObservableProperty] public partial string? Comment { get; set; }
    [ObservableProperty] public partial TimeEntryDto? Editing { get; set; }
    [ObservableProperty] public partial string? Error { get; set; }

    public async Task LoadAsync()
    {
        if (!_loaded)
        {
            Error = await ErrorMessages.RunAsync(async () =>
            {
                var jobs = await _api.GetJobsAsync(null);
                var activities = await _api.GetActivitiesAsync();
                IReadOnlyList<UserDto> people = CanPickPerson ? await _api.GetUsersAsync(activeOnly: true) : [_currentUser];
                Replace(JobOptions, jobs);
                Replace(ActivityOptions, activities.Select(a => a.Name));
                Week = new WeekGridViewModel(_api, _time, jobs, activities) { Person = _currentUser };
                Replace(People, people);
                SelectedPerson = People.FirstOrDefault(p => p.Id == _currentUser.Id) ?? People.FirstOrDefault();
            });
            if (Error is not null) return;
            _loaded = true;
        }

        await ReloadAsync(null);
    }

    partial void OnDateChanged(DateTime value) => ReloadIfLoaded();

    partial void OnSelectedPersonChanged(UserDto? value)
    {
        if (Week is not null)
        {
            Week.Person = value;
            if (ShowWeek) _ = Week.LoadAsync();
        }

        ReloadIfLoaded();
    }

    [ObservableProperty] public partial WeekGridViewModel? Week { get; set; }

    [ObservableProperty] public partial bool ShowWeek { get; set; }

    [RelayCommand]
    private async Task ShowDayAsync()
    {
        ShowWeek = false;
        await ReloadAsync(null);
    }

    [RelayCommand]
    private async Task ShowWeekViewAsync()
    {
        ShowWeek = true;
        if (Week is not null) await Week.LoadAsync();
    }

    private async void ReloadIfLoaded()
    {
        if (!_loaded) return;
        if (Editing is not null) ClearForm();
        await ReloadAsync(null);
    }

    private async Task ReloadAsync(string? notice)
    {
        var reload = ++_reloads;
        IReadOnlyList<TimeEntryDto> entries = [];
        var error = await ErrorMessages.RunAsync(async () =>
        {
            if (SelectedPerson is not { } person) return;
            var day = DateOnly.FromDateTime(Date);
            entries = await _api.GetTimeEntriesAsync(person.Id, null, day, day);
        });
        // Quick day or person changes can answer out of order; only the latest request may fill the list.
        if (reload != _reloads) return;
        Replace(Entries, entries);
        OnPropertyChanged(nameof(Today));
        NextDayCommand.NotifyCanExecuteChanged();
        DayTotal = Entries.Sum(e => e.Hours);
        Error = error ?? notice;
    }

    [RelayCommand]
    private void PreviousDay() => Date = Date.AddDays(-1);

    [RelayCommand(CanExecute = nameof(CanGoForward))]
    private void NextDay() => Date = Date.AddDays(1);

    private bool CanGoForward() => Date < Today;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        var editing = Editing;
        var request = new SaveTimeEntryRequest(SelectedPerson!.Id, SelectedJob!.Id, editing?.Date ?? DateOnly.FromDateTime(Date), Hours!.Value, Activity, Comment);
        var reloadNeeded = false;
        var error = await ErrorMessages.RunAsync(
            async () =>
            {
                if (editing is null) await _api.CreateTimeEntryAsync(request);
                else await _api.UpdateTimeEntryAsync(editing.Id, new UpdateTimeEntryRequest(request, editing.Version));
            },
            status =>
            {
                reloadNeeded = status is HttpStatusCode.Conflict or HttpStatusCode.NotFound;
                return status switch
                {
                    HttpStatusCode.Conflict => ConflictMessage,
                    HttpStatusCode.NotFound => NotFoundMessage,
                    HttpStatusCode.BadRequest => BadRequestMessage,
                    _ => null,
                };
            });
        if (error is not null && !reloadNeeded)
        {
            Error = error;
            return;
        }

        ClearForm();
        await ReloadAsync(error);
    }

    private bool CanSave() => SelectedPerson is not null && SelectedJob is not null && Hours > 0 && !string.IsNullOrWhiteSpace(Activity);

    [RelayCommand]
    private void Edit(TimeEntryDto entry)
    {
        Editing = entry;
        SelectedJob = JobOptions.FirstOrDefault(j => j.Id == entry.JobId);
        Hours = entry.Hours;
        if (!ActivityOptions.Contains(entry.Activity)) ActivityOptions.Add(entry.Activity);
        Activity = entry.Activity;
        Comment = entry.Comment;
    }

    [RelayCommand]
    private void CancelEdit() => ClearForm();

    [RelayCommand]
    private async Task DeleteAsync(TimeEntryDto entry)
    {
        var error = await ErrorMessages.RunAsync(
            () => _api.DeleteTimeEntryAsync(entry.Id, entry.Version),
            status => status switch { HttpStatusCode.Conflict => ConflictMessage, HttpStatusCode.NotFound => NotFoundMessage, _ => null });
        if (Editing?.Id == entry.Id) ClearForm();
        await ReloadAsync(error);
    }

    private void ClearForm()
    {
        Editing = null;
        SelectedJob = null;
        Hours = null;
        Activity = "";
        Comment = null;
    }
}
