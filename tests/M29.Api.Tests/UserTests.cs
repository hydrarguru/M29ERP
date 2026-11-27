using System.Net;
using System.Net.Http.Json;
using M29.Contracts;

namespace M29.Api.Tests;

public class UserTests(ApiFixture fixture) : ApiTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static CreateUserRequest NewUser(string role = Roles.Employee) =>
        new($"u{Guid.NewGuid():N}"[..30], "Ny Användare", "password-123", role);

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

        Assert.Contains(users!, u => u.Username == ApiFixture.AdminUsername);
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
    public async Task Duplicate_username_in_any_case_returns_409()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var user = NewUser();
        await admin.PostAsJsonAsync("/api/users", user, Ct);

        var response = await admin.PostAsJsonAsync("/api/users", user with { Username = user.Username.ToUpperInvariant() }, Ct);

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

    [Theory]
    [InlineData("ab")]
    [InlineData("har mellanslag")]
    [InlineData("anna@m29.se")]
    [InlineData("")]
    [InlineData("a234567890123456789012345678901234567890123456789012")]
    public async Task Invalid_username_returns_400(string username)
    {
        var admin = await Fixture.LoginAsAdminAsync();

        var response = await admin.PostAsJsonAsync("/api/users", NewUser() with { Username = username }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Username_with_swedish_letters_and_punctuation_is_accepted()
    {
        var admin = await Fixture.LoginAsAdminAsync();

        var response = await admin.PostAsJsonAsync("/api/users", NewUser() with { Username = "Åsa.Öberg_ä-1" }, Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Admin_can_reset_password()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var user = NewUser();
        var created = await (await admin.PostAsJsonAsync("/api/users", user, Ct)).Content.ReadFromJsonAsync<UserDto>(Ct);

        await admin.PutAsJsonAsync($"/api/users/{created!.Id}", new UpdateUserRequest(created.Name, created.Role, true, "new-password-1"), Ct);

        var login = await Fixture.CreateClient().PostAsJsonAsync("/api/auth/login", new LoginRequest(user.Username, "new-password-1"), Ct);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    private async Task<(HttpClient Admin, UserDto User, HttpClient UserClient)> LoggedInUserAsync(string role)
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var request = NewUser(role);
        var user = await (await admin.PostAsJsonAsync("/api/users", request, Ct)).Content.ReadFromJsonAsync<UserDto>(Ct);
        return (admin, user!, await Fixture.LoginAsync(request.Username, request.Password));
    }

    [Fact]
    public async Task Token_of_deactivated_user_is_rejected()
    {
        var (admin, user, client) = await LoggedInUserAsync(Roles.Employee);

        await admin.PutAsJsonAsync($"/api/users/{user.Id}", new UpdateUserRequest(user.Name, user.Role, false, null), Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/users", Ct)).StatusCode);
    }

    [Fact]
    public async Task Token_of_demoted_admin_is_rejected()
    {
        var (admin, user, client) = await LoggedInUserAsync(Roles.Admin);

        await admin.PutAsJsonAsync($"/api/users/{user.Id}", new UpdateUserRequest(user.Name, Roles.Employee, true, null), Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/users", NewUser(), Ct)).StatusCode);
    }

    [Fact]
    public async Task Last_active_admin_cannot_be_deactivated_or_demoted()
    {
        await Fixture.ExecuteAsync($"UPDATE users SET active = FALSE WHERE role = 'Admin' AND username <> '{ApiFixture.AdminUsername}'");
        var admin = await Fixture.LoginAsAdminAsync();
        var self = (await admin.GetFromJsonAsync<List<UserDto>>("/api/users", Ct))!.Single(u => u.Username == ApiFixture.AdminUsername);

        var deactivate = await admin.PutAsJsonAsync($"/api/users/{self.Id}", new UpdateUserRequest(self.Name, Roles.Admin, false, null), Ct);
        var demote = await admin.PutAsJsonAsync($"/api/users/{self.Id}", new UpdateUserRequest(self.Name, Roles.Employee, true, null), Ct);
        var rename = await admin.PutAsJsonAsync($"/api/users/{self.Id}", new UpdateUserRequest("Admin", Roles.Admin, true, null), Ct);

        Assert.Equal((HttpStatusCode.Conflict, HttpStatusCode.Conflict, HttpStatusCode.OK), (deactivate.StatusCode, demote.StatusCode, rename.StatusCode));
    }
}
