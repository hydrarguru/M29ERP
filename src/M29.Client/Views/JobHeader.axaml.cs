using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;

namespace M29.Client.Views;

public partial class JobHeader : UserControl
{
    public static readonly StyledProperty<ICommand?> BackCommandProperty =
        AvaloniaProperty.Register<JobHeader, ICommand?>(nameof(BackCommand));

    public JobHeader() => InitializeComponent();

    public ICommand? BackCommand
    {
        get => GetValue(BackCommandProperty);
        set => SetValue(BackCommandProperty, value);
    }
}
