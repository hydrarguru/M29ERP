using Dapper;
using M29.Api.Db;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using MySqlConnector;
using Testcontainers.MariaDb;

[assembly: AssemblyFixture(typeof(M29.Api.Tests.ApiFixture))]

namespace M29.Api.Tests;

public sealed class ApiFixture : IAsyncLifetime
{
    public const string AdminEmail = "admin@m29.test";
    public const string AdminPassword = "admin-password-1";
    public static readonly DateTimeOffset DefaultNow = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    private readonly MariaDbContainer _db = new MariaDbBuilder("mariadb:11.4").Build();
    private WebApplicationFactory<Program> _factory = null!;

    public FakeTimeProvider Time { get; } = new(DefaultNow);

    public string ConnectionString => _db.GetConnectionString();

    public async ValueTask InitializeAsync()
    {
        await _db.StartAsync();
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Default", ConnectionString);
            builder.UseSetting("Jwt:Key", "test-signing-key-that-is-long-enough-for-hs256");
            builder.UseSetting("Admin:Email", AdminEmail);
            builder.UseSetting("Admin:Password", AdminPassword);
            builder.ConfigureServices(services => services.Replace(ServiceDescriptor.Singleton<TimeProvider>(Time)));
        });
        _ = _factory.Server;
    }

    public async ValueTask DisposeAsync()
    {
        await _factory.DisposeAsync();
        await _db.DisposeAsync();
    }

    public HttpClient CreateClient() => _factory.CreateClient();

    public async Task ResetAsync()
    {
        Time.SetUtcNow(DefaultNow);
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.ExecuteAsync(
            "DELETE FROM jobs; DELETE FROM customers; DELETE FROM categories; DELETE FROM board_columns;");
        await connection.ExecuteAsync(Migrator.ReadScript("0002_default_columns.sql"));
    }

    public async Task<T> QueryOneAsync<T>(string sql)
    {
        await using var connection = new MySqlConnection(ConnectionString);
        return await connection.QuerySingleAsync<T>(sql);
    }

    public async Task<IReadOnlyList<T>> QueryAsync<T>(string sql)
    {
        await using var connection = new MySqlConnection(ConnectionString);
        return (await connection.QueryAsync<T>(sql)).ToList();
    }
}

public abstract class ApiTest(ApiFixture fixture) : IAsyncLifetime
{
    protected ApiFixture Fixture { get; } = fixture;

    public ValueTask InitializeAsync() => new(Fixture.ResetAsync());

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
