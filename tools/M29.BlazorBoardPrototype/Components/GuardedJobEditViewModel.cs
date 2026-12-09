using M29.Client.Api;
using M29.Client.ViewModels;
using M29.Contracts;

namespace M29.BlazorBoardPrototype.Components;

public sealed class GuardedJobEditViewModel : JobEditViewModel, IUnsavedGuard
{
    private static readonly string[] FormFields =
    [
        nameof(SelectedCustomer), nameof(Title), nameof(Description), nameof(SelectedCategory),
        nameof(SelectedResponsible), nameof(StartDate), nameof(DeliveryDate),
    ];

    private readonly Func<Task<bool>> _confirmLeave;
    private bool _formLoaded;

    public GuardedJobEditViewModel(IApiClient api, JobDto existing, Action<JobDto?> close, Action<JobTab> showTab, bool isAdmin, Func<Task<bool>> confirmLeave)
        : base(api, existing, null, close, showTab, isAdmin)
    {
        _confirmLeave = confirmLeave;
        PropertyChanged += (_, e) => HasUnsavedChanges |= _formLoaded && FormFields.Contains(e.PropertyName);
    }

    public bool HasUnsavedChanges { get; private set; }

    public async Task LoadFormAsync()
    {
        await LoadAsync();
        HasUnsavedChanges = false;
        _formLoaded = true;
    }

    public void MarkSaved() => HasUnsavedChanges = false;

    public async void ConfirmLeave(Action proceed, Action? cancelled = null)
    {
        if (!HasUnsavedChanges || await _confirmLeave()) proceed();
        else cancelled?.Invoke();
    }
}
