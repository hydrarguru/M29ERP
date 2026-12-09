using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Components;

namespace M29.BlazorBoardPrototype.Components;

public abstract class ObservingComponent : ComponentBase, IDisposable
{
    private readonly ConditionalWeakTable<object, object> _watched = [];
    private bool _disposed;

    protected T Watch<T>(T source) where T : class
    {
        if (!_watched.TryAdd(source, source)) return source;
        if (source is INotifyPropertyChanged properties) properties.PropertyChanged += (_, _) => Refresh();
        if (source is INotifyCollectionChanged collection) collection.CollectionChanged += (_, _) => Refresh();
        return source;
    }

    private void Refresh()
    {
        if (!_disposed) _ = InvokeAsync(StateHasChanged);
    }

    public virtual void Dispose() => _disposed = true;
}
