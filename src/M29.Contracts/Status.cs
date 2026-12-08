namespace M29.Contracts;

public record DatabaseStatusDto(bool Online);

public record StorageStatusDto(bool Online, bool Configured = true);
