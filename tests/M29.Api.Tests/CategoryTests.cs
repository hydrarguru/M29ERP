using System.Net;
using System.Net.Http.Json;
using M29.Contracts;

namespace M29.Api.Tests;

public class CategoryTests(ApiFixture fixture) : ApiTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Admin_can_create_rename_and_delete_category()
    {
        var admin = await Fixture.LoginAsAdminAsync();

        var created = await (await admin.PostAsJsonAsync("/api/categories", new SaveNameRequest("Montage"), Ct)).Content.ReadFromJsonAsync<CategoryDto>(Ct);
        await admin.PutAsJsonAsync($"/api/categories/{created!.Id}", new SaveNameRequest("Mässmontage"), Ct);
        var afterRename = await admin.GetFromJsonAsync<List<CategoryDto>>("/api/categories", Ct);
        var deleted = await admin.DeleteAsync($"/api/categories/{created.Id}", Ct);

        Assert.Equal([new CategoryDto(created.Id, "Mässmontage")], afterRename);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
    }

    [Fact]
    public async Task Duplicate_category_name_returns_409()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        await admin.PostAsJsonAsync("/api/categories", new SaveNameRequest("Tryck"), Ct);

        var response = await admin.PostAsJsonAsync("/api/categories", new SaveNameRequest("tryck"), Ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Names_differing_only_in_swedish_letters_are_distinct()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        await admin.PostAsJsonAsync("/api/categories", new SaveNameRequest("Tryck"), Ct);

        var response = await admin.PostAsJsonAsync("/api/categories", new SaveNameRequest("Tryck å"), Ct);
        var other = await admin.PostAsJsonAsync("/api/categories", new SaveNameRequest("Tryck a"), Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(HttpStatusCode.Created, other.StatusCode);
    }

    [Fact]
    public async Task Employee_cannot_create_category_but_can_list()
    {
        var employee = await Fixture.LoginAsEmployeeAsync();

        var create = await employee.PostAsJsonAsync("/api/categories", new SaveNameRequest("Film"), Ct);
        var list = await employee.GetAsync("/api/categories", Ct);

        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
    }

    [Fact]
    public async Task Empty_name_returns_400()
    {
        var admin = await Fixture.LoginAsAdminAsync();

        var response = await admin.PostAsJsonAsync("/api/categories", new SaveNameRequest(" "), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
