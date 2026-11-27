using Avalonia.Styling;

namespace M29.Client.Theme;

public enum ThemeChoice { System, Light, Dark }

public interface IThemeStore
{
    string? Load();

    void Save(string value);
}

public sealed class MemoryThemeStore : IThemeStore
{
    private string? _value;

    public string? Load() => _value;

    public void Save(string value) => _value = value;
}

public sealed class ThemeService(IThemeStore store, Action<ThemeVariant> apply, Func<bool>? systemIsDark = null)
{
    public ThemeChoice Choice { get; private set; }

    public bool IsDark => Choice switch
    {
        ThemeChoice.Dark => true,
        ThemeChoice.Light => false,
        _ => systemIsDark?.Invoke() ?? false,
    };

    public void Toggle() => Set(IsDark ? ThemeChoice.Light : ThemeChoice.Dark);

    public void Load()
    {
        Choice = Enum.TryParse<ThemeChoice>(store.Load(), out var saved) && Enum.IsDefined(saved) ? saved : ThemeChoice.System;
        apply(ToVariant(Choice));
    }

    public void Set(ThemeChoice choice)
    {
        Choice = choice;
        store.Save(choice.ToString());
        apply(ToVariant(choice));
    }

    private static ThemeVariant ToVariant(ThemeChoice choice) => choice switch
    {
        ThemeChoice.Light => ThemeVariant.Light,
        ThemeChoice.Dark => ThemeVariant.Dark,
        _ => ThemeVariant.Default,
    };
}
