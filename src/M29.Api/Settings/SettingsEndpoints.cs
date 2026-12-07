using M29.Api.Auth;
using M29.Api.Db;
using M29.Api.Offers;
using M29.Api.Validation;
using M29.Contracts;

namespace M29.Api.Settings;

public static class SettingsEndpoints
{
    public static void MapSettingsEndpoints(this IEndpointRouteBuilder api)
    {
        api.MapGet("/settings", async (Database db) =>
        {
            await using var connection = await db.OpenAsync();
            return Results.Ok(await SettingsStore.GetAsync(connection));
        });

        api.MapPut("/settings", async (Database db, SettingsDto request) =>
        {
            if (Validate(request) is { } error) return Results.Problem(error, statusCode: 400);

            await using var connection = await db.OpenAsync();
            await SettingsStore.SaveAsync(connection, request);
            return Results.Ok(await SettingsStore.GetAsync(connection));
        }).RequireAuthorization(AuthSetup.AdminPolicy);

        api.MapGet("/settings/logo", async (Database db) =>
        {
            await using var connection = await db.OpenAsync();
            return await LogoStore.GetAsync(connection) is { } logo ? Results.File(logo.Content, logo.ContentType) : Results.NotFound();
        });

        api.MapPut("/settings/logo", async (Database db, HttpRequest request) =>
        {
            var content = new byte[LogoStore.MaxBytes + 1];
            var read = await request.Body.ReadAtLeastAsync(content, content.Length, throwOnEndOfStream: false);
            if (read > LogoStore.MaxBytes) return Results.Problem("The logo is larger than 1 MB.", statusCode: 400);

            content = content[..read];
            if (LogoStore.ContentTypeOf(content) is not { } contentType || !LogoStore.Decodes(content)) return Results.Problem("The logo must be a PNG or JPEG image.", statusCode: 400);

            await using var connection = await db.OpenAsync();
            await LogoStore.SaveAsync(connection, new LogoStore.Logo(contentType, content));
            return Results.NoContent();
        }).RequireAuthorization(AuthSetup.AdminPolicy);

        api.MapDelete("/settings/logo", async (Database db) =>
        {
            await using var connection = await db.OpenAsync();
            await LogoStore.DeleteAsync(connection);
            return Results.NoContent();
        }).RequireAuthorization(AuthSetup.AdminPolicy);
    }

    private static string? Validate(SettingsDto s)
    {
        if (s.VatPercent is < 0 or > 100 || s.VatPercent != OfferMath.Round(s.VatPercent)) return "VAT must be between 0 and 100 with at most two decimals.";
        if (s.ValidDays is < 1 or > OfferEndpoints.MaxTermDays) return "Validity must be between 1 and 365 days.";
        if (s.PaymentDays is < 1 or > OfferEndpoints.MaxTermDays) return "Payment terms must be between 1 and 365 days.";
        return FieldLimits.TooLong(("Company name", s.CompanyName, 200), ("Address", s.CompanyAddress, 500), ("Org number", s.CompanyOrgNo, 50),
            ("Phone", s.CompanyPhone, 50), ("Email", s.CompanyEmail, 254));
    }
}
