using System.Security.Claims;
using Dapper;
using M29.Api.Db;
using M29.Contracts;
using MySqlConnector;

namespace M29.Api.FollowUp;

public static class ClaimEndpoints
{
    private const string Select =
        """
        SELECT c.id, c.job_id AS JobId, c.description, c.cause, c.action, c.cost, c.created_by AS CreatedBy,
               u.name AS CreatedByName, c.created_at AS CreatedAt, c.version
        FROM job_claims c JOIN users u ON u.id = c.created_by
        """;

    public static void MapClaimEndpoints(this IEndpointRouteBuilder api)
    {
        api.MapGet("/jobs/{jobId:int}/claims", async (Database db, int jobId) =>
        {
            await using var connection = await db.OpenAsync();
            if (!await JobExistsAsync(connection, jobId)) return Results.NotFound();
            var rows = await connection.QueryAsync<ClaimDto>($"{Select} WHERE c.job_id = @jobId ORDER BY c.id", new { jobId });
            return Results.Ok(rows.Select(Utc).ToList());
        });

        api.MapPost("/jobs/{jobId:int}/claims", async (Database db, TimeProvider time, ClaimsPrincipal user, int jobId, SaveClaimRequest request) =>
        {
            if (Validate(request) is { } error) return Results.Problem(error, statusCode: 400);

            await using var connection = await db.OpenAsync();
            if (!await JobExistsAsync(connection, jobId)) return Results.NotFound();
            var id = await connection.ExecuteScalarAsync<int>(
                """
                INSERT INTO job_claims (job_id, description, cause, action, cost, created_by, created_at)
                VALUES (@jobId, @Description, @Cause, @Action, @Cost, @userId, @createdAt);
                SELECT LAST_INSERT_ID();
                """,
                Parameters(request, new { jobId, userId = FollowUpRules.CurrentUserId(user), createdAt = time.GetUtcNow().UtcDateTime }));
            return Results.Created($"/api/claims/{id}", await FindAsync(connection, id));
        });

        var claims = api.MapGroup("/claims");

        claims.MapPut("/{id:int}", async (Database db, int id, UpdateClaimRequest request) =>
        {
            if (Validate(request.Claim) is { } error) return Results.Problem(error, statusCode: 400);

            await using var connection = await db.OpenAsync();
            var updated = await connection.ExecuteAsync(
                "UPDATE job_claims SET description = @Description, cause = @Cause, action = @Action, cost = @Cost, version = version + 1 WHERE id = @id AND version = @Version",
                Parameters(request.Claim, new { id, request.Version }));
            if (updated == 0) return await ExistsAsync(connection, id) ? Conflict() : Results.NotFound();
            return Results.Ok(await FindAsync(connection, id));
        });

        claims.MapDelete("/{id:int}", async (Database db, int id, int version) =>
        {
            await using var connection = await db.OpenAsync();
            if (await connection.ExecuteAsync("DELETE FROM job_claims WHERE id = @id AND version = @version", new { id, version }) > 0) return Results.NoContent();
            return await ExistsAsync(connection, id) ? Conflict() : Results.NotFound();
        });
    }

    private static string? Validate(SaveClaimRequest? request) => request switch
    {
        null => "The request is required.",
        _ when !FollowUpRules.IsValidText(request.Description) => "The description is required and at most 500 characters.",
        _ when !FollowUpRules.IsValidText(request.Cause) => "The cause is required and at most 500 characters.",
        _ when request.Action?.Trim().Length > FollowUpRules.MaxText => "The action is at most 500 characters.",
        _ when !FollowUpRules.IsValidDecimal(request.Cost) => "The cost must be between 0 and 9 999 999,99 with at most two decimals.",
        _ => null,
    };

    private static DynamicParameters Parameters(SaveClaimRequest request, object extra)
    {
        var parameters = new DynamicParameters(extra);
        parameters.AddDynamicParams(new
        {
            Description = request.Description.Trim(),
            Cause = request.Cause.Trim(),
            Action = string.IsNullOrWhiteSpace(request.Action) ? null : request.Action.Trim(),
            request.Cost,
        });
        return parameters;
    }

    private static ClaimDto Utc(ClaimDto claim) => claim with { CreatedAt = FollowUpRules.Utc(claim.CreatedAt) };

    private static async Task<ClaimDto?> FindAsync(MySqlConnection connection, int id) =>
        (await connection.QuerySingleOrDefaultAsync<ClaimDto>($"{Select} WHERE c.id = @id", new { id })) is { } claim ? Utc(claim) : null;

    private static IResult Conflict() => Results.Problem("The claim was changed by someone else.", statusCode: 409);

    private static Task<bool> ExistsAsync(MySqlConnection connection, int id) =>
        connection.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM job_claims WHERE id = @id)", new { id });

    private static Task<bool> JobExistsAsync(MySqlConnection connection, int jobId) =>
        connection.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM jobs WHERE id = @jobId)", new { jobId });
}
