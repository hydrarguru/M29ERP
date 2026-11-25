using System.Security.Claims;
using Dapper;
using M29.Api.Customers;
using M29.Api.Db;
using M29.Api.Files;
using M29.Api.Jobs;
using M29.Api.TimeEntries;
using M29.Contracts;
using MySqlConnector;

namespace M29.Api.FollowUp;

public static class StatusEntryEndpoints
{
    public const int MaxText = 10_000;
    public const int MaxImages = 10;
    private const string ImagesSubfolder = "Bilder";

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
            return Results.Ok((await ForJobAsync(connection, jobId)).OrderByDescending(e => e.Date).ThenByDescending(e => e.Id).ToList());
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

        entries.MapDelete("/{id:int}", (Database db, JobFolders folders, IFileStore store, ClaimsPrincipal user, int id, int version) =>
            WithEntryAsync(db, folders, user, id, write: true, async (path, connection) =>
            {
                await using var transaction = await connection.BeginTransactionAsync();
                var names = (await connection.QueryAsync<string>("SELECT file_name FROM job_status_images WHERE entry_id = @id", new { id }, transaction)).ToList();
                await connection.ExecuteAsync("DELETE FROM job_status_images WHERE entry_id = @id", new { id }, transaction);
                var deleted = await connection.ExecuteAsync("DELETE FROM job_status_entries WHERE id = @id AND version = @version", new { id, version }, transaction);
                if (deleted == 0) return Conflict();
                await transaction.CommitAsync();

                // The entry is already gone; a file that cannot be removed now stays behind in Nextcloud rather than undoing the delete.
                foreach (var name in names)
                {
                    try
                    {
                        await store.DeleteAsync($"{path}/{name}");
                    }
                    catch (FileStoreException)
                    {
                    }
                }

                return Results.NoContent();
            }));

        entries.MapPost("/{id:int}/images", (Database db, JobFolders folders, IFileStore store, ClaimsPrincipal user, TimeProvider time, int id, IFormFile file) =>
            WithEntryAsync(db, folders, user, id, write: true, async (path, connection) =>
            {
                var name = FileRules.SafeName(file.FileName);
                if (FileRules.Validate(FileFolder.Images, name, file.Length) is { } error) return Results.Problem(error, statusCode: 400);
                await using var transaction = await connection.BeginTransactionAsync();
                await connection.ExecuteScalarAsync<int>("SELECT id FROM job_status_entries WHERE id = @id FOR UPDATE", new { id }, transaction);
                if (await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM job_status_images WHERE entry_id = @id", new { id }, transaction) >= MaxImages)
                {
                    return Results.Problem("A status entry can have at most 10 images.", statusCode: 400);
                }

                var taken = (await store.ListAsync(path)).Select(i => i.Name).ToList();
                taken.AddRange(await connection.QueryAsync<string>("SELECT file_name FROM job_status_images WHERE entry_id = @id", new { id }, transaction));
                string storedName;
                while (true)
                {
                    storedName = FileRules.Unique($"{id}-{name}", taken);
                    await using var content = file.OpenReadStream();
                    if (await store.TryCreateAsync($"{path}/{storedName}", content)) break;
                    taken.Add(storedName);
                }

                try
                {
                    await connection.ExecuteAsync("INSERT INTO job_status_images (entry_id, file_name) VALUES (@id, @storedName)", new { id, storedName }, transaction);
                    await transaction.CommitAsync();
                }
                catch (MySqlException e) when (DuplicateKey.Is(e))
                {
                    await store.DeleteAsync($"{path}/{storedName}");
                    return Results.Problem("The image already exists.", statusCode: 409);
                }

                return Results.Created(string.Empty, new FileDto(storedName, file.Length, time.GetUtcNow().UtcDateTime, null, null, null));
            })).DisableAntiforgery();

        entries.MapGet("/{id:int}/images/{name}", (Database db, JobFolders folders, IFileStore store, ClaimsPrincipal user, int id, string name) =>
            FileEndpoints.IsPlainName(name)
                ? WithEntryAsync(db, folders, user, id, write: false, async (path, connection) =>
                    await HasImageAsync(connection, id, name) && await store.OpenReadAsync($"{path}/{name}") is { } stream
                        ? Results.File(stream, "application/octet-stream", name)
                        : Results.NotFound())
                : Task.FromResult(FileEndpoints.BadName()));

        entries.MapDelete("/{id:int}/images/{name}", (Database db, JobFolders folders, IFileStore store, ClaimsPrincipal user, int id, string name) =>
            FileEndpoints.IsPlainName(name)
                ? WithEntryAsync(db, folders, user, id, write: true, async (path, connection) =>
                {
                    if (!await HasImageAsync(connection, id, name)) return Results.NotFound();
                    await store.DeleteAsync($"{path}/{name}");
                    await connection.ExecuteAsync("DELETE FROM job_status_images WHERE entry_id = @id AND file_name = @name", new { id, name });
                    return Results.NoContent();
                })
                : Task.FromResult(FileEndpoints.BadName()));
    }

    private static async Task<IResult> WithEntryAsync(Database db, JobFolders folders, ClaimsPrincipal user, int entryId, bool write, Func<string, MySqlConnection, Task<IResult>> action)
    {
        await using var connection = await db.OpenAsync();
        var entry = await connection.QuerySingleOrDefaultAsync<EntryRef>("SELECT job_id AS JobId, created_by AS AuthorId FROM job_status_entries WHERE id = @entryId", new { entryId });
        if (entry is null) return Results.NotFound();
        if (write && !CanWrite(user, entry.AuthorId)) return Results.Forbid();

        var job = (await JobEndpoints.FindAsync(connection, entry.JobId))!;
        var customer = (await CustomerEndpoints.FindAsync(connection, job.CustomerId))!;
        try
        {
            return await action(await folders.EnsureSubfolderAsync(customer.Number, customer.Name, job.Number, job.Title, FileFolder.Reports, ImagesSubfolder), connection);
        }
        catch (FileStoreException)
        {
            return Results.Problem("The file server is not available.", statusCode: 502);
        }
    }

    private static Task<bool> HasImageAsync(MySqlConnection connection, int entryId, string name) =>
        connection.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM job_status_images WHERE entry_id = @entryId AND file_name = @name)", new { entryId, name });

    private static async Task<ILookup<int, string>> ImagesAsync(MySqlConnection connection, string filter, object parameters) =>
        (await connection.QueryAsync<(int EntryId, string Name)>(
            $"SELECT i.entry_id, i.file_name FROM job_status_images i JOIN job_status_entries e ON e.id = i.entry_id WHERE {filter} ORDER BY i.id", parameters))
        .ToLookup(i => i.EntryId, i => i.Name);

    internal static async Task<List<StatusEntryDto>> ForJobAsync(MySqlConnection connection, int jobId)
    {
        var rows = await connection.QueryAsync<EntryRow>($"{Select} WHERE e.job_id = @jobId", new { jobId });
        var images = await ImagesAsync(connection, "e.job_id = @jobId", new { jobId });
        return rows.Select(r => r.ToDto(images[r.Id])).ToList();
    }

    internal const string ImagesFolder = ImagesSubfolder;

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
        (await connection.QuerySingleOrDefaultAsync<EntryRow>($"{Select} WHERE e.id = @id", new { id })) is { } row
            ? row.ToDto((await ImagesAsync(connection, "e.id = @id", new { id }))[id])
            : null;

    private static IResult Conflict() => Results.Problem("The status entry was changed by someone else.", statusCode: 409);

    private static Task<bool> JobExistsAsync(MySqlConnection connection, int jobId) =>
        connection.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM jobs WHERE id = @jobId)", new { jobId });

    private sealed record EntryRow(int Id, int JobId, DateTime Date, string Text, int AuthorId, string AuthorName, DateTime CreatedAt, int Version)
    {
        public StatusEntryDto ToDto(IEnumerable<string> images) => new(Id, JobId, DateOnly.FromDateTime(Date), Text, AuthorId, AuthorName, images.ToList(), FollowUpRules.Utc(CreatedAt), Version);
    }

    private sealed record EntryRef(int JobId, int AuthorId);
}
