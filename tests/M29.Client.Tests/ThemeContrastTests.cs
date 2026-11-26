using System.Globalization;
using System.Xml.Linq;

namespace M29.Client.Tests;

public class ThemeContrastTests
{
    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static readonly Lazy<Dictionary<string, Dictionary<string, string>>> Themes = new(() =>
        XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Tokens.axaml"))
            .Descendants()
            .Where(e => e.Name.LocalName == "ResourceDictionary" && e.Attribute(X + "Key") is not null)
            .ToDictionary(
                d => d.Attribute(X + "Key")!.Value,
                d => d.Elements()
                    .Where(e => e.Name.LocalName is "SolidColorBrush" or "Color")
                    .ToDictionary(e => e.Attribute(X + "Key")!.Value, e => (e.Attribute("Color") ?? new XAttribute("Color", e.Value.Trim())).Value)));

    public static TheoryData<string, string, string, double> Pairs()
    {
        var data = new TheoryData<string, string, string, double>();
        string[][] text =
        [
            ["Text", "Ground"], ["Text", "Card"], ["TextMuted", "Ground"], ["TextMuted", "Card"],
            ["RailText", "Rail"], ["RailTextSelected", "RailSelected"], ["OnPrimary", "Primary"], ["OnDanger", "Danger"],
            ["WarningText", "Card"], ["DangerText", "Card"], ["SuccessText", "Card"],
            ["WarningText", "Ground"], ["DangerText", "Ground"],
        ];
        string[][] graphics = [["Focus", "Card"], ["Focus", "Ground"], ["Warning", "Card"], ["Danger", "Card"], ["BarFill", "BarTrack"], ["Primary", "Ground"]];
        foreach (var variant in new[] { "Light", "Dark" })
        {
            foreach (var pair in text) data.Add(variant, pair[0], pair[1], 4.5);
            for (var step = 0; step <= 4; step++) data.Add(variant, $"HeaderText{step}", $"Header{step}", 4.5);
            foreach (var pair in graphics) data.Add(variant, pair[0], pair[1], 3.0);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void Token_pair_meets_contrast(string variant, string foreground, string background, double minimum)
    {
        var tokens = Themes.Value[variant];
        var ratio = Contrast(tokens[$"M29.{foreground}"], tokens[$"M29.{background}"]);
        Assert.True(ratio >= minimum, $"{variant}: {foreground} on {background} is {ratio:0.00}, needs {minimum}");
    }

    [Fact]
    public void Light_and_dark_define_the_same_tokens() =>
        Assert.Equal(Themes.Value["Light"].Keys.Order(), Themes.Value["Dark"].Keys.Order());

    private static double Contrast(string a, string b)
    {
        var (la, lb) = (Luminance(a), Luminance(b));
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double Luminance(string hex)
    {
        double Channel(int offset)
        {
            var c = int.Parse(hex.AsSpan(hex.Length - 6 + offset, 2), NumberStyles.HexNumber) / 255.0;
            return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(0) + 0.7152 * Channel(2) + 0.0722 * Channel(4);
    }
}
