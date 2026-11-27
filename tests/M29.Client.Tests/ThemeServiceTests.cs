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

    private static (ThemeService Service, MemoryStore Store, List<ThemeVariant> Applied) Create(string? saved = null)
    {
        var store = new MemoryStore(saved);
        var applied = new List<ThemeVariant>();
        return (new ThemeService(store, applied.Add), store, applied);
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

    [Fact]
    public void Options_have_swedish_labels_in_a_fixed_order() =>
        Assert.Equal(["Följ systemet", "Ljust", "Mörkt"], ThemeService.Options.Select(o => o.Label));
}
