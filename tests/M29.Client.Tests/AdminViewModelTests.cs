using System.Net;
using M29.Client.Api;
using M29.Client.ViewModels;
using M29.Contracts;

namespace M29.Client.Tests;

public class AdminViewModelTests
{
    private static FakeApiClient Api()
    {
        var api = new FakeApiClient
        {
            Login = r => Task.FromResult(new LoginResponse("t", new UserDto(1, r.Username, "X", r.Username.StartsWith("admin") ? Roles.Admin : Roles.Employee, true))),
        };
        api.Columns.AddRange([new ColumnDto(10, "A", 0), new ColumnDto(20, "B", 1), new ColumnDto(30, "C", 2)]);
        api.Categories.Add(new CategoryDto(3, "Montage"));
        api.Users.Add(new UserDto(5, "anna", "Anna", Roles.Employee, true));
        return api;
    }

    private static async Task<MainViewModel> LoggedInAs(FakeApiClient api, string username)
    {
        var main = new MainViewModel(api);
        var login = (LoginViewModel)main.CurrentPage;
        login.Username = username;
        login.Password = "pw";
        await login.LoginCommand.ExecuteAsync(null);
        return main;
    }

    [Fact]
    public async Task Admin_menu_hidden_for_employee()
    {
        var employee = await LoggedInAs(Api(), "anna");
        var admin = await LoggedInAs(Api(), "admin");

        Assert.False(employee.ShowAdminCommand.CanExecute(null));
        Assert.True(admin.ShowAdminCommand.CanExecute(null));
        admin.ShowAdminCommand.Execute(null);
        Assert.IsType<AdminViewModel>(admin.CurrentPage);
    }

    [Fact]
    public async Task Move_column_up_sends_new_order()
    {
        var api = Api();
        var vm = new ColumnAdminViewModel(api);
        await vm.LoadAsync();

        await vm.MoveUpCommand.ExecuteAsync(vm.Columns[2]);

        Assert.Equal([10, 30, 20], Assert.Single(api.Calls.OfType<ReorderRequest>()).Ids);
        Assert.False(vm.MoveUpCommand.CanExecute(vm.Columns[0]));
        Assert.False(vm.MoveDownCommand.CanExecute(vm.Columns[^1]));
    }

    [Fact]
    public async Task Delete_column_in_use_shows_message()
    {
        var api = Api();
        var vm = new ColumnAdminViewModel(api);
        await vm.LoadAsync();
        api.NextError = new ApiException(HttpStatusCode.Conflict);

        await vm.DeleteCommand.ExecuteAsync(vm.Columns[0]);

        Assert.Equal("Kolumnen har uppdrag, även arkiverade, och kan inte tas bort.", vm.Message);
    }

    [Fact]
    public async Task Add_and_rename_column()
    {
        var api = Api();
        var vm = new ColumnAdminViewModel(api);
        await vm.LoadAsync();

        vm.NewName = " Arkiv ";
        await vm.AddCommand.ExecuteAsync(null);
        vm.Selected = vm.Columns[0];
        vm.EditName = "Inkommet";
        await vm.RenameCommand.ExecuteAsync(null);

        Assert.Contains(("save-column", (int?)null, new SaveNameRequest("Arkiv")), api.Calls.OfType<(string, int?, SaveNameRequest)>());
        Assert.Contains(("save-column", (int?)10, new SaveNameRequest("Inkommet")), api.Calls.OfType<(string, int?, SaveNameRequest)>());
    }

    [Fact]
    public async Task Saving_flags_for_the_selected_column_calls_api()
    {
        var api = Api();
        var vm = new ColumnAdminViewModel(api);
        await vm.LoadAsync();
        vm.Selected = vm.Columns[1];
        vm.EditIsDone = true;
        vm.EditIsApproved = true;

        await vm.SaveFlagsCommand.ExecuteAsync(null);

        Assert.Contains(("set-column-flags", 20, new SetColumnFlagsRequest(true, true)), api.Calls.OfType<(string, int, SetColumnFlagsRequest)>());
    }

    [Fact]
    public async Task Selecting_a_column_loads_its_flags()
    {
        var api = Api();
        api.Columns[2] = api.Columns[2] with { IsDone = true };
        var vm = new ColumnAdminViewModel(api);
        await vm.LoadAsync();

        vm.Selected = vm.Columns[2];

        Assert.True(vm.EditIsDone);
        Assert.False(vm.EditIsApproved);
    }

    [Fact]
    public async Task Delete_category_in_use_shows_message()
    {
        var api = Api();
        var vm = new CategoryAdminViewModel(api);
        await vm.LoadAsync();
        api.NextError = new ApiException(HttpStatusCode.Conflict);

        await vm.DeleteCommand.ExecuteAsync(vm.Categories[0]);

        Assert.Equal("Kategorin används och kan inte tas bort.", vm.Message);
    }

    [Fact]
    public async Task Activities_are_listed_added_and_deleted_with_in_use_message()
    {
        var api = Api();
        api.Activities.Add(new ActivityDto(1, "Montering"));
        var vm = new ActivityAdminViewModel(api);
        await vm.LoadAsync();
        vm.NewName = " Resa ";

        await vm.AddCommand.ExecuteAsync(null);
        api.NextError = new ApiException(HttpStatusCode.Conflict);
        await vm.DeleteCommand.ExecuteAsync(vm.Activities[0]);

        Assert.Equal(("save-activity", (int?)null, new SaveNameRequest("Resa")), api.Calls[0]);
        Assert.Equal("Aktiviteten används och kan inte tas bort.", vm.Message);
    }

    [Fact]
    public async Task Deactivate_user_sends_active_false()
    {
        var api = Api();
        var vm = new UserAdminViewModel(api);
        await vm.LoadAsync();

        await vm.ToggleActiveCommand.ExecuteAsync(vm.Users[0]);

        var (id, request) = Assert.Single(api.Calls.OfType<(int, UpdateUserRequest)>());
        Assert.Equal((5, new UpdateUserRequest("Anna", Roles.Employee, false, null)), (id, request));
    }

    [Fact]
    public async Task Removing_last_admin_shows_message()
    {
        var api = Api();
        var vm = new UserAdminViewModel(api);
        await vm.LoadAsync();

        api.NextError = new ApiException(HttpStatusCode.Conflict);
        await vm.ToggleActiveCommand.ExecuteAsync(vm.Users[0]);
        var deactivate = vm.Message;
        api.NextError = new ApiException(HttpStatusCode.Conflict);
        await vm.ToggleAdminCommand.ExecuteAsync(vm.Users[0]);

        Assert.Equal((UserAdminViewModel.LastAdmin, UserAdminViewModel.LastAdmin), (deactivate, vm.Message));
    }

    [Fact]
    public async Task Create_user_sends_role_and_clears_form()
    {
        var api = Api();
        var vm = new UserAdminViewModel(api);
        await vm.LoadAsync();
        vm.NewUsername = "ny";
        vm.NewName = "Ny Person";
        vm.NewPassword = "password-1";
        vm.NewIsAdmin = true;

        await vm.CreateCommand.ExecuteAsync(null);

        Assert.Equal(new CreateUserRequest("ny", "Ny Person", "password-1", Roles.Admin), Assert.Single(api.Calls.OfType<CreateUserRequest>()));
        Assert.Equal("", vm.NewPassword);
    }

    [Fact]
    public async Task Duplicate_username_shows_message()
    {
        var api = Api();
        var vm = new UserAdminViewModel(api) { NewUsername = "anna", NewName = "Anna", NewPassword = "password-1" };
        api.NextError = new ApiException(HttpStatusCode.Conflict);

        await vm.CreateCommand.ExecuteAsync(null);

        Assert.Equal("Användarnamnet används redan.", vm.Message);
    }

    [Fact]
    public async Task Reset_password_sends_new_password()
    {
        var api = Api();
        var vm = new UserAdminViewModel(api);
        await vm.LoadAsync();
        vm.Selected = vm.Users[0];
        vm.ResetPassword = "new-password-1";

        await vm.ResetPasswordCommand.ExecuteAsync(null);

        var (_, request) = Assert.Single(api.Calls.OfType<(int, UpdateUserRequest)>());
        Assert.Equal("new-password-1", request.NewPassword);
    }

    [Fact]
    public async Task Logo_loads_with_the_settings()
    {
        var api = new FakeApiClient { Logo = [1, 2, 3] };
        var vm = new SettingsAdminViewModel(api);

        await vm.LoadAsync();

        Assert.True(vm.HasLogo);
        Assert.Equal<byte>([1, 2, 3], vm.Logo!);
    }

    [Fact]
    public async Task Uploading_a_logo_sends_it_and_shows_it()
    {
        var api = new FakeApiClient();
        var vm = new SettingsAdminViewModel(api);

        await vm.UploadLogoAsync([9, 9]);

        Assert.Equal<byte>([9, 9], api.Logo!);
        Assert.Equal<byte>([9, 9], vm.Logo!);
        Assert.Equal(SettingsAdminViewModel.LogoSavedMessage, vm.Message);
    }

    [Fact]
    public async Task Rejected_logo_shows_the_invalid_message_and_keeps_the_old_one()
    {
        var api = new FakeApiClient { Logo = [1] };
        var vm = new SettingsAdminViewModel(api);
        await vm.LoadAsync();
        api.NextError = new ApiException(HttpStatusCode.BadRequest);

        await vm.UploadLogoAsync([9]);

        Assert.Equal(SettingsAdminViewModel.LogoInvalidMessage, vm.Message);
        Assert.Equal<byte>([1], vm.Logo!);
    }

    [Fact]
    public async Task Removing_the_logo_clears_it()
    {
        var api = new FakeApiClient { Logo = [1] };
        var vm = new SettingsAdminViewModel(api);
        await vm.LoadAsync();

        await vm.RemoveLogoCommand.ExecuteAsync(null);

        Assert.Null(api.Logo);
        Assert.False(vm.HasLogo);
        Assert.False(vm.RemoveLogoCommand.CanExecute(null));
    }

    [Fact]
    public async Task Settings_load_into_the_form()
    {
        var api = new FakeApiClient { Settings = SettingsDto.Defaults with { VatPercent = 12m, CompanyName = "M29 Kreateam AB" } };
        var vm = new SettingsAdminViewModel(api);

        await vm.LoadAsync();

        Assert.Equal((12m, 30m, "M29 Kreateam AB"), (vm.VatPercent, vm.ValidDays, vm.CompanyName));
    }

    [Fact]
    public async Task Saving_settings_sends_the_form_values()
    {
        var api = new FakeApiClient();
        var vm = new SettingsAdminViewModel(api);
        await vm.LoadAsync();
        vm.VatPercent = 6m;
        vm.ValidDays = 14m;
        vm.PaymentDays = 10m;
        vm.CompanyName = "M29 Kreateam AB";
        vm.CompanyAddress = "Gatan 1";

        await vm.SaveCommand.ExecuteAsync(null);

        var saved = Assert.Single(api.Calls.OfType<SettingsDto>());
        Assert.Equal((6m, 14, 10, "M29 Kreateam AB", "Gatan 1"), (saved.VatPercent, saved.ValidDays, saved.PaymentDays, saved.CompanyName, saved.CompanyAddress));
        Assert.Equal(SettingsAdminViewModel.SavedMessage, vm.Message);
    }

    [Fact]
    public async Task Saving_invalid_settings_shows_a_message()
    {
        var api = new FakeApiClient();
        var vm = new SettingsAdminViewModel(api);
        await vm.LoadAsync();
        api.NextError = new ApiException(HttpStatusCode.BadRequest);

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal(SettingsAdminViewModel.InvalidMessage, vm.Message);
    }

    [Fact]
    public async Task Blank_company_fields_are_sent_as_null()
    {
        var api = new FakeApiClient();
        var vm = new SettingsAdminViewModel(api);
        await vm.LoadAsync();
        vm.CompanyName = "  ";

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Null(Assert.Single(api.Calls.OfType<SettingsDto>()).CompanyName);
    }
}
