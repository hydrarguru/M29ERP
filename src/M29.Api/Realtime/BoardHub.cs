using Microsoft.AspNetCore.SignalR;

namespace M29.Api.Realtime;

public sealed class BoardHub(PresenceTracker presence) : Hub
{
    public const string Path = "/api/hubs/board";
    public const string BoardChanged = "BoardChanged";
    public const string PresenceChanged = "PresenceChanged";

    public override async Task OnConnectedAsync()
    {
        var user = Context.User!;
        presence.Connect(Context.ConnectionId, int.Parse(user.FindFirst("sub")!.Value), user.FindFirst("name")!.Value);
        await BroadcastAsync();
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        presence.Disconnect(Context.ConnectionId);
        await BroadcastAsync();
        await base.OnDisconnectedAsync(exception);
    }

    public Task View(int? jobId)
    {
        presence.View(Context.ConnectionId, jobId);
        return BroadcastAsync();
    }

    public Task Drag(int jobId, int columnId)
    {
        presence.Drag(Context.ConnectionId, jobId, columnId);
        return BroadcastAsync();
    }

    public Task EndDrag()
    {
        presence.EndDrag(Context.ConnectionId);
        return BroadcastAsync();
    }

    private Task BroadcastAsync() => Clients.All.SendAsync(PresenceChanged, presence.Snapshot());
}
