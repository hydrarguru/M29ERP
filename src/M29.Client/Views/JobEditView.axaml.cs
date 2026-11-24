using Avalonia;
using Avalonia.Controls;
using M29.Client.ViewModels;

namespace M29.Client.Views;

public partial class JobEditView : UserControl
{
    public JobEditView() => InitializeComponent();

    protected override async void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (DataContext is JobEditViewModel form) await form.LoadAsync();
    }
}
