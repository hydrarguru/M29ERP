using System.Net;
using M29.Client.Api;
using M29.Client.ViewModels;
using M29.Contracts;

namespace M29.Client.Tests;

public class TimeReportViewModelTests
{
    private static readonly DateOnly Today = new(2026, 11, 15);
    private static readonly FixedClock Clock = new(new DateTimeOffset(2026, 11, 15, 10, 0, 0, TimeSpan.Zero));
    private static readonly UserDto Admin = new(1, "admin@m29.se", "Ada Admin", Roles.Admin, true);
    private static readonly UserDto Employee = new(2, "anna@m29.se", "Anna Anställd", Roles.Employee, true);
    private static readonly UserDto Former = new(3, "fore@m29.se", "Före Detta", Roles.Employee, false);
    private static readonly JobDto Job = new(9, "1001-2611-01", 1, "Kund AB", "Mässmonter", null, null, null, null, null, 10, 0, 1);

    private static TimeEntryDto Entry(int id, UserDto user, DateOnly date, decimal hours) =>
        new(id, user.Id, user.Name, Job.Id, Job.Number, Job.Title, date, hours, "Montering", null, 3);

    private static FakeApiClient Api()
    {
        var api = new FakeApiClient();
        api.Users.AddRange([Admin, Employee, Former]);
        api.Jobs.Add(Job);
        api.Activities.AddRange([new ActivityDto(1, "Montering"), new ActivityDto(2, "Rivning")]);
        return api;
    }

    private static async Task<TimeReportViewModel> Load(FakeApiClient api, UserDto user)
    {
        var vm = new TimeReportViewModel(api, user, Clock);
        await vm.LoadAsync();
        return vm;
    }

    [Fact]
    public async Task Load_shows_todays_entries_for_current_user()
    {
        var api = Api();
        api.TimeEntries.AddRange([Entry(1, Employee, Today, 3m), Entry(2, Employee, Today, 4.5m), Entry(3, Employee, Today.AddDays(-1), 8m), Entry(4, Admin, Today, 2m)]);

        var vm = await Load(api, Employee);

        Assert.Equal(Today.ToDateTime(TimeOnly.MinValue), vm.Date);
        Assert.Equal([1, 2], vm.Entries.Select(e => e.Id));
        Assert.Equal(7.5m, vm.DayTotal);
        Assert.Equal([Job], vm.JobOptions);
    }

    [Fact]
    public async Task Activity_options_come_from_the_list_and_keep_legacy_text_when_editing()
    {
        var api = Api();
        api.TimeEntries.Add(Entry(1, Employee, Today, 3m) with { Activity = "Gammal text" });
        var vm = await Load(api, Employee);

        vm.EditCommand.Execute(vm.Entries[0]);

        Assert.Equal(["Montering", "Rivning", "Gammal text"], vm.ActivityOptions);
        Assert.Equal("Gammal text", vm.Activity);
    }

    [Fact]
    public async Task Employee_can_only_pick_self()
    {
        var vm = await Load(Api(), Employee);

        Assert.Equal([Employee], vm.People);
        Assert.Equal(Employee, vm.SelectedPerson);
    }

    [Fact]
    public async Task Admin_can_pick_active_people()
    {
        var api = Api();
        api.TimeEntries.Add(Entry(1, Employee, Today, 3m));

        var vm = await Load(api, Admin);
        vm.SelectedPerson = Employee;

        Assert.Equal([Admin, Employee], vm.People);
        Assert.Equal([1], vm.Entries.Select(e => e.Id));
    }

    [Fact]
    public async Task Save_creates_entry_for_selected_person_and_date()
    {
        var api = Api();
        var vm = await Load(api, Admin);
        vm.SelectedPerson = Employee;
        vm.PreviousDayCommand.Execute(null);
        vm.SelectedJob = Job;
        vm.Hours = 7.5m;
        vm.Activity = "Montering";
        vm.Comment = "Väggar";

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal(new SaveTimeEntryRequest(Employee.Id, Job.Id, Today.AddDays(-1), 7.5m, "Montering", "Väggar"), Assert.Single(api.Calls));
        Assert.Equal((null, null, "", null), (vm.SelectedJob, vm.Hours, vm.Activity, vm.Comment));
        Assert.Equal(7.5m, vm.DayTotal);
        Assert.Null(vm.Error);
    }

    [Fact]
    public async Task Save_needs_job_hours_and_activity()
    {
        var vm = await Load(Api(), Employee);
        vm.SelectedJob = Job;
        vm.Hours = 2m;

        Assert.False(vm.SaveCommand.CanExecute(null));
        vm.Activity = "Montering";
        Assert.True(vm.SaveCommand.CanExecute(null));
    }

    [Fact]
    public async Task Edit_then_save_updates_with_version()
    {
        var api = Api();
        var entry = Entry(1, Employee, Today, 3m);
        api.TimeEntries.Add(entry);
        var vm = await Load(api, Employee);

        vm.EditCommand.Execute(entry);
        Assert.Equal((Job, 3m, "Montering"), (vm.SelectedJob, vm.Hours, vm.Activity));
        vm.Hours = 4m;
        await vm.SaveCommand.ExecuteAsync(null);

        var (id, request) = Assert.IsType<(int, UpdateTimeEntryRequest)>(Assert.Single(api.Calls));
        Assert.Equal(1, id);
        Assert.Equal(new UpdateTimeEntryRequest(new SaveTimeEntryRequest(Employee.Id, Job.Id, Today, 4m, "Montering", null), 3), request);
        Assert.Null(vm.Editing);
    }

    [Fact]
    public async Task Delete_sends_version()
    {
        var api = Api();
        var entry = Entry(1, Employee, Today, 3m);
        api.TimeEntries.Add(entry);
        var vm = await Load(api, Employee);

        await vm.DeleteCommand.ExecuteAsync(entry);

        Assert.Equal(("delete-time-entry", 1, 3), Assert.Single(api.Calls));
    }

    [Fact]
    public async Task Next_day_disabled_on_today()
    {
        var api = Api();
        api.TimeEntries.Add(Entry(1, Employee, Today.AddDays(-1), 8m));
        var vm = await Load(api, Employee);

        Assert.False(vm.NextDayCommand.CanExecute(null));
        vm.PreviousDayCommand.Execute(null);

        Assert.True(vm.NextDayCommand.CanExecute(null));
        Assert.Equal([1], vm.Entries.Select(e => e.Id));
    }

    [Fact]
    public async Task Conflict_reloads_and_shows_message()
    {
        var api = Api();
        var entry = Entry(1, Employee, Today, 3m);
        api.TimeEntries.Add(entry);
        var vm = await Load(api, Employee);
        vm.EditCommand.Execute(entry);
        api.TimeEntries[0] = entry with { Hours = 5m, Version = 4 };
        api.NextError = new ApiException(HttpStatusCode.Conflict);

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal(TimeReportViewModel.ConflictMessage, vm.Error);
        Assert.Equal(5m, vm.DayTotal);
        Assert.Null(vm.Editing);
    }

    [Fact]
    public async Task Bad_request_shows_message_and_keeps_form()
    {
        var api = Api();
        var vm = await Load(api, Employee);
        vm.SelectedJob = Job;
        vm.Hours = 20m;
        vm.Activity = "Montering";
        api.NextError = new ApiException(HttpStatusCode.BadRequest);

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal(TimeReportViewModel.BadRequestMessage, vm.Error);
        Assert.Equal(20m, vm.Hours);
    }

    [Fact]
    public async Task Late_answer_for_an_earlier_day_is_ignored()
    {
        var api = Api();
        var vm = await Load(api, Employee);
        var pending = new Dictionary<DateOnly, TaskCompletionSource<IReadOnlyList<TimeEntryDto>>>();
        api.TimeEntriesResponse = from => (pending[from!.Value] = new()).Task;

        vm.PreviousDayCommand.Execute(null);
        vm.PreviousDayCommand.Execute(null);
        pending[Today.AddDays(-2)].SetResult([Entry(2, Employee, Today.AddDays(-2), 2m)]);
        pending[Today.AddDays(-1)].SetResult([Entry(1, Employee, Today.AddDays(-1), 8m)]);
        await Task.Yield();

        Assert.Equal(Today.AddDays(-2).ToDateTime(TimeOnly.MinValue), vm.Date);
        Assert.Equal([2], vm.Entries.Select(e => e.Id));
        Assert.Equal(2m, vm.DayTotal);
    }

    [Fact]
    public async Task Saving_an_edit_keeps_the_entry_date()
    {
        var api = Api();
        var yesterday = Entry(1, Employee, Today.AddDays(-1), 3m);
        var vm = await Load(api, Employee);

        vm.EditCommand.Execute(yesterday);
        await vm.SaveCommand.ExecuteAsync(null);

        var (_, request) = Assert.IsType<(int, UpdateTimeEntryRequest)>(Assert.Single(api.Calls));
        Assert.Equal(Today.AddDays(-1), request.Entry.Date);
    }

    [Fact]
    public async Task Changing_day_keeps_a_new_entry_being_typed()
    {
        var vm = await Load(Api(), Employee);
        vm.SelectedJob = Job;
        vm.Hours = 7.5m;
        vm.Activity = "Montering";

        vm.PreviousDayCommand.Execute(null);

        Assert.Equal((Job, 7.5m, "Montering"), (vm.SelectedJob, vm.Hours, vm.Activity));
    }

    [Fact]
    public async Task Changing_day_cancels_an_edit()
    {
        var api = Api();
        var entry = Entry(1, Employee, Today, 3m);
        api.TimeEntries.Add(entry);
        var vm = await Load(api, Employee);
        vm.EditCommand.Execute(entry);

        vm.PreviousDayCommand.Execute(null);

        Assert.Equal((null, null, ""), (vm.Editing, vm.Hours, vm.Activity));
    }

    [Fact]
    public async Task Today_follows_the_clock_after_midnight()
    {
        var clock = new SettableClock(new DateTimeOffset(2026, 11, 15, 10, 0, 0, TimeSpan.Zero));
        var vm = new TimeReportViewModel(Api(), Employee, clock);
        await vm.LoadAsync();
        Assert.False(vm.NextDayCommand.CanExecute(null));

        clock.Now = clock.Now.AddDays(1);
        await vm.LoadAsync();

        Assert.Equal(new DateTime(2026, 11, 16), vm.Today);
        Assert.True(vm.NextDayCommand.CanExecute(null));
    }

    [Fact]
    public async Task Saving_a_row_deleted_elsewhere_leaves_edit_mode_and_reloads()
    {
        var api = Api();
        var entry = Entry(1, Employee, Today, 3m);
        api.TimeEntries.Add(entry);
        var vm = await Load(api, Employee);
        vm.EditCommand.Execute(entry);
        api.TimeEntries.Clear();
        api.NextError = new ApiException(HttpStatusCode.NotFound);

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal(TimeReportViewModel.NotFoundMessage, vm.Error);
        Assert.Null(vm.Editing);
        Assert.Empty(vm.Entries);
    }

    [Fact]
    public async Task Deleting_a_row_deleted_elsewhere_reloads_with_a_message()
    {
        var api = Api();
        var entry = Entry(1, Employee, Today, 3m);
        api.TimeEntries.Add(entry);
        var vm = await Load(api, Employee);
        api.TimeEntries.Clear();
        api.NextError = new ApiException(HttpStatusCode.NotFound);

        await vm.DeleteCommand.ExecuteAsync(entry);

        Assert.Equal(TimeReportViewModel.NotFoundMessage, vm.Error);
        Assert.Empty(vm.Entries);
    }
}

public sealed class SettableClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");
}
