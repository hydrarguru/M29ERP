using M29.Contracts;

namespace M29.Api.Files;

public static class BrowseEndpoints
{
    public static void MapBrowseEndpoints(this IEndpointRouteBuilder api)
    {
        api.MapGet("/browse", (IFileStore store, string? path) =>
            InRoot(path, allowRoot: true, async full =>
                Results.Ok((await store.ListAsync(full))
                    .OrderByDescending(i => i.IsFolder)
                    .Select(i => new StorageItemDto(i.Name, i.IsFolder, i.Size, i.ModifiedUtc))
                    .ToList())));

        api.MapGet("/browse/file", (IFileStore store, string? path) =>
            InRoot(path, allowRoot: false, async full =>
                await store.OpenReadAsync(full) is { } stream
                    ? Results.File(stream, "application/octet-stream", full[(full.LastIndexOf('/') + 1)..])
                    : Results.NotFound()));
    }

    private static async Task<IResult> InRoot(string? path, bool allowRoot, Func<string, Task<IResult>> action)
    {
        var segments = (path ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Any(s => !FileEndpoints.IsPlainName(s)) || (segments.Length == 0 && !allowRoot)) return FileEndpoints.BadName();

        try
        {
            return await action(string.Join('/', [FolderNames.Root, .. segments]));
        }
        catch (FileStoreException)
        {
            return Results.Problem("The file server is not available.", statusCode: 502);
        }
    }
}
