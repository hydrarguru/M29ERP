using System.Collections.Concurrent;
using M29.Contracts;

namespace M29.Api.Realtime;

public sealed class PresenceTracker
{
    private sealed record Session(string Name, int? ViewingJobId = null, JobDrag? Drag = null);

    private readonly ConcurrentDictionary<string, Session> _sessions = new();

    public void Connect(string connectionId, string name) => _sessions[connectionId] = new Session(name);

    public void Disconnect(string connectionId) => _sessions.TryRemove(connectionId, out _);

    public void View(string connectionId, int? jobId) => Update(connectionId, s => s with { ViewingJobId = jobId });

    public void Drag(string connectionId, int jobId, int columnId) =>
        Update(connectionId, s => s with { Drag = new JobDrag(jobId, s.Name, columnId, connectionId) });

    public void EndDrag(string connectionId) => Update(connectionId, s => s with { Drag = null });

    public BoardPresence Snapshot()
    {
        var sessions = _sessions.ToList();
        return new BoardPresence(
            sessions.Where(s => s.Value.ViewingJobId is not null).Select(s => new JobViewer(s.Value.ViewingJobId!.Value, s.Value.Name, s.Key)).ToList(),
            sessions.Where(s => s.Value.Drag is not null).Select(s => s.Value.Drag!).ToList());
    }

    private void Update(string connectionId, Func<Session, Session> change)
    {
        if (_sessions.TryGetValue(connectionId, out var session)) _sessions[connectionId] = change(session);
    }
}
