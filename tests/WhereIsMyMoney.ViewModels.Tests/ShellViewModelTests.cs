namespace WhereIsMyMoney.ViewModels.Tests;

public class ShellViewModelTests
{
    internal sealed class Screen : ViewModelBase, IDisposable
    {
        public bool Disposed { get; private set; }
        public void Dispose() => Disposed = true;
    }

    internal sealed class ScreenWithSheet : ViewModelBase, IBackHandler
    {
        public bool SheetOpen { get; set; } = true;

        public bool TryGoBack()
        {
            if (!SheetOpen)
                return false;
            SheetOpen = false;
            return true;
        }
    }

    [Fact]
    public void TheFirstScreen_IsShown_AndNothingIsBelowIt()
    {
        var first = new Screen();

        var shell = new ShellViewModel(first);

        Assert.Same(first, shell.Current);
        Assert.Equal(1, shell.Depth);
        Assert.False(shell.GoBack());
        Assert.Same(first, shell.Current);
    }

    [Fact]
    public void APushedScreen_IsShownOverTheOneBelow_AndBackBringsTheOneBelowBack()
    {
        var first  = new Screen();
        var second = new Screen();
        var shell  = new ShellViewModel(first);

        shell.Push(second);

        Assert.Same(second, shell.Current);
        Assert.Equal(2, shell.Depth);

        Assert.True(shell.GoBack());

        Assert.Same(first, shell.Current);
        Assert.Equal(1, shell.Depth);
        Assert.True(second.Disposed);
        Assert.False(first.Disposed);
    }

    [Fact]
    public void Back_ClosesWhatIsOpenOnTheScreenFirst_ThenLeavesTheScreen()
    {
        var first  = new Screen();
        var second = new ScreenWithSheet();
        var shell  = new ShellViewModel(first);
        shell.Push(second);

        Assert.True(shell.GoBack());
        Assert.Same(second, shell.Current);   // only the sheet was closed
        Assert.False(second.SheetOpen);

        Assert.True(shell.GoBack());
        Assert.Same(first, shell.Current);
    }

    [Fact]
    public void OnTheFirstScreen_BackClosesItsSheet_AndThenLeavesTheAppToTheSystem()
    {
        var first = new ScreenWithSheet();
        var shell = new ShellViewModel(first);

        Assert.True(shell.GoBack());
        Assert.False(shell.GoBack());
    }

    [Fact]
    public void Pop_DoesNotTakeOffTheOnlyScreen()
    {
        var shell = new ShellViewModel(new Screen());

        Assert.False(shell.Pop());
        Assert.Equal(1, shell.Depth);
    }

    [Fact]
    public void ShowingAScreen_RaisesTheProperties_TheHostBindsTo()
    {
        var shell   = new ShellViewModel(new Screen());
        var changed = new List<string?>();
        shell.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        shell.Push(new Screen());

        Assert.Contains(nameof(ShellViewModel.Current), changed);
        Assert.Contains(nameof(ShellViewModel.Depth), changed);
    }
}
