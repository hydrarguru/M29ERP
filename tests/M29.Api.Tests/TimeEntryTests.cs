using System.Net;
using System.Net.Http.Json;
using M29.Contracts;

namespace M29.Api.Tests;

public class TimeEntryTests(ApiFixture fixture) : ApiTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly DateOnly Today = new(2026, 11, 15);

    internal static async Task<JobDto> CreateJobAsync(HttpClient admin, string title = "Mässmonter")
    {
        var customer = await (await admin.PostAsJsonAsync("/api/customers", CustomerTests.Customer(), Ct)).Content.ReadFromJsonAsync<CustomerDto>(Ct);
        var response = await admin.PostAsJsonAsync("/api/jobs", new SaveJobRequest(customer!.Id, title, null, null, null, null, null), Ct);
        return (await response.Content.ReadFromJsonAsync<JobDto>(Ct))!;
    }

    internal static SaveTimeEntryRequest Entry(int jobId, decimal hours = 7.5m, DateOnly? date = null, int? userId = null) =>
        new(userId, jobId, date ?? Today, hours, "Montering", "Monterade väggar");

    internal static async Task<TimeEntryDto> ReportAsync(HttpClient client, SaveTimeEntryRequest request)
    {
        var response = await client.PostAsJsonAsync("/api/time-entries", request, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<TimeEntryDto>(Ct))!;
    }

    private static async Task<int> UserIdAsync(HttpClient admin, string username) =>
        (await admin.GetFromJsonAsync<List<UserDto>>("/api/users", Ct))!.Single(u => u.Username == username).Id;

    private static Task<HttpResponseMessage> UpdateAsync(HttpClient client, TimeEntryDto entry, SaveTimeEntryRequest request) =>
        client.PutAsJsonAsync($"/api/time-entries/{entry.Id}", new UpdateTimeEntryRequest(request, entry.Version), Ct);

    private static Task<HttpResponseMessage> DeleteAsync(HttpClient client, TimeEntryDto entry, int? version = null) =>
        client.DeleteAsync($"/api/time-entries/{entry.Id}?version={version ?? entry.Version}", Ct);

    [Fact]
    public async Task Employee_reports_own_time()
    {
        var employee = await Fixture.LoginAsEmployeeAsync();
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);

        var entry = await ReportAsync(employee, Entry(job.Id));

        Assert.Equal(await UserIdAsync(admin, ApiFixture.EmployeeUsername), entry.UserId);
        Assert.Equal("Anna Anställd", entry.UserName);
        Assert.Equal((job.Number, "Mässmonter"), (entry.JobNumber, entry.JobTitle));
        Assert.Equal((Today, 7.5m, "Montering", "Monterade väggar"), (entry.Date, entry.Hours, entry.Activity, entry.Comment));
    }

    [Fact]
    public async Task Admin_reports_for_employee()
    {
        var employee = await Fixture.LoginAsEmployeeAsync();
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        var employeeId = await UserIdAsync(admin, ApiFixture.EmployeeUsername);

        var entry = await ReportAsync(admin, Entry(job.Id, userId: employeeId));

        Assert.Equal(employeeId, entry.UserId);
        var seen = await employee.GetFromJsonAsync<List<TimeEntryDto>>($"/api/time-entries?userId={employeeId}", Ct);
        Assert.Equal(entry.Id, Assert.Single(seen!).Id);
    }

    [Fact]
    public async Task Employee_cannot_report_or_change_for_someone_else()
    {
        var employee = await Fixture.LoginAsEmployeeAsync();
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        var adminId = await UserIdAsync(admin, ApiFixture.AdminUsername);
        var adminEntry = await ReportAsync(admin, Entry(job.Id));
        var ownEntry = await ReportAsync(employee, Entry(job.Id, 1m));

        var create = await employee.PostAsJsonAsync("/api/time-entries", Entry(job.Id, userId: adminId), Ct);
        var update = await UpdateAsync(employee, adminEntry, Entry(job.Id, 1m));
        var delete = await DeleteAsync(employee, adminEntry);
        var moveToAdmin = await UpdateAsync(employee, ownEntry, Entry(job.Id, 1m, userId: adminId));

        Assert.Equal(
            [HttpStatusCode.Forbidden, HttpStatusCode.Forbidden, HttpStatusCode.Forbidden, HttpStatusCode.Forbidden],
            new[] { create.StatusCode, update.StatusCode, delete.StatusCode, moveToAdmin.StatusCode });
        var all = await admin.GetFromJsonAsync<List<TimeEntryDto>>("/api/time-entries", Ct);
        Assert.Equal([7.5m, 1m], all!.Select(e => e.Hours));
    }

    [Fact]
    public async Task Filters_by_user_job_and_date_range()
    {
        var employee = await Fixture.LoginAsEmployeeAsync();
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        var other = await CreateJobAsync(admin, "Butiksinredning");
        var employeeId = await UserIdAsync(admin, ApiFixture.EmployeeUsername);
        var inRange = await ReportAsync(employee, Entry(job.Id, 1m, new DateOnly(2026, 11, 10)));
        var lastDay = await ReportAsync(employee, Entry(job.Id, 2m, new DateOnly(2026, 11, 12)));
        await ReportAsync(employee, Entry(job.Id, 3m, new DateOnly(2026, 11, 13)));
        await ReportAsync(employee, Entry(other.Id, 4m, new DateOnly(2026, 11, 11)));
        await ReportAsync(admin, Entry(job.Id, 5m, new DateOnly(2026, 11, 11)));

        var found = await admin.GetFromJsonAsync<List<TimeEntryDto>>(
            $"/api/time-entries?userId={employeeId}&jobId={job.Id}&from=2026-11-10&to=2026-11-12", Ct);

        Assert.Equal([inRange.Id, lastDay.Id], found!.Select(e => e.Id));
    }

    [Fact]
    public async Task Update_changes_entry_and_bumps_version()
    {
        var employee = await Fixture.LoginAsEmployeeAsync();
        var job = await CreateJobAsync(await Fixture.LoginAsAdminAsync());
        var entry = await ReportAsync(employee, Entry(job.Id));

        var response = await UpdateAsync(employee, entry, Entry(job.Id, 6m) with { Activity = " Rivning ", Comment = " " });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.Content.ReadFromJsonAsync<TimeEntryDto>(Ct);
        Assert.Equal((6m, "Rivning", (string?)null, entry.Version + 1), (updated!.Hours, updated.Activity, updated.Comment, updated.Version));
    }

    [Fact]
    public async Task Update_or_delete_with_stale_version_returns_409()
    {
        var employee = await Fixture.LoginAsEmployeeAsync();
        var job = await CreateJobAsync(await Fixture.LoginAsAdminAsync());
        var entry = await ReportAsync(employee, Entry(job.Id));
        Assert.Equal(HttpStatusCode.OK, (await UpdateAsync(employee, entry, Entry(job.Id, 6m))).StatusCode);

        var update = await UpdateAsync(employee, entry, Entry(job.Id, 5m));
        var delete = await DeleteAsync(employee, entry);

        Assert.Equal((HttpStatusCode.Conflict, HttpStatusCode.Conflict), (update.StatusCode, delete.StatusCode));
    }

    [Fact]
    public async Task Delete_removes_entry()
    {
        var employee = await Fixture.LoginAsEmployeeAsync();
        var job = await CreateJobAsync(await Fixture.LoginAsAdminAsync());
        var entry = await ReportAsync(employee, Entry(job.Id));

        var response = await DeleteAsync(employee, entry);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty((await employee.GetFromJsonAsync<List<TimeEntryDto>>("/api/time-entries", Ct))!);
    }

    public static TheoryData<string> InvalidCases =>
    [
        "zero-hours", "negative-hours", "over-24", "three-decimals", "eighty", "future-date", "unknown-job",
        "unknown-user", "empty-activity", "long-activity", "long-comment",
    ];

    [Theory]
    [MemberData(nameof(InvalidCases))]
    public async Task Invalid_entries_return_400(string invalidCase)
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var valid = Entry((await CreateJobAsync(admin)).Id);
        var request = invalidCase switch
        {
            "zero-hours" => valid with { Hours = 0m },
            "negative-hours" => valid with { Hours = -1m },
            "over-24" => valid with { Hours = 24.01m },
            "three-decimals" => valid with { Hours = 7.555m },
            "eighty" => valid with { Hours = 80m },
            "future-date" => valid with { Date = Today.AddDays(1) },
            "unknown-job" => valid with { JobId = valid.JobId + 1000 },
            "unknown-user" => valid with { UserId = 999_999 },
            "empty-activity" => valid with { Activity = " " },
            "long-activity" => valid with { Activity = new string('a', 101) },
            "long-comment" => valid with { Comment = new string('a', 2001) },
            _ => valid,
        };

        var response = await admin.PostAsJsonAsync("/api/time-entries", request, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Day_total_over_24_returns_400_and_update_ignores_own_row()
    {
        var employee = await Fixture.LoginAsEmployeeAsync();
        var job = await CreateJobAsync(await Fixture.LoginAsAdminAsync());
        var long_ = await ReportAsync(employee, Entry(job.Id, 16m));

        var tooMuch = await employee.PostAsJsonAsync("/api/time-entries", Entry(job.Id, 9m), Ct);
        await ReportAsync(employee, Entry(job.Id, 8m));
        var shorten = await UpdateAsync(employee, long_, Entry(job.Id, 15m));
        var otherDay = await employee.PostAsJsonAsync("/api/time-entries", Entry(job.Id, 9m, Today.AddDays(-1)), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, tooMuch.StatusCode);
        Assert.Equal(HttpStatusCode.OK, shorten.StatusCode);
        Assert.Equal(HttpStatusCode.Created, otherDay.StatusCode);
    }

    [Fact]
    public async Task Inactive_user_returns_400()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        var created = await admin.PostAsJsonAsync("/api/users",
            new CreateUserRequest($"former-{Guid.NewGuid():N}@m29.test", "Före Detta", "former-password-1", Roles.Employee), Ct);
        var user = (await created.Content.ReadFromJsonAsync<UserDto>(Ct))!;
        await admin.PutAsJsonAsync($"/api/users/{user.Id}", new UpdateUserRequest(user.Name, user.Role, false, null), Ct);

        var response = await admin.PostAsJsonAsync("/api/time-entries", Entry(job.Id, userId: user.Id), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Unknown_entry_returns_404()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);

        var update = await admin.PutAsJsonAsync("/api/time-entries/999999", new UpdateTimeEntryRequest(Entry(job.Id), 1), Ct);
        var delete = await admin.DeleteAsync("/api/time-entries/999999?version=1", Ct);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (update.StatusCode, delete.StatusCode));
    }
}
