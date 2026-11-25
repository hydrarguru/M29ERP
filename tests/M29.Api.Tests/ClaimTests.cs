using System.Net;
using System.Net.Http.Json;
using M29.Contracts;
using static M29.Api.Tests.TimeEntryTests;

namespace M29.Api.Tests;

public class ClaimTests(ApiFixture fixture) : ApiTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static SaveClaimRequest Claim(string? action = "Byta panel", decimal cost = 1500m) => new("Spricka i panel", "Transportskada", action, cost);

    private static async Task<ClaimDto> AddAsync(HttpClient client, int jobId, SaveClaimRequest? request = null)
    {
        var response = await client.PostAsJsonAsync($"/api/jobs/{jobId}/claims", request ?? Claim(), Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ClaimDto>(Ct))!;
    }

    private static Task<HttpResponseMessage> UpdateAsync(HttpClient client, ClaimDto claim, SaveClaimRequest request) =>
        client.PutAsJsonAsync($"/api/claims/{claim.Id}", new UpdateClaimRequest(request, claim.Version), Ct);

    [Fact]
    public async Task Create_and_list()
    {
        var employee = await Fixture.LoginAsEmployeeAsync();
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);

        var claim = await AddAsync(employee, job.Id);

        var listed = await admin.GetFromJsonAsync<List<ClaimDto>>($"/api/jobs/{job.Id}/claims", Ct);
        Assert.Equal(("Spricka i panel", "Transportskada", "Byta panel", 1500m, "Anna Anställd", 1), (claim.Description, claim.Cause, claim.Action, claim.Cost, claim.CreatedByName, claim.Version));
        Assert.Equal(DateTimeKind.Utc, claim.CreatedAt.Kind);
        Assert.Equal(claim.Id, Assert.Single(listed!).Id);
    }

    [Fact]
    public async Task Action_is_optional_and_blank_becomes_null()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);

        var claim = await AddAsync(admin, job.Id, Claim(action: "  "));

        Assert.Null(claim.Action);
    }

    [Theory]
    [InlineData("", "orsak", 1)]
    [InlineData("beskrivning", " ", 1)]
    [InlineData("beskrivning", "orsak", -1)]
    [InlineData("beskrivning", "orsak", 1.234)]
    [InlineData("beskrivning", "orsak", 10000000)]
    public async Task Invalid_values_are_400(string description, string cause, double cost)
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);

        var response = await admin.PostAsJsonAsync($"/api/jobs/{job.Id}/claims", new SaveClaimRequest(description, cause, null, (decimal)cost), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Overlong_text_is_400()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        var tooLong = new string('x', 501);

        foreach (var request in new[] { new SaveClaimRequest(tooLong, "c", null, 1), new SaveClaimRequest("d", tooLong, null, 1), new SaveClaimRequest("d", "c", tooLong, 1) })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"/api/jobs/{job.Id}/claims", request, Ct)).StatusCode);
        }
    }

    [Fact]
    public async Task Unknown_job_is_404()
    {
        var admin = await Fixture.LoginAsAdminAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/jobs/999999/claims", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync("/api/jobs/999999/claims", Claim(), Ct)).StatusCode);
    }

    [Fact]
    public async Task Update_with_stale_version_is_409_and_unknown_is_404()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        var claim = await AddAsync(admin, job.Id);

        var first = await UpdateAsync(admin, claim, Claim("Ny åtgärd", 2000m));
        var second = await UpdateAsync(admin, claim, Claim("Annan åtgärd"));
        var missing = await UpdateAsync(admin, claim with { Id = 999999 }, Claim());

        var updated = (await first.Content.ReadFromJsonAsync<ClaimDto>(Ct))!;
        Assert.Equal(("Ny åtgärd", 2000m, 2), (updated.Action, updated.Cost, updated.Version));
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Employee_can_update_and_delete_with_current_version()
    {
        var employee = await Fixture.LoginAsEmployeeAsync();
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        var claim = await AddAsync(admin, job.Id);

        var updated = await UpdateAsync(employee, claim, Claim(cost: 99m));
        var stale = await employee.DeleteAsync($"/api/claims/{claim.Id}?version={claim.Version}", Ct);
        var current = (await updated.Content.ReadFromJsonAsync<ClaimDto>(Ct))!;
        var deleted = await employee.DeleteAsync($"/api/claims/{claim.Id}?version={current.Version}", Ct);
        var again = await employee.DeleteAsync($"/api/claims/{claim.Id}?version={current.Version}", Ct);

        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);
    }
}
