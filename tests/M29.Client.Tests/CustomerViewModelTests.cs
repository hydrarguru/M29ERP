using M29.Client.ViewModels;
using M29.Contracts;

namespace M29.Client.Tests;

public class CustomerViewModelTests
{
    [Fact]
    public void Save_disabled_until_name_set()
    {
        var vm = new CustomerEditViewModel(new FakeApiClient(), null, _ => { });

        Assert.False(vm.SaveCommand.CanExecute(null));
        vm.Name = "Kund AB";
        Assert.True(vm.SaveCommand.CanExecute(null));
    }

    [Fact]
    public async Task Saved_customer_is_returned_with_number()
    {
        var api = new FakeApiClient();
        CustomerDto? closedWith = null;
        var vm = new CustomerEditViewModel(api, null, c => closedWith = c) { Name = " Åkerö AB ", Phone = "070-1" };

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal((1001, "Åkerö AB"), (closedWith!.Number, closedWith.Name));
        Assert.Contains(((int?)null, new SaveCustomerRequest("Åkerö AB", null, null, null, "070-1", null)), api.Calls.OfType<(int?, SaveCustomerRequest)>());
    }

    [Fact]
    public async Task Editing_existing_customer_sends_its_id()
    {
        var api = new FakeApiClient();
        var existing = new CustomerDto(7, 1007, "Gammal AB", null, null, null, null, null);
        var vm = new CustomerEditViewModel(api, existing, _ => { }) { Name = "Ny AB" };

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Contains(((int?)7, new SaveCustomerRequest("Ny AB", null, null, null, null, null)), api.Calls.OfType<(int?, SaveCustomerRequest)>());
    }

    [Fact]
    public async Task Customer_list_filters_and_shows_jobs_of_selected_customer()
    {
        var api = new FakeApiClient();
        api.Customers.AddRange([new(1, 1001, "Alfa AB", null, null, null, null, null), new(2, 1002, "Beta AB", null, null, null, null, null)]);
        api.Jobs.Add(new JobDto(5, "1002-2611-01", 2, "Beta AB", "Skylt", null, null, null, null, null, 1, 0, 1));
        var list = new CustomerListViewModel(api, _ => { }, (_, _) => { });
        await list.LoadAsync();

        list.Search = "1002";
        var filtered = list.Customers.Select(c => c.Name).ToList();
        list.SelectedCustomer = list.Customers[0];
        await list.LoadJobsAsync();

        Assert.Equal(["Beta AB"], filtered);
        Assert.Equal(["1002-2611-01"], list.Jobs.Select(j => j.Number));
    }
}
