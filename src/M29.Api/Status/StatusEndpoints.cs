using M29.Contracts;

namespace M29.Api.Status;

public static class StatusEndpoints
{
    public static void MapStatusEndpoints(this IEndpointRouteBuilder api) =>
        api.MapGet("/status/storage", async (StorageStatus status) =>
            Results.Ok(new StorageStatusDto(status.IsConfigured && await status.IsOnlineAsync(), status.IsConfigured)));
}
