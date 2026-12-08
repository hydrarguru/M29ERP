using System.Net;
using M29.Client.Api;
using M29.Client.ViewModels;
using M29.Contracts;

namespace M29.Client.Tests;

public class NextcloudViewModelTests
{
    private static StorageItemDto Folder(string name) => new(name, true, 0, DateTime.UnixEpoch);

    private static StorageItemDto File(string name) => new(name, false, 3, DateTime.UnixEpoch);

    private static (FakeApiClient Api, NextcloudViewModel Model) Create()
    {
        var api = new FakeApiClient();
        api.Storage[""] = [Folder("1001 Kund")];
        api.Storage["1001 Kund"] = [Folder("Uppdrag"), File("avtal.pdf")];
        return (api, new NextcloudViewModel(api));
    }

    [Fact]
    public async Task Opens_folders_and_goes_back_up()
    {
        var (_, model) = Create();
        await model.LoadAsync();
        Assert.False(model.UpCommand.CanExecute(null));

        await model.OpenCommand.ExecuteAsync(model.Items[0]);

        Assert.Equal("M29 ERP / 1001 Kund", model.Location);
        Assert.Equal(["Uppdrag", "avtal.pdf"], model.Items.Select(i => i.Name));

        await model.UpCommand.ExecuteAsync(null);

        Assert.Equal("M29 ERP", model.Location);
        Assert.Equal(["1001 Kund"], model.Items.Select(i => i.Name));
    }

    [Fact]
    public async Task Downloads_a_file_by_its_full_path()
    {
        var (api, model) = Create();
        await model.LoadAsync();
        await model.OpenCommand.ExecuteAsync(model.Items[0]);

        var content = await model.DownloadAsync(model.Items[1]);

        Assert.Equal(api.FileContent, content);
        Assert.Contains(("download-storage", "1001 Kund/avtal.pdf"), api.Calls);
    }

    [Fact]
    public async Task Opening_a_file_does_not_change_folder()
    {
        var (_, model) = Create();
        await model.LoadAsync();
        await model.OpenCommand.ExecuteAsync(model.Items[0]);

        await model.OpenCommand.ExecuteAsync(model.Items[1]);

        Assert.Equal("M29 ERP / 1001 Kund", model.Location);
    }

    [Fact]
    public async Task File_server_down_shows_message()
    {
        var (api, model) = Create();
        api.NextError = new ApiException(HttpStatusCode.BadGateway);

        await model.LoadAsync();

        Assert.Equal(FilesViewModel.FileServerMessage, model.Error);
    }
}
