using System.Net;
using System.Net.Http.Json;
using M29.Contracts;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;

namespace M29.Api.Tests;

public class BoardLiveTests(ApiFixture fixture) : ApiTest(fixture)
{
    private const string HubPath = "/api/hubs/board";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<(HubConnection Connection, Task Changed)> ConnectAsync()
    {
        var token = await Fixture.AdminTokenAsync();
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(Fixture.CreateClient().BaseAddress!, HubPath), options =>
            {
                options.Transports = HttpTransportType.LongPolling;
                options.HttpMessageHandlerFactory = _ => Fixture.CreateHandler();
                options.AccessTokenProvider = () => Task.FromResult<string?>(token);
            })
            .Build();
        var changed = new TaskCompletionSource();
        connection.On("BoardChanged", () => changed.TrySetResult());
        await connection.StartAsync(Ct);
        return (connection, changed.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct));
    }

    private static async Task<JobDto> CreateJobAsync(HttpClient admin)
    {
        var customer = await (await admin.PostAsJsonAsync("/api/customers", CustomerTests.Customer(), Ct)).Content.ReadFromJsonAsync<CustomerDto>(Ct);
        return (await (await admin.PostAsJsonAsync("/api/jobs", new SaveJobRequest(customer!.Id, "Mässmonter", null, null, null, null, null), Ct)).Content.ReadFromJsonAsync<JobDto>(Ct))!;
    }

    [Fact]
    public async Task Moving_a_card_tells_connected_clients_the_board_changed()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        var columns = (await admin.GetFromJsonAsync<List<ColumnDto>>("/api/columns", Ct))!;
        var (connection, changed) = await ConnectAsync();
        await using var _ = connection;

        await admin.PostAsJsonAsync($"/api/jobs/{job.Id}/move", new MoveJobRequest(columns[1].Id, 0, job.Version), Ct);

        await changed;
    }

    [Fact]
    public async Task Creating_a_job_tells_connected_clients_the_board_changed()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var customer = await (await admin.PostAsJsonAsync("/api/customers", CustomerTests.Customer(), Ct)).Content.ReadFromJsonAsync<CustomerDto>(Ct);
        var (connection, changed) = await ConnectAsync();
        await using var _ = connection;

        await admin.PostAsJsonAsync("/api/jobs", new SaveJobRequest(customer!.Id, "Ny", null, null, null, null, null), Ct);

        await changed;
    }

    [Fact]
    public async Task A_failed_change_does_not_notify()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        var columns = (await admin.GetFromJsonAsync<List<ColumnDto>>("/api/columns", Ct))!;
        var (connection, changed) = await ConnectAsync();
        await using var _ = connection;

        var stale = await admin.PostAsJsonAsync($"/api/jobs/{job.Id}/move", new MoveJobRequest(columns[1].Id, 0, job.Version + 5), Ct);

        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        await Assert.ThrowsAsync<TimeoutException>(() => changed.WaitAsync(TimeSpan.FromMilliseconds(500), Ct));
    }

    [Fact]
    public async Task Reading_does_not_notify()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var (connection, changed) = await ConnectAsync();
        await using var _ = connection;

        await admin.GetAsync("/api/jobs", Ct);

        await Assert.ThrowsAsync<TimeoutException>(() => changed.WaitAsync(TimeSpan.FromMilliseconds(500), Ct));
    }

    [Fact]
    public async Task Hub_rejects_an_anonymous_connection()
    {
        var response = await Fixture.CreateClient().PostAsync($"{HubPath}/negotiate?negotiateVersion=1", null, Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Hub_accepts_the_token_in_the_query_string()
    {
        var token = await Fixture.AdminTokenAsync();

        var response = await Fixture.CreateClient().PostAsync($"{HubPath}/negotiate?negotiateVersion=1&access_token={token}", null, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task The_query_token_is_not_accepted_on_ordinary_endpoints()
    {
        var token = await Fixture.AdminTokenAsync();

        var response = await Fixture.CreateClient().GetAsync($"/api/jobs?access_token={token}", Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
