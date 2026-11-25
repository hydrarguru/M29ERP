using M29.Api.Files;

namespace M29.Api.Tests;

public class FolderNamesTests
{
    [Fact]
    public void Customer_keeps_swedish_characters() =>
        Assert.Equal("1042 Åkesson & Söner", FolderNames.Customer(1042, "Åkesson & Söner"));

    [Fact]
    public void Clean_replaces_forbidden_characters() =>
        Assert.Equal("a-b-c-d-e-f-g-h-i-j", FolderNames.Clean("a/b\\c:d*e?f\"g<h>i|j", 100));

    [Fact]
    public void Clean_collapses_and_trims() => Assert.Equal("Bygg #5", FolderNames.Clean("  ..Bygg   #5.. ", 100));

    [Fact]
    public void Clean_empty_becomes_dash() => Assert.Equal("-", FolderNames.Clean("", 100));

    [Fact]
    public void Clean_truncates() => Assert.Equal(100, FolderNames.Clean(new string('x', 300), 100).Length);

    [Fact]
    public void Job_combines_number_and_title()
    {
        Assert.Equal("1042-2611-01 Bygg #5", FolderNames.Job("1042-2611-01", "Bygg #5"));
        Assert.True(FolderNames.Job("1042-2611-01", new string('x', 300)).Length <= 120);
    }

    [Theory]
    [InlineData("images", "Bilder")]
    [InlineData("mail", "Mejl")]
    [InlineData("supplier-offers", "Leverantörsofferter")]
    [InlineData("offers", "Offerter")]
    [InlineData("reports", "Rapporter")]
    public void Sub_maps_keys_to_swedish_names(string key, string expected) => Assert.Equal(expected, FolderNames.Sub(key));

    [Fact]
    public void Sub_rejects_unknown_key() => Assert.Throws<ArgumentException>(() => FolderNames.Sub("x"));
}
