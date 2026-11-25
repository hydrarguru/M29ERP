using M29.Api.Files;

namespace M29.Api.Tests;

public sealed class LocalFileStoreTests : FileStoreContract, IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("m29files").FullName;

    protected override IFileStore Create() => new LocalFileStore(_root);

    public void Dispose() => Directory.Delete(_root, true);

    [Theory]
    [InlineData("../x")]
    [InlineData("a/../../x")]
    public async Task Path_outside_root_throws(string path)
    {
        var store = Create();
        await Assert.ThrowsAsync<ArgumentException>(() => store.EnsureFolderAsync(path));
        await Assert.ThrowsAsync<ArgumentException>(() => store.ListAsync(path));
        await Assert.ThrowsAsync<ArgumentException>(() => store.OpenReadAsync(path));
        await Assert.ThrowsAsync<ArgumentException>(() => store.DeleteAsync(path));
    }
}
