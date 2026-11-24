using Avalonia;
using Avalonia.Controls;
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
}
