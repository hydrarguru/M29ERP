using Avalonia.Styling;
using M29.Client.Theme;

namespace M29.Client.Tests;

public class ThemeServiceTests
{
    private sealed class MemoryStore(string? saved = null) : IThemeStore
    {
        public string? Saved { get; private set; } = saved;

        public string? Load() => Saved;

        public void Save(string value) => Saved = value;
    }

    private static (ThemeService Service, MemoryStore Store, List<ThemeVariant> Applied) Create(string? saved = null, bool systemIsDark = false)
    {
        var store = new MemoryStore(saved);
        var applied = new List<ThemeVariant>();
        return (new ThemeService(store, applied.Add, () => systemIsDark), store, applied);
    }

    [Fact]
    public void Without_a_saved_choice_the_system_setting_is_followed()
    {
        var (service, _, applied) = Create();

        service.Load();

        Assert.Equal(ThemeChoice.System, service.Choice);
        Assert.Equal([ThemeVariant.Default], applied);
    }

    [Theory]
    [InlineData("Light", ThemeChoice.Light)]
    [InlineData("Dark", ThemeChoice.Dark)]
    [InlineData("System", ThemeChoice.System)]
    public void A_saved_choice_is_applied_on_load(string saved, ThemeChoice expected)
    {
        var (service, _, _) = Create(saved);

        service.Load();

        Assert.Equal(expected, service.Choice);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Purple")]
    [InlineData("42")]
    public void An_unknown_saved_value_falls_back_to_system(string saved)
    {
        var (service, _, _) = Create(saved);

        service.Load();

        Assert.Equal(ThemeChoice.System, service.Choice);
    }

    [Fact]
    public void Choosing_dark_applies_the_dark_variant_and_saves_the_choice()
    {
        var (service, store, applied) = Create();

        service.Set(ThemeChoice.Dark);

        Assert.Equal([ThemeVariant.Dark], applied);
        Assert.Equal("Dark", store.Saved);
    }

    [Fact]
    public void Choosing_light_applies_the_light_variant()
    {
        var (service, _, applied) = Create();

        service.Set(ThemeChoice.Light);

        Assert.Equal([ThemeVariant.Light], applied);
    }

    [Fact]
    public void The_choice_survives_a_new_service_on_the_same_store()
    {
        var (first, store, _) = Create();
        first.Set(ThemeChoice.Dark);
        var second = new ThemeService(store, _ => { });

        second.Load();

        Assert.Equal(ThemeChoice.Dark, second.Choice);
    }

    [Theory]
    [InlineData(null, false, false)]
    [InlineData(null, true, true)]
    [InlineData("Light", true, false)]
    [InlineData("Dark", false, true)]
    public void IsDark_follows_the_choice_or_else_the_system(string? saved, bool systemIsDark, bool expected)
    {
        var (service, _, _) = Create(saved, systemIsDark);
        service.Load();

        Assert.Equal(expected, service.IsDark);
    }

    [Fact]
    public void Toggling_from_a_dark_system_chooses_light_and_saves_it()
    {
        var (service, store, applied) = Create(systemIsDark: true);
        service.Load();

        service.Toggle();

        Assert.Equal((ThemeChoice.Light, "Light"), (service.Choice, store.Saved));
        Assert.Equal(ThemeVariant.Light, applied[^1]);
        Assert.False(service.IsDark);
    }

    [Fact]
    public void Toggling_twice_returns_to_the_first_theme()
    {
        var (service, _, _) = Create("Light");
        service.Load();

        service.Toggle();
        service.Toggle();

        Assert.Equal(ThemeChoice.Light, service.Choice);
    }
}
