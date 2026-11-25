using System.Net;
using System.Net.Http.Json;
using M29.Contracts;
using static M29.Api.Tests.TimeEntryTests;

namespace M29.Api.Tests;

public class JobHoursTests(ApiFixture fixture) : ApiTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static SaveOfferRowRequest Labour(decimal hours) => new(OfferRowKind.Labour, "Montering", hours, 650m, 0m);

    private static readonly SaveOfferRowRequest Wood = new(OfferRowKind.Material, "Virke", 50m, 123.45m, 20m);

    private static async Task<OfferDto> OfferAsync(HttpClient admin, int jobId, string status, params SaveOfferRowRequest[] rows)
    {
        var offer = (await (await admin.PostAsJsonAsync($"/api/jobs/{jobId}/offers", new CreateOfferRequest(null), Ct)).Content.ReadFromJsonAsync<OfferDto>(Ct))!;
        offer = (await (await admin.PutAsJsonAsync($"/api/offers/{offer.Id}", new UpdateOfferRequest(null, rows, offer.Version), Ct)).Content.ReadFromJsonAsync<OfferDto>(Ct))!;
        if (status == OfferStatus.Draft) return offer;
        var response = await admin.PostAsJsonAsync($"/api/offers/{offer.Id}/status", new SetOfferStatusRequest(status, offer.Version), Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OfferDto>(Ct))!;
    }

    private static async Task<JobHoursDto> HoursAsync(HttpClient client, int jobId) =>
        Assert.Single((await client.GetFromJsonAsync<List<JobHoursDto>>($"/api/jobs/hours?jobId={jobId}", Ct))!);

    [Fact]
    public async Task Job_without_approved_offer_has_no_budget()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        await OfferAsync(admin, job.Id, OfferStatus.Draft, Labour(8m));
        await ReportAsync(admin, Entry(job.Id, 10m));

        var hours = await HoursAsync(admin, job.Id);

        Assert.Equal(new JobHoursDto(job.Id, 10m, null, 0m, null, BudgetLevel.None), hours);
    }

    [Fact]
    public async Task Only_labour_rows_of_approved_offer_count()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        await OfferAsync(admin, job.Id, OfferStatus.Rejected, Labour(100m));
        await OfferAsync(admin, job.Id, OfferStatus.Sent, Labour(70m));
        await OfferAsync(admin, job.Id, OfferStatus.Approved, Labour(30m), Wood, Labour(10m));

        var hours = await HoursAsync(admin, job.Id);

        Assert.Equal((0m, 40m, 40m, BudgetLevel.Ok), (hours.ReportedHours, hours.OfferedHours, hours.BudgetHours, hours.Level));
    }

    [Fact]
    public async Task Warning_at_80_percent_and_over_at_100()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        await OfferAsync(admin, job.Id, OfferStatus.Approved, Labour(40m));
        await ReportAsync(admin, Entry(job.Id, 16m, new DateOnly(2026, 11, 10)));
        await ReportAsync(admin, Entry(job.Id, 16m, new DateOnly(2026, 11, 11)));

        var warning = await HoursAsync(admin, job.Id);
        await ReportAsync(admin, Entry(job.Id, 8m, new DateOnly(2026, 11, 12)));
        var over = await HoursAsync(admin, job.Id);

        Assert.Equal((32m, BudgetLevel.Warning), (warning.ReportedHours, warning.Level));
        Assert.Equal((40m, BudgetLevel.Over), (over.ReportedHours, over.Level));
    }

    [Fact]
    public async Task Approved_offer_without_labour_has_zero_budget()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        await OfferAsync(admin, job.Id, OfferStatus.Approved, Wood);
        await ReportAsync(admin, Entry(job.Id, 1m));

        var hours = await HoursAsync(admin, job.Id);

        Assert.Equal((0m, BudgetLevel.Over), (hours.OfferedHours, hours.Level));
    }

    [Fact]
    public async Task Employee_sees_hours_but_no_cost()
    {
        var employee = await Fixture.LoginAsEmployeeAsync();
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        await OfferAsync(admin, job.Id, OfferStatus.Approved, Labour(40m), Wood);

        var response = await employee.GetAsync("/api/jobs/hours", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadAsStringAsync(Ct);
        Assert.DoesNotContain("123.45", json);
        Assert.Equal(40m, Assert.Single((await response.Content.ReadFromJsonAsync<List<JobHoursDto>>(Ct))!).OfferedHours);
    }

    [Fact]
    public async Task All_jobs_are_listed_without_filter()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var first = await CreateJobAsync(admin);
        var second = await CreateJobAsync(admin, "Butiksinredning");

        var hours = await admin.GetFromJsonAsync<List<JobHoursDto>>("/api/jobs/hours", Ct);

        Assert.Equal([first.Id, second.Id], hours!.Select(h => h.JobId).Order());
    }

    [Fact]
    public async Task Unknown_job_returns_empty_list()
    {
        var admin = await Fixture.LoginAsAdminAsync();

        var hours = await admin.GetFromJsonAsync<List<JobHoursDto>>("/api/jobs/hours?jobId=999999", Ct);

        Assert.Empty(hours!);
    }

    private static async Task ReportTotalAsync(HttpClient client, int jobId, decimal total)
    {
        for (var day = 1; total > 0; day++, total -= 24m)
        {
            await ReportAsync(client, Entry(jobId, Math.Min(total, 24m), new DateOnly(2026, 11, day)));
        }
    }

    private static async Task<(HttpClient Admin, JobDto Job)> JobWithApprovedOfferAsync(ApiFixture fixture, decimal reported)
    {
        var admin = await fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        await OfferAsync(admin, job.Id, OfferStatus.Approved, Labour(40m));
        await ReportTotalAsync(admin, job.Id, reported);
        return (admin, job);
    }

    [Fact]
    public async Task Approved_extra_hours_raise_budget_and_extra_hours()
    {
        var (admin, job) = await JobWithApprovedOfferAsync(Fixture, 31m);
        var extra = await ExtraWorkTests.AddAsync(admin, job.Id, ExtraWorkTests.Extra(10m));
        await ExtraWorkTests.SetStatusAsync(admin, extra, ExtraWorkStatus.Approved);

        var hours = await HoursAsync(admin, job.Id);

        Assert.Equal((40m, 10m, 50m, BudgetLevel.Ok), (hours.OfferedHours, hours.ExtraHours, hours.BudgetHours, hours.Level));
    }

    [Fact]
    public async Task Level_drops_when_extra_work_is_approved()
    {
        var (admin, job) = await JobWithApprovedOfferAsync(Fixture, 36m);
        var extra = await ExtraWorkTests.AddAsync(admin, job.Id, ExtraWorkTests.Extra(10m));

        var before = await HoursAsync(admin, job.Id);
        await ExtraWorkTests.SetStatusAsync(admin, extra, ExtraWorkStatus.Approved);
        var after = await HoursAsync(admin, job.Id);

        Assert.Equal((BudgetLevel.Warning, BudgetLevel.Ok), (before.Level, after.Level));
    }

    [Fact]
    public async Task Proposed_and_declined_extra_hours_do_not_count()
    {
        var (admin, job) = await JobWithApprovedOfferAsync(Fixture, 10m);
        await ExtraWorkTests.AddAsync(admin, job.Id, ExtraWorkTests.Extra(5m));
        var declined = await ExtraWorkTests.AddAsync(admin, job.Id, ExtraWorkTests.Extra(7m));
        await ExtraWorkTests.SetStatusAsync(admin, declined, ExtraWorkStatus.Declined);

        var hours = await HoursAsync(admin, job.Id);

        Assert.Equal((0m, 40m), (hours.ExtraHours, hours.BudgetHours));
    }

    [Fact]
    public async Task Extra_hours_without_approved_offer_give_no_budget()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        await ReportAsync(admin, Entry(job.Id, 10m));
        var extra = await ExtraWorkTests.AddAsync(admin, job.Id, ExtraWorkTests.Extra(10m));
        await ExtraWorkTests.SetStatusAsync(admin, extra, ExtraWorkStatus.Approved);

        var hours = await HoursAsync(admin, job.Id);

        Assert.Equal((10m, null, BudgetLevel.None), (hours.ExtraHours, hours.BudgetHours, hours.Level));
    }

    [Fact]
    public async Task Several_approved_extra_works_sum_in_one_row_per_job()
    {
        var (admin, job) = await JobWithApprovedOfferAsync(Fixture, 10m);
        foreach (var amount in new[] { 2m, 3.5m, 4m })
        {
            await ExtraWorkTests.SetStatusAsync(admin, await ExtraWorkTests.AddAsync(admin, job.Id, ExtraWorkTests.Extra(amount)), ExtraWorkStatus.Approved);
        }

        var all = (await admin.GetFromJsonAsync<List<JobHoursDto>>("/api/jobs/hours", Ct))!;

        var hours = Assert.Single(all);
        Assert.Equal((9.5m, 49.5m, 10m), (hours.ExtraHours, hours.BudgetHours, hours.ReportedHours));
    }

    [Fact]
    public async Task Deleting_approved_extra_work_lowers_budget()
    {
        var (admin, job) = await JobWithApprovedOfferAsync(Fixture, 10m);
        var approved = await ExtraWorkTests.SetStatusAsync(admin, await ExtraWorkTests.AddAsync(admin, job.Id), ExtraWorkStatus.Approved);

        await admin.DeleteAsync($"/api/extra-works/{approved.Id}?version={approved.Version}", Ct);

        Assert.Equal(40m, (await HoursAsync(admin, job.Id)).BudgetHours);
    }
}
