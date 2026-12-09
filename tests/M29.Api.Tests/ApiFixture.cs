using System.Net.Http.Headers;
using System.Net.Http.Json;
using Dapper;
using M29.Contracts;
using M29.Api.Db;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MySqlConnector;
using Testcontainers.MariaDb;

[assembly: AssemblyFixture(typeof(M29.Api.Tests.ApiFixture))]

namespace M29.Api.Tests;

public sealed class ApiFixture : IAsyncLifetime
{
    public const string AdminUsername = "admin";
    public const string AdminPassword = "admin-password-1";
    public const string TrustedProxyNetwork = "10.9.0.0/16";
    public static readonly DateTimeOffset DefaultNow = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    private readonly MariaDbContainer _db = new MariaDbBuilder("mariadb:11.4").Build();
    private readonly string _filesRoot = Directory.CreateTempSubdirectory("m29files").FullName;
    private WebApplicationFactory<Program> _factory = null!;

    public TestClock Time { get; } = new() { Now = DefaultNow };

    public string ConnectionString => _db.GetConnectionString();

    public async ValueTask InitializeAsync()
    {
        await _db.StartAsync();
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Default", ConnectionString);
            builder.UseSetting("Files:Root", _filesRoot);
            builder.UseSetting("Jwt:Key", "test-signing-key-that-is-long-enough-for-hs256");
            builder.UseSetting("Admin:Username", AdminUsername);
            builder.UseSetting("Admin:Password", AdminPassword);
            builder.UseSetting("TrustedProxyNetwork", TrustedProxyNetwork);
            builder.ConfigureTestServices(services => services.Replace(ServiceDescriptor.Singleton<TimeProvider>(Time)));
        });
        _ = _factory.Server;
    }

    public async ValueTask DisposeAsync()
    {
        await _factory.DisposeAsync();
        await _db.DisposeAsync();
        Directory.Delete(_filesRoot, true);
    }

    public const string EmployeeUsername = "employee";
    public const string EmployeePassword = "employee-password-1";

    public string FilesRoot => _filesRoot;

    public IServiceProvider Services => _factory.Services;

    public HttpClient CreateClient(Action<IServiceCollection>? configure = null) =>
        configure is null ? _factory.CreateClient() : WithServices(configure).CreateClient();

    public WebApplicationFactory<Program> WithServices(Action<IServiceCollection> configure) =>
        _factory.WithWebHostBuilder(b => b.ConfigureTestServices(configure));

    public HttpMessageHandler CreateHandler() => _factory.Server.CreateHandler();

    public async Task<string> AdminTokenAsync()
    {
        var response = await CreateClient().PostAsJsonAsync("/api/auth/login", new LoginRequest(AdminUsername, AdminPassword));
        return (await response.Content.ReadFromJsonAsync<LoginResponse>())!.Token;
    }

    public Task<HttpClient> LoginAsAdminAsync() => LoginAsync(AdminUsername, AdminPassword);

    public async Task<HttpClient> LoginAsEmployeeAsync()
    {
        var admin = await LoginAsAdminAsync();
        var users = await admin.GetFromJsonAsync<List<UserDto>>("/api/users");
        if (users!.All(u => u.Username != EmployeeUsername))
        {
            var created = await admin.PostAsJsonAsync("/api/users",
                new CreateUserRequest(EmployeeUsername, "Anna Anställd", EmployeePassword, Roles.Employee));
            created.EnsureSuccessStatusCode();
        }

        return await LoginAsync(EmployeeUsername, EmployeePassword);
    }

    public async Task<HttpClient> LoginAsync(string username, string password, Action<IServiceCollection>? configure = null)
    {
        var client = CreateClient(configure);
        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(username, password));
        response.EnsureSuccessStatusCode();
        var login = await response.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.Token);
        return client;
    }

    public async Task ResetAsync()
    {
        Time.Now = DefaultNow;
        foreach (var entry in new DirectoryInfo(_filesRoot).EnumerateFileSystemInfos()) { if (entry is DirectoryInfo directory) directory.Delete(true); else entry.Delete(); }
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.ExecuteAsync(
            "DELETE FROM job_status_images; DELETE FROM job_status_entries; DELETE FROM job_claims; DELETE FROM job_extra_works; DELETE FROM job_links; DELETE FROM job_mails; DELETE FROM time_entries; DELETE FROM offer_rows; DELETE FROM offers; DELETE FROM supplier_quotes; DELETE FROM jobs; DELETE FROM deleted_job_numbers; DELETE FROM customers; DELETE FROM categories; DELETE FROM board_columns; DELETE FROM settings; DELETE FROM activities; INSERT INTO activities (name) VALUES ('Montering'), ('Rivning');");
        await connection.ExecuteAsync(Migrator.ReadScript("0002_default_columns.sql"));
        await connection.ExecuteAsync("UPDATE board_columns SET is_approved = TRUE WHERE name = 'Godkänd'; UPDATE board_columns SET is_done = TRUE WHERE name IN ('Levererad', 'Fakturerad');");
    }

    public async Task ExecuteAsync(string sql)
    {
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.ExecuteAsync(sql);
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

public sealed class TestClock : TimeProvider
{
    public DateTimeOffset Now { get; set; }

    public override DateTimeOffset GetUtcNow() => Now;

    public void Advance(TimeSpan by) => Now += by;
}
