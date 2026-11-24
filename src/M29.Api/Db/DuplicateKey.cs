using MySqlConnector;

namespace M29.Api.Db;

public static class DuplicateKey
{
    public static bool Is(MySqlException exception) => exception.ErrorCode == MySqlErrorCode.DuplicateKeyEntry;

    // Sequence numbers are taken as MAX()+1, so two concurrent inserts can collide on the unique index or deadlock on its gap lock; both are safe to retry.
    public static async Task<T> RetryAsync<T>(Func<Task<T>> insert, int attempts = 5)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await insert();
            }
            catch (MySqlException e) when (attempt < attempts && (Is(e) || e.ErrorCode == MySqlErrorCode.LockDeadlock))
            {
                await Task.Delay(Random.Shared.Next(5, 25 * attempt));
            }
        }
    }
}
