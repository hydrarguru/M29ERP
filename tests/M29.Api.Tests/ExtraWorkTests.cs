using System.Net;
using System.Net.Http.Json;
using M29.Contracts;
using static M29.Api.Tests.TimeEntryTests;

namespace M29.Api.Tests;

public class ExtraWorkTests(ApiFixture fixture) : ApiTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    internal static SaveExtraWorkRequest Extra(decimal hours = 10m, decimal amount = 6500m) => new("Extra vägg", hours, amount);

    internal static async Task<ExtraWorkDto> AddAsync(HttpClient client, int jobId, SaveExtraWorkRequest? request = null)
    {
        var response = await client.PostAsJsonAsync($"/api/jobs/{jobId}/extra-works", request ?? Extra(), Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ExtraWorkDto>(Ct))!;
    }

    internal static async Task<ExtraWorkDto> SetStatusAsync(HttpClient admin, ExtraWorkDto extra, string status)
    {
        var response = await admin.PostAsJsonAsync($"/api/extra-works/{extra.Id}/status", new SetExtraWorkStatusRequest(status, extra.Version), Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ExtraWorkDto>(Ct))!;
    }

    private static Task<HttpResponseMessage> UpdateAsync(HttpClient client, ExtraWorkDto extra, SaveExtraWorkRequest request) =>
        client.PutAsJsonAsync($"/api/extra-works/{extra.Id}", new UpdateExtraWorkRequest(request, extra.Version), Ct);

    [Fact]
    public async Task Create_returns_proposed_with_author_and_lists()
    {
        var employee = await Fixture.LoginAsEmployeeAsync();
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);

        var extra = await AddAsync(employee, job.Id);

        var listed = await employee.GetFromJsonAsync<List<ExtraWorkDto>>($"/api/jobs/{job.Id}/extra-works", Ct);
        Assert.Equal((job.Id, "Extra vägg", 10m, 6500m, ExtraWorkStatus.Proposed, "Anna Anställd", 1), (extra.JobId, extra.Description, extra.Hours, extra.Amount, extra.Status, extra.CreatedByName, extra.Version));
        Assert.Equal(DateTimeKind.Utc, extra.CreatedAt.Kind);
        Assert.Equal(extra.Id, Assert.Single(listed!).Id);
    }

    [Fact]
    public async Task Unknown_job_is_404()
    {
        var admin = await Fixture.LoginAsAdminAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/jobs/999999/extra-works", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync("/api/jobs/999999/extra-works", Extra(), Ct)).StatusCode);
    }

    [Theory]
    [InlineData("", 1, 1)]
    [InlineData("   ", 1, 1)]
    [InlineData("x", -1, 1)]
    [InlineData("x", 1, -1)]
    [InlineData("x", 1.234, 1)]
    [InlineData("x", 1, 1.234)]
    [InlineData("x", 10000000, 1)]
    [InlineData("x", 1, 10000000)]
    public async Task Invalid_values_are_400(string description, double hours, double amount)
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);

        var response = await admin.PostAsJsonAsync($"/api/jobs/{job.Id}/extra-works", new SaveExtraWorkRequest(description, (decimal)hours, (decimal)amount), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Overlong_description_is_400_and_zero_values_are_allowed()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);

        var tooLong = await admin.PostAsJsonAsync($"/api/jobs/{job.Id}/extra-works", new SaveExtraWorkRequest(new string('x', 501), 1, 1), Ct);
        var zero = await admin.PostAsJsonAsync($"/api/jobs/{job.Id}/extra-works", new SaveExtraWorkRequest(new string('x', 500), 0, 0), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Equal(HttpStatusCode.Created, zero.StatusCode);
    }

    [Fact]
    public async Task Employee_can_update_proposed_but_not_decided()
    {
        var employee = await Fixture.LoginAsEmployeeAsync();
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        var extra = await AddAsync(employee, job.Id);

        var updated = await UpdateAsync(employee, extra, Extra(12m, 7000m));
        var current = (await updated.Content.ReadFromJsonAsync<ExtraWorkDto>(Ct))!;
        var approved = await SetStatusAsync(admin, current, ExtraWorkStatus.Approved);
        var afterDecision = await UpdateAsync(employee, approved, Extra(1m, 1m));
        var byAdmin = await UpdateAsync(admin, approved, Extra(13m, 7100m));

        Assert.Equal((12m, 7000m, 2), (current.Hours, current.Amount, current.Version));
        Assert.Equal(HttpStatusCode.Conflict, afterDecision.StatusCode);
        Assert.Equal(HttpStatusCode.OK, byAdmin.StatusCode);
    }

    [Fact]
    public async Task Only_admin_sets_status_and_deletes()
    {
        var employee = await Fixture.LoginAsEmployeeAsync();
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        var extra = await AddAsync(employee, job.Id);

        var status = await employee.PostAsJsonAsync($"/api/extra-works/{extra.Id}/status", new SetExtraWorkStatusRequest(ExtraWorkStatus.Approved, extra.Version), Ct);
        var delete = await employee.DeleteAsync($"/api/extra-works/{extra.Id}?version={extra.Version}", Ct);

        Assert.Equal(HttpStatusCode.Forbidden, status.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, delete.StatusCode);
    }

    [Fact]
    public async Task Status_change_with_stale_version_or_unknown_status()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        var extra = await AddAsync(admin, job.Id);

        var unknown = await admin.PostAsJsonAsync($"/api/extra-works/{extra.Id}/status", new SetExtraWorkStatusRequest("Nope", extra.Version), Ct);
        await SetStatusAsync(admin, extra, ExtraWorkStatus.Declined);
        var stale = await admin.PostAsJsonAsync($"/api/extra-works/{extra.Id}/status", new SetExtraWorkStatusRequest(ExtraWorkStatus.Approved, extra.Version), Ct);
        var missing = await admin.PostAsJsonAsync("/api/extra-works/999999/status", new SetExtraWorkStatusRequest(ExtraWorkStatus.Approved, 1), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Concurrent_update_second_is_409()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        var extra = await AddAsync(admin, job.Id);

        var first = await UpdateAsync(admin, extra, Extra(11m, 1m));
        var second = await UpdateAsync(admin, extra, Extra(12m, 2m));

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [Fact]
    public async Task Delete_requires_current_version_and_removes()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        var extra = await AddAsync(admin, job.Id);

        var stale = await admin.DeleteAsync($"/api/extra-works/{extra.Id}?version=99", Ct);
        var deleted = await admin.DeleteAsync($"/api/extra-works/{extra.Id}?version={extra.Version}", Ct);
        var again = await admin.DeleteAsync($"/api/extra-works/{extra.Id}?version={extra.Version}", Ct);

        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);
    }
}
