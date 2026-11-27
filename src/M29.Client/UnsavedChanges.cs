namespace M29.Client;

public static class UnsavedChanges
{
    public static event Action<bool>? Changed;

    public static void Set(bool hasUnsavedChanges) => Changed?.Invoke(hasUnsavedChanges);
}
