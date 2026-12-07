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
    private readonly Func<Task>? _offerSent;

    public OfferEditViewModel(IApiClient api, JobDto job, OfferDto offer, bool isAdmin, bool otherApproved, Func<int?, string?, Task> reload, IReadOnlyList<SupplierQuoteDto>? supplierQuotes = null, Func<Task>? offerSent = null)
    {
        _offerSent = offerSent;
        SupplierQuoteOptions = supplierQuotes ?? [];
        _api = api;
        _job = job;
        _isAdmin = isAdmin;
        _otherApproved = otherApproved;
        _reload = reload;
        Offer = offer;
        Note = offer.Note;
        ValidDays = offer.ValidDays;
        PaymentDays = offer.PaymentDays;
        Rows.CollectionChanged += (_, _) =>
        {
            NotifyTotals();
            IsDirty = true;
            MoveRowUpCommand.NotifyCanExecuteChanged();
            MoveRowDownCommand.NotifyCanExecuteChanged();
        };
        foreach (var row in offer.Rows)
        {
            var materialRow = NewRow(row.Kind);
            materialRow.Description = row.Description;
            materialRow.Quantity = row.Quantity;
            materialRow.Price = row.PurchasePrice ?? row.UnitPrice;
            materialRow.MarkupPercent = row.MarkupPercent ?? 0;
            materialRow.VatPercent = row.VatPercent;
            materialRow.SupplierQuote = SupplierQuoteOptions.FirstOrDefault(q => q.Id == row.SupplierQuoteId);
            materialRow.UnresolvedSupplierQuoteId = materialRow.SupplierQuote is null ? row.SupplierQuoteId : null;
            Add(materialRow);
        }

        IsDirty = false;
    }

    public OfferDto Offer { get; }

    public IReadOnlyList<SupplierQuoteDto> SupplierQuoteOptions { get; }

    private OfferRowViewModel NewRow(string kind) => new(kind) { VatPercent = Offer.VatPercent, HasSupplierQuoteChoice = _isAdmin && kind == OfferRowKind.Material && SupplierQuoteOptions.Count > 0 };

    public ObservableCollection<OfferRowViewModel> Rows { get; } = [];

    public string StatusText => DisplayText.OfferStatus(Offer.Status);

    public bool ShowCost => _isAdmin;

    public bool IsEditable => _isAdmin && Offer.Status == OfferStatus.Draft;

    public IReadOnlyList<VatLine> VatLines => OfferMath.VatByRate(VatInputs()).Select(rate => new VatLine($"Moms {rate.VatPercent.ToString("0.##", OfferMath.SwedishNumbers)} %", rate.Vat)).ToList();

    public decimal Subtotal => Totals().Subtotal;

    public decimal Vat => Totals().Vat;

    public decimal Total => Totals().Total;

    [ObservableProperty] public partial string? Note { get; set; }
    [ObservableProperty] public partial decimal? ValidDays { get; set; }
    [ObservableProperty] public partial decimal? PaymentDays { get; set; }
    [ObservableProperty] public partial string? Error { get; set; }
    [ObservableProperty] public partial bool IsDirty { get; set; }

    public bool Saved { get; private set; }

    partial void OnIsDirtyChanged(bool value) => SetStatusCommand.NotifyCanExecuteChanged();

    partial void OnNoteChanged(string? value) => IsDirty = true;

    partial void OnValidDaysChanged(decimal? value) => IsDirty = true;

    partial void OnPaymentDaysChanged(decimal? value) => IsDirty = true;

    public void MarkClean() => IsDirty = false;

    [RelayCommand(CanExecute = nameof(IsEditable))]
    private void AddMaterialRow() => Add(NewRow(OfferRowKind.Material));

    [RelayCommand(CanExecute = nameof(IsEditable))]
    private void AddLabourRow() => Add(NewRow(OfferRowKind.Labour));

    [RelayCommand(CanExecute = nameof(IsEditable))]
    private void RemoveRow(OfferRowViewModel row)
    {
        row.PropertyChanged -= OnRowChanged;
        Rows.Remove(row);
    }

    [RelayCommand(CanExecute = nameof(CanMoveUp))]
    private void MoveRowUp(OfferRowViewModel row) => Rows.Move(Rows.IndexOf(row), Rows.IndexOf(row) - 1);

    private bool CanMoveUp(OfferRowViewModel? row) => IsEditable && row is not null && Rows.IndexOf(row) > 0;

    [RelayCommand(CanExecute = nameof(CanMoveDown))]
    private void MoveRowDown(OfferRowViewModel row) => Rows.Move(Rows.IndexOf(row), Rows.IndexOf(row) + 1);

    private bool CanMoveDown(OfferRowViewModel? row) => IsEditable && row is not null && Rows.IndexOf(row) is var i && i >= 0 && i < Rows.Count - 1;

    [RelayCommand(CanExecute = nameof(IsEditable))]
    private Task SaveAsync() => SendAsync(async () => (await _api.UpdateOfferAsync(Offer.Id,
        new UpdateOfferRequest(string.IsNullOrWhiteSpace(Note) ? null : Note.Trim(), Rows.Select(r => r.ToRequest()).ToList(), Offer.Version,
            (int)(ValidDays ?? 30), (int)(PaymentDays ?? 30)))).Id);

    [RelayCommand(CanExecute = nameof(IsEditable))]
    private Task DeleteAsync() => SendAsync(async () =>
    {
        await _api.DeleteOfferAsync(Offer.Id, Offer.Version);
        return null;
    });

    [RelayCommand(CanExecute = nameof(CanSetStatus))]
    private async Task SetStatusAsync(string status)
    {
        if (status == OfferStatus.Approved && _otherApproved)
        {
            Error = AnotherApprovedMessage;
            return;
        }

        await SendAsync(async () => (await _api.SetOfferStatusAsync(Offer.Id, new SetOfferStatusRequest(status, Offer.Version))).Id);
        if (status == OfferStatus.Sent && Saved && _offerSent is not null) await _offerSent();
    }

    public async Task<(string FileName, byte[] Content)?> DownloadPdfAsync()
    {
        byte[]? content = null;
        Error = await ErrorMessages.RunAsync(async () => content = await _api.GetOfferPdfAsync(Offer.Id));
        return content is null ? null : ($"Offert {_job.Number} v{Offer.VersionNo}.pdf", content);
    }

    private bool CanSetStatus(string? status) => _isAdmin && !IsDirty && status is not null && status != Offer.Status;

    private async Task SendAsync(Func<Task<int?>> send)
    {
        Error = null;
        Saved = false;
        try
        {
            await _reload(await send(), null);
            Saved = true;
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

    private IEnumerable<(decimal Amount, decimal VatPercent)> VatInputs() => Rows.Select(r => (r.Amount, r.VatPercent ?? 0m));

    private (decimal Subtotal, decimal Vat, decimal Total) Totals() => OfferMath.Totals(VatInputs());

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        IsDirty = true;
        if (e.PropertyName is nameof(OfferRowViewModel.Amount) or nameof(OfferRowViewModel.VatPercent)) NotifyTotals();
    }

    private void NotifyTotals()
    {
        OnPropertyChanged(nameof(Subtotal));
        OnPropertyChanged(nameof(Vat));
        OnPropertyChanged(nameof(VatLines));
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
    [NotifyCanExecuteChangedFor(nameof(UseSupplierQuotePriceCommand))]
    public partial decimal? Quantity { get; set; } = 1m;

    public bool HasSupplierQuoteChoice { get; init; }

    public int? UnresolvedSupplierQuoteId { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UseSupplierQuotePriceCommand), nameof(ClearSupplierQuoteCommand))]
    public partial SupplierQuoteDto? SupplierQuote { get; set; }

    [RelayCommand(CanExecute = nameof(CanUseSupplierQuotePrice))]
    private void UseSupplierQuotePrice() => Price = OfferMath.Round(SupplierQuote!.Amount / Quantity!.Value);

    private bool CanUseSupplierQuotePrice() => SupplierQuote is not null && Quantity is > 0;

    [RelayCommand(CanExecute = nameof(HasSupplierQuote))]
    private void ClearSupplierQuote()
    {
        SupplierQuote = null;
        UnresolvedSupplierQuoteId = null;
    }

    private bool HasSupplierQuote() => SupplierQuote is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UnitPrice), nameof(Amount))]
    public partial decimal? Price { get; set; } = 0m;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UnitPrice), nameof(Amount))]
    public partial decimal? MarkupPercent { get; set; } = 0m;

    [ObservableProperty] public partial decimal? VatPercent { get; set; } = SettingsDto.DefaultVatPercent;

    public decimal UnitPrice => OfferMath.UnitPrice(Kind, Price ?? 0, MarkupPercent ?? 0);

    public decimal Amount => OfferMath.Amount(Quantity ?? 0, UnitPrice);

    partial void OnQuantityChanged(decimal? value) => Quantity = RoundOrNull(value);

    partial void OnPriceChanged(decimal? value) => Price = RoundOrNull(value);

    partial void OnMarkupPercentChanged(decimal? value) => MarkupPercent = RoundOrNull(value);

    partial void OnVatPercentChanged(decimal? value) => VatPercent = RoundOrNull(value);

    private static decimal? RoundOrNull(decimal? value) => value is { } v ? OfferMath.Round(v) : null;

    public SaveOfferRowRequest ToRequest() =>
        new(Kind, Description.Trim(), Quantity ?? 0, Price ?? 0, IsMaterial ? MarkupPercent ?? 0 : 0, IsMaterial ? SupplierQuote?.Id ?? UnresolvedSupplierQuoteId : null, VatPercent ?? 0);
}

public record VatLine(string Label, decimal Amount);
