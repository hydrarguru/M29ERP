using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using M29.Client.Api;
using M29.Contracts;

namespace M29.Client.ViewModels;

public partial class BoardViewModel(IApiClient api, TimeProvider time, Action<JobDto?> openJob, IBoardLive live) : ViewModelBase
{
    private readonly IApiClient _api = api;
    private readonly TimeProvider _time = time;
    private readonly Action<JobDto?> _openJob = openJob;
    private readonly IBoardLive _live = live;

    public const string ConflictNotice = "Kortet har ändrats av någon annan. Tavlan har laddats om.";

    private IReadOnlyList<ColumnDto> _columns = [];
    private IReadOnlyList<JobDto> _jobs = [];
    private IReadOnlyList<JobHoursDto> _hours = [];
    private IReadOnlyList<UserDto> _users = [];
    private DateOnly _builtFor;
    private bool _liveAttached;
    private BoardPresence _presence = new([], []);
    private int? _draggedOverColumnId;
    private SynchronizationContext? _uiContext;
    private CancellationTokenSource? _pendingReload;

    internal TimeSpan LiveDebounce { get; set; } = TimeSpan.FromMilliseconds(300);

    public ObservableCollection<BoardColumnViewModel> Columns { get; } = [];

    [ObservableProperty]
    public partial BoardColumnViewModel? NarrowColumn { get; set; }

    private static readonly CultureInfo Swedish = new("sv-SE");

    public static int HeaderStep(int index, int count) =>
        count <= 1 ? 0 : (int)Math.Round(index * 4.0 / (count - 1), MidpointRounding.AwayFromZero);

    public static string Initials(string name)
    {
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var initials = words.Length switch
        {
            0 => "",
            1 => words[0][..1],
            _ => words[0][..1] + words[^1][..1],
        };
        return initials.ToUpper(Swedish);
    }

    [ObservableProperty]
    public partial string? Notice { get; set; }

    [ObservableProperty]
    public partial string Filter { get; set; } = "";

    partial void OnFilterChanged(string value) => ApplyFilter();

    public string? NoticeOnLoad { get; set; }

    public async Task LoadAsync()
    {
        var error = await ErrorMessages.RunAsync(async () =>
        {
            var columns = await _api.GetColumnsAsync();
            var jobs = await _api.GetJobsAsync(null);
            var hours = await _api.GetJobHoursAsync(null);
            var users = await _api.GetUsersAsync(false);
            // Rebuilding recreates every card visual, which is slow in the browser, so an unchanged board is left as it is.
            if (Today() == _builtFor && columns.SequenceEqual(_columns) && jobs.SequenceEqual(_jobs) && hours.SequenceEqual(_hours) && users.SequenceEqual(_users)) return;
            (_columns, _jobs, _hours, _users) = (columns, jobs, hours, users);
            Rebuild();
        });
        Notice = error ?? NoticeOnLoad;
        NoticeOnLoad = null;
    }

    public async Task AttachLiveAsync()
    {
        if (!_liveAttached)
        {
            _liveAttached = true;
            _uiContext = SynchronizationContext.Current;
            _live.Changed += OnLiveChanged;
            _live.PresenceChanged += OnPresenceChanged;
        }

        await _live.StartAsync();
    }

    public void DetachLive()
    {
        if (!_liveAttached) return;
        _liveAttached = false;
        _live.Changed -= OnLiveChanged;
        _live.PresenceChanged -= OnPresenceChanged;
        _pendingReload?.Cancel();
    }

    private void OnLiveChanged() => OnUiThread(ReloadSoon);

    private void OnPresenceChanged(BoardPresence presence) => OnUiThread(() =>
    {
        _presence = presence;
        ApplyPresence();
    });

    private void OnUiThread(Action action)
    {
        if (_uiContext is { } context) context.Post(_ => action(), null);
        else action();
    }

    public async Task DragOverAsync(JobCardViewModel card, int columnId)
    {
        if (_draggedOverColumnId == columnId) return;
        _draggedOverColumnId = columnId;
        await _live.DragAsync(card.Id, columnId);
    }

    public async Task EndDragAsync()
    {
        if (_draggedOverColumnId is null) return;
        _draggedOverColumnId = null;
        await _live.EndDragAsync();
    }

    private void ApplyPresence()
    {
        var viewers = _presence.Viewers.Where(v => v.ConnectionId != _live.ConnectionId).ToLookup(v => v.JobId, v => v.Name);
        var drags = _presence.Drags.Where(d => d.ConnectionId != _live.ConnectionId).ToDictionary(d => d.JobId);
        var columnNames = _columns.ToDictionary(c => c.Id, c => c.Name);
        foreach (var card in Columns.SelectMany(c => c.Cards))
        {
            var names = viewers[card.Id].Distinct().ToList();
            card.ViewersText = names.Count == 0 ? null : $"Visas av {string.Join(", ", names)}";
            card.DragText = drags.TryGetValue(card.Id, out var drag)
                ? $"{drag.Name} flyttar till {columnNames.GetValueOrDefault(drag.ColumnId, "en annan kolumn")}"
                : null;
        }
    }

    private async void ReloadSoon()
    {
        _pendingReload?.Cancel();
        var source = _pendingReload = new CancellationTokenSource();
        try
        {
            await Task.Delay(LiveDebounce, source.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        await LoadAsync();
    }

    public async Task MoveAsync(JobCardViewModel card, int targetColumnId, int targetPosition)
    {
        Notice = null;
        try
        {
            await _api.MoveJobAsync(card.Id, new MoveJobRequest(targetColumnId, targetPosition, card.Job.Version));
        }
        catch (ApiException e) when (e.Status == System.Net.HttpStatusCode.Conflict)
        {
            Notice = ConflictNotice;
        }
        catch (ApiException)
        {
            Notice = ErrorMessages.Unexpected;
        }
        catch (HttpRequestException)
        {
            Notice = ErrorMessages.Network;
            return;
        }

        var notice = Notice;
        await LoadAsync();
        Notice ??= notice;
    }

    [RelayCommand(CanExecute = nameof(CanMoveLeft))]
    private Task MoveLeftAsync(JobCardViewModel card) => MoveToNeighbourAsync(card, -1);

    private static bool CanMoveLeft(JobCardViewModel? card) => card is { Column.IsFirst: false };

    [RelayCommand(CanExecute = nameof(CanMoveRight))]
    private Task MoveRightAsync(JobCardViewModel card) => MoveToNeighbourAsync(card, +1);

    private static bool CanMoveRight(JobCardViewModel? card) => card is { Column.IsLast: false };

    [RelayCommand]
    private void OpenJob(JobCardViewModel card) => _openJob(card.Job);

    [RelayCommand]
    private void NewJob() => _openJob(null);

    private Task MoveToNeighbourAsync(JobCardViewModel card, int direction)
    {
        var index = Columns.IndexOf(card.Column) + direction;
        var target = Columns[index];
        return MoveAsync(card, target.Id, _jobs.Count(j => j.ColumnId == target.Id));
    }

    private void Rebuild()
    {
        var today = _builtFor = Today();
        var hours = _hours.ToDictionary(h => h.JobId);
        var userNames = _users.ToDictionary(u => u.Id, u => u.Name);
        var narrowId = NarrowColumn?.Id;
        Columns.Clear();
        for (var i = 0; i < _columns.Count; i++)
        {
            var column = new BoardColumnViewModel(_columns[i].Id, _columns[i].Name, i == 0, i == _columns.Count - 1, _columns[i].IsDone)
            {
                HeaderStep = HeaderStep(i, _columns.Count),
            };
            foreach (var job in _jobs.Where(j => j.ColumnId == column.Id).OrderBy(j => j.Position))
            {
                column.Cards.Add(new JobCardViewModel(job, column, !column.IsDone && job.DeliveryDate < today, hours.GetValueOrDefault(job.Id))
                {
                    ResponsibleName = job.ResponsibleUserId is { } id ? userNames.GetValueOrDefault(id) : null,
                });
            }

            Columns.Add(column);
        }

        NarrowColumn = Columns.FirstOrDefault(c => c.Id == narrowId) ?? Columns.FirstOrDefault();
        ApplyFilter();
        ApplyPresence();
    }

    private DateOnly Today() => DateOnly.FromDateTime(_time.GetLocalNow().DateTime);

    private void ApplyFilter()
    {
        var term = Filter.Trim();
        foreach (var column in Columns)
        {
            foreach (var card in column.Cards) card.IsVisible = Matches(card.Job, term);
            column.VisibleCount = column.Cards.Count(c => c.IsVisible);
        }
    }

    private static bool Matches(JobDto job, string term) =>
        term.Length == 0
        || job.Number.Contains(term, StringComparison.OrdinalIgnoreCase)
        || job.Title.Contains(term, StringComparison.CurrentCultureIgnoreCase)
        || job.CustomerName.Contains(term, StringComparison.CurrentCultureIgnoreCase);
}

public sealed partial class BoardColumnViewModel(int id, string name, bool isFirst, bool isLast, bool isDone = false) : ObservableObject
{
    [ObservableProperty]
    public partial int VisibleCount { get; set; }

    public int Id { get; } = id;
    public string Name { get; } = name;
    public bool IsFirst { get; } = isFirst;
    public bool IsLast { get; } = isLast;
    public bool IsDone { get; } = isDone;
    public int HeaderStep { get; init; }
    public ObservableCollection<JobCardViewModel> Cards { get; } = [];
}

public sealed partial class JobCardViewModel(JobDto job, BoardColumnViewModel column, bool isOverdue, JobHoursDto? hours = null) : ObservableObject
{
    [ObservableProperty]
    public partial bool IsVisible { get; set; } = true;

    [ObservableProperty]
    public partial string? ViewersText { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBeingMoved))]
    public partial string? DragText { get; set; }

    public bool IsBeingMoved => DragText is not null;

    public JobDto Job { get; } = job;
    public BoardColumnViewModel Column { get; } = column;
    public int Id => Job.Id;
    public string Number => Job.Number;
    public string Title => Job.Title;
    public string CustomerName => Job.CustomerName;
    public DateOnly? DeliveryDate => Job.DeliveryDate;
    public bool IsOverdue { get; } = isOverdue;
    public string? HoursText { get; } = hours?.BudgetHours is { } budget ? $"{Compact(hours.ReportedHours)}/{Compact(budget)} h" : null;
    public string Level { get; } = hours?.Level ?? BudgetLevel.None;
    public string? ResponsibleName { get; init; }
    public bool HasResponsible => ResponsibleName is not null;
    public string ResponsibleInitials => ResponsibleName is null ? "–" : BoardViewModel.Initials(ResponsibleName);
    public string ResponsibleLabel => ResponsibleName is null ? "Ingen ansvarig" : $"Ansvarig: {ResponsibleName}";
    public double? BudgetPercent { get; } = BudgetText.Percent(hours);
    public bool IsWarning => Level == BudgetLevel.Warning;
    public bool IsOver => Level == BudgetLevel.Over;

    private static string Compact(decimal hours) => hours.ToString("0.##", OfferMath.SwedishNumbers);
}
