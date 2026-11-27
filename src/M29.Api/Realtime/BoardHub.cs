using Microsoft.AspNetCore.SignalR;

namespace M29.Api.Realtime;

public sealed class BoardHub : Hub
{
    public const string Path = "/api/hubs/board";
    public const string BoardChanged = "BoardChanged";
}
