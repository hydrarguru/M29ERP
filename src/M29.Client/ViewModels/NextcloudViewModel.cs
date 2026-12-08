using System.Collections.ObjectModel;
using System.Net;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using M29.Client.Api;
using M29.Contracts;

namespace M29.Client.ViewModels;

public partial class NextcloudViewModel(IApiClient api) : ViewModelBase
{
    private const string RootName = "M29 ERP";

    private readonly IApiClient _api = api;

    public ObservableCollection<StorageItemDto> Items { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Location))]
    [NotifyCanExecuteChangedFor(nameof(UpCommand))]
    public partial string Path { get; set; } = "";

    public string Location => Path.Length == 0 ? RootName : $"{RootName} / {Path.Replace("/", " / ")}";

    [ObservableProperty] public partial string? Error { get; set; }

    [RelayCommand]
    public async Task LoadAsync()
    {
        Error = await ErrorMessages.RunAsync(async () => Replace(Items, await _api.BrowseAsync(Path)), Describe);
    }

    [RelayCommand]
    private Task OpenAsync(StorageItemDto item)
    {
        if (!item.IsFolder) return Task.CompletedTask;
        Path = Child(item.Name);
        return LoadAsync();
    }

    [RelayCommand(CanExecute = nameof(CanGoUp))]
    private Task UpAsync()
    {
        Path = Path.Contains('/') ? Path[..Path.LastIndexOf('/')] : "";
        return LoadAsync();
    }

    private bool CanGoUp() => Path.Length > 0;

    public async Task<byte[]?> DownloadAsync(StorageItemDto file)
    {
        byte[]? content = null;
        Error = await ErrorMessages.RunAsync(async () => content = await _api.DownloadStorageFileAsync(Child(file.Name)), Describe);
        return content;
    }

    private string Child(string name) => Path.Length == 0 ? name : $"{Path}/{name}";

    private static string? Describe(HttpStatusCode status) => status == HttpStatusCode.BadGateway ? FilesViewModel.FileServerMessage : null;
}
