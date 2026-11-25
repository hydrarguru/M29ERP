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
}
