using M29.Contracts;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;

namespace M29.Client.Api;

public sealed class SignalRBoardLive : IBoardLive
{
    private const string BoardChanged = "BoardChanged";
    private const string PresenceChangedMethod = "PresenceChanged";
    private readonly HubConnection _connection;
    private static readonly TimeSpan StartRetryDelay = TimeSpan.FromSeconds(5);
    private int? _viewing;
    private bool _disposed;

    public SignalRBoardLive(Uri hubUrl, Func<string?> token)
    {
        _connection = new HubConnectionBuilder()
            .WithUrl(hubUrl, options => options.AccessTokenProvider = () => Task.FromResult(token()))
            .AddJsonProtocol(options => options.PayloadSerializerOptions.TypeInfoResolver = ClientJson.Default)
            .WithAutomaticReconnect(new KeepRetrying())
            .Build();
        _connection.On(BoardChanged, () => Changed?.Invoke());
        _connection.On<BoardPresence>(PresenceChangedMethod, presence => PresenceChanged?.Invoke(presence));
        _connection.Reconnected += async _ =>
        {
            Changed?.Invoke();
            await AnnounceViewAsync();
        };
    }

    public event Action? Changed;

    public event Action<BoardPresence>? PresenceChanged;

    public string? ConnectionId => _connection.ConnectionId;

    public async Task StartAsync()
    {
        if (_connection.State != HubConnectionState.Disconnected) return;
        try
        {
            await _connection.StartAsync();
        }
        catch (Exception e) when (e is HttpRequestException or InvalidOperationException or OperationCanceledException or ObjectDisposedException)
        {
            _ = RetryStartAsync();
            return;
        }

        await AnnounceViewAsync();
    }

    // Automatic reconnect only covers a connection that was once up, so a failed first start is retried here.
    private async Task RetryStartAsync()
    {
        await Task.Delay(StartRetryDelay);
        if (_disposed) return;
        await StartAsync();
        if (_connection.State == HubConnectionState.Connected) Changed?.Invoke();
    }

    public Task ViewAsync(int? jobId)
    {
        if (_viewing == jobId) return Task.CompletedTask;
        _viewing = jobId;
        return SendAsync("View", jobId);
    }

    public Task DragAsync(int jobId, int columnId) => SendAsync("Drag", jobId, columnId);

    public Task EndDragAsync() => SendAsync("EndDrag");

    // The server forgets a client's view when its connection drops, so it is sent again after every (re)connect.
    private Task AnnounceViewAsync() => _viewing is null ? Task.CompletedTask : SendAsync("View", _viewing);

    private async Task SendAsync(string method, params object?[] args)
    {
        if (_connection.State != HubConnectionState.Connected) return;
        try
        {
            await _connection.SendCoreAsync(method, args);
        }
        catch (Exception e) when (e is InvalidOperationException or OperationCanceledException or ObjectDisposedException)
        {
            // Presence is best effort: the connection is already reconnecting and the view is sent again then.
        }
    }

    public ValueTask DisposeAsync()
    {
        _disposed = true;
        return _connection.DisposeAsync();
    }

    private sealed class KeepRetrying : IRetryPolicy
    {
        private static readonly TimeSpan MaxDelay = TimeSpan.FromSeconds(30);

        public TimeSpan? NextRetryDelay(RetryContext retryContext) =>
            TimeSpan.FromSeconds(Math.Min(MaxDelay.TotalSeconds, Math.Pow(2, Math.Min(retryContext.PreviousRetryCount, 5))));
    }
}
