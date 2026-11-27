using System.Net;
using System.Net.Http.Json;
using M29.Contracts;

namespace M29.Api.Tests;

public class ColumnTests(ApiFixture fixture) : ApiTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Employee_cannot_rename_column()
    {
        var employee = await Fixture.LoginAsEmployeeAsync();
        var columns = await employee.GetFromJsonAsync<List<ColumnDto>>("/api/columns", Ct);

        var response = await employee.PutAsJsonAsync($"/api/columns/{columns![0].Id}", new SaveNameRequest("Inkommet"), Ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Admin_can_rename_column()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var columns = await admin.GetFromJsonAsync<List<ColumnDto>>("/api/columns", Ct);

        await admin.PutAsJsonAsync($"/api/columns/{columns![0].Id}", new SaveNameRequest("Inkommet"), Ct);

        var after = await admin.GetFromJsonAsync<List<ColumnDto>>("/api/columns", Ct);
        Assert.Equal("Inkommet", after![0].Name);
    }

    [Fact]
    public async Task New_column_is_added_last()
    {
        var admin = await Fixture.LoginAsAdminAsync();

        await admin.PostAsJsonAsync("/api/columns", new SaveNameRequest("Arkiv"), Ct);

        var after = await admin.GetFromJsonAsync<List<ColumnDto>>("/api/columns", Ct);
        Assert.Equal(("Arkiv", 6), (after![^1].Name, after[^1].Position));
    }

    [Fact]
    public async Task Reorder_changes_order()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var columns = await admin.GetFromJsonAsync<List<ColumnDto>>("/api/columns", Ct);
        var reversed = columns!.Select(c => c.Id).Reverse().ToList();

        var response = await admin.PutAsJsonAsync("/api/columns/order", new ReorderRequest(reversed), Ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var after = await admin.GetFromJsonAsync<List<ColumnDto>>("/api/columns", Ct);
        Assert.Equal(reversed, after!.Select(c => c.Id));
        Assert.Equal([0, 1, 2, 3, 4, 5], after!.Select(c => c.Position));
    }

    [Fact]
    public async Task Reorder_with_missing_or_unknown_ids_returns_400()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var ids = (await admin.GetFromJsonAsync<List<ColumnDto>>("/api/columns", Ct))!.Select(c => c.Id).ToList();

        var missing = await admin.PutAsJsonAsync("/api/columns/order", new ReorderRequest(ids[1..]), Ct);
        var unknown = await admin.PutAsJsonAsync("/api/columns/order", new ReorderRequest([.. ids[1..], 99999]), Ct);
        var duplicate = await admin.PutAsJsonAsync("/api/columns/order", new ReorderRequest([.. ids[1..], ids[1]]), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
    }

    [Fact]
    public async Task Delete_empty_column_closes_the_gap()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var columns = await admin.GetFromJsonAsync<List<ColumnDto>>("/api/columns", Ct);

        var response = await admin.DeleteAsync($"/api/columns/{columns![2].Id}", Ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var after = await admin.GetFromJsonAsync<List<ColumnDto>>("/api/columns", Ct);
        Assert.Equal([0, 1, 2, 3, 4], after!.Select(c => c.Position));
    }

    [Fact]
    public async Task Cannot_delete_last_column()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var columns = await admin.GetFromJsonAsync<List<ColumnDto>>("/api/columns", Ct);
        foreach (var column in columns!.Skip(1))
        {
            await admin.DeleteAsync($"/api/columns/{column.Id}", Ct);
        }

        var response = await admin.DeleteAsync($"/api/columns/{columns![0].Id}", Ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Standard_columns_flag_delivered_as_done_and_approved_as_approved()
    {
        var admin = await Fixture.LoginAsAdminAsync();

        var columns = await admin.GetFromJsonAsync<List<ColumnDto>>("/api/columns", Ct);

        Assert.Equal(["Levererad", "Fakturerad"], columns!.Where(c => c.IsDone).Select(c => c.Name));
        Assert.Equal(["Godkänd"], columns!.Where(c => c.IsApproved).Select(c => c.Name));
    }

    [Fact]
    public async Task Setting_approved_on_a_column_clears_it_on_the_other()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var columns = await admin.GetFromJsonAsync<List<ColumnDto>>("/api/columns", Ct);
        var production = columns!.Single(c => c.Name == "Produktion");

        var response = await admin.PutAsJsonAsync($"/api/columns/{production.Id}/flags", new SetColumnFlagsRequest(false, true), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var after = await admin.GetFromJsonAsync<List<ColumnDto>>("/api/columns", Ct);
        Assert.Equal(["Produktion"], after!.Where(c => c.IsApproved).Select(c => c.Name));
    }

    [Fact]
    public async Task Employee_cannot_set_column_flags()
    {
        var employee = await Fixture.LoginAsEmployeeAsync();
        var columns = await employee.GetFromJsonAsync<List<ColumnDto>>("/api/columns", Ct);

        var response = await employee.PutAsJsonAsync($"/api/columns/{columns![0].Id}/flags", new SetColumnFlagsRequest(true, false), Ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Setting_flags_on_an_unknown_column_returns_404()
    {
        var admin = await Fixture.LoginAsAdminAsync();

        var response = await admin.PutAsJsonAsync("/api/columns/99999/flags", new SetColumnFlagsRequest(true, false), Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
