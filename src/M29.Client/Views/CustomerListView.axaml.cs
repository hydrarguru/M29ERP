using Avalonia;
using Avalonia.Controls;
using M29.Client.ViewModels;

namespace M29.Client.Views;

public partial class CustomerListView : UserControl
{
    public CustomerListView() => InitializeComponent();

    protected override async void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (DataContext is CustomerListViewModel list) await list.LoadAsync();
    }
}
