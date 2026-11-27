using M29.Client.Theme;

namespace M29.Client.Desktop;

internal sealed class FileThemeStore : IThemeStore
{
    private static readonly string FilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "M29", "theme.txt");

    public string? Load()
    {
        try
        {
            return File.Exists(FilePath) ? File.ReadAllText(FilePath).Trim() : null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    public void Save(string value)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, value);
        }
        catch (IOException)
        {
        }
    }
}
