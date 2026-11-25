using M29.Api.Customers;
using M29.Api.Db;
using M29.Api.Jobs;
using M29.Contracts;

namespace M29.Api.Files;

public static class FileEndpoints
{
    public static void MapFileEndpoints(this IEndpointRouteBuilder api)
    {
        var files = api.MapGroup("/jobs/{jobId:int}/files/{folder}");

        files.MapGet("/", (Database db, JobFolders folders, IFileStore store, int jobId, string folder) =>
            WithFolderAsync(db, folders, jobId, folder, async path =>
                Results.Ok((await store.ListAsync(path)).Where(i => !i.IsFolder).Select(ToDto).ToList())));

        files.MapPost("/", (Database db, JobFolders folders, IFileStore store, TimeProvider time, int jobId, string folder, IFormFile file) =>
            WithFolderAsync(db, folders, jobId, folder, async path =>
            {
                var name = FileRules.SafeName(file.FileName);
                if (FileRules.Validate(folder, name, file.Length) is { } error) return Results.Problem(error, statusCode: 400);

                var existing = (await store.ListAsync(path)).Select(i => i.Name);
                var uniqueName = FileRules.Unique(name, existing);
                await using var content = file.OpenReadStream();
                await store.WriteAsync($"{path}/{uniqueName}", content);
                return Results.Created(string.Empty, new FileDto(uniqueName, file.Length, time.GetUtcNow().UtcDateTime, null, null, null));
            })).DisableAntiforgery();

        files.MapGet("/{name}", (Database db, JobFolders folders, IFileStore store, int jobId, string folder, string name) =>
            IsPlainName(name)
                ? WithFolderAsync(db, folders, jobId, folder, async path =>
                    await store.OpenReadAsync($"{path}/{name}") is { } stream
                        ? Results.File(stream, "application/octet-stream", name)
                        : Results.NotFound())
                : Task.FromResult(BadName()));

        files.MapDelete("/{name}", (Database db, JobFolders folders, IFileStore store, int jobId, string folder, string name) =>
            IsPlainName(name)
                ? WithFolderAsync(db, folders, jobId, folder, async path =>
                    await store.DeleteAsync($"{path}/{name}") ? Results.NoContent() : Results.NotFound())
                : Task.FromResult(BadName()));
    }

    private static async Task<IResult> WithFolderAsync(Database db, JobFolders folders, int jobId, string folder, Func<string, Task<IResult>> action)
    {
        if (!FileFolder.All.Contains(folder)) return Results.NotFound();

        await using var connection = await db.OpenAsync();
        if (await JobEndpoints.FindAsync(connection, jobId) is not { } job) return Results.NotFound();
        var customer = (await CustomerEndpoints.FindAsync(connection, job.CustomerId))!;

        try
        {
            return await action(await folders.EnsureAsync(customer.Number, customer.Name, job.Number, job.Title, folder));
        }
        catch (FileStoreException)
        {
            return Results.Problem("The file server is not available.", statusCode: 502);
        }
    }

    private static bool IsPlainName(string name) => name is not ("" or "." or "..") && name.IndexOfAny(['/', '\\']) < 0;

    private static IResult BadName() => Results.Problem("Invalid file name.", statusCode: 400);

    private static FileDto ToDto(StoredItem item) => new(item.Name, item.Size, item.ModifiedUtc, null, null, null);
}
