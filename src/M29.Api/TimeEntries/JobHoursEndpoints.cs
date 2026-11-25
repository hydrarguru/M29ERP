using Dapper;
using M29.Api.Db;
using M29.Contracts;

namespace M29.Api.TimeEntries;

public static class JobHoursEndpoints
{
    // Approved ÄTA hours are added to ExtraHours in stage 5.
    private const decimal ExtraHours = 0m;

    public static void MapJobHoursEndpoints(this IEndpointRouteBuilder api)
    {
        api.MapGet("/jobs/hours", async (Database db, int? jobId) =>
        {
            await using var connection = await db.OpenAsync();
            var rows = await connection.QueryAsync<(int JobId, decimal ReportedHours, decimal? OfferedHours)>(
                """
                SELECT j.id, COALESCE(t.hours, 0), o.hours
                FROM jobs j
                LEFT JOIN (SELECT job_id, SUM(hours) AS hours FROM time_entries GROUP BY job_id) t ON t.job_id = j.id
                LEFT JOIN (
                    SELECT o.job_id, COALESCE(SUM(IF(r.kind = 'Labour', r.quantity, 0)), 0) AS hours
                    FROM offers o LEFT JOIN offer_rows r ON r.offer_id = o.id
                    WHERE o.status = 'Approved'
                    GROUP BY o.job_id
                ) o ON o.job_id = j.id
                WHERE @jobId IS NULL OR j.id = @jobId
                ORDER BY j.id
                """,
                new { jobId });
            return Results.Ok(rows.Select(r =>
            {
                var budget = TimeBudget.Budget(r.OfferedHours, ExtraHours);
                return new JobHoursDto(r.JobId, r.ReportedHours, r.OfferedHours, ExtraHours, budget, TimeBudget.Level(r.ReportedHours, budget));
            }));
        });
    }
}
