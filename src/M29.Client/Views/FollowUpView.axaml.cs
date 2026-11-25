using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using M29.Client.ViewModels;
using M29.Contracts;

namespace M29.Client.Views;

public partial class FollowUpView : UserControl
{
    private const string ConfirmText = "Bekräfta borttagning";
    private const string DeleteText = "Ta bort";
    private const string SaveFailed = "Kunde inte spara filen.";
    private const string ReadFailed = "Kunde inte läsa filen.";

    private static readonly FilePickerFileType Pdf = new("PDF") { Patterns = ["*.pdf"], MimeTypes = ["application/pdf"] };
    private static readonly FilePickerFileType Images = new("Bilder") { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.gif", "*.webp"] };

    private (Button Button, object Key)? _armed;

    public FollowUpView() => InitializeComponent();

    private FollowUpViewModel? Model => DataContext as FollowUpViewModel;

    protected override async void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (Model is { } followUp) await followUp.LoadAsync();
    }

    private void OnEntrySelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (Model is not { } followUp) return;
        followUp.SelectedForReport.Clear();
        foreach (var entry in EntriesList.SelectedItems!.OfType<StatusEntryDto>()) followUp.SelectedForReport.Add(entry);
        Disarm();
    }

    private bool Arm(Button button, object key)
    {
        if (_armed is { } armed && armed.Button == button && Equals(armed.Key, key))
        {
            Disarm();
            return false;
        }

        Disarm();
        _armed = (button, key);
        button.Content = ConfirmText;
        return true;
    }

    private void Disarm()
    {
        if (_armed is { } armed) armed.Button.Content = DeleteText;
        _armed = null;
    }

    // The button also has a command; marking the first click as handled keeps the command for the confirming click.
    private void OnConfirmClick(object? sender, RoutedEventArgs e)
    {
        var button = (Button)sender!;
        if (Arm(button, button.DataContext!)) e.Handled = true;
    }

    private StatusEntryDto? EntryOf(object? sender) => (sender as Control)?.FindAncestorOfType<ListBoxItem>()?.DataContext as StatusEntryDto;

    private async void OnAttachImageClick(object? sender, RoutedEventArgs e)
    {
        if (Model is not { } followUp || EntryOf(sender) is not { } entry || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;

        var picked = await storage.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = false, Title = "Välj bild", FileTypeFilter = [Images] });
        if (picked.Count == 0) return;

        byte[] content;
        try
        {
            content = await FilesView.ReadLimitedAsync(picked[0]);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            followUp.Error = ReadFailed;
            return;
        }

        await followUp.AttachImageAsync(entry, picked[0].Name, content);
    }

    private async void OnDownloadImageClick(object? sender, RoutedEventArgs e)
    {
        if (Model is not { } followUp || EntryOf(sender) is not { } entry) return;
        var name = (string)((Button)sender!).Tag!;
        if (await followUp.DownloadImageAsync(entry, name) is { } content) await SaveAsync(content, name, null);
    }

    private async void OnDeleteImageClick(object? sender, RoutedEventArgs e)
    {
        var button = (Button)sender!;
        var name = (string)button.Tag!;
        if (Model is not { } followUp || EntryOf(sender) is not { } entry || Arm(button, (entry.Id, name))) return;
        await followUp.DeleteImageAsync(entry, name);
    }

    private async void OnCreateReportClick(object? sender, RoutedEventArgs e)
    {
        if (Model is not { } followUp || await followUp.CreateReportAsync() is not { } pdf) return;
        await SaveAsync(pdf, followUp.CreatedReportName ?? $"Lägesrapport {followUp.Job.Number} {followUp.Today:yyyy-MM-dd}.pdf", Pdf);
    }

    private async void OnDownloadReportClick(object? sender, RoutedEventArgs e)
    {
        if (Model is not { } followUp || ReportsList.SelectedItem is not FileDto report) return;
        if (await followUp.DownloadReportAsync(report) is { } content) await SaveAsync(content, report.Name, Pdf);
    }

    private async Task SaveAsync(byte[] content, string suggestedName, FilePickerFileType? type)
    {
        if (Model is not { } followUp || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;

        try
        {
            var target = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                SuggestedFileName = suggestedName,
                FileTypeChoices = type is null ? null : [type],
            });
            if (target is null) return;
            await using var stream = await target.OpenWriteAsync();
            await stream.WriteAsync(content);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            followUp.Error = SaveFailed;
        }
    }
}
