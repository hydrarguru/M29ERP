using Dapper;
using M29.Api.Auth;
using M29.Api.Db;
using Microsoft.Extensions.Configuration;
using MySqlConnector;

namespace M29.Api.Tests;

public class MigrationTests(ApiFixture fixture) : ApiTest(fixture)
{
    [Fact]
    public async Task Migrations_create_default_columns_in_order()
    {
        var names = await Fixture.QueryAsync<string>("SELECT name FROM board_columns ORDER BY position");

        Assert.Equal(["Förfrågan", "Offert skickad", "Godkänd", "Produktion", "Levererad", "Fakturerad"], names);
    }

    [Fact]
    public async Task Running_twice_is_a_no_op()
    {
        await using var connection = new MySqlConnection(Fixture.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);

        Migrator.Run(connection);

        Assert.Equal(6, await Fixture.QueryOneAsync<long>("SELECT COUNT(*) FROM board_columns"));
    }

    [Theory]
    [InlineData("job_extra_works")]
    [InlineData("job_claims")]
    [InlineData("job_status_entries")]
    [InlineData("job_status_images")]
    public async Task Follow_up_tables_exist(string table) =>
        Assert.Equal(1, await Fixture.QueryOneAsync<long>($"SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = '{table}'"));

    [Fact]
    public async Task Health_returns_ok()
    {
        var response = await Fixture.CreateClient().GetStringAsync("/api/health", TestContext.Current.CancellationToken);

        Assert.Equal("""{"status":"ok"}""", response);
    }

    [Fact]
    public async Task Username_migration_takes_the_part_before_the_at_sign_and_drops_email()
    {
        await using var connection = await DatabaseBeforeUsernamesAsync("erik@m29.local", "Sara.L@example.se");

        await connection.ExecuteAsync(Migrator.ReadScript("0010_username.sql"));

        Assert.Equal(["erik", "Sara.L"], await connection.QueryAsync<string>("SELECT username FROM users ORDER BY id"));
        Assert.Equal(0, await connection.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = 'users' AND column_name = 'email'"));
        await Assert.ThrowsAsync<MySqlException>(() => connection.ExecuteAsync("INSERT INTO users (username, name, password_hash, role) VALUES ('ERIK', 'X', 'h', 'Employee')"));
    }

    [Fact]
    public async Task Username_migration_fails_when_two_users_share_the_part_before_the_at_sign()
    {
        await using var connection = await DatabaseBeforeUsernamesAsync("erik@m29.local", "Erik@other.se");

        await Assert.ThrowsAsync<MySqlException>(() => connection.ExecuteAsync(Migrator.ReadScript("0010_username.sql")));
    }

    [Theory]
    [InlineData("admin@example.se")]
    [InlineData("a")]
    public async Task Admin_bootstrap_rejects_an_invalid_username(string username)
    {
        await using var connection = await DatabaseBeforeUsernamesAsync();
        await connection.ExecuteAsync(Migrator.ReadScript("0010_username.sql"));
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Admin:Username"] = username,
            ["Admin:Password"] = "admin-password-1",
        }).Build();

        await Assert.ThrowsAsync<InvalidOperationException>(() => AdminBootstrap.EnsureAdminAsync(connection, configuration));
        Assert.Equal(0, await connection.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM users"));
    }

    [Fact]
    public async Task Admin_bootstrap_rejects_a_password_shorter_than_the_minimum()
    {
        await using var connection = await DatabaseBeforeUsernamesAsync();
        await connection.ExecuteAsync(Migrator.ReadScript("0010_username.sql"));
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Admin:Username"] = "admin",
            ["Admin:Password"] = "short",
        }).Build();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => AdminBootstrap.EnsureAdminAsync(connection, configuration));
        Assert.Contains("Admin:Password", error.Message);
        Assert.Equal(0, await connection.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM users"));
    }

    private static readonly string[] ScriptsBeforeUsernames =
    [
        "0001_core.sql", "0002_default_columns.sql", "0003_offers.sql", "0004_time_entries.sql", "0005_job_mails.sql",
        "0006_job_links.sql", "0007_follow_up.sql", "0008_mail_file_name_binary.sql", "0009_status_image_name_binary.sql",
    ];

    private async Task<MySqlConnection> DatabaseBeforeUsernamesAsync(params string[] emails)
    {
        var database = $"m{Guid.NewGuid():N}";
        var root = new MySqlConnectionStringBuilder(Fixture.ConnectionString) { UserID = "root", Database = "" };
        await using (var admin = new MySqlConnection(root.ConnectionString))
        {
            await admin.ExecuteAsync($"CREATE DATABASE {database}");
        }

        root.Database = database;
        var connection = new MySqlConnection(root.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        foreach (var script in ScriptsBeforeUsernames)
        {
            await connection.ExecuteAsync(Migrator.ReadScript(script));
        }

        foreach (var email in emails)
        {
            await connection.ExecuteAsync("INSERT INTO users (email, name, password_hash, role) VALUES (@email, 'X', 'h', 'Employee')", new { email });
        }

        return connection;
    }
}
