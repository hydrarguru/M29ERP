using System.Security.Claims;
using Dapper;
using M29.Api.Auth;
using M29.Api.Db;
using M29.Contracts;
using MySqlConnector;

namespace M29.Api.FollowUp;

public static class ExtraWorkEndpoints
{
    private const string Select =
        """
        SELECT e.id, e.job_id AS JobId, e.description, e.hours, e.amount, e.status, e.created_by AS CreatedBy,
               u.name AS CreatedByName, e.created_at AS CreatedAt, e.version
        FROM job_extra_works e JOIN users u ON u.id = e.created_by
        """;

    public static void MapExtraWorkEndpoints(this IEndpointRouteBuilder api)
    {
        api.MapGet("/jobs/{jobId:int}/extra-works", async (Database db, int jobId) =>
        {
            await using var connection = await db.OpenAsync();
            if (!await JobExistsAsync(connection, jobId)) return Results.NotFound();
            var rows = await connection.QueryAsync<ExtraWorkDto>($"{Select} WHERE e.job_id = @jobId ORDER BY e.id", new { jobId });
            return Results.Ok(rows.Select(Utc).ToList());
        });

        api.MapPost("/jobs/{jobId:int}/extra-works", async (Database db, TimeProvider time, ClaimsPrincipal user, int jobId, SaveExtraWorkRequest request) =>
        {
            if (Validate(request) is { } error) return Results.Problem(error, statusCode: 400);

            await using var connection = await db.OpenAsync();
            if (!await JobExistsAsync(connection, jobId)) return Results.NotFound();
            var id = await connection.ExecuteScalarAsync<int>(
                """
                INSERT INTO job_extra_works (job_id, description, hours, amount, created_by, created_at)
                VALUES (@jobId, @Description, @Hours, @Amount, @userId, @createdAt);
                SELECT LAST_INSERT_ID();
                """,
                new { jobId, Description = request.Description.Trim(), request.Hours, request.Amount, userId = FollowUpRules.CurrentUserId(user), createdAt = time.GetUtcNow().UtcDateTime });
            return Results.Created($"/api/extra-works/{id}", await FindAsync(connection, id));
        });

        var extraWorks = api.MapGroup("/extra-works");

        extraWorks.MapPut("/{id:int}", async (Database db, ClaimsPrincipal user, int id, UpdateExtraWorkRequest request) =>
        {
            if (Validate(request.Extra) is { } error) return Results.Problem(error, statusCode: 400);

            await using var connection = await db.OpenAsync();
            var updated = await connection.ExecuteAsync(
                """
                UPDATE job_extra_works SET description = @Description, hours = @Hours, amount = @Amount, version = version + 1
                WHERE id = @id AND version = @Version AND (status = 'Proposed' OR @isAdmin)
                """,
                new { id, request.Version, Description = request.Extra.Description.Trim(), request.Extra.Hours, request.Extra.Amount, isAdmin = user.IsInRole(Roles.Admin) });
            if (updated == 0) return await ExistsAsync(connection, id) ? Conflict() : Results.NotFound();
            return Results.Ok(await FindAsync(connection, id));
        });

        extraWorks.MapPost("/{id:int}/status", async (Database db, int id, SetExtraWorkStatusRequest request) =>
        {
            if (!ExtraWorkStatus.All.Contains(request.Status)) return Results.Problem("Unknown status.", statusCode: 400);

            await using var connection = await db.OpenAsync();
            var updated = await connection.ExecuteAsync(
                "UPDATE job_extra_works SET status = @Status, version = version + 1 WHERE id = @id AND version = @Version",
                new { id, request.Status, request.Version });
            if (updated == 0) return await ExistsAsync(connection, id) ? Conflict() : Results.NotFound();
            return Results.Ok(await FindAsync(connection, id));
        }).RequireAuthorization(AuthSetup.AdminPolicy);

        extraWorks.MapDelete("/{id:int}", async (Database db, int id, int version) =>
        {
            await using var connection = await db.OpenAsync();
            if (await connection.ExecuteAsync("DELETE FROM job_extra_works WHERE id = @id AND version = @version", new { id, version }) > 0) return Results.NoContent();
            return await ExistsAsync(connection, id) ? Conflict() : Results.NotFound();
        }).RequireAuthorization(AuthSetup.AdminPolicy);
    }

    private static string? Validate(SaveExtraWorkRequest? request) => request switch
    {
        null => "The request is required.",
        _ when !FollowUpRules.IsValidText(request.Description) => "The description is required and at most 500 characters.",
        _ when !FollowUpRules.IsValidDecimal(request.Hours) => "Hours must be between 0 and 9 999 999,99 with at most two decimals.",
        _ when !FollowUpRules.IsValidDecimal(request.Amount) => "The amount must be between 0 and 9 999 999,99 with at most two decimals.",
        _ => null,
    };

    internal static async Task<IReadOnlyList<ExtraWorkDto>> ApprovedAsync(MySqlConnection connection, int jobId) =>
        (await connection.QueryAsync<ExtraWorkDto>($"{Select} WHERE e.job_id = @jobId AND e.status = @status ORDER BY e.id", new { jobId, status = ExtraWorkStatus.Approved })).ToList();

    private static ExtraWorkDto Utc(ExtraWorkDto extra) => extra with { CreatedAt = FollowUpRules.Utc(extra.CreatedAt) };

    private static async Task<ExtraWorkDto?> FindAsync(MySqlConnection connection, int id) =>
        (await connection.QuerySingleOrDefaultAsync<ExtraWorkDto>($"{Select} WHERE e.id = @id", new { id })) is { } extra ? Utc(extra) : null;

    private static IResult Conflict() => Results.Problem("The extra work was changed by someone else or has been decided.", statusCode: 409);

    private static Task<bool> ExistsAsync(MySqlConnection connection, int id) =>
        connection.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM job_extra_works WHERE id = @id)", new { id });

    private static Task<bool> JobExistsAsync(MySqlConnection connection, int jobId) =>
        connection.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM jobs WHERE id = @jobId)", new { jobId });
}
