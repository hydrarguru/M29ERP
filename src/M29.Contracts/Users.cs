namespace M29.Contracts;

public static class Roles
{
    public const string Admin = "Admin";
    public const string Employee = "Employee";
}

public record UserDto(int Id, string Username, string Name, string Role, bool Active);

public record CreateUserRequest(string Username, string Name, string Password, string Role);

public record UpdateUserRequest(string Name, string Role, bool Active, string? NewPassword);
