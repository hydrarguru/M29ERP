using Dapper;
using M29.Api.Db;
using M29.Contracts;

namespace M29.Api.Files;

public static class LinkEndpoints
{
    private const int MaxUrl = 2000;
    private const int MaxDescription = 200;

    private const string Select = "SELECT id, job_id AS JobId, url, description, created_at AS CreatedAt FROM job_links";

    public static void MapLinkEndpoints(this IEndpointRouteBuilder api)
    {
        api.MapGet("/jobs/{jobId:int}/links", async (Database db, int jobId) =>
        {
            await using var connection = await db.OpenAsync();
            if (!await JobExistsAsync(connection, jobId)) return Results.NotFound();
            var rows = await connection.QueryAsync<JobLinkDto>($"{Select} WHERE job_id = @jobId ORDER BY id", new { jobId });
            return Results.Ok(rows.Select(Utc).ToList());
        });

        api.MapPost("/jobs/{jobId:int}/links", async (Database db, TimeProvider time, int jobId, SaveJobLinkRequest request) =>
        {
            var url = request.Url?.Trim() ?? "";
            var description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
            if (!IsWebAddress(url)) return Results.Problem("The link must be an http or https address of at most 2000 characters.", statusCode: 400);
            if (description?.Length > MaxDescription) return Results.Problem("The description is too long.", statusCode: 400);

            await using var connection = await db.OpenAsync();
            if (!await JobExistsAsync(connection, jobId)) return Results.NotFound();
            var id = await connection.ExecuteScalarAsync<int>(
                """
                INSERT INTO job_links (job_id, url, description, created_at) VALUES (@jobId, @url, @description, @createdAt);
                SELECT LAST_INSERT_ID();
                """, new { jobId, url, description, createdAt = time.GetUtcNow().UtcDateTime });
            var created = await connection.QuerySingleAsync<JobLinkDto>($"{Select} WHERE id = @id", new { id });
            return Results.Created($"/api/links/{id}", Utc(created));
        });

        api.MapDelete("/links/{id:int}", async (Database db, int id) =>
        {
            await using var connection = await db.OpenAsync();
            return await connection.ExecuteAsync("DELETE FROM job_links WHERE id = @id", new { id }) > 0 ? Results.NoContent() : Results.NotFound();
        });
    }

    private static bool IsWebAddress(string url) =>
        url.Length is > 0 and <= MaxUrl
        && Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && uri.Scheme is "http" or "https";

    private static JobLinkDto Utc(JobLinkDto link) => link with { CreatedAt = DateTime.SpecifyKind(link.CreatedAt, DateTimeKind.Utc) };

    private static Task<bool> JobExistsAsync(MySqlConnector.MySqlConnection connection, int jobId) =>
        connection.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM jobs WHERE id = @jobId)", new { jobId });
}
