using Microsoft.AspNetCore.SignalR.Client;

namespace M29.Client.Api;

public sealed class SignalRBoardLive : IBoardLive
{
    private const string BoardChanged = "BoardChanged";
    private readonly HubConnection _connection;

    public SignalRBoardLive(Uri hubUrl, Func<string?> token)
    {
        _connection = new HubConnectionBuilder()
            .WithUrl(hubUrl, options => options.AccessTokenProvider = () => Task.FromResult(token()))
            .WithAutomaticReconnect(new KeepRetrying())
            .Build();
        _connection.On(BoardChanged, () => Changed?.Invoke());
        _connection.Reconnected += _ =>
        {
            Changed?.Invoke();
            return Task.CompletedTask;
        };
    }

    public event Action? Changed;

    public Task StartAsync() => _connection.StartAsync();

    public ValueTask DisposeAsync() => _connection.DisposeAsync();

    private sealed class KeepRetrying : IRetryPolicy
    {
        private static readonly TimeSpan MaxDelay = TimeSpan.FromSeconds(30);

        public TimeSpan? NextRetryDelay(RetryContext retryContext) =>
            TimeSpan.FromSeconds(Math.Min(MaxDelay.TotalSeconds, Math.Pow(2, Math.Min(retryContext.PreviousRetryCount, 5))));
    }
}
