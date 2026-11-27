using Avalonia;
using Avalonia.Controls;
using M29.Client.ViewModels;

namespace M29.Client.Views;

public partial class ArchiveView : UserControl
{
    public ArchiveView() => InitializeComponent();

    protected override async void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (DataContext is ArchiveViewModel archive) await archive.LoadAsync();
    }
}
