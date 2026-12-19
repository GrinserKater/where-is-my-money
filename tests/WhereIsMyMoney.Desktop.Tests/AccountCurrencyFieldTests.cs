using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>
/// The currency field of the account dialog (#102): choosing an entry of its list sets the currency. Since Avalonia 12.2 the list takes
/// the focus when an entry is picked and gives it back to the box when the entry is taken, and each of these moves used to empty the box
/// (the workaround that shows every currency when the user enters the field), so the choice was lost and the list opened again.
/// </summary>
public class AccountCurrencyFieldTests
{
    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };
    private static readonly Currency Chf = new() { Code = "CHF", Name = "Swiss franc" };
    private static readonly Currency Pln = new() { Code = "PLN", Name = "Polish zloty" };
    private static readonly Currency[] All = [Eur, Chf, Pln];

    private sealed record Dialog(Window Window, AddEditAccountView View, AddEditAccountViewModel Vm, TestDatabase Db) : IDisposable
    {
        public AutoCompleteBox Box => View.GetVisualDescendants().OfType<AutoCompleteBox>().Single(c => c.PlaceholderText == "Search currency…");
        public TextBox Text => Box.GetVisualDescendants().OfType<TextBox>().First();
        public TextBox NameBox => View.GetVisualDescendants().OfType<TextBox>().Single(t => t.PlaceholderText == "Account name");

        public ListBox List => Box.GetVisualDescendants().OfType<Popup>().Single().Child!.GetVisualDescendants().OfType<ListBox>().First();

        public void Dispose() => Db.Dispose();
    }

    private static async Task Settle()
    {
        for (var i = 0; i < 10; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10);
        }
    }

    private static async Task<Dialog> ShowAsync(Account? edit = null)
    {
        var db = new TestDatabase();
        var vm = new AddEditAccountViewModel(
            new AccountAgent(new AccountRepository(db.Context)),
            new AccountGroupAgent(new AccountGroupRepository(db.Context)),
            () => { }, [], All, edit);
        var view   = new AddEditAccountView { DataContext = vm };
        var window = new Window { Content = view, Width = 600, Height = 1300 };
        window.Show();
        await Settle();
        return new Dialog(window, view, vm, db);
    }

    private static async Task PressAsync(Window window, Key key, PhysicalKey physical)
    {
        window.KeyPress(key, RawInputModifiers.None, physical, null);
        window.KeyRelease(key, RawInputModifiers.None, physical, null);
        await Settle();
    }

    /// <summary>Clicks the entry of the list as the user does: the press moves the focus into the list, the release takes the entry.</summary>
    private static async Task ClickEntryAsync(Dialog d, int index)
    {
        var item   = d.List.GetVisualDescendants().OfType<ListBoxItem>().ElementAt(index);
        var center = item.TranslatePoint(new Point(item.Bounds.Width / 2, item.Bounds.Height / 2), d.Window)!.Value;
        d.Window.MouseMove(center);
        d.Window.MouseDown(center, MouseButton.Left);
        await Settle();
        d.Window.MouseUp(center, MouseButton.Left);
        await Settle();
    }

    [Fact]
    public Task EnteringTheField_OpensTheListWithEveryCurrency() => UiTest.Run(async () =>
    {
        using var d = await ShowAsync();

        d.Text.Focus();
        await Settle();

        Assert.True(d.Box.IsDropDownOpen);
        Assert.Equal(3, d.List.GetVisualDescendants().OfType<ListBoxItem>().Count());
        Assert.Null(d.Vm.SelectedCurrency);
    });

    [Fact]
    public Task ChoosingAnEntryWithTheMouse_SetsTheCurrency_AndItStaysShown() => UiTest.Run(async () =>
    {
        using var d = await ShowAsync();
        d.Text.Focus();
        await Settle();

        await ClickEntryAsync(d, 1);

        Assert.Equal(Chf, d.Vm.SelectedCurrency);
        Assert.Equal("Swiss franc — CHF", d.Box.Text);
        Assert.False(d.Box.IsDropDownOpen);
    });

    [Fact]
    public Task AfterChoosingWithTheMouse_TheListDoesNotOpenAgain_AndTheCurrencyIsNotLost() => UiTest.Run(async () =>
    {
        using var d = await ShowAsync();
        d.Text.Focus();
        await Settle();
        await ClickEntryAsync(d, 2);

        await Settle();
        await Settle();

        Assert.Equal(Pln, d.Vm.SelectedCurrency);
        Assert.Equal("Polish zloty — PLN", d.Box.Text);
        Assert.False(d.Box.IsDropDownOpen);
    });

    [Fact]
    public Task ChoosingAnEntryWithTheArrowKeysAndEnter_SetsTheCurrency() => UiTest.Run(async () =>
    {
        using var d = await ShowAsync();
        d.Text.Focus();
        await Settle();

        await PressAsync(d.Window, Key.Down, PhysicalKey.ArrowDown);
        await PressAsync(d.Window, Key.Down, PhysicalKey.ArrowDown);
        await PressAsync(d.Window, Key.Enter, PhysicalKey.Enter);

        Assert.Equal(Chf, d.Vm.SelectedCurrency);
        Assert.Equal("Swiss franc — CHF", d.Box.Text);
        Assert.False(d.Box.IsDropDownOpen);
    });

    [Fact]
    public Task AChosenCurrencyCanBeChangedByChoosingAnotherOne() => UiTest.Run(async () =>
    {
        using var d = await ShowAsync();
        d.Text.Focus();
        await Settle();
        await ClickEntryAsync(d, 1);
        Assert.Equal(Chf, d.Vm.SelectedCurrency);

        d.NameBox.Focus();
        await Settle();
        d.Text.Focus();
        await Settle();
        Assert.True(d.Box.IsDropDownOpen);
        await ClickEntryAsync(d, 2);

        Assert.Equal(Pln, d.Vm.SelectedCurrency);
        Assert.Equal("Polish zloty — PLN", d.Box.Text);
    });

    [Fact]
    public Task LeavingTheFieldWithoutAChoice_KeepsTheCurrencyThatWasThere() => UiTest.Run(async () =>
    {
        using var d = await ShowAsync(new Account { Id = Guid.CreateVersion7(), Name = "Main", Currency = Eur });
        Assert.Equal(Eur, d.Vm.SelectedCurrency);

        d.Text.Focus();
        await Settle();
        d.NameBox.Focus();
        await Settle();

        Assert.Equal(Eur, d.Vm.SelectedCurrency);
    });
}
