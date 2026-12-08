using System.Net;
using System.Net.Http.Json;
using M29.Api.Files;
using M29.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace M29.Api.Tests;

public class JobArchiveTests(ApiFixture fixture) : ApiTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<HttpResponseMessage> ArchiveAsync(HttpClient client, JobDto job, int? version = null) =>
        client.PostAsJsonAsync($"/api/jobs/{job.Id}/archive", new JobVersionRequest(version ?? job.Version), Ct);

    private static Task<HttpResponseMessage> RestoreAsync(HttpClient client, JobDto job, int? version = null) =>
        client.PostAsJsonAsync($"/api/jobs/{job.Id}/restore", new JobVersionRequest(version ?? job.Version), Ct);

    private static async Task<JobDto> ReadAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JobDto>(Ct))!;
    }

    private static async Task<List<JobDto>> ListAsync(HttpClient client, string query = "") =>
        (await client.GetFromJsonAsync<List<JobDto>>($"/api/jobs{query}", Ct))!;

    private static async Task<JobDto> NewJobAsync(HttpClient client, int customerId, string title = "Skylt") =>
        (await (await client.PostAsJsonAsync("/api/jobs", new SaveJobRequest(customerId, title, null, null, null, null, null), Ct)).Content.ReadFromJsonAsync<JobDto>(Ct))!;

    private async Task<(HttpClient Admin, CustomerDto Customer, JobDto Job)> SetupAsync()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await TimeEntryTests.CreateJobAsync(admin);
        var customer = (await admin.GetFromJsonAsync<List<CustomerDto>>("/api/customers", Ct))!.Single();
        return (admin, customer, job);
    }

    [Fact]
    public async Task Archived_job_is_hidden_from_the_default_list_and_shown_in_the_archive_list()
    {
        var (admin, _, job) = await SetupAsync();

        var archived = await ReadAsync(await ArchiveAsync(admin, job));

        Assert.True(archived.Archived);
        Assert.Empty(await ListAsync(admin));
        Assert.Equal([job.Id], (await ListAsync(admin, "?archived=true")).Select(j => j.Id));
    }

    [Fact]
    public async Task Employee_can_archive_and_restore()
    {
        var (admin, _, job) = await SetupAsync();
        var employee = await Fixture.LoginAsEmployeeAsync();

        var archived = await ReadAsync(await ArchiveAsync(employee, job));
        var restored = await ReadAsync(await RestoreAsync(employee, archived));

        Assert.False(restored.Archived);
        Assert.Equal([job.Id], (await ListAsync(admin)).Select(j => j.Id));
    }

    [Fact]
    public async Task Archive_with_a_stale_version_conflicts()
    {
        var (admin, _, job) = await SetupAsync();

        Assert.Equal(HttpStatusCode.Conflict, (await ArchiveAsync(admin, job, job.Version + 5)).StatusCode);
    }

    [Fact]
    public async Task Archiving_an_archived_job_conflicts_and_restoring_an_active_job_conflicts()
    {
        var (admin, _, job) = await SetupAsync();

        Assert.Equal(HttpStatusCode.Conflict, (await RestoreAsync(admin, job)).StatusCode);
        var archived = await ReadAsync(await ArchiveAsync(admin, job));
        Assert.Equal(HttpStatusCode.Conflict, (await ArchiveAsync(admin, archived)).StatusCode);
    }

    [Fact]
    public async Task Unknown_job_is_not_found()
    {
        var (admin, _, job) = await SetupAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await ArchiveAsync(admin, job with { Id = 9999 })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync("/api/jobs/9999", Ct)).StatusCode);
    }

    [Fact]
    public async Task Archived_job_cannot_be_edited_or_moved()
    {
        var (admin, customer, job) = await SetupAsync();
        var archived = await ReadAsync(await ArchiveAsync(admin, job));
        var columns = (await admin.GetFromJsonAsync<List<ColumnDto>>("/api/columns", Ct))!;

        var edit = await admin.PutAsJsonAsync($"/api/jobs/{job.Id}",
            new UpdateJobRequest(new SaveJobRequest(customer.Id, "Ny titel", null, null, null, null, null), archived.Version), Ct);
        var move = await admin.PostAsJsonAsync($"/api/jobs/{job.Id}/move", new MoveJobRequest(columns[1].Id, 0, archived.Version), Ct);

        Assert.Equal(HttpStatusCode.Conflict, edit.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, move.StatusCode);
    }

    [Fact]
    public async Task Archiving_renumbers_the_column_and_restoring_puts_the_job_last()
    {
        var (admin, customer, first) = await SetupAsync();
        var second = await NewJobAsync(admin, customer.Id, "B");
        var third = await NewJobAsync(admin, customer.Id, "C");

        var archived = await ReadAsync(await ArchiveAsync(admin, first));
        var remaining = await ListAsync(admin);
        Assert.Equal([second.Id, third.Id], remaining.Select(j => j.Id));
        Assert.Equal([0, 1], remaining.Select(j => j.Position));

        await ReadAsync(await RestoreAsync(admin, archived));
        var all = await ListAsync(admin);
        Assert.Equal([second.Id, third.Id, first.Id], all.Select(j => j.Id));
        Assert.Equal([0, 1, 2], all.Select(j => j.Position));
    }

    private IFileStore Store => Fixture.Services.GetRequiredService<IFileStore>();

    private static string CustomerFolder(CustomerDto customer) => $"{FolderNames.Root}/{FolderNames.Customer(customer.Number, customer.Name)}";

    [Fact]
    public async Task Delete_with_folder_removes_the_job_folder_but_keeps_the_customer_folder()
    {
        var (admin, customer, job) = await SetupAsync();
        var jobFolder = FolderNames.Job(job.Number, job.Title);
        Assert.Contains(await Store.ListAsync(CustomerFolder(customer)), i => i.Name == jobFolder);

        var response = await admin.DeleteAsync($"/api/jobs/{job.Id}?deleteFolder=true", Ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.DoesNotContain(await Store.ListAsync(CustomerFolder(customer)), i => i.Name == jobFolder);
        Assert.Contains(await Store.ListAsync(FolderNames.Root), i => i.Name == FolderNames.Customer(customer.Number, customer.Name));
    }

    [Fact]
    public async Task Delete_without_folder_keeps_the_job_folder()
    {
        var (admin, customer, job) = await SetupAsync();

        await admin.DeleteAsync($"/api/jobs/{job.Id}", Ct);

        Assert.Contains(await Store.ListAsync(CustomerFolder(customer)), i => i.Name == FolderNames.Job(job.Number, job.Title));
    }

    [Fact]
    public async Task Delete_with_folder_keeps_the_job_when_the_file_server_is_down()
    {
        var admin = await Fixture.LoginAsync(ApiFixture.AdminUsername, ApiFixture.AdminPassword, services =>
            services.Replace(ServiceDescriptor.Singleton<IFileStore>(new FailingFileStore())));
        var job = await FileTests.CreateJobAsync(admin, "Nere AB", "Kvar");

        Assert.Equal(HttpStatusCode.BadGateway, (await admin.DeleteAsync($"/api/jobs/{job.Id}?deleteFolder=true", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/jobs/{job.Id}", Ct)).StatusCode);
    }

    [Fact]
    public async Task Employee_cannot_delete()
    {
        var (_, _, job) = await SetupAsync();
        var employee = await Fixture.LoginAsEmployeeAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await employee.DeleteAsync($"/api/jobs/{job.Id}", Ct)).StatusCode);
    }

    [Fact]
    public async Task Admin_deletes_a_job_together_with_its_offers_links_and_follow_up()
    {
        var (admin, _, job) = await SetupAsync();
        await admin.PostAsJsonAsync($"/api/jobs/{job.Id}/offers", new CreateOfferRequest(null), Ct);
        await admin.PostAsJsonAsync($"/api/jobs/{job.Id}/links", new SaveJobLinkRequest("https://example.com", "Ritning"), Ct);

        var response = await admin.DeleteAsync($"/api/jobs/{job.Id}", Ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/jobs/{job.Id}", Ct)).StatusCode);
        Assert.Equal(0, await Fixture.QueryOneAsync<int>("SELECT COUNT(*) FROM offers"));
        Assert.Equal(0, await Fixture.QueryOneAsync<int>("SELECT COUNT(*) FROM job_links"));
    }

    [Fact]
    public async Task Job_with_time_entries_cannot_be_deleted()
    {
        var (admin, _, job) = await SetupAsync();
        await TimeEntryTests.ReportAsync(admin, TimeEntryTests.Entry(job.Id));

        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"/api/jobs/{job.Id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/jobs/{job.Id}", Ct)).StatusCode);
    }

    [Fact]
    public async Task Job_with_an_approved_offer_cannot_be_deleted()
    {
        var (admin, _, job) = await SetupAsync();
        var offer = (await (await admin.PostAsJsonAsync($"/api/jobs/{job.Id}/offers", new CreateOfferRequest(null), Ct)).Content.ReadFromJsonAsync<OfferDto>(Ct))!;
        await admin.PostAsJsonAsync($"/api/offers/{offer.Id}/status", new SetOfferStatusRequest(OfferStatus.Approved, offer.Version), Ct);

        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"/api/jobs/{job.Id}", Ct)).StatusCode);
    }

    [Fact]
    public async Task Deleted_job_number_is_not_reused()
    {
        var (admin, customer, first) = await SetupAsync();
        var second = await NewJobAsync(admin, customer.Id, "B");

        await admin.DeleteAsync($"/api/jobs/{second.Id}", Ct);
        var third = await NewJobAsync(admin, customer.Id, "C");

        Assert.Equal("1001-2611-01", first.Number);
        Assert.Equal("1001-2611-03", third.Number);
    }

    [Fact]
    public async Task Approving_an_offer_does_not_move_an_archived_job()
    {
        var (admin, _, job) = await SetupAsync();
        var offer = (await (await admin.PostAsJsonAsync($"/api/jobs/{job.Id}/offers", new CreateOfferRequest(null), Ct)).Content.ReadFromJsonAsync<OfferDto>(Ct))!;
        var archived = await ReadAsync(await ArchiveAsync(admin, job));

        await admin.PostAsJsonAsync($"/api/offers/{offer.Id}/status", new SetOfferStatusRequest(OfferStatus.Approved, offer.Version), Ct);

        var after = (await admin.GetFromJsonAsync<JobDto>($"/api/jobs/{job.Id}", Ct))!;
        Assert.Equal(archived.ColumnId, after.ColumnId);
        Assert.Equal(archived.Version, after.Version);
    }
}
