using System.Globalization;
using Dapper;
using M29.Contracts;
using MySqlConnector;

namespace M29.Api.Settings;

public static class SettingsStore
{
    private const string Vat = "vat_percent";
    private const string ValidDays = "valid_days";
    private const string PaymentDays = "payment_days";
    private const string CompanyName = "company_name";
    private const string CompanyAddress = "company_address";
    private const string CompanyOrgNo = "company_org_no";
    private const string CompanyPhone = "company_phone";
    private const string CompanyEmail = "company_email";

    public static async Task<SettingsDto> GetAsync(MySqlConnection connection)
    {
        var values = (await connection.QueryAsync<(string Name, string Value)>("SELECT name, value FROM settings"))
            .ToDictionary(r => r.Name, r => r.Value);
        var defaults = SettingsDto.Defaults;
        return new SettingsDto(
            values.TryGetValue(Vat, out var vat) ? decimal.Parse(vat, CultureInfo.InvariantCulture) : defaults.VatPercent,
            values.TryGetValue(ValidDays, out var valid) ? int.Parse(valid, CultureInfo.InvariantCulture) : defaults.ValidDays,
            values.TryGetValue(PaymentDays, out var payment) ? int.Parse(payment, CultureInfo.InvariantCulture) : defaults.PaymentDays,
            values.GetValueOrDefault(CompanyName), values.GetValueOrDefault(CompanyAddress), values.GetValueOrDefault(CompanyOrgNo),
            values.GetValueOrDefault(CompanyPhone), values.GetValueOrDefault(CompanyEmail));
    }

    public static async Task SaveAsync(MySqlConnection connection, SettingsDto settings)
    {
        await using var transaction = await connection.BeginTransactionAsync();
        foreach (var (name, value) in Entries(settings))
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                await connection.ExecuteAsync("DELETE FROM settings WHERE name = @name", new { name }, transaction);
                continue;
            }

            await connection.ExecuteAsync(
                "INSERT INTO settings (name, value) VALUES (@name, @value) ON DUPLICATE KEY UPDATE value = @value",
                new { name, value = value.Trim() }, transaction);
        }

        await transaction.CommitAsync();
    }

    private static IEnumerable<(string Name, string? Value)> Entries(SettingsDto s) =>
    [
        (Vat, s.VatPercent.ToString(CultureInfo.InvariantCulture)),
        (ValidDays, s.ValidDays.ToString(CultureInfo.InvariantCulture)),
        (PaymentDays, s.PaymentDays.ToString(CultureInfo.InvariantCulture)),
        (CompanyName, s.CompanyName),
        (CompanyAddress, s.CompanyAddress),
        (CompanyOrgNo, s.CompanyOrgNo),
        (CompanyPhone, s.CompanyPhone),
        (CompanyEmail, s.CompanyEmail),
    ];
}
