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
    public void Budget_color_per_level()
    {
        Assert.Equal(["#667085", "#667085", "#B54708", "#B42318"],
            new[] { BudgetLevel.None, BudgetLevel.Ok, BudgetLevel.Warning, BudgetLevel.Over }.Select(DisplayText.BudgetColor));
    }
}
