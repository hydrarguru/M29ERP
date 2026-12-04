using M29.Contracts;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;

namespace M29.Api.Tests;

public class BoardPresenceTests(ApiFixture fixture) : ApiTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Client(HubConnection connection) : IAsyncDisposable
    {
        private readonly List<BoardPresence> _seen = [];
        private TaskCompletionSource _signal = new();

        public HubConnection Connection { get; } = connection;

        public void Record(BoardPresence presence)
        {
            lock (_seen) _seen.Add(presence);
            _signal.TrySetResult();
        }

        public async Task<BoardPresence> NextMatchingAsync(Func<BoardPresence, bool> predicate)
        {
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (true)
            {
                var signal = _signal = new TaskCompletionSource();
                BoardPresence? last;
                lock (_seen) last = _seen.LastOrDefault();
                if (last is not null && predicate(last)) return last;
                await signal.Task.WaitAsync(deadline - DateTime.UtcNow, Ct);
            }
        }

        public ValueTask DisposeAsync() => Connection.DisposeAsync();
    }

    private async Task<Client> ConnectAsync(string? token = null)
    {
        token ??= await Fixture.AdminTokenAsync();
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(Fixture.CreateClient().BaseAddress!, "/api/hubs/board"), options =>
            {
                options.Transports = HttpTransportType.LongPolling;
                options.HttpMessageHandlerFactory = _ => Fixture.CreateHandler();
                options.AccessTokenProvider = () => Task.FromResult<string?>(token);
            })
            .Build();
        var client = new Client(connection);
        connection.On<BoardPresence>("PresenceChanged", client.Record);
        await connection.StartAsync(Ct);
        return client;
    }

    [Fact]
    public async Task Viewing_a_card_is_shown_to_other_clients_with_the_viewers_name()
    {
        await using var viewer = await ConnectAsync();
        await using var watcher = await ConnectAsync();

        await viewer.Connection.SendAsync("View", 7, Ct);

        var presence = await watcher.NextMatchingAsync(p => p.Viewers.Count == 1);
        var seen = presence.Viewers.Single();
        Assert.Equal(7, seen.JobId);
        Assert.Equal("Admin", seen.Name);
    }

    [Fact]
    public async Task Leaving_a_card_removes_the_viewer()
    {
        await using var viewer = await ConnectAsync();
        await using var watcher = await ConnectAsync();
        await viewer.Connection.SendAsync("View", 7, Ct);
        await watcher.NextMatchingAsync(p => p.Viewers.Count == 1);

        await viewer.Connection.SendAsync("View", null, Ct);

        await watcher.NextMatchingAsync(p => p.Viewers.Count == 0);
    }

    [Fact]
    public async Task Disconnecting_removes_the_viewer_and_the_drag()
    {
        await using var watcher = await ConnectAsync();
        var leaver = await ConnectAsync();
        await leaver.Connection.SendAsync("View", 7, Ct);
        await leaver.Connection.SendAsync("Drag", 7, 20, Ct);
        await watcher.NextMatchingAsync(p => p.Viewers.Count == 1 && p.Drags.Count == 1);

        await leaver.DisposeAsync();

        await watcher.NextMatchingAsync(p => p.Viewers.Count == 0 && p.Drags.Count == 0);
    }

    [Fact]
    public async Task Dragging_a_card_is_shown_with_its_target_column_until_dropped()
    {
        await using var mover = await ConnectAsync();
        await using var watcher = await ConnectAsync();

        await mover.Connection.SendAsync("Drag", 7, 20, Ct);
        var dragging = await watcher.NextMatchingAsync(p => p.Drags.Count == 1);
        await mover.Connection.SendAsync("Drag", 7, 30, Ct);
        var moved = await watcher.NextMatchingAsync(p => p.Drags is [{ ColumnId: 30 }]);
        await mover.Connection.SendAsync("EndDrag", Ct);

        Assert.Equal(new JobDrag(7, "Admin", 20, mover.Connection.ConnectionId!), dragging.Drags[0]);
        Assert.Equal(30, moved.Drags[0].ColumnId);
        await watcher.NextMatchingAsync(p => p.Drags.Count == 0);
    }

    [Fact]
    public async Task A_new_client_is_told_who_is_already_viewing()
    {
        await using var viewer = await ConnectAsync();
        await viewer.Connection.SendAsync("View", 7, Ct);

        await using var late = await ConnectAsync();

        await late.NextMatchingAsync(p => p.Viewers.Any(v => v.JobId == 7));
    }
}
