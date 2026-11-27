using System.Collections.ObjectModel;
using System.Net;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using M29.Client.Api;
using M29.Contracts;

namespace M29.Client.ViewModels;

public sealed record SupplierQuoteItem(SupplierQuoteDto Quote, bool Expired)
{
    public string Title => Quote.Supplier;

    public string ValidityText => Quote.ValidUntil is not { } date ? "Ingen giltighetstid" : Expired ? $"Utgången {date:yyyy-MM-dd}" : $"Giltig t.o.m. {date:yyyy-MM-dd}";
}

public partial class SupplierQuotesViewModel(IApiClient api, JobDto job, TimeProvider time) : ViewModelBase
{
    public const string ConflictMessage = "Leverantörsofferten har ändrats av någon annan. Listan har laddats om.";
    public const string InvalidMessage = "Kontrollera leverantör och belopp. Beloppet måste vara över 0 med högst två decimaler.";

    private readonly IApiClient _api = api;

    public ObservableCollection<SupplierQuoteItem> Items { get; } = [];

    public ObservableCollection<string> FileOptions { get; } = [];

    [ObservableProperty] public partial SupplierQuoteDto? Editing { get; set; }
    [ObservableProperty] public partial string Supplier { get; set; } = "";
    [ObservableProperty] public partial decimal? Amount { get; set; }
    [ObservableProperty] public partial DateTime? ValidUntil { get; set; }
    [ObservableProperty] public partial string? FileName { get; set; }
    [ObservableProperty] public partial string? Note { get; set; }
    [ObservableProperty] public partial string? Error { get; set; }

    public Func<Task>? Changed { get; set; }

    public IReadOnlyList<SupplierQuoteDto> Quotes => Items.Select(i => i.Quote).ToList();

    public async Task LoadAsync()
    {
        IReadOnlyList<SupplierQuoteDto> quotes = [];
        IReadOnlyList<FileDto> files = [];
        Error = await ErrorMessages.RunAsync(async () =>
        {
            quotes = await _api.GetSupplierQuotesAsync(job.Id);
            files = await TryGetFilesAsync();
        });
        var today = DateOnly.FromDateTime(time.GetLocalNow().Date);
        Replace(Items, quotes.Select(q => new SupplierQuoteItem(q, q.ValidUntil < today)));
        Replace(FileOptions, files.Select(f => f.Name));
    }

    private async Task<IReadOnlyList<FileDto>> TryGetFilesAsync()
    {
        try
        {
            return await _api.GetFilesAsync(job.Id, FileFolder.SupplierOffers);
        }
        catch (ApiException)
        {
            return [];
        }
    }

    [RelayCommand]
    private void Edit(SupplierQuoteItem item)
    {
        Editing = item.Quote;
        Supplier = item.Quote.Supplier;
        Amount = item.Quote.Amount;
        ValidUntil = item.Quote.ValidUntil?.ToDateTime(TimeOnly.MinValue);
        if (item.Quote.FileName is { } name && !FileOptions.Contains(name)) FileOptions.Add(name);
        FileName = item.Quote.FileName;
        Note = item.Quote.Note;
    }

    [RelayCommand]
    private void CancelEdit() => ClearForm();

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (string.IsNullOrWhiteSpace(Supplier) || Amount is not > 0)
        {
            Error = InvalidMessage;
            return;
        }

        var editing = Editing;
        var request = new SaveSupplierQuoteRequest(Supplier.Trim(), Amount.Value, ValidUntil is { } date ? DateOnly.FromDateTime(date) : null, FileName, Note);
        await ChangeAsync(
            () => editing is null ? _api.CreateSupplierQuoteAsync(job.Id, request) : _api.UpdateSupplierQuoteAsync(editing.Id, new UpdateSupplierQuoteRequest(request, editing.Version)),
            clearForm: true);
    }

    [RelayCommand]
    private async Task DeleteAsync(SupplierQuoteItem item)
    {
        if (Editing?.Id == item.Quote.Id) ClearForm();
        await ChangeAsync(() => _api.DeleteSupplierQuoteAsync(item.Quote.Id, item.Quote.Version), clearForm: false);
    }

    private async Task ChangeAsync(Func<Task> change, bool clearForm)
    {
        var failed = false;
        var error = await ErrorMessages.RunAsync(change, status =>
        {
            failed = true;
            return status switch { HttpStatusCode.Conflict or HttpStatusCode.NotFound => ConflictMessage, HttpStatusCode.BadRequest => InvalidMessage, _ => null };
        });
        if (error is null && clearForm) ClearForm();
        await LoadAsync();
        Error = error;
        if ((!failed || error == ConflictMessage) && Changed is { } notify) await notify();
    }

    private void ClearForm()
    {
        Editing = null;
        Supplier = "";
        Amount = null;
        ValidUntil = null;
        FileName = null;
        Note = null;
        Error = null;
    }
}
