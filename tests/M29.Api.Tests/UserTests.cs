using System.Net;
using System.Net.Http.Json;
using M29.Contracts;

namespace M29.Api.Tests;

public class UserTests(ApiFixture fixture) : ApiTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static CreateUserRequest NewUser(string role = Roles.Employee) =>
        new($"{Guid.NewGuid():N}@m29.test", "Ny Användare", "password-123", role);

    [Fact]
    public async Task Employee_cannot_create_user()
    {
        var employee = await Fixture.LoginAsEmployeeAsync();

        var response = await employee.PostAsJsonAsync("/api/users", NewUser(), Ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Employee_can_list_users()
    {
        var employee = await Fixture.LoginAsEmployeeAsync();

        var users = await employee.GetFromJsonAsync<List<UserDto>>("/api/users", Ct);

        Assert.Contains(users!, u => u.Email == ApiFixture.AdminEmail);
    }

    [Fact]
    public async Task Active_only_list_excludes_inactive_users()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var created = await (await admin.PostAsJsonAsync("/api/users", NewUser(), Ct)).Content.ReadFromJsonAsync<UserDto>(Ct);
        await admin.PutAsJsonAsync($"/api/users/{created!.Id}", new UpdateUserRequest(created.Name, created.Role, false, null), Ct);

        var active = await admin.GetFromJsonAsync<List<UserDto>>("/api/users?activeOnly=true", Ct);
        var all = await admin.GetFromJsonAsync<List<UserDto>>("/api/users", Ct);

        Assert.DoesNotContain(active!, u => u.Id == created.Id);
        Assert.Contains(all!, u => u.Id == created.Id && !u.Active);
    }

    [Fact]
    public async Task Duplicate_email_returns_409()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var user = NewUser();
        await admin.PostAsJsonAsync("/api/users", user, Ct);

        var response = await admin.PostAsJsonAsync("/api/users", user with { Email = user.Email.ToUpperInvariant() }, Ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Invalid_role_or_short_password_returns_400()
    {
        var admin = await Fixture.LoginAsAdminAsync();

        var badRole = await admin.PostAsJsonAsync("/api/users", NewUser("Boss"), Ct);
        var shortPassword = await admin.PostAsJsonAsync("/api/users", NewUser() with { Password = "short" }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, badRole.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, shortPassword.StatusCode);
    }

    [Fact]
    public async Task Admin_can_reset_password()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var user = NewUser();
        var created = await (await admin.PostAsJsonAsync("/api/users", user, Ct)).Content.ReadFromJsonAsync<UserDto>(Ct);

        await admin.PutAsJsonAsync($"/api/users/{created!.Id}", new UpdateUserRequest(created.Name, created.Role, true, "new-password-1"), Ct);

        var login = await Fixture.CreateClient().PostAsJsonAsync("/api/auth/login", new LoginRequest(user.Email, "new-password-1"), Ct);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }
}
