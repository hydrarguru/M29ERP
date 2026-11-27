using System.Net;
using System.Net.Http.Json;
using M29.Contracts;

namespace M29.Api.Tests;

public class AuthTests(ApiFixture fixture) : ApiTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Login_with_correct_password_returns_token()
    {
        var response = await Fixture.CreateClient().PostAsJsonAsync("/api/auth/login",
            new LoginRequest(ApiFixture.AdminUsername, ApiFixture.AdminPassword), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var login = await response.Content.ReadFromJsonAsync<LoginResponse>(Ct);
        Assert.False(string.IsNullOrEmpty(login!.Token));
        Assert.Equal(Roles.Admin, login.User.Role);
    }

    [Fact]
    public async Task Repeated_logins_from_one_client_ip_are_throttled()
    {
        var attacker = Fixture.CreateClient();
        attacker.DefaultRequestHeaders.Add("X-Forwarded-For", "203.0.113.9");
        var other = Fixture.CreateClient();
        other.DefaultRequestHeaders.Add("X-Forwarded-For", "203.0.113.10");
        var wrong = new LoginRequest(ApiFixture.AdminUsername, "wrong");

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i <= M29.Api.Auth.AuthSetup.LoginAttemptsPerMinute; i++)
        {
            statuses.Add((await attacker.PostAsJsonAsync("/api/auth/login", wrong, Ct)).StatusCode);
        }

        var fromOther = await other.PostAsJsonAsync("/api/auth/login", new LoginRequest(ApiFixture.AdminUsername, ApiFixture.AdminPassword), Ct);
        Assert.All(statuses[..^1], s => Assert.Equal(HttpStatusCode.Unauthorized, s));
        Assert.Equal((HttpStatusCode.TooManyRequests, HttpStatusCode.OK), (statuses[^1], fromOther.StatusCode));
    }

    [Fact]
    public async Task Login_ignores_the_case_of_the_username()
    {
        var response = await Fixture.CreateClient().PostAsJsonAsync("/api/auth/login",
            new LoginRequest(ApiFixture.AdminUsername.ToUpperInvariant(), ApiFixture.AdminPassword), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Login_with_wrong_password_returns_401()
    {
        var response = await Fixture.CreateClient().PostAsJsonAsync("/api/auth/login",
            new LoginRequest(ApiFixture.AdminUsername, "wrong"), Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Inactive_user_cannot_log_in()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var username = $"u{Guid.NewGuid():N}"[..30];
        var created = await (await admin.PostAsJsonAsync("/api/users",
            new CreateUserRequest(username, "Slutat", "password-123", Roles.Employee), Ct)).Content.ReadFromJsonAsync<UserDto>(Ct);
        (await admin.PutAsJsonAsync($"/api/users/{created!.Id}",
            new UpdateUserRequest("Slutat", Roles.Employee, false, null), Ct)).EnsureSuccessStatusCode();

        var response = await Fixture.CreateClient().PostAsJsonAsync("/api/auth/login", new LoginRequest(username, "password-123"), Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Request_without_token_returns_401()
    {
        var response = await Fixture.CreateClient().GetAsync("/api/users", Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Request_with_expired_token_returns_401()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        Fixture.Time.Advance(TimeSpan.FromHours(13));

        var response = await admin.GetAsync("/api/users", Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Token_is_valid_within_twelve_hours()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        Fixture.Time.Advance(TimeSpan.FromHours(11));

        var response = await admin.GetAsync("/api/users", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
