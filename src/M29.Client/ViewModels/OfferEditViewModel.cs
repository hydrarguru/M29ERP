using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Net;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using M29.Client.Api;
using M29.Client.Views;
using M29.Contracts;

namespace M29.Client.ViewModels;

public partial class OfferEditViewModel : ViewModelBase
{
    public const string ConflictMessage = "Offerten har ändrats av någon annan. Den har laddats om.";
    public const string AnotherApprovedMessage = "En annan offert är redan godkänd. Avböj den först.";
    public const string InvalidRowsMessage = "Kontrollera raderna: beskrivning, antal och pris måste vara ifyllda.";

    private readonly IApiClient _api;
    private readonly JobDto _job;
    private readonly bool _isAdmin;
    private readonly bool _otherApproved;
    private readonly Func<int?, string?, Task> _reload;

    public OfferEditViewModel(IApiClient api, JobDto job, OfferDto offer, bool isAdmin, bool otherApproved, Func<int?, string?, Task> reload)
    {
        _api = api;
        _job = job;
        _isAdmin = isAdmin;
        _otherApproved = otherApproved;
        _reload = reload;
        Offer = offer;
        Note = offer.Note;
        Rows.CollectionChanged += (_, _) => NotifyTotals();
        foreach (var row in offer.Rows)
        {
            Add(new OfferRowViewModel(row.Kind)
            {
                Description = row.Description,
                Quantity = row.Quantity,
                Price = row.PurchasePrice ?? row.UnitPrice,
                MarkupPercent = row.MarkupPercent ?? 0,
            });
        }
    }

    public OfferDto Offer { get; }

    public ObservableCollection<OfferRowViewModel> Rows { get; } = [];

    public string StatusText => DisplayText.OfferStatus(Offer.Status);

    public bool ShowCost => _isAdmin;

    public bool IsEditable => _isAdmin && Offer.Status == OfferStatus.Draft;

    public decimal Subtotal => Totals().Subtotal;

    public decimal Vat => Totals().Vat;

    public decimal Total => Totals().Total;

    [ObservableProperty] public partial string? Note { get; set; }
    [ObservableProperty] public partial string? Error { get; set; }

    [RelayCommand(CanExecute = nameof(IsEditable))]
    private void AddMaterialRow() => Add(new OfferRowViewModel(OfferRowKind.Material));

    [RelayCommand(CanExecute = nameof(IsEditable))]
    private void AddLabourRow() => Add(new OfferRowViewModel(OfferRowKind.Labour));

    [RelayCommand(CanExecute = nameof(IsEditable))]
    private void RemoveRow(OfferRowViewModel row)
    {
        row.PropertyChanged -= OnRowChanged;
        Rows.Remove(row);
    }

    [RelayCommand(CanExecute = nameof(IsEditable))]
    private Task SaveAsync() => SendAsync(async () => (await _api.UpdateOfferAsync(Offer.Id,
        new UpdateOfferRequest(string.IsNullOrWhiteSpace(Note) ? null : Note.Trim(), Rows.Select(r => r.ToRequest()).ToList(), Offer.Version))).Id);

    [RelayCommand(CanExecute = nameof(IsEditable))]
    private Task DeleteAsync() => SendAsync(async () =>
    {
        await _api.DeleteOfferAsync(Offer.Id, Offer.Version);
        return null;
    });

    [RelayCommand(CanExecute = nameof(CanSetStatus))]
    private Task SetStatusAsync(string status)
    {
        if (status == OfferStatus.Approved && _otherApproved)
        {
            Error = AnotherApprovedMessage;
            return Task.CompletedTask;
        }

        return SendAsync(async () => (await _api.SetOfferStatusAsync(Offer.Id, new SetOfferStatusRequest(status, Offer.Version))).Id);
    }

    public async Task<(string FileName, byte[] Content)?> DownloadPdfAsync()
    {
        byte[]? content = null;
        Error = await ErrorMessages.RunAsync(async () => content = await _api.GetOfferPdfAsync(Offer.Id));
        return content is null ? null : ($"Offert {_job.Number} v{Offer.VersionNo}.pdf", content);
    }

    private bool CanSetStatus(string? status) => _isAdmin && status is not null && status != Offer.Status;

    private async Task SendAsync(Func<Task<int?>> send)
    {
        Error = null;
        try
        {
            await _reload(await send(), null);
        }
        catch (ApiException e) when (e.Status == HttpStatusCode.Conflict)
        {
            await _reload(Offer.Id, ConflictMessage);
        }
        catch (ApiException e)
        {
            Error = e.Status == HttpStatusCode.BadRequest ? InvalidRowsMessage : ErrorMessages.Unexpected;
        }
        catch (HttpRequestException)
        {
            Error = ErrorMessages.Network;
        }
    }

    private void Add(OfferRowViewModel row)
    {
        row.PropertyChanged += OnRowChanged;
        Rows.Add(row);
    }

    private (decimal Subtotal, decimal Vat, decimal Total) Totals() => OfferMath.Totals(Rows.Select(r => r.Amount));

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OfferRowViewModel.Amount)) NotifyTotals();
    }

    private void NotifyTotals()
    {
        OnPropertyChanged(nameof(Subtotal));
        OnPropertyChanged(nameof(Vat));
        OnPropertyChanged(nameof(Total));
    }
}

public partial class OfferRowViewModel(string kind) : ObservableObject
{
    public string Kind { get; } = kind;

    public bool IsMaterial => Kind == OfferRowKind.Material;

    public string KindText => DisplayText.RowKind(Kind);

    [ObservableProperty] public partial string Description { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Amount))]
    public partial decimal? Quantity { get; set; } = 1m;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UnitPrice), nameof(Amount))]
    public partial decimal? Price { get; set; } = 0m;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UnitPrice), nameof(Amount))]
    public partial decimal? MarkupPercent { get; set; } = 0m;

    public decimal UnitPrice => OfferMath.UnitPrice(Kind, Price ?? 0, MarkupPercent ?? 0);

    public decimal Amount => OfferMath.Amount(Quantity ?? 0, UnitPrice);

    partial void OnQuantityChanged(decimal? value) => Quantity = RoundOrNull(value);

    partial void OnPriceChanged(decimal? value) => Price = RoundOrNull(value);

    partial void OnMarkupPercentChanged(decimal? value) => MarkupPercent = RoundOrNull(value);

    private static decimal? RoundOrNull(decimal? value) => value is { } v ? OfferMath.Round(v) : null;

    public SaveOfferRowRequest ToRequest() =>
        new(Kind, Description.Trim(), Quantity ?? 0, Price ?? 0, IsMaterial ? MarkupPercent ?? 0 : 0);
}
