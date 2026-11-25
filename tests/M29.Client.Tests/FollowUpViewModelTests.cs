using System.Net;
using M29.Client.Api;
using M29.Client.ViewModels;
using M29.Contracts;

namespace M29.Client.Tests;

public class FollowUpViewModelTests
{
    private static readonly JobDto Job = new(9, "1001-2611-01", 1, "Kund AB", "Mässmonter", null, null, null, null, null, 10, 0, 1);
    private static readonly UserDto Admin = new(1, "admin@m29.test", "Admin", Roles.Admin, true);
    private static readonly UserDto Employee = new(2, "anna@m29.test", "Anna", Roles.Employee, true);

    private static ExtraWorkDto Extra(int id, string status = ExtraWorkStatus.Proposed, decimal hours = 10m) =>
        new(id, 9, "Extra vägg", hours, 6500m, status, 2, "Anna", DateTime.UtcNow, 1);

    private static ClaimDto Claim(int id) => new(id, 9, "Spricka", "Transportskada", null, 1500m, 2, "Anna", DateTime.UtcNow, 1);

    private static async Task<(FakeApiClient Api, FollowUpViewModel Vm)> Load(UserDto? user = null, Action<FakeApiClient>? arrange = null)
    {
        var api = new FakeApiClient();
        api.JobHours.Add(new JobHoursDto(9, 34.5m, 40m, 0m, 40m, BudgetLevel.Warning));
        arrange?.Invoke(api);
        var vm = new FollowUpViewModel(api, Job, user ?? Admin, () => { });
        await vm.LoadAsync();
        return (api, vm);
    }

    [Fact]
    public async Task Load_fills_all_lists_and_hours()
    {
        var (_, vm) = await Load(arrange: api =>
        {
            api.ExtraWorks.Add(Extra(1));
            api.Claims.Add(Claim(1));
            api.StatusEntries.Add(new StatusEntryDto(1, 9, new DateOnly(2026, 11, 15), "Text", 2, "Anna", [], DateTime.UtcNow, 1));
        });

        Assert.Equal([1], vm.ExtraWorks.Select(e => e.Id));
        Assert.Equal([1], vm.Claims.Select(c => c.Id));
        Assert.Equal([1], vm.Entries.Select(e => e.Id));
        Assert.Equal("Tid: 34,50 h av 40,00 h (86 %)", vm.HoursText);
        Assert.Equal(BudgetLevel.Warning, vm.Level);
        Assert.Null(vm.Error);
    }

    [Fact]
    public async Task Overview_text_lists_the_three_deviation_kinds()
    {
        var (_, vm) = await Load(arrange: api =>
        {
            api.JobHours[0] = new JobHoursDto(9, 41m, 40m, 0m, 40m, BudgetLevel.Over);
            api.ExtraWorks.AddRange([Extra(1), Extra(2, ExtraWorkStatus.Approved)]);
            api.Claims.Add(Claim(1));
        });

        Assert.Equal("ÄTA: 2 (1 godkänd) · Reklamationer: 1 · Tid: över budget", vm.OverviewText);
    }

    [Fact]
    public async Task Load_error_shows_message()
    {
        var api = new FakeApiClient { NextError = new ApiException(HttpStatusCode.InternalServerError) };
        var vm = new FollowUpViewModel(api, Job, Admin, () => { });

        await vm.LoadAsync();

        Assert.Equal(ErrorMessages.Unexpected, vm.Error);
    }

    [Fact]
    public async Task Adding_extra_work_sends_parsed_values_and_reloads_hours()
    {
        var (api, vm) = await Load();
        var hoursRequests = api.JobHoursRequests.Count;
        vm.ExtraDescription = " Extra vägg ";
        vm.ExtraHours = "1,5";
        vm.ExtraAmount = "6500.50";

        await vm.SaveExtraWorkCommand.ExecuteAsync(null);

        Assert.Contains(api.Calls, c => c.Equals(("create-extra", 9, new SaveExtraWorkRequest("Extra vägg", 1.5m, 6500.50m))));
        Assert.Single(vm.ExtraWorks);
        Assert.Equal(("", "", ""), (vm.ExtraDescription, vm.ExtraHours, vm.ExtraAmount));
        Assert.Equal(hoursRequests + 1, api.JobHoursRequests.Count);
    }

    [Theory]
    [InlineData("", "1", "1")]
    [InlineData("x", "abc", "1")]
    [InlineData("x", "1", "")]
    [InlineData("x", "-1", "1")]
    [InlineData("x", "1", "1,234")]
    public async Task Invalid_extra_work_form_blocks_save_without_call(string description, string hours, string amount)
    {
        var (api, vm) = await Load();
        var calls = api.Calls.Count;
        vm.ExtraDescription = description;
        vm.ExtraHours = hours;
        vm.ExtraAmount = amount;

        await vm.SaveExtraWorkCommand.ExecuteAsync(null);

        Assert.Equal(calls, api.Calls.Count);
        Assert.Equal(FollowUpViewModel.InvalidFormMessage, vm.Error);
    }

    [Fact]
    public async Task Editing_extra_work_loads_form_and_saves_with_version()
    {
        var (api, vm) = await Load(arrange: api => api.ExtraWorks.Add(Extra(1)));
        vm.EditExtraWorkCommand.Execute(vm.ExtraWorks[0]);
        Assert.Equal(("Extra vägg", "10", "6500"), (vm.ExtraDescription, vm.ExtraHours, vm.ExtraAmount));
        vm.ExtraHours = "12";

        await vm.SaveExtraWorkCommand.ExecuteAsync(null);

        Assert.Contains(api.Calls, c => c.Equals(("update-extra", 1, new UpdateExtraWorkRequest(new SaveExtraWorkRequest("Extra vägg", 12m, 6500m), 1))));
        Assert.Null(vm.EditingExtra);
        Assert.Equal("", vm.ExtraDescription);
    }

    [Fact]
    public async Task Approve_and_decline_are_admin_only()
    {
        var (_, admin) = await Load(Admin);
        var (_, employee) = await Load(Employee);

        Assert.True(admin.ApproveExtraWorkCommand.CanExecute(Extra(1)));
        Assert.True(admin.DeleteExtraWorkCommand.CanExecute(Extra(1)));
        Assert.False(employee.ApproveExtraWorkCommand.CanExecute(Extra(1)));
        Assert.False(employee.DeclineExtraWorkCommand.CanExecute(Extra(1)));
        Assert.False(employee.DeleteExtraWorkCommand.CanExecute(Extra(1)));
    }

    [Fact]
    public async Task Approving_sends_status_and_reloads_budget()
    {
        var (api, vm) = await Load(arrange: api => api.ExtraWorks.Add(Extra(1)));
        api.JobHours[0] = new JobHoursDto(9, 34.5m, 40m, 10m, 50m, BudgetLevel.Ok);

        await vm.ApproveExtraWorkCommand.ExecuteAsync(vm.ExtraWorks[0]);

        Assert.Contains(api.Calls, c => c.Equals(("extra-status", 1, new SetExtraWorkStatusRequest(ExtraWorkStatus.Approved, 1))));
        Assert.Equal(ExtraWorkStatus.Approved, vm.ExtraWorks[0].Status);
        Assert.Equal("Tid: 34,50 h av 50,00 h (69 %)", vm.HoursText);
        Assert.Equal(BudgetLevel.Ok, vm.Level);
    }

    [Fact]
    public async Task Declining_and_deleting_send_calls()
    {
        var (api, vm) = await Load(arrange: api => api.ExtraWorks.AddRange([Extra(1), Extra(2)]));

        await vm.DeclineExtraWorkCommand.ExecuteAsync(vm.ExtraWorks[0]);
        await vm.DeleteExtraWorkCommand.ExecuteAsync(vm.ExtraWorks[1]);

        Assert.Contains(api.Calls, c => c.Equals(("extra-status", 1, new SetExtraWorkStatusRequest(ExtraWorkStatus.Declined, 1))));
        Assert.Contains(api.Calls, c => c.Equals(("delete-extra", 2, 1)));
        Assert.Equal([1], vm.ExtraWorks.Select(e => e.Id));
    }

    [Theory]
    [InlineData(HttpStatusCode.Conflict, FollowUpViewModel.ConflictMessage)]
    [InlineData(HttpStatusCode.Forbidden, FollowUpViewModel.ForbiddenMessage)]
    [InlineData(HttpStatusCode.BadRequest, FollowUpViewModel.InvalidFormMessage)]
    public async Task Server_errors_show_swedish_messages(HttpStatusCode status, string message)
    {
        var (api, vm) = await Load(arrange: api => api.ExtraWorks.Add(Extra(1)));
        api.NextError = new ApiException(status);

        await vm.ApproveExtraWorkCommand.ExecuteAsync(vm.ExtraWorks[0]);

        Assert.Equal(message, vm.Error);
    }

    [Fact]
    public async Task Adding_claim_sends_values_with_blank_action_as_null()
    {
        var (api, vm) = await Load(Employee);
        vm.ClaimDescription = "Spricka i panel";
        vm.ClaimCause = "Transportskada";
        vm.ClaimAction = " ";
        vm.ClaimCost = "1500,25";

        await vm.SaveClaimCommand.ExecuteAsync(null);

        Assert.Contains(api.Calls, c => c.Equals(("create-claim", 9, new SaveClaimRequest("Spricka i panel", "Transportskada", null, 1500.25m))));
        Assert.Single(vm.Claims);
        Assert.Equal(("", "", "", ""), (vm.ClaimDescription, vm.ClaimCause, vm.ClaimAction, vm.ClaimCost));
    }

    [Theory]
    [InlineData("", "orsak", "1")]
    [InlineData("beskrivning", " ", "1")]
    [InlineData("beskrivning", "orsak", "-5")]
    [InlineData("beskrivning", "orsak", "")]
    public async Task Invalid_claim_form_blocks_save_without_call(string description, string cause, string cost)
    {
        var (api, vm) = await Load();
        var calls = api.Calls.Count;
        vm.ClaimDescription = description;
        vm.ClaimCause = cause;
        vm.ClaimCost = cost;

        await vm.SaveClaimCommand.ExecuteAsync(null);

        Assert.Equal(calls, api.Calls.Count);
        Assert.Equal(FollowUpViewModel.InvalidFormMessage, vm.Error);
    }

    [Fact]
    public async Task Editing_and_deleting_claims()
    {
        var (api, vm) = await Load(Employee, api => api.Claims.AddRange([Claim(1), Claim(2)]));
        vm.EditClaimCommand.Execute(vm.Claims[0]);
        vm.ClaimAction = "Byta panel";

        await vm.SaveClaimCommand.ExecuteAsync(null);
        await vm.DeleteClaimCommand.ExecuteAsync(vm.Claims[1]);

        Assert.Contains(api.Calls, c => c.Equals(("update-claim", 1, new UpdateClaimRequest(new SaveClaimRequest("Spricka", "Transportskada", "Byta panel", 1500m), 1))));
        Assert.Contains(api.Calls, c => c.Equals(("delete-claim", 2, 1)));
        Assert.Null(vm.EditingClaim);
    }

    [Fact]
    public async Task Close_calls_callback()
    {
        var closed = false;
        var vm = new FollowUpViewModel(new FakeApiClient(), Job, Admin, () => closed = true);

        vm.CloseCommand.Execute(null);

        Assert.True(closed);
    }
}
