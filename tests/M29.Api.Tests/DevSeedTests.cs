using System.Net.Http.Json;
using M29.Contracts;
using M29.DevSeed;

namespace M29.Api.Tests;

public class DevSeedTests(ApiFixture fixture) : ApiTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly LoginRequest Admin = new(ApiFixture.AdminUsername, ApiFixture.AdminPassword);
    private static readonly DateOnly Today = DateOnly.FromDateTime(ApiFixture.DefaultNow.UtcDateTime);

    [Theory]
    [InlineData("http://localhost:5080/", true)]
    [InlineData("http://localhost/", true)]
    [InlineData("http://127.0.0.1:5080/", true)]
    [InlineData("http://[::1]:5080/", true)]
    [InlineData("https://erp.example.se/", false)]
    [InlineData("http://localhost.example.se/", false)]
    public void Only_local_addresses_are_allowed(string address, bool expected) =>
        Assert.Equal(expected, DevSeeder.IsLocal(new Uri(address)));

    [Fact]
    public async Task Refuses_a_remote_api()
    {
        var client = Fixture.CreateClient();
        client.BaseAddress = new Uri("https://erp.example.se/");
        await Assert.ThrowsAsync<InvalidOperationException>(() => DevSeeder.RunAsync(client, Admin, Today));
    }

    [Fact]
    public async Task Seeds_every_part_of_the_app()
    {
        await DevSeeder.RunAsync(Fixture.CreateClient(), Admin, Today);

        Assert.True(await CountAsync("SELECT COUNT(*) FROM customers WHERE name REGEXP '[åäöÅÄÖ]'") >= 3);
        Assert.True(await CountAsync("SELECT COUNT(*) FROM categories") >= 3);
        Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM board_columns c WHERE NOT EXISTS (SELECT 1 FROM jobs j WHERE j.column_id = c.id)"));
        Assert.True(await CountAsync($"SELECT COUNT(*) FROM jobs WHERE delivery_date < '{Today:yyyy-MM-dd}'") >= 1);
        Assert.Equal(OfferStatus.All.Order(), (await Fixture.QueryAsync<string>("SELECT DISTINCT status FROM offers")).Order());
        Assert.True(await CountAsync("SELECT COUNT(*) FROM offer_rows WHERE kind = 'Material'") >= 1);
        Assert.True(await CountAsync("SELECT COUNT(*) FROM offer_rows WHERE kind = 'Labour'") >= 1);
        Assert.True(await CountAsync("SELECT COUNT(*) FROM job_extra_works WHERE status = 'Approved'") >= 1);
        Assert.True(await CountAsync("SELECT COUNT(*) FROM job_claims") >= 1);
        Assert.True(await CountAsync("SELECT COUNT(*) FROM job_status_entries") >= 2);
        Assert.True(await CountAsync("SELECT COUNT(*) FROM job_links") >= 1);

        var admin = await Fixture.LoginAsAdminAsync();
        var levels = (await admin.GetFromJsonAsync<List<JobHoursDto>>("/api/jobs/hours", Ct))!.Select(h => h.Level).ToList();
        Assert.Contains(BudgetLevel.Ok, levels);
        Assert.Contains(BudgetLevel.Warning, levels);
        Assert.Contains(BudgetLevel.Over, levels);

        var employees = (await admin.GetFromJsonAsync<List<UserDto>>("/api/users", Ct))!.Where(u => u.Role == Roles.Employee && u.Username is "erik" or "sara" or "jonas").ToList();
        Assert.True(employees.Count >= 2);
        foreach (var employee in employees) await Fixture.LoginAsync(employee.Username, ApiFixture.AdminPassword);
    }

    [Fact]
    public async Task Refuses_a_database_that_has_customers()
    {
        await DevSeeder.RunAsync(Fixture.CreateClient(), Admin, Today);
        var customers = await CountAsync("SELECT COUNT(*) FROM customers");

        await Assert.ThrowsAsync<InvalidOperationException>(() => DevSeeder.RunAsync(Fixture.CreateClient(), Admin, Today));
        Assert.Equal(customers, await CountAsync("SELECT COUNT(*) FROM customers"));
    }

    private Task<long> CountAsync(string sql) => Fixture.QueryOneAsync<long>(sql);
}
