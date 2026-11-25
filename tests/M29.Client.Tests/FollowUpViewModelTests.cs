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

    private static readonly FixedClock Noon = new(new DateTimeOffset(2026, 11, 15, 12, 0, 0, TimeSpan.Zero));

    private static StatusEntryDto Entry(int id, int authorId, params string[] images) =>
        new(id, 9, new DateOnly(2026, 11, 15), $"Post {id}", authorId, "Författare", images, DateTime.UtcNow, 1);

    private static async Task<(FakeApiClient Api, FollowUpViewModel Vm)> LoadEntries(UserDto user, params StatusEntryDto[] entries)
    {
        var api = new FakeApiClient();
        api.StatusEntries.AddRange(entries);
        var vm = new FollowUpViewModel(api, Job, user, () => { }, Noon);
        await vm.LoadAsync();
        return (api, vm);
    }

    [Fact]
    public async Task New_entry_date_defaults_to_today()
    {
        var (_, vm) = await LoadEntries(Admin);

        Assert.Equal(new DateTime(2026, 11, 15), vm.NewEntryDate.Date);
    }

    [Fact]
    public async Task Adding_entry_requires_text_and_reloads()
    {
        var (api, vm) = await LoadEntries(Employee);
        vm.NewEntryText = "  ";
        await vm.SaveEntryCommand.ExecuteAsync(null);
        Assert.Equal(FollowUpViewModel.EntryInvalidMessage, vm.Error);
        Assert.DoesNotContain(api.Calls, c => c is ValueTuple<string, int, SaveStatusEntryRequest>);

        vm.NewEntryText = " Väggarna är klara ";
        await vm.SaveEntryCommand.ExecuteAsync(null);

        Assert.Contains(api.Calls, c => c.Equals(("create-entry", 9, new SaveStatusEntryRequest(new DateOnly(2026, 11, 15), "Väggarna är klara"))));
        Assert.Equal(["Väggarna är klara"], vm.Entries.Select(e => e.Text));
        Assert.Equal("", vm.NewEntryText);
        Assert.Null(vm.Error);
    }

    [Fact]
    public async Task Editing_entry_sends_update_with_version()
    {
        var (api, vm) = await LoadEntries(Employee, Entry(1, Employee.Id));
        vm.EditEntryCommand.Execute(vm.Entries[0]);
        Assert.Equal("Post 1", vm.NewEntryText);
        vm.NewEntryText = "Ändrad";

        await vm.SaveEntryCommand.ExecuteAsync(null);

        Assert.Contains(api.Calls, c => c.Equals(("update-entry", 1, new UpdateStatusEntryRequest(new SaveStatusEntryRequest(new DateOnly(2026, 11, 15), "Ändrad"), 1))));
        Assert.Null(vm.EditingEntry);
        Assert.Equal("", vm.NewEntryText);
    }

    [Fact]
    public async Task Edit_and_delete_only_own_for_employee_but_all_for_admin()
    {
        var own = Entry(1, Employee.Id);
        var others = Entry(2, Admin.Id);
        var (_, employee) = await LoadEntries(Employee, own, others);
        var (_, admin) = await LoadEntries(Admin, own, others);

        Assert.True(employee.DeleteEntryCommand.CanExecute(own));
        Assert.False(employee.DeleteEntryCommand.CanExecute(others));
        Assert.False(employee.EditEntryCommand.CanExecute(others));
        Assert.True(admin.DeleteEntryCommand.CanExecute(others));
        Assert.True(admin.EditEntryCommand.CanExecute(own));
    }

    [Fact]
    public async Task Deleting_entry_sends_call()
    {
        var (api, vm) = await LoadEntries(Employee, Entry(1, Employee.Id));

        await vm.DeleteEntryCommand.ExecuteAsync(vm.Entries[0]);

        Assert.Contains(api.Calls, c => c.Equals(("delete-entry", 1, 1)));
        Assert.Empty(vm.Entries);
    }

    [Fact]
    public async Task Oversize_image_is_rejected_without_call()
    {
        var (api, vm) = await LoadEntries(Employee, Entry(1, Employee.Id));
        var calls = api.Calls.Count;

        await vm.AttachImageAsync(vm.Entries[0], "a.png", new byte[FileFolder.MaxBytes + 1]);

        Assert.Equal(calls, api.Calls.Count);
        Assert.Equal(FilesViewModel.TooLargeMessage, vm.Error);
    }

    [Fact]
    public async Task Attaching_downloading_and_deleting_image()
    {
        var (api, vm) = await LoadEntries(Employee, Entry(1, Employee.Id));

        await vm.AttachImageAsync(vm.Entries[0], "a.png", [1, 2, 3]);
        var content = await vm.DownloadImageAsync(vm.Entries[0], "1-a.png");
        await vm.DeleteImageAsync(vm.Entries[0], "1-a.png");

        Assert.Contains(api.Calls, c => c.Equals(("upload-image", 1, "a.png", 3)));
        Assert.Equal(api.FileContent, content);
        Assert.Contains(api.Calls, c => c.Equals(("delete-image", 1, "1-a.png")));
        Assert.Empty(vm.Entries[0].Images);
    }

    [Fact]
    public async Task Upload_rejected_by_server_shows_upload_message()
    {
        var (api, vm) = await LoadEntries(Employee, Entry(1, Employee.Id));
        api.NextError = new ApiException(HttpStatusCode.BadRequest);

        await vm.AttachImageAsync(vm.Entries[0], "a.svg", [1]);

        Assert.Equal(FilesViewModel.UploadFailedMessage, vm.Error);
    }

    [Fact]
    public async Task Create_report_without_selection_gives_message_and_no_call()
    {
        var (api, vm) = await LoadEntries(Employee, Entry(1, Employee.Id));

        var pdf = await vm.CreateReportAsync();

        Assert.Null(pdf);
        Assert.Equal(FollowUpViewModel.NoEntrySelectedMessage, vm.Error);
        Assert.DoesNotContain(api.Calls, c => c is ValueTuple<string, int, IReadOnlyList<int>>);
    }

    [Fact]
    public async Task Create_report_sends_selected_ids_and_reloads_report_list()
    {
        var (api, vm) = await LoadEntries(Employee, Entry(1, Employee.Id), Entry(2, Employee.Id), Entry(3, Employee.Id));
        vm.SelectedForReport.Add(vm.Entries[0]);
        vm.SelectedForReport.Add(vm.Entries[2]);
        api.Files["reports"] = [new FileDto("Lägesrapport.pdf", 10, DateTime.UtcNow, null, null, null)];

        var pdf = await vm.CreateReportAsync();

        Assert.Equal(api.ReportPdf, pdf);
        var call = Assert.Single(api.Calls.OfType<ValueTuple<string, int, IReadOnlyList<int>>>());
        Assert.Equal([1, 3], call.Item3);
        Assert.Equal(["Lägesrapport.pdf"], vm.Reports.Select(r => r.Name));
        Assert.Null(vm.Error);
    }

    [Fact]
    public async Task Downloading_a_report_returns_bytes()
    {
        var (api, vm) = await LoadEntries(Employee);

        var content = await vm.DownloadReportAsync(new FileDto("r.pdf", 1, DateTime.UtcNow, null, null, null));

        Assert.Equal(api.FileContent, content);
        Assert.Contains(api.Calls, c => c.Equals(("download", 9, "reports", "r.pdf")));
    }

    [Fact]
    public async Task File_server_down_shows_file_server_message_but_still_loads_the_rest()
    {
        var api = new FakeApiClient();
        api.ExtraWorks.Add(Extra(1));
        api.FailingFolders.Add("reports");
        var vm = new FollowUpViewModel(api, Job, Admin, () => { }, Noon);

        await vm.LoadAsync();

        Assert.Equal(FilesViewModel.FileServerMessage, vm.Error);
        Assert.Single(vm.ExtraWorks);
    }

    [Fact]
    public async Task Report_error_502_shows_file_server_message()
    {
        var (api, vm) = await LoadEntries(Employee, Entry(1, Employee.Id));
        vm.SelectedForReport.Add(vm.Entries[0]);
        api.ReportError = new ApiException(HttpStatusCode.BadGateway);

        var pdf = await vm.CreateReportAsync();

        Assert.Null(pdf);
        Assert.Equal(FilesViewModel.FileServerMessage, vm.Error);
    }

    [Fact]
    public async Task Employee_cannot_edit_a_decided_extra_work()
    {
        var (_, employee) = await Load(Employee);
        var (_, admin) = await Load(Admin);

        Assert.True(employee.EditExtraWorkCommand.CanExecute(Extra(1)));
        Assert.False(employee.EditExtraWorkCommand.CanExecute(Extra(2, ExtraWorkStatus.Approved)));
        Assert.False(employee.EditExtraWorkCommand.CanExecute(Extra(3, ExtraWorkStatus.Declined)));
        Assert.True(admin.EditExtraWorkCommand.CanExecute(Extra(2, ExtraWorkStatus.Approved)));
    }

    [Fact]
    public async Task Employee_cannot_attach_images_to_others_entries()
    {
        var (api, vm) = await LoadEntries(Employee, Entry(1, Admin.Id));

        await vm.AttachImageAsync(vm.Entries[0], "a.png", [1]);

        Assert.Equal(FollowUpViewModel.ForbiddenMessage, vm.Error);
        Assert.DoesNotContain(api.Calls, c => c is ValueTuple<string, int, string, int> call && call.Item1 == "upload-image");
    }

    [Fact]
    public async Task Eleventh_image_shows_the_too_many_images_message_without_a_call()
    {
        var images = Enumerable.Range(0, 10).Select(i => $"1-{i}.png").ToArray();
        var (api, vm) = await LoadEntries(Employee, Entry(1, Employee.Id, images));

        await vm.AttachImageAsync(vm.Entries[0], "a.png", [1]);

        Assert.Equal(FollowUpViewModel.TooManyImagesMessage, vm.Error);
        Assert.DoesNotContain(api.Calls, c => c is ValueTuple<string, int, string, int> call && call.Item1 == "upload-image");
    }

    [Fact]
    public async Task Report_rejected_with_400_shows_the_size_message()
    {
        var (api, vm) = await LoadEntries(Employee, Entry(1, Employee.Id));
        vm.SelectedForReport.Add(vm.Entries[0]);
        api.ReportError = new ApiException(HttpStatusCode.BadRequest);

        await vm.CreateReportAsync();

        Assert.Equal(FollowUpViewModel.ReportTooLargeMessage, vm.Error);
    }

    [Fact]
    public async Task Created_report_name_is_the_one_the_server_chose()
    {
        var (api, vm) = await LoadEntries(Employee, Entry(1, Employee.Id));
        api.Files["reports"] = [new FileDto("Lägesrapport 1001-2611-01 2026-11-15.pdf", 10, DateTime.UtcNow, null, null, null)];
        await vm.LoadAsync();
        vm.SelectedForReport.Add(vm.Entries[0]);
        api.ReportFileName = "Lägesrapport 1001-2611-01 2026-11-15 (2).pdf";

        await vm.CreateReportAsync();

        Assert.Equal("Lägesrapport 1001-2611-01 2026-11-15 (2).pdf", vm.CreatedReportName);
    }
}
