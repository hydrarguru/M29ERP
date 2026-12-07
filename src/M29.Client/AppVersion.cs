using System.Reflection;

namespace M29.Client;

public static class AppVersion
{
    public static string Text { get; } = Read();

    private static string Read()
    {
        var informational = typeof(AppVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        return $"v{informational?.Split('+')[0] ?? "?"}";
    }
}
