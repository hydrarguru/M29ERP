using Dapper;
using M29.Api.Auth;
using M29.Api.Db;
using M29.Api.Validation;
using M29.Contracts;
using MySqlConnector;

namespace M29.Api.Activities;

public static class ActivityEndpoints
{
    public static void MapActivityEndpoints(this IEndpointRouteBuilder api)
    {
        var activities = api.MapGroup("/activities");

        activities.MapGet("/", async (Database db) =>
        {
            await using var connection = await db.OpenAsync();
            return Results.Ok(await connection.QueryAsync<ActivityDto>("SELECT id, name FROM activities ORDER BY name"));
        });

        var admin = activities.MapGroup("").RequireAuthorization(AuthSetup.AdminPolicy);

        admin.MapPost("/", async (Database db, SaveNameRequest request) =>
        {
            if (FieldLimits.TooLong(("Name", request.Name, 100)) is { } tooLong) return Results.Problem(tooLong, statusCode: 400);
            if (string.IsNullOrWhiteSpace(request.Name)) return Results.Problem("Name is required.", statusCode: 400);

            await using var connection = await db.OpenAsync();
            try
            {
                var id = await connection.ExecuteScalarAsync<int>(
                    "INSERT INTO activities (name) VALUES (@name); SELECT LAST_INSERT_ID();", new { name = request.Name.Trim() });
                return Results.Created($"/api/activities/{id}", new ActivityDto(id, request.Name.Trim()));
            }
            catch (MySqlException e) when (DuplicateKey.Is(e))
            {
                return Results.Problem("Activity already exists.", statusCode: 409);
            }
        });

        admin.MapPut("/{id:int}", async (Database db, int id, SaveNameRequest request) =>
        {
            if (FieldLimits.TooLong(("Name", request.Name, 100)) is { } tooLong) return Results.Problem(tooLong, statusCode: 400);
            if (string.IsNullOrWhiteSpace(request.Name)) return Results.Problem("Name is required.", statusCode: 400);

            await using var connection = await db.OpenAsync();
            try
            {
                await using var transaction = await connection.BeginTransactionAsync();
                var old = await connection.ExecuteScalarAsync<string?>("SELECT name FROM activities WHERE id = @id FOR UPDATE", new { id }, transaction);
                if (old is null) return Results.NotFound();
                await connection.ExecuteAsync("UPDATE activities SET name = @name WHERE id = @id", new { id, name = request.Name.Trim() }, transaction);
                await connection.ExecuteAsync("UPDATE time_entries SET activity = @name WHERE activity = @old", new { old, name = request.Name.Trim() }, transaction);
                await transaction.CommitAsync();
                return Results.Ok(new ActivityDto(id, request.Name.Trim()));
            }
            catch (MySqlException e) when (DuplicateKey.Is(e))
            {
                return Results.Problem("Activity already exists.", statusCode: 409);
            }
        });

        admin.MapDelete("/{id:int}", async (Database db, int id) =>
        {
            await using var connection = await db.OpenAsync();
            if (await connection.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM time_entries t JOIN activities a ON a.name = t.activity WHERE a.id = @id)", new { id }))
            {
                return Results.Problem("Activity is in use.", statusCode: 409);
            }

            return await connection.ExecuteAsync("DELETE FROM activities WHERE id = @id", new { id }) > 0 ? Results.NoContent() : Results.NotFound();
        });
    }
}
