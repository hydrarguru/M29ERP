using System.Text.RegularExpressions;
using M29.Client;

namespace M29.Client.Tests;

public class AppVersionTests
{
    [Fact]
    public void Version_text_is_a_v_prefixed_semantic_version() =>
        Assert.Matches(new Regex(@"^v\d+\.\d+\.\d+$"), AppVersion.Text);
}
