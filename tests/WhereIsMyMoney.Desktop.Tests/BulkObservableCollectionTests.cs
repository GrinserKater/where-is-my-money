using System.Collections.Specialized;
using System.ComponentModel;
using WhereIsMyMoney.Desktop.ViewModels;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>A collection whose content is replaced in one step (#71): one "Reset", not a notification for every item.</summary>
public class BulkObservableCollectionTests
{
    private static (BulkObservableCollection<int> List, List<NotifyCollectionChangedAction> Changes, List<string?> Properties) Watch(params int[] items)
    {
        var list = new BulkObservableCollection<int>();
        foreach (var i in items) list.Add(i);
        var changes = new List<NotifyCollectionChangedAction>();
        var props   = new List<string?>();
        list.CollectionChanged += (_, e) => changes.Add(e.Action);
        ((INotifyPropertyChanged)list).PropertyChanged += (_, e) => props.Add(e.PropertyName);
        return (list, changes, props);
    }

    [Fact]
    public void ReplaceAll_ReplacesTheContent_InOrder()
    {
        var (list, _, _) = Watch(1, 2, 3);

        list.ReplaceAll([9, 8, 7, 6]);

        Assert.Equal([9, 8, 7, 6], list);
        Assert.Equal(4, list.Count);
    }

    [Fact]
    public void ReplaceAll_RaisesOneReset_NotOneNotificationPerItem()
    {
        var (list, changes, _) = Watch(1, 2, 3, 4, 5);

        list.ReplaceAll(Enumerable.Range(100, 1000));

        Assert.Equal([NotifyCollectionChangedAction.Reset], changes);
    }

    [Fact]
    public void ReplaceAll_TellsThatCountAndTheItemsChanged()
    {
        var (list, _, props) = Watch(1);

        list.ReplaceAll([5, 6]);

        Assert.Contains("Count", props);
        Assert.Contains("Item[]", props);
    }

    [Fact]
    public void ReplaceAll_WithNothing_EmptiesTheCollection_WithOneReset()
    {
        var (list, changes, _) = Watch(1, 2);

        list.ReplaceAll([]);

        Assert.Empty(list);
        Assert.Equal([NotifyCollectionChangedAction.Reset], changes);
    }

    [Fact]
    public void ReplaceAll_OfAnEmptyCollection_WithItems_FillsItWithOneReset()
    {
        var (list, changes, _) = Watch();

        list.ReplaceAll([1, 2, 3]);

        Assert.Equal([1, 2, 3], list);
        Assert.Equal([NotifyCollectionChangedAction.Reset], changes);
    }

    [Fact]
    public void ReplaceAll_TakesTheItemsBeforeItClearsThem()
    {
        var (list, _, _) = Watch(1, 2, 3);

        list.ReplaceAll(list.Where(i => i > 1).ToList());   // the new content is made of the old one

        Assert.Equal([2, 3], list);
    }

    [Fact]
    public void ReplaceAll_DuringANotification_IsRefused_LikeAnyOtherChange()
    {
        var list = new BulkObservableCollection<int>();
        list.CollectionChanged += (_, _) => { };   // two listeners: the ordinary collection then refuses a change made from a notification
        list.CollectionChanged += (_, _) => list.ReplaceAll([42]);

        Assert.Throws<InvalidOperationException>(() => list.Add(1));
    }

    [Fact]
    public void TheOrdinaryChanges_StillRaiseTheirOwnNotifications()
    {
        var (list, changes, _) = Watch(1, 2);

        list.Add(3);
        list.RemoveAt(0);
        list.Insert(0, 9);

        Assert.Equal([NotifyCollectionChangedAction.Add, NotifyCollectionChangedAction.Remove, NotifyCollectionChangedAction.Add], changes);
    }
}
