using System.Text.RegularExpressions;
using Dapper;
using M29.Api.Validation;
using M29.Contracts;
using Microsoft.AspNetCore.Identity;
using MySqlConnector;

namespace M29.Api.Users;

public static partial class UserStore
{
    public const int MinPasswordLength = 8;
    private const string Columns = "id, username, name, role, active";
    private static readonly PasswordHasher<UserDto> Hasher = new();

    public static string? ValidateUsername(string? username) =>
        UsernamePattern().IsMatch(username?.Trim() ?? "")
            ? null
            : "Username must be 3–50 characters: letters a–ö, digits, '.', '_' or '-'.";

    [GeneratedRegex("^[a-zA-ZåäöÅÄÖ0-9._-]{3,50}$")]
    private static partial Regex UsernamePattern();

    public static string? Validate(string name, string role, string? password)
    {
        if (string.IsNullOrWhiteSpace(name)) return "Name is required.";
        if (FieldLimits.TooLong(("Name", name, 200)) is { } tooLong) return tooLong;
        if (role is not (Roles.Admin or Roles.Employee)) return "Role must be Admin or Employee.";
        if (password is not null && password.Length < MinPasswordLength) return $"Password must be at least {MinPasswordLength} characters.";
        return null;
    }

    public static Task<IEnumerable<UserDto>> ListAsync(MySqlConnection connection, bool activeOnly) =>
        connection.QueryAsync<UserDto>($"SELECT {Columns} FROM users {(activeOnly ? "WHERE active" : "")} ORDER BY name");

    public static Task<UserDto?> FindAsync(MySqlConnection connection, int id) =>
        connection.QuerySingleOrDefaultAsync<UserDto>($"SELECT {Columns} FROM users WHERE id = @id", new { id });

    public static async Task<UserDto?> VerifyAsync(MySqlConnection connection, string username, string password)
    {
        var row = await connection.QuerySingleOrDefaultAsync<(int Id, string Hash)>(
            "SELECT id, password_hash FROM users WHERE username = @username AND active", new { username });
        if (row.Hash is null) return null;
        var user = await FindAsync(connection, row.Id);
        return Hasher.VerifyHashedPassword(user!, row.Hash, password) == PasswordVerificationResult.Failed ? null : user;
    }

    public static async Task<UserDto> CreateAsync(MySqlConnection connection, CreateUserRequest request)
    {
        var id = await connection.ExecuteScalarAsync<int>(
            "INSERT INTO users (username, name, password_hash, role) VALUES (@Username, @Name, @Hash, @Role); SELECT LAST_INSERT_ID();",
            new { Username = request.Username.Trim(), Name = request.Name.Trim(), Hash = Hasher.HashPassword(null!, request.Password), request.Role });
        return (await FindAsync(connection, id))!;
    }

    public static async Task<bool> WouldRemoveLastAdminAsync(MySqlConnection connection, int id, UpdateUserRequest request) =>
        (request.Role != Roles.Admin || !request.Active)
        && !await connection.ExecuteScalarAsync<bool>(
            "SELECT EXISTS (SELECT 1 FROM users WHERE role = @Admin AND active AND id <> @id)", new { id, Admin = Roles.Admin });

    public static async Task<bool> UpdateAsync(MySqlConnection connection, int id, UpdateUserRequest request)
    {
        var rows = await connection.ExecuteAsync(
            "UPDATE users SET name = @Name, role = @Role, active = @Active WHERE id = @id",
            new { id, Name = request.Name.Trim(), request.Role, request.Active });
        if (rows > 0 && request.NewPassword is not null)
        {
            await connection.ExecuteAsync("UPDATE users SET password_hash = @hash WHERE id = @id",
                new { id, hash = Hasher.HashPassword(null!, request.NewPassword) });
        }

        return rows > 0;
    }
}
