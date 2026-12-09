using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace WhereIsMyMoney.Desktop.ViewModels;

/// <summary>
/// An observable collection whose whole content can be replaced in one step: the list that shows it is told once ("Reset"), not
/// once for every item that goes and every item that comes, which with thousands of items is what makes a reload slow.
/// </summary>
public class BulkObservableCollection<T> : ObservableCollection<T>
{
    /// <summary>Replaces the content with <paramref name="items"/> and raises a single "Reset".</summary>
    public void ReplaceAll(IEnumerable<T> items)
    {
        CheckReentrancy();

        Items.Clear();
        foreach (var item in items)
            Items.Add(item);

        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }
}
