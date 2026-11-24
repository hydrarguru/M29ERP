using System.Net;
using M29.Client.Api;
using M29.Client.ViewModels;
using M29.Contracts;

namespace M29.Client.Tests;

public class LoginTests
{
    private static readonly UserDto Admin = new(1, "admin@m29.se", "Admin", Roles.Admin, true);

    [Fact]
    public async Task Wrong_password_shows_swedish_error()
    {
        var vm = new LoginViewModel(new FakeApiClient(), _ => { }) { Email = "a@b.se", Password = "fel" };

        await vm.LoginCommand.ExecuteAsync(null);

        Assert.Equal("Fel e-post eller lösenord.", vm.Error);
    }

    [Fact]
    public async Task Network_failure_shows_server_error()
    {
        var api = new FakeApiClient { Login = _ => throw new HttpRequestException("down") };
        var vm = new LoginViewModel(api, _ => { }) { Email = "a@b.se", Password = "x" };

        await vm.LoginCommand.ExecuteAsync(null);

        Assert.Equal("Kunde inte nå servern.", vm.Error);
    }

    [Fact]
    public void Login_button_disabled_while_fields_empty()
    {
        var vm = new LoginViewModel(new FakeApiClient(), _ => { });

        Assert.False(vm.LoginCommand.CanExecute(null));
        vm.Email = "a@b.se";
        Assert.False(vm.LoginCommand.CanExecute(null));
        vm.Password = "x";
        Assert.True(vm.LoginCommand.CanExecute(null));
    }

    [Fact]
    public async Task Successful_login_navigates_to_board()
    {
        var api = new FakeApiClient { Login = _ => Task.FromResult(new LoginResponse("token", Admin)) };
        var main = new MainViewModel(api);
        var login = Assert.IsType<LoginViewModel>(main.CurrentPage);
        login.Email = Admin.Email;
        login.Password = "pw";

        await login.LoginCommand.ExecuteAsync(null);

        Assert.IsType<BoardViewModel>(main.CurrentPage);
        Assert.True(main.IsAdmin);
    }

    [Fact]
    public async Task Unauthorized_event_returns_to_login_with_message()
    {
        var api = new FakeApiClient { Login = _ => Task.FromResult(new LoginResponse("token", Admin)) };
        var main = new MainViewModel(api);
        var login = (LoginViewModel)main.CurrentPage;
        login.Email = Admin.Email;
        login.Password = "pw";
        await login.LoginCommand.ExecuteAsync(null);

        api.RaiseUnauthorized();

        var page = Assert.IsType<LoginViewModel>(main.CurrentPage);
        Assert.Equal(MainViewModel.LoggedOutMessage, page.Error);
        Assert.Null(main.CurrentUser);
    }
}
