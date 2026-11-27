using Avalonia.Styling;

namespace M29.Client.Theme;

public enum ThemeChoice { System, Light, Dark }

public record ThemeOption(ThemeChoice Choice, string Label);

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

public sealed class ThemeService(IThemeStore store, Action<ThemeVariant> apply)
{
    public static IReadOnlyList<ThemeOption> Options { get; } =
    [
        new(ThemeChoice.System, "Följ systemet"),
        new(ThemeChoice.Light, "Ljust"),
        new(ThemeChoice.Dark, "Mörkt"),
    ];

    public ThemeChoice Choice { get; private set; }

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
