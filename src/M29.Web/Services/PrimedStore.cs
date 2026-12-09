using M29.Client.Api;
using M29.Client.Theme;

namespace M29.Web.Services;

public sealed class PrimedStore(string? initial, Action<string?> persist) : ISessionStore, IThemeStore
{
    private string? _value = initial;

    public string? Load() => _value;

    public void Save(string value)
    {
        _value = value;
        persist(value);
    }

    public void Clear()
    {
        _value = null;
        persist(null);
    }
}
