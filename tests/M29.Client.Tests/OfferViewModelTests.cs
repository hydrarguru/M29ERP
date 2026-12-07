using System.Net;
using M29.Client.Api;
using M29.Client.ViewModels;
using M29.Contracts;

namespace M29.Client.Tests;

public class OfferViewModelTests
{
    private static readonly JobDto Job = new(9, "1001-2611-01", 1, "Kund AB", "Mässmonter", null, null, null, null, null, 10, 0, 1);

    private static OfferDto Offer(int id, int versionNo, string status, params OfferRowDto[] rows) =>
        new(id, Job.Id, versionNo, status, null, DateTime.UtcNow, null, rows, 0, 0, 0, 4);

    private static readonly OfferRowDto AdminWood = new(OfferRowKind.Material, "Virke", 2m, 123.45m, 20m, 148.14m, 296.28m);
    private static readonly OfferRowDto EmployeeWood = AdminWood with { PurchasePrice = null, MarkupPercent = null };
    private static readonly OfferRowDto Work = new(OfferRowKind.Labour, "Montering", 8m, null, null, 650m, 5200m);

    private static async Task<OffersViewModel> Load(FakeApiClient api, bool isAdmin = true)
    {
        var vm = new OffersViewModel(api, Job, isAdmin, () => { });
        await vm.LoadAsync();
        return vm;
    }

    [Fact]
    public async Task Load_selects_latest_version()
    {
        var api = new FakeApiClient();
        api.Offers.AddRange([Offer(1, 1, OfferStatus.Rejected), Offer(2, 2, OfferStatus.Draft)]);

        var vm = await Load(api);

        Assert.Equal(2, vm.SelectedOffer?.Id);
        Assert.Equal(2, vm.Editor?.Offer.Id);
    }

    [Fact]
    public async Task Employee_sees_no_cost_and_cannot_edit()
    {
        var api = new FakeApiClient();
        api.Offers.Add(Offer(1, 1, OfferStatus.Draft, EmployeeWood, Work));

        var vm = await Load(api, isAdmin: false);

        Assert.False(vm.Editor!.ShowCost);
        Assert.False(vm.Editor.IsEditable);
        Assert.False(vm.NewOfferCommand.CanExecute(null));
        Assert.False(vm.Editor.SetStatusCommand.CanExecute(OfferStatus.Sent));
        Assert.Equal((148.14m, 296.28m), (vm.Editor.Rows[0].UnitPrice, vm.Editor.Rows[0].Amount));
        Assert.Equal(5496.28m, vm.Editor.Subtotal);
    }

    [Fact]
    public async Task Sent_offer_is_read_only_for_admin()
    {
        var api = new FakeApiClient();
        api.Offers.Add(Offer(1, 1, OfferStatus.Sent, AdminWood));

        var vm = await Load(api);

        Assert.False(vm.Editor!.IsEditable);
        Assert.False(vm.Editor.SaveCommand.CanExecute(null));
        Assert.True(vm.Editor.SetStatusCommand.CanExecute(OfferStatus.Approved));
    }

    [Fact]
    public async Task Totals_update_live_when_row_changes()
    {
        var api = new FakeApiClient();
        api.Offers.Add(Offer(1, 1, OfferStatus.Draft));
        var editor = (await Load(api)).Editor!;

        editor.AddMaterialRowCommand.Execute(null);
        var row = editor.Rows[0];
        row.Price = 99.99m;
        row.Quantity = 3m;
        row.MarkupPercent = 15m;

        Assert.Equal((344.97m, 86.24m, 431.21m), (editor.Subtotal, editor.Vat, editor.Total));
    }

    [Fact]
    public async Task Save_sends_rows_in_order_with_version()
    {
        var api = new FakeApiClient();
        api.Offers.Add(Offer(1, 1, OfferStatus.Draft, AdminWood, Work));
        var editor = (await Load(api)).Editor!;
        editor.RemoveRowCommand.Execute(editor.Rows[0]);
        editor.AddMaterialRowCommand.Execute(null);
        editor.Rows[1].Description = " Skruv ";
        editor.Rows[1].Price = 2m;

        await editor.SaveCommand.ExecuteAsync(null);

        var (id, request) = Assert.Single(api.Calls.OfType<(int, UpdateOfferRequest)>());
        Assert.Equal((1, 4), (id, request.Version));
        Assert.Equal(
            [new SaveOfferRowRequest(OfferRowKind.Labour, "Montering", 8m, 650m, 0m), new SaveOfferRowRequest(OfferRowKind.Material, "Skruv", 1m, 2m, 0m)],
            request.Rows);
    }

    [Fact]
    public async Task Conflict_reloads_and_shows_message()
    {
        var api = new FakeApiClient();
        api.Offers.Add(Offer(1, 1, OfferStatus.Draft, AdminWood));
        var vm = await Load(api);
        api.NextError = new ApiException(HttpStatusCode.Conflict);

        await vm.Editor!.SaveCommand.ExecuteAsync(null);

        Assert.Equal("Offerten har ändrats av någon annan. Den har laddats om.", vm.Notice);
        Assert.Equal(1, vm.Editor?.Offer.Id);
    }

    [Fact]
    public async Task Delete_conflict_reloads_and_shows_message()
    {
        var api = new FakeApiClient();
        api.Offers.Add(Offer(1, 1, OfferStatus.Draft));
        var vm = await Load(api);
        var stale = vm.Editor;
        api.NextError = new ApiException(HttpStatusCode.Conflict);

        await vm.Editor!.DeleteCommand.ExecuteAsync(null);

        Assert.Equal(OfferEditViewModel.ConflictMessage, vm.Notice);
        Assert.NotSame(stale, vm.Editor);
    }

    [Fact]
    public async Task Delete_sends_version()
    {
        var api = new FakeApiClient();
        api.Offers.Add(Offer(1, 1, OfferStatus.Draft));
        var vm = await Load(api);

        await vm.Editor!.DeleteCommand.ExecuteAsync(null);

        Assert.Contains(("delete-offer", 1, 4), api.Calls);
    }

    [Fact]
    public void Row_values_are_rounded_to_two_decimals()
    {
        var row = new OfferRowViewModel(OfferRowKind.Material) { Quantity = 1.555m, Price = 10.004m, MarkupPercent = 12.345m };

        Assert.Equal(new SaveOfferRowRequest(OfferRowKind.Material, "", 1.56m, 10.00m, 12.35m), row.ToRequest());
    }

    [Fact]
    public async Task Invalid_rows_show_swedish_message()
    {
        var api = new FakeApiClient();
        api.Offers.Add(Offer(1, 1, OfferStatus.Draft, AdminWood));
        var editor = (await Load(api)).Editor!;
        api.NextError = new ApiException(HttpStatusCode.BadRequest);

        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Equal("Kontrollera raderna: beskrivning, antal och pris måste vara ifyllda.", editor.Error);
    }

    [Fact]
    public async Task Approve_blocked_when_another_offer_is_approved()
    {
        var api = new FakeApiClient();
        api.Offers.AddRange([Offer(1, 1, OfferStatus.Approved), Offer(2, 2, OfferStatus.Sent)]);
        var editor = (await Load(api)).Editor!;

        await editor.SetStatusCommand.ExecuteAsync(OfferStatus.Approved);

        Assert.Equal("En annan offert är redan godkänd. Avböj den först.", editor.Error);
        Assert.Empty(api.Calls);
    }

    [Fact]
    public async Task Status_change_sends_version_and_reloads()
    {
        var api = new FakeApiClient();
        api.Offers.Add(Offer(1, 1, OfferStatus.Draft));
        var vm = await Load(api);

        await vm.Editor!.SetStatusCommand.ExecuteAsync(OfferStatus.Sent);

        Assert.Equal((1, new SetOfferStatusRequest(OfferStatus.Sent, 4)), Assert.Single(api.Calls.OfType<(int, SetOfferStatusRequest)>()));
    }

    [Fact]
    public async Task New_version_copies_selected_offer()
    {
        var api = new FakeApiClient();
        api.Offers.Add(Offer(1, 1, OfferStatus.Sent, AdminWood));
        var vm = await Load(api);

        await vm.NewVersionCommand.ExecuteAsync(null);

        Assert.Equal((Job.Id, new CreateOfferRequest(1)), Assert.Single(api.Calls.OfType<(int, CreateOfferRequest)>()));
    }

    [Fact]
    public async Task Download_pdf_returns_file_name_with_job_number()
    {
        var api = new FakeApiClient();
        api.Offers.Add(Offer(1, 2, OfferStatus.Sent));
        var editor = (await Load(api)).Editor!;

        var file = await editor.DownloadPdfAsync();

        Assert.Equal("Offert 1001-2611-01 v2.pdf", file?.FileName);
        Assert.Equal(api.Pdf, file?.Content);
    }

    [Fact]
    public async Task Download_pdf_failure_sets_error()
    {
        var api = new FakeApiClient();
        api.Offers.Add(Offer(1, 1, OfferStatus.Sent));
        var editor = (await Load(api)).Editor!;
        api.NextError = new HttpRequestException();

        var file = await editor.DownloadPdfAsync();

        Assert.Null(file);
        Assert.Equal(ErrorMessages.Network, editor.Error);
    }

    [Fact]
    public async Task Save_sends_the_terms()
    {
        var api = new FakeApiClient();
        api.Offers.Add(Offer(1, 1, OfferStatus.Draft, AdminWood));
        var editor = (await Load(api)).Editor!;
        editor.ValidDays = 14;
        editor.PaymentDays = 10;

        await editor.SaveCommand.ExecuteAsync(null);

        var (_, request) = Assert.Single(api.Calls.OfType<(int, UpdateOfferRequest)>());
        Assert.Equal((14, 10), (request.ValidDays, request.PaymentDays));
    }

    [Fact]
    public async Task Terms_start_from_the_offer()
    {
        var api = new FakeApiClient();
        api.Offers.Add(Offer(1, 1, OfferStatus.Draft) with { ValidDays = 45, PaymentDays = 15 });

        var editor = (await Load(api)).Editor!;

        Assert.Equal((45m, 15m), (editor.ValidDays, editor.PaymentDays));
    }

    [Fact]
    public async Task MoveRowUp_swaps_the_row_with_the_one_above()
    {
        var api = new FakeApiClient();
        api.Offers.Add(Offer(1, 1, OfferStatus.Draft, AdminWood, Work));
        var editor = (await Load(api)).Editor!;

        editor.MoveRowUpCommand.Execute(editor.Rows[1]);

        Assert.Equal(["Montering", "Virke"], editor.Rows.Select(r => r.Description));
    }

    [Fact]
    public async Task MoveRowDown_swaps_the_row_with_the_one_below()
    {
        var api = new FakeApiClient();
        api.Offers.Add(Offer(1, 1, OfferStatus.Draft, AdminWood, Work));
        var editor = (await Load(api)).Editor!;

        editor.MoveRowDownCommand.Execute(editor.Rows[0]);

        Assert.Equal(["Montering", "Virke"], editor.Rows.Select(r => r.Description));
    }

    [Fact]
    public async Task Move_is_disabled_at_the_ends_and_on_read_only_offers()
    {
        var api = new FakeApiClient();
        api.Offers.AddRange([Offer(1, 1, OfferStatus.Draft, AdminWood, Work), Offer(2, 2, OfferStatus.Sent, AdminWood, Work)]);
        var vm = await Load(api);
        var sent = vm.Editor!;
        vm.SelectedOffer = vm.Offers[0];
        var draft = vm.Editor!;

        Assert.False(draft.MoveRowUpCommand.CanExecute(draft.Rows[0]));
        Assert.True(draft.MoveRowDownCommand.CanExecute(draft.Rows[0]));
        Assert.False(draft.MoveRowDownCommand.CanExecute(draft.Rows[1]));
        Assert.False(sent.MoveRowDownCommand.CanExecute(sent.Rows[0]));
    }

    [Fact]
    public async Task Moving_a_row_changes_the_saved_order()
    {
        var api = new FakeApiClient();
        api.Offers.Add(Offer(1, 1, OfferStatus.Draft, AdminWood, Work));
        var editor = (await Load(api)).Editor!;
        editor.MoveRowUpCommand.Execute(editor.Rows[1]);

        await editor.SaveCommand.ExecuteAsync(null);

        var (_, request) = Assert.Single(api.Calls.OfType<(int, UpdateOfferRequest)>());
        Assert.Equal(["Montering", "Virke"], request.Rows!.Select(r => r.Description));
    }

    [Fact]
    public async Task Fresh_editor_is_clean_and_edits_make_it_dirty()
    {
        var api = new FakeApiClient();
        api.Offers.Add(Offer(1, 1, OfferStatus.Draft, AdminWood, Work));
        var editor = (await Load(api)).Editor!;
        Assert.False(editor.IsDirty);

        editor.Rows[0].Description = "Annat";

        Assert.True(editor.IsDirty);
    }

    [Theory]
    [InlineData("note")]
    [InlineData("validity")]
    [InlineData("payment")]
    [InlineData("add")]
    [InlineData("remove")]
    [InlineData("move")]
    public async Task Every_kind_of_edit_marks_the_editor_dirty(string edit)
    {
        var api = new FakeApiClient();
        api.Offers.Add(Offer(1, 1, OfferStatus.Draft, AdminWood, Work));
        var editor = (await Load(api)).Editor!;

        switch (edit)
        {
            case "note": editor.Note = "ny"; break;
            case "validity": editor.ValidDays = 10; break;
            case "payment": editor.PaymentDays = 10; break;
            case "add": editor.AddLabourRowCommand.Execute(null); break;
            case "remove": editor.RemoveRowCommand.Execute(editor.Rows[0]); break;
            case "move": editor.MoveRowDownCommand.Execute(editor.Rows[0]); break;
        }

        Assert.True(editor.IsDirty);
    }

    [Fact]
    public async Task Switching_offer_with_unsaved_rows_asks_first_and_keeps_the_selection()
    {
        var api = new FakeApiClient();
        api.Offers.AddRange([Offer(1, 1, OfferStatus.Draft, AdminWood), Offer(2, 2, OfferStatus.Draft)]);
        var vm = await Load(api);
        vm.SelectedOffer = vm.Offers[0];
        vm.Editor!.Rows[0].Description = "Ändrad";

        vm.SelectedOffer = vm.Offers[1];

        Assert.True(vm.HasUnsavedPrompt);
        Assert.Equal(1, vm.SelectedOffer?.Id);
        Assert.Equal("Ändrad", vm.Editor!.Rows[0].Description);
    }

    [Fact]
    public async Task Cancelling_the_prompt_keeps_the_edits()
    {
        var api = new FakeApiClient();
        api.Offers.AddRange([Offer(1, 1, OfferStatus.Draft, AdminWood), Offer(2, 2, OfferStatus.Draft)]);
        var vm = await Load(api);
        vm.SelectedOffer = vm.Offers[0];
        vm.Editor!.Rows[0].Description = "Ändrad";
        vm.SelectedOffer = vm.Offers[1];

        vm.CancelPromptCommand.Execute(null);

        Assert.False(vm.HasUnsavedPrompt);
        Assert.Equal(1, vm.SelectedOffer?.Id);
        Assert.True(vm.Editor!.IsDirty);
    }

    [Fact]
    public async Task Discarding_switches_to_the_chosen_offer()
    {
        var api = new FakeApiClient();
        api.Offers.AddRange([Offer(1, 1, OfferStatus.Draft, AdminWood), Offer(2, 2, OfferStatus.Draft)]);
        var vm = await Load(api);
        vm.SelectedOffer = vm.Offers[0];
        vm.Editor!.Rows[0].Description = "Ändrad";
        vm.SelectedOffer = vm.Offers[1];

        await vm.DiscardAndContinueCommand.ExecuteAsync(null);

        Assert.False(vm.HasUnsavedPrompt);
        Assert.Equal(2, vm.SelectedOffer?.Id);
        Assert.False(vm.Editor!.IsDirty);
        Assert.Empty(api.Calls.OfType<(int, UpdateOfferRequest)>());
    }

    [Fact]
    public async Task Saving_then_switches_to_the_chosen_offer()
    {
        var api = new FakeApiClient();
        api.Offers.AddRange([Offer(1, 1, OfferStatus.Draft, AdminWood), Offer(2, 2, OfferStatus.Draft)]);
        var vm = await Load(api);
        vm.SelectedOffer = vm.Offers[0];
        vm.Editor!.Rows[0].Description = "Ändrad";
        vm.SelectedOffer = vm.Offers[1];

        await vm.SaveAndContinueCommand.ExecuteAsync(null);

        Assert.Single(api.Calls.OfType<(int, UpdateOfferRequest)>());
        Assert.Equal(2, vm.SelectedOffer?.Id);
        Assert.False(vm.HasUnsavedPrompt);
    }

    [Fact]
    public async Task A_failed_save_keeps_the_user_on_the_edited_offer()
    {
        var api = new FakeApiClient();
        api.Offers.AddRange([Offer(1, 1, OfferStatus.Draft, AdminWood), Offer(2, 2, OfferStatus.Draft)]);
        var vm = await Load(api);
        vm.SelectedOffer = vm.Offers[0];
        vm.Editor!.Rows[0].Description = "Ändrad";
        vm.SelectedOffer = vm.Offers[1];
        api.NextError = new ApiException(HttpStatusCode.BadRequest);

        await vm.SaveAndContinueCommand.ExecuteAsync(null);

        Assert.Equal(1, vm.SelectedOffer?.Id);
        Assert.False(vm.HasUnsavedPrompt);
        Assert.NotNull(vm.Editor!.Error);
    }

    [Fact]
    public async Task Switching_offer_without_edits_does_not_ask()
    {
        var api = new FakeApiClient();
        api.Offers.AddRange([Offer(1, 1, OfferStatus.Draft, AdminWood), Offer(2, 2, OfferStatus.Draft)]);
        var vm = await Load(api);
        vm.SelectedOffer = vm.Offers[0];

        vm.SelectedOffer = vm.Offers[1];

        Assert.False(vm.HasUnsavedPrompt);
        Assert.Equal(2, vm.SelectedOffer?.Id);
    }

    [Fact]
    public async Task Leaving_with_unsaved_rows_asks_first_and_discarding_leaves()
    {
        var api = new FakeApiClient();
        api.Offers.Add(Offer(1, 1, OfferStatus.Draft, AdminWood));
        var vm = await Load(api);
        vm.Editor!.Rows[0].Description = "Ändrad";
        var left = false;

        vm.ConfirmLeave(() => left = true);

        Assert.False(left);
        Assert.True(vm.HasUnsavedPrompt);
        await vm.DiscardAndContinueCommand.ExecuteAsync(null);
        Assert.True(left);
    }

    [Fact]
    public async Task Leaving_cancelled_calls_the_cancel_callback()
    {
        var api = new FakeApiClient();
        api.Offers.Add(Offer(1, 1, OfferStatus.Draft, AdminWood));
        var vm = await Load(api);
        vm.Editor!.Rows[0].Description = "Ändrad";
        var cancelled = false;

        vm.ConfirmLeave(() => { }, () => cancelled = true);
        vm.CancelPromptCommand.Execute(null);

        Assert.True(cancelled);
    }

    [Fact]
    public async Task Leaving_without_edits_does_not_ask()
    {
        var api = new FakeApiClient();
        api.Offers.Add(Offer(1, 1, OfferStatus.Draft, AdminWood));
        var vm = await Load(api);
        var left = false;

        vm.ConfirmLeave(() => left = true);

        Assert.True(left);
        Assert.False(vm.HasUnsavedPrompt);
    }

    [Fact]
    public async Task New_version_without_a_selected_offer_explains_why()
    {
        var api = new FakeApiClient();
        var vm = await Load(api);

        await vm.NewVersionCommand.ExecuteAsync(null);

        Assert.Equal(OffersViewModel.NothingToCopyMessage, vm.Notice);
        Assert.Empty(api.Calls);
    }

    [Fact]
    public async Task A_conflict_on_save_keeps_the_user_on_the_page()
    {
        var api = new FakeApiClient();
        api.Offers.Add(Offer(1, 1, OfferStatus.Draft, AdminWood));
        var vm = await Load(api);
        vm.Editor!.Rows[0].Description = "Ändrad";
        var left = false;
        vm.ConfirmLeave(() => left = true);
        api.NextError = new ApiException(HttpStatusCode.Conflict);

        await vm.SaveAndContinueCommand.ExecuteAsync(null);

        Assert.False(left);
        Assert.Equal(OfferEditViewModel.ConflictMessage, vm.Notice);
    }

    [Fact]
    public async Task Status_buttons_are_disabled_while_there_are_unsaved_edits()
    {
        var api = new FakeApiClient();
        api.Offers.Add(Offer(1, 1, OfferStatus.Draft, AdminWood));
        var editor = (await Load(api)).Editor!;
        Assert.True(editor.SetStatusCommand.CanExecute(OfferStatus.Sent));

        editor.Rows[0].Description = "Ändrad";

        Assert.False(editor.SetStatusCommand.CanExecute(OfferStatus.Sent));
    }

    [Fact]
    public async Task After_saving_in_the_prompt_the_chosen_offer_is_selected_in_the_list()
    {
        var api = new FakeApiClient();
        api.Offers.AddRange([Offer(1, 1, OfferStatus.Draft, AdminWood), Offer(2, 2, OfferStatus.Draft)]);
        var vm = await Load(api);
        vm.SelectedOffer = vm.Offers[0];
        vm.Editor!.Rows[0].Description = "Ändrad";
        vm.SelectedOffer = vm.Offers[1];

        await vm.SaveAndContinueCommand.ExecuteAsync(null);

        Assert.Contains(vm.SelectedOffer, vm.Offers);
        Assert.Equal(2, vm.Editor!.Offer.Id);
    }

    [Fact]
    public async Task A_second_leave_attempt_cancels_the_first()
    {
        var api = new FakeApiClient();
        api.Offers.Add(Offer(1, 1, OfferStatus.Draft, AdminWood));
        var vm = await Load(api);
        vm.Editor!.Rows[0].Description = "Ändrad";
        var firstCancelled = false;
        vm.ConfirmLeave(() => { }, () => firstCancelled = true);

        vm.ConfirmLeave(() => { });

        Assert.True(firstCancelled);
    }

    [Fact]
    public async Task Totals_tax_each_row_at_its_own_vat_percent()
    {
        var api = new FakeApiClient();
        api.Offers.Add(Offer(1, 1, OfferStatus.Draft, Work with { VatPercent = 12m }, Work));
        var editor = (await Load(api)).Editor!;

        Assert.Equal((10400m, 1924m, 12324m), (editor.Subtotal, editor.Vat, editor.Total));
        Assert.Equal([("Moms 12 %", 624m), ("Moms 25 %", 1300m)], editor.VatLines.Select(l => (l.Label, l.Amount)));
    }

    [Fact]
    public async Task New_rows_start_at_the_offers_vat_percent_and_send_the_edited_value()
    {
        var api = new FakeApiClient();
        api.Offers.Add(Offer(1, 1, OfferStatus.Draft) with { VatPercent = 12m });
        var editor = (await Load(api)).Editor!;

        editor.AddLabourRowCommand.Execute(null);
        editor.Rows[0].VatPercent = 6m;

        Assert.Equal(6m, editor.Rows[0].ToRequest().VatPercent);
        editor.AddMaterialRowCommand.Execute(null);
        Assert.Equal(12m, editor.Rows[1].VatPercent);
    }

    private static readonly ColumnDto Inquiry = new(10, "Förfrågan", 0);
    private static readonly ColumnDto OfferSent = new(11, "Offert skickad", 1);

    private static async Task<(FakeApiClient Api, OffersViewModel Vm)> SendOfferAsync(int jobColumnId)
    {
        var api = new FakeApiClient();
        api.Columns.AddRange([Inquiry, OfferSent]);
        api.Jobs.Add(Job with { ColumnId = jobColumnId, Version = 7 });
        api.Offers.Add(Offer(1, 1, OfferStatus.Draft));
        var vm = await Load(api);
        await vm.Editor!.SetStatusCommand.ExecuteAsync(OfferStatus.Sent);
        return (api, vm);
    }

    [Fact]
    public async Task Marking_sent_while_job_is_in_the_first_column_offers_to_move_it()
    {
        var (_, vm) = await SendOfferAsync(Inquiry.Id);

        Assert.Contains("Offert skickad", vm.MovePrompt);
    }

    [Fact]
    public async Task Accepting_the_prompt_moves_the_job_to_the_next_column()
    {
        var (api, vm) = await SendOfferAsync(Inquiry.Id);

        await vm.AcceptMoveCommand.ExecuteAsync(null);

        Assert.Equal((Job.Id, new MoveJobRequest(OfferSent.Id, int.MaxValue, 7)), Assert.Single(api.Calls.OfType<(int, MoveJobRequest)>()));
        Assert.Null(vm.MovePrompt);
    }

    [Fact]
    public async Task Declining_the_prompt_leaves_the_job_where_it_is()
    {
        var (api, vm) = await SendOfferAsync(Inquiry.Id);

        vm.DeclineMoveCommand.Execute(null);

        Assert.Empty(api.Calls.OfType<(int, MoveJobRequest)>());
        Assert.Null(vm.MovePrompt);
    }

    [Fact]
    public async Task Marking_sent_while_job_is_past_the_first_column_does_not_prompt()
    {
        var (_, vm) = await SendOfferAsync(OfferSent.Id);

        Assert.Null(vm.MovePrompt);
    }

    private static readonly SupplierQuoteDto Quote = new(5, Job.Id, "Beijer", 1000m, null, null, null, 1);

    [Fact]
    public async Task Admin_links_a_material_row_to_a_supplier_quote_and_it_is_saved()
    {
        var api = new FakeApiClient();
        api.SupplierQuotes.Add(Quote);
        api.Offers.Add(Offer(1, 1, OfferStatus.Draft, AdminWood with { SupplierQuoteId = Quote.Id }, Work));
        var vm = await Load(api);
        var rows = vm.Editor!.Rows;

        Assert.Equal((Quote, null), (rows[0].SupplierQuote, rows[1].SupplierQuote));
        Assert.Equal((true, false), (rows[0].HasSupplierQuoteChoice, rows[1].HasSupplierQuoteChoice));
        rows[0].ClearSupplierQuoteCommand.Execute(null);
        rows[0].SupplierQuote = Quote;
        await vm.Editor.SaveCommand.ExecuteAsync(null);

        var (_, request) = ((int, UpdateOfferRequest))api.Calls.Last();
        Assert.Equal([Quote.Id, null], request.Rows!.Select(r => r.SupplierQuoteId));
    }

    [Fact]
    public async Task Use_supplier_quote_price_sets_the_unit_cost_to_amount_divided_by_quantity()
    {
        var api = new FakeApiClient();
        api.SupplierQuotes.Add(Quote);
        api.Offers.Add(Offer(1, 1, OfferStatus.Draft, AdminWood));
        var vm = await Load(api);
        var row = vm.Editor!.Rows[0];

        Assert.False(row.UseSupplierQuotePriceCommand.CanExecute(null));
        row.SupplierQuote = Quote;
        row.UseSupplierQuotePriceCommand.Execute(null);

        Assert.Equal(500m, row.Price);
        Assert.True(vm.Editor.IsDirty);
    }

    [Fact]
    public async Task Link_survives_saving_when_the_quote_list_could_not_be_loaded()
    {
        var api = new FakeApiClient();
        api.Offers.Add(Offer(1, 1, OfferStatus.Draft, AdminWood with { SupplierQuoteId = 5 }));
        var vm = await Load(api);

        await vm.Editor!.SaveCommand.ExecuteAsync(null);

        var (_, request) = ((int, UpdateOfferRequest))api.Calls.Last();
        Assert.Equal(5, request.Rows![0].SupplierQuoteId);
    }

    [Fact]
    public async Task Employee_never_loads_or_sees_supplier_quotes()
    {
        var api = new FakeApiClient();
        api.SupplierQuotes.Add(Quote);
        api.Offers.Add(Offer(1, 1, OfferStatus.Draft, EmployeeWood));

        var vm = await Load(api, isAdmin: false);

        Assert.Null(vm.SupplierQuotes);
        Assert.Empty(vm.Editor!.SupplierQuoteOptions);
        Assert.False(vm.Editor.Rows[0].HasSupplierQuoteChoice);
    }
}
