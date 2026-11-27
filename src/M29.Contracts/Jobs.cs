namespace M29.Contracts;

public record JobDto(
    int Id,
    string Number,
    int CustomerId,
    string CustomerName,
    string Title,
    string? Description,
    int? CategoryId,
    int? ResponsibleUserId,
    DateOnly? StartDate,
    DateOnly? DeliveryDate,
    int ColumnId,
    int Position,
    int Version,
    bool Archived = false);

public record SaveJobRequest(
    int CustomerId,
    string Title,
    string? Description,
    int? CategoryId,
    int? ResponsibleUserId,
    DateOnly? StartDate,
    DateOnly? DeliveryDate);

public record UpdateJobRequest(SaveJobRequest Job, int Version);

public record MoveJobRequest(int ColumnId, int Position, int Version);

public record JobVersionRequest(int Version);
