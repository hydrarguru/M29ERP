using System.Text.RegularExpressions;
using System.Xml.Linq;
using Avalonia.Styling;
using M29.Web.Services;

namespace M29.Web.Tests;

public partial class ThemeTests
{
    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    [Theory]
    [InlineData("Light", "light")]
    [InlineData("Dark", "dark")]
    [InlineData("Default", null)]
    public void Variant_maps_to_the_html_attribute(string variant, string? expected)
    {
        ThemeVariant value = variant switch { "Light" => ThemeVariant.Light, "Dark" => ThemeVariant.Dark, _ => ThemeVariant.Default };

        Assert.Equal(expected, ThemeAttribute.From(value));
    }

    public static TheoryData<string> Variants() => ["Light", "Dark"];

    [Theory]
    [MemberData(nameof(Variants))]
    public void Css_tokens_match_the_avalonia_tokens(string variant)
    {
        var axaml = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Tokens.axaml"))
            .Descendants()
            .Single(e => e.Name.LocalName == "ResourceDictionary" && (string?)e.Attribute(X + "Key") == variant)
            .Elements()
            .Where(e => e.Name.LocalName == "SolidColorBrush")
            .ToDictionary(e => CssName((string)e.Attribute(X + "Key")!), e => ((string)e.Attribute("Color")!).ToLowerInvariant());

        var css = CssBlock(variant == "Light" ? ":root,\n:root[data-theme=\"light\"]" : ":root[data-theme=\"dark\"]");

        foreach (var (name, color) in axaml) Assert.Equal(color, css[name]);
        Assert.Equal(axaml.Count, css.Keys.Count(k => k != "--m29-warning-stripe"));
    }

    [Fact]
    public void System_dark_block_matches_the_dark_block()
    {
        var dark = CssBlock(":root[data-theme=\"dark\"]");
        var system = CssBlock(":root:not([data-theme=\"light\"]):not([data-theme=\"dark\"])");

        Assert.Equal(dark, system);
    }

    private static string CssName(string key) => "--m29-" + UpperCase().Replace(key["M29.".Length..], "-$1").TrimStart('-').ToLowerInvariant();

    private static Dictionary<string, string> CssBlock(string selector)
    {
        var css = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "theme.css"));
        var start = css.IndexOf(selector + " {", StringComparison.Ordinal);
        Assert.True(start >= 0, $"No block for {selector}");
        var body = css[(css.IndexOf('{', start) + 1)..css.IndexOf('}', start)];
        return Declaration().Matches(body).ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value.Trim());
    }

    [GeneratedRegex("(?<!^)([A-Z])")]
    private static partial Regex UpperCase();

    [GeneratedRegex(@"(--m29-[\w-]+):\s*([^;]+);")]
    private static partial Regex Declaration();
}
