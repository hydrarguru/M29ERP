using System.Text;
using M29.Api.Files;

namespace M29.Api.Tests;

public abstract class FileStoreContract
{
    protected abstract IFileStore Create();

    private static MemoryStream Bytes(string text) => new(Encoding.UTF8.GetBytes(text));

    [Fact]
    public async Task Ping_is_true_for_a_reachable_store() => Assert.True(await Create().PingAsync());

    [Fact]
    public async Task Missing_folder_lists_empty() => Assert.Empty(await Create().ListAsync("nope/nada"));

    [Fact]
    public async Task Ensure_creates_nested_folders_and_is_idempotent()
    {
        var store = Create();
        await store.EnsureFolderAsync("a/b/c");
        await store.EnsureFolderAsync("a/b/c");
        var item = Assert.Single(await store.ListAsync("a/b"));
        Assert.Equal("c", item.Name);
        Assert.True(item.IsFolder);
    }

    [Fact]
    public async Task Write_then_list_and_read()
    {
        var store = Create();
        await store.EnsureFolderAsync("f");
        await store.WriteAsync("f/a.txt", Bytes("hej"));
        var item = Assert.Single(await store.ListAsync("f"));
        Assert.Equal(("a.txt", false, 3), (item.Name, item.IsFolder, item.Size));
        Assert.Equal(DateTimeKind.Utc, item.ModifiedUtc.Kind);
        Assert.InRange(item.ModifiedUtc, DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow.AddMinutes(1));
        await using var stream = await store.OpenReadAsync("f/a.txt");
        Assert.Equal("hej", await new StreamReader(stream!).ReadToEndAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Write_overwrites()
    {
        var store = Create();
        await store.EnsureFolderAsync("f");
        await store.WriteAsync("f/a.txt", Bytes("one"));
        await store.WriteAsync("f/a.txt", Bytes("two!"));
        Assert.Equal(4, Assert.Single(await store.ListAsync("f")).Size);
    }

    [Fact]
    public async Task TryCreate_does_not_overwrite()
    {
        var store = Create();
        await store.EnsureFolderAsync("f");
        Assert.True(await store.TryCreateAsync("f/a.txt", Bytes("first")));
        Assert.False(await store.TryCreateAsync("f/a.txt", Bytes("second")));
        await using var stream = await store.OpenReadAsync("f/a.txt");
        Assert.Equal("first", await new StreamReader(stream!).ReadToEndAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Read_missing_returns_null() => Assert.Null(await Create().OpenReadAsync("f/none.txt"));

    [Fact]
    public async Task Delete_removes_and_reports_missing()
    {
        var store = Create();
        await store.EnsureFolderAsync("f");
        await store.WriteAsync("f/a.txt", Bytes("x"));
        Assert.True(await store.DeleteAsync("f/a.txt"));
        Assert.False(await store.DeleteAsync("f/a.txt"));
        Assert.Empty(await store.ListAsync("f"));
    }

    [Fact]
    public async Task Delete_removes_a_folder_with_its_contents()
    {
        var store = Create();
        await store.EnsureFolderAsync("f/sub");
        await store.WriteAsync("f/sub/a.txt", Bytes("x"));

        Assert.True(await store.DeleteAsync("f/sub"));
        Assert.Empty(await store.ListAsync("f"));
    }

    [Fact]
    public async Task Swedish_and_special_names_round_trip()
    {
        var store = Create();
        const string folder = "M29 ERP/1042 Åkesson & Söner/Bygg #5 50 %";
        await store.EnsureFolderAsync(folder);
        await store.WriteAsync($"{folder}/Ö 100% & co.png", Bytes("x"));
        Assert.Equal("Ö 100% & co.png", Assert.Single(await store.ListAsync(folder)).Name);
        Assert.Equal("Bygg #5 50 %", Assert.Single(await store.ListAsync("M29 ERP/1042 Åkesson & Söner")).Name);
    }
}
