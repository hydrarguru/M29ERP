using Avalonia.Controls;
using Avalonia.Controls.Templates;
using M29.Client.ViewModels;
using M29.Client.Views;

namespace M29.Client;

// Explicit mapping instead of reflection so the browser build can be trimmed safely.
public class ViewLocator : IDataTemplate
{
    public Control? Build(object? param) => param switch
    {
        LoginViewModel => new LoginView(),
        BoardViewModel => new BoardView(),
        CustomerListViewModel => new CustomerListView(),
        CustomerEditViewModel => new CustomerEditView(),
        ArchiveViewModel => new ArchiveView(),
        NextcloudViewModel => new NextcloudView(),
        JobEditViewModel => new JobEditView(),
        OffersViewModel => new OffersView(),
        FilesViewModel => new FilesView(),
        FollowUpViewModel => new FollowUpView(),
        TimeReportViewModel => new TimeReportView(),
        SupplierQuotesViewModel => new SupplierQuotesView(),
        AdminViewModel => new AdminView(),
        null => null,
        _ => new TextBlock { Text = $"Ingen vy för {param.GetType().Name}" },
    };

    public bool Match(object? data) => data is ViewModelBase;
}
