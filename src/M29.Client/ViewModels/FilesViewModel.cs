using System.Collections.ObjectModel;
using System.Net;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using M29.Client.Api;
using M29.Contracts;

namespace M29.Client.ViewModels;

public partial class FilesViewModel(IApiClient api, JobDto job, Action close, Action<JobTab>? showTab = null) : ViewModelBase, IJobPage
{
    public const string TooLargeMessage = "Filen är större än 25 MB.";
    public const string UploadFailedMessage = "Filen kunde inte laddas upp. Kontrollera filtyp och storlek (högst 25 MB).";
    public const string FileServerMessage = "Filservern (Nextcloud) svarar inte. Försök igen om en stund.";

    private readonly IApiClient _api = api;
    private readonly Action _close = close;

    public JobDto Job { get; } = job;

    public JobTab Tab => JobTab.Files;

    [RelayCommand]
    private void ShowTab(JobTab tab) => showTab?.Invoke(tab);

    public string Heading => $"Filer och länkar för {Job.Number} {Job.Title}";

    public ObservableCollection<FileDto> Images { get; } = [];
    public ObservableCollection<FileDto> Mail { get; } = [];
    public ObservableCollection<FileDto> SupplierOffers { get; } = [];
    public ObservableCollection<JobLinkDto> Links { get; } = [];

    [ObservableProperty] public partial string? Error { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddLinkCommand))]
    public partial string NewLinkUrl { get; set; } = "";

    [ObservableProperty] public partial string? NewLinkDescription { get; set; }

    public async Task LoadAsync()
    {
        Error = null;
        foreach (var folder in new[] { FileFolder.Images, FileFolder.Mail, FileFolder.SupplierOffers }) await LoadFolderAsync(folder);
        Error = await ErrorMessages.RunAsync(LoadLinksAsync, Describe) ?? Error;
    }

    public async Task UploadAsync(string folder, string fileName, byte[] content)
    {
        if (content.Length > FileFolder.MaxBytes)
        {
            Error = TooLargeMessage;
            return;
        }

        Error = await ErrorMessages.RunAsync(() => _api.UploadFileAsync(Job.Id, folder, fileName, content), status => status switch
        {
            HttpStatusCode.BadRequest or HttpStatusCode.RequestEntityTooLarge => UploadFailedMessage,
            _ => Describe(status),
        });
        await LoadFolderAsync(folder);
    }

    public async Task<byte[]?> DownloadAsync(string folder, FileDto file)
    {
        byte[]? content = null;
        Error = await ErrorMessages.RunAsync(async () => content = await _api.DownloadFileAsync(Job.Id, folder, file.Name), Describe);
        return content;
    }

    public async Task DeleteAsync(string folder, FileDto file)
    {
        Error = await ErrorMessages.RunAsync(() => _api.DeleteFileAsync(Job.Id, folder, file.Name), Describe);
        await LoadFolderAsync(folder);
    }

    [RelayCommand(CanExecute = nameof(CanAddLink))]
    private async Task AddLinkAsync()
    {
        Error = await ErrorMessages.RunAsync(async () =>
        {
            await _api.AddLinkAsync(Job.Id, new SaveJobLinkRequest(NewLinkUrl, NewLinkDescription));
            NewLinkUrl = "";
            NewLinkDescription = null;
        }, status => status == HttpStatusCode.BadRequest ? "Länken måste vara en webbadress som börjar med http:// eller https://." : null);
        Error ??= await ErrorMessages.RunAsync(LoadLinksAsync, Describe);
    }

    private bool CanAddLink() => !string.IsNullOrWhiteSpace(NewLinkUrl);

    [RelayCommand]
    private async Task DeleteLinkAsync(JobLinkDto link)
    {
        Error = await ErrorMessages.RunAsync(() => _api.DeleteLinkAsync(link.Id), Describe);
        Error ??= await ErrorMessages.RunAsync(LoadLinksAsync, Describe);
    }

    [RelayCommand]
    private void Close() => _close();

    private static string? Describe(HttpStatusCode status) => status == HttpStatusCode.BadGateway ? FileServerMessage : null;

    private ObservableCollection<FileDto> Collection(string folder) => folder switch
    {
        FileFolder.Images => Images,
        FileFolder.Mail => Mail,
        FileFolder.SupplierOffers => SupplierOffers,
        _ => throw new ArgumentException($"Unknown folder '{folder}'.", nameof(folder)),
    };

    private async Task LoadFolderAsync(string folder)
    {
        var error = await ErrorMessages.RunAsync(async () =>
        {
            var files = await _api.GetFilesAsync(Job.Id, folder);
            var target = Collection(folder);
            target.Clear();
            foreach (var file in files) target.Add(file);
        }, Describe);
        Error ??= error;
    }

    private async Task LoadLinksAsync()
    {
        var links = await _api.GetLinksAsync(Job.Id);
        Links.Clear();
        foreach (var link in links) Links.Add(link);
    }
}
