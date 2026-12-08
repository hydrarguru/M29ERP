using System.Net;
using System.Net.Http.Json;
using M29.Contracts;

namespace M29.Api.Tests;

public class DatabaseStatusTests(ApiFixture fixture) : ApiTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Database_is_online_when_it_answers()
    {
        var client = await Fixture.LoginAsEmployeeAsync();

        Assert.True((await client.GetFromJsonAsync<DatabaseStatusDto>("/api/status/database", Ct))!.Online);
    }

    [Fact]
    public async Task Requires_login() =>
        Assert.Equal(HttpStatusCode.Unauthorized, (await Fixture.CreateClient().GetAsync("/api/status/database", Ct)).StatusCode);
}
