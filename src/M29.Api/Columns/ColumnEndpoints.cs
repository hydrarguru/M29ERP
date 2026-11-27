using Dapper;
using M29.Api.Auth;
using M29.Api.Db;
using M29.Api.Validation;
using M29.Contracts;
using MySqlConnector;

namespace M29.Api.Columns;

public static class ColumnEndpoints
{
    public static void MapColumnEndpoints(this IEndpointRouteBuilder api)
    {
        var columns = api.MapGroup("/columns");

        columns.MapGet("/", async (Database db) =>
        {
            await using var connection = await db.OpenAsync();
            return Results.Ok(await ListAsync(connection));
        });

        var admin = columns.MapGroup("").RequireAuthorization(AuthSetup.AdminPolicy);

        admin.MapPost("/", async (Database db, SaveNameRequest request) =>
        {
            if (FieldLimits.TooLong(("Name", request.Name, 100)) is { } tooLong) return Results.Problem(tooLong, statusCode: 400);
            if (string.IsNullOrWhiteSpace(request.Name)) return Results.Problem("Name is required.", statusCode: 400);

            await using var connection = await db.OpenAsync();
            var position = await connection.ExecuteScalarAsync<int>("SELECT COALESCE(MAX(position), -1) + 1 FROM board_columns");
            var id = await connection.ExecuteScalarAsync<int>(
                "INSERT INTO board_columns (name, position) VALUES (@name, @position); SELECT LAST_INSERT_ID();",
                new { name = request.Name.Trim(), position });
            var column = new ColumnDto(id, request.Name.Trim(), position);
            return Results.Created($"/api/columns/{column.Id}", column);
        });

        admin.MapPut("/order", async (Database db, ReorderRequest request) =>
        {
            await using var connection = await db.OpenAsync();
            await using var transaction = await connection.BeginTransactionAsync();
            var existing = (await connection.QueryAsync<int>("SELECT id FROM board_columns FOR UPDATE", transaction: transaction)).ToHashSet();
            if (request.Ids.Count != existing.Count || !existing.SetEquals(request.Ids) || request.Ids.Distinct().Count() != request.Ids.Count)
            {
                return Results.Problem("Ids must list every column exactly once.", statusCode: 400);
            }

            await connection.ExecuteAsync("UPDATE board_columns SET position = @Position WHERE id = @Id",
                request.Ids.Select((id, position) => new { Id = id, Position = position }), transaction);
            await transaction.CommitAsync();
            return Results.NoContent();
        });

        admin.MapPut("/{id:int}", async (Database db, int id, SaveNameRequest request) =>
        {
            if (FieldLimits.TooLong(("Name", request.Name, 100)) is { } tooLong) return Results.Problem(tooLong, statusCode: 400);
            if (string.IsNullOrWhiteSpace(request.Name)) return Results.Problem("Name is required.", statusCode: 400);

            await using var connection = await db.OpenAsync();
            var rows = await connection.ExecuteAsync("UPDATE board_columns SET name = @name WHERE id = @id", new { id, name = request.Name.Trim() });
            return rows > 0 ? Results.Ok((await ListAsync(connection)).Single(c => c.Id == id)) : Results.NotFound();
        });

        admin.MapPut("/{id:int}/flags", async (Database db, int id, SetColumnFlagsRequest request) =>
        {
            await using var connection = await db.OpenAsync();
            return await DuplicateKey.RetryDeadlockAsync(async () =>
            {
                await using var transaction = await connection.BeginTransactionAsync();
                if (request.IsApproved)
                {
                    await connection.ExecuteAsync("UPDATE board_columns SET is_approved = FALSE WHERE id <> @id", new { id }, transaction);
                }

                var rows = await connection.ExecuteAsync(
                    "UPDATE board_columns SET is_done = @IsDone, is_approved = @IsApproved WHERE id = @id", new { id, request.IsDone, request.IsApproved }, transaction);
                if (rows == 0 && !await connection.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM board_columns WHERE id = @id)", new { id }, transaction))
                {
                    return Results.NotFound();
                }

                await transaction.CommitAsync();
                return Results.Ok((await ListAsync(connection)).Single(c => c.Id == id));
            });
        });

        admin.MapDelete("/{id:int}", async (Database db, int id) =>
        {
            await using var connection = await db.OpenAsync();
            await using var transaction = await connection.BeginTransactionAsync();
            var ids = (await connection.QueryAsync<int>("SELECT id FROM board_columns ORDER BY position FOR UPDATE", transaction: transaction)).ToList();
            if (!ids.Contains(id)) return Results.NotFound();
            if (ids.Count == 1) return Results.Problem("The board needs at least one column.", statusCode: 409);
            if (await connection.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM jobs WHERE column_id = @id)", new { id }, transaction))
            {
                return Results.Problem("Column has jobs.", statusCode: 409);
            }

            await connection.ExecuteAsync("DELETE FROM board_columns WHERE id = @id", new { id }, transaction);
            await connection.ExecuteAsync("UPDATE board_columns SET position = @Position WHERE id = @Id",
                ids.Where(i => i != id).Select((i, position) => new { Id = i, Position = position }), transaction);
            await transaction.CommitAsync();
            return Results.NoContent();
        });
    }

    public static async Task<IReadOnlyList<ColumnDto>> ListAsync(MySqlConnection connection, MySqlTransaction? transaction = null) =>
        (await connection.QueryAsync<ColumnDto>("SELECT id, name, position, is_done AS IsDone, is_approved AS IsApproved FROM board_columns ORDER BY position", transaction: transaction)).ToList();
}
