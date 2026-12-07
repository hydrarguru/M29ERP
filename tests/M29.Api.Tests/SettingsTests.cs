using System.Net;
using System.Net.Http.Json;
using M29.Contracts;

namespace M29.Api.Tests;

public class SettingsTests(ApiFixture fixture) : ApiTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly SettingsDto Valid = new(12m, 14, 10, "M29 Kreateam AB", "Gatan 1\n123 45 Ort", "556000-0000", "08-123 45", "info@m29.se");

    [Fact]
    public async Task Defaults_are_returned_before_anything_is_saved()
    {
        var admin = await Fixture.LoginAsAdminAsync();

        var settings = await admin.GetFromJsonAsync<SettingsDto>("/api/settings", Ct);

        Assert.Equal(SettingsDto.Defaults, settings);
    }

    [Fact]
    public async Task Admin_saves_and_reads_back_all_values()
    {
        var admin = await Fixture.LoginAsAdminAsync();

        var response = await admin.PutAsJsonAsync("/api/settings", Valid, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(Valid, await admin.GetFromJsonAsync<SettingsDto>("/api/settings", Ct));
    }

    [Fact]
    public async Task Blank_company_values_are_stored_as_empty()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        await admin.PutAsJsonAsync("/api/settings", Valid, Ct);

        await admin.PutAsJsonAsync("/api/settings", Valid with { CompanyName = " ", CompanyPhone = "" }, Ct);

        var saved = await admin.GetFromJsonAsync<SettingsDto>("/api/settings", Ct);
        Assert.Null(saved!.CompanyName);
        Assert.Null(saved.CompanyPhone);
        Assert.Equal("Gatan 1\n123 45 Ort", saved.CompanyAddress);
    }

    [Fact]
    public async Task Employee_can_read_but_not_change_settings()
    {
        var employee = await Fixture.LoginAsEmployeeAsync();

        var read = await employee.GetAsync("/api/settings", Ct);
        var write = await employee.PutAsJsonAsync("/api/settings", Valid, Ct);

        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, write.StatusCode);
    }

    [Fact]
    public async Task Settings_require_login()
    {
        var response = await Fixture.CreateClient().GetAsync("/api/settings", Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData(-1, 30, 30)]
    [InlineData(100.01, 30, 30)]
    [InlineData(12.345, 30, 30)]
    [InlineData(25, 0, 30)]
    [InlineData(25, 366, 30)]
    [InlineData(25, 30, 0)]
    [InlineData(25, 30, 366)]
    public async Task Invalid_numbers_are_rejected(double vat, int valid, int payment)
    {
        var admin = await Fixture.LoginAsAdminAsync();

        var response = await admin.PutAsJsonAsync("/api/settings", Valid with { VatPercent = (decimal)vat, ValidDays = valid, PaymentDays = payment }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Too_long_text_is_rejected()
    {
        var admin = await Fixture.LoginAsAdminAsync();

        var response = await admin.PutAsJsonAsync("/api/settings", Valid with { CompanyName = new string('x', 201) }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Zero_vat_is_allowed()
    {
        var admin = await Fixture.LoginAsAdminAsync();

        var response = await admin.PutAsJsonAsync("/api/settings", Valid with { VatPercent = 0m }, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static readonly byte[] Png = Convert.FromHexString("89504e470d0a1a0a0000000d4948445200000001000000010802000000907753de0000000c49444154789c63f8cfc0000003010100c9fe92ef0000000049454e44ae426082");

    private static ByteArrayContent Body(byte[] content) => new(content);

    [Fact]
    public async Task Admin_uploads_a_logo_and_reads_it_back()
    {
        var admin = await Fixture.LoginAsAdminAsync();

        var put = await admin.PutAsync("/api/settings/logo", Body(Png), Ct);
        var get = await admin.GetAsync("/api/settings/logo", Ct);

        Assert.Equal(HttpStatusCode.NoContent, put.StatusCode);
        Assert.Equal("image/png", get.Content.Headers.ContentType?.MediaType);
        Assert.Equal(Png, await get.Content.ReadAsByteArrayAsync(Ct));
    }

    [Fact]
    public async Task Removing_the_logo_makes_it_not_found()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        await admin.PutAsync("/api/settings/logo", Body(Png), Ct);

        var delete = await admin.DeleteAsync("/api/settings/logo", Ct);

        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/settings/logo", Ct)).StatusCode);
    }

    [Fact]
    public async Task Logo_that_is_not_a_png_or_jpeg_is_rejected()
    {
        var admin = await Fixture.LoginAsAdminAsync();

        var response = await admin.PutAsync("/api/settings/logo", Body("GIF89a"u8.ToArray()), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Logo_with_a_png_header_but_broken_data_is_rejected()
    {
        var admin = await Fixture.LoginAsAdminAsync();

        var response = await admin.PutAsync("/api/settings/logo", Body([.. Png[..8], .. new byte[50]]), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Logo_over_one_megabyte_is_rejected()
    {
        var admin = await Fixture.LoginAsAdminAsync();

        var response = await admin.PutAsync("/api/settings/logo", Body([.. Png, .. new byte[SettingsDto.MaxLogoBytes]]), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
