using M29.Client.Api;

namespace M29.Client.ViewModels;

public partial class BoardViewModel(IApiClient api) : ViewModelBase
{
    public IApiClient Api { get; } = api;
}
