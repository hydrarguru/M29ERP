using System.Net;
using System.Net.Http.Json;
using M29.Api.Files;
using M29.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace M29.Api.Tests;

public class StorageStatusTests(ApiFixture fixture) : ApiTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class CountingStore(bool online) : IFileStore
    {
        public int Pings { get; private set; }

        public bool Online { get; set; } = online;

        public Task<bool> PingAsync()
        {
            Pings++;
            return Task.FromResult(Online);
        }

        public Task<IReadOnlyList<StoredItem>> ListAsync(string folder) => throw new NotSupportedException();

        public Task EnsureFolderAsync(string folder) => Task.CompletedTask;

        public Task WriteAsync(string path, Stream content) => throw new NotSupportedException();

        public Task<bool> TryCreateAsync(string path, Stream content) => throw new NotSupportedException();

        public Task<Stream?> OpenReadAsync(string path) => throw new NotSupportedException();

        public Task<bool> DeleteAsync(string path) => throw new NotSupportedException();
    }

    private Task<HttpClient> LoginWithAsync(IFileStore store) =>
        Fixture.LoginAsync(ApiFixture.AdminUsername, ApiFixture.AdminPassword, services => services.Replace(ServiceDescriptor.Singleton(store)));

    private static Task<StorageStatusDto?> GetAsync(HttpClient client) => client.GetFromJsonAsync<StorageStatusDto>("/api/status/storage", Ct);

    [Fact]
    public async Task Status_is_online_when_the_store_answers()
    {
        var client = await LoginWithAsync(new CountingStore(online: true));

        Assert.True((await GetAsync(client))!.Online);
    }

    [Fact]
    public async Task Status_is_offline_when_the_store_does_not_answer()
    {
        var client = await LoginWithAsync(new FailingFileStore());

        Assert.False((await GetAsync(client))!.Online);
    }

    [Fact]
    public async Task Status_is_offline_when_the_store_throws_while_checking()
    {
        var client = await LoginWithAsync(new ThrowingStore());

        Assert.False((await GetAsync(client))!.Online);
    }

    [Fact]
    public async Task Status_is_cached_for_ten_seconds_then_checked_again()
    {
        var store = new CountingStore(online: true);
        var client = await LoginWithAsync(store);
        await GetAsync(client);
        store.Online = false;

        Fixture.Time.Advance(TimeSpan.FromSeconds(9));
        var cached = await GetAsync(client);
        Fixture.Time.Advance(TimeSpan.FromSeconds(2));
        var fresh = await GetAsync(client);

        Assert.True(cached!.Online);
        Assert.False(fresh!.Online);
        Assert.Equal(2, store.Pings);
    }

    [Fact]
    public async Task Status_is_not_configured_when_files_are_stored_locally()
    {
        var client = await LoginWithAsync(new LocalFileStore(Path.Combine(Path.GetTempPath(), $"m29-status-{Guid.NewGuid():N}")));

        var status = await GetAsync(client);

        Assert.False(status!.Configured);
        Assert.False(status.Online);
    }

    [Fact]
    public async Task Status_is_configured_for_a_remote_store()
    {
        var client = await LoginWithAsync(new CountingStore(online: true));

        Assert.True((await GetAsync(client))!.Configured);
    }

    [Fact]
    public async Task Status_requires_login()
    {
        var response = await Fixture.CreateClient().GetAsync("/api/status/storage", Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Employee_can_read_the_status()
    {
        var employee = await Fixture.LoginAsEmployeeAsync();

        Assert.NotNull(await GetAsync(employee));
    }

    private sealed class ThrowingStore : IFileStore
    {
        public Task<bool> PingAsync() => throw new IOException("disk gone");

        public Task<IReadOnlyList<StoredItem>> ListAsync(string folder) => throw new NotSupportedException();

        public Task EnsureFolderAsync(string folder) => Task.CompletedTask;

        public Task WriteAsync(string path, Stream content) => throw new NotSupportedException();

        public Task<bool> TryCreateAsync(string path, Stream content) => throw new NotSupportedException();

        public Task<Stream?> OpenReadAsync(string path) => throw new NotSupportedException();

        public Task<bool> DeleteAsync(string path) => throw new NotSupportedException();
    }
}
