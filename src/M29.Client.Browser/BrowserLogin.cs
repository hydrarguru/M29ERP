using System.ComponentModel;
using System.Runtime.InteropServices.JavaScript;
using M29.Client.ViewModels;
using M29.Client.Views;

namespace M29.Client.Browser;

internal static partial class BrowserLogin
{
    private static LoginViewModel? _active;

    public static void Attach()
    {
        LoginView.Shown += OnShown;
        LoginView.Hidden += OnHidden;
    }

    [JSExport]
    internal static async Task<bool> LoginAsync(string username, string password)
    {
        if (_active is not { } login) return false;
        (login.Username, login.Password) = (username, password);
        await login.LoginCommand.ExecuteAsync(null);
        return login.Error is null;
    }

    private static void OnShown(LoginViewModel login)
    {
        if (_active is { } previous) previous.PropertyChanged -= OnChanged;
        _active = login;
        login.PropertyChanged += OnChanged;
        PushStatus();
        ShowLogin();
    }

    private static void OnHidden(LoginViewModel login)
    {
        if (login != _active) return;
        login.PropertyChanged -= OnChanged;
        _active = null;
        HideLogin();
    }

    private static void OnChanged(object? sender, PropertyChangedEventArgs e) => PushStatus();

    private static void PushStatus()
    {
        if (_active is { } login) SetLoginStatus(login.Error ?? "", login.ConnectionText, login.VersionText);
    }

    [JSImport("globalThis.m29ShowLogin")]
    private static partial void ShowLogin();

    [JSImport("globalThis.m29HideLogin")]
    private static partial void HideLogin();

    [JSImport("globalThis.m29SetLoginStatus")]
    private static partial void SetLoginStatus(string error, string connection, string version);
}
