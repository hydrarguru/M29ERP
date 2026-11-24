using System.Reflection;
using Dapper;
using MySqlConnector;

namespace M29.Api.Db;

public static class Migrator
{
    private const string ResourcePrefix = "M29.Api.Db.Migrations.";

    public static void Run(MySqlConnection connection)
    {
        connection.Execute("CREATE TABLE IF NOT EXISTS schema_version (version INT PRIMARY KEY)");
        var applied = connection.Query<int>("SELECT version FROM schema_version").ToHashSet();

        foreach (var (version, fileName) in Scripts().Where(s => !applied.Contains(s.Version)))
        {
            // MariaDB commits DDL implicitly, so a failed script can leave a partial schema; the version row is only written on success.
            using var transaction = connection.BeginTransaction();
            connection.Execute(ReadScript(fileName), transaction: transaction);
            connection.Execute("INSERT INTO schema_version (version) VALUES (@version)", new { version }, transaction);
            transaction.Commit();
        }
    }

    public static string ReadScript(string fileName)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourcePrefix + fileName)
            ?? throw new InvalidOperationException($"Migration script {fileName} not found.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static IEnumerable<(int Version, string FileName)> Scripts() =>
        Assembly.GetExecutingAssembly().GetManifestResourceNames()
            .Where(name => name.StartsWith(ResourcePrefix, StringComparison.Ordinal) && name.EndsWith(".sql", StringComparison.Ordinal))
            .Select(name => name[ResourcePrefix.Length..])
            .Select(fileName => (int.Parse(fileName[..4]), fileName))
            .OrderBy(script => script.Item1);
}
