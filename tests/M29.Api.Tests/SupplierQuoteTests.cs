using System.Net;
using System.Net.Http.Json;
using M29.Contracts;

namespace M29.Api.Tests;

public class SupplierQuoteTests(ApiFixture fixture) : ApiTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    internal static SaveSupplierQuoteRequest Quote(string supplier = "Beijer Bygg", decimal amount = 12500.50m) =>
        new(supplier, amount, new DateOnly(2026, 12, 31), "beijer.pdf", "Pris inkl. frakt");

    internal static async Task<SupplierQuoteDto> AddAsync(HttpClient admin, int jobId, SaveSupplierQuoteRequest? request = null)
    {
        var response = await admin.PostAsJsonAsync($"/api/jobs/{jobId}/supplier-quotes", request ?? Quote(), Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<SupplierQuoteDto>(Ct))!;
    }

    private static Task<HttpResponseMessage> UpdateAsync(HttpClient client, SupplierQuoteDto quote, SaveSupplierQuoteRequest request, int? version = null) =>
        client.PutAsJsonAsync($"/api/supplier-quotes/{quote.Id}", new UpdateSupplierQuoteRequest(request, version ?? quote.Version), Ct);

    [Fact]
    public async Task Admin_creates_lists_updates_and_deletes()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await TimeEntryTests.CreateJobAsync(admin);

        var created = await AddAsync(admin, job.Id);
        var updated = await (await UpdateAsync(admin, created, Quote("Ahlsell", 900m))).Content.ReadFromJsonAsync<SupplierQuoteDto>(Ct);
        var listed = await admin.GetFromJsonAsync<List<SupplierQuoteDto>>($"/api/jobs/{job.Id}/supplier-quotes", Ct);
        var deleted = await admin.DeleteAsync($"/api/supplier-quotes/{created.Id}?version={updated!.Version}", Ct);

        Assert.Equal(new SupplierQuoteDto(created.Id, job.Id, "Beijer Bygg", 12500.50m, new DateOnly(2026, 12, 31), "beijer.pdf", "Pris inkl. frakt", 1), created);
        var only = Assert.Single(listed!);
        Assert.Equal((job.Id, "Ahlsell", 900m, 2), (only.JobId, only.Supplier, only.Amount, only.Version));
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
    }

    [Fact]
    public async Task Employee_gets_403_on_every_endpoint()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var employee = await Fixture.LoginAsEmployeeAsync();
        var job = await TimeEntryTests.CreateJobAsync(admin);
        var quote = await AddAsync(admin, job.Id);

        var responses = new[]
        {
            await employee.GetAsync($"/api/jobs/{job.Id}/supplier-quotes", Ct),
            await employee.PostAsJsonAsync($"/api/jobs/{job.Id}/supplier-quotes", Quote(), Ct),
            await UpdateAsync(employee, quote, Quote()),
            await employee.DeleteAsync($"/api/supplier-quotes/{quote.Id}?version={quote.Version}", Ct),
        };

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode));
    }

    public static TheoryData<string> InvalidCases => ["no-supplier", "long-supplier", "zero-amount", "three-decimals", "huge-amount", "long-note", "path-file", "long-file"];

    [Theory]
    [MemberData(nameof(InvalidCases))]
    public async Task Invalid_quotes_return_400(string invalidCase)
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await TimeEntryTests.CreateJobAsync(admin);
        var request = invalidCase switch
        {
            "no-supplier" => Quote(" "),
            "long-supplier" => Quote(new string('a', 201)),
            "zero-amount" => Quote(amount: 0m),
            "three-decimals" => Quote(amount: 1.005m),
            "huge-amount" => Quote(amount: 10_000_000m),
            "long-note" => Quote() with { Note = new string('a', 501) },
            "path-file" => Quote() with { FileName = "../x.pdf" },
            "long-file" => Quote() with { FileName = new string('a', 256) },
            _ => Quote(),
        };

        var response = await admin.PostAsJsonAsync($"/api/jobs/{job.Id}/supplier-quotes", request, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Stale_version_returns_409_and_unknown_ids_404()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await TimeEntryTests.CreateJobAsync(admin);
        var quote = await AddAsync(admin, job.Id);

        var stale = await UpdateAsync(admin, quote, Quote(), version: quote.Version + 5);
        var staleDelete = await admin.DeleteAsync($"/api/supplier-quotes/{quote.Id}?version={quote.Version + 5}", Ct);
        var missingJob = await admin.GetAsync("/api/jobs/999999/supplier-quotes", Ct);
        var missingQuote = await admin.DeleteAsync("/api/supplier-quotes/999999?version=1", Ct);

        Assert.Equal((HttpStatusCode.Conflict, HttpStatusCode.Conflict, HttpStatusCode.NotFound, HttpStatusCode.NotFound),
            (stale.StatusCode, staleDelete.StatusCode, missingJob.StatusCode, missingQuote.StatusCode));
    }
}
