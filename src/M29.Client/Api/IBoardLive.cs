using M29.Contracts;

namespace M29.Client.Api;

public interface IBoardLive : IAsyncDisposable
{
    event Action? Changed;

    event Action<BoardPresence>? PresenceChanged;

    string? ConnectionId { get; }

    Task StartAsync();

    Task ViewAsync(int? jobId);

    Task DragAsync(int jobId, int columnId);

    Task EndDragAsync();
}
