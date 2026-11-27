namespace M29.Api.Offers;

public sealed record CompanyInfo(string? Name, string? Address, string? OrgNo, string? Phone, string? Email)
{
    public static CompanyInfo From(IConfiguration configuration) =>
        new(configuration["Company:Name"], configuration["Company:Address"], configuration["Company:OrgNo"],
            configuration["Company:Phone"], configuration["Company:Email"]);
}
