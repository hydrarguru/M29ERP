using M29.Client.ViewModels;
using M29.Web.Services;

namespace M29.Web.Tests;

public class PageRoutesTests
{
    [Theory]
    [InlineData("", NavSection.Board)]
    [InlineData("customers", NavSection.Customers)]
    [InlineData("archive", NavSection.Archive)]
    [InlineData("time", NavSection.Time)]
    [InlineData("nextcloud", NavSection.Nextcloud)]
    [InlineData("admin", NavSection.Admin)]
    [InlineData("customers/", NavSection.Customers)]
    [InlineData("customers?q=x", NavSection.Customers)]
    public void Top_level_paths_map_to_their_section(string path, NavSection section) =>
        Assert.Equal(new PageRoute(section), PageRoutes.Parse(path));

    [Theory]
    [InlineData("job/1001-2611-01/overview", JobTab.Overview)]
    [InlineData("job/1001-2611-01/offers", JobTab.Offers)]
    [InlineData("job/1001-2611-01/files", JobTab.Files)]
    [InlineData("job/1001-2611-01/followup", JobTab.FollowUp)]
    [InlineData("job/1001-2611-01", JobTab.Overview)]
    public void Job_paths_map_to_job_and_tab(string path, JobTab tab) =>
        Assert.Equal(new PageRoute(NavSection.Board, "1001-2611-01", tab), PageRoutes.Parse(path));

    [Theory]
    [InlineData("nope")]
    [InlineData("job")]
    [InlineData("job/1001-2611-01/nope")]
    [InlineData("customers/5")]
    public void Unknown_paths_map_to_the_board(string path) => Assert.Equal(PageRoute.Board, PageRoutes.Parse(path));

    [Fact]
    public void Job_numbers_are_unescaped()
    {
        Assert.Equal("a b", PageRoutes.Parse("job/a%20b/files").JobNumber);
    }
}
