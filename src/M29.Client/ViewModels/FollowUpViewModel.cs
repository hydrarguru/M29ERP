using System.Collections.ObjectModel;
using System.Globalization;
using System.Net;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using M29.Client.Api;
using M29.Contracts;

namespace M29.Client.ViewModels;

public partial class FollowUpViewModel(IApiClient api, JobDto job, UserDto currentUser, Action close) : ViewModelBase
{
    public const string ConflictMessage = "Någon annan har ändrat posten. Ladda om och försök igen.";
    public const string ForbiddenMessage = "Du har inte behörighet till det här.";
    public const string InvalidFormMessage = "Kontrollera uppgifterna. Beskrivning krävs och belopp och timmar måste vara 0 eller mer med högst två decimaler.";

    private const decimal MaxValue = 9_999_999.99m;

    private readonly IApiClient _api = api;

    public JobDto Job { get; } = job;

    public bool IsAdmin => currentUser.Role == Roles.Admin;

    public string Heading => $"Uppföljning för {Job.Number} {Job.Title}";

    public ObservableCollection<ExtraWorkDto> ExtraWorks { get; } = [];
    public ObservableCollection<ClaimDto> Claims { get; } = [];
    public ObservableCollection<StatusEntryDto> Entries { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HoursText), nameof(Level), nameof(OverviewText))]
    public partial JobHoursDto? Hours { get; set; }

    [ObservableProperty] public partial string? Error { get; set; }

    public string? HoursText => BudgetText.Describe(Hours);

    public string Level => Hours?.Level ?? BudgetLevel.None;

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

    public async Task LoadAsync() => Error = await ErrorMessages.RunAsync(ReloadAsync, Describe);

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

    [RelayCommand]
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

    [RelayCommand]
    private void Close() => close();

    private Task SetStatusAsync(ExtraWorkDto extra, string status) =>
        MutateAsync(() => _api.SetExtraWorkStatusAsync(extra.Id, new SetExtraWorkStatusRequest(status, extra.Version)));

    private async Task MutateAsync(Func<Task> action)
    {
        Error = await ErrorMessages.RunAsync(action, Describe);
        Error ??= await ErrorMessages.RunAsync(ReloadAsync, Describe);
    }

    private async Task ReloadAsync()
    {
        Replace(ExtraWorks, await _api.GetExtraWorksAsync(Job.Id));
        Replace(Claims, await _api.GetClaimsAsync(Job.Id));
        Replace(Entries, await _api.GetStatusEntriesAsync(Job.Id));
        Hours = (await _api.GetJobHoursAsync(Job.Id)).FirstOrDefault();
        OnPropertyChanged(nameof(OverviewText));
    }

    private static string? Describe(HttpStatusCode status) => status switch
    {
        HttpStatusCode.Conflict => ConflictMessage,
        HttpStatusCode.Forbidden => ForbiddenMessage,
        HttpStatusCode.BadRequest => InvalidFormMessage,
        _ => null,
    };

    private static string Format(decimal value) => value.ToString("0.##", OfferMath.SwedishNumbers);

    private static bool TryParse(string text, out decimal value) =>
        decimal.TryParse(text.Trim().Replace(',', '.'), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value)
        && value is >= 0 and <= MaxValue && value == OfferMath.Round(value);
}
