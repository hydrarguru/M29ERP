namespace M29.Api.Files;

public record StoredItem(string Name, bool IsFolder, long Size, DateTime ModifiedUtc);

public class FileStoreException(string message, Exception? inner = null) : Exception(message, inner);

public interface IFileStore
{
    Task<IReadOnlyList<StoredItem>> ListAsync(string folder);

    Task EnsureFolderAsync(string folder);

    Task WriteAsync(string path, Stream content);

    Task<bool> TryCreateAsync(string path, Stream content);

    Task<Stream?> OpenReadAsync(string path);

    Task<bool> DeleteAsync(string path);

    Task<bool> PingAsync();
}
