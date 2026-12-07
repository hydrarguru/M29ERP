using System.Globalization;

namespace M29.Contracts;

public static class OfferMath
{
    // Built by hand because the browser client may run without culture data for sv-SE.
    public static NumberFormatInfo SwedishNumbers { get; } = new()
    {
        NumberDecimalSeparator = ",",
        NumberGroupSeparator = " ",
        NumberDecimalDigits = 2,
    };

    public static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    public static decimal UnitPrice(string kind, decimal price, decimal markupPercent) =>
        kind == OfferRowKind.Material ? Round(price * (1 + markupPercent / 100)) : price;

    public static decimal Amount(decimal quantity, decimal unitPrice) => Round(quantity * unitPrice);

    public static IReadOnlyList<(decimal VatPercent, decimal Vat)> VatByRate(IEnumerable<(decimal Amount, decimal VatPercent)> lines) =>
        lines.GroupBy(line => line.VatPercent)
            .OrderBy(group => group.Key)
            .Select(group => (group.Key, Round(group.Sum(line => line.Amount) * group.Key / 100)))
            .ToList();

    public static (decimal Subtotal, decimal Vat, decimal Total) Totals(IEnumerable<(decimal Amount, decimal VatPercent)> lines)
    {
        var all = lines.ToList();
        var subtotal = all.Sum(line => line.Amount);
        var vat = VatByRate(all).Sum(rate => rate.Vat);
        return (subtotal, vat, subtotal + vat);
    }

    public static string Sek(decimal value) => value.ToString("N2", SwedishNumbers) + " kr";
}
