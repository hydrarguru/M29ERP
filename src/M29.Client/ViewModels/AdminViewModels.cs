using System.Collections.ObjectModel;
using System.Net;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using M29.Client.Api;
using M29.Contracts;

namespace M29.Client.ViewModels;

public sealed class AdminViewModel(IApiClient api) : ViewModelBase
{
    public UserAdminViewModel Users { get; } = new(api);
    public CategoryAdminViewModel Categories { get; } = new(api);
    public ColumnAdminViewModel Columns { get; } = new(api);

    public Task LoadAsync() => Task.WhenAll(Users.LoadAsync(), Categories.LoadAsync(), Columns.LoadAsync());
}

public partial class ColumnAdminViewModel(IApiClient api) : ViewModelBase
{
    private readonly IApiClient _api = api;

    public ObservableCollection<ColumnDto> Columns { get; } = [];

    [ObservableProperty] public partial string NewName { get; set; } = "";
    [ObservableProperty] public partial ColumnDto? Selected { get; set; }
    [ObservableProperty] public partial string EditName { get; set; } = "";
    [ObservableProperty] public partial bool EditIsDone { get; set; }
    [ObservableProperty] public partial bool EditIsApproved { get; set; }
    [ObservableProperty] public partial string? Message { get; set; }

    partial void OnSelectedChanged(ColumnDto? value)
    {
        EditName = value?.Name ?? "";
        EditIsDone = value?.IsDone ?? false;
        EditIsApproved = value?.IsApproved ?? false;
    }

    public async Task LoadAsync() => Message = await ErrorMessages.RunAsync(async () =>
    {
        Columns.Clear();
        foreach (var column in await _api.GetColumnsAsync()) Columns.Add(column);
        MoveUpCommand.NotifyCanExecuteChanged();
        MoveDownCommand.NotifyCanExecuteChanged();
    });

    [RelayCommand]
    private async Task AddAsync()
    {
        if (string.IsNullOrWhiteSpace(NewName)) return;
        await ChangeAsync(() => _api.SaveColumnAsync(null, new SaveNameRequest(NewName.Trim())));
        if (Message is null) NewName = "";
    }

    [RelayCommand]
    private Task RenameAsync() =>
        Selected is null || string.IsNullOrWhiteSpace(EditName)
            ? Task.CompletedTask
            : ChangeAsync(() => _api.SaveColumnAsync(Selected.Id, new SaveNameRequest(EditName.Trim())));

    [RelayCommand]
    private Task SaveFlagsAsync() =>
        Selected is null
            ? Task.CompletedTask
            : ChangeAsync(() => _api.SetColumnFlagsAsync(Selected.Id, new SetColumnFlagsRequest(EditIsDone, EditIsApproved)));

    [RelayCommand(CanExecute = nameof(CanMoveUp))]
    private Task MoveUpAsync(ColumnDto column) => MoveAsync(column, -1);

    private bool CanMoveUp(ColumnDto? column) => column is not null && Columns.IndexOf(column) > 0;

    [RelayCommand(CanExecute = nameof(CanMoveDown))]
    private Task MoveDownAsync(ColumnDto column) => MoveAsync(column, +1);

    private bool CanMoveDown(ColumnDto? column) => column is not null && Columns.IndexOf(column) is var i && i >= 0 && i < Columns.Count - 1;

    [RelayCommand]
    private Task DeleteAsync(ColumnDto column) =>
        Columns.Count == 1
            ? Task.FromResult(Message = "Tavlan måste ha minst en kolumn.")
            : ChangeAsync(() => _api.DeleteColumnAsync(column.Id),
                status => status == HttpStatusCode.Conflict ? "Kolumnen har uppdrag och kan inte tas bort." : null);

    private Task MoveAsync(ColumnDto column, int direction)
    {
        var ids = Columns.Select(c => c.Id).ToList();
        var index = ids.IndexOf(column.Id);
        (ids[index], ids[index + direction]) = (ids[index + direction], ids[index]);
        return ChangeAsync(() => _api.ReorderColumnsAsync(new ReorderRequest(ids)));
    }

    private async Task ChangeAsync(Func<Task> change, Func<HttpStatusCode, string?>? describe = null)
    {
        var error = await ErrorMessages.RunAsync(change, describe);
        await LoadAsync();
        Message = error;
    }
}

public partial class CategoryAdminViewModel(IApiClient api) : ViewModelBase
{
    private const string DuplicateName = "Det finns redan en kategori med det namnet.";
    private readonly IApiClient _api = api;

    public ObservableCollection<CategoryDto> Categories { get; } = [];

    [ObservableProperty] public partial string NewName { get; set; } = "";
    [ObservableProperty] public partial CategoryDto? Selected { get; set; }
    [ObservableProperty] public partial string EditName { get; set; } = "";
    [ObservableProperty] public partial string? Message { get; set; }

    partial void OnSelectedChanged(CategoryDto? value) => EditName = value?.Name ?? "";

    public async Task LoadAsync() => Message = await ErrorMessages.RunAsync(async () =>
    {
        Categories.Clear();
        foreach (var category in await _api.GetCategoriesAsync()) Categories.Add(category);
    });

    [RelayCommand]
    private async Task AddAsync()
    {
        if (string.IsNullOrWhiteSpace(NewName)) return;
        await ChangeAsync(() => _api.SaveCategoryAsync(null, new SaveNameRequest(NewName.Trim())),
            status => status == HttpStatusCode.Conflict ? DuplicateName : null);
        if (Message is null) NewName = "";
    }

    [RelayCommand]
    private Task RenameAsync() =>
        Selected is null || string.IsNullOrWhiteSpace(EditName)
            ? Task.CompletedTask
            : ChangeAsync(() => _api.SaveCategoryAsync(Selected.Id, new SaveNameRequest(EditName.Trim())),
                status => status == HttpStatusCode.Conflict ? DuplicateName : null);

    [RelayCommand]
    private Task DeleteAsync(CategoryDto category) =>
        ChangeAsync(() => _api.DeleteCategoryAsync(category.Id),
            status => status == HttpStatusCode.Conflict ? "Kategorin används och kan inte tas bort." : null);

    private async Task ChangeAsync(Func<Task> change, Func<HttpStatusCode, string?>? describe = null)
    {
        var error = await ErrorMessages.RunAsync(change, describe);
        await LoadAsync();
        Message = error;
    }
}

public partial class UserAdminViewModel(IApiClient api) : ViewModelBase
{
    private const string InvalidUser = "Kontrollera uppgifterna. Användarnamnet ska ha 3–50 tecken (a–ö, 0–9, . _ -) och lösenordet minst 8 tecken.";
    public const string LastAdmin = "Minst en aktiv admin måste finnas kvar.";
    private readonly IApiClient _api = api;

    public ObservableCollection<UserDto> Users { get; } = [];

    [ObservableProperty] public partial string NewUsername { get; set; } = "";
    [ObservableProperty] public partial string NewName { get; set; } = "";
    [ObservableProperty] public partial string NewPassword { get; set; } = "";
    [ObservableProperty] public partial bool NewIsAdmin { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ResetPasswordCommand))]
    public partial UserDto? Selected { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ResetPasswordCommand))]
    public partial string ResetPassword { get; set; } = "";

    [ObservableProperty] public partial string? Message { get; set; }

    public async Task LoadAsync() => Message = await ErrorMessages.RunAsync(async () =>
    {
        Users.Clear();
        foreach (var user in await _api.GetUsersAsync(activeOnly: false)) Users.Add(user);
    });

    [RelayCommand]
    private async Task CreateAsync()
    {
        var request = new CreateUserRequest(NewUsername.Trim(), NewName.Trim(), NewPassword, NewIsAdmin ? Roles.Admin : Roles.Employee);
        await ChangeAsync(() => _api.CreateUserAsync(request), status => status switch
        {
            HttpStatusCode.Conflict => "Användarnamnet används redan.",
            HttpStatusCode.BadRequest => InvalidUser,
            _ => null,
        });
        if (Message is not null) return;
        NewUsername = NewName = NewPassword = "";
        NewIsAdmin = false;
    }

    [RelayCommand]
    private Task ToggleActiveAsync(UserDto user) =>
        ChangeAsync(() => _api.UpdateUserAsync(user.Id, new UpdateUserRequest(user.Name, user.Role, !user.Active, null)), DescribeLastAdmin);

    [RelayCommand]
    private Task ToggleAdminAsync(UserDto user) =>
        ChangeAsync(() => _api.UpdateUserAsync(user.Id,
            new UpdateUserRequest(user.Name, user.Role == Roles.Admin ? Roles.Employee : Roles.Admin, user.Active, null)), DescribeLastAdmin);

    private static string? DescribeLastAdmin(HttpStatusCode status) => status == HttpStatusCode.Conflict ? LastAdmin : null;

    [RelayCommand(CanExecute = nameof(CanResetPassword))]
    private async Task ResetPasswordAsync()
    {
        var user = Selected!;
        await ChangeAsync(() => _api.UpdateUserAsync(user.Id, new UpdateUserRequest(user.Name, user.Role, user.Active, ResetPassword)),
            status => status == HttpStatusCode.BadRequest ? InvalidUser : null);
        if (Message is null) ResetPassword = "";
    }

    private bool CanResetPassword() => Selected is not null && ResetPassword.Length > 0;

    private async Task ChangeAsync(Func<Task> change, Func<HttpStatusCode, string?>? describe = null)
    {
        var error = await ErrorMessages.RunAsync(change, describe);
        await LoadAsync();
        Message = error;
    }
}
