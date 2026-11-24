using MySqlConnector;

namespace M29.Api.Db;

public static class DuplicateKey
{
    public static bool Is(MySqlException exception) => exception.ErrorCode == MySqlErrorCode.DuplicateKeyEntry;
}
