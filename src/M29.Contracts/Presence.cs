namespace M29.Contracts;

public record JobViewer(int JobId, string Name, string ConnectionId);

public record JobDrag(int JobId, string Name, int ColumnId, string ConnectionId);

public record BoardPresence(IReadOnlyList<JobViewer> Viewers, IReadOnlyList<JobDrag> Drags);
