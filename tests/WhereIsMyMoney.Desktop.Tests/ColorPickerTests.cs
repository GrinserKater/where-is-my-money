using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.Controls.Shapes;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>The one colour picker shared by the account and the transaction dialogs.</summary>
public class ColorPickerTests
{
    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };

    private static ColorPicker Show(string? selected = null)
    {
        var picker = new ColorPicker { SelectedColor = selected };
        var window = new Window { Content = picker, Width = 500, Height = 200 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return picker;
    }

    private static List<Button> Circles(Control root) => root.GetVisualDescendants().OfType<Button>().ToList();

    private static List<Ellipse> VisibleRings(Control root) =>
        root.GetVisualDescendants().OfType<Ellipse>()
            .Where(e => e.Stroke is not null && e.Width == 38 && e.IsEffectivelyVisible).ToList();

    private static Button CircleOf(ColorPicker picker, string hex) =>
        Circles(picker).Single(b => b.Background is ISolidColorBrush brush
                                    && string.Equals(brush.Color.ToString(), Color.Parse(hex).ToString(), StringComparison.OrdinalIgnoreCase));

    private static void Click(Button button)
    {
        if (button.Command is { } command) command.Execute(null);
        else button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    // ── The control ─────────────────────────────────────────────────────────────

    [Fact]
    public Task ShowsTheNoColourCircle_AndEveryColourOfThePalette() => UiTest.Run(() =>
    {
        var picker = Show();

        var circles = Circles(picker);
        Assert.Equal(ColorPalette.Colors.Count + 1, circles.Count);
        Assert.All(ColorPalette.Colors, hex => Assert.NotNull(CircleOf(picker, hex)));
        return Task.CompletedTask;
    });

    [Fact]
    public Task WithoutAColour_OnlyTheNoColourCircleHasTheRing() => UiTest.Run(() =>
    {
        var picker = Show();

        Assert.Single(VisibleRings(picker));
        Assert.True(picker.FindControl<Ellipse>("NoColorRing")!.IsEffectivelyVisible);
        return Task.CompletedTask;
    });

    [Fact]
    public Task WithAColour_OnlyThatCircleHasTheRing() => UiTest.Run(() =>
    {
        var picker = Show("#4CAF50");

        Assert.Single(VisibleRings(picker));
        Assert.False(picker.FindControl<Ellipse>("NoColorRing")!.IsEffectivelyVisible);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ClickingAColour_SelectsIt_AndMovesTheRing() => UiTest.Run(() =>
    {
        var picker = Show();

        Click(CircleOf(picker, "#F5822A"));

        Assert.Equal("#F5822A", picker.SelectedColor);
        Assert.Single(VisibleRings(picker));
        Assert.False(picker.FindControl<Ellipse>("NoColorRing")!.IsEffectivelyVisible);

        Click(CircleOf(picker, "#5B8CF5"));
        Assert.Equal("#5B8CF5", picker.SelectedColor);
        Assert.Single(VisibleRings(picker));
        return Task.CompletedTask;
    });

    [Fact]
    public Task ClickingTheNoColourCircle_ClearsTheColour() => UiTest.Run(() =>
    {
        var picker = Show("#EF5350");

        Click(picker.FindControl<Button>("NoColorButton")!);

        Assert.Null(picker.SelectedColor);
        Assert.True(picker.FindControl<Ellipse>("NoColorRing")!.IsEffectivelyVisible);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ChangingTheColourFromOutside_MovesTheRing_InAnyCase() => UiTest.Run(() =>
    {
        var picker = Show("#4CAF50");

        picker.SelectedColor = "#c96fdd";
        Dispatcher.UIThread.RunJobs();

        Assert.Single(VisibleRings(picker));
        Assert.False(picker.FindControl<Ellipse>("NoColorRing")!.IsEffectivelyVisible);

        picker.SelectedColor = null;
        Dispatcher.UIThread.RunJobs();
        Assert.True(picker.FindControl<Ellipse>("NoColorRing")!.IsEffectivelyVisible);
        return Task.CompletedTask;
    });

    // ── Both dialogs use it ─────────────────────────────────────────────────────

    private static async Task<(AddEditTransactionView View, AddEditTransactionViewModel Vm)> ShowTransactionDialogAsync(Transaction? edit = null)
    {
        var vm = new AddEditTransactionViewModel(
            Guid.NewGuid(), "EUR", () => { }, new FakeTransactionAgent(), new FakeCurrencyAgent([Eur]), editTransaction: edit);
        await vm.LoadAsync();
        vm.IsDetailsExpanded = true;
        var view = new AddEditTransactionView { DataContext = vm };
        new Window { Content = view, Width = 600, Height = 1100 }.Show();
        Dispatcher.UIThread.RunJobs();
        return (view, vm);
    }

    private static AddEditAccountView ShowAccountDialog(TestDatabase db, Account? edit, out AddEditAccountViewModel vm)
    {
        vm = new AddEditAccountViewModel(
            new AccountAgent(new AccountRepository(db.Context)),
            new AccountGroupAgent(new AccountGroupRepository(db.Context)),
            () => { }, [], [Eur], edit);
        var view = new AddEditAccountView { DataContext = vm };
        new Window { Content = view, Width = 600, Height = 1100 }.Show();
        Dispatcher.UIThread.RunJobs();
        return view;
    }

    [Fact]
    public Task BothDialogs_ShowTheSameComponent_WithTheSamePalette() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (transactionView, _) = await ShowTransactionDialogAsync();
        var accountView = ShowAccountDialog(db, null, out _);

        var transactionPicker = transactionView.FindControl<ColorPicker>("TransactionColorPicker")!;
        var accountPicker     = accountView.FindControl<ColorPicker>("AccountColorPicker")!;

        foreach (var picker in new[] { transactionPicker, accountPicker })
        {
            Assert.Equal(ColorPalette.Colors.Count + 1, Circles(picker).Count);
            Assert.All(ColorPalette.Colors, hex => Assert.NotNull(CircleOf(picker, hex)));
        }
    });

    [Fact]
    public Task TransactionDialog_PickingAColour_SetsTheViewModelColour_AndNoColourClearsIt() => UiTest.Run(async () =>
    {
        var (view, vm) = await ShowTransactionDialogAsync();
        var picker = view.FindControl<ColorPicker>("TransactionColorPicker")!;

        Click(CircleOf(picker, "#3ECFB2"));
        Assert.Equal("#3ECFB2", vm.Color);

        Click(picker.FindControl<Button>("NoColorButton")!);
        Assert.Null(vm.Color);
    });

    [Fact]
    public Task TransactionDialog_ShowsTheColourOfAnEditedTransaction_AndFollowsTheViewModel() => UiTest.Run(async () =>
    {
        var tx = new Transaction
        {
            Id = Guid.NewGuid(), AccountId = Guid.NewGuid(), Type = TransactionType.Expense, Amount = 10m, ConvertedAmount = 10m,
            Currency = Eur, AccountCurrencyCode = "EUR", ExchangeRate = 1m, IsDebit = true, Color = "#EF5350",
            TransactionDate = DateTimeOffset.UtcNow, CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow,
        };
        var (view, vm) = await ShowTransactionDialogAsync(tx);
        var picker = view.FindControl<ColorPicker>("TransactionColorPicker")!;
        Assert.Equal("#EF5350", picker.SelectedColor);
        Assert.Single(VisibleRings(picker));

        vm.Color = null;
        Dispatcher.UIThread.RunJobs();

        Assert.Null(picker.SelectedColor);
        Assert.True(picker.FindControl<Ellipse>("NoColorRing")!.IsEffectivelyVisible);
    });

    [Fact]
    public Task AccountDialog_PickingAColour_SetsTheViewModelColour_AndNoColourClearsIt() => UiTest.Run(() =>
    {
        using var db = new TestDatabase();
        var view   = ShowAccountDialog(db, null, out var vm);
        var picker = view.FindControl<ColorPicker>("AccountColorPicker")!;

        Click(CircleOf(picker, "#C96FDD"));
        Assert.Equal("#C96FDD", vm.Color);

        Click(picker.FindControl<Button>("NoColorButton")!);
        Assert.Null(vm.Color);
        return Task.CompletedTask;
    });

    [Fact]
    public Task AccountDialog_ShowsTheColourOfAnEditedAccount() => UiTest.Run(() =>
    {
        using var db = new TestDatabase();
        var account = new Account { Id = db.AccountId, Name = "Main", Currency = Eur, Color = "#5B8CF5" };
        var view   = ShowAccountDialog(db, account, out _);
        var picker = view.FindControl<ColorPicker>("AccountColorPicker")!;

        Assert.Equal("#5B8CF5", picker.SelectedColor);
        Assert.Single(VisibleRings(picker));
        return Task.CompletedTask;
    });
}
