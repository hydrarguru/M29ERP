namespace M29.Api.Files;

public sealed class LocalFileStore(string root) : IFileStore
{
    private readonly string _root = Path.GetFullPath(root);

    public Task<IReadOnlyList<StoredItem>> ListAsync(string folder)
    {
        var directory = new DirectoryInfo(Resolve(folder));
        if (!directory.Exists) return Task.FromResult<IReadOnlyList<StoredItem>>([]);
        IReadOnlyList<StoredItem> items = directory.EnumerateFileSystemInfos()
            .OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
            .Select(i => i is FileInfo file
                ? new StoredItem(file.Name, false, file.Length, file.LastWriteTimeUtc)
                : new StoredItem(i.Name, true, 0, i.LastWriteTimeUtc))
            .ToList();
        return Task.FromResult(items);
    }

    public Task<bool> PingAsync()
    {
        Directory.CreateDirectory(_root);
        return Task.FromResult(true);
    }

    public Task EnsureFolderAsync(string folder)
    {
        Directory.CreateDirectory(Resolve(folder));
        return Task.CompletedTask;
    }

    public async Task WriteAsync(string path, Stream content)
    {
        await using var target = File.Create(Resolve(path));
        await content.CopyToAsync(target);
    }

    public async Task<bool> TryCreateAsync(string path, Stream content)
    {
        FileStream target;
        try
        {
            target = new FileStream(Resolve(path), FileMode.CreateNew, FileAccess.Write);
        }
        catch (IOException) when (File.Exists(Resolve(path)))
        {
            return false;
        }

        await using (target) await content.CopyToAsync(target);
        return true;
    }

    public Task<Stream?> OpenReadAsync(string path)
    {
        var file = Resolve(path);
        return Task.FromResult<Stream?>(File.Exists(file) ? new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read) : null);
    }

    public Task<bool> DeleteAsync(string path)
    {
        var file = Resolve(path);
        if (Directory.Exists(file) && file != _root)
        {
            Directory.Delete(file, recursive: true);
            return Task.FromResult(true);
        }

        if (!File.Exists(file)) return Task.FromResult(false);
        File.Delete(file);
        return Task.FromResult(true);
    }

    private string Resolve(string path)
    {
        var full = Path.GetFullPath(Path.Combine(_root, path));
        if (full != _root && !full.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new ArgumentException("The path is outside the file root.", nameof(path));
        }

        return full;
    }
}
