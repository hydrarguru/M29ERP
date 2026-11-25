using System.Net;
using System.Net.Http.Json;
using M29.Contracts;
using static M29.Api.Tests.TimeEntryTests;

namespace M29.Api.Tests;

public class StatusEntryTests(ApiFixture fixture) : ApiTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    internal static readonly DateOnly Today = new(2026, 11, 15);

    internal static SaveStatusEntryRequest Entry(string text = "Väggarna är monterade.", DateOnly? date = null) => new(date ?? Today, text);

    internal static async Task<StatusEntryDto> AddAsync(HttpClient client, int jobId, SaveStatusEntryRequest? request = null)
    {
        var response = await client.PostAsJsonAsync($"/api/jobs/{jobId}/status-entries", request ?? Entry(), Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<StatusEntryDto>(Ct))!;
    }

    private static Task<HttpResponseMessage> UpdateAsync(HttpClient client, StatusEntryDto entry, SaveStatusEntryRequest request) =>
        client.PutAsJsonAsync($"/api/status-entries/{entry.Id}", new UpdateStatusEntryRequest(request, entry.Version), Ct);

    [Fact]
    public async Task Create_sets_author_and_lists_newest_first()
    {
        var employee = await Fixture.LoginAsEmployeeAsync();
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        var older = await AddAsync(admin, job.Id, Entry("Äldre", Today.AddDays(-2)));
        var newer = await AddAsync(employee, job.Id, Entry("Nyare"));
        var sameDay = await AddAsync(admin, job.Id, Entry("Samma dag"));

        var listed = await employee.GetFromJsonAsync<List<StatusEntryDto>>($"/api/jobs/{job.Id}/status-entries", Ct);

        Assert.Equal(("Anna Anställd", Today, 1), (newer.AuthorName, newer.Date, newer.Version));
        Assert.Empty(newer.Images);
        Assert.Equal(DateTimeKind.Utc, newer.CreatedAt.Kind);
        Assert.Equal([sameDay.Id, newer.Id, older.Id], listed!.Select(e => e.Id));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Empty_text_is_400(string text)
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);

        var response = await admin.PostAsJsonAsync($"/api/jobs/{job.Id}/status-entries", Entry(text), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Text_limit_is_10000_characters()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);

        var allowed = await admin.PostAsJsonAsync($"/api/jobs/{job.Id}/status-entries", Entry(new string('å', 10_000)), Ct);
        var tooLong = await admin.PostAsJsonAsync($"/api/jobs/{job.Id}/status-entries", Entry(new string('å', 10_001)), Ct);

        Assert.Equal(HttpStatusCode.Created, allowed.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
    }

    [Fact]
    public async Task Future_date_is_400_and_today_in_Stockholm_is_allowed()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        Fixture.Time.Now = new DateTimeOffset(2026, 11, 15, 23, 30, 0, TimeSpan.Zero);

        var today = await admin.PostAsJsonAsync($"/api/jobs/{job.Id}/status-entries", Entry(date: Today.AddDays(1)), Ct);
        var tomorrow = await admin.PostAsJsonAsync($"/api/jobs/{job.Id}/status-entries", Entry(date: Today.AddDays(2)), Ct);

        Assert.Equal(HttpStatusCode.Created, today.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, tomorrow.StatusCode);
    }

    [Fact]
    public async Task Unknown_job_is_404()
    {
        var admin = await Fixture.LoginAsAdminAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/jobs/999999/status-entries", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync("/api/jobs/999999/status-entries", Entry(), Ct)).StatusCode);
    }

    [Fact]
    public async Task Employee_cannot_edit_or_delete_others_entry_but_admin_can()
    {
        var employee = await Fixture.LoginAsEmployeeAsync();
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        var entry = await AddAsync(employee, job.Id);
        var adminEntry = await AddAsync(admin, job.Id);

        var edit = await UpdateAsync(employee, adminEntry, Entry("Ändrad"));
        var delete = await employee.DeleteAsync($"/api/status-entries/{adminEntry.Id}?version={adminEntry.Version}", Ct);
        var adminEdit = await UpdateAsync(admin, entry, Entry("Ändrad av admin"));
        var adminDelete = await admin.DeleteAsync($"/api/status-entries/{entry.Id}?version=2", Ct);

        Assert.Equal(HttpStatusCode.Forbidden, edit.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, delete.StatusCode);
        Assert.Equal(HttpStatusCode.OK, adminEdit.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, adminDelete.StatusCode);
    }

    [Fact]
    public async Task Author_can_edit_own_and_stale_version_is_409()
    {
        var employee = await Fixture.LoginAsEmployeeAsync();
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        var entry = await AddAsync(employee, job.Id);

        var first = await UpdateAsync(employee, entry, Entry("Ändrad", Today.AddDays(-1)));
        var second = await UpdateAsync(employee, entry, Entry("Konflikt"));
        var staleDelete = await employee.DeleteAsync($"/api/status-entries/{entry.Id}?version={entry.Version}", Ct);
        var missing = await employee.PutAsJsonAsync("/api/status-entries/999999", new UpdateStatusEntryRequest(Entry(), 1), Ct);

        var updated = (await first.Content.ReadFromJsonAsync<StatusEntryDto>(Ct))!;
        Assert.Equal(("Ändrad", Today.AddDays(-1), 2), (updated.Text, updated.Date, updated.Version));
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, staleDelete.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }
}
