namespace M29.Client.ViewModels;

public enum NavSection
{
    Board,
    Customers,
    Archive,
    Time,
    Admin,
}

public sealed record NavItem(NavSection Section, string Label, string IconKey);
