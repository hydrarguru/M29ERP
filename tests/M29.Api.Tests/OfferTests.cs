using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using M29.Api.Files;
using M29.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace M29.Api.Tests;

public class OfferTests(ApiFixture fixture) : ApiTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly SaveOfferRowRequest Wood = new(OfferRowKind.Material, "Virke", 2m, 123.45m, 20m);
    private static readonly SaveOfferRowRequest Work = new(OfferRowKind.Labour, "Montering", 8m, 650m, 0m);

    private async Task<JobDto> CreateJobAsync(HttpClient admin)
    {
        var customer = await (await admin.PostAsJsonAsync("/api/customers", CustomerTests.Customer(), Ct)).Content.ReadFromJsonAsync<CustomerDto>(Ct);
        var response = await admin.PostAsJsonAsync("/api/jobs", new SaveJobRequest(customer!.Id, "Mässmonter", null, null, null, null, null), Ct);
        return (await response.Content.ReadFromJsonAsync<JobDto>(Ct))!;
    }

    private static async Task<OfferDto> CreateOfferAsync(HttpClient admin, int jobId, int? copyFrom = null)
    {
        var response = await admin.PostAsJsonAsync($"/api/jobs/{jobId}/offers", new CreateOfferRequest(copyFrom), Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OfferDto>(Ct))!;
    }

    private static Task<HttpResponseMessage> UpdateAsync(HttpClient admin, OfferDto offer, params SaveOfferRowRequest[] rows) =>
        admin.PutAsJsonAsync($"/api/offers/{offer.Id}", new UpdateOfferRequest("Pris enligt ritning", rows, offer.Version), Ct);

    private async Task<(HttpClient Admin, JobDto Job, OfferDto Offer)> OfferWithRowsAsync()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        var offer = await CreateOfferAsync(admin, job.Id);
        var response = await UpdateAsync(admin, offer, Wood, Work);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (admin, job, (await response.Content.ReadFromJsonAsync<OfferDto>(Ct))!);
    }

    private static async Task<OfferDto> SetStatusAsync(HttpClient admin, OfferDto offer, string status)
    {
        var response = await PostStatusAsync(admin, offer, status);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OfferDto>(Ct))!;
    }

    private static Task<HttpResponseMessage> PostStatusAsync(HttpClient client, OfferDto offer, string status) =>
        client.PostAsJsonAsync($"/api/offers/{offer.Id}/status", new SetOfferStatusRequest(status, offer.Version), Ct);

    [Fact]
    public async Task First_offer_is_draft_version_1_and_next_is_2()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);

        var first = await CreateOfferAsync(admin, job.Id);
        var second = await CreateOfferAsync(admin, job.Id);

        Assert.Equal((1, OfferStatus.Draft), (first.VersionNo, first.Status));
        Assert.Equal((2, OfferStatus.Draft), (second.VersionNo, second.Status));
        Assert.Empty(second.Rows);
    }

    [Fact]
    public async Task Copy_creates_next_version_with_same_rows()
    {
        var (admin, job, offer) = await OfferWithRowsAsync();

        var copy = await CreateOfferAsync(admin, job.Id, offer.Id);

        Assert.Equal(2, copy.VersionNo);
        Assert.Equal(offer.Note, copy.Note);
        Assert.Equal(offer.Rows, copy.Rows);
    }

    [Fact]
    public async Task Copy_from_other_job_returns_400()
    {
        var (admin, _, offer) = await OfferWithRowsAsync();
        var otherJob = await CreateJobAsync(admin);

        var response = await admin.PostAsJsonAsync($"/api/jobs/{otherJob.Id}/offers", new CreateOfferRequest(offer.Id), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Admin_sees_purchase_price_and_markup()
    {
        var (admin, _, created) = await OfferWithRowsAsync();

        var offer = await admin.GetFromJsonAsync<OfferDto>($"/api/offers/{created.Id}", Ct);

        var wood = offer!.Rows[0];
        Assert.Equal((123.45m, 20m, 148.14m, 296.28m), (wood.PurchasePrice, wood.MarkupPercent, wood.UnitPrice, wood.Amount));
        Assert.Equal((5496.28m, 1374.07m, 6870.35m), (offer.Subtotal, offer.Vat, offer.Total));
    }

    [Fact]
    public async Task Employee_never_receives_purchase_price_or_markup()
    {
        var (_, job, offer) = await OfferWithRowsAsync();
        var employee = await Fixture.LoginAsEmployeeAsync();

        foreach (var path in new[] { $"/api/jobs/{job.Id}/offers", $"/api/offers/{offer.Id}" })
        {
            var json = await employee.GetStringAsync(path, Ct);
            Assert.DoesNotContain("123.45", json);
            using var document = JsonDocument.Parse(json);
            var offers = document.RootElement.ValueKind == JsonValueKind.Array ? document.RootElement.EnumerateArray().ToList() : [document.RootElement];
            var rows = offers.SelectMany(o => o.GetProperty("rows").EnumerateArray()).ToList();
            Assert.Equal(2, rows.Count);
            Assert.All(rows, row =>
            {
                Assert.Equal(JsonValueKind.Null, row.GetProperty("purchasePrice").ValueKind);
                Assert.Equal(JsonValueKind.Null, row.GetProperty("markupPercent").ValueKind);
            });
            Assert.All(offers, o => Assert.Equal(6870.35m, o.GetProperty("total").GetDecimal()));
        }
    }

    [Fact]
    public async Task Employee_cannot_create_update_or_delete_offer()
    {
        var (_, job, offer) = await OfferWithRowsAsync();
        var employee = await Fixture.LoginAsEmployeeAsync();

        var create = await employee.PostAsJsonAsync($"/api/jobs/{job.Id}/offers", new CreateOfferRequest(null), Ct);
        var update = await UpdateAsync(employee, offer, Work);
        var delete = await employee.DeleteAsync($"/api/offers/{offer.Id}?version={offer.Version}", Ct);

        Assert.All([create, update, delete], r => Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode));
    }

    [Fact]
    public async Task Update_replaces_rows_in_order()
    {
        var (admin, _, offer) = await OfferWithRowsAsync();

        var response = await UpdateAsync(admin, offer, Work, Wood with { Description = "Skivor" });

        var updated = await response.Content.ReadFromJsonAsync<OfferDto>(Ct);
        Assert.Equal(["Montering", "Skivor"], updated!.Rows.Select(r => r.Description));
        Assert.Equal(offer.Version + 1, updated.Version);
    }

    [Fact]
    public async Task Update_with_stale_version_returns_409()
    {
        var (admin, _, offer) = await OfferWithRowsAsync();

        var response = await UpdateAsync(admin, offer with { Version = offer.Version - 1 }, Work);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Update_of_sent_offer_returns_409()
    {
        var (admin, _, offer) = await OfferWithRowsAsync();
        var sent = await SetStatusAsync(admin, offer, OfferStatus.Sent);

        var response = await UpdateAsync(admin, sent, Work);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    public static TheoryData<string> InvalidCases =>
    [
        "unknown-kind", "empty-description", "long-description", "zero-quantity", "negative-quantity", "negative-price",
        "negative-markup", "huge-markup", "three-decimals", "huge-quantity", "huge-amount", "too-many-rows", "long-note",
    ];

    [Theory]
    [MemberData(nameof(InvalidCases))]
    public async Task Invalid_rows_return_400(string invalidCase)
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var offer = await CreateOfferAsync(admin, (await CreateJobAsync(admin)).Id);
        var note = invalidCase == "long-note" ? new string('a', 10_001) : null;
        SaveOfferRowRequest[] rows = invalidCase switch
        {
            "unknown-kind" => [Wood with { Kind = "Wood" }],
            "empty-description" => [Wood with { Description = " " }],
            "long-description" => [Wood with { Description = new string('a', 501) }],
            "zero-quantity" => [Wood with { Quantity = 0m }],
            "negative-quantity" => [Wood with { Quantity = -1m }],
            "negative-price" => [Wood with { Price = -1m }],
            "negative-markup" => [Wood with { MarkupPercent = -1m }],
            "huge-markup" => [Wood with { MarkupPercent = 1001m }],
            "three-decimals" => [Wood with { Quantity = 1.005m }],
            "huge-quantity" => [Wood with { Quantity = 10_000_000m }],
            "huge-amount" => [Wood with { Quantity = 9_999_999.99m, Price = 9_999_999.99m }],
            "too-many-rows" => [.. Enumerable.Repeat(Work, 201)],
            _ => [Work],
        };

        var response = await admin.PutAsJsonAsync($"/api/offers/{offer.Id}", new UpdateOfferRequest(note, rows, offer.Version), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Swedish_characters_in_description_round_trip()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var offer = await CreateOfferAsync(admin, (await CreateJobAsync(admin)).Id);

        var response = await UpdateAsync(admin, offer, Work with { Description = "Målning av fönsterbågar, ä/ö" });

        var read = await admin.GetFromJsonAsync<OfferDto>($"/api/offers/{offer.Id}", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Målning av fönsterbågar, ä/ö", read!.Rows[0].Description);
    }

    [Fact]
    public async Task Delete_draft_removes_it_and_delete_sent_returns_409()
    {
        var (admin, job, draft) = await OfferWithRowsAsync();
        var sent = await CreateOfferAsync(admin, job.Id);
        await Fixture.ExecuteAsync($"UPDATE offers SET status = 'Sent' WHERE id = {sent.Id}");

        var deleteDraft = await admin.DeleteAsync($"/api/offers/{draft.Id}?version={draft.Version}", Ct);
        var deleteSent = await admin.DeleteAsync($"/api/offers/{sent.Id}?version=2", Ct);

        Assert.Equal(HttpStatusCode.NoContent, deleteDraft.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, deleteSent.StatusCode);
        Assert.Equal([sent.Id], (await admin.GetFromJsonAsync<List<OfferDto>>($"/api/jobs/{job.Id}/offers", Ct))!.Select(o => o.Id));
    }

    [Fact]
    public async Task Delete_with_stale_version_returns_409_and_keeps_offer()
    {
        var (admin, job, offer) = await OfferWithRowsAsync();

        var response = await admin.DeleteAsync($"/api/offers/{offer.Id}?version={offer.Version - 1}", Ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Single((await admin.GetFromJsonAsync<List<OfferDto>>($"/api/jobs/{job.Id}/offers", Ct))!);
    }

    [Fact]
    public async Task Unknown_job_or_offer_returns_404()
    {
        var admin = await Fixture.LoginAsAdminAsync();

        var responses = new[]
        {
            await admin.GetAsync("/api/jobs/999999/offers", Ct),
            await admin.GetAsync("/api/offers/999999", Ct),
            await admin.PostAsJsonAsync("/api/jobs/999999/offers", new CreateOfferRequest(null), Ct),
            await admin.PutAsJsonAsync("/api/offers/999999", new UpdateOfferRequest(null, [], 1), Ct),
            await admin.DeleteAsync("/api/offers/999999?version=1", Ct),
        };

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.NotFound, r.StatusCode));
    }

    [Fact]
    public async Task Sending_sets_sent_at_once()
    {
        var (admin, _, offer) = await OfferWithRowsAsync();
        var firstSent = Fixture.Time.Now;

        var sent = await SetStatusAsync(admin, offer, OfferStatus.Sent);
        Fixture.Time.Advance(TimeSpan.FromHours(1));
        var draft = await SetStatusAsync(admin, sent, OfferStatus.Draft);
        var resent = await SetStatusAsync(admin, draft, OfferStatus.Sent);

        Assert.Null(offer.SentAt);
        Assert.Equal(firstSent.UtcDateTime, sent.SentAt);
        Assert.Equal(firstSent.UtcDateTime, resent.SentAt);
    }

    [Fact]
    public async Task Second_approved_offer_on_same_job_returns_409()
    {
        var (admin, job, first) = await OfferWithRowsAsync();
        var second = await CreateOfferAsync(admin, job.Id);
        await SetStatusAsync(admin, first, OfferStatus.Approved);

        var response = await PostStatusAsync(admin, second, OfferStatus.Approved);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Approved_offers_on_different_jobs_are_allowed()
    {
        var (admin, _, first) = await OfferWithRowsAsync();
        var other = await CreateOfferAsync(admin, (await CreateJobAsync(admin)).Id);

        await SetStatusAsync(admin, first, OfferStatus.Approved);
        var approved = await SetStatusAsync(admin, other, OfferStatus.Approved);

        Assert.Equal(OfferStatus.Approved, approved.Status);
    }

    [Fact]
    public async Task Concurrent_approvals_allow_only_one()
    {
        var (admin, job, first) = await OfferWithRowsAsync();
        var second = await CreateOfferAsync(admin, job.Id);

        var responses = await Task.WhenAll(PostStatusAsync(admin, first, OfferStatus.Approved), PostStatusAsync(admin, second, OfferStatus.Approved));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], responses.Select(r => r.StatusCode).Order());
    }

    [Fact]
    public async Task Rejecting_approved_offer_frees_approval()
    {
        var (admin, job, first) = await OfferWithRowsAsync();
        var second = await CreateOfferAsync(admin, job.Id);
        var approved = await SetStatusAsync(admin, first, OfferStatus.Approved);
        await SetStatusAsync(admin, approved, OfferStatus.Rejected);

        var now = await SetStatusAsync(admin, second, OfferStatus.Approved);

        Assert.Equal(OfferStatus.Approved, now.Status);
    }

    [Fact]
    public async Task Status_with_stale_version_returns_409()
    {
        var (admin, _, offer) = await OfferWithRowsAsync();

        var response = await PostStatusAsync(admin, offer with { Version = offer.Version - 1 }, OfferStatus.Sent);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Unknown_status_returns_400()
    {
        var (admin, _, offer) = await OfferWithRowsAsync();

        var response = await PostStatusAsync(admin, offer, "Maybe");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Employee_cannot_change_status()
    {
        var (_, _, offer) = await OfferWithRowsAsync();
        var employee = await Fixture.LoginAsEmployeeAsync();

        var response = await PostStatusAsync(employee, offer, OfferStatus.Sent);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Pdf_with_approved_and_proposed_extra_work_renders()
    {
        var (admin, job, offer) = await OfferWithRowsAsync();
        var approved = await ExtraWorkTests.AddAsync(admin, job.Id);
        await ExtraWorkTests.SetStatusAsync(admin, approved, ExtraWorkStatus.Approved);
        await ExtraWorkTests.AddAsync(admin, job.Id);

        var response = await admin.GetAsync($"/api/offers/{offer.Id}/pdf", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("%PDF"u8.ToArray(), (await response.Content.ReadAsByteArrayAsync(Ct))[..4]);
    }

    [Fact]
    public async Task Row_keeps_its_supplier_quote_link_and_employee_does_not_see_it()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        var quote = await SupplierQuoteTests.AddAsync(admin, job.Id);
        var offer = await CreateOfferAsync(admin, job.Id);

        var saved = await (await UpdateAsync(admin, offer, Wood with { SupplierQuoteId = quote.Id }, Work)).Content.ReadFromJsonAsync<OfferDto>(Ct);
        var employee = await Fixture.LoginAsEmployeeAsync();
        var seenByEmployee = await employee.GetFromJsonAsync<OfferDto>($"/api/offers/{offer.Id}", Ct);

        Assert.Equal([quote.Id, null], saved!.Rows.Select(r => r.SupplierQuoteId));
        Assert.All(seenByEmployee!.Rows, r => Assert.Null(r.SupplierQuoteId));
    }

    [Fact]
    public async Task Supplier_quote_from_another_job_or_on_a_labour_row_returns_400()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        var other = await CreateJobAsync(admin);
        var foreign = await SupplierQuoteTests.AddAsync(admin, other.Id);
        var own = await SupplierQuoteTests.AddAsync(admin, job.Id);
        var offer = await CreateOfferAsync(admin, job.Id);

        var wrongJob = await UpdateAsync(admin, offer, Wood with { SupplierQuoteId = foreign.Id });
        var unknown = await UpdateAsync(admin, offer, Wood with { SupplierQuoteId = 999_999 });
        var labour = await UpdateAsync(admin, offer, Work with { SupplierQuoteId = own.Id });

        Assert.All(new[] { wrongJob, unknown, labour }, r => Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode));
    }

    [Fact]
    public async Task Copying_an_offer_keeps_the_links_and_deleting_the_quote_unlinks_the_row()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        var quote = await SupplierQuoteTests.AddAsync(admin, job.Id);
        var offer = await CreateOfferAsync(admin, job.Id);
        await UpdateAsync(admin, offer, Wood with { SupplierQuoteId = quote.Id });

        var copy = await CreateOfferAsync(admin, job.Id, offer.Id);
        var deleted = await admin.DeleteAsync($"/api/supplier-quotes/{quote.Id}?version={quote.Version}", Ct);
        var afterDelete = await admin.GetFromJsonAsync<OfferDto>($"/api/offers/{copy.Id}", Ct);

        Assert.Equal(quote.Id, Assert.Single(copy.Rows).SupplierQuoteId);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Null(Assert.Single(afterDelete!.Rows).SupplierQuoteId);
    }

    [Fact]
    public async Task Only_approved_extra_work_goes_on_the_pdf()
    {
        var (admin, job, _) = await OfferWithRowsAsync();
        var approved = await ExtraWorkTests.SetStatusAsync(admin, await ExtraWorkTests.AddAsync(admin, job.Id), ExtraWorkStatus.Approved);
        await ExtraWorkTests.SetStatusAsync(admin, await ExtraWorkTests.AddAsync(admin, job.Id), ExtraWorkStatus.Declined);
        await ExtraWorkTests.AddAsync(admin, job.Id);
        await using var connection = new MySqlConnector.MySqlConnection(Fixture.ConnectionString);

        var onPdf = await M29.Api.FollowUp.ExtraWorkEndpoints.ApprovedAsync(connection, job.Id);

        Assert.Equal([approved.Id], onPdf.Select(e => e.Id));
    }

    [Fact]
    public async Task Employee_can_download_pdf()
    {
        var (_, job, offer) = await OfferWithRowsAsync();
        var employee = await Fixture.LoginAsEmployeeAsync();

        var response = await employee.GetAsync($"/api/offers/{offer.Id}/pdf", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains(job.Number, response.Content.Headers.ContentDisposition?.FileNameStar ?? response.Content.Headers.ContentDisposition?.FileName);
        Assert.Equal("%PDF"u8.ToArray(), (await response.Content.ReadAsByteArrayAsync(Ct))[..4]);
    }

    [Fact]
    public async Task Pdf_of_unknown_offer_returns_404()
    {
        var employee = await Fixture.LoginAsEmployeeAsync();

        var response = await employee.GetAsync("/api/offers/999999/pdf", Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Concurrent_approvals_of_many_offers_allow_only_one_and_never_fail()
    {
        var (admin, job, first) = await OfferWithRowsAsync();
        var offers = new List<OfferDto> { first };
        for (var i = 0; i < 5; i++) offers.Add(await CreateOfferAsync(admin, job.Id));

        var responses = await Task.WhenAll(offers.Select(o => PostStatusAsync(admin, o, OfferStatus.Approved)));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(5, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
    }

    private async Task<(int Id, int Position)> JobPlacementAsync(HttpClient client, int jobId)
    {
        var job = (await client.GetFromJsonAsync<JobDto>($"/api/jobs/{jobId}", Ct))!;
        return (job.ColumnId, job.Position);
    }

    private async Task<ColumnDto> ColumnAsync(HttpClient client, string name) =>
        (await client.GetFromJsonAsync<List<ColumnDto>>("/api/columns", Ct))!.Single(c => c.Name == name);

    [Fact]
    public async Task Approving_moves_job_to_the_approved_column_below_existing_cards()
    {
        var (admin, job, offer) = await OfferWithRowsAsync();
        var approved = await ColumnAsync(admin, "Godkänd");
        var other = await CreateJobAsync(admin);
        await admin.PostAsJsonAsync($"/api/jobs/{other.Id}/move", new MoveJobRequest(approved.Id, 0, other.Version), Ct);

        await SetStatusAsync(admin, offer, OfferStatus.Approved);

        Assert.Equal((approved.Id, 1), await JobPlacementAsync(admin, job.Id));
    }

    [Fact]
    public async Task Approving_bumps_the_job_version_so_a_stale_board_move_conflicts()
    {
        var (admin, job, offer) = await OfferWithRowsAsync();
        var production = await ColumnAsync(admin, "Produktion");

        await SetStatusAsync(admin, offer, OfferStatus.Approved);

        var stale = await admin.PostAsJsonAsync($"/api/jobs/{job.Id}/move", new MoveJobRequest(production.Id, 0, job.Version), Ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
    }

    [Fact]
    public async Task Approving_leaves_a_job_that_is_already_past_the_approved_column()
    {
        var (admin, job, offer) = await OfferWithRowsAsync();
        var production = await ColumnAsync(admin, "Produktion");
        await admin.PostAsJsonAsync($"/api/jobs/{job.Id}/move", new MoveJobRequest(production.Id, 0, job.Version), Ct);

        await SetStatusAsync(admin, offer, OfferStatus.Approved);

        Assert.Equal((production.Id, 0), await JobPlacementAsync(admin, job.Id));
    }

    [Fact]
    public async Task Approving_without_a_flagged_column_leaves_the_job()
    {
        var (admin, job, offer) = await OfferWithRowsAsync();
        var before = await JobPlacementAsync(admin, job.Id);
        await Fixture.ExecuteAsync("UPDATE board_columns SET is_approved = FALSE");

        await SetStatusAsync(admin, offer, OfferStatus.Approved);

        Assert.Equal(before, await JobPlacementAsync(admin, job.Id));
    }

    [Fact]
    public async Task Sending_an_offer_does_not_move_the_job()
    {
        var (admin, job, offer) = await OfferWithRowsAsync();
        var before = await JobPlacementAsync(admin, job.Id);

        await SetStatusAsync(admin, offer, OfferStatus.Sent);

        Assert.Equal(before, await JobPlacementAsync(admin, job.Id));
    }

    [Fact]
    public async Task New_offer_has_the_default_terms_when_nothing_is_saved()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);

        var offer = await CreateOfferAsync(admin, job.Id);

        Assert.Equal((30, 30), (offer.ValidDays, offer.PaymentDays));
    }

    [Fact]
    public async Task Update_saves_terms_and_a_copy_keeps_them()
    {
        var (admin, job, offer) = await OfferWithRowsAsync();
        var update = await admin.PutAsJsonAsync($"/api/offers/{offer.Id}", new UpdateOfferRequest("x", [Wood], offer.Version, 14, 10), Ct);
        var saved = (await update.Content.ReadFromJsonAsync<OfferDto>(Ct))!;

        var copy = await CreateOfferAsync(admin, job.Id, saved.Id);

        Assert.Equal((14, 10), (saved.ValidDays, saved.PaymentDays));
        Assert.Equal((14, 10), (copy.ValidDays, copy.PaymentDays));
    }

    [Theory]
    [InlineData(0, 30)]
    [InlineData(366, 30)]
    [InlineData(30, 0)]
    [InlineData(30, 366)]
    public async Task Update_rejects_terms_out_of_range(int validDays, int paymentDays)
    {
        var (admin, _, offer) = await OfferWithRowsAsync();

        var response = await admin.PutAsJsonAsync($"/api/offers/{offer.Id}", new UpdateOfferRequest("x", [Wood], offer.Version, validDays, paymentDays), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static async Task<List<FileDto>> OfferFilesAsync(HttpClient client, int jobId) =>
        (await client.GetFromJsonAsync<List<FileDto>>($"/api/jobs/{jobId}/files/offers", Ct))!;

    [Fact]
    public async Task Sending_an_offer_stores_the_pdf_in_the_job_offers_folder()
    {
        var (admin, job, offer) = await OfferWithRowsAsync();

        await SetStatusAsync(admin, offer, OfferStatus.Sent);

        var file = Assert.Single(await OfferFilesAsync(admin, job.Id));
        Assert.Equal($"Offert {job.Number} v1.pdf", file.Name);
        Assert.True(file.Size > 0);
    }

    [Fact]
    public async Task Sending_the_same_offer_again_keeps_the_first_pdf_and_adds_a_numbered_copy()
    {
        var (admin, job, offer) = await OfferWithRowsAsync();
        var sent = await SetStatusAsync(admin, offer, OfferStatus.Sent);
        var draft = await SetStatusAsync(admin, sent, OfferStatus.Draft);

        await SetStatusAsync(admin, draft, OfferStatus.Sent);

        Assert.Equal([$"Offert {job.Number} v1 (2).pdf", $"Offert {job.Number} v1.pdf"], (await OfferFilesAsync(admin, job.Id)).Select(f => f.Name).Order());
    }

    [Fact]
    public async Task Approving_or_rejecting_does_not_store_a_pdf()
    {
        var (admin, job, offer) = await OfferWithRowsAsync();

        await SetStatusAsync(admin, offer, OfferStatus.Approved);

        Assert.Empty(await OfferFilesAsync(admin, job.Id));
    }

    [Fact]
    public async Task Sending_still_succeeds_when_the_file_server_is_down()
    {
        var admin = await Fixture.LoginAsync(ApiFixture.AdminUsername, ApiFixture.AdminPassword, services =>
            services.Replace(ServiceDescriptor.Singleton<IFileStore>(new FailingFileStore())));
        var job = await CreateJobAsync(admin);
        var offer = await CreateOfferAsync(admin, job.Id);
        var rows = await (await UpdateAsync(admin, offer, Wood)).Content.ReadFromJsonAsync<OfferDto>(Ct);

        var sent = await SetStatusAsync(admin, rows!, OfferStatus.Sent);

        Assert.Equal(OfferStatus.Sent, sent.Status);
    }

    [Fact]
    public async Task New_offer_takes_terms_and_vat_from_the_settings()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        await admin.PutAsJsonAsync("/api/settings", SettingsDto.Defaults with { VatPercent = 12m, ValidDays = 20, PaymentDays = 15 }, Ct);
        var job = await CreateJobAsync(admin);

        var offer = await CreateOfferAsync(admin, job.Id);

        Assert.Equal((20, 15, 12m), (offer.ValidDays, offer.PaymentDays, offer.VatPercent));
    }

    [Fact]
    public async Task Changing_the_settings_later_does_not_change_existing_offers()
    {
        var (admin, _, offer) = await OfferWithRowsAsync();
        await admin.PutAsJsonAsync("/api/settings", SettingsDto.Defaults with { VatPercent = 6m }, Ct);

        var reread = await admin.GetFromJsonAsync<OfferDto>($"/api/offers/{offer.Id}", Ct);

        Assert.Equal(25m, reread!.VatPercent);
        Assert.Equal(OfferMath.Totals(reread.Rows.Select(r => (r.Amount, r.VatPercent))).Vat, reread.Vat);
    }

    [Fact]
    public async Task Offer_totals_tax_each_row_at_its_own_vat()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        var offer = await CreateOfferAsync(admin, job.Id);

        var saved = await (await UpdateAsync(admin, offer, Work with { VatPercent = 12m }, Work)).Content.ReadFromJsonAsync<OfferDto>(Ct);

        Assert.Equal([12m, 25m], saved!.Rows.Select(r => r.VatPercent));
        Assert.Equal((10400m, 1924m, 12324m), (saved.Subtotal, saved.Vat, saved.Total));
    }

    [Fact]
    public async Task Row_vat_is_kept_when_copying_an_offer()
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        var offer = await CreateOfferAsync(admin, job.Id);
        await UpdateAsync(admin, offer, Work with { VatPercent = 6m });

        var copy = await (await admin.PostAsJsonAsync($"/api/jobs/{job.Id}/offers", new CreateOfferRequest(offer.Id), Ct)).Content.ReadFromJsonAsync<OfferDto>(Ct);

        Assert.Equal(6m, Assert.Single(copy!.Rows).VatPercent);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(100.01)]
    [InlineData(12.345)]
    public async Task Row_vat_out_of_range_is_rejected(double vat)
    {
        var admin = await Fixture.LoginAsAdminAsync();
        var job = await CreateJobAsync(admin);
        var offer = await CreateOfferAsync(admin, job.Id);

        var response = await UpdateAsync(admin, offer, Work with { VatPercent = (decimal)vat });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_copy_keeps_the_vat_of_its_source()
    {
        var (admin, job, offer) = await OfferWithRowsAsync();
        await admin.PutAsJsonAsync("/api/settings", SettingsDto.Defaults with { VatPercent = 6m }, Ct);

        var copy = await CreateOfferAsync(admin, job.Id, offer.Id);

        Assert.Equal(25m, copy.VatPercent);
    }
}
