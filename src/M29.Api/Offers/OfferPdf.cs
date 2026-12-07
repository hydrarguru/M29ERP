using M29.Contracts;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace M29.Api.Offers;

public static class OfferPdf
{
    private const string Muted = "#667085";
    internal static readonly byte[] Logo = ReadLogo();

    static OfferPdf() => QuestPDF.Settings.License = LicenseType.Community;

    public static string ValidUntilText(DateOnly date, int validDays) => $"Giltig t.o.m. {date.AddDays(validDays):yyyy-MM-dd}";

    public static string VatLabel(decimal percent) => $"Moms {percent.ToString("0.##", OfferMath.SwedishNumbers)} %";

    public static string PaymentText(int paymentDays) => $"Betalningsvillkor: {paymentDays} dagar netto";

    public static IReadOnlyList<string> CompanyLines(CompanyInfo company)
    {
        var lines = new List<string>();
        if (!string.IsNullOrWhiteSpace(company.Name)) lines.Add(company.Name.Trim());
        if (!string.IsNullOrWhiteSpace(company.Address))
        {
            lines.AddRange(company.Address.Replace("\\n", "\n").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        }

        if (!string.IsNullOrWhiteSpace(company.OrgNo)) lines.Add($"Org.nr {company.OrgNo.Trim()}");
        if (!string.IsNullOrWhiteSpace(company.Phone)) lines.Add(company.Phone.Trim());
        if (!string.IsNullOrWhiteSpace(company.Email)) lines.Add(company.Email.Trim());
        return lines;
    }

    public static IReadOnlyList<(decimal Amount, decimal VatPercent)> VatLines(OfferDto offer, IReadOnlyList<ExtraWorkDto> extraWorks) =>
        [.. offer.Rows.Select(r => (r.Amount, r.VatPercent)), .. extraWorks.Select(e => (e.Amount, offer.VatPercent))];

    public static (decimal Subtotal, decimal Vat, decimal Total) Totals(OfferDto offer, IReadOnlyList<ExtraWorkDto> extraWorks) =>
        OfferMath.Totals(VatLines(offer, extraWorks));

    public static IReadOnlyList<ExtraWorkDto> ExtraWorksOn(OfferDto offer, IReadOnlyList<ExtraWorkDto>? approvedExtraWorks) =>
        offer.Status == OfferStatus.Approved ? approvedExtraWorks ?? [] : [];

    public static byte[] Render(OfferDto offer, JobDto job, CustomerDto customer, DateOnly date, CompanyInfo? company = null, IReadOnlyList<ExtraWorkDto>? approvedExtraWorks = null)
    {
        var extraWorks = ExtraWorksOn(offer, approvedExtraWorks);
        var (subtotal, vat, total) = Totals(offer, extraWorks);
        return Document.Create(document => document.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(2, Unit.Centimetre);
            page.DefaultTextStyle(style => style.FontSize(10));
            page.Header().PaddingBottom(20).Row(row =>
            {
                row.RelativeItem().Column(brand =>
                {
                    brand.Item().Width(120).Height(60).AlignLeft().Image(company?.Logo ?? Logo).FitArea();
                    foreach (var line in CompanyLines(company ?? new CompanyInfo(null, null, null, null, null)))
                    {
                        brand.Item().Text(line).FontSize(8).FontColor(Muted);
                    }
                });
                row.RelativeItem().AlignRight().Column(column =>
                {
                    column.Item().AlignRight().Text("Offert").FontSize(20).SemiBold();
                    column.Item().AlignRight().Text($"{job.Number} v{offer.VersionNo}");
                    column.Item().AlignRight().Text(date.ToString("yyyy-MM-dd")).FontColor(Muted);
                });
            });
            page.Content().Column(column =>
            {
                column.Spacing(12);
                column.Item().Column(block =>
                {
                    block.Item().Text(customer.Name).SemiBold();
                    foreach (var line in CustomerLines(customer)) block.Item().Text(line);
                });
                column.Item().Text(job.Title).FontSize(13).SemiBold();
                if (offer.Note is { } note) column.Item().Text(note);
                column.Item().Table(table => RowsTable(table, offer));
                if (extraWorks.Count > 0)
                {
                    column.Item().Text("Tilläggsarbeten (ÄTA)").FontSize(11).SemiBold();
                    column.Item().Table(table => ExtraWorkTable(table, extraWorks));
                }

                column.Item().AlignRight().Width(240).Column(totals =>
                {
                    if (extraWorks.Count > 0)
                    {
                        TotalLine(totals, "Summa offert", offer.Subtotal, bold: false);
                        TotalLine(totals, "Summa ÄTA", extraWorks.Sum(e => e.Amount), bold: false);
                    }

                    TotalLine(totals, "Summa exkl. moms", subtotal, bold: false);
                    foreach (var (percent, rateVat) in OfferMath.VatByRate(VatLines(offer, extraWorks))) TotalLine(totals, VatLabel(percent), rateVat, bold: false);
                    TotalLine(totals, "Att betala", total, bold: true);
                });
                column.Item().Column(terms =>
                {
                    terms.Item().Text(ValidUntilText(date, offer.ValidDays));
                    terms.Item().Text(PaymentText(offer.PaymentDays));
                });
            });
            page.Footer().AlignCenter().Text(text =>
            {
                text.DefaultTextStyle(style => style.FontColor(Muted).FontSize(8));
                text.Span("M29 Kreateam · Sida ");
                text.CurrentPageNumber();
                text.Span(" av ");
                text.TotalPages();
            });
        })).GeneratePdf();
    }

    private static IEnumerable<string> CustomerLines(CustomerDto customer)
    {
        if (customer.ContactPerson is { } contact) yield return $"Att: {contact}";
        if (customer.Address is { } address) yield return address;
        if (customer.OrgNo is { } orgNo) yield return $"Org.nr {orgNo}";
    }

    private static void RowsTable(TableDescriptor table, OfferDto offer)
    {
        table.ColumnsDefinition(columns =>
        {
            columns.RelativeColumn(5);
            columns.RelativeColumn(1.3f);
            columns.RelativeColumn(1);
            columns.RelativeColumn(2);
            columns.RelativeColumn(2);
        });
        table.Header(header =>
        {
            HeaderCell(header.Cell()).Text("Beskrivning");
            HeaderCell(header.Cell()).AlignRight().Text("Antal");
            HeaderCell(header.Cell()).PaddingLeft(8).Text("Enhet");
            HeaderCell(header.Cell()).AlignRight().Text("Á-pris");
            HeaderCell(header.Cell()).AlignRight().Text("Belopp");
        });
        foreach (var row in offer.Rows)
        {
            BodyCell(table.Cell()).Text(row.Description);
            BodyCell(table.Cell()).AlignRight().Text(row.Quantity.ToString("#,0.##", OfferMath.SwedishNumbers));
            BodyCell(table.Cell()).PaddingLeft(8).Text(row.Kind == OfferRowKind.Labour ? "tim" : "st");
            BodyCell(table.Cell()).AlignRight().Text(OfferMath.Sek(row.UnitPrice));
            BodyCell(table.Cell()).AlignRight().Text(OfferMath.Sek(row.Amount));
        }
    }

    private static void ExtraWorkTable(TableDescriptor table, IReadOnlyList<ExtraWorkDto> extraWorks)
    {
        table.ColumnsDefinition(columns =>
        {
            columns.RelativeColumn(6.3f);
            columns.RelativeColumn(1.3f);
            columns.RelativeColumn(2);
        });
        table.Header(header =>
        {
            HeaderCell(header.Cell()).Text("Beskrivning");
            HeaderCell(header.Cell()).AlignRight().Text("Timmar");
            HeaderCell(header.Cell()).AlignRight().Text("Belopp");
        });
        foreach (var extra in extraWorks)
        {
            BodyCell(table.Cell()).Text(extra.Description);
            BodyCell(table.Cell()).AlignRight().Text(extra.Hours.ToString("#,0.##", OfferMath.SwedishNumbers));
            BodyCell(table.Cell()).AlignRight().Text(OfferMath.Sek(extra.Amount));
        }
    }

    private static IContainer HeaderCell(IContainer cell) =>
        cell.BorderBottom(1).BorderColor(Colors.Grey.Darken1).PaddingVertical(4).DefaultTextStyle(style => style.SemiBold());

    private static IContainer BodyCell(IContainer cell) =>
        cell.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(4);

    private static void TotalLine(ColumnDescriptor column, string label, decimal amount, bool bold) =>
        column.Item().PaddingVertical(2).Row(row =>
        {
            var text = row.RelativeItem().Text(label);
            var value = row.RelativeItem().AlignRight().Text(OfferMath.Sek(amount));
            if (!bold) return;
            text.SemiBold();
            value.SemiBold();
        });

    private static byte[] ReadLogo()
    {
        using var stream = typeof(OfferPdf).Assembly.GetManifestResourceStream("M29.Api.Offers.logo.png")
            ?? throw new InvalidOperationException("Offer logo resource not found.");
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}
