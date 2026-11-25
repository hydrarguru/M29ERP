using M29.Api.Files;

namespace M29.Api.Tests;

public class FileRulesTests
{
    [Theory]
    [InlineData("images", "a.png", 10, true)]
    [InlineData("images", "a.PNG", 10, true)]
    [InlineData("images", "a.svg", 10, false)]
    [InlineData("images", "a.png", 0, false)]
    [InlineData("images", "a.png", FileRules.MaxBytes + 1, false)]
    [InlineData("images", "a.png", FileRules.MaxBytes, true)]
    [InlineData("mail", "a.eml", 1, true)]
    [InlineData("mail", "a.txt", 1, false)]
    [InlineData("supplier-offers", "offert.pdf", 1, true)]
    [InlineData("supplier-offers", "x.exe", 1, false)]
    [InlineData("supplier-offers", "noext", 1, true)]
    [InlineData("offers", "a.pdf", 1, false)]
    public void Validate(string folder, string name, long length, bool valid) =>
        Assert.Equal(valid, FileRules.Validate(folder, name, length) is null);

    [Theory]
    [InlineData("../x.png", "x.png")]
    [InlineData("a\\..\\b.png", "b.png")]
    [InlineData("..", "-")]
    public void SafeName_strips_path(string input, string expected) => Assert.Equal(expected, FileRules.SafeName(input));

    [Fact]
    public void Unique_adds_counter_before_extension()
    {
        Assert.Equal("bild.png", FileRules.Unique("bild.png", []));
        Assert.Equal("bild (2).png", FileRules.Unique("bild.png", ["bild.png"]));
        Assert.Equal("bild (3).png", FileRules.Unique("bild.png", ["Bild.PNG", "bild (2).png"]));
        Assert.Equal("noext (2)", FileRules.Unique("noext", ["noext"]));
    }

    [Fact]
    public void SafeName_keeps_extension_when_name_is_too_long()
    {
        var name = FileRules.SafeName(new string('a', 200) + ".pdf");

        Assert.True(name.Length <= 150);
        Assert.EndsWith(".pdf", name);
    }
}
