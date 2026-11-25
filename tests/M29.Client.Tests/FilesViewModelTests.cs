using System.Net;
using M29.Client.Api;
using M29.Client.ViewModels;
using M29.Contracts;

namespace M29.Client.Tests;

public class FilesViewModelTests
{
    private static readonly JobDto Job = new(9, "1001-2611-01", 1, "Kund AB", "Mässmonter", null, null, null, null, null, 10, 0, 1);

    private static FileDto File(string name) => new(name, 10, DateTime.UtcNow, null, null, null);

    private static async Task<(FakeApiClient Api, FilesViewModel Vm)> Load(Action<FakeApiClient>? arrange = null)
    {
        var api = new FakeApiClient();
        arrange?.Invoke(api);
        var vm = new FilesViewModel(api, Job, () => { });
        await vm.LoadAsync();
        return (api, vm);
    }

    [Fact]
    public async Task Load_fills_all_lists()
    {
        var (_, vm) = await Load(api =>
        {
            api.Files["images"] = [File("a.png")];
            api.Files["mail"] = [File("m.eml")];
            api.Files["supplier-offers"] = [File("o.pdf")];
            api.Links.Add(new JobLinkDto(1, 9, "https://a.se", null, DateTime.UtcNow));
        });

        Assert.Equal(["a.png"], vm.Images.Select(f => f.Name));
        Assert.Equal(["m.eml"], vm.Mail.Select(f => f.Name));
        Assert.Equal(["o.pdf"], vm.SupplierOffers.Select(f => f.Name));
        Assert.Equal(["https://a.se"], vm.Links.Select(l => l.Url));
        Assert.Null(vm.Error);
    }

    [Fact]
    public async Task Folder_error_does_not_block_other_lists()
    {
        var (_, vm) = await Load(api =>
        {
            api.FailingFolders.Add("images");
            api.Files["mail"] = [File("m.eml")];
        });

        Assert.Empty(vm.Images);
        Assert.Single(vm.Mail);
        Assert.Equal(FilesViewModel.FileServerMessage, vm.Error);
    }

    [Fact]
    public async Task Upload_calls_api_and_reloads_folder()
    {
        var (api, vm) = await Load();
        await vm.UploadAsync("images", "ny.png", [1, 2, 3, 4]);

        Assert.Contains(("upload", 9, "images", "ny.png", 4), api.Calls);
        Assert.Equal(["ny.png"], vm.Images.Select(f => f.Name));
        Assert.Null(vm.Error);
    }

    [Fact]
    public async Task Upload_over_25_MB_is_rejected_without_call()
    {
        var (api, vm) = await Load();
        await vm.UploadAsync("images", "stor.png", new byte[FileFolder.MaxBytes + 1]);

        Assert.Empty(api.Calls);
        Assert.Equal(FilesViewModel.TooLargeMessage, vm.Error);
    }

    [Fact]
    public async Task Upload_bad_request_shows_message()
    {
        var (api, vm) = await Load();
        api.NextError = new ApiException(HttpStatusCode.BadRequest);
        await vm.UploadAsync("images", "a.svg", [1]);

        Assert.Equal(FilesViewModel.UploadFailedMessage, vm.Error);
    }

    [Fact]
    public async Task Bad_gateway_shows_nextcloud_message()
    {
        var (api, vm) = await Load();
        api.NextError = new ApiException(HttpStatusCode.BadGateway);
        await vm.UploadAsync("images", "a.png", [1]);

        Assert.Equal(FilesViewModel.FileServerMessage, vm.Error);
    }

    [Fact]
    public async Task Delete_calls_api_and_reloads()
    {
        var (api, vm) = await Load(a => a.Files["images"] = [File("a.png")]);
        await vm.DeleteAsync("images", vm.Images.Single());

        Assert.Contains(("delete-file", 9, "images", "a.png"), api.Calls);
        Assert.Empty(vm.Images);
    }

    [Fact]
    public async Task Download_returns_bytes()
    {
        var (api, vm) = await Load(a => a.Files["images"] = [File("a.png")]);
        api.FileContent = [7, 8];

        Assert.Equal([7, 8], await vm.DownloadAsync("images", vm.Images.Single()));
    }

    [Fact]
    public async Task Add_link_posts_and_clears_form()
    {
        var (api, vm) = await Load();
        vm.NewLinkUrl = "https://ritning.se";
        vm.NewLinkDescription = "Ritning";
        await vm.AddLinkCommand.ExecuteAsync(null);

        Assert.Contains(("add-link", 9, new SaveJobLinkRequest("https://ritning.se", "Ritning")), api.Calls);
        Assert.Equal(["https://ritning.se"], vm.Links.Select(l => l.Url));
        Assert.Equal(("", null), (vm.NewLinkUrl, vm.NewLinkDescription));
    }

    [Fact]
    public async Task Add_link_disabled_without_url()
    {
        var (_, vm) = await Load();
        Assert.False(vm.AddLinkCommand.CanExecute(null));
        vm.NewLinkUrl = "https://a.se";
        Assert.True(vm.AddLinkCommand.CanExecute(null));
    }

    [Fact]
    public async Task Delete_link_removes_it()
    {
        var (api, vm) = await Load(a => a.Links.Add(new JobLinkDto(1, 9, "https://a.se", null, DateTime.UtcNow)));
        await vm.DeleteLinkCommand.ExecuteAsync(vm.Links.Single());

        Assert.Contains(("delete-link", 1), api.Calls);
        Assert.Empty(vm.Links);
    }
}
