using System.Text.Json;
using M29.Client.Api;
using M29.Contracts;

namespace M29.Client.Tests;

public class ClientJsonTests
{
    [Fact]
    public void Board_presence_from_the_hub_is_read_without_reflection()
    {
        const string json = """{"viewers":[{"jobId":1,"name":"Anna","connectionId":"c1"}],"drags":[{"jobId":2,"name":"Bo","columnId":20,"connectionId":"c2"}]}""";

        var presence = JsonSerializer.Deserialize(json, ClientJson.Default.BoardPresence);

        Assert.Equal(new JobViewer(1, "Anna", "c1"), presence!.Viewers.Single());
        Assert.Equal(new JobDrag(2, "Bo", 20, "c2"), presence.Drags.Single());
    }
}
