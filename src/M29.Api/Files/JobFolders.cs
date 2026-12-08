using System.Collections.Concurrent;
using M29.Contracts;

namespace M29.Api.Files;

public sealed class JobFolders(IFileStore store, ILogger<JobFolders> logger)
{
    private readonly ConcurrentDictionary<int, SemaphoreSlim> _customerLocks = new();

    public async Task<string> EnsureAsync(int customerNumber, string customerName, string jobNumber, string jobTitle, string folderKey)
    {
        var jobPath = await EnsureJobFolderAsync(customerNumber, customerName, jobNumber, jobTitle);
        var path = $"{jobPath}/{FolderNames.Sub(folderKey)}";
        await store.EnsureFolderAsync(path);
        return path;
    }

    public async Task<string> EnsureSubfolderAsync(int customerNumber, string customerName, string jobNumber, string jobTitle, string folderKey, string subfolder)
    {
        var path = $"{await EnsureAsync(customerNumber, customerName, jobNumber, jobTitle, folderKey)}/{subfolder}";
        await store.EnsureFolderAsync(path);
        return path;
    }

    public async Task EnsureJobAsync(int customerNumber, string customerName, string jobNumber, string jobTitle)
    {
        var jobPath = await EnsureJobFolderAsync(customerNumber, customerName, jobNumber, jobTitle);
        foreach (var key in FileFolder.All) await store.EnsureFolderAsync($"{jobPath}/{FolderNames.Sub(key)}");
    }

    public async Task TryEnsureJobAsync(int customerNumber, string customerName, string jobNumber, string jobTitle)
    {
        try
        {
            await EnsureJobAsync(customerNumber, customerName, jobNumber, jobTitle);
        }
        catch (FileStoreException e)
        {
            logger.LogWarning(e, "Could not create the folders for job {JobNumber}; they are created on first file access.", jobNumber);
        }
    }

    private async Task<string> EnsureJobFolderAsync(int customerNumber, string customerName, string jobNumber, string jobTitle)
    {
        // One lock per customer covers both the customer folder and its job folders; a single API instance means an in-process lock is enough.
        var gate = _customerLocks.GetOrAdd(customerNumber, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync();
        try
        {
            var customerPath = await FindOrCreateAsync(FolderNames.Root, customerNumber.ToString(), FolderNames.Customer(customerNumber, customerName));
            return await FindOrCreateAsync(customerPath, jobNumber, FolderNames.Job(jobNumber, jobTitle));
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task DeleteJobFolderAsync(int customerNumber, string jobNumber)
    {
        if (await FindAsync(FolderNames.Root, customerNumber.ToString()) is not { } customerPath) return;
        if (await FindAsync(customerPath, jobNumber) is { } jobPath) await store.DeleteAsync(jobPath);
    }

    private async Task<string> FindOrCreateAsync(string parent, string number, string nameIfNew)
    {
        if (await FindAsync(parent, number) is { } existing) return existing;
        var path = $"{parent}/{nameIfNew}";
        await store.EnsureFolderAsync(path);
        return path;
    }

    private async Task<string?> FindAsync(string parent, string number)
    {
        var prefix = FolderNames.Prefix(number);
        var existing = (await store.ListAsync(parent))
            .Where(i => i.IsFolder && (i.Name == number || i.Name.StartsWith(prefix, StringComparison.Ordinal)))
            .OrderBy(i => i.Name, StringComparer.Ordinal)
            .FirstOrDefault();
        return existing is null ? null : $"{parent}/{existing.Name}";
    }
}
