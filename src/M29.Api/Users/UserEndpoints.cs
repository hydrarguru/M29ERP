using M29.Api.Auth;
using M29.Api.Db;
using M29.Api.Validation;
using M29.Contracts;
using MySqlConnector;

namespace M29.Api.Users;

public static class UserEndpoints
{
    public static void MapUserEndpoints(this IEndpointRouteBuilder api)
    {
        var users = api.MapGroup("/users");

        users.MapGet("/", async (Database db, bool activeOnly = false) =>
        {
            await using var connection = await db.OpenAsync();
            return Results.Ok(await UserStore.ListAsync(connection, activeOnly));
        });

        users.MapPost("/", async (Database db, CreateUserRequest request) =>
        {
            if (string.IsNullOrWhiteSpace(request.Email)) return Results.Problem("Email is required.", statusCode: 400);
            if (FieldLimits.TooLong(("Email", request.Email, 254)) is { } tooLong) return Results.Problem(tooLong, statusCode: 400);
            if (UserStore.Validate(request.Name, request.Role, request.Password ?? "") is { } error) return Results.Problem(error, statusCode: 400);

            await using var connection = await db.OpenAsync();
            try
            {
                var user = await UserStore.CreateAsync(connection, request);
                return Results.Created($"/api/users/{user.Id}", user);
            }
            catch (MySqlException e) when (DuplicateKey.Is(e))
            {
                return Results.Problem("Email is already in use.", statusCode: 409);
            }
        }).RequireAuthorization(AuthSetup.AdminPolicy);

        users.MapPut("/{id:int}", async (Database db, int id, UpdateUserRequest request) =>
        {
            if (UserStore.Validate(request.Name, request.Role, request.NewPassword) is { } error) return Results.Problem(error, statusCode: 400);

            await using var connection = await db.OpenAsync();
            if (await UserStore.WouldRemoveLastAdminAsync(connection, id, request)) return Results.Problem("At least one active admin must remain.", statusCode: 409);
            return await UserStore.UpdateAsync(connection, id, request)
                ? Results.Ok(await UserStore.FindAsync(connection, id))
                : Results.NotFound();
        }).RequireAuthorization(AuthSetup.AdminPolicy);
    }
}
