using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using M29.Client.Api;
using M29.Contracts;

namespace M29.Client.ViewModels;

public partial class OffersViewModel(IApiClient api, JobDto job, bool isAdmin, Action back, Action<JobTab>? showTab = null, TimeProvider? time = null) : ViewModelBase, IJobPage, IUnsavedGuard
{
    public const string NothingToCopyMessage = "Det finns ingen offert att kopiera. Skapa en ny offert först.";

    private readonly IApiClient _api = api;
    private readonly bool _isAdmin = isAdmin;
    private readonly Action _back = back;
    private Func<Task>? _pending;
    private Action? _cancelled;
    private bool _ignoreSelection;

    public JobDto Job { get; } = job;

    public SupplierQuotesViewModel? SupplierQuotes { get; } = isAdmin ? new SupplierQuotesViewModel(api, job, time ?? TimeProvider.System) : null;

    public JobTab Tab => JobTab.Offers;

    [RelayCommand]
    private void ShowTab(JobTab tab) => showTab?.Invoke(tab);

    public string Heading => $"Offerter för {Job.Number} {Job.Title}";

    public ObservableCollection<OfferDto> Offers { get; } = [];

    [ObservableProperty]
    public partial OfferDto? SelectedOffer { get; set; }

    [ObservableProperty] public partial OfferEditViewModel? Editor { get; set; }
    [ObservableProperty] public partial string? Notice { get; set; }
    [ObservableProperty] public partial bool HasUnsavedPrompt { get; set; }
    [ObservableProperty] public partial string? MovePrompt { get; set; }

    private JobDto? _jobToMove;
    private ColumnDto? _moveTarget;

    public bool HasUnsavedChanges => Editor is { IsDirty: true };

    partial void OnEditorChanged(OfferEditViewModel? oldValue, OfferEditViewModel? newValue)
    {
        if (oldValue is not null) oldValue.PropertyChanged -= PublishUnsaved;
        if (newValue is not null) newValue.PropertyChanged += PublishUnsaved;
        UnsavedChanges.Set(HasUnsavedChanges);
    }

    private void PublishUnsaved(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OfferEditViewModel.IsDirty)) UnsavedChanges.Set(HasUnsavedChanges);
    }

    public Task<bool> ConfirmLeaveAsync()
    {
        if (!HasUnsavedChanges) return Task.FromResult(true);
        var decision = new TaskCompletionSource<bool>();
        Prompt(() =>
        {
            decision.TrySetResult(true);
            return Task.CompletedTask;
        }, () => decision.TrySetResult(false));
        return decision.Task;
    }

    private void Prompt(Func<Task> proceed, Action? cancelled)
    {
        _cancelled?.Invoke();
        _pending = proceed;
        _cancelled = cancelled;
        HasUnsavedPrompt = true;
    }

    [RelayCommand]
    private void CancelPrompt()
    {
        var cancelled = _cancelled;
        (_pending, _cancelled) = (null, null);
        HasUnsavedPrompt = false;
        cancelled?.Invoke();
    }

    [RelayCommand]
    private async Task DiscardAndContinueAsync()
    {
        var pending = _pending;
        (_pending, _cancelled) = (null, null);
        HasUnsavedPrompt = false;
        Editor?.MarkClean();
        if (pending is not null) await pending();
    }

    [RelayCommand]
    private async Task SaveAndContinueAsync()
    {
        var pending = _pending;
        var cancelled = _cancelled;
        (_pending, _cancelled) = (null, null);
        HasUnsavedPrompt = false;
        var editor = Editor;
        if (editor is not null) await editor.SaveCommand.ExecuteAsync(null);
        if (editor is { Saved: false })
        {
            cancelled?.Invoke();
            return;
        }

        if (pending is not null) await pending();
    }

    public async Task LoadAsync()
    {
        if (SupplierQuotes is { } quotes)
        {
            quotes.Changed = RefreshAfterQuotesChangedAsync;
            await quotes.LoadAsync();
        }

        await ReloadAsync(null, null);
    }

    private Task RefreshAfterQuotesChangedAsync() => HasUnsavedChanges ? Task.CompletedTask : ReloadAsync(SelectedOffer?.Id, null);

    private async Task ReloadAsync(int? selectId, string? notice)
    {
        var error = await ErrorMessages.RunAsync(async () =>
        {
            var offers = await _api.GetOffersAsync(Job.Id);
            _ignoreSelection = true;
            try
            {
                SelectedOffer = null;
                Offers.Clear();
                foreach (var offer in offers) Offers.Add(offer);
                SelectedOffer = Offers.FirstOrDefault(o => o.Id == selectId) ?? Offers.LastOrDefault();
            }
            finally
            {
                _ignoreSelection = false;
            }

            ShowEditorFor(SelectedOffer);
        });
        Notice = error ?? notice;
    }

    partial void OnSelectedOfferChanged(OfferDto? oldValue, OfferDto? newValue)
    {
        if (_ignoreSelection) return;
        if (HasUnsavedChanges && oldValue is not null)
        {
            var wantedId = newValue?.Id;
            Prompt(() =>
            {
                var current = Offers.FirstOrDefault(o => o.Id == wantedId);
                ShowEditorFor(current);
                SelectOffer(current);
                return Task.CompletedTask;
            }, null);
            SelectOffer(oldValue);
            return;
        }

        ShowEditorFor(newValue);
    }

    private void SelectOffer(OfferDto? offer)
    {
        _ignoreSelection = true;
        SelectedOffer = offer;
        _ignoreSelection = false;
    }

    private void ShowEditorFor(OfferDto? offer) =>
        Editor = offer is null
            ? null
            : new OfferEditViewModel(_api, Job, offer, _isAdmin,
                Offers.Any(o => o.Id != offer.Id && o.Status == OfferStatus.Approved), ReloadAsync, SupplierQuotes?.Quotes, OfferSentAsync);

    [RelayCommand(CanExecute = nameof(CanCreate))]
    private Task NewOfferAsync() => GuardedAsync(() => CreateAsync(new CreateOfferRequest(null)));

    [RelayCommand(CanExecute = nameof(CanCopy))]
    private Task NewVersionAsync()
    {
        if (SelectedOffer is not { } source)
        {
            Notice = NothingToCopyMessage;
            return Task.CompletedTask;
        }

        return GuardedAsync(() => CreateAsync(new CreateOfferRequest(source.Id)));
    }

    private Task GuardedAsync(Func<Task> action)
    {
        if (!HasUnsavedChanges) return action();
        Prompt(action, null);
        return Task.CompletedTask;
    }

    [RelayCommand]
    private void Back() => _back();

    private async Task OfferSentAsync()
    {
        JobDto? current = null;
        ColumnDto? next = null;
        var error = await ErrorMessages.RunAsync(async () =>
        {
            var columns = (await _api.GetColumnsAsync()).OrderBy(c => c.Position).ToList();
            current = (await _api.GetJobsAsync(Job.CustomerId)).FirstOrDefault(j => j.Id == Job.Id);
            if (current is not null && columns.Count > 1 && columns[0].Id == current.ColumnId) next = columns[1];
        });
        if (error is not null)
        {
            Notice = error;
            return;
        }

        if (next is null) return;
        (_jobToMove, _moveTarget) = (current, next);
        MovePrompt = $"Vill du flytta ärendet till \"{next.Name}\"?";
    }

    [RelayCommand]
    private async Task AcceptMoveAsync()
    {
        var (job, target) = (_jobToMove, _moveTarget);
        DeclineMove();
        if (job is null || target is null) return;
        var error = await ErrorMessages.RunAsync(() => _api.MoveJobAsync(job.Id, new MoveJobRequest(target.Id, int.MaxValue, job.Version)));
        Notice = error ?? $"Ärendet flyttades till \"{target.Name}\".";
    }

    [RelayCommand]
    private void DeclineMove()
    {
        MovePrompt = null;
        (_jobToMove, _moveTarget) = (null, null);
    }

    private async Task CreateAsync(CreateOfferRequest request)
    {
        OfferDto? created = null;
        Notice = await ErrorMessages.RunAsync(async () => created = await _api.CreateOfferAsync(Job.Id, request));
        if (created is not null) await ReloadAsync(created.Id, null);
    }

    private bool CanCreate() => _isAdmin;

    private bool CanCopy() => _isAdmin;
}
