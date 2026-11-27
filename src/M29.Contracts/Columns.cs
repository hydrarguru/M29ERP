namespace M29.Contracts;

public record ColumnDto(int Id, string Name, int Position, bool IsDone = false, bool IsApproved = false);

public record SetColumnFlagsRequest(bool IsDone, bool IsApproved);

public record ReorderRequest(IReadOnlyList<int> Ids);
