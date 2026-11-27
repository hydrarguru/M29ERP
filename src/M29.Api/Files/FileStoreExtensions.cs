namespace M29.Api.Files;

public static class FileStoreExtensions
{
    public static async Task<string> SaveUniqueAsync(this IFileStore store, string folder, string name, byte[] content)
    {
        var taken = (await store.ListAsync(folder)).Select(i => i.Name).ToList();
        while (true)
        {
            var unique = FileRules.Unique(name, taken);
            using var stream = new MemoryStream(content);
            if (await store.TryCreateAsync($"{folder}/{unique}", stream)) return unique;
            taken.Add(unique);
        }
    }
}
