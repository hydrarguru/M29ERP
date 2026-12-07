namespace M29.Contracts;

public static class OfferStatus
{
    public const string Draft = "Draft";
    public const string Sent = "Sent";
    public const string Approved = "Approved";
    public const string Rejected = "Rejected";

    public static IReadOnlyList<string> All { get; } = [Draft, Sent, Approved, Rejected];
}

public static class OfferRowKind
{
    public const string Material = "Material";
    public const string Labour = "Labour";
}

public record OfferRowDto(
    string Kind,
    string Description,
    decimal Quantity,
    decimal? PurchasePrice,
    decimal? MarkupPercent,
    decimal UnitPrice,
    decimal Amount,
    int? SupplierQuoteId = null,
    decimal VatPercent = SettingsDto.DefaultVatPercent);

public record OfferDto(
    int Id,
    int JobId,
    int VersionNo,
    string Status,
    string? Note,
    DateTime CreatedAt,
    DateTime? SentAt,
    IReadOnlyList<OfferRowDto> Rows,
    decimal Subtotal,
    decimal Vat,
    decimal Total,
    int Version,
    int ValidDays = 30,
    int PaymentDays = 30,
    decimal VatPercent = 25m);

public record SaveOfferRowRequest(string Kind, string Description, decimal Quantity, decimal Price, decimal MarkupPercent, int? SupplierQuoteId = null, decimal VatPercent = SettingsDto.DefaultVatPercent);

public record CreateOfferRequest(int? CopyFromOfferId);

public record UpdateOfferRequest(string? Note, IReadOnlyList<SaveOfferRowRequest>? Rows, int Version, int ValidDays = 30, int PaymentDays = 30);

public record SetOfferStatusRequest(string Status, int Version);
