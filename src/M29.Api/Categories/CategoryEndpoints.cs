using Dapper;
using M29.Api.Auth;
using M29.Api.Db;
using M29.Api.Validation;
using M29.Contracts;
using MySqlConnector;

namespace M29.Api.Categories;

public static class CategoryEndpoints
{
    public static void MapCategoryEndpoints(this IEndpointRouteBuilder api)
    {
        var categories = api.MapGroup("/categories");

        categories.MapGet("/", async (Database db) =>
        {
            await using var connection = await db.OpenAsync();
            return Results.Ok(await connection.QueryAsync<CategoryDto>("SELECT id, name FROM categories ORDER BY name"));
        });

        var admin = categories.MapGroup("").RequireAuthorization(AuthSetup.AdminPolicy);

        admin.MapPost("/", async (Database db, SaveNameRequest request) =>
        {
            if (FieldLimits.TooLong(("Name", request.Name, 100)) is { } tooLong) return Results.Problem(tooLong, statusCode: 400);
            if (string.IsNullOrWhiteSpace(request.Name)) return Results.Problem("Name is required.", statusCode: 400);

            await using var connection = await db.OpenAsync();
            try
            {
                var id = await connection.ExecuteScalarAsync<int>(
                    "INSERT INTO categories (name) VALUES (@name); SELECT LAST_INSERT_ID();", new { name = request.Name.Trim() });
                return Results.Created($"/api/categories/{id}", new CategoryDto(id, request.Name.Trim()));
            }
            catch (MySqlException e) when (DuplicateKey.Is(e))
            {
                return Results.Problem("Category already exists.", statusCode: 409);
            }
        });

        admin.MapPut("/{id:int}", async (Database db, int id, SaveNameRequest request) =>
        {
            if (FieldLimits.TooLong(("Name", request.Name, 100)) is { } tooLong) return Results.Problem(tooLong, statusCode: 400);
            if (string.IsNullOrWhiteSpace(request.Name)) return Results.Problem("Name is required.", statusCode: 400);

            await using var connection = await db.OpenAsync();
            try
            {
                var rows = await connection.ExecuteAsync("UPDATE categories SET name = @name WHERE id = @id", new { id, name = request.Name.Trim() });
                return rows > 0 ? Results.Ok(new CategoryDto(id, request.Name.Trim())) : Results.NotFound();
            }
            catch (MySqlException e) when (DuplicateKey.Is(e))
            {
                return Results.Problem("Category already exists.", statusCode: 409);
            }
        });

        admin.MapDelete("/{id:int}", async (Database db, int id) =>
        {
            await using var connection = await db.OpenAsync();
            if (await connection.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM jobs WHERE category_id = @id)", new { id }))
            {
                return Results.Problem("Category is in use.", statusCode: 409);
            }

            return await connection.ExecuteAsync("DELETE FROM categories WHERE id = @id", new { id }) > 0 ? Results.NoContent() : Results.NotFound();
        });
    }
}
