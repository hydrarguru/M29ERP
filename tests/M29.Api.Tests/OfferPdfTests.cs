using System.Text;
using M29.Api.Offers;
using M29.Contracts;

namespace M29.Api.Tests;

public class OfferPdfTests
{
    private static readonly JobDto Job = new(1, "1042-2611-01", 1, "Åkerö Bygg AB", "Mässmonter Älvsjö", null, null, null, null, null, 1, 0, 1);
    private static readonly CustomerDto Customer = new(1, 1042, "Åkerö Bygg AB", "556677-8899", "Örjan Ås", null, null, null);

    private static OfferDto Offer(int rowCount)
    {
        var rows = Enumerable.Range(1, rowCount).Select(i => i % 2 == 0
            ? new OfferRowDto(OfferRowKind.Labour, $"Montering dag {i}", 8m, null, null, 650m, 5200m)
            : new OfferRowDto(OfferRowKind.Material, $"Skivor, målade ä/ö {i}", 3m, null, null, 114.99m, 344.97m)).ToList();
        var (subtotal, vat, total) = OfferMath.Totals(rows.Select(r => (r.Amount, r.VatPercent)));
        return new OfferDto(7, 1, 2, OfferStatus.Sent, "Pris enligt ritning från 2026-11-20.", DateTime.UtcNow, null, rows, subtotal, vat, total, 3);
    }

    private static string Header(byte[] pdf) => Encoding.ASCII.GetString(pdf, 0, Math.Min(4, pdf.Length));

    [Fact]
    public void Render_returns_pdf_bytes() =>
        Assert.Equal("%PDF", Header(OfferPdf.Render(Offer(3), Job, Customer, new DateOnly(2026, 11, 25))));

    [Fact]
    public void Long_offer_spans_pages() =>
        Assert.Equal("%PDF", Header(OfferPdf.Render(Offer(120), Job, Customer, new DateOnly(2026, 11, 25))));

    [Fact]
    public void Valid_until_adds_the_validity_days_to_the_offer_date() =>
        Assert.Equal("Giltig t.o.m. 2026-12-25", OfferPdf.ValidUntilText(new DateOnly(2026, 11, 25), 30));

    [Fact]
    public void Payment_terms_state_net_days() =>
        Assert.Equal("Betalningsvillkor: 20 dagar netto", OfferPdf.PaymentText(20));

    [Fact]
    public void Company_lines_skip_empty_values_and_split_the_address()
    {
        var company = new CompanyInfo("M29 Kreateam AB", "Verkstadsgatan 1\n123 45 Ort", "556000-0000", null, " ");

        Assert.Equal(["M29 Kreateam AB", "Verkstadsgatan 1", "123 45 Ort", "Org.nr 556000-0000"], OfferPdf.CompanyLines(company));
    }

    [Fact]
    public void Pdf_renders_with_an_uploaded_logo() =>
        Assert.Equal("%PDF", Header(OfferPdf.Render(Offer(1), Job, Customer, new DateOnly(2026, 11, 25),
            new CompanyInfo(null, null, null, null, null, Convert.FromHexString("89504e470d0a1a0a0000000d4948445200000001000000010802000000907753de0000000c49444154789c63f8cfc0000003010100c9fe92ef0000000049454e44ae426082")))));

    [Fact]
    public void Company_address_accepts_a_literal_backslash_n_from_an_env_file() =>
        Assert.Equal(["Gatan 1", "123 45 Ort"], OfferPdf.CompanyLines(new CompanyInfo(null, "Gatan 1\\n123 45 Ort", null, null, null)));

    [Fact]
    public void Render_with_company_details_returns_pdf_bytes() =>
        Assert.Equal("%PDF", Header(OfferPdf.Render(Offer(3), Job, Customer, new DateOnly(2026, 11, 25), new CompanyInfo("M29 Kreateam AB", "Gatan 1\n123 45 Ort", null, "08-123 45", "info@m29.se"))));

    [Fact]
    public void Company_info_comes_from_the_settings() =>
        Assert.Equal(new CompanyInfo("M29 Kreateam AB", "Gatan 1", null, null, null),
            CompanyInfo.From(SettingsDto.Defaults with { CompanyName = "M29 Kreateam AB", CompanyAddress = "Gatan 1" }));

    private static ExtraWorkDto Extra(string description, decimal hours, decimal amount) =>
        new(1, 1, description, hours, amount, ExtraWorkStatus.Approved, 1, "Ada", DateTime.UtcNow, 1);

    [Fact]
    public void Totals_include_approved_extra_work_before_vat()
    {
        var offer = Offer(3);
        var (subtotal, vat, total) = OfferPdf.Totals(offer, [Extra("Extra vägg", 4m, 1000m)]);

        Assert.Equal((offer.Subtotal + 1000m, OfferMath.Round((offer.Subtotal + 1000m) * 0.25m)), (subtotal, vat));
        Assert.Equal(subtotal + vat, total);
    }

    [Theory]
    [InlineData(OfferStatus.Approved, 1)]
    [InlineData(OfferStatus.Draft, 0)]
    [InlineData(OfferStatus.Sent, 0)]
    [InlineData(OfferStatus.Rejected, 0)]
    public void Extra_work_is_only_shown_on_the_approved_offer(string status, int expected) =>
        Assert.Equal(expected, OfferPdf.ExtraWorksOn(Offer(3) with { Status = status }, [Extra("Extra vägg", 4m, 1000m)]).Count);

    [Fact]
    public void Totals_without_extra_work_equal_the_offer_totals()
    {
        var offer = Offer(3);

        Assert.Equal((offer.Subtotal, offer.Vat, offer.Total), OfferPdf.Totals(offer, []));
    }

    [Fact]
    public void Render_with_extra_work_returns_pdf_bytes() =>
        Assert.Equal("%PDF", Header(OfferPdf.Render(Offer(3), Job, Customer, new DateOnly(2026, 11, 25), null, [Extra("Extra vägg åäö", 4m, 1000m)])));

    [Theory]
    [InlineData(25, "Moms 25 %")]
    [InlineData(12, "Moms 12 %")]
    [InlineData(6.5, "Moms 6,5 %")]
    [InlineData(0, "Moms 0 %")]
    public void Vat_label_shows_the_percent(double percent, string expected) =>
        Assert.Equal(expected, OfferPdf.VatLabel((decimal)percent));
}
