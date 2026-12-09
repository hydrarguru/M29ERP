using System.Net;
using M29.Client.Api;
using M29.Client.ViewModels;
using M29.Contracts;

namespace M29.Client.Tests;

public class JobEditViewModelTests
{
    private static FakeApiClient Api()
    {
        var api = new FakeApiClient();
        api.Customers.Add(new CustomerDto(1, 1001, "Kund AB", null, null, null, null, null));
        api.Categories.Add(new CategoryDto(3, "Montage"));
        api.Users.AddRange([new UserDto(1, "a@m29.se", "Aktiv", Roles.Employee, true), new UserDto(2, "s@m29.se", "Slutat", Roles.Employee, false)]);
        api.Columns.Add(new ColumnDto(10, "Förfrågan", 0));
        return api;
    }

    private static async Task<JobEditViewModel> NewJob(FakeApiClient api, Action<JobDto?>? close = null)
    {
        var vm = new JobEditViewModel(api, null, null, close ?? (_ => { }));
        await vm.LoadAsync();
        return vm;
    }

    [Fact]
    public async Task Save_disabled_until_required_fields_set()
    {
        var vm = await NewJob(Api());

        Assert.False(vm.SaveCommand.CanExecute(null));
        vm.Title = "Mässmonter";
        Assert.False(vm.SaveCommand.CanExecute(null));
        vm.SelectedCustomer = vm.CustomerOptions[0];
        Assert.True(vm.SaveCommand.CanExecute(null));
    }

    [Fact]
    public async Task Delivery_before_start_shows_error_without_calling_api()
    {
        var api = Api();
        var vm = await NewJob(api);
        vm.Title = "Mässmonter";
        vm.SelectedCustomer = vm.CustomerOptions[0];
        vm.StartDate = new DateTime(2026, 11, 30);
        vm.DeliveryDate = new DateTime(2026, 11, 29);

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal("Leveransdatum kan inte vara före startdatum.", vm.Error);
        Assert.Empty(api.Calls);
    }

    [Fact]
    public async Task Responsible_list_contains_only_active_users_plus_none()
    {
        var vm = await NewJob(Api());

        Assert.Equal(["Ingen ansvarig", "Aktiv"], vm.ResponsibleOptions.Select(u => u.Name));
    }

    [Fact]
    public async Task Existing_job_keeps_inactive_responsible_in_list()
    {
        var api = Api();
        var job = new JobDto(9, "1001-2611-01", 1, "Kund AB", "Jobb", null, null, 2, null, null, 10, 0, 3);
        var vm = new JobEditViewModel(api, job, null, _ => { });
        await vm.LoadAsync();

        Assert.Equal("Slutat", vm.SelectedResponsible?.Name);
        Assert.False(vm.CanChangeCustomer);
    }

    [Fact]
    public async Task New_job_sends_dates_and_optional_fields()
    {
        var api = Api();
        JobDto? closedWith = null;
        var vm = await NewJob(api, j => closedWith = j);
        vm.Title = " Mässmonter ";
        vm.SelectedCustomer = vm.CustomerOptions[0];
        vm.SelectedCategory = vm.CategoryOptions[1];
        vm.SelectedResponsible = vm.ResponsibleOptions[0];
        vm.StartDate = new DateTime(2026, 11, 2);
        vm.DeliveryDate = new DateTime(2026, 11, 30);

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal(new SaveJobRequest(1, "Mässmonter", null, 3, null, new DateOnly(2026, 11, 2), new DateOnly(2026, 11, 30)),
            Assert.Single(api.Calls.OfType<SaveJobRequest>()));
        Assert.NotNull(closedWith);
    }

    [Fact]
    public async Task New_job_from_customer_folder_preselects_customer()
    {
        var api = Api();
        var vm = new JobEditViewModel(api, null, 1, _ => { });

        await vm.LoadAsync();

        Assert.Equal(1, vm.SelectedCustomer?.Id);
    }

    [Fact]
    public void New_job_form_cannot_switch_tabs()
    {
        var vm = new JobEditViewModel(Api(), null, null, _ => { }, _ => { });

        Assert.False(vm.ShowTabCommand.CanExecute(JobTab.Offers));
    }

    [Fact]
    public void Existing_job_form_switches_tab()
    {
        JobTab? shown = null;
        var job = new JobDto(9, "1001-2611-01", 1, "Kund AB", "Jobb", null, null, null, null, null, 10, 0, 3);
        var vm = new JobEditViewModel(Api(), job, null, _ => { }, t => shown = t);

        vm.ShowTabCommand.Execute(JobTab.Files);

        Assert.Equal(JobTab.Files, shown);
    }

    [Fact]
    public async Task Reloading_form_keeps_unsaved_edits()
    {
        var job = new JobDto(9, "1001-2611-01", 1, "Kund AB", "Jobb", null, null, null, null, null, 10, 0, 3);
        var vm = new JobEditViewModel(Api(), job, null, _ => { });
        await vm.LoadAsync();
        vm.Title = "Ändrad titel";

        await vm.LoadAsync();

        Assert.Equal("Ändrad titel", vm.Title);
    }

    [Fact]
    public async Task Conflict_shows_swedish_message()
    {
        var api = Api();
        var job = new JobDto(9, "1001-2611-01", 1, "Kund AB", "Jobb", null, null, null, null, null, 10, 0, 3);
        var vm = new JobEditViewModel(api, job, null, _ => { });
        await vm.LoadAsync();
        api.NextError = new ApiException(HttpStatusCode.Conflict);

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal("Uppdraget har ändrats av någon annan. Stäng och öppna det igen.", vm.Error);
    }

    [Fact]
    public async Task Update_sends_version()
    {
        var api = Api();
        var job = new JobDto(9, "1001-2611-01", 1, "Kund AB", "Jobb", null, 3, null, null, null, 10, 0, 3);
        var vm = new JobEditViewModel(api, job, null, _ => { });
        await vm.LoadAsync();
        vm.Title = "Ny titel";

        await vm.SaveCommand.ExecuteAsync(null);

        var (id, request) = Assert.Single(api.Calls.OfType<(int, UpdateJobRequest)>());
        Assert.Equal((9, 3, "Ny titel", (int?)3), (id, request.Version, request.Job.Title, request.Job.CategoryId));
    }

    [Fact]
    public async Task Load_rejected_by_api_shows_error_instead_of_throwing()
    {
        var api = Api();
        api.NextError = new ApiException(HttpStatusCode.Unauthorized);

        var vm = await NewJob(api);

        Assert.Equal(ErrorMessages.Unexpected, vm.Error);
    }

    private static readonly JobDto Existing = new(9, "1001-2611-01", 1, "Kund AB", "Jobb", null, null, null, null, null, 10, 0, 3);

    [Fact]
    public async Task Existing_job_shows_hours_against_budget()
    {
        var api = Api();
        api.JobHours.Add(new JobHoursDto(9, 34.5m, 40m, 0m, 40m, BudgetLevel.Warning));
        api.TimeEntries.Add(new TimeEntryDto(1, 1, "Aktiv", 9, Existing.Number, Existing.Title, new DateOnly(2026, 11, 15), 34.5m, "Montering", null, 1));
        var vm = new JobEditViewModel(api, Existing, null, _ => { });

        await vm.LoadAsync();

        Assert.Equal("Tid: 34,50 h av 40,00 h (86 %)", vm.HoursText);
        Assert.Equal(BudgetLevel.Warning, vm.Level);
        Assert.Equal([1], vm.TimeEntries.Select(e => e.Id));
    }

    [Fact]
    public async Task Percent_rounds_down_so_warning_never_shows_100()
    {
        var api = Api();
        api.JobHours.Add(new JobHoursDto(9, 39.99m, 40m, 0m, 40m, BudgetLevel.Warning));
        var vm = new JobEditViewModel(api, Existing, null, _ => { });

        await vm.LoadAsync();

        Assert.Equal("Tid: 39,99 h av 40,00 h (99 %)", vm.HoursText);
    }

    [Fact]
    public async Task Job_without_approved_offer_shows_hours_only()
    {
        var api = Api();
        api.JobHours.Add(new JobHoursDto(9, 12m, null, 0m, null, BudgetLevel.None));
        var vm = new JobEditViewModel(api, Existing, null, _ => { });

        await vm.LoadAsync();

        Assert.Equal("Tid: 12,00 h (ingen godkänd offert)", vm.HoursText);
    }

    [Fact]
    public async Task Zero_budget_shows_no_percent()
    {
        var api = Api();
        api.JobHours.Add(new JobHoursDto(9, 2m, 0m, 0m, 0m, BudgetLevel.Over));
        var vm = new JobEditViewModel(api, Existing, null, _ => { });

        await vm.LoadAsync();

        Assert.Equal("Tid: 2,00 h av 0,00 h", vm.HoursText);
    }

    [Fact]
    public async Task Hours_reload_after_returning_from_offers()
    {
        var api = Api();
        api.JobHours.Add(new JobHoursDto(9, 10m, null, 0m, null, BudgetLevel.None));
        var vm = new JobEditViewModel(api, Existing, null, _ => { });
        await vm.LoadAsync();
        vm.Title = "Ändrad titel";
        api.JobHours[0] = new JobHoursDto(9, 10m, 40m, 0m, 40m, BudgetLevel.Ok);

        await vm.LoadAsync();

        Assert.Equal([9, 9], api.JobHoursRequests);
        Assert.Equal("Tid: 10,00 h av 40,00 h (25 %)", vm.HoursText);
        Assert.Equal("Ändrad titel", vm.Title);
    }

    [Fact]
    public async Task New_job_loads_no_hours()
    {
        var api = Api();

        var vm = await NewJob(api);

        Assert.Empty(api.JobHoursRequests);
        Assert.Null(vm.HoursText);
    }

    [Fact]
    public async Task Hours_reload_after_a_failed_load()
    {
        var api = Api();
        api.JobHours.Add(new JobHoursDto(9, 10m, null, 0m, null, BudgetLevel.None));
        var vm = new JobEditViewModel(api, Existing, null, _ => { });
        await vm.LoadAsync();
        api.NextError = new ApiException(HttpStatusCode.InternalServerError);
        await vm.LoadAsync();
        Assert.NotNull(vm.Error);
        api.JobHours[0] = new JobHoursDto(9, 12m, null, 0m, null, BudgetLevel.None);

        await vm.LoadAsync();

        Assert.Null(vm.Error);
        Assert.Equal("Tid: 12,00 h (ingen godkänd offert)", vm.HoursText);
    }

    private static async Task<JobEditViewModel> ExistingJob(FakeApiClient api, Action<JobDto?>? close = null)
    {
        var job = await api.CreateJobAsync(new SaveJobRequest(1, "Mässmonter", null, null, null, null, null));
        var vm = new JobEditViewModel(api, job, null, close ?? (_ => { }));
        await vm.LoadAsync();
        return vm;
    }

    [Fact]
    public async Task Loading_the_form_is_not_an_unsaved_change()
    {
        var vm = await ExistingJob(Api());

        Assert.False(vm.HasUnsavedChanges);
        Assert.True(await vm.ConfirmLeaveAsync());
        Assert.False(vm.HasLeavePrompt);
    }

    [Fact]
    public async Task Editing_a_field_marks_the_form_unsaved()
    {
        var vm = await ExistingJob(Api());

        vm.Title = "Ny titel";

        Assert.True(vm.HasUnsavedChanges);
    }

    [Fact]
    public async Task Leaving_with_unsaved_changes_waits_for_the_answer()
    {
        var vm = await ExistingJob(Api());
        vm.Description = "Ändrad";

        var decision = vm.ConfirmLeaveAsync();

        Assert.False(decision.IsCompleted);
        Assert.True(vm.HasLeavePrompt);
        vm.LeaveAnywayCommand.Execute(null);
        Assert.True(await decision);
        Assert.False(vm.HasLeavePrompt);
    }

    [Fact]
    public async Task Staying_cancels_the_leave()
    {
        var vm = await ExistingJob(Api());
        vm.Description = "Ändrad";

        var decision = vm.ConfirmLeaveAsync();
        vm.StayCommand.Execute(null);

        Assert.False(await decision);
        Assert.True(vm.HasUnsavedChanges);
    }

    [Fact]
    public async Task A_second_leave_request_cancels_the_first()
    {
        var vm = await ExistingJob(Api());
        vm.Description = "Ändrad";

        var first = vm.ConfirmLeaveAsync();
        _ = vm.ConfirmLeaveAsync();

        Assert.False(await first);
    }

    [Fact]
    public async Task Saving_clears_the_unsaved_flag_before_closing()
    {
        bool? dirtyWhenClosed = null;
        JobEditViewModel? vm = null;
        vm = await ExistingJob(Api(), _ => dirtyWhenClosed = vm!.HasUnsavedChanges);
        vm.Title = "Sparad titel";

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.False(dirtyWhenClosed);
    }

    [Fact]
    public async Task The_callback_form_proceeds_at_once_when_nothing_is_unsaved()
    {
        var vm = await ExistingJob(Api());
        var left = false;

        ((IUnsavedGuard)vm).ConfirmLeave(() => left = true);

        Assert.True(left);
    }
}
