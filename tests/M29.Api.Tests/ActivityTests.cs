using System.Net;
using System.Net.Http.Json;
using M29.Contracts;

namespace M29.Api.Tests;

public class ActivityTests(ApiFixture fixture) : ApiTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Admin_creates_renames_lists_and_deletes_activity()
    {
        var admin = await Fixture.LoginAsAdminAsync();

        var created = await (await admin.PostAsJsonAsync("/api/activities", new SaveNameRequest("Målning"), Ct)).Content.ReadFromJsonAsync<ActivityDto>(Ct);
        await admin.PutAsJsonAsync($"/api/activities/{created!.Id}", new SaveNameRequest("Lackering"), Ct);
        var listed = await admin.GetFromJsonAsync<List<ActivityDto>>("/api/activities", Ct);
        var deleted = await admin.DeleteAsync($"/api/activities/{created.Id}", Ct);

        Assert.Equal(["Lackering", "Montering", "Rivning"], listed!.Select(a => a.Name));
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
    }

    [Fact]
    public async Task Renaming_an_activity_renames_it_on_existing_time_entries()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await TimeEntryTests.CreateJobAsync(admin);
        await TimeEntryTests.ReportAsync(admin, TimeEntryTests.Entry(job.Id));
        var montering = (await admin.GetFromJsonAsync<List<ActivityDto>>("/api/activities", Ct))!.Single(a => a.Name == "Montering");

        await admin.PutAsJsonAsync($"/api/activities/{montering.Id}", new SaveNameRequest("Montage"), Ct);

        var entries = await admin.GetFromJsonAsync<List<TimeEntryDto>>("/api/time-entries", Ct);
        Assert.Equal("Montage", Assert.Single(entries!).Activity);
    }

    [Fact]
    public async Task Duplicate_name_returns_409()
    {
        var admin = await Fixture.LoginAsAdminAsync();

        var response = await admin.PostAsJsonAsync("/api/activities", new SaveNameRequest("montering"), Ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Employee_can_list_but_not_change()
    {
        var employee = await Fixture.LoginAsEmployeeAsync();

        var list = await employee.GetAsync("/api/activities", Ct);
        var create = await employee.PostAsJsonAsync("/api/activities", new SaveNameRequest("Film"), Ct);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.Forbidden), (list.StatusCode, create.StatusCode));
    }

    [Theory]
    [InlineData(" ")]
    [InlineData("0123456789012345678901234567890123456789012345678901234567890123456789012345678901234567890123456789x")]
    public async Task Invalid_name_returns_400(string name)
    {
        var admin = await Fixture.LoginAsAdminAsync();

        var response = await admin.PostAsJsonAsync("/api/activities", new SaveNameRequest(name), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Activity_used_by_a_time_entry_cannot_be_deleted()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await TimeEntryTests.CreateJobAsync(admin);
        await TimeEntryTests.ReportAsync(admin, TimeEntryTests.Entry(job.Id));
        var montering = (await admin.GetFromJsonAsync<List<ActivityDto>>("/api/activities", Ct))!.Single(a => a.Name == "Montering");

        var response = await admin.DeleteAsync($"/api/activities/{montering.Id}", Ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Unknown_activity_is_rejected_when_reporting()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await TimeEntryTests.CreateJobAsync(admin);

        var response = await admin.PostAsJsonAsync("/api/time-entries", TimeEntryTests.Entry(job.Id) with { Activity = "Hittepå" }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Legacy_activity_text_can_stay_when_hours_change_but_not_be_swapped_for_unknown_text()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await TimeEntryTests.CreateJobAsync(admin);
        var entry = await TimeEntryTests.ReportAsync(admin, TimeEntryTests.Entry(job.Id));
        await Fixture.ExecuteAsync($"UPDATE time_entries SET activity = 'Gammal text' WHERE id = {entry.Id}");
        var legacy = TimeEntryTests.Entry(job.Id, 3m) with { Activity = "Gammal text" };

        var kept = await admin.PutAsJsonAsync($"/api/time-entries/{entry.Id}", new UpdateTimeEntryRequest(legacy, entry.Version), Ct);
        var swapped = await admin.PutAsJsonAsync($"/api/time-entries/{entry.Id}", new UpdateTimeEntryRequest(legacy with { Activity = "Annan text" }, entry.Version + 1), Ct);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.BadRequest), (kept.StatusCode, swapped.StatusCode));
    }
}
