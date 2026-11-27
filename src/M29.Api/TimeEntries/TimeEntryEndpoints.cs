using System.Security.Claims;
using Dapper;
using M29.Api.Db;
using M29.Api.Jobs;
using M29.Api.Validation;
using M29.Contracts;
using MySqlConnector;

namespace M29.Api.TimeEntries;

public static class TimeEntryEndpoints
{
    public const decimal MaxHoursPerDay = 24m;
    public const int MaxActivity = 100;
    public const int MaxComment = 2000;

    private const string Select =
        """
        SELECT t.id, t.user_id AS UserId, u.name AS UserName, t.job_id AS JobId, j.number AS JobNumber, j.title AS JobTitle,
               t.work_date AS Date, t.hours, t.activity, t.comment, t.version
        FROM time_entries t JOIN users u ON u.id = t.user_id JOIN jobs j ON j.id = t.job_id
        """;

    public static void MapTimeEntryEndpoints(this IEndpointRouteBuilder api)
    {
        var entries = api.MapGroup("/time-entries");

        entries.MapGet("/", async (Database db, int? userId, int? jobId, DateOnly? from, DateOnly? to) =>
        {
            await using var connection = await db.OpenAsync();
            var rows = await connection.QueryAsync<TimeEntryRow>(
                $"""
                {Select}
                WHERE (@userId IS NULL OR t.user_id = @userId) AND (@jobId IS NULL OR t.job_id = @jobId)
                  AND (@from IS NULL OR t.work_date >= @from) AND (@to IS NULL OR t.work_date <= @to)
                ORDER BY t.work_date, t.id
                """,
                new { userId, jobId, from = ToDate(from), to = ToDate(to) });
            return Results.Ok(rows.Select(r => r.ToDto()));
        });

        entries.MapPost("/", async (Database db, TimeProvider time, ClaimsPrincipal user, SaveTimeEntryRequest request) =>
        {
            var ownerId = request.UserId ?? CurrentUserId(user);
            if (!CanWrite(user, ownerId)) return Results.Forbid();

            await using var connection = await db.OpenAsync();
            if (await ValidateAsync(connection, time, request, ownerId, entryId: null) is { } error) return Results.Problem(error, statusCode: 400);

            var id = await connection.ExecuteScalarAsync<int>(
                """
                INSERT INTO time_entries (user_id, job_id, work_date, hours, activity, comment, created_at)
                VALUES (@ownerId, @JobId, @Date, @Hours, @Activity, @Comment, @CreatedAt);
                SELECT LAST_INSERT_ID();
                """,
                Parameters(request, ownerId, new { CreatedAt = time.GetUtcNow().UtcDateTime }));
            return Results.Created($"/api/time-entries/{id}", await FindAsync(connection, id));
        });

        entries.MapPut("/{id:int}", async (Database db, TimeProvider time, ClaimsPrincipal user, int id, UpdateTimeEntryRequest request) =>
        {
            if (request.Entry is null) return Results.Problem("The entry is required.", statusCode: 400);
            await using var connection = await db.OpenAsync();
            if (await OwnerAsync(connection, id) is not { } currentOwner) return Results.NotFound();
            var ownerId = request.Entry.UserId ?? currentOwner;
            if (!CanWrite(user, currentOwner) || !CanWrite(user, ownerId)) return Results.Forbid();
            if (await ValidateAsync(connection, time, request.Entry, ownerId, id) is { } error) return Results.Problem(error, statusCode: 400);

            var updated = await connection.ExecuteAsync(
                """
                UPDATE time_entries SET user_id = @ownerId, job_id = @JobId, work_date = @Date, hours = @Hours,
                    activity = @Activity, comment = @Comment, version = version + 1
                WHERE id = @id AND version = @Version
                """,
                Parameters(request.Entry, ownerId, new { id, request.Version }));
            return updated == 0 ? Conflict() : Results.Ok(await FindAsync(connection, id));
        });

        entries.MapDelete("/{id:int}", async (Database db, ClaimsPrincipal user, int id, int version) =>
        {
            await using var connection = await db.OpenAsync();
            if (await OwnerAsync(connection, id) is not { } ownerId) return Results.NotFound();
            if (!CanWrite(user, ownerId)) return Results.Forbid();
            var deleted = await connection.ExecuteAsync("DELETE FROM time_entries WHERE id = @id AND version = @version", new { id, version });
            return deleted == 0 ? Conflict() : Results.NoContent();
        });
    }

    private static bool CanWrite(ClaimsPrincipal user, int ownerId) => user.IsInRole(Roles.Admin) || ownerId == CurrentUserId(user);

    private static int CurrentUserId(ClaimsPrincipal user) => int.Parse(user.FindFirst("sub")!.Value);

    private static async Task<string?> ValidateAsync(MySqlConnection connection, TimeProvider time, SaveTimeEntryRequest request, int ownerId, int? entryId)
    {
        if (request.Hours <= 0 || request.Hours > MaxHoursPerDay || request.Hours != OfferMath.Round(request.Hours)) return "Hours must be above 0 and at most 24, with at most two decimals.";
        if (request.Date == default) return "The date is required.";
        if (request.Date > Today(time)) return "Time cannot be reported for a future date.";
        if (string.IsNullOrWhiteSpace(request.Activity) || request.Activity.Trim().Length > MaxActivity) return "The activity is required and at most 100 characters.";
        if (request.Comment?.Trim().Length > MaxComment) return "The comment is too long.";
        if (!await IsAllowedActivityAsync(connection, request.Activity.Trim(), entryId)) return "Unknown activity.";
        if (!await connection.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM jobs WHERE id = @JobId)", new { request.JobId })) return "Unknown job.";
        if (!await connection.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM users WHERE id = @ownerId AND active)", new { ownerId })) return "Unknown or inactive user.";

        // shortcut: two simultaneous requests can together pass 24 h; lock with SELECT ... FOR UPDATE if that ever happens.
        var dayTotal = await connection.ExecuteScalarAsync<decimal>(
            "SELECT COALESCE(SUM(hours), 0) FROM time_entries WHERE user_id = @ownerId AND work_date = @Date AND id <> COALESCE(@entryId, 0)",
            new { ownerId, Date = ToDate(request.Date), entryId });
        return dayTotal + request.Hours > MaxHoursPerDay ? "At most 24 hours can be reported per person and day." : null;
    }

    private static Task<bool> IsAllowedActivityAsync(MySqlConnection connection, string activity, int? entryId) =>
        connection.ExecuteScalarAsync<bool>(
            """
            SELECT EXISTS (SELECT 1 FROM activities WHERE name = @activity)
                OR EXISTS (SELECT 1 FROM time_entries WHERE id = @entryId AND activity = @activity)
            """,
            new { activity, entryId });

    internal static DateOnly Today(TimeProvider time) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), JobNumber.Stockholm).DateTime);

    private static object Parameters(SaveTimeEntryRequest request, int ownerId, object extra)
    {
        var parameters = new DynamicParameters(extra);
        parameters.AddDynamicParams(new
        {
            ownerId,
            request.JobId,
            Date = ToDate(request.Date),
            request.Hours,
            Activity = request.Activity.Trim(),
            Comment = string.IsNullOrWhiteSpace(request.Comment) ? null : request.Comment.Trim(),
        });
        return parameters;
    }

    private static DateTime? ToDate(DateOnly? date) => date?.ToDateTime(TimeOnly.MinValue);

    private static Task<int?> OwnerAsync(MySqlConnection connection, int id) =>
        connection.ExecuteScalarAsync<int?>("SELECT user_id FROM time_entries WHERE id = @id", new { id });

    private static async Task<TimeEntryDto?> FindAsync(MySqlConnection connection, int id) =>
        (await connection.QuerySingleOrDefaultAsync<TimeEntryRow>($"{Select} WHERE t.id = @id", new { id }))?.ToDto();

    private static IResult Conflict() => Results.Problem("The time entry was changed by someone else.", statusCode: 409);

    private sealed record TimeEntryRow(int Id, int UserId, string UserName, int JobId, string JobNumber, string JobTitle, DateTime Date, decimal Hours, string Activity, string? Comment, int Version)
    {
        public TimeEntryDto ToDto() => new(Id, UserId, UserName, JobId, JobNumber, JobTitle, DateOnly.FromDateTime(Date), Hours, Activity, Comment, Version);
    }
}
