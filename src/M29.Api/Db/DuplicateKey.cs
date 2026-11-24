using MySqlConnector;

namespace M29.Api.Db;

public static class DuplicateKey
{
    public static bool Is(MySqlException exception) => exception.ErrorCode == MySqlErrorCode.DuplicateKeyEntry;

    // Sequence numbers are read as MAX()+1 before the insert, so concurrent creates can pick the same number; InnoDB then rejects the losers with a duplicate key or, when three or more collide, a deadlock. Both are safe to retry.
    public static async Task<T> RetryAsync<T>(Func<Task<T>> insert, int attempts = 10)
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
