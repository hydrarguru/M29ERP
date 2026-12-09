using M29.Client.Api;
using M29.Client.Theme;
using M29.Web.Services;

namespace M29.Web.Tests;

public class PrimedStoreTests
{
    [Fact]
    public void Load_returns_the_primed_value()
    {
        Assert.Equal("saved", new PrimedStore("saved", _ => { }).Load());
    }

    [Fact]
    public void Save_updates_memory_and_writes_through()
    {
        var written = new List<string?>();
        var store = new PrimedStore(null, written.Add);

        store.Save("token");

        Assert.Equal("token", store.Load());
        Assert.Equal(["token"], written);
    }

    [Fact]
    public void Clear_forgets_the_value_and_writes_through()
    {
        var written = new List<string?>();
        var store = new PrimedStore("token", written.Add);

        store.Clear();

        Assert.Null(store.Load());
        Assert.Equal([null], written);
    }

    [Fact]
    public void Serves_both_session_and_theme_interfaces()
    {
        var store = new PrimedStore(null, _ => { });

        Assert.IsAssignableFrom<ISessionStore>(store);
        Assert.IsAssignableFrom<IThemeStore>(store);
    }
}
