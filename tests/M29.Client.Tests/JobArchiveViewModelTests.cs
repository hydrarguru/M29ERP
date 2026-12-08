using System.Net;
using M29.Client.Api;
using M29.Client.ViewModels;
using M29.Contracts;

namespace M29.Client.Tests;

public class JobArchiveViewModelTests
{
    private static JobDto Job(int id, string number, string title, bool archived = false) =>
        new(id, number, 1, "Kund AB", title, null, null, null, null, null, 10, 0, 3, archived);

    private static FakeApiClient Api(params JobDto[] jobs)
    {
        var api = new FakeApiClient();
        api.Jobs.AddRange(jobs);
        return api;
    }

    [Fact]
    public async Task Archive_list_shows_only_archived_jobs_and_filters_by_search()
    {
        var api = Api(Job(1, "1001-2611-01", "Aktiv"), Job(2, "1001-2611-02", "Skylt", archived: true), Job(3, "1001-2611-03", "Monter", archived: true));
        var vm = new ArchiveViewModel(api, _ => { });
        await vm.LoadAsync();

        Assert.Equal(["Skylt", "Monter"], vm.Jobs.Select(j => j.Title).OrderByDescending(t => t));

        vm.Search = "mont";
        Assert.Equal(["Monter"], vm.Jobs.Select(j => j.Title));
        vm.Search = "11-02";
        Assert.Equal(["Skylt"], vm.Jobs.Select(j => j.Title));
    }

    [Fact]
    public async Task Restore_calls_the_api_and_reloads()
    {
        var job = Job(2, "1001-2611-02", "Skylt", archived: true);
        var api = Api(job);
        var vm = new ArchiveViewModel(api, _ => { });
        await vm.LoadAsync();

        await vm.RestoreCommand.ExecuteAsync(job);

        Assert.Contains(("restore-job", 2, 3), api.Calls.OfType<(string, int, int)>());
        Assert.Null(vm.Error);
    }

    [Fact]
    public async Task Restore_conflict_shows_an_error()
    {
        var job = Job(2, "1001-2611-02", "Skylt", archived: true);
        var api = Api(job);
        var vm = new ArchiveViewModel(api, _ => { });
        await vm.LoadAsync();
        api.NextError = new ApiException(HttpStatusCode.Conflict);

        await vm.RestoreCommand.ExecuteAsync(job);

        Assert.Equal(JobEditViewModel.ConflictMessage, vm.Error);
    }

    [Fact]
    public async Task Open_passes_the_job_on()
    {
        var job = Job(2, "1001-2611-02", "Skylt", archived: true);
        JobDto? opened = null;
        var vm = new ArchiveViewModel(Api(job), j => opened = j);

        vm.OpenJobCommand.Execute(job);

        Assert.Equal(job, opened);
    }

    [Fact]
    public async Task Archive_sends_the_version_and_closes()
    {
        var job = Job(1, "1001-2611-01", "Aktiv");
        var api = Api(job);
        var closed = false;
        var vm = new JobEditViewModel(api, job, null, _ => closed = true);

        await vm.ArchiveCommand.ExecuteAsync(null);

        Assert.Contains(("archive-job", 1, 3), api.Calls.OfType<(string, int, int)>());
        Assert.True(closed);
    }

    [Fact]
    public void Archived_job_cannot_be_saved_or_archived_again_but_can_be_restored()
    {
        var vm = new JobEditViewModel(Api(), Job(1, "1001-2611-01", "Aktiv", archived: true), null, _ => { });

        Assert.False(vm.SaveCommand.CanExecute(null));
        Assert.False(vm.ArchiveCommand.CanExecute(null));
        Assert.True(vm.RestoreCommand.CanExecute(null));
        Assert.True(vm.IsArchived);
    }

    [Fact]
    public async Task Restore_sends_the_version_and_closes()
    {
        var job = Job(1, "1001-2611-01", "Aktiv", archived: true);
        var api = Api(job);
        var closed = false;
        var vm = new JobEditViewModel(api, job, null, _ => closed = true);

        await vm.RestoreCommand.ExecuteAsync(null);

        Assert.Contains(("restore-job", 1, 3), api.Calls.OfType<(string, int, int)>());
        Assert.True(closed);
    }

    [Fact]
    public void Only_admin_can_delete_an_existing_job()
    {
        var job = Job(1, "1001-2611-01", "Aktiv");

        Assert.True(new JobEditViewModel(Api(), job, null, _ => { }, isAdmin: true).DeleteCommand.CanExecute(null));
        Assert.False(new JobEditViewModel(Api(), job, null, _ => { }).DeleteCommand.CanExecute(null));
        Assert.False(new JobEditViewModel(Api(), null, 1, _ => { }, isAdmin: true).DeleteCommand.CanExecute(null));
    }

    [Fact]
    public async Task Delete_needs_a_second_click_to_confirm()
    {
        var job = Job(1, "1001-2611-01", "Aktiv");
        var api = Api(job);
        var closed = false;
        var vm = new JobEditViewModel(api, job, null, _ => closed = true, isAdmin: true);

        await vm.DeleteCommand.ExecuteAsync(null);
        Assert.True(vm.ConfirmingDelete);
        Assert.DoesNotContain(("delete-job", 1, false), api.Calls.OfType<(string, int, bool)>());
        Assert.False(closed);

        await vm.DeleteCommand.ExecuteAsync(null);
        Assert.Contains(("delete-job", 1, false), api.Calls.OfType<(string, int, bool)>());
        Assert.True(closed);
    }

    [Fact]
    public async Task Delete_can_also_remove_the_nextcloud_folder()
    {
        var job = Job(1, "1001-2611-01", "Aktiv");
        var api = Api(job);
        var vm = new JobEditViewModel(api, job, null, _ => { }, isAdmin: true);
        await vm.DeleteCommand.ExecuteAsync(null);

        vm.DeleteFolder = true;
        await vm.DeleteCommand.ExecuteAsync(null);

        Assert.Contains(("delete-job", 1, true), api.Calls.OfType<(string, int, bool)>());
    }

    [Fact]
    public async Task Delete_with_folder_while_the_file_server_is_down_explains_and_stays_open()
    {
        var job = Job(1, "1001-2611-01", "Aktiv");
        var api = Api(job);
        var closed = false;
        var vm = new JobEditViewModel(api, job, null, _ => closed = true, isAdmin: true);
        await vm.DeleteCommand.ExecuteAsync(null);
        vm.DeleteFolder = true;
        api.NextError = new ApiException(HttpStatusCode.BadGateway);

        await vm.DeleteCommand.ExecuteAsync(null);

        Assert.Equal(JobEditViewModel.DeleteFolderFailedMessage, vm.Error);
        Assert.False(closed);
    }

    [Fact]
    public async Task Delete_refused_by_the_server_explains_why_and_stays_open()
    {
        var job = Job(1, "1001-2611-01", "Aktiv");
        var api = Api(job);
        var closed = false;
        var vm = new JobEditViewModel(api, job, null, _ => closed = true, isAdmin: true);
        await vm.DeleteCommand.ExecuteAsync(null);
        api.NextError = new ApiException(HttpStatusCode.Conflict);

        await vm.DeleteCommand.ExecuteAsync(null);

        Assert.Equal(JobEditViewModel.DeleteRefusedMessage, vm.Error);
        Assert.False(closed);
        Assert.False(vm.ConfirmingDelete);
    }
}
