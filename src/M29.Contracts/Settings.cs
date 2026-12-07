namespace M29.Contracts;

public record SettingsDto(
    decimal VatPercent,
    int ValidDays,
    int PaymentDays,
    string? CompanyName,
    string? CompanyAddress,
    string? CompanyOrgNo,
    string? CompanyPhone,
    string? CompanyEmail)
{
    public const decimal DefaultVatPercent = 25m;
    public const int DefaultDays = 30;
    public const int MaxLogoBytes = 1_048_576;

    public static SettingsDto Defaults { get; } = new(DefaultVatPercent, DefaultDays, DefaultDays, null, null, null, null, null);
}
