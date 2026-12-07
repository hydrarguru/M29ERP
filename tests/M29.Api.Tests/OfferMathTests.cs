using M29.Contracts;

namespace M29.Api.Tests;

public class OfferMathTests
{
    [Fact]
    public void Material_unit_price_includes_markup_rounded_to_ore() =>
        Assert.Equal(114.99m, OfferMath.UnitPrice(OfferRowKind.Material, 99.99m, 15m));

    [Fact]
    public void Labour_ignores_markup() =>
        Assert.Equal(650m, OfferMath.UnitPrice(OfferRowKind.Labour, 650m, 20m));

    [Fact]
    public void Amount_uses_rounded_unit_price() =>
        Assert.Equal(344.97m, OfferMath.Amount(3m, 114.99m));

    [Fact]
    public void Vat_is_25_percent_rounded_away_from_zero() =>
        Assert.Equal((0.10m, 0.03m, 0.13m), OfferMath.Totals([(0.10m, 25m)]));

    [Fact]
    public void Totals_sum_rows_then_add_vat() =>
        Assert.Equal((2294.97m, 573.74m, 2868.71m), OfferMath.Totals([(344.97m, 25m), (1950m, 25m)]));

    [Fact]
    public void Empty_offer_totals_zero() =>
        Assert.Equal((0m, 0m, 0m), OfferMath.Totals([]));

    [Fact]
    public void Sek_formats_swedish()
    {
        Assert.Equal("1 234,50 kr", OfferMath.Sek(1234.5m));
        Assert.Equal("0,00 kr", OfferMath.Sek(0m));
    }

    [Fact]
    public void Totals_use_the_given_vat_percent() =>
        Assert.Equal((1000m, 120m, 1120m), OfferMath.Totals([(1000m, 12m)]));

    [Fact]
    public void Zero_vat_gives_no_vat() =>
        Assert.Equal((1000m, 0m, 1000m), OfferMath.Totals([(1000m, 0m)]));

    [Fact]
    public void Rows_with_different_vat_rates_are_taxed_separately() =>
        Assert.Equal((2000m, 370m, 2370m), OfferMath.Totals([(1000m, 25m), (1000m, 12m)]));

    [Fact]
    public void Vat_by_rate_lists_each_rate_once_in_ascending_order() =>
        Assert.Equal([(6m, 60m), (25m, 275m)], OfferMath.VatByRate([(1000m, 25m), (1000m, 6m), (100m, 25m)]));
}
