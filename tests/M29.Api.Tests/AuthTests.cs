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
    public async Task Clients_forwarded_by_a_trusted_proxy_are_throttled_separately()
    {
        var server = Fixture.WithServices(PeerAddress.FromHeader);
        var attacker = PeerAddress.Client(server, "10.9.0.5", forwardedFor: "203.0.113.9");
        var other = PeerAddress.Client(server, "10.9.0.5", forwardedFor: "203.0.113.10");

        var statuses = await FailLoginsAsync(attacker, M29.Api.Auth.AuthSetup.LoginAttemptsPerMinute + 1);

        var fromOther = await other.PostAsJsonAsync("/api/auth/login", new LoginRequest(ApiFixture.AdminUsername, ApiFixture.AdminPassword), Ct);
        Assert.All(statuses[..^1], s => Assert.Equal(HttpStatusCode.Unauthorized, s));
        Assert.Equal((HttpStatusCode.TooManyRequests, HttpStatusCode.OK), (statuses[^1], fromOther.StatusCode));
    }

    [Fact]
    public async Task A_forwarded_address_from_an_untrusted_peer_does_not_escape_the_limit()
    {
        var server = Fixture.WithServices(PeerAddress.FromHeader);
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i <= M29.Api.Auth.AuthSetup.LoginAttemptsPerMinute; i++)
        {
            var spoofer = PeerAddress.Client(server, "198.51.100.7", forwardedFor: $"203.0.113.{i + 20}");
            statuses.AddRange(await FailLoginsAsync(spoofer, 1));
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, statuses[^1]);
    }

    private static async Task<List<HttpStatusCode>> FailLoginsAsync(HttpClient client, int count)
    {
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < count; i++)
        {
            statuses.Add((await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(ApiFixture.AdminUsername, "wrong"), Ct)).StatusCode);
        }

        return statuses;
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
