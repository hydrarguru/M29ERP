using System.Net;
using System.Net.Http.Json;
using M29.Api.Files;
using M29.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace M29.Api.Tests;

public class JobTests(ApiFixture fixture) : ApiTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<CustomerDto> CreateCustomerAsync(HttpClient client, string name = "Kund AB") =>
        (await (await client.PostAsJsonAsync("/api/customers", CustomerTests.Customer(name), Ct)).Content.ReadFromJsonAsync<CustomerDto>(Ct))!;

    private static SaveJobRequest Job(int customerId, string title = "Mässmonter") =>
        new(customerId, title, null, null, null, null, null);

    private static async Task<JobDto> CreateJobAsync(HttpClient client, SaveJobRequest request)
    {
        var response = await client.PostAsJsonAsync("/api/jobs", request, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JobDto>(Ct))!;
    }

    private static async Task<List<ColumnDto>> ColumnsAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<List<ColumnDto>>("/api/columns", Ct))!;

    private static async Task<List<JobDto>> JobsAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<List<JobDto>>("/api/jobs", Ct))!;

    [Fact]
    public async Task Create_job_creates_folders_in_the_file_store()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var customer = await CreateCustomerAsync(client, "Åkesson & Söner");
        var job = await CreateJobAsync(client, Job(customer.Id, "Bygg #5"));

        var store = Fixture.Services.GetRequiredService<IFileStore>();
        var items = await store.ListAsync($"M29 ERP/1001 Åkesson & Söner/{job.Number} Bygg #5");
        Assert.Equal(["Bilder", "Leverantörsofferter", "Mejl", "Offerter", "Rapporter"], items.Select(i => i.Name));
    }

    [Fact]
    public async Task Create_job_succeeds_when_the_file_store_is_down()
    {
        var client = await Fixture.LoginAsync(ApiFixture.AdminUsername, ApiFixture.AdminPassword, services =>
            services.Replace(ServiceDescriptor.Singleton<IFileStore>(new FailingFileStore())));
        var customer = await CreateCustomerAsync(client);
        var job = await CreateJobAsync(client, Job(customer.Id));
        Assert.Equal("1001-2611-01", job.Number);
    }

    [Fact]
    public async Task Numbers_count_per_customer_and_month()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var first = await CreateCustomerAsync(client, "Första AB");
        var second = await CreateCustomerAsync(client, "Andra AB");

        var a = await CreateJobAsync(client, Job(first.Id));
        var b = await CreateJobAsync(client, Job(first.Id));
        var c = await CreateJobAsync(client, Job(second.Id));
        Fixture.Time.Now = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);
        client = await Fixture.LoginAsEmployeeAsync();
        var d = await CreateJobAsync(client, Job(first.Id));

        Assert.Equal(["1001-2611-01", "1001-2611-02", "1002-2611-01", "1001-2612-01"], new[] { a, b, c, d }.Select(j => j.Number));
    }

    [Fact]
    public async Task Month_follows_swedish_time()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var customer = await CreateCustomerAsync(client);
        Fixture.Time.Now = new DateTimeOffset(2026, 11, 30, 23, 30, 0, TimeSpan.Zero);
        client = await Fixture.LoginAsEmployeeAsync();

        var job = await CreateJobAsync(client, Job(customer.Id));

        Assert.Equal("1001-2612-01", job.Number);
    }

    [Fact]
    public async Task Concurrent_creates_get_distinct_numbers()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var customer = await CreateCustomerAsync(client);

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(i => client.PostAsJsonAsync("/api/jobs", Job(customer.Id, $"Jobb {i}"), Ct)));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
        var numbers = await Task.WhenAll(responses.Select(async r => (await r.Content.ReadFromJsonAsync<JobDto>(Ct))!.Number));
        Assert.Equal(Enumerable.Range(1, 10).Select(i => $"1001-2611-{i:D2}"), numbers.Order());
    }

    [Fact]
    public async Task New_job_lands_last_in_first_column()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var customer = await CreateCustomerAsync(client);
        var firstColumn = (await ColumnsAsync(client))[0];

        await CreateJobAsync(client, Job(customer.Id));
        var second = await CreateJobAsync(client, Job(customer.Id));

        Assert.Equal((firstColumn.Id, 1, 1), (second.ColumnId, second.Position, second.Version));
    }

    [Fact]
    public async Task Fields_round_trip_including_dates_without_shift()
    {
        var client = await Fixture.LoginAsAdminAsync();
        var customer = await CreateCustomerAsync(client, "Åkerö AB");
        var category = (await (await client.PostAsJsonAsync("/api/categories", new SaveNameRequest("Montage"), Ct)).Content.ReadFromJsonAsync<CategoryDto>(Ct))!;
        var users = (await client.GetFromJsonAsync<List<UserDto>>("/api/users", Ct))!;
        var request = new SaveJobRequest(customer.Id, "Mässmonter Älvsjö", "Beskrivning med åäö", category.Id, users[0].Id,
            new DateOnly(2026, 11, 2), new DateOnly(2026, 11, 30));

        var created = await CreateJobAsync(client, request);
        var read = await client.GetFromJsonAsync<JobDto>($"/api/jobs/{created.Id}", Ct);

        Assert.Equal(request, new SaveJobRequest(read!.CustomerId, read.Title, read.Description, read.CategoryId, read.ResponsibleUserId, read.StartDate, read.DeliveryDate));
        Assert.Equal("Åkerö AB", read.CustomerName);
    }

    [Fact]
    public async Task Delivery_before_start_returns_400()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var customer = await CreateCustomerAsync(client);

        var response = await client.PostAsJsonAsync("/api/jobs",
            Job(customer.Id) with { StartDate = new DateOnly(2026, 11, 30), DeliveryDate = new DateOnly(2026, 11, 29) }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Empty_title_returns_400()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var customer = await CreateCustomerAsync(client);

        var response = await client.PostAsJsonAsync("/api/jobs", Job(customer.Id, " "), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Unknown_customer_category_or_user_returns_400()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var customer = await CreateCustomerAsync(client);

        var badCustomer = await client.PostAsJsonAsync("/api/jobs", Job(99999), Ct);
        var badCategory = await client.PostAsJsonAsync("/api/jobs", Job(customer.Id) with { CategoryId = 99999 }, Ct);
        var badUser = await client.PostAsJsonAsync("/api/jobs", Job(customer.Id) with { ResponsibleUserId = 99999 }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, badCustomer.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badCategory.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badUser.StatusCode);
    }

    [Fact]
    public async Task Update_bumps_version_and_rejects_stale_version()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var customer = await CreateCustomerAsync(client);
        var job = await CreateJobAsync(client, Job(customer.Id));

        var ok = await client.PutAsJsonAsync($"/api/jobs/{job.Id}", new UpdateJobRequest(Job(customer.Id, "Ny titel"), job.Version), Ct);
        var stale = await client.PutAsJsonAsync($"/api/jobs/{job.Id}", new UpdateJobRequest(Job(customer.Id, "Annan titel"), job.Version), Ct);

        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal(("Ny titel", 2), await ok.Content.ReadFromJsonAsync<JobDto>(Ct) is { } u ? (u.Title, u.Version) : default);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
    }

    [Fact]
    public async Task Update_cannot_change_number_when_customer_changes()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var first = await CreateCustomerAsync(client, "Första AB");
        var second = await CreateCustomerAsync(client, "Andra AB");
        var job = await CreateJobAsync(client, Job(first.Id));

        var response = await client.PutAsJsonAsync($"/api/jobs/{job.Id}", new UpdateJobRequest(Job(second.Id), job.Version), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Move_with_stale_version_returns_409()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var customer = await CreateCustomerAsync(client);
        var job = await CreateJobAsync(client, Job(customer.Id));
        var columns = await ColumnsAsync(client);
        await client.PostAsJsonAsync($"/api/jobs/{job.Id}/move", new MoveJobRequest(columns[1].Id, 0, job.Version), Ct);

        var response = await client.PostAsJsonAsync($"/api/jobs/{job.Id}/move", new MoveJobRequest(columns[2].Id, 0, job.Version), Ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Move_reorders_target_and_source_columns()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var customer = await CreateCustomerAsync(client);
        var columns = await ColumnsAsync(client);
        var jobs = new List<JobDto>();
        for (var i = 0; i < 4; i++) jobs.Add(await CreateJobAsync(client, Job(customer.Id, $"Jobb {i}")));
        await client.PostAsJsonAsync($"/api/jobs/{jobs[3].Id}/move", new MoveJobRequest(columns[1].Id, 0, jobs[3].Version), Ct);
        await client.PostAsJsonAsync($"/api/jobs/{jobs[2].Id}/move", new MoveJobRequest(columns[1].Id, 0, jobs[2].Version), Ct);

        var response = await client.PostAsJsonAsync($"/api/jobs/{jobs[0].Id}/move", new MoveJobRequest(columns[1].Id, 1, jobs[0].Version), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var board = await JobsAsync(client);
        string[] InColumn(int columnId) => board.Where(j => j.ColumnId == columnId).OrderBy(j => j.Position).Select(j => $"{j.Title}@{j.Position}").ToArray();
        Assert.Equal(["Jobb 2@0", "Jobb 0@1", "Jobb 3@2"], InColumn(columns[1].Id));
        Assert.Equal(["Jobb 1@0"], InColumn(columns[0].Id));
    }

    [Fact]
    public async Task Move_within_same_column_and_position_beyond_end_is_clamped()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var customer = await CreateCustomerAsync(client);
        var jobs = new List<JobDto>();
        for (var i = 0; i < 3; i++) jobs.Add(await CreateJobAsync(client, Job(customer.Id, $"Jobb {i}")));

        await client.PostAsJsonAsync($"/api/jobs/{jobs[0].Id}/move", new MoveJobRequest(jobs[0].ColumnId, 99, jobs[0].Version), Ct);

        var board = await JobsAsync(client);
        Assert.Equal(["Jobb 1@0", "Jobb 2@1", "Jobb 0@2"], board.OrderBy(j => j.Position).Select(j => $"{j.Title}@{j.Position}"));
    }

    [Fact]
    public async Task Move_to_unknown_column_returns_400()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var customer = await CreateCustomerAsync(client);
        var job = await CreateJobAsync(client, Job(customer.Id));

        var response = await client.PostAsJsonAsync($"/api/jobs/{job.Id}/move", new MoveJobRequest(99999, 0, job.Version), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task List_filters_by_customer()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var first = await CreateCustomerAsync(client, "Första AB");
        var second = await CreateCustomerAsync(client, "Andra AB");
        await CreateJobAsync(client, Job(first.Id));
        await CreateJobAsync(client, Job(second.Id));

        var jobs = await client.GetFromJsonAsync<List<JobDto>>($"/api/jobs?customerId={second.Id}", Ct);

        Assert.Equal(["1002-2611-01"], jobs!.Select(j => j.Number));
    }

    [Fact]
    public async Task Delete_customer_with_jobs_returns_409()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var customer = await CreateCustomerAsync(admin);
        await CreateJobAsync(admin, Job(customer.Id));

        var response = await admin.DeleteAsync($"/api/customers/{customer.Id}", Ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Delete_column_with_jobs_returns_409()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var customer = await CreateCustomerAsync(admin);
        var job = await CreateJobAsync(admin, Job(customer.Id));

        var response = await admin.DeleteAsync($"/api/columns/{job.ColumnId}", Ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Delete_category_in_use_returns_409()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var customer = await CreateCustomerAsync(admin);
        var category = (await (await admin.PostAsJsonAsync("/api/categories", new SaveNameRequest("Tryck"), Ct)).Content.ReadFromJsonAsync<CategoryDto>(Ct))!;
        await CreateJobAsync(admin, Job(customer.Id) with { CategoryId = category.Id });

        var response = await admin.DeleteAsync($"/api/categories/{category.Id}", Ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Concurrent_moves_into_one_column_never_fail()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var customer = await CreateCustomerAsync(client);
        var columns = await ColumnsAsync(client);
        var jobs = new List<JobDto>();
        for (var i = 0; i < 12; i++) jobs.Add(await CreateJobAsync(client, Job(customer.Id, $"Jobb {i}")));

        var responses = await Task.WhenAll(jobs.Select(j => client.PostAsJsonAsync($"/api/jobs/{j.Id}/move", new MoveJobRequest(columns[1].Id, 0, j.Version), Ct)));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        var positions = (await JobsAsync(client)).Where(j => j.ColumnId == columns[1].Id).Select(j => j.Position).Order();
        Assert.Equal(Enumerable.Range(0, 12), positions);
    }

    [Fact]
    public async Task Put_without_job_returns_400()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var customer = await CreateCustomerAsync(client);
        var job = await CreateJobAsync(client, Job(customer.Id, "Jobb"));

        var response = await client.PutAsJsonAsync($"/api/jobs/{job.Id}", new { version = job.Version }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
