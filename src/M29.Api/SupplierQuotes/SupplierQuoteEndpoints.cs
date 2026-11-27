using System.Security.Claims;
using Dapper;
using M29.Api.Auth;
using M29.Api.Db;
using M29.Api.FollowUp;
using M29.Contracts;
using MySqlConnector;

namespace M29.Api.SupplierQuotes;

public static class SupplierQuoteEndpoints
{
    public const int MaxSupplier = 200;
    public const int MaxFileName = 255;
    public const int MaxNote = 500;

    private const string Select =
        """
        SELECT id, job_id AS JobId, supplier, amount, valid_until AS ValidUntil, file_name AS FileName, note, version
        FROM supplier_quotes
        """;

    public static void MapSupplierQuoteEndpoints(this IEndpointRouteBuilder api)
    {
        var admin = api.MapGroup("").RequireAuthorization(AuthSetup.AdminPolicy);

        admin.MapGet("/jobs/{jobId:int}/supplier-quotes", async (Database db, int jobId) =>
        {
            await using var connection = await db.OpenAsync();
            if (!await JobExistsAsync(connection, jobId)) return Results.NotFound();
            return Results.Ok((await connection.QueryAsync<QuoteRow>($"{Select} WHERE job_id = @jobId ORDER BY id", new { jobId })).Select(r => r.ToDto()).ToList());
        });

        admin.MapPost("/jobs/{jobId:int}/supplier-quotes", async (Database db, TimeProvider time, ClaimsPrincipal user, int jobId, SaveSupplierQuoteRequest request) =>
        {
            if (Validate(request) is { } error) return Results.Problem(error, statusCode: 400);

            await using var connection = await db.OpenAsync();
            if (!await JobExistsAsync(connection, jobId)) return Results.NotFound();
            var id = await connection.ExecuteScalarAsync<int>(
                """
                INSERT INTO supplier_quotes (job_id, supplier, amount, valid_until, file_name, note, created_by, created_at)
                VALUES (@jobId, @Supplier, @Amount, @ValidUntil, @FileName, @Note, @userId, @createdAt);
                SELECT LAST_INSERT_ID();
                """,
                Parameters(request, new { jobId, userId = FollowUpRules.CurrentUserId(user), createdAt = time.GetUtcNow().UtcDateTime }));
            return Results.Created($"/api/supplier-quotes/{id}", await FindAsync(connection, id));
        });

        admin.MapPut("/supplier-quotes/{id:int}", async (Database db, int id, UpdateSupplierQuoteRequest request) =>
        {
            if (request.Quote is null) return Results.Problem("The quote is required.", statusCode: 400);
            if (Validate(request.Quote) is { } error) return Results.Problem(error, statusCode: 400);

            await using var connection = await db.OpenAsync();
            var updated = await connection.ExecuteAsync(
                """
                UPDATE supplier_quotes SET supplier = @Supplier, amount = @Amount, valid_until = @ValidUntil, file_name = @FileName, note = @Note, version = version + 1
                WHERE id = @id AND version = @Version
                """,
                Parameters(request.Quote, new { id, request.Version }));
            if (updated == 0) return await ExistsAsync(connection, id) ? Conflict() : Results.NotFound();
            return Results.Ok(await FindAsync(connection, id));
        });

        admin.MapDelete("/supplier-quotes/{id:int}", async (Database db, int id, int version) =>
        {
            await using var connection = await db.OpenAsync();
            if (await connection.ExecuteAsync("DELETE FROM supplier_quotes WHERE id = @id AND version = @version", new { id, version }) > 0) return Results.NoContent();
            return await ExistsAsync(connection, id) ? Conflict() : Results.NotFound();
        });
    }

    private static string? Validate(SaveSupplierQuoteRequest? request) => request switch
    {
        null => "The request is required.",
        _ when string.IsNullOrWhiteSpace(request.Supplier) || request.Supplier.Trim().Length > MaxSupplier => "The supplier is required and at most 200 characters.",
        _ when request.Amount <= 0 || !FollowUpRules.IsValidDecimal(request.Amount) => "The amount must be above 0 and at most 9 999 999,99 with at most two decimals.",
        _ when request.Note?.Trim().Length > MaxNote => "The note is too long.",
        _ when request.FileName is { } name && (name.Length > MaxFileName || name.Contains('/') || name.Contains('\\')) => "The file name is invalid.",
        _ => null,
    };

    private static object Parameters(SaveSupplierQuoteRequest request, object extra)
    {
        var parameters = new DynamicParameters(extra);
        parameters.AddDynamicParams(new
        {
            Supplier = request.Supplier.Trim(),
            request.Amount,
            ValidUntil = request.ValidUntil?.ToDateTime(TimeOnly.MinValue),
            FileName = string.IsNullOrWhiteSpace(request.FileName) ? null : request.FileName,
            Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
        });
        return parameters;
    }

    private static async Task<SupplierQuoteDto?> FindAsync(MySqlConnection connection, int id) =>
        (await connection.QuerySingleOrDefaultAsync<QuoteRow>($"{Select} WHERE id = @id", new { id }))?.ToDto();

    private static IResult Conflict() => Results.Problem("The supplier quote was changed by someone else.", statusCode: 409);

    private static Task<bool> ExistsAsync(MySqlConnection connection, int id) =>
        connection.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM supplier_quotes WHERE id = @id)", new { id });

    private static Task<bool> JobExistsAsync(MySqlConnection connection, int jobId) =>
        connection.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM jobs WHERE id = @jobId)", new { jobId });

    private sealed record QuoteRow(int Id, int JobId, string Supplier, decimal Amount, DateTime? ValidUntil, string? FileName, string? Note, int Version)
    {
        public SupplierQuoteDto ToDto() => new(Id, JobId, Supplier, Amount, ValidUntil is { } date ? DateOnly.FromDateTime(date) : null, FileName, Note, Version);
    }
}
