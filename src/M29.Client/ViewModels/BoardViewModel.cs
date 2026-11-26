using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using M29.Client.Api;
using M29.Contracts;

namespace M29.Client.ViewModels;

public partial class BoardViewModel(IApiClient api, TimeProvider time, Action<JobDto?> openJob) : ViewModelBase
{
    private readonly IApiClient _api = api;
    private readonly TimeProvider _time = time;
    private readonly Action<JobDto?> _openJob = openJob;

    public const string ConflictNotice = "Kortet har ändrats av någon annan. Tavlan har laddats om.";

    private IReadOnlyList<ColumnDto> _columns = [];
    private IReadOnlyList<JobDto> _jobs = [];
    private Dictionary<int, JobHoursDto> _hours = [];
    private Dictionary<int, string> _userNames = [];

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

    partial void OnFilterChanged(string value) => Rebuild();

    public async Task LoadAsync()
    {
        Notice = await ErrorMessages.RunAsync(async () =>
        {
            _columns = await _api.GetColumnsAsync();
            _jobs = await _api.GetJobsAsync(null);
            _hours = (await _api.GetJobHoursAsync(null)).ToDictionary(h => h.JobId);
            _userNames = (await _api.GetUsersAsync(false)).ToDictionary(u => u.Id, u => u.Name);
            Rebuild();
        });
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
        var today = DateOnly.FromDateTime(_time.GetLocalNow().DateTime);
        var narrowId = NarrowColumn?.Id;
        Columns.Clear();
        for (var i = 0; i < _columns.Count; i++)
        {
            var column = new BoardColumnViewModel(_columns[i].Id, _columns[i].Name, i == 0, i == _columns.Count - 1)
            {
                HeaderStep = HeaderStep(i, _columns.Count),
            };
            foreach (var job in _jobs.Where(j => j.ColumnId == column.Id && Matches(j)).OrderBy(j => j.Position))
            {
                column.Cards.Add(new JobCardViewModel(job, column, !column.IsLast && job.DeliveryDate < today, _hours.GetValueOrDefault(job.Id))
                {
                    ResponsibleName = job.ResponsibleUserId is { } id ? _userNames.GetValueOrDefault(id) : null,
                });
            }

            Columns.Add(column);
        }

        NarrowColumn = Columns.FirstOrDefault(c => c.Id == narrowId) ?? Columns.FirstOrDefault();
    }

    private bool Matches(JobDto job) =>
        string.IsNullOrWhiteSpace(Filter)
        || job.Number.Contains(Filter.Trim(), StringComparison.OrdinalIgnoreCase)
        || job.Title.Contains(Filter.Trim(), StringComparison.CurrentCultureIgnoreCase)
        || job.CustomerName.Contains(Filter.Trim(), StringComparison.CurrentCultureIgnoreCase);
}

public sealed class BoardColumnViewModel(int id, string name, bool isFirst, bool isLast)
{
    public int Id { get; } = id;
    public string Name { get; } = name;
    public bool IsFirst { get; } = isFirst;
    public bool IsLast { get; } = isLast;
    public int HeaderStep { get; init; }
    public ObservableCollection<JobCardViewModel> Cards { get; } = [];
}

public sealed class JobCardViewModel(JobDto job, BoardColumnViewModel column, bool isOverdue, JobHoursDto? hours = null)
{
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
