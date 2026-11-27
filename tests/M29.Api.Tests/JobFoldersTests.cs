using M29.Api.Files;
using Microsoft.Extensions.Logging.Abstractions;

namespace M29.Api.Tests;

public sealed class JobFoldersTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("m29files").FullName;
    private readonly LocalFileStore _store;
    private readonly JobFolders _folders;

    public JobFoldersTests()
    {
        _store = new LocalFileStore(_root);
        _folders = new JobFolders(_store, NullLogger<JobFolders>.Instance);
    }

    public void Dispose() => Directory.Delete(_root, true);

    private async Task<string[]> NamesAsync(string folder) => (await _store.ListAsync(folder)).Select(i => i.Name).ToArray();

    [Fact]
    public async Task Concurrent_first_access_creates_one_customer_and_one_job_folder()
    {
        var folders = new JobFolders(new SlowEnsureStore(_store), NullLogger<JobFolders>.Instance);

        await Task.WhenAll(
            folders.EnsureAsync(1042, "Åkesson", "1042-2611-01", "Första titeln", "images"),
            folders.EnsureAsync(1042, "Åkesson AB", "1042-2611-01", "Andra titeln", "mail"));

        var customer = Assert.Single(await NamesAsync("M29 ERP"));
        Assert.Single(await NamesAsync($"M29 ERP/{customer}"));
    }

    [Fact]
    public async Task Concurrent_access_for_different_jobs_of_one_new_customer_creates_one_customer_folder()
    {
        var folders = new JobFolders(new SlowEnsureStore(_store), NullLogger<JobFolders>.Instance);

        await Task.WhenAll(
            folders.EnsureAsync(1042, "Åkesson", "1042-2611-01", "A", "images"),
            folders.EnsureAsync(1042, "Åkesson AB", "1042-2611-02", "B", "images"));

        Assert.Single(await NamesAsync("M29 ERP"));
    }

    private sealed class SlowEnsureStore(IFileStore inner) : IFileStore
    {
        public Task<IReadOnlyList<StoredItem>> ListAsync(string folder) => inner.ListAsync(folder);

        public async Task EnsureFolderAsync(string folder)
        {
            await Task.Delay(100);
            await inner.EnsureFolderAsync(folder);
        }

        public Task WriteAsync(string path, Stream content) => inner.WriteAsync(path, content);

        public Task<bool> TryCreateAsync(string path, Stream content) => inner.TryCreateAsync(path, content);

        public Task<Stream?> OpenReadAsync(string path) => inner.OpenReadAsync(path);

        public Task<bool> DeleteAsync(string path) => inner.DeleteAsync(path);

        public Task<bool> PingAsync() => inner.PingAsync();
    }

    [Fact]
    public async Task Creates_customer_job_and_five_subfolders()
    {
        await _folders.EnsureJobAsync(1042, "Åkesson & Söner", "1042-2611-01", "Bygg #5");
        Assert.Equal(["Bilder", "Leverantörsofferter", "Mejl", "Offerter", "Rapporter"],
            await NamesAsync("M29 ERP/1042 Åkesson & Söner/1042-2611-01 Bygg #5"));
    }

    [Fact]
    public async Task Second_job_for_same_customer_reuses_customer_folder()
    {
        await _folders.EnsureJobAsync(1042, "Åkesson", "1042-2611-01", "A");
        await _folders.EnsureJobAsync(1042, "Åkesson", "1042-2611-02", "B");
        Assert.Single(await NamesAsync("M29 ERP"));
        Assert.Equal(["1042-2611-01 A", "1042-2611-02 B"], await NamesAsync("M29 ERP/1042 Åkesson"));
    }

    [Fact]
    public async Task Renamed_folders_are_found_by_number()
    {
        await _folders.EnsureJobAsync(1042, "Åkesson", "1042-2611-01", "A");
        Directory.Move(Path.Combine(_root, "M29 ERP/1042 Åkesson/1042-2611-01 A"), Path.Combine(_root, "M29 ERP/1042 Åkesson/1042-2611-01 Annat"));
        Directory.Move(Path.Combine(_root, "M29 ERP/1042 Åkesson"), Path.Combine(_root, "M29 ERP/1042 Nytt namn"));

        var path = await _folders.EnsureAsync(1042, "Åkesson Omdöpt", "1042-2611-01", "Ny titel", "images");

        Assert.Equal("M29 ERP/1042 Nytt namn/1042-2611-01 Annat/Bilder", path);
        Assert.Equal(["1042 Nytt namn"], await NamesAsync("M29 ERP"));
        Assert.Equal(["1042-2611-01 Annat"], await NamesAsync("M29 ERP/1042 Nytt namn"));
    }

    [Fact]
    public async Task Customer_number_prefix_does_not_match_longer_numbers()
    {
        Directory.CreateDirectory(Path.Combine(_root, "M29 ERP/10420 Annan kund"));
        await _folders.EnsureJobAsync(1042, "Åkesson", "1042-2611-01", "A");
        Assert.Equal(["1042 Åkesson", "10420 Annan kund"], await NamesAsync("M29 ERP"));
    }

    [Fact]
    public async Task Missing_subfolder_is_recreated()
    {
        await _folders.EnsureJobAsync(1042, "Åkesson", "1042-2611-01", "A");
        Directory.Delete(Path.Combine(_root, "M29 ERP/1042 Åkesson/1042-2611-01 A/Bilder"));
        await _folders.EnsureAsync(1042, "Åkesson", "1042-2611-01", "A", "images");
        Assert.Contains("Bilder", await NamesAsync("M29 ERP/1042 Åkesson/1042-2611-01 A"));
    }

    [Fact]
    public async Task Subfolder_is_created_inside_the_folder_and_found_after_rename()
    {
        var first = await _folders.EnsureSubfolderAsync(1042, "Åkesson", "1042-2611-01", "A", "reports", "Bilder");
        Directory.Move(Path.Combine(_root, "M29 ERP/1042 Åkesson/1042-2611-01 A"), Path.Combine(_root, "M29 ERP/1042 Åkesson/1042-2611-01 Annat"));

        var second = await _folders.EnsureSubfolderAsync(1042, "Åkesson", "1042-2611-01", "A", "reports", "Bilder");

        Assert.Equal("M29 ERP/1042 Åkesson/1042-2611-01 A/Rapporter/Bilder", first);
        Assert.Equal("M29 ERP/1042 Åkesson/1042-2611-01 Annat/Rapporter/Bilder", second);
        Assert.Equal(["Bilder"], await NamesAsync("M29 ERP/1042 Åkesson/1042-2611-01 Annat/Rapporter"));
    }
}
