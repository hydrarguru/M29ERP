namespace M29.Client.ViewModels;

public interface IUnsavedGuard
{
    bool HasUnsavedChanges { get; }

    void ConfirmLeave(Action proceed, Action? cancelled = null);
}
