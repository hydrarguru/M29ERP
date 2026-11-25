using Dapper;
using M29.Api.Customers;
using M29.Api.Db;
using M29.Api.Jobs;
using M29.Contracts;
using MySqlConnector;

namespace M29.Api.Files;

public static class FileEndpoints
{
    public static void MapFileEndpoints(this IEndpointRouteBuilder api)
    {
        var files = api.MapGroup("/jobs/{jobId:int}/files/{folder}");

        files.MapGet("/", (Database db, JobFolders folders, IFileStore store, int jobId, string folder) =>
            WithFolderAsync(db, folders, jobId, folder, async (path, connection) =>
            {
                var mails = folder == FileFolder.Mail ? await MailsAsync(connection, jobId) : [];
                return Results.Ok((await store.ListAsync(path)).Where(i => !i.IsFolder).Select(i => ToDto(i, mails.GetValueOrDefault(i.Name))).ToList());
            }));

        files.MapPost("/", (Database db, JobFolders folders, IFileStore store, TimeProvider time, int jobId, string folder, IFormFile file) =>
            WithFolderAsync(db, folders, jobId, folder, async (path, connection) =>
            {
                var name = FileRules.SafeName(file.FileName);
                if (FileRules.Validate(folder, name, file.Length) is { } error) return Results.Problem(error, statusCode: 400);

                MailInfo? mail = null;
                if (folder == FileFolder.Mail)
                {
                    try
                    {
                        await using var probe = file.OpenReadStream();
                        mail = MailMetadata.Read(name, probe);
                    }
                    catch (InvalidDataException)
                    {
                        return Results.Problem("The file is not a readable mail message.", statusCode: 400);
                    }
                }

                var taken = (await store.ListAsync(path)).Select(i => i.Name).ToList();
                string uniqueName;
                while (true)
                {
                    uniqueName = FileRules.Unique(name, taken);
                    await using var content = file.OpenReadStream();
                    if (await store.TryCreateAsync($"{path}/{uniqueName}", content)) break;
                    taken.Add(uniqueName);
                }

                if (mail is not null)
                {
                    await connection.ExecuteAsync(
                        """
                        INSERT INTO job_mails (job_id, file_name, subject, sender, sent_at) VALUES (@jobId, @uniqueName, @Subject, @Sender, @SentAtUtc)
                        ON DUPLICATE KEY UPDATE subject = VALUES(subject), sender = VALUES(sender), sent_at = VALUES(sent_at)
                        """, new { jobId, uniqueName, mail.Subject, mail.Sender, mail.SentAtUtc });
                }

                return Results.Created(string.Empty, new FileDto(uniqueName, file.Length, time.GetUtcNow().UtcDateTime, mail?.Subject, mail?.Sender, mail?.SentAtUtc));
            })).DisableAntiforgery();

        files.MapGet("/{name}", (Database db, JobFolders folders, IFileStore store, int jobId, string folder, string name) =>
            IsPlainName(name)
                ? WithFolderAsync(db, folders, jobId, folder, async (path, _) =>
                    await store.OpenReadAsync($"{path}/{name}") is { } stream
                        ? Results.File(stream, "application/octet-stream", name)
                        : Results.NotFound())
                : Task.FromResult(BadName()));

        files.MapDelete("/{name}", (Database db, JobFolders folders, IFileStore store, int jobId, string folder, string name) =>
            IsPlainName(name)
                ? WithFolderAsync(db, folders, jobId, folder, async (path, connection) =>
                {
                    if ((await store.ListAsync(path)).Any(i => i.IsFolder && i.Name == name)) return Results.NotFound();
                    if (!await store.DeleteAsync($"{path}/{name}")) return Results.NotFound();
                    await connection.ExecuteAsync("DELETE FROM job_mails WHERE job_id = @jobId AND file_name = @name", new { jobId, name });
                    return Results.NoContent();
                })
                : Task.FromResult(BadName()));
    }

    private static async Task<IResult> WithFolderAsync(Database db, JobFolders folders, int jobId, string folder, Func<string, MySqlConnection, Task<IResult>> action)
    {
        if (!FileFolder.All.Contains(folder)) return Results.NotFound();

        await using var connection = await db.OpenAsync();
        if (await JobEndpoints.FindAsync(connection, jobId) is not { } job) return Results.NotFound();
        var customer = (await CustomerEndpoints.FindAsync(connection, job.CustomerId))!;

        try
        {
            return await action(await folders.EnsureAsync(customer.Number, customer.Name, job.Number, job.Title, folder), connection);
        }
        catch (FileStoreException)
        {
            return Results.Problem("The file server is not available.", statusCode: 502);
        }
    }

    internal static bool IsPlainName(string name) => name is not ("" or "." or "..") && name.IndexOfAny(['/', '\\']) < 0;

    internal static IResult BadName() => Results.Problem("Invalid file name.", statusCode: 400);

    private static async Task<Dictionary<string, MailRow>> MailsAsync(MySqlConnection connection, int jobId) =>
        (await connection.QueryAsync<MailRow>(
            "SELECT file_name AS FileName, subject, sender, sent_at AS SentAt FROM job_mails WHERE job_id = @jobId", new { jobId }))
        .ToDictionary(m => m.FileName, StringComparer.OrdinalIgnoreCase);

    private static FileDto ToDto(StoredItem item, MailRow? mail) =>
        new(item.Name, item.Size, item.ModifiedUtc, mail?.Subject, mail?.Sender,
            mail?.SentAt is { } sentAt ? DateTime.SpecifyKind(sentAt, DateTimeKind.Utc) : null);

    private sealed record MailRow(string FileName, string Subject, string Sender, DateTime? SentAt);
}
