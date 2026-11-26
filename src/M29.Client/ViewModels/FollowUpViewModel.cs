using System.Collections.ObjectModel;
using System.Globalization;
using System.Net;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using M29.Client.Api;
using M29.Contracts;

namespace M29.Client.ViewModels;

public partial class FollowUpViewModel(IApiClient api, JobDto job, UserDto currentUser, Action close, TimeProvider? time = null, Action<JobTab>? showTab = null) : ViewModelBase, IJobPage
{
    public const string ConflictMessage = "Någon annan har ändrat posten. Ladda om och försök igen.";
    public const string ForbiddenMessage = "Du har inte behörighet till det här.";
    public const string InvalidFormMessage = "Kontrollera uppgifterna. Beskrivning krävs och belopp och timmar måste vara 0 eller mer med högst två decimaler.";

    public const string EntryInvalidMessage = "Skriv en text till posten. Datumet får inte ligga framåt i tiden.";
    public const string TooManyImagesMessage = "En post kan ha högst 10 bilder.";
    public const string ReportTooLargeMessage = "De valda posterna har för många bilder (över 100 MB). Välj färre poster.";
    public const string NoEntrySelectedMessage = "Välj minst en post till rapporten.";

    private const int MaxImages = 10;
    private const decimal MaxValue = 9_999_999.99m;

    private readonly IApiClient _api = api;

    public JobDto Job { get; } = job;

    public JobTab Tab => JobTab.FollowUp;

    [RelayCommand]
    private void ShowTab(JobTab tab) => showTab?.Invoke(tab);

    public bool IsAdmin => currentUser.Role == Roles.Admin;

    public string Heading => $"Uppföljning för {Job.Number} {Job.Title}";

    public ObservableCollection<ExtraWorkDto> ExtraWorks { get; } = [];
    public ObservableCollection<ClaimDto> Claims { get; } = [];
    public ObservableCollection<StatusEntryDto> Entries { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HoursText), nameof(Level), nameof(OverviewText), nameof(BudgetPercent))]
    public partial JobHoursDto? Hours { get; set; }

    [ObservableProperty] public partial string? Error { get; set; }

    public string? HoursText => BudgetText.Describe(Hours);

    public string Level => Hours?.Level ?? BudgetLevel.None;

    public double? BudgetPercent => BudgetText.Percent(Hours);

    public string OverviewText
    {
        get
        {
            var approved = ExtraWorks.Count(e => e.Status == ExtraWorkStatus.Approved);
            var time = Level switch
            {
                BudgetLevel.Over => "över budget",
                BudgetLevel.Warning => "nära budget",
                BudgetLevel.Ok => "inom budget",
                _ => "ingen budget",
            };
            return $"ÄTA: {ExtraWorks.Count} ({approved} godkänd{(approved == 1 ? "" : "a")}) · Reklamationer: {Claims.Count} · Tid: {time}";
        }
    }

    [ObservableProperty] public partial string ExtraDescription { get; set; } = "";
    [ObservableProperty] public partial string ExtraHours { get; set; } = "";
    [ObservableProperty] public partial string ExtraAmount { get; set; } = "";
    [ObservableProperty] public partial ExtraWorkDto? EditingExtra { get; set; }

    [ObservableProperty] public partial string ClaimDescription { get; set; } = "";
    [ObservableProperty] public partial string ClaimCause { get; set; } = "";
    [ObservableProperty] public partial string ClaimAction { get; set; } = "";
    [ObservableProperty] public partial string ClaimCost { get; set; } = "";
    [ObservableProperty] public partial ClaimDto? EditingClaim { get; set; }

    public DateTime Today => LocalToday(time);

    public async Task LoadAsync()
    {
        Error = await ErrorMessages.RunAsync(ReloadAsync, status => Describe(status));
        Error ??= await ErrorMessages.RunAsync(ReloadReportsAsync, status => Describe(status));
    }

    [RelayCommand]
    private async Task SaveExtraWorkAsync()
    {
        if (!TryParse(ExtraHours, out var hours) || !TryParse(ExtraAmount, out var amount) || string.IsNullOrWhiteSpace(ExtraDescription))
        {
            Error = InvalidFormMessage;
            return;
        }

        var request = new SaveExtraWorkRequest(ExtraDescription.Trim(), hours, amount);
        var editing = EditingExtra;
        await MutateAsync(async () =>
        {
            if (editing is null) await _api.CreateExtraWorkAsync(Job.Id, request);
            else await _api.UpdateExtraWorkAsync(editing.Id, new UpdateExtraWorkRequest(request, editing.Version));
            CancelExtraEdit();
        });
    }

    public bool CanEditExtra(ExtraWorkDto extra) => IsAdmin || extra.Status == ExtraWorkStatus.Proposed;

    [RelayCommand(CanExecute = nameof(CanEditExtra))]
    private void EditExtraWork(ExtraWorkDto extra)
    {
        EditingExtra = extra;
        ExtraDescription = extra.Description;
        ExtraHours = Format(extra.Hours);
        ExtraAmount = Format(extra.Amount);
    }

    [RelayCommand]
    private void CancelExtraEdit()
    {
        EditingExtra = null;
        ExtraDescription = ExtraHours = ExtraAmount = "";
    }

    [RelayCommand(CanExecute = nameof(IsAdmin))]
    private Task ApproveExtraWorkAsync(ExtraWorkDto extra) => SetStatusAsync(extra, ExtraWorkStatus.Approved);

    [RelayCommand(CanExecute = nameof(IsAdmin))]
    private Task DeclineExtraWorkAsync(ExtraWorkDto extra) => SetStatusAsync(extra, ExtraWorkStatus.Declined);

    [RelayCommand(CanExecute = nameof(IsAdmin))]
    private Task DeleteExtraWorkAsync(ExtraWorkDto extra) => MutateAsync(() => _api.DeleteExtraWorkAsync(extra.Id, extra.Version));

    [RelayCommand]
    private async Task SaveClaimAsync()
    {
        if (!TryParse(ClaimCost, out var cost) || string.IsNullOrWhiteSpace(ClaimDescription) || string.IsNullOrWhiteSpace(ClaimCause))
        {
            Error = InvalidFormMessage;
            return;
        }

        var request = new SaveClaimRequest(ClaimDescription.Trim(), ClaimCause.Trim(), string.IsNullOrWhiteSpace(ClaimAction) ? null : ClaimAction.Trim(), cost);
        var editing = EditingClaim;
        await MutateAsync(async () =>
        {
            if (editing is null) await _api.CreateClaimAsync(Job.Id, request);
            else await _api.UpdateClaimAsync(editing.Id, new UpdateClaimRequest(request, editing.Version));
            CancelClaimEdit();
        });
    }

    [RelayCommand]
    private void EditClaim(ClaimDto claim)
    {
        EditingClaim = claim;
        ClaimDescription = claim.Description;
        ClaimCause = claim.Cause;
        ClaimAction = claim.Action ?? "";
        ClaimCost = Format(claim.Cost);
    }

    [RelayCommand]
    private void CancelClaimEdit()
    {
        EditingClaim = null;
        ClaimDescription = ClaimCause = ClaimAction = ClaimCost = "";
    }

    [RelayCommand]
    private Task DeleteClaimAsync(ClaimDto claim) => MutateAsync(() => _api.DeleteClaimAsync(claim.Id, claim.Version));

    public ObservableCollection<StatusEntryDto> SelectedForReport { get; } = [];
    public ObservableCollection<FileDto> Reports { get; } = [];

    public string? CreatedReportName { get; private set; }

    [ObservableProperty] public partial DateTime NewEntryDate { get; set; } = LocalToday(time);
    [ObservableProperty] public partial string NewEntryText { get; set; } = "";
    [ObservableProperty] public partial StatusEntryDto? EditingEntry { get; set; }

    public bool CanModify(StatusEntryDto entry) => IsAdmin || entry.AuthorId == currentUser.Id;

    [RelayCommand]
    private async Task SaveEntryAsync()
    {
        if (string.IsNullOrWhiteSpace(NewEntryText) || NewEntryDate.Date > LocalToday(time))
        {
            Error = EntryInvalidMessage;
            return;
        }

        var request = new SaveStatusEntryRequest(DateOnly.FromDateTime(NewEntryDate), NewEntryText.Trim());
        var editing = EditingEntry;
        await MutateAsync(async () =>
        {
            if (editing is null) await _api.CreateStatusEntryAsync(Job.Id, request);
            else await _api.UpdateStatusEntryAsync(editing.Id, new UpdateStatusEntryRequest(request, editing.Version));
            CancelEntryEdit();
        }, EntryInvalidMessage);
    }

    [RelayCommand(CanExecute = nameof(CanModify))]
    private void EditEntry(StatusEntryDto entry)
    {
        EditingEntry = entry;
        NewEntryDate = entry.Date.ToDateTime(TimeOnly.MinValue);
        NewEntryText = entry.Text;
    }

    [RelayCommand]
    private void CancelEntryEdit()
    {
        EditingEntry = null;
        NewEntryDate = LocalToday(time);
        NewEntryText = "";
    }

    [RelayCommand(CanExecute = nameof(CanModify))]
    private Task DeleteEntryAsync(StatusEntryDto entry) => MutateAsync(() => _api.DeleteStatusEntryAsync(entry.Id, entry.Version));

    public async Task AttachImageAsync(StatusEntryDto entry, string fileName, byte[] content)
    {
        if (!CanModify(entry))
        {
            Error = ForbiddenMessage;
            return;
        }

        if (entry.Images.Count >= MaxImages)
        {
            Error = TooManyImagesMessage;
            return;
        }

        if (content.Length > FileFolder.MaxBytes)
        {
            Error = FilesViewModel.TooLargeMessage;
            return;
        }

        await MutateAsync(() => _api.UploadStatusImageAsync(entry.Id, fileName, content), FilesViewModel.UploadFailedMessage);
    }

    public async Task<byte[]?> DownloadImageAsync(StatusEntryDto entry, string name)
    {
        byte[]? content = null;
        Error = await ErrorMessages.RunAsync(async () => content = await _api.DownloadStatusImageAsync(entry.Id, name), status => Describe(status));
        return content;
    }

    public Task DeleteImageAsync(StatusEntryDto entry, string name) => MutateAsync(() => _api.DeleteStatusImageAsync(entry.Id, name));

    public async Task<byte[]?> CreateReportAsync()
    {
        if (SelectedForReport.Count == 0)
        {
            Error = NoEntrySelectedMessage;
            return null;
        }

        byte[]? pdf = null;
        var ids = SelectedForReport.Select(e => e.Id).Distinct().ToList();
        var before = Reports.Select(r => r.Name).ToHashSet();
        Error = await ErrorMessages.RunAsync(async () => pdf = await _api.CreateStatusReportAsync(Job.Id, new StatusReportRequest(ids)), status => Describe(status, ReportTooLargeMessage));
        if (Error is null) Error = await ErrorMessages.RunAsync(ReloadReportsAsync, status => Describe(status));
        CreatedReportName = Reports.Select(r => r.Name).FirstOrDefault(name => !before.Contains(name));
        return pdf;
    }

    public async Task<byte[]?> DownloadReportAsync(FileDto report)
    {
        byte[]? content = null;
        Error = await ErrorMessages.RunAsync(async () => content = await _api.DownloadFileAsync(Job.Id, FileFolder.Reports, report.Name), status => Describe(status));
        return content;
    }

    [RelayCommand]
    private void Close() => close();

    private Task SetStatusAsync(ExtraWorkDto extra, string status) =>
        MutateAsync(() => _api.SetExtraWorkStatusAsync(extra.Id, new SetExtraWorkStatusRequest(status, extra.Version)));

    private async Task MutateAsync(Func<Task> action, string badRequest = InvalidFormMessage)
    {
        Error = await ErrorMessages.RunAsync(action, status => Describe(status, badRequest));
        Error ??= await ErrorMessages.RunAsync(ReloadAsync, status => Describe(status));
    }

    private async Task ReloadReportsAsync() => Replace(Reports, await _api.GetFilesAsync(Job.Id, FileFolder.Reports));

    private async Task ReloadAsync()
    {
        Replace(ExtraWorks, await _api.GetExtraWorksAsync(Job.Id));
        Replace(Claims, await _api.GetClaimsAsync(Job.Id));
        Replace(Entries, await _api.GetStatusEntriesAsync(Job.Id));
        Hours = (await _api.GetJobHoursAsync(Job.Id)).FirstOrDefault();
        OnPropertyChanged(nameof(OverviewText));
    }

    private static string? Describe(HttpStatusCode status, string badRequest = InvalidFormMessage) => status switch
    {
        HttpStatusCode.Conflict => ConflictMessage,
        HttpStatusCode.Forbidden => ForbiddenMessage,
        HttpStatusCode.BadRequest => badRequest,
        HttpStatusCode.BadGateway => FilesViewModel.FileServerMessage,
        _ => null,
    };

    private static DateTime LocalToday(TimeProvider? time) => (time ?? TimeProvider.System).GetLocalNow().Date;

    private static string Format(decimal value) => value.ToString("0.##", OfferMath.SwedishNumbers);

    private static bool TryParse(string text, out decimal value) =>
        decimal.TryParse(text.Trim().Replace(',', '.'), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value)
        && value is >= 0 and <= MaxValue && value == OfferMath.Round(value);
}
