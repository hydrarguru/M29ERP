using M29.Client.ViewModels;
using M29.Contracts;

namespace M29.Client.Tests;

public class MainViewModelTests
{
    private static async Task<(MainViewModel Main, FakeApiClient Api)> LoggedIn(string role = Roles.Employee)
    {
        var api = new FakeApiClient { Login = _ => Task.FromResult(new LoginResponse("t", new UserDto(1, "a@m29.se", "A", role, true))) };
        var main = new MainViewModel(api);
        var login = (LoginViewModel)main.CurrentPage;
        login.Email = "a@m29.se";
        login.Password = "pw";
        await login.LoginCommand.ExecuteAsync(null);
        return (main, api);
    }

    [Fact]
    public async Task Show_time_opens_time_report()
    {
        var (main, _) = await LoggedIn();

        main.ShowTimeCommand.Execute(null);

        Assert.IsType<TimeReportViewModel>(main.CurrentPage);
    }

    [Fact]
    public async Task Opening_job_from_board_and_cancelling_returns_to_board()
    {
        var (main, _) = await LoggedIn();
        var board = (BoardViewModel)main.CurrentPage;

        board.NewJobCommand.Execute(null);
        var form = Assert.IsType<JobEditViewModel>(main.CurrentPage);
        form.CancelCommand.Execute(null);

        Assert.Same(board, main.CurrentPage);
    }

    [Fact]
    public async Task Open_files_from_job_shows_files_page_and_back_returns()
    {
        var (main, api) = await LoggedIn();
        api.Columns.Add(new ColumnDto(10, "Förfrågan", 0));
        api.Jobs.Add(new JobDto(9, "1001-2611-01", 1, "Kund AB", "Jobb", null, null, null, null, null, 10, 0, 1));
        var board = (BoardViewModel)main.CurrentPage;
        await board.LoadAsync();

        board.OpenJobCommand.Execute(board.Columns.SelectMany(c => c.Cards).Single());
        var form = Assert.IsType<JobEditViewModel>(main.CurrentPage);
        form.OpenFilesCommand.Execute(null);
        var files = Assert.IsType<FilesViewModel>(main.CurrentPage);
        files.CloseCommand.Execute(null);

        Assert.Same(form, main.CurrentPage);
    }

    [Fact]
    public async Task Open_follow_up_from_job_shows_page_and_back_returns()
    {
        var (main, api) = await LoggedIn();
        api.Columns.Add(new ColumnDto(10, "Förfrågan", 0));
        api.Jobs.Add(new JobDto(9, "1001-2611-01", 1, "Kund AB", "Jobb", null, null, null, null, null, 10, 0, 1));
        var board = (BoardViewModel)main.CurrentPage;
        await board.LoadAsync();

        board.OpenJobCommand.Execute(board.Columns.SelectMany(c => c.Cards).Single());
        var form = Assert.IsType<JobEditViewModel>(main.CurrentPage);
        form.OpenFollowUpCommand.Execute(null);
        var followUp = Assert.IsType<FollowUpViewModel>(main.CurrentPage);
        followUp.CloseCommand.Execute(null);

        Assert.Equal(main.IsAdmin, followUp.IsAdmin);
        Assert.Same(form, main.CurrentPage);
    }

    [Fact]
    public async Task Customers_page_opens_customer_form_and_returns_to_list()
    {
        var (main, _) = await LoggedIn();

        main.ShowCustomersCommand.Execute(null);
        var list = Assert.IsType<CustomerListViewModel>(main.CurrentPage);
        list.NewCustomerCommand.Execute(null);
        var form = Assert.IsType<CustomerEditViewModel>(main.CurrentPage);
        form.CancelCommand.Execute(null);

        Assert.Same(list, main.CurrentPage);
    }

    [Fact]
    public async Task Logout_returns_to_login()
    {
        var (main, api) = await LoggedIn();

        main.LogoutCommand.Execute(null);

        Assert.True(api.LoggedOut);
        Assert.IsType<LoginViewModel>(main.CurrentPage);
        Assert.Null(main.CurrentUser);
    }

    [Fact]
    public async Task Nav_items_hide_admin_for_employee()
    {
        var (main, _) = await LoggedIn();

        Assert.Equal(["Tavla", "Kunder", "Tid"], main.NavItems.Select(i => i.Label));
    }

    [Fact]
    public async Task Nav_items_include_admin_for_admin()
    {
        var (main, _) = await LoggedIn(Roles.Admin);

        Assert.Equal([NavSection.Board, NavSection.Customers, NavSection.Time, NavSection.Admin], main.NavItems.Select(i => i.Section));
    }

    [Fact]
    public async Task Login_selects_board_nav()
    {
        var (main, _) = await LoggedIn();

        Assert.Equal(NavSection.Board, main.SelectedNav?.Section);
        Assert.Equal("Tavla", main.PageTitle);
    }

    [Fact]
    public async Task Selecting_customers_nav_shows_customer_list()
    {
        var (main, _) = await LoggedIn();

        main.SelectedNav = main.NavItems.Single(i => i.Section == NavSection.Customers);

        Assert.IsType<CustomerListViewModel>(main.CurrentPage);
        Assert.Equal("Kunder", main.PageTitle);
    }

    [Fact]
    public async Task Show_command_selects_its_nav_item()
    {
        var (main, _) = await LoggedIn();

        main.ShowTimeCommand.Execute(null);

        Assert.Equal(NavSection.Time, main.SelectedNav?.Section);
    }

    [Fact]
    public async Task Opening_job_from_customers_keeps_customers_selected()
    {
        var (main, _) = await LoggedIn();
        main.ShowCustomersCommand.Execute(null);
        var list = (CustomerListViewModel)main.CurrentPage;

        list.NewCustomerCommand.Execute(null);

        Assert.Equal(NavSection.Customers, main.SelectedNav?.Section);
    }

    [Fact]
    public async Task Logout_clears_selected_nav()
    {
        var (main, _) = await LoggedIn();

        main.LogoutCommand.Execute(null);

        Assert.Null(main.SelectedNav);
        Assert.Empty(main.NavItems);
    }
}
