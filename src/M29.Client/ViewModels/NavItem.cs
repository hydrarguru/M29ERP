namespace M29.Client.ViewModels;

public enum NavSection
{
    Board,
    Customers,
    Archive,
    Time,
    Nextcloud,
    Admin,
}

public sealed record NavItem(NavSection Section, string Label, string IconKey, string? CompactLabel = null)
{
    public string ShortLabel => CompactLabel ?? Label;
}
