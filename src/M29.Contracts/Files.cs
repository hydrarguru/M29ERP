namespace M29.Contracts;

public static class FileFolder
{
    public const long MaxBytes = 25 * 1024 * 1024;

    public const string Images = "images";
    public const string Mail = "mail";
    public const string SupplierOffers = "supplier-offers";
    public const string Offers = "offers";
    public const string Reports = "reports";

    public static IReadOnlyList<string> All { get; } = [Images, Mail, SupplierOffers, Offers, Reports];
}

public record FileDto(string Name, long Size, DateTime ModifiedUtc, string? Subject, string? Sender, DateTime? SentAt);

public record JobLinkDto(int Id, int JobId, string Url, string? Description, DateTime CreatedAt);

public record SaveJobLinkRequest(string Url, string? Description);

public record StorageItemDto(string Name, bool IsFolder, long Size, DateTime ModifiedUtc);
