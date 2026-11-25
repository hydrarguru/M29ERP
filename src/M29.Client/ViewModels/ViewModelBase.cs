using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace M29.Client.ViewModels;

public abstract class ViewModelBase : ObservableObject
{
    protected static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (var item in items) target.Add(item);
    }
}
