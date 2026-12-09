namespace M29.Client.ViewModels;

public interface IUnsavedGuard
{
    bool HasUnsavedChanges { get; }

    Task<bool> ConfirmLeaveAsync();
}

public static class UnsavedGuardExtensions
{
    public static async void ConfirmLeave(this IUnsavedGuard guard, Action proceed, Action? cancelled = null)
    {
        if (await guard.ConfirmLeaveAsync()) proceed();
        else cancelled?.Invoke();
    }
}
