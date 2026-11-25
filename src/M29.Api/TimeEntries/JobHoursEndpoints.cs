using Dapper;
using M29.Api.Db;
using M29.Contracts;

namespace M29.Api.TimeEntries;

public static class JobHoursEndpoints
{
    public static void MapJobHoursEndpoints(this IEndpointRouteBuilder api)
    {
        api.MapGet("/jobs/hours", async (Database db, int? jobId) =>
        {
            await using var connection = await db.OpenAsync();
            var rows = await connection.QueryAsync<(int JobId, decimal ReportedHours, decimal? OfferedHours, decimal ExtraHours)>(
                """
                SELECT j.id, COALESCE(t.hours, 0), o.hours, COALESCE(e.hours, 0)
                FROM jobs j
                LEFT JOIN (SELECT job_id, SUM(hours) AS hours FROM time_entries GROUP BY job_id) t ON t.job_id = j.id
                LEFT JOIN (
                    SELECT o.job_id, COALESCE(SUM(IF(r.kind = 'Labour', r.quantity, 0)), 0) AS hours
                    FROM offers o LEFT JOIN offer_rows r ON r.offer_id = o.id
                    WHERE o.status = 'Approved'
                    GROUP BY o.job_id
                ) o ON o.job_id = j.id
                LEFT JOIN (SELECT job_id, SUM(hours) AS hours FROM job_extra_works WHERE status = 'Approved' GROUP BY job_id) e ON e.job_id = j.id
                WHERE @jobId IS NULL OR j.id = @jobId
                ORDER BY j.id
                """,
                new { jobId });
            return Results.Ok(rows.Select(r =>
            {
                var budget = TimeBudget.Budget(r.OfferedHours, r.ExtraHours);
                return new JobHoursDto(r.JobId, r.ReportedHours, r.OfferedHours, r.ExtraHours, budget, TimeBudget.Level(r.ReportedHours, budget));
            }));
        });
    }
}
