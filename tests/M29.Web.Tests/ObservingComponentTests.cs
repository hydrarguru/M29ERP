using System.Collections.ObjectModel;
using Bunit;
using CommunityToolkit.Mvvm.ComponentModel;

namespace M29.Web.Tests;

public sealed partial class ProbeModel : ObservableObject
{
    [ObservableProperty]
    public partial string Name { get; set; } = "first";

    public ObservableCollection<string> Items { get; } = [];
}

public class ObservingComponentTests : BunitContext
{
    [Fact]
    public void Property_change_on_a_watched_object_rerenders()
    {
        var model = new ProbeModel();
        var cut = Render<WatchProbe>(p => p.Add(x => x.Model, model));

        model.Name = "second";

        cut.WaitForAssertion(() => Assert.Equal("second", cut.Find("#name").TextContent));
    }

    [Fact]
    public void Collection_change_on_a_watched_collection_rerenders()
    {
        var model = new ProbeModel();
        var cut = Render<WatchProbe>(p => p.Add(x => x.Model, model));

        model.Items.Add("added");

        cut.WaitForAssertion(() => Assert.Equal(["added"], cut.FindAll("li").Select(li => li.TextContent)));
    }

    [Fact]
    public void Change_after_dispose_is_ignored()
    {
        var model = new ProbeModel();
        var cut = Render<WatchProbe>(p => p.Add(x => x.Model, model));
        cut.Instance.Dispose();

        var exception = Record.Exception(() => model.Name = "late");

        Assert.Null(exception);
        Assert.Equal("first", cut.Find("#name").TextContent);
    }
}
