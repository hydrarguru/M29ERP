using M29.Client.Views;
using M29.Contracts;

namespace M29.Client.Tests;

public class DisplayTextTests
{
    [Fact]
    public void Roles_and_status_are_shown_in_swedish()
    {
        Assert.Equal("Anställd", DisplayText.Role(Roles.Employee));
        Assert.Equal("Admin", DisplayText.Role(Roles.Admin));
        Assert.Equal("Inaktiv", DisplayText.Active(false));
        Assert.Equal("Aktiv", DisplayText.Active(true));
    }

    [Fact]
    public void Offer_status_and_row_kind_are_shown_in_swedish()
    {
        Assert.Equal(["Utkast", "Skickad", "Godkänd", "Avböjd"], OfferStatus.All.Select(DisplayText.OfferStatus));
        Assert.Equal("Material", DisplayText.RowKind(OfferRowKind.Material));
        Assert.Equal("Arbete", DisplayText.RowKind(OfferRowKind.Labour));
    }

    [Fact]
    public void Extra_work_status_is_shown_in_swedish() =>
        Assert.Equal(["Föreslagen", "Godkänd", "Avböjd"], ExtraWorkStatus.All.Select(DisplayText.ExtraWork));

    [Fact]
    public void Budget_brush_key_per_level()
    {
        Assert.Equal(["M29.TextMuted", "M29.TextMuted", "M29.WarningText", "M29.DangerText"],
            new[] { BudgetLevel.None, BudgetLevel.Ok, BudgetLevel.Warning, BudgetLevel.Over }.Select(DisplayText.BudgetBrushKey));
    }

    [Theory]
    [InlineData(512, "512 B")]
    [InlineData(1536, "1,5 kB")]
    [InlineData(5 * 1024 * 1024, "5 MB")]
    [InlineData(1_300_000, "1,2 MB")]
    public void File_size_uses_swedish_decimals(long bytes, string expected) => Assert.Equal(expected, DisplayText.FileSize(bytes));

    [Theory]
    [InlineData(2, "2", true)]
    [InlineData(2, "3", false)]
    [InlineData(0, null, false)]
    public void Step_converter_matches_parameter(int step, string? parameter, bool expected) =>
        Assert.Equal(expected, DisplayText.StepConverter.Convert(step, typeof(bool), parameter, System.Globalization.CultureInfo.InvariantCulture));
}
