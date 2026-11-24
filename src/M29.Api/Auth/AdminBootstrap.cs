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

        var email = configuration["Admin:Email"];
        var password = configuration["Admin:Password"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException("No users exist. Set Admin:Email and Admin:Password to create the first admin.");
        }

        await UserStore.CreateAsync(connection, new CreateUserRequest(email, "Admin", password, Roles.Admin));
    }
}
