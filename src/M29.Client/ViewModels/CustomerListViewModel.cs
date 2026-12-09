using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using M29.Client.Api;
using M29.Contracts;

namespace M29.Client.ViewModels;

public partial class CustomerListViewModel(IApiClient api, Action<CustomerDto?> editCustomer, Action<JobDto?, int?> openJob) : ViewModelBase
{
    private readonly IApiClient _api = api;
    private readonly Action<CustomerDto?> _editCustomer = editCustomer;
    private readonly Action<JobDto?, int?> _openJob = openJob;

    public ObservableCollection<CustomerDto> Customers { get; } = [];

    public ObservableCollection<JobDto> Jobs { get; } = [];

    [ObservableProperty]
    public partial string Search { get; set; } = "";

    [ObservableProperty]
    public partial bool ShowArchived { get; set; }

    [ObservableProperty]
    public partial CustomerDto? SelectedCustomer { get; set; }

    private IReadOnlyList<CustomerDto> _all = [];

    [ObservableProperty]
    public partial string? Error { get; set; }

    public async Task LoadAsync()
    {
        Error = await ErrorMessages.RunAsync(async () =>
        {
            _all = await _api.GetCustomersAsync();
            ApplySearch();
        });
    }

    public async Task LoadJobsAsync()
    {
        Jobs.Clear();
        if (SelectedCustomer is null) return;
        Error = await ErrorMessages.RunAsync(async () =>
        {
            foreach (var job in (await _api.GetJobsAsync(SelectedCustomer.Id)).OrderByDescending(j => j.Number))
            {
                Jobs.Add(job);
            }
        });
    }

    partial void OnSearchChanged(string value) => ApplySearch();

    partial void OnShowArchivedChanged(bool value) => ApplySearch();

    partial void OnSelectedCustomerChanged(CustomerDto? value) => _ = LoadJobsAsync();

    [RelayCommand]
    private void NewCustomer() => _editCustomer(null);

    [RelayCommand]
    private void EditCustomer() => _editCustomer(SelectedCustomer);

    [RelayCommand]
    private void NewJob() => _openJob(null, SelectedCustomer?.Id);

    [RelayCommand]
    private void OpenJob(JobDto job) => _openJob(job, job.CustomerId);

    private void ApplySearch()
    {
        var term = Search.Trim();
        Customers.Clear();
        foreach (var customer in _all.Where(c => (ShowArchived || !c.Archived) && (term.Length == 0
                     || c.Name.Contains(term, StringComparison.CurrentCultureIgnoreCase)
                     || c.Number.ToString().Contains(term, StringComparison.Ordinal))))
        {
            Customers.Add(customer);
        }

        if (SelectedCustomer is { } selected && !Customers.Contains(selected)) SelectedCustomer = null;
    }
}
