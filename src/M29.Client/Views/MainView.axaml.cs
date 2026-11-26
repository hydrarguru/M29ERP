using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using M29.Client.ViewModels;

namespace M29.Client.Views;

public partial class MainView : UserControl
{
    public MainView()
    {
        InitializeComponent();
    }

    // Selection only changes for a new item, so an already selected item needs its own activation to leave a sub-page.
    private void OnNavActivated(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel main && (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is { DataContext: NavItem item })
        {
            main.NavigateCommand.Execute(item);
        }
    }

    private void OnNavKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Space) OnNavActivated(sender, e);
    }
}
