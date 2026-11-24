using M29.Api.Db;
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

    [Fact]
    public async Task Health_returns_ok()
    {
        var response = await Fixture.CreateClient().GetStringAsync("/api/health", TestContext.Current.CancellationToken);

        Assert.Equal("""{"status":"ok"}""", response);
    }
}
