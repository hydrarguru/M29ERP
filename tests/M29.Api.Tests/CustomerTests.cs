using System.Net;
using System.Net.Http.Json;
using M29.Contracts;

namespace M29.Api.Tests;

public class CustomerTests(ApiFixture fixture) : ApiTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static SaveCustomerRequest Customer(string name = "Kund AB") => new(name, null, null, null, null, null);

    [Fact]
    public async Task First_customer_gets_1001_and_next_1002()
    {
        var client = await Fixture.LoginAsEmployeeAsync();

        var first = await (await client.PostAsJsonAsync("/api/customers", Customer("A"), Ct)).Content.ReadFromJsonAsync<CustomerDto>(Ct);
        var second = await (await client.PostAsJsonAsync("/api/customers", Customer("B"), Ct)).Content.ReadFromJsonAsync<CustomerDto>(Ct);

        Assert.Equal(1001, first!.Number);
        Assert.Equal(1002, second!.Number);
    }

    [Fact]
    public async Task Concurrent_creates_get_distinct_numbers()
    {
        var client = await Fixture.LoginAsAdminAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 10)
            .Select(i => client.PostAsJsonAsync("/api/customers", Customer($"Kund {i}"), Ct)));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
        var numbers = await Task.WhenAll(responses.Select(async r => (await r.Content.ReadFromJsonAsync<CustomerDto>(Ct))!.Number));
        Assert.Equal(Enumerable.Range(1001, 10), numbers.Order());
    }

    [Fact]
    public async Task Swedish_characters_round_trip()
    {
        var client = await Fixture.LoginAsAdminAsync();
        var created = await (await client.PostAsJsonAsync("/api/customers", Customer("Åkerö Bygg & Måleri AB"), Ct)).Content.ReadFromJsonAsync<CustomerDto>(Ct);

        var read = await client.GetFromJsonAsync<CustomerDto>($"/api/customers/{created!.Id}", Ct);

        Assert.Equal("Åkerö Bygg & Måleri AB", read!.Name);
    }

    [Fact]
    public async Task Empty_name_returns_400()
    {
        var client = await Fixture.LoginAsAdminAsync();

        var response = await client.PostAsJsonAsync("/api/customers", Customer("  "), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Update_changes_fields_but_not_number()
    {
        var client = await Fixture.LoginAsAdminAsync();
        var created = await (await client.PostAsJsonAsync("/api/customers", Customer(), Ct)).Content.ReadFromJsonAsync<CustomerDto>(Ct);

        var response = await client.PutAsJsonAsync($"/api/customers/{created!.Id}",
            new SaveCustomerRequest("Nytt Namn AB", "556677-8899", "Eva", "eva@kund.se", "070-123", "Gatan 1"), Ct);
        var updated = await response.Content.ReadFromJsonAsync<CustomerDto>(Ct);

        Assert.Equal(new CustomerDto(created.Id, created.Number, "Nytt Namn AB", "556677-8899", "Eva", "eva@kund.se", "070-123", "Gatan 1"), updated);
    }

    [Fact]
    public async Task List_is_sorted_in_swedish_order()
    {
        var client = await Fixture.LoginAsAdminAsync();
        foreach (var name in new[] { "Örebro AB", "Zeta AB", "Åkerö AB", "Alfa AB", "Ola AB" })
        {
            await client.PostAsJsonAsync("/api/customers", Customer(name), Ct);
        }

        var list = await client.GetFromJsonAsync<List<CustomerDto>>("/api/customers", Ct);

        Assert.Equal(["Alfa AB", "Ola AB", "Zeta AB", "Åkerö AB", "Örebro AB"], list!.Select(c => c.Name));
    }

    [Fact]
    public async Task Employee_cannot_delete_customer()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var created = await (await admin.PostAsJsonAsync("/api/customers", Customer(), Ct)).Content.ReadFromJsonAsync<CustomerDto>(Ct);
        var employee = await Fixture.LoginAsEmployeeAsync();

        var response = await employee.DeleteAsync($"/api/customers/{created!.Id}", Ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Admin_can_delete_customer_without_jobs()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var created = await (await admin.PostAsJsonAsync("/api/customers", Customer(), Ct)).Content.ReadFromJsonAsync<CustomerDto>(Ct);

        var response = await admin.DeleteAsync($"/api/customers/{created!.Id}", Ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/customers/{created.Id}", Ct)).StatusCode);
    }

    [Fact]
    public async Task Employee_archives_and_restores_a_customer()
    {
        var client = await Fixture.LoginAsEmployeeAsync();
        var created = (await (await client.PostAsJsonAsync("/api/customers", Customer(), Ct)).Content.ReadFromJsonAsync<CustomerDto>(Ct))!;
        Assert.False(created.Archived);

        var archived = await (await client.PostAsync($"/api/customers/{created.Id}/archive", null, Ct)).Content.ReadFromJsonAsync<CustomerDto>(Ct);
        Assert.True(archived!.Archived);
        Assert.True(Assert.Single((await client.GetFromJsonAsync<List<CustomerDto>>("/api/customers", Ct))!).Archived);

        var restored = await (await client.PostAsync($"/api/customers/{created.Id}/restore", null, Ct)).Content.ReadFromJsonAsync<CustomerDto>(Ct);
        Assert.False(restored!.Archived);
    }

    [Fact]
    public async Task Archiving_an_unknown_customer_is_404()
    {
        var client = await Fixture.LoginAsEmployeeAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync("/api/customers/9999/archive", null, Ct)).StatusCode);
    }
}
