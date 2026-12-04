using System.Runtime.InteropServices.JavaScript;
using M29.Client.Api;

namespace M29.Client.Browser;

internal sealed partial class BrowserSessionStore : ISessionStore
{
    public string? Load() => GetSession();

    public void Save(string value) => SetSession(value);

    public void Clear() => ClearSession();

    [JSImport("globalThis.m29GetSession")]
    private static partial string? GetSession();

    [JSImport("globalThis.m29SetSession")]
    private static partial void SetSession(string value);

    [JSImport("globalThis.m29ClearSession")]
    private static partial void ClearSession();
}
