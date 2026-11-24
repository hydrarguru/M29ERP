namespace M29.Contracts;

public record CustomerDto(int Id, int Number, string Name, string? OrgNo, string? ContactPerson, string? Email, string? Phone, string? Address);

public record SaveCustomerRequest(string Name, string? OrgNo, string? ContactPerson, string? Email, string? Phone, string? Address);
