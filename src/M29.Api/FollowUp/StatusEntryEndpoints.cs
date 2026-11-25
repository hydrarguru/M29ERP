using System.Security.Claims;
using Dapper;
using M29.Api.Db;
using M29.Api.TimeEntries;
using M29.Contracts;
using MySqlConnector;

namespace M29.Api.FollowUp;

public static class StatusEntryEndpoints
{
    public const int MaxText = 10_000;

    private const string Select =
        """
        SELECT e.id, e.job_id AS JobId, e.entry_date AS Date, e.text, e.created_by AS AuthorId, u.name AS AuthorName,
               e.created_at AS CreatedAt, e.version
        FROM job_status_entries e JOIN users u ON u.id = e.created_by
        """;

    public static void MapStatusEntryEndpoints(this IEndpointRouteBuilder api)
    {
        api.MapGet("/jobs/{jobId:int}/status-entries", async (Database db, int jobId) =>
        {
            await using var connection = await db.OpenAsync();
            if (!await JobExistsAsync(connection, jobId)) return Results.NotFound();
            var rows = await connection.QueryAsync<EntryRow>($"{Select} WHERE e.job_id = @jobId ORDER BY e.entry_date DESC, e.id DESC", new { jobId });
            return Results.Ok(rows.Select(r => r.ToDto()).ToList());
        });

        api.MapPost("/jobs/{jobId:int}/status-entries", async (Database db, TimeProvider time, ClaimsPrincipal user, int jobId, SaveStatusEntryRequest request) =>
        {
            if (Validate(request, time) is { } error) return Results.Problem(error, statusCode: 400);

            await using var connection = await db.OpenAsync();
            if (!await JobExistsAsync(connection, jobId)) return Results.NotFound();
            var id = await connection.ExecuteScalarAsync<int>(
                """
                INSERT INTO job_status_entries (job_id, entry_date, text, created_by, created_at)
                VALUES (@jobId, @Date, @Text, @userId, @createdAt);
                SELECT LAST_INSERT_ID();
                """,
                new { jobId, Date = request.Date.ToDateTime(TimeOnly.MinValue), Text = request.Text.Trim(), userId = FollowUpRules.CurrentUserId(user), createdAt = time.GetUtcNow().UtcDateTime });
            return Results.Created($"/api/status-entries/{id}", await FindAsync(connection, id));
        });

        var entries = api.MapGroup("/status-entries");

        entries.MapPut("/{id:int}", async (Database db, TimeProvider time, ClaimsPrincipal user, int id, UpdateStatusEntryRequest request) =>
        {
            if (Validate(request.Entry, time) is { } error) return Results.Problem(error, statusCode: 400);

            await using var connection = await db.OpenAsync();
            if (await AuthorAsync(connection, id) is not { } authorId) return Results.NotFound();
            if (!CanWrite(user, authorId)) return Results.Forbid();
            var updated = await connection.ExecuteAsync(
                "UPDATE job_status_entries SET entry_date = @Date, text = @Text, version = version + 1 WHERE id = @id AND version = @Version",
                new { id, request.Version, Date = request.Entry.Date.ToDateTime(TimeOnly.MinValue), Text = request.Entry.Text.Trim() });
            return updated == 0 ? Conflict() : Results.Ok(await FindAsync(connection, id));
        });

        entries.MapDelete("/{id:int}", async (Database db, ClaimsPrincipal user, int id, int version) =>
        {
            await using var connection = await db.OpenAsync();
            if (await AuthorAsync(connection, id) is not { } authorId) return Results.NotFound();
            if (!CanWrite(user, authorId)) return Results.Forbid();
            var deleted = await connection.ExecuteAsync("DELETE FROM job_status_entries WHERE id = @id AND version = @version", new { id, version });
            return deleted == 0 ? Conflict() : Results.NoContent();
        });
    }

    internal static bool CanWrite(ClaimsPrincipal user, int authorId) => user.IsInRole(Roles.Admin) || authorId == FollowUpRules.CurrentUserId(user);

    internal static Task<int?> AuthorAsync(MySqlConnection connection, int id) =>
        connection.ExecuteScalarAsync<int?>("SELECT created_by FROM job_status_entries WHERE id = @id", new { id });

    private static string? Validate(SaveStatusEntryRequest? request, TimeProvider time) => request switch
    {
        null => "The request is required.",
        _ when string.IsNullOrWhiteSpace(request.Text) || request.Text.Trim().Length > MaxText => "The text is required and at most 10 000 characters.",
        _ when request.Date > TimeEntryEndpoints.Today(time) => "The date cannot be in the future.",
        _ => null,
    };

    private static async Task<StatusEntryDto?> FindAsync(MySqlConnection connection, int id) =>
        (await connection.QuerySingleOrDefaultAsync<EntryRow>($"{Select} WHERE e.id = @id", new { id }))?.ToDto();

    private static IResult Conflict() => Results.Problem("The status entry was changed by someone else.", statusCode: 409);

    private static Task<bool> JobExistsAsync(MySqlConnection connection, int jobId) =>
        connection.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM jobs WHERE id = @jobId)", new { jobId });

    private sealed record EntryRow(int Id, int JobId, DateTime Date, string Text, int AuthorId, string AuthorName, DateTime CreatedAt, int Version)
    {
        public StatusEntryDto ToDto() => new(Id, JobId, DateOnly.FromDateTime(Date), Text, AuthorId, AuthorName, [], FollowUpRules.Utc(CreatedAt), Version);
    }
}
