using System.Collections.ObjectModel;
using System.Globalization;
using System.Net;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using M29.Client.Api;
using M29.Contracts;

namespace M29.Client.ViewModels;

public partial class WeekGridViewModel : ViewModelBase
{
    public const string SaveFailedMessage = "Alla celler kunde inte sparas. Kontrollera timmarna: högst 24 timmar per dag och inget datum framåt i tiden.";
    private static readonly CultureInfo Swedish = new("sv-SE");

    private readonly IApiClient _api;
    private readonly TimeProvider _time;
    private int _loads;

    public WeekGridViewModel(IApiClient api, TimeProvider time, IReadOnlyList<JobDto> jobs, IReadOnlyList<ActivityDto> activities)
    {
        _api = api;
        _time = time;
        Jobs = jobs;
        Activities = activities;
        WeekStart = MondayOf(Today);
        SaveCommand.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(SaveCommand.IsRunning)) return;
            PreviousWeekCommand.NotifyCanExecuteChanged();
            NextWeekCommand.NotifyCanExecuteChanged();
        };
    }

    public IReadOnlyList<JobDto> Jobs { get; }

    public IReadOnlyList<ActivityDto> Activities { get; }

    public ObservableCollection<WeekRowViewModel> Rows { get; } = [];

    public DateOnly Today => DateOnly.FromDateTime(_time.GetLocalNow().Date);

    public IReadOnlyList<string> DayLabels => Enumerable.Range(0, 7).Select(i => WeekStart.AddDays(i).ToString("ddd d", Swedish)).ToList();

    public string WeekLabel => $"Vecka {ISOWeek.GetWeekOfYear(WeekStart.ToDateTime(TimeOnly.MinValue))}, {ISOWeek.GetYear(WeekStart.ToDateTime(TimeOnly.MinValue))}";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DayLabels), nameof(WeekLabel))]
    [NotifyCanExecuteChangedFor(nameof(NextWeekCommand))]
    public partial DateOnly WeekStart { get; set; }

    [ObservableProperty] public partial UserDto? Person { get; set; }

    [ObservableProperty] public partial IReadOnlyList<decimal> DayTotals { get; set; } = new decimal[7];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddRowCommand))]
    public partial JobDto? NewJob { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddRowCommand))]
    public partial ActivityDto? NewActivity { get; set; }

    [ObservableProperty] public partial string? Error { get; set; }

    public async Task LoadAsync()
    {
        var load = ++_loads;
        IReadOnlyList<TimeEntryDto> entries = [];
        var error = await ErrorMessages.RunAsync(async () =>
        {
            if (Person is { } person) entries = await _api.GetTimeEntriesAsync(person.Id, null, WeekStart, WeekStart.AddDays(6));
        });
        if (load != _loads) return;
        Replace(Rows, entries
            .GroupBy(e => (e.JobId, e.Activity))
            .Select(group => BuildRow(Jobs.FirstOrDefault(j => j.Id == group.Key.JobId) ?? UnknownJob(group.Key.JobId), group.Key.Activity, group)));
        Error = error;
        RefreshTotals();
    }

    private static JobDto UnknownJob(int id) => new(id, "", 0, "", "Okänt uppdrag", null, null, null, null, null, 0, 0, 1);

    private WeekRowViewModel BuildRow(JobDto job, string activity, IEnumerable<TimeEntryDto> entries)
    {
        var row = new WeekRowViewModel(job, activity,
            Enumerable.Range(0, 7).Select(i => WeekStart.AddDays(i)).Select(date =>
            {
                var onDay = entries.Where(e => e.Date == date).ToList();
                return new WeekCellViewModel(date, onDay.Count == 0 ? null : onDay.Sum(e => e.Hours),
                    onDay.Count == 1 ? onDay[0] : null, readOnly: date > Today || onDay.Count > 1);
            }));
        foreach (var cell in row.Cells) cell.PropertyChanged += (_, _) => RefreshTotals();
        return row;
    }

    private void RefreshTotals() => DayTotals = Enumerable.Range(0, 7).Select(i => Rows.Sum(r => r.Cells[i].Hours ?? 0m)).ToList();

    [RelayCommand(CanExecute = nameof(CanChangeWeek))]
    private void PreviousWeek() => ChangeWeek(-7);

    private bool CanChangeWeek() => !SaveCommand.IsRunning;

    [RelayCommand(CanExecute = nameof(CanGoForward))]
    private void NextWeek() => ChangeWeek(7);

    private bool CanGoForward() => !SaveCommand.IsRunning && WeekStart.AddDays(7) <= Today;

    private void ChangeWeek(int days)
    {
        WeekStart = WeekStart.AddDays(days);
        _ = LoadAsync();
    }

    [RelayCommand(CanExecute = nameof(CanAddRow))]
    private void AddRow()
    {
        Rows.Add(BuildRow(NewJob!, NewActivity!.Name, []));
        NewJob = null;
        NewActivity = null;
    }

    private bool CanAddRow() => NewJob is not null && NewActivity is not null && !Rows.Any(r => r.Job.Id == NewJob.Id && r.Activity == NewActivity.Name);

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (Person is not { } person) return;
        var failed = false;
        var changes = Rows.SelectMany(row => row.Cells.Where(c => c.IsChanged).Select(cell => (row, cell))).OrderBy(c => c.cell.Delta).ToList();
        foreach (var (row, cell) in changes)
        {
            var error = await ErrorMessages.RunAsync(() => SaveCellAsync(person, row, cell), status => status == HttpStatusCode.BadRequest ? SaveFailedMessage : null);
            failed |= error is not null;
        }

        await LoadAsync();
        if (failed) Error = SaveFailedMessage;
    }

    private Task SaveCellAsync(UserDto person, WeekRowViewModel row, WeekCellViewModel cell)
    {
        var hours = cell.Hours ?? 0m;
        if (cell.Entry is not { } entry)
        {
            return _api.CreateTimeEntryAsync(new SaveTimeEntryRequest(person.Id, row.Job.Id, cell.Date, hours, row.Activity, null));
        }

        return hours > 0
            ? _api.UpdateTimeEntryAsync(entry.Id, new UpdateTimeEntryRequest(new SaveTimeEntryRequest(person.Id, entry.JobId, entry.Date, hours, entry.Activity, entry.Comment), entry.Version))
            : _api.DeleteTimeEntryAsync(entry.Id, entry.Version);
    }

    private static DateOnly MondayOf(DateOnly date) => date.AddDays(-(((int)date.DayOfWeek + 6) % 7));
}

public sealed class WeekRowViewModel(JobDto job, string activity, IEnumerable<WeekCellViewModel> cells)
{
    public JobDto Job { get; } = job;

    public string Activity { get; } = activity;

    public IReadOnlyList<WeekCellViewModel> Cells { get; } = cells.ToList();
}

public partial class WeekCellViewModel(DateOnly date, decimal? hours, TimeEntryDto? entry, bool readOnly) : ObservableObject
{
    public DateOnly Date { get; } = date;

    public TimeEntryDto? Entry { get; } = entry;

    public bool IsReadOnly { get; } = readOnly;

    public decimal Delta => (Hours ?? 0m) - (_original ?? 0m);

    public bool IsChanged => !IsReadOnly && (Hours ?? 0m) != (_original ?? 0m);

    private readonly decimal? _original = hours;

    [ObservableProperty] public partial decimal? Hours { get; set; } = hours;
}
