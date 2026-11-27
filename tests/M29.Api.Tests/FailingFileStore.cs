using M29.Api.Files;

namespace M29.Api.Tests;

internal sealed class FailingFileStore : IFileStore
{
    public Task<IReadOnlyList<StoredItem>> ListAsync(string folder) => throw new FileStoreException("down");

    public Task EnsureFolderAsync(string folder) => throw new FileStoreException("down");

    public Task WriteAsync(string path, Stream content) => throw new FileStoreException("down");

    public Task<bool> TryCreateAsync(string path, Stream content) => throw new FileStoreException("down");

    public Task<Stream?> OpenReadAsync(string path) => throw new FileStoreException("down");

    public Task<bool> DeleteAsync(string path) => throw new FileStoreException("down");

    public Task<bool> PingAsync() => Task.FromResult(false);
}
