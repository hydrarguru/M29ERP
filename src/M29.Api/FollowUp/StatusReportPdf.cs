using M29.Api.Offers;
using M29.Contracts;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace M29.Api.FollowUp;

public record ReportEntry(DateOnly Date, string AuthorName, string Text, IReadOnlyList<byte[]?> Images);

public static class StatusReportPdf
{
    private const string Muted = "#667085";
    private const string BrokenImage = "(Bilden kunde inte visas)";

    static StatusReportPdf() => QuestPDF.Settings.License = LicenseType.Community;

    public static IReadOnlyList<StatusEntryDto>? Choose(IReadOnlyList<StatusEntryDto> jobEntries, IReadOnlyList<int> ids)
    {
        var wanted = ids.Distinct().ToList();
        if (wanted.Count == 0 || wanted.Any(id => jobEntries.All(e => e.Id != id))) return null;
        return jobEntries.Where(e => wanted.Contains(e.Id)).OrderBy(e => e.Date).ThenBy(e => e.Id).ToList();
    }

    public static byte[] Render(JobDto job, CustomerDto customer, IReadOnlyList<ReportEntry> entries, DateOnly date) =>
        Document.Create(document => document.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(2, Unit.Centimetre);
            page.DefaultTextStyle(style => style.FontSize(10));
            page.Header().PaddingBottom(20).Row(row =>
            {
                row.ConstantItem(120).Height(60).AlignLeft().Image(OfferPdf.Logo).FitArea();
                row.RelativeItem().AlignRight().Column(column =>
                {
                    column.Item().AlignRight().Text("Lägesrapport").FontSize(20).SemiBold();
                    column.Item().AlignRight().Text(job.Number);
                    column.Item().AlignRight().Text(date.ToString("yyyy-MM-dd")).FontColor(Muted);
                });
            });
            page.Content().Column(column =>
            {
                column.Spacing(12);
                column.Item().Text(customer.Name).SemiBold();
                column.Item().Text(job.Title).FontSize(13).SemiBold();
                foreach (var entry in entries) column.Item().Element(container => EntryBlock(container, entry));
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

    private static void EntryBlock(IContainer container, ReportEntry entry) =>
        container.BorderTop(0.5f).BorderColor(Colors.Grey.Lighten1).PaddingTop(8).Column(block =>
        {
            block.Spacing(6);
            block.Item().Text($"{entry.Date:yyyy-MM-dd} · {entry.AuthorName}").SemiBold();
            block.Item().Text(entry.Text);
            foreach (var bytes in entry.Images)
            {
                if (Decode(bytes) is { } image) block.Item().MaxHeight(280).Image(image).FitArea();
                else block.Item().Text(BrokenImage).FontColor(Muted);
            }
        });

    private static Image? Decode(byte[]? bytes)
    {
        if (bytes is null) return null;
        try
        {
            return Image.FromBinaryData(bytes);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
