namespace M29.Client.ViewModels;

public sealed record StatusTipSection(string Heading, string IconKey, string Body, bool ShowDivider)
{
    public static IReadOnlyList<StatusTipSection> Parse(string? tip) =>
        (tip ?? string.Empty).Split("\n\n", StringSplitOptions.RemoveEmptyEntries)
            .Select((block, index) =>
            {
                var lines = block.Split('\n');
                return new StatusTipSection(lines[0], IconFor(lines[0]), string.Join('\n', lines.Skip(1)), index > 0);
            })
            .ToList();

    private static string IconFor(string heading) =>
        heading.StartsWith("Server") ? "Icon.Server" : heading.StartsWith("Databas") ? "Icon.Database" : "Icon.Folder";
}
