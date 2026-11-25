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

    // InnoDB picks one victim when transactions lock rows in opposite orders; the victim is rolled back and is safe to run again.
    public static async Task<T> RetryDeadlockAsync<T>(Func<Task<T>> action, int attempts = 10)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await action();
            }
            catch (MySqlException e) when (attempt < attempts && e.ErrorCode == MySqlErrorCode.LockDeadlock)
            {
                await Task.Delay(Random.Shared.Next(5, 25 * attempt));
            }
        }
    }
}
