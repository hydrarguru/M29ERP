using System.Net;
using M29.Client.Api;
using M29.Client.ViewModels;
using M29.Contracts;

namespace M29.Client.Tests;

public class SupplierQuotesViewModelTests
{
    private static readonly JobDto Job = new(9, "1001-2611-01", 1, "Kund AB", "Mässmonter", null, null, null, null, null, 10, 0, 1);
    private static readonly FixedClock Clock = new(new DateTimeOffset(2026, 11, 15, 10, 0, 0, TimeSpan.Zero));

    private static async Task<(SupplierQuotesViewModel Vm, FakeApiClient Api, List<int> Changes)> Load(params SupplierQuoteDto[] quotes)
    {
        var api = new FakeApiClient();
        api.SupplierQuotes.AddRange(quotes);
        api.Files[FileFolder.SupplierOffers] = [new FileDto("beijer.pdf", 10, DateTime.UtcNow, null, null, null)];
        var changes = new List<int>();
        var vm = new SupplierQuotesViewModel(api, Job, Clock) { Changed = () => { changes.Add(1); return Task.CompletedTask; } };
        await vm.LoadAsync();
        return (vm, api, changes);
    }

    [Fact]
    public async Task Load_lists_quotes_with_files_and_marks_expired_ones()
    {
        var (vm, _, _) = await Load(
            new SupplierQuoteDto(1, Job.Id, "Beijer", 100m, new DateOnly(2026, 12, 1), null, null, 1),
            new SupplierQuoteDto(2, Job.Id, "Ahlsell", 50m, new DateOnly(2026, 11, 1), null, null, 1),
            new SupplierQuoteDto(3, Job.Id, "Dahl", 50m, null, null, null, 1));

        Assert.Equal(["beijer.pdf"], vm.FileOptions);
        Assert.Equal([false, true, false], vm.Items.Select(i => i.Expired));
        Assert.Equal(["Giltig t.o.m. 2026-12-01", "Utgången 2026-11-01", "Ingen giltighetstid"], vm.Items.Select(i => i.ValidityText));
    }

    [Fact]
    public async Task Save_creates_a_quote_clears_the_form_and_tells_the_page()
    {
        var (vm, api, changes) = await Load();
        vm.Supplier = " Beijer ";
        vm.Amount = 1250.5m;
        vm.ValidUntil = new DateTime(2026, 12, 31);
        vm.FileName = "beijer.pdf";

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal(("create-quote", Job.Id, new SaveSupplierQuoteRequest("Beijer", 1250.5m, new DateOnly(2026, 12, 31), "beijer.pdf", null)), api.Calls.Single());
        Assert.Equal(("", (decimal?)null, null), (vm.Supplier, vm.Amount, vm.FileName));
        Assert.Single(vm.Items);
        Assert.Single(changes);
    }

    [Fact]
    public async Task Save_needs_supplier_and_amount_above_zero()
    {
        var (vm, api, _) = await Load();
        vm.Supplier = "Beijer";
        vm.Amount = 0m;

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal(SupplierQuotesViewModel.InvalidMessage, vm.Error);
        Assert.Empty(api.Calls);
    }

    [Fact]
    public async Task Edit_then_save_updates_with_the_quote_version()
    {
        var (vm, api, _) = await Load(new SupplierQuoteDto(1, Job.Id, "Beijer", 100m, null, null, null, 4));
        vm.EditCommand.Execute(vm.Items[0]);
        vm.Amount = 120m;

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal(("update-quote", 1, new UpdateSupplierQuoteRequest(new SaveSupplierQuoteRequest("Beijer", 120m, null, null, null), 4)), api.Calls.Single());
    }

    [Fact]
    public async Task Delete_removes_the_quote_and_conflict_reloads_with_a_message()
    {
        var (vm, api, changes) = await Load(new SupplierQuoteDto(1, Job.Id, "Beijer", 100m, null, null, null, 4));

        await vm.DeleteCommand.ExecuteAsync(vm.Items[0]);

        Assert.Equal(("delete-quote", 1, 4), api.Calls.Single());
        Assert.Empty(vm.Items);
        Assert.Single(changes);

        api.SupplierQuotes.Add(new SupplierQuoteDto(2, Job.Id, "Ahlsell", 50m, null, null, null, 1));
        await vm.LoadAsync();
        api.NextError = new ApiException(HttpStatusCode.Conflict);
        await vm.DeleteCommand.ExecuteAsync(vm.Items[0]);

        Assert.Equal(SupplierQuotesViewModel.ConflictMessage, vm.Error);
    }

    [Fact]
    public async Task Missing_supplier_folder_does_not_break_the_list()
    {
        var api = new FakeApiClient();
        api.FailingFolders.Add(FileFolder.SupplierOffers);
        api.SupplierQuotes.Add(new SupplierQuoteDto(1, Job.Id, "Beijer", 100m, null, null, null, 1));
        var vm = new SupplierQuotesViewModel(api, Job, Clock);

        await vm.LoadAsync();

        Assert.Single(vm.Items);
        Assert.Null(vm.Error);
    }
}
