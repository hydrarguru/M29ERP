using Dapper;
using M29.Api.Auth;
using M29.Api.Db;
using M29.Api.Files;
using M29.Api.Validation;
using M29.Contracts;
using MySqlConnector;

namespace M29.Api.Jobs;

public static class JobEndpoints
{
    private const string Select =
        """
        SELECT j.id, j.number, j.customer_id AS CustomerId, c.name AS CustomerName, j.title, j.description,
               j.category_id AS CategoryId, j.responsible_user_id AS ResponsibleUserId,
               j.start_date AS StartDate, j.delivery_date AS DeliveryDate,
               j.column_id AS ColumnId, j.position, j.version, j.archived_at AS ArchivedAt
        FROM jobs j JOIN customers c ON c.id = j.customer_id
        """;

    public static void MapJobEndpoints(this IEndpointRouteBuilder api)
    {
        var jobs = api.MapGroup("/jobs");

        jobs.MapGet("/", async (Database db, int? customerId, bool archived = false) =>
        {
            await using var connection = await db.OpenAsync();
            var rows = await connection.QueryAsync<JobRow>(
                $"{Select} WHERE (j.archived_at IS NOT NULL) = @archived AND (@customerId IS NULL OR j.customer_id = @customerId) ORDER BY j.column_id, j.position, j.id",
                new { customerId, archived });
            return Results.Ok(rows.Select(r => r.ToDto()));
        });

        jobs.MapGet("/{id:int}", async (Database db, int id) =>
        {
            await using var connection = await db.OpenAsync();
            return await FindAsync(connection, id) is { } job ? Results.Ok(job) : Results.NotFound();
        });

        jobs.MapPost("/", async (Database db, TimeProvider time, JobFolders folders, SaveJobRequest request) =>
        {
            await using var connection = await db.OpenAsync();
            if (await ValidateAsync(connection, request) is { } error) return Results.Problem(error, statusCode: 400);

            var now = time.GetUtcNow();
            var period = JobNumber.YearMonth(now);
            var customerNumber = await connection.ExecuteScalarAsync<int>("SELECT number FROM customers WHERE id = @CustomerId", request);
            var columnId = await connection.ExecuteScalarAsync<int>("SELECT id FROM board_columns ORDER BY position LIMIT 1");

            var id = await DuplicateKey.RetryAsync(async () =>
            {
                var seq = await connection.ExecuteScalarAsync<int>(
                    """
                    SELECT COALESCE(MAX(seq), 0) + 1 FROM
                        (SELECT seq FROM jobs WHERE customer_id = @CustomerId AND period = @period
                         UNION ALL
                         SELECT seq FROM deleted_job_numbers WHERE customer_id = @CustomerId AND period = @period) used
                    """, new { request.CustomerId, period });
                var position = await connection.ExecuteScalarAsync<int>(
                    "SELECT COALESCE(MAX(position), -1) + 1 FROM jobs WHERE column_id = @columnId AND archived_at IS NULL", new { columnId });
                return await connection.ExecuteScalarAsync<int>(
                    """
                    INSERT INTO jobs (number, customer_id, period, seq, title, description, category_id, responsible_user_id,
                                      start_date, delivery_date, column_id, position, created_at)
                    VALUES (@Number, @CustomerId, @Period, @Seq, @Title, @Description, @CategoryId, @ResponsibleUserId,
                            @StartDate, @DeliveryDate, @ColumnId, @Position, @CreatedAt);
                    SELECT LAST_INSERT_ID();
                    """,
                    new
                    {
                        Number = JobNumber.Format(customerNumber, period, seq),
                        request.CustomerId,
                        Period = period,
                        Seq = seq,
                        Title = request.Title.Trim(),
                        Description = Blank(request.Description),
                        request.CategoryId,
                        request.ResponsibleUserId,
                        StartDate = ToDate(request.StartDate),
                        DeliveryDate = ToDate(request.DeliveryDate),
                        ColumnId = columnId,
                        Position = position,
                        CreatedAt = now.UtcDateTime,
                    });
            });
            var created = (await FindAsync(connection, id))!;
            await folders.TryEnsureJobAsync(customerNumber, created.CustomerName, created.Number, created.Title);
            return Results.Created($"/api/jobs/{id}", created);
        });

        jobs.MapPut("/{id:int}", async (Database db, int id, UpdateJobRequest request) =>
        {
            if (request.Job is null) return Results.Problem("The job is required.", statusCode: 400);
            await using var connection = await db.OpenAsync();
            if (await FindAsync(connection, id) is not { } existing) return Results.NotFound();
            if (existing.Archived) return Results.Problem(ArchivedMessage, statusCode: 409);
            if (existing.CustomerId != request.Job.CustomerId) return Results.Problem("A job cannot be moved to another customer.", statusCode: 400);
            if (await ValidateAsync(connection, request.Job) is { } error) return Results.Problem(error, statusCode: 400);

            var job = request.Job;
            var rows = await connection.ExecuteAsync(
                """
                UPDATE jobs SET title = @Title, description = @Description, category_id = @CategoryId,
                    responsible_user_id = @ResponsibleUserId, start_date = @StartDate, delivery_date = @DeliveryDate,
                    version = version + 1
                WHERE id = @id AND version = @Version
                """,
                new
                {
                    id,
                    request.Version,
                    Title = job.Title.Trim(),
                    Description = Blank(job.Description),
                    job.CategoryId,
                    job.ResponsibleUserId,
                    StartDate = ToDate(job.StartDate),
                    DeliveryDate = ToDate(job.DeliveryDate),
                });
            return rows > 0 ? Results.Ok(await FindAsync(connection, id)) : Results.Problem("The job was changed by someone else.", statusCode: 409);
        });

        jobs.MapPost("/{id:int}/move", async (Database db, int id, MoveJobRequest request) =>
        {
            await using var connection = await db.OpenAsync();
            return await DuplicateKey.RetryDeadlockAsync(() => MoveAsync(connection, id, request));
        });

        jobs.MapPost("/{id:int}/archive", async (Database db, TimeProvider time, int id, JobVersionRequest request) =>
        {
            await using var connection = await db.OpenAsync();
            return await DuplicateKey.RetryDeadlockAsync(() => SetArchivedAsync(connection, id, request.Version, archive: true, time.GetUtcNow().UtcDateTime));
        });

        jobs.MapPost("/{id:int}/restore", async (Database db, TimeProvider time, int id, JobVersionRequest request) =>
        {
            await using var connection = await db.OpenAsync();
            return await DuplicateKey.RetryDeadlockAsync(() => SetArchivedAsync(connection, id, request.Version, archive: false, time.GetUtcNow().UtcDateTime));
        });

        jobs.MapDelete("/{id:int}", async (Database db, JobFolders folders, int id, bool deleteFolder = false) =>
        {
            await using var connection = await db.OpenAsync();
            return await DuplicateKey.RetryDeadlockAsync(() => DeleteAsync(connection, id, deleteFolder ? folders : null));
        }).RequireAuthorization(AuthSetup.AdminPolicy);
    }

    private const string ArchivedMessage = "The job is archived. Restore it first.";

    private static async Task<IResult> SetArchivedAsync(MySqlConnection connection, int id, int version, bool archive, DateTime now)
    {
        await using var transaction = await connection.BeginTransactionAsync();
        var row = await connection.QuerySingleOrDefaultAsync<(int ColumnId, int Version, DateTime? ArchivedAt)?>(
            "SELECT column_id, version, archived_at FROM jobs WHERE id = @id FOR UPDATE", new { id }, transaction);
        if (row is null) return Results.NotFound();
        if ((row.Value.ArchivedAt is not null) == archive || row.Value.Version != version) return Results.Problem("The job was changed by someone else.", statusCode: 409);

        await connection.ExecuteAsync(
            """
            UPDATE jobs SET archived_at = @ArchivedAt, version = version + 1,
                position = CASE WHEN @archive THEN position ELSE (SELECT next FROM (SELECT COALESCE(MAX(position), -1) + 1 AS next FROM jobs WHERE column_id = @ColumnId AND archived_at IS NULL) last) END
            WHERE id = @id
            """,
            new { id, archive, ArchivedAt = archive ? now : (DateTime?)null, row.Value.ColumnId }, transaction);
        if (archive)
        {
            var remaining = await connection.QueryAsync<int>(
                "SELECT id FROM jobs WHERE column_id = @ColumnId AND archived_at IS NULL ORDER BY position, id FOR UPDATE", new { row.Value.ColumnId }, transaction);
            await RenumberAsync(connection, transaction, remaining);
        }

        await transaction.CommitAsync();
        return Results.Ok(await FindAsync(connection, id));
    }

    private static async Task<IResult> DeleteAsync(MySqlConnection connection, int id, JobFolders? folderToDelete)
    {
        await using var transaction = await connection.BeginTransactionAsync();
        var job = await connection.QuerySingleOrDefaultAsync<(int CustomerId, string Period, int Seq)?>(
            "SELECT customer_id, period, seq FROM jobs WHERE id = @id FOR UPDATE", new { id }, transaction);
        if (job is null) return Results.NotFound();

        var hasTimeOrApprovedOffer = await connection.ExecuteScalarAsync<bool>(
            """
            SELECT EXISTS (SELECT 1 FROM time_entries WHERE job_id = @id)
                OR EXISTS (SELECT 1 FROM offers WHERE job_id = @id AND status = 'Approved')
            """, new { id }, transaction);
        if (hasTimeOrApprovedOffer) return Results.Problem("A job with time entries or an approved offer cannot be deleted. Archive it instead.", statusCode: 409);

        // The folder goes first, while the job row is locked: if the file server fails, nothing is deleted and the user can retry.
        if (folderToDelete is not null)
        {
            var customerNumber = await connection.ExecuteScalarAsync<int>("SELECT number FROM customers WHERE id = @CustomerId", new { job.Value.CustomerId }, transaction);
            try
            {
                await folderToDelete.DeleteJobFolderAsync(customerNumber, JobNumber.Format(customerNumber, job.Value.Period, job.Value.Seq));
            }
            catch (FileStoreException)
            {
                return Results.Problem("The file server is not available. Nothing was deleted.", statusCode: 502);
            }
        }

        await connection.ExecuteAsync(
            """
            DELETE i FROM job_status_images i JOIN job_status_entries e ON e.id = i.entry_id WHERE e.job_id = @id;
            DELETE FROM job_status_entries WHERE job_id = @id;
            DELETE FROM job_claims WHERE job_id = @id;
            DELETE FROM job_extra_works WHERE job_id = @id;
            DELETE FROM job_links WHERE job_id = @id;
            DELETE FROM job_mails WHERE job_id = @id;
            DELETE FROM offers WHERE job_id = @id;
            DELETE FROM supplier_quotes WHERE job_id = @id;
            INSERT INTO deleted_job_numbers (customer_id, period, seq) VALUES (@CustomerId, @Period, @Seq);
            DELETE FROM jobs WHERE id = @id;
            """,
            new { id, job.Value.CustomerId, job.Value.Period, job.Value.Seq }, transaction);
        await transaction.CommitAsync();
        return Results.NoContent();
    }

    private static async Task<IResult> MoveAsync(MySqlConnection connection, int id, MoveJobRequest request)
    {
        await using var transaction = await connection.BeginTransactionAsync();
        if (!await connection.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM board_columns WHERE id = @ColumnId)", request, transaction))
        {
            return Results.Problem("Unknown column.", statusCode: 400);
        }

        var source = await connection.QuerySingleOrDefaultAsync<(int ColumnId, DateTime? ArchivedAt)?>(
            "SELECT column_id, archived_at FROM jobs WHERE id = @id FOR UPDATE", new { id }, transaction);
        if (source is null) return Results.NotFound();
        if (source.Value.ArchivedAt is not null) return Results.Problem(ArchivedMessage, statusCode: 409);
        var sourceColumnId = source.Value.ColumnId;

        var moved = await connection.ExecuteAsync(
            "UPDATE jobs SET column_id = @ColumnId, version = version + 1 WHERE id = @id AND version = @Version",
            new { id, request.ColumnId, request.Version }, transaction);
        if (moved == 0) return Results.Problem("The job was changed by someone else.", statusCode: 409);

        await RenumberAfterMoveAsync(connection, transaction, id, sourceColumnId, request.ColumnId, request.Position);
        await transaction.CommitAsync();
        return Results.Ok(await FindAsync(connection, id));
    }

    internal static async Task MoveToApprovedColumnAsync(MySqlConnection connection, MySqlTransaction transaction, int jobId)
    {
        var approved = await connection.QuerySingleOrDefaultAsync<(int Id, int Position)?>(
            "SELECT id, position FROM board_columns WHERE is_approved", transaction: transaction);
        if (approved is null) return;

        var current = await connection.QuerySingleAsync<(int ColumnId, int Position, DateTime? ArchivedAt)>(
            "SELECT j.column_id, c.position, j.archived_at FROM jobs j JOIN board_columns c ON c.id = j.column_id WHERE j.id = @jobId FOR UPDATE", new { jobId }, transaction);
        if (current.ArchivedAt is not null || current.Position >= approved.Value.Position) return;

        await connection.ExecuteAsync("UPDATE jobs SET column_id = @ColumnId, version = version + 1 WHERE id = @jobId",
            new { jobId, ColumnId = approved.Value.Id }, transaction);
        await RenumberAfterMoveAsync(connection, transaction, jobId, current.ColumnId, approved.Value.Id, int.MaxValue);
    }

    private static async Task RenumberAfterMoveAsync(MySqlConnection connection, MySqlTransaction transaction, int id, int sourceColumnId, int targetColumnId, int position)
    {
        var target = (await connection.QueryAsync<int>(
            "SELECT id FROM jobs WHERE column_id = @targetColumnId AND id <> @id AND archived_at IS NULL ORDER BY position, id FOR UPDATE",
            new { id, targetColumnId }, transaction)).ToList();
        target.Insert(Math.Clamp(position, 0, target.Count), id);
        await RenumberAsync(connection, transaction, target);

        if (sourceColumnId != targetColumnId)
        {
            var source = await connection.QueryAsync<int>(
                "SELECT id FROM jobs WHERE column_id = @sourceColumnId AND archived_at IS NULL ORDER BY position, id FOR UPDATE", new { sourceColumnId }, transaction);
            await RenumberAsync(connection, transaction, source);
        }
    }

    private static Task RenumberAsync(MySqlConnection connection, MySqlTransaction transaction, IEnumerable<int> orderedIds) =>
        connection.ExecuteAsync("UPDATE jobs SET position = @Position WHERE id = @Id",
            orderedIds.Select((jobId, position) => new { Id = jobId, Position = position }), transaction);

    private static async Task<string?> ValidateAsync(MySqlConnection connection, SaveJobRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Title)) return "Title is required.";
        if (FieldLimits.TooLong(("Title", request.Title, 200), ("Description", request.Description, 20_000)) is { } tooLong) return tooLong;
        if (request.StartDate > request.DeliveryDate) return "Delivery date cannot be before start date.";
        if (!await connection.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM customers WHERE id = @CustomerId)", request)) return "Unknown customer.";
        if (request.CategoryId is not null && !await connection.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM categories WHERE id = @CategoryId)", request)) return "Unknown category.";
        if (request.ResponsibleUserId is not null && !await connection.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM users WHERE id = @ResponsibleUserId)", request)) return "Unknown user.";
        return null;
    }

    internal static async Task<JobDto?> FindAsync(MySqlConnection connection, int id) =>
        (await connection.QuerySingleOrDefaultAsync<JobRow>($"{Select} WHERE j.id = @id", new { id }))?.ToDto();

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static DateTime? ToDate(DateOnly? date) => date?.ToDateTime(TimeOnly.MinValue);

    private sealed record JobRow(
        int Id, string Number, int CustomerId, string CustomerName, string Title, string? Description,
        int? CategoryId, int? ResponsibleUserId, DateTime? StartDate, DateTime? DeliveryDate,
        int ColumnId, int Position, int Version, DateTime? ArchivedAt)
    {
        public JobDto ToDto() => new(Id, Number, CustomerId, CustomerName, Title, Description, CategoryId, ResponsibleUserId,
            StartDate is { } start ? DateOnly.FromDateTime(start) : null,
            DeliveryDate is { } delivery ? DateOnly.FromDateTime(delivery) : null,
            ColumnId, Position, Version, ArchivedAt is not null);
    }
}
