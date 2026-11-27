namespace M29.Client.Api;

public interface IBoardLive : IAsyncDisposable
{
    event Action? Changed;

    Task StartAsync();
}
