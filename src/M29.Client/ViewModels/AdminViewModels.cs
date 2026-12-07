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
    public ActivityAdminViewModel Activities { get; } = new(api);
    public ColumnAdminViewModel Columns { get; } = new(api);
    public SettingsAdminViewModel Settings { get; } = new(api);

    public Task LoadAsync() => Task.WhenAll(Users.LoadAsync(), Categories.LoadAsync(), Activities.LoadAsync(), Columns.LoadAsync(), Settings.LoadAsync());
}

public partial class SettingsAdminViewModel(IApiClient api) : ViewModelBase
{
    public const string SavedMessage = "Inställningarna är sparade. De gäller nya offerter; befintliga offerter behåller sina värden.";
    public const string InvalidMessage = "Kontrollera värdena: moms 0–100 % med högst två decimaler och dagar mellan 1 och 365.";
    public const string LogoSavedMessage = "Loggan är sparad och används på nya offert-PDF:er.";
    public const string LogoRemovedMessage = "Loggan är borttagen. Offert-PDF:erna använder standardloggan.";
    public const string LogoInvalidMessage = "Loggan måste vara en PNG- eller JPEG-bild på högst 1 MB.";
    private readonly IApiClient _api = api;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLogo))]
    [NotifyCanExecuteChangedFor(nameof(RemoveLogoCommand))]
    public partial byte[]? Logo { get; set; }

    public bool HasLogo => Logo is not null;

    [ObservableProperty] public partial decimal? VatPercent { get; set; } = SettingsDto.DefaultVatPercent;
    [ObservableProperty] public partial decimal? ValidDays { get; set; } = SettingsDto.DefaultDays;
    [ObservableProperty] public partial decimal? PaymentDays { get; set; } = SettingsDto.DefaultDays;
    [ObservableProperty] public partial string? CompanyName { get; set; }
    [ObservableProperty] public partial string? CompanyAddress { get; set; }
    [ObservableProperty] public partial string? CompanyOrgNo { get; set; }
    [ObservableProperty] public partial string? CompanyPhone { get; set; }
    [ObservableProperty] public partial string? CompanyEmail { get; set; }
    [ObservableProperty] public partial string? Message { get; set; }

    public async Task LoadAsync() => Message = await ErrorMessages.RunAsync(async () =>
    {
        Apply(await _api.GetSettingsAsync());
        Logo = await _api.GetLogoAsync();
    });

    public async Task UploadLogoAsync(byte[] content)
    {
        var error = await ErrorMessages.RunAsync(async () =>
        {
            await _api.UploadLogoAsync(content);
            Logo = content;
        }, status => status == HttpStatusCode.BadRequest ? LogoInvalidMessage : null);
        Message = error ?? LogoSavedMessage;
    }

    [RelayCommand(CanExecute = nameof(HasLogo))]
    private async Task RemoveLogoAsync()
    {
        var error = await ErrorMessages.RunAsync(async () =>
        {
            await _api.DeleteLogoAsync();
            Logo = null;
        });
        Message = error ?? LogoRemovedMessage;
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        var settings = new SettingsDto(VatPercent ?? SettingsDto.DefaultVatPercent, (int)(ValidDays ?? SettingsDto.DefaultDays), (int)(PaymentDays ?? SettingsDto.DefaultDays),
            Blank(CompanyName), Blank(CompanyAddress), Blank(CompanyOrgNo), Blank(CompanyPhone), Blank(CompanyEmail));
        var error = await ErrorMessages.RunAsync(async () => Apply(await _api.SaveSettingsAsync(settings)),
            status => status == HttpStatusCode.BadRequest ? InvalidMessage : null);
        Message = error ?? SavedMessage;
    }

    private void Apply(SettingsDto settings)
    {
        (VatPercent, ValidDays, PaymentDays) = (settings.VatPercent, settings.ValidDays, settings.PaymentDays);
        (CompanyName, CompanyAddress, CompanyOrgNo, CompanyPhone, CompanyEmail) =
            (settings.CompanyName, settings.CompanyAddress, settings.CompanyOrgNo, settings.CompanyPhone, settings.CompanyEmail);
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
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
                status => status == HttpStatusCode.Conflict ? "Kolumnen har uppdrag, även arkiverade, och kan inte tas bort." : null);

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

public partial class ActivityAdminViewModel(IApiClient api) : ViewModelBase
{
    private const string DuplicateName = "Det finns redan en aktivitet med det namnet.";
    private readonly IApiClient _api = api;

    public ObservableCollection<ActivityDto> Activities { get; } = [];

    [ObservableProperty] public partial string NewName { get; set; } = "";
    [ObservableProperty] public partial ActivityDto? Selected { get; set; }
    [ObservableProperty] public partial string EditName { get; set; } = "";
    [ObservableProperty] public partial string? Message { get; set; }

    partial void OnSelectedChanged(ActivityDto? value) => EditName = value?.Name ?? "";

    public async Task LoadAsync() => Message = await ErrorMessages.RunAsync(async () =>
    {
        Activities.Clear();
        foreach (var activity in await _api.GetActivitiesAsync()) Activities.Add(activity);
    });

    [RelayCommand]
    private async Task AddAsync()
    {
        if (string.IsNullOrWhiteSpace(NewName)) return;
        await ChangeAsync(() => _api.SaveActivityAsync(null, new SaveNameRequest(NewName.Trim())),
            status => status == HttpStatusCode.Conflict ? DuplicateName : null);
        if (Message is null) NewName = "";
    }

    [RelayCommand]
    private Task RenameAsync() =>
        Selected is null || string.IsNullOrWhiteSpace(EditName)
            ? Task.CompletedTask
            : ChangeAsync(() => _api.SaveActivityAsync(Selected.Id, new SaveNameRequest(EditName.Trim())),
                status => status == HttpStatusCode.Conflict ? DuplicateName : null);

    [RelayCommand]
    private Task DeleteAsync(ActivityDto activity) =>
        ChangeAsync(() => _api.DeleteActivityAsync(activity.Id),
            status => status == HttpStatusCode.Conflict ? "Aktiviteten används och kan inte tas bort." : null);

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
