using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using M29.Client.ViewModels;
using M29.Contracts;

namespace M29.Client.Views;

public partial class FilesView : UserControl
{
    private const string ConfirmText = "Bekräfta borttagning";
    private const string DeleteText = "Ta bort";
    internal const string SaveFailed = "Kunde inte spara filen.";
    private const string ReadFailed = "Kunde inte läsa filen.";

    private (string Folder, string Name)? _armed;

    public FilesView() => InitializeComponent();

    private FilesViewModel? Model => DataContext as FilesViewModel;

    protected override async void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (Model is { } files) await files.LoadAsync();
    }

    private ListBox ListFor(string folder) => folder switch
    {
        FileFolder.Images => ImagesList,
        FileFolder.Mail => MailList,
        _ => SupplierList,
    };

    private Button DeleteButtonFor(string folder) => folder switch
    {
        FileFolder.Images => ImagesDelete,
        FileFolder.Mail => MailDelete,
        _ => SupplierDelete,
    };

    private static string FolderOf(object? sender) => (string)((Button)sender!).Tag!;

    private FileDto? SelectedIn(string folder) => ListFor(folder).SelectedItem as FileDto;

    private async void OnUploadClick(object? sender, RoutedEventArgs e)
    {
        var folder = FolderOf(sender);
        if (Model is not { } files || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;

        var picked = await storage.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = false, Title = "Välj fil" });
        if (picked.Count == 0) return;

        byte[] content;
        try
        {
            content = await ReadLimitedAsync(picked[0]);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            files.Error = ReadFailed;
            return;
        }

        await files.UploadAsync(folder, picked[0].Name, content);
    }

    internal static async Task<byte[]> ReadLimitedAsync(IStorageFile file)
    {
        await using var stream = await file.OpenReadAsync();
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while (buffer.Length <= FileFolder.MaxBytes && (read = await stream.ReadAsync(chunk)) > 0) buffer.Write(chunk, 0, read);
        return buffer.ToArray();
    }

    private async void OnDownloadClick(object? sender, RoutedEventArgs e)
    {
        var folder = FolderOf(sender);
        if (Model is not { } files || SelectedIn(folder) is not { } file) return;
        if (await files.DownloadAsync(folder, file) is not { } content) return;
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;

        try
        {
            var target = await storage.SaveFilePickerAsync(new FilePickerSaveOptions { SuggestedFileName = file.Name });
            if (target is null) return;
            await using var stream = await target.OpenWriteAsync();
            await stream.WriteAsync(content);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            files.Error = SaveFailed;
        }
    }

    private async void OnDeleteClick(object? sender, RoutedEventArgs e)
    {
        var folder = FolderOf(sender);
        if (Model is not { } files || SelectedIn(folder) is not { } file) return;

        if (_armed != (folder, file.Name))
        {
            _armed = (folder, file.Name);
            ((Button)sender!).Content = ConfirmText;
            return;
        }

        ResetDeleteButtons();
        await files.DeleteAsync(folder, file);
    }

    private void ResetDeleteButtons()
    {
        _armed = null;
        ImagesDelete.Content = MailDelete.Content = SupplierDelete.Content = DeleteText;
    }

    private void OnSelectionChanged(object? sender, SelectionChangedEventArgs e) => ResetDeleteButtons();

    private async void OnImageSelected(object? sender, SelectionChangedEventArgs e)
    {
        ResetDeleteButtons();
        Preview.Source = null;
        if (Model is not { } files || SelectedIn(FileFolder.Images) is not { } file) return;
        if (await files.DownloadAsync(FileFolder.Images, file) is not { } content) return;

        try
        {
            Preview.Source = new Bitmap(new MemoryStream(content));
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException)
        {
            Preview.Source = null;
        }
    }

    private async void OnOpenLinkClick(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not JobLinkDto link || TopLevel.GetTopLevel(this)?.Launcher is not { } launcher) return;
        await launcher.LaunchUriAsync(new Uri(link.Url));
    }

    private void OnDeleteLinkClick(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is JobLinkDto link) Model?.DeleteLinkCommand.Execute(link);
    }
}
