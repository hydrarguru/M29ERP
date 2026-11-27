using Dapper;
using M29.Api.Users;
using M29.Contracts;
using MySqlConnector;

namespace M29.Api.Auth;

public static class AdminBootstrap
{
    public static async Task EnsureAdminAsync(MySqlConnection connection, IConfiguration configuration)
    {
        if (await connection.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM users") > 0) return;

        var username = configuration["Admin:Username"];
        var password = configuration["Admin:Password"];
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException("No users exist. Set Admin:Username and Admin:Password to create the first admin.");
        }

        if (UserStore.ValidateUsername(username) is { } invalid) throw new InvalidOperationException($"Admin:Username is invalid. {invalid}");

        if (password.Length < UserStore.MinPasswordLength)
        {
            throw new InvalidOperationException($"Admin:Password must be at least {UserStore.MinPasswordLength} characters.");
        }

        await UserStore.CreateAsync(connection, new CreateUserRequest(username, "Admin", password, Roles.Admin));
    }
}
