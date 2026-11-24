namespace M29.Contracts;

public record ColumnDto(int Id, string Name, int Position);

public record ReorderRequest(IReadOnlyList<int> Ids);
