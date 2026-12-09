using Avalonia.Controls;
using Avalonia.Interactivity;

namespace M29.Client.Views;

public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();
        Version.Text = AppVersion.Text;
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();
}
