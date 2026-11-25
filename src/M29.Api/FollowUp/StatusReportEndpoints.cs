using M29.Api.Customers;
using M29.Api.Db;
using M29.Api.Files;
using M29.Api.Jobs;
using M29.Api.TimeEntries;
using M29.Contracts;

namespace M29.Api.FollowUp;

public static class StatusReportEndpoints
{
    public const long MaxImageBytes = 100L * 1024 * 1024;

    public static void MapStatusReportEndpoints(this IEndpointRouteBuilder api) =>
        api.MapPost("/jobs/{jobId:int}/status-reports/pdf", async (Database db, JobFolders folders, IFileStore store, TimeProvider time, int jobId, StatusReportRequest request) =>
        {
            await using var connection = await db.OpenAsync();
            if (await JobEndpoints.FindAsync(connection, jobId) is not { } job) return Results.NotFound();
            if (StatusReportPdf.Choose(await StatusEntryEndpoints.ForJobAsync(connection, jobId), request.EntryIds ?? []) is not { } chosen)
            {
                return Results.Problem("Select at least one status entry of this job.", statusCode: 400);
            }

            var customer = (await CustomerEndpoints.FindAsync(connection, job.CustomerId))!;
            var today = TimeEntryEndpoints.Today(time);
            try
            {
                var imagesPath = await folders.EnsureSubfolderAsync(customer.Number, customer.Name, job.Number, job.Title, FileFolder.Reports, StatusEntryEndpoints.ImagesFolder);
                var wanted = chosen.SelectMany(e => e.Images).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var imageBytes = (await store.ListAsync(imagesPath)).Where(i => wanted.Contains(i.Name)).Sum(i => i.Size);
                if (imageBytes > MaxImageBytes) return Results.Problem("The selected entries have more than 100 MB of images. Select fewer entries.", statusCode: 400);

                var entries = new List<ReportEntry>();
                foreach (var entry in chosen) entries.Add(new ReportEntry(entry.Date, entry.AuthorName, entry.Text, await ReadImagesAsync(store, imagesPath, entry.Images)));

                var pdf = StatusReportPdf.Render(job, customer, entries, today);
                var reportsPath = await folders.EnsureAsync(customer.Number, customer.Name, job.Number, job.Title, FileFolder.Reports);
                var name = await SaveAsync(store, reportsPath, $"Lägesrapport {job.Number} {today:yyyy-MM-dd}.pdf", pdf);
                return Results.File(pdf, "application/pdf", name);
            }
            catch (FileStoreException)
            {
                return Results.Problem("The file server is not available.", statusCode: 502);
            }
        });

    private static async Task<IReadOnlyList<byte[]?>> ReadImagesAsync(IFileStore store, string path, IReadOnlyList<string> names)
    {
        var images = new List<byte[]?>();
        foreach (var name in names)
        {
            if (await store.OpenReadAsync($"{path}/{name}") is not { } stream)
            {
                images.Add(null);
                continue;
            }

            await using (stream)
            {
                using var copy = new MemoryStream();
                await stream.CopyToAsync(copy);
                images.Add(copy.ToArray());
            }
        }

        return images;
    }

    private static async Task<string> SaveAsync(IFileStore store, string path, string name, byte[] pdf)
    {
        var taken = (await store.ListAsync(path)).Select(i => i.Name).ToList();
        while (true)
        {
            var unique = FileRules.Unique(name, taken);
            using var content = new MemoryStream(pdf);
            if (await store.TryCreateAsync($"{path}/{unique}", content)) return unique;
            taken.Add(unique);
        }
    }
}
