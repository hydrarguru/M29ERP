using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using M29.Client.Api;
using M29.Contracts;

namespace M29.Client.ViewModels;

public partial class OffersViewModel(IApiClient api, JobDto job, bool isAdmin, Action back, Action<JobTab>? showTab = null) : ViewModelBase, IJobPage
{
    private readonly IApiClient _api = api;
    private readonly bool _isAdmin = isAdmin;
    private readonly Action _back = back;

    public JobDto Job { get; } = job;

    public JobTab Tab => JobTab.Offers;

    [RelayCommand]
    private void ShowTab(JobTab tab) => showTab?.Invoke(tab);

    public string Heading => $"Offerter för {Job.Number} {Job.Title}";

    public ObservableCollection<OfferDto> Offers { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NewVersionCommand))]
    public partial OfferDto? SelectedOffer { get; set; }

    [ObservableProperty] public partial OfferEditViewModel? Editor { get; set; }
    [ObservableProperty] public partial string? Notice { get; set; }

    public Task LoadAsync() => ReloadAsync(null, null);

    private async Task ReloadAsync(int? selectId, string? notice)
    {
        var error = await ErrorMessages.RunAsync(async () =>
        {
            var offers = await _api.GetOffersAsync(Job.Id);
            SelectedOffer = null;
            Offers.Clear();
            foreach (var offer in offers) Offers.Add(offer);
            SelectedOffer = Offers.FirstOrDefault(o => o.Id == selectId) ?? Offers.LastOrDefault();
        });
        Notice = error ?? notice;
    }

    partial void OnSelectedOfferChanged(OfferDto? value) =>
        Editor = value is null
            ? null
            : new OfferEditViewModel(_api, Job, value, _isAdmin,
                Offers.Any(o => o.Id != value.Id && o.Status == OfferStatus.Approved), ReloadAsync);

    [RelayCommand(CanExecute = nameof(CanCreate))]
    private Task NewOfferAsync() => CreateAsync(new CreateOfferRequest(null));

    [RelayCommand(CanExecute = nameof(CanCopy))]
    private Task NewVersionAsync() => CreateAsync(new CreateOfferRequest(SelectedOffer!.Id));

    [RelayCommand]
    private void Back() => _back();

    private async Task CreateAsync(CreateOfferRequest request)
    {
        OfferDto? created = null;
        Notice = await ErrorMessages.RunAsync(async () => created = await _api.CreateOfferAsync(Job.Id, request));
        if (created is not null) await ReloadAsync(created.Id, null);
    }

    private bool CanCreate() => _isAdmin;

    private bool CanCopy() => _isAdmin && SelectedOffer is not null;
}
