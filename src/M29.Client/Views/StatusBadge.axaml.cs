using Avalonia;
using Avalonia.Controls;
using M29.Client.ViewModels;

namespace M29.Client.Views;

public partial class StatusBadge : UserControl
{
    public static readonly StyledProperty<string?> TitleProperty = AvaloniaProperty.Register<StatusBadge, string?>(nameof(Title));
    public static readonly StyledProperty<string?> StateProperty = AvaloniaProperty.Register<StatusBadge, string?>(nameof(State));
    public static readonly StyledProperty<string?> TipProperty = AvaloniaProperty.Register<StatusBadge, string?>(nameof(Tip));
    public static readonly StyledProperty<bool> ShowStateProperty = AvaloniaProperty.Register<StatusBadge, bool>(nameof(ShowState), true);
    public static readonly StyledProperty<StatusLevel> LevelProperty = AvaloniaProperty.Register<StatusBadge, StatusLevel>(nameof(Level));

    public static readonly StyledProperty<IReadOnlyList<StatusTipSection>> SectionsProperty = AvaloniaProperty.Register<StatusBadge, IReadOnlyList<StatusTipSection>>(nameof(Sections), []);

    public StatusBadge()
    {
        InitializeComponent();
        UpdateLevel();
    }

    public string? Title { get => GetValue(TitleProperty); set => SetValue(TitleProperty, value); }

    public string? State { get => GetValue(StateProperty); set => SetValue(StateProperty, value); }

    public string? Tip { get => GetValue(TipProperty); set => SetValue(TipProperty, value); }

    public IReadOnlyList<StatusTipSection> Sections { get => GetValue(SectionsProperty); private set => SetValue(SectionsProperty, value); }

    public bool ShowState { get => GetValue(ShowStateProperty); set => SetValue(ShowStateProperty, value); }

    public StatusLevel Level { get => GetValue(LevelProperty); set => SetValue(LevelProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == LevelProperty) UpdateLevel();
        if (change.Property == TipProperty) Sections = StatusTipSection.Parse(Tip);
    }

    private void UpdateLevel()
    {
        Badge.Classes.Set("success", Level == StatusLevel.Ok);
        Badge.Classes.Set("danger", Level == StatusLevel.Error);
        Badge.Classes.Set("warning", Level == StatusLevel.Warning);
    }
}
