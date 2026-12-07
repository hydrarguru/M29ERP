using System.Security.Claims;
using Dapper;
using M29.Api.Auth;
using M29.Api.Customers;
using M29.Api.Db;
using M29.Api.Files;
using M29.Api.FollowUp;
using M29.Api.Jobs;
using M29.Api.Settings;
using M29.Contracts;
using MySqlConnector;

namespace M29.Api.Offers;

public static class OfferEndpoints
{
    public const int MaxRows = 200;
    public const int MaxTermDays = 365;
    public const int MaxDescription = 500;
    public const int MaxNote = 10_000;
    public const decimal MaxMarkupPercent = 1000m;
    private const decimal MaxColumnValue = 9_999_999.99m;
    private const decimal MaxAmount = 9_999_999_999.99m;

    private const string SelectOffers =
        """
        SELECT o.id, o.job_id AS JobId, o.version_no AS VersionNo, o.status, o.note, o.created_at AS CreatedAt,
               o.sent_at AS SentAt, o.version, o.valid_days AS ValidDays, o.payment_days AS PaymentDays, o.vat_percent AS VatPercent
        FROM offers o
        """;

    private const string SelectRows =
        """
        SELECT r.offer_id AS OfferId, r.kind, r.description, r.quantity, r.price, r.markup_percent AS MarkupPercent, r.supplier_quote_id AS SupplierQuoteId, r.vat_percent AS VatPercent
        FROM offer_rows r JOIN offers o ON o.id = r.offer_id
        """;

    public static void MapOfferEndpoints(this IEndpointRouteBuilder api)
    {
        api.MapGet("/jobs/{jobId:int}/offers", async (Database db, ClaimsPrincipal user, int jobId) =>
        {
            await using var connection = await db.OpenAsync();
            if (!await JobExistsAsync(connection, jobId)) return Results.NotFound();
            return Results.Ok(await QueryAsync(connection, "o.job_id = @jobId", new { jobId }, ShowCost(user)));
        });

        api.MapPost("/jobs/{jobId:int}/offers", async (Database db, TimeProvider time, int jobId, CreateOfferRequest request) =>
        {
            await using var connection = await db.OpenAsync();
            if (!await JobExistsAsync(connection, jobId)) return Results.NotFound();
            var source = request.CopyFromOfferId is { } sourceId ? await FindAsync(connection, sourceId, showCost: true) : null;
            if (request.CopyFromOfferId is not null && source?.JobId != jobId) return Results.Problem("The offer to copy belongs to another job.", statusCode: 400);

            var settings = await SettingsStore.GetAsync(connection);
            var id = await DuplicateKey.RetryAsync(async () =>
            {
                await using var transaction = await connection.BeginTransactionAsync();
                var offerId = await connection.ExecuteScalarAsync<int>(
                    """
                    INSERT INTO offers (job_id, version_no, note, created_at, valid_days, payment_days, vat_percent)
                    SELECT @jobId, COALESCE(MAX(version_no), 0) + 1, @Note, @CreatedAt, @ValidDays, @PaymentDays, @VatPercent FROM offers WHERE job_id = @jobId;
                    SELECT LAST_INSERT_ID();
                    """,
                    new
                    {
                        jobId,
                        source?.Note,
                        CreatedAt = time.GetUtcNow().UtcDateTime,
                        ValidDays = source?.ValidDays ?? settings.ValidDays,
                        PaymentDays = source?.PaymentDays ?? settings.PaymentDays,
                        VatPercent = source?.VatPercent ?? settings.VatPercent,
                    }, transaction);
                if (source is not null)
                {
                    await connection.ExecuteAsync(
                        """
                        INSERT INTO offer_rows (offer_id, position, kind, description, quantity, price, markup_percent, supplier_quote_id, vat_percent)
                        SELECT @offerId, position, kind, description, quantity, price, markup_percent, supplier_quote_id, vat_percent FROM offer_rows WHERE offer_id = @sourceId
                        """,
                        new { offerId, sourceId = source.Id }, transaction);
                }

                await transaction.CommitAsync();
                return offerId;
            });
            return Results.Created($"/api/offers/{id}", await FindAsync(connection, id, showCost: true));
        }).RequireAuthorization(AuthSetup.AdminPolicy);

        var offers = api.MapGroup("/offers");

        offers.MapGet("/{id:int}", async (Database db, ClaimsPrincipal user, int id) =>
        {
            await using var connection = await db.OpenAsync();
            return await FindAsync(connection, id, ShowCost(user)) is { } offer ? Results.Ok(offer) : Results.NotFound();
        });

        offers.MapPut("/{id:int}", async (Database db, int id, UpdateOfferRequest request) =>
        {
            var rows = request.Rows ?? [];
            if (Validate(request.Note, rows, request.ValidDays, request.PaymentDays) is { } error) return Results.Problem(error, statusCode: 400);

            await using var connection = await db.OpenAsync();
            if (!await QuotesBelongToOfferJobAsync(connection, id, rows)) return Results.Problem("Unknown supplier quote.", statusCode: 400);

            await using var transaction = await connection.BeginTransactionAsync();
            var updated = await connection.ExecuteAsync(
                "UPDATE offers SET note = @Note, valid_days = @ValidDays, payment_days = @PaymentDays, version = version + 1 WHERE id = @id AND version = @Version AND status = 'Draft'",
                new { id, Note = Blank(request.Note), request.Version, request.ValidDays, request.PaymentDays }, transaction);
            if (updated == 0) return await ExistsAsync(connection, id, transaction) ? DraftConflict() : Results.NotFound();

            await connection.ExecuteAsync("DELETE FROM offer_rows WHERE offer_id = @id", new { id }, transaction);
            await connection.ExecuteAsync(
                """
                INSERT INTO offer_rows (offer_id, position, kind, description, quantity, price, markup_percent, supplier_quote_id, vat_percent)
                VALUES (@OfferId, @Position, @Kind, @Description, @Quantity, @Price, @MarkupPercent, @SupplierQuoteId, @VatPercent)
                """,
                rows.Select((row, position) => new
                {
                    OfferId = id,
                    Position = position,
                    row.Kind,
                    Description = row.Description.Trim(),
                    row.Quantity,
                    row.Price,
                    MarkupPercent = row.Kind == OfferRowKind.Material ? row.MarkupPercent : 0m,
                    row.SupplierQuoteId,
                    row.VatPercent,
                }), transaction);
            await transaction.CommitAsync();
            return Results.Ok(await FindAsync(connection, id, showCost: true));
        }).RequireAuthorization(AuthSetup.AdminPolicy);

        offers.MapGet("/{id:int}/pdf", async (Database db, TimeProvider time, int id) =>
        {
            await using var connection = await db.OpenAsync();
            return await RenderPdfAsync(connection, id, time) is { } pdf ? Results.File(pdf.Content, "application/pdf", pdf.FileName) : Results.NotFound();
        });

        offers.MapPost("/{id:int}/status", async (Database db, TimeProvider time, JobFolders folders, IFileStore store, ILoggerFactory loggers, int id, SetOfferStatusRequest request) =>
        {
            if (!OfferStatus.All.Contains(request.Status)) return Results.Problem("Unknown status.", statusCode: 400);

            await using var connection = await db.OpenAsync();
            try
            {
                var updated = await DuplicateKey.RetryDeadlockAsync(async () =>
                {
                    await using var transaction = await connection.BeginTransactionAsync();
                    var rows = await connection.ExecuteAsync(
                        """
                        UPDATE offers SET status = @Status, version = version + 1,
                            sent_at = IF(@Status = 'Sent', COALESCE(sent_at, @Now), sent_at)
                        WHERE id = @id AND version = @Version
                        """,
                        new { id, request.Status, request.Version, Now = time.GetUtcNow().UtcDateTime }, transaction);
                    if (rows > 0 && request.Status == OfferStatus.Approved)
                    {
                        var jobId = await connection.ExecuteScalarAsync<int>("SELECT job_id FROM offers WHERE id = @id", new { id }, transaction);
                        await JobEndpoints.MoveToApprovedColumnAsync(connection, transaction, jobId);
                    }

                    await transaction.CommitAsync();
                    return rows;
                });
                if (updated == 0) return await ExistsAsync(connection, id) ? Results.Problem("The offer was changed by someone else.", statusCode: 409) : Results.NotFound();
            }
            catch (MySqlException e) when (DuplicateKey.Is(e))
            {
                return Results.Problem("Another offer for this job is already approved.", statusCode: 409);
            }

            if (request.Status == OfferStatus.Sent) await StorePdfAsync(connection, id, time, folders, store, loggers.CreateLogger("M29.Api.Offers"));
            return Results.Ok(await FindAsync(connection, id, showCost: true));
        }).RequireAuthorization(AuthSetup.AdminPolicy);

        offers.MapDelete("/{id:int}", async (Database db, int id, int version) =>
        {
            await using var connection = await db.OpenAsync();
            var deleted = await connection.ExecuteAsync("DELETE FROM offers WHERE id = @id AND version = @version AND status = 'Draft'", new { id, version });
            if (deleted > 0) return Results.NoContent();
            return await ExistsAsync(connection, id) ? DraftConflict() : Results.NotFound();
        }).RequireAuthorization(AuthSetup.AdminPolicy);
    }

    private static async Task<RenderedPdf?> RenderPdfAsync(MySqlConnection connection, int id, TimeProvider time)
    {
        if (await FindAsync(connection, id, showCost: false) is not { } offer) return null;
        var job = (await JobEndpoints.FindAsync(connection, offer.JobId))!;
        var customer = (await CustomerEndpoints.FindAsync(connection, job.CustomerId))!;
        var date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(offer.SentAt is { } sentAt ? new DateTimeOffset(sentAt) : time.GetUtcNow(), JobNumber.Stockholm).DateTime);
        var company = CompanyInfo.From(await SettingsStore.GetAsync(connection)) with { Logo = (await LogoStore.GetAsync(connection))?.Content };
        var extraWorks = await ExtraWorkEndpoints.ApprovedAsync(connection, offer.JobId);
        return new RenderedPdf(OfferPdf.Render(offer, job, customer, date, company, extraWorks), $"Offert {job.Number} v{offer.VersionNo}.pdf", job, customer);
    }

    private static async Task StorePdfAsync(MySqlConnection connection, int id, TimeProvider time, JobFolders folders, IFileStore store, ILogger logger)
    {
        try
        {
            if (await RenderPdfAsync(connection, id, time) is not { } pdf) return;
            var path = await folders.EnsureAsync(pdf.Customer.Number, pdf.Customer.Name, pdf.Job.Number, pdf.Job.Title, FileFolder.Offers);
            await store.SaveUniqueAsync(path, pdf.FileName, pdf.Content);
        }
        catch (FileStoreException e)
        {
            logger.LogWarning(e, "Could not save the PDF of offer {OfferId} in the offers folder.", id);
        }
    }

    public static OfferDto ToDto(OfferRecord offer, IEnumerable<OfferRowRecord> rows, bool showCost)
    {
        var dtoRows = rows.Select(row =>
        {
            var unitPrice = OfferMath.UnitPrice(row.Kind, row.Price, row.MarkupPercent);
            var showRowCost = showCost && row.Kind == OfferRowKind.Material;
            return new OfferRowDto(row.Kind, row.Description, row.Quantity,
                showRowCost ? row.Price : null, showRowCost ? row.MarkupPercent : null,
                unitPrice, OfferMath.Amount(row.Quantity, unitPrice), showRowCost ? row.SupplierQuoteId : null, row.VatPercent);
        }).ToList();
        var (subtotal, vat, total) = OfferMath.Totals(dtoRows.Select(r => (r.Amount, r.VatPercent)));
        return new OfferDto(offer.Id, offer.JobId, offer.VersionNo, offer.Status, offer.Note,
            DateTime.SpecifyKind(offer.CreatedAt, DateTimeKind.Utc),
            offer.SentAt is { } sentAt ? DateTime.SpecifyKind(sentAt, DateTimeKind.Utc) : null,
            dtoRows, subtotal, vat, total, offer.Version, offer.ValidDays, offer.PaymentDays, offer.VatPercent);
    }

    public static async Task<OfferDto?> FindAsync(MySqlConnection connection, int id, bool showCost) =>
        (await QueryAsync(connection, "o.id = @id", new { id }, showCost)).SingleOrDefault();

    public static bool ShowCost(ClaimsPrincipal user) => user.IsInRole(Roles.Admin);

    private static async Task<List<OfferDto>> QueryAsync(MySqlConnection connection, string filter, object parameters, bool showCost)
    {
        var offers = await connection.QueryAsync<OfferRecord>($"{SelectOffers} WHERE {filter} ORDER BY o.version_no", parameters);
        var rows = (await connection.QueryAsync<OfferRowRecord>($"{SelectRows} WHERE {filter} ORDER BY r.position", parameters)).ToLookup(r => r.OfferId);
        return offers.Select(o => ToDto(o, rows[o.Id], showCost)).ToList();
    }

    private static string? Validate(string? note, IReadOnlyList<SaveOfferRowRequest> rows, int validDays, int paymentDays)
    {
        if (validDays is < 1 or > MaxTermDays) return "Validity must be between 1 and 365 days.";
        if (paymentDays is < 1 or > MaxTermDays) return "Payment terms must be between 1 and 365 days.";
        if (note?.Length > MaxNote) return "The note is too long.";
        if (rows.Count > MaxRows) return "Too many rows.";
        foreach (var row in rows)
        {
            if (row is null) return "Rows cannot be null.";
            if (row.Kind is not (OfferRowKind.Material or OfferRowKind.Labour)) return "Unknown row kind.";
            if (string.IsNullOrWhiteSpace(row.Description) || row.Description.Trim().Length > MaxDescription) return "Each row needs a description of at most 500 characters.";
            if (row.Quantity <= 0 || row.Quantity > MaxColumnValue) return "Quantity is out of range.";
            if (row.Price < 0 || row.Price > MaxColumnValue) return "Price is out of range.";
            if (row.MarkupPercent < 0 || row.MarkupPercent > MaxMarkupPercent) return "Markup is out of range.";
            if (row.VatPercent is < 0 or > 100) return "VAT is out of range.";
            if (new[] { row.Quantity, row.Price, row.MarkupPercent, row.VatPercent }.Any(v => v != OfferMath.Round(v))) return "Values can have at most two decimals.";
            if (OfferMath.Amount(row.Quantity, OfferMath.UnitPrice(row.Kind, row.Price, row.MarkupPercent)) > MaxAmount) return "Row amount is too large.";
            if (row.SupplierQuoteId is not null && row.Kind != OfferRowKind.Material) return "Only material rows can have a supplier quote.";
        }

        return null;
    }

    private static async Task<bool> QuotesBelongToOfferJobAsync(MySqlConnection connection, int offerId, IReadOnlyList<SaveOfferRowRequest> rows)
    {
        var ids = rows.Where(r => r.SupplierQuoteId is not null).Select(r => r.SupplierQuoteId!.Value).Distinct().ToList();
        if (ids.Count == 0) return true;
        var found = await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM supplier_quotes WHERE id IN @ids AND job_id = (SELECT job_id FROM offers WHERE id = @offerId)", new { ids, offerId });
        return found == ids.Count;
    }

    private static IResult DraftConflict() => Results.Problem("The offer was changed by someone else or is no longer a draft.", statusCode: 409);

    private static Task<bool> JobExistsAsync(MySqlConnection connection, int jobId) =>
        connection.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM jobs WHERE id = @jobId)", new { jobId });

    private static Task<bool> ExistsAsync(MySqlConnection connection, int id, MySqlTransaction? transaction = null) =>
        connection.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM offers WHERE id = @id)", new { id }, transaction);

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private sealed record RenderedPdf(byte[] Content, string FileName, JobDto Job, CustomerDto Customer);

    public sealed record OfferRecord(int Id, int JobId, int VersionNo, string Status, string? Note, DateTime CreatedAt, DateTime? SentAt, int Version, int ValidDays, int PaymentDays, decimal VatPercent);

    public sealed record OfferRowRecord(int OfferId, string Kind, string Description, decimal Quantity, decimal Price, decimal MarkupPercent, int? SupplierQuoteId, decimal VatPercent);
}
