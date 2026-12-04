namespace M29.Contracts;

public record JobViewer(int JobId, int UserId, string Name);

public record JobDrag(int JobId, int UserId, string Name, int ColumnId);

public record BoardPresence(IReadOnlyList<JobViewer> Viewers, IReadOnlyList<JobDrag> Drags);
