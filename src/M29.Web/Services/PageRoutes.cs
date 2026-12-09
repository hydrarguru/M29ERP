using M29.Client.ViewModels;

namespace M29.Web.Services;

public sealed record PageRoute(NavSection Section, string? JobNumber = null, JobTab Tab = JobTab.Overview)
{
    public static readonly PageRoute Board = new(NavSection.Board);
}

public static class PageRoutes
{
    private static readonly (NavSection Section, string Path)[] Sections =
    [
        (NavSection.Board, ""), (NavSection.Customers, "customers"), (NavSection.Archive, "archive"),
        (NavSection.Time, "time"), (NavSection.Nextcloud, "nextcloud"), (NavSection.Admin, "admin"),
    ];

    private static readonly (JobTab Tab, string Segment)[] Tabs =
        [(JobTab.Overview, "overview"), (JobTab.Offers, "offers"), (JobTab.Files, "files"), (JobTab.FollowUp, "followup")];

    public static string? PathFor(ViewModelBase? page) => page switch
    {
        BoardViewModel => "",
        CustomerListViewModel or CustomerEditViewModel => "customers",
        ArchiveViewModel => "archive",
        TimeReportViewModel => "time",
        NextcloudViewModel => "nextcloud",
        AdminViewModel => "admin",
        IJobPage { Job: { } job } jobPage => $"job/{Uri.EscapeDataString(job.Number)}/{Tabs.First(t => t.Tab == jobPage.Tab).Segment}",
        _ => null,
    };

    public static PageRoute Parse(string relativePath)
    {
        var segments = relativePath.Split('?', '#')[0].Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments is ["job", var number, var tab]
            && Tabs.FirstOrDefault(t => t.Segment == tab) is { Segment: not null } found)
            return new PageRoute(NavSection.Board, Uri.UnescapeDataString(number), found.Tab);
        if (segments is ["job", var onlyNumber])
            return new PageRoute(NavSection.Board, Uri.UnescapeDataString(onlyNumber));
        return segments is [var section] && Sections.FirstOrDefault(s => s.Path == section) is { Path: not null } match
            ? new PageRoute(match.Section)
            : PageRoute.Board;
    }

    public static Task<bool> GoToAsync(MainViewModel main, PageRoute route) =>
        route.JobNumber is { } number ? main.GoToJobAsync(number, route.Tab) : main.GoToSectionAsync(route.Section);
}
