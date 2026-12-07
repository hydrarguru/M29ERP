using M29.Contracts;

namespace M29.Api.Offers;

public sealed record CompanyInfo(string? Name, string? Address, string? OrgNo, string? Phone, string? Email, byte[]? Logo = null)
{
    public static CompanyInfo From(SettingsDto settings) =>
        new(settings.CompanyName, settings.CompanyAddress, settings.CompanyOrgNo, settings.CompanyPhone, settings.CompanyEmail);
}
