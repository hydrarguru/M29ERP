using System.Net;
using M29.Client.Api;
using M29.Client.ViewModels;
using M29.Contracts;

namespace M29.Client.Tests;

public class WeekGridViewModelTests
{
    private static readonly DateOnly Wednesday = new(2026, 11, 11);
    private static readonly DateOnly Monday = new(2026, 11, 9);
    private static readonly FixedClock Clock = new(new DateTimeOffset(2026, 11, 11, 10, 0, 0, TimeSpan.Zero));
    private static readonly UserDto Employee = new(2, "anna", "Anna Anställd", Roles.Employee, true);
    private static readonly JobDto Job = new(9, "1001-2611-01", 1, "Kund AB", "Mässmonter", null, null, null, null, null, 10, 0, 1);
    private static readonly ActivityDto Montering = new(1, "Montering");
    private static readonly ActivityDto Rivning = new(2, "Rivning");

    private static TimeEntryDto Entry(int id, DateOnly date, decimal hours, string activity = "Montering") =>
        new(id, Employee.Id, Employee.Name, Job.Id, Job.Number, Job.Title, date, hours, activity, "Kommentar", 3);

    private static async Task<WeekGridViewModel> Load(FakeApiClient api)
    {
        var vm = new WeekGridViewModel(api, Clock, [Job], [Montering, Rivning]) { Person = Employee };
        await vm.LoadAsync();
        return vm;
    }

    [Fact]
    public async Task Load_groups_entries_by_job_and_activity_per_day_starting_on_monday()
    {
        var api = new FakeApiClient();
        api.TimeEntries.AddRange([Entry(1, Monday, 3m), Entry(2, Wednesday, 4m), Entry(3, Wednesday, 2m, "Rivning"), Entry(4, Monday.AddDays(-1), 8m)]);

        var vm = await Load(api);

        Assert.Equal(Monday, vm.WeekStart);
        Assert.Equal(["Montering", "Rivning"], vm.Rows.Select(r => r.Activity));
        Assert.Equal([3m, null, 4m, null, null, null, null], vm.Rows[0].Cells.Select(c => c.Hours));
        Assert.Equal([3m, 0m, 6m, 0m, 0m, 0m, 0m], vm.DayTotals);
    }

    [Fact]
    public async Task Cell_with_several_entries_shows_the_sum_and_is_read_only()
    {
        var api = new FakeApiClient();
        api.TimeEntries.AddRange([Entry(1, Monday, 3m), Entry(2, Monday, 2m)]);

        var cell = (await Load(api)).Rows[0].Cells[0];

        Assert.Equal((5m, true), (cell.Hours, cell.IsReadOnly));
    }

    [Fact]
    public async Task Future_days_are_read_only()
    {
        var vm = await Load(new FakeApiClient());
        vm.NewJob = Job;
        vm.NewActivity = Montering;
        vm.AddRowCommand.Execute(null);

        Assert.Equal([false, false, false, true, true, true, true], vm.Rows[0].Cells.Select(c => c.IsReadOnly));
    }

    [Fact]
    public async Task Save_creates_updates_and_deletes_changed_cells_only()
    {
        var api = new FakeApiClient();
        api.TimeEntries.AddRange([Entry(1, Monday, 3m), Entry(2, Monday.AddDays(1), 4m), Entry(3, Wednesday, 2m)]);
        var vm = await Load(api);
        var cells = vm.Rows[0].Cells;
        cells[0].Hours = 5m;
        cells[1].Hours = null;
        cells[2].Hours = 0m;
        vm.NewJob = Job;
        vm.NewActivity = Rivning;
        vm.AddRowCommand.Execute(null);
        vm.Rows[1].Cells[2].Hours = 1.5m;
        api.Calls.Clear();

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal(
            [
                (object)("delete-time-entry", 2, 3),
                ("delete-time-entry", 3, 3),
                new SaveTimeEntryRequest(Employee.Id, Job.Id, Wednesday, 1.5m, "Rivning", null),
                (1, new UpdateTimeEntryRequest(new SaveTimeEntryRequest(Employee.Id, Job.Id, Monday, 5m, "Montering", "Kommentar"), 3)),
            ],
            api.Calls);
        Assert.Null(vm.Error);
    }

    [Fact]
    public async Task Save_reports_a_rejected_cell_and_still_saves_the_others()
    {
        var api = new FakeApiClient();
        var vm = await Load(api);
        vm.NewJob = Job;
        vm.NewActivity = Montering;
        vm.AddRowCommand.Execute(null);
        vm.Rows[0].Cells[0].Hours = 1m;
        vm.Rows[0].Cells[1].Hours = 2m;
        api.NextError = new ApiException(HttpStatusCode.BadRequest);
        api.Calls.Clear();

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal(WeekGridViewModel.SaveFailedMessage, vm.Error);
        Assert.Equal(new SaveTimeEntryRequest(Employee.Id, Job.Id, Monday.AddDays(1), 2m, "Montering", null), api.Calls[^1]);
        Assert.Equal(2, api.Calls.Count);
    }

    [Fact]
    public async Task Next_week_is_blocked_past_the_current_week_and_previous_week_loads_it()
    {
        var api = new FakeApiClient();
        api.TimeEntries.Add(Entry(1, Monday.AddDays(-7), 6m));
        var vm = await Load(api);

        Assert.False(vm.NextWeekCommand.CanExecute(null));
        vm.PreviousWeekCommand.Execute(null);
        await Task.Delay(50, TestContext.Current.CancellationToken);

        Assert.Equal(Monday.AddDays(-7), vm.WeekStart);
        Assert.True(vm.NextWeekCommand.CanExecute(null));
        Assert.Equal(6m, vm.Rows.Single().Cells[0].Hours);
    }

    [Fact]
    public async Task Week_title_uses_the_iso_year()
    {
        var clock = new FixedClock(new DateTimeOffset(2027, 1, 1, 10, 0, 0, TimeSpan.Zero));
        var vm = new WeekGridViewModel(new FakeApiClient(), clock, [Job], [Montering]);

        Assert.Equal("Vecka 53, 2026", vm.WeekLabel);
    }

    [Fact]
    public async Task A_row_for_the_same_job_and_activity_cannot_be_added_twice()
    {
        var vm = await Load(new FakeApiClient());
        vm.NewJob = Job;
        vm.NewActivity = Montering;
        vm.AddRowCommand.Execute(null);
        vm.NewJob = Job;
        vm.NewActivity = Montering;

        Assert.False(vm.AddRowCommand.CanExecute(null));
    }
}
