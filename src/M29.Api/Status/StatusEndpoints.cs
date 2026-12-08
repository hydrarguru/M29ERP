using Dapper;
using M29.Api.Db;
using M29.Contracts;
using MySqlConnector;

namespace M29.Api.Status;

public static class StatusEndpoints
{
    public static void MapStatusEndpoints(this IEndpointRouteBuilder api)
    {
        api.MapGet("/status/storage", async (StorageStatus status) =>
            Results.Ok(new StorageStatusDto(status.IsConfigured && await status.IsOnlineAsync(), status.IsConfigured)));

        api.MapGet("/status/database", async (Database db) =>
        {
            try
            {
                await using var connection = await db.OpenAsync();
                return Results.Ok(new DatabaseStatusDto(await connection.ExecuteScalarAsync<int>("SELECT 1") == 1));
            }
            catch (MySqlException)
            {
                return Results.Ok(new DatabaseStatusDto(false));
            }
        });
    }
}
