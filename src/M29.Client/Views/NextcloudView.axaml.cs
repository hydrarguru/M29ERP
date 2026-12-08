using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using M29.Client.ViewModels;
using M29.Contracts;

namespace M29.Client.Views;

public partial class NextcloudView : UserControl
{
    public static readonly FuncValueConverter<bool, string> ActionTip = new(isFolder => isFolder ? "Öppna mappen" : "Ladda ner filen");

    public NextcloudView() => InitializeComponent();

    private NextcloudViewModel? Model => DataContext as NextcloudViewModel;

    protected override async void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (Model is { } model) await model.LoadAsync();
    }

    private async void OnItemClick(object? sender, RoutedEventArgs e)
    {
        if (Model is not { } model || (sender as Control)?.DataContext is not StorageItemDto item) return;
        if (item.IsFolder)
        {
            await model.OpenCommand.ExecuteAsync(item);
            return;
        }

        if (await model.DownloadAsync(item) is not { } content) return;
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;

        try
        {
            var target = await storage.SaveFilePickerAsync(new FilePickerSaveOptions { SuggestedFileName = item.Name });
            if (target is null) return;
            await using var stream = await target.OpenWriteAsync();
            await stream.WriteAsync(content);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            model.Error = FilesView.SaveFailed;
        }
    }
}
