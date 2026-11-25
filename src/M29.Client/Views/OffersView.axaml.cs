using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using M29.Client.ViewModels;

namespace M29.Client.Views;

public partial class OffersView : UserControl
{
    private const string SaveFailed = "Kunde inte spara filen.";

    public OffersView() => InitializeComponent();

    protected override async void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (DataContext is OffersViewModel offers) await offers.LoadAsync();
    }

    private async void OnDownloadPdfClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not OffersViewModel { Editor: { } editor }) return;
        if (await editor.DownloadPdfAsync() is not { } file) return;
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;

        try
        {
            var target = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                SuggestedFileName = file.FileName,
                DefaultExtension = "pdf",
                FileTypeChoices = [new FilePickerFileType("PDF") { Patterns = ["*.pdf"], MimeTypes = ["application/pdf"] }],
            });
            if (target is null) return;
            await using var stream = await target.OpenWriteAsync();
            await stream.WriteAsync(file.Content);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            editor.Error = SaveFailed;
        }
    }
}
