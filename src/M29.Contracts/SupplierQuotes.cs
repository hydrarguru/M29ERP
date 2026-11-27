namespace M29.Contracts;

public record SupplierQuoteDto(int Id, int JobId, string Supplier, decimal Amount, DateOnly? ValidUntil, string? FileName, string? Note, int Version);

public record SaveSupplierQuoteRequest(string Supplier, decimal Amount, DateOnly? ValidUntil, string? FileName, string? Note);

public record UpdateSupplierQuoteRequest(SaveSupplierQuoteRequest Quote, int Version);
