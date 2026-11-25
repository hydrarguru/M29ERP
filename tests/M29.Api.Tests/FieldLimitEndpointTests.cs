using System.Net;
using System.Net.Http.Json;
using M29.Contracts;

namespace M29.Api.Tests;

public class FieldLimitEndpointTests(ApiFixture fixture) : ApiTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Long(int length) => new('x', length);

    [Fact]
    public async Task Customer_with_overlong_address_is_rejected_with_400()
    {
        var admin = await Fixture.LoginAsAdminAsync();

        var tooLong = await admin.PostAsJsonAsync("/api/customers", new SaveCustomerRequest("Kund", null, null, null, null, Long(501)), Ct);
        var exact = await admin.PostAsJsonAsync("/api/customers", new SaveCustomerRequest("Kund", null, null, null, null, Long(500)), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Equal(HttpStatusCode.Created, exact.StatusCode);
    }

    [Fact]
    public async Task Customer_update_with_overlong_name_is_rejected_with_400()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var customer = await (await admin.PostAsJsonAsync("/api/customers", CustomerTests.Customer(), Ct)).Content.ReadFromJsonAsync<CustomerDto>(Ct);

        var response = await admin.PutAsJsonAsync($"/api/customers/{customer!.Id}", CustomerTests.Customer(Long(201)), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Job_with_overlong_title_is_rejected_with_400()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var customer = await (await admin.PostAsJsonAsync("/api/customers", CustomerTests.Customer(), Ct)).Content.ReadFromJsonAsync<CustomerDto>(Ct);

        var tooLong = await admin.PostAsJsonAsync("/api/jobs", new SaveJobRequest(customer!.Id, Long(201), null, null, null, null, null), Ct);
        var exact = await admin.PostAsJsonAsync("/api/jobs", new SaveJobRequest(customer.Id, Long(200), null, null, null, null, null), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Equal(HttpStatusCode.Created, exact.StatusCode);
    }

    [Fact]
    public async Task Category_with_overlong_name_is_rejected_with_400()
    {
        var admin = await Fixture.LoginAsAdminAsync();

        var tooLong = await admin.PostAsJsonAsync("/api/categories", new SaveNameRequest(Long(101)), Ct);
        var exact = await admin.PostAsJsonAsync("/api/categories", new SaveNameRequest(Long(100)), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Equal(HttpStatusCode.Created, exact.StatusCode);
    }

    [Fact]
    public async Task Column_with_overlong_name_is_rejected_with_400()
    {
        var admin = await Fixture.LoginAsAdminAsync();

        var tooLong = await admin.PostAsJsonAsync("/api/columns", new SaveNameRequest(Long(101)), Ct);
        var exact = await admin.PostAsJsonAsync("/api/columns", new SaveNameRequest(Long(100)), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Equal(HttpStatusCode.Created, exact.StatusCode);
    }

    [Fact]
    public async Task User_with_overlong_name_is_rejected_with_400()
    {
        var admin = await Fixture.LoginAsAdminAsync();

        var tooLong = await admin.PostAsJsonAsync("/api/users", new CreateUserRequest("a@m29.test", Long(201), "password-123", Roles.Employee), Ct);
        var longEmail = await admin.PostAsJsonAsync("/api/users", new CreateUserRequest(Long(250) + "@m29.test", "Namn", "password-123", Roles.Employee), Ct);
        var exact = await admin.PostAsJsonAsync("/api/users", new CreateUserRequest("b@m29.test", Long(200), "password-123", Roles.Employee), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, longEmail.StatusCode);
        Assert.Equal(HttpStatusCode.Created, exact.StatusCode);
    }

    [Fact]
    public async Task Put_without_entry_returns_400()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await TimeEntryTests.CreateJobAsync(admin);
        var entry = await TimeEntryTests.ReportAsync(admin, TimeEntryTests.Entry(job.Id));

        var response = await admin.PutAsJsonAsync($"/api/time-entries/{entry.Id}", new { version = entry.Version }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Post_without_date_returns_400_and_saves_nothing()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await TimeEntryTests.CreateJobAsync(admin);

        var response = await admin.PostAsJsonAsync("/api/time-entries", new { jobId = job.Id, hours = 1.5, activity = "Montering" }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, await Fixture.QueryOneAsync<int>("SELECT COUNT(*) FROM time_entries"));
    }
}
