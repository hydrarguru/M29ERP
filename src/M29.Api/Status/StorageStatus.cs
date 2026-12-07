using M29.Api.Files;

namespace M29.Api.Status;

public sealed class StorageStatus(IFileStore store, TimeProvider time)
{
    private static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(10);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private DateTimeOffset _checkedAt = DateTimeOffset.MinValue;
    private bool _online;

    public bool IsConfigured => store is not LocalFileStore;

    public async Task<bool> IsOnlineAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (time.GetUtcNow() - _checkedAt < CacheFor) return _online;
            _online = await PingAsync();
            _checkedAt = time.GetUtcNow();
            return _online;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<bool> PingAsync()
    {
        try
        {
            return await store.PingAsync();
        }
        catch (Exception e) when (e is FileStoreException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
