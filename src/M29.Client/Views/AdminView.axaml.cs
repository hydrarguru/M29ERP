using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using M29.Contracts;
using M29.Client.ViewModels;

namespace M29.Client.Views;

public partial class AdminView : UserControl
{
    public AdminView() => InitializeComponent();

    protected override async void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (DataContext is AdminViewModel admin) await admin.LoadAsync();
    }

    private async void OnChooseLogoClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not AdminViewModel admin || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;

        var picked = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            AllowMultiple = false,
            Title = "Välj logga",
            FileTypeFilter = [new FilePickerFileType("Bilder") { Patterns = ["*.png", "*.jpg", "*.jpeg"] }],
        });
        if (picked.Count == 0) return;

        byte[] content;
        try
        {
            await using var stream = await picked[0].OpenReadAsync();
            var buffer = new byte[SettingsDto.MaxLogoBytes + 1];
            content = buffer[..await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false)];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            admin.Settings.Message = SettingsAdminViewModel.LogoInvalidMessage;
            return;
        }

        await admin.Settings.UploadLogoAsync(content);
    }
}
