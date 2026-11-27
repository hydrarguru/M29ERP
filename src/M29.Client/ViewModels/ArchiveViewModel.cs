using System.Collections.ObjectModel;
using System.Net;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using M29.Client.Api;
using M29.Contracts;

namespace M29.Client.ViewModels;

public partial class ArchiveViewModel(IApiClient api, Action<JobDto> openJob) : ViewModelBase
{
    private readonly IApiClient _api = api;
    private readonly Action<JobDto> _openJob = openJob;
    private IReadOnlyList<JobDto> _all = [];

    public ObservableCollection<JobDto> Jobs { get; } = [];

    [ObservableProperty]
    public partial string Search { get; set; } = "";

    [ObservableProperty]
    public partial string? Error { get; set; }

    public async Task LoadAsync()
    {
        Error = await ErrorMessages.RunAsync(async () =>
        {
            _all = await _api.GetArchivedJobsAsync();
            ApplySearch();
        });
    }

    partial void OnSearchChanged(string value) => ApplySearch();

    [RelayCommand]
    private void OpenJob(JobDto job) => _openJob(job);

    [RelayCommand]
    private async Task RestoreAsync(JobDto job)
    {
        Error = await ErrorMessages.RunAsync(() => _api.RestoreJobAsync(job.Id, job.Version),
            status => status == HttpStatusCode.Conflict ? JobEditViewModel.ConflictMessage : null);
        if (Error is null) await LoadAsync();
    }

    private void ApplySearch()
    {
        var term = Search.Trim();
        Jobs.Clear();
        foreach (var job in _all.Where(j => term.Length == 0
                     || j.Title.Contains(term, StringComparison.CurrentCultureIgnoreCase)
                     || j.CustomerName.Contains(term, StringComparison.CurrentCultureIgnoreCase)
                     || j.Number.Contains(term, StringComparison.Ordinal))
                     .OrderByDescending(j => j.Number))
        {
            Jobs.Add(job);
        }
    }
}
