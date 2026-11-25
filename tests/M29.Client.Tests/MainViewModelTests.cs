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
}
