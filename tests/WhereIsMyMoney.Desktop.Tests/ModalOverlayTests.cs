using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Threading;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>An open overlay (dialog or management window) is modal: nothing else may open or change anything.</summary>
public class ModalOverlayTests
{
    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };

    private static MainViewModel CreateMain(TestDatabase db) => new(
        new AccountAgent(new AccountRepository(db.Context)),
        new AccountGroupAgent(new AccountGroupRepository(db.Context)),
        new CurrencyAgent(new CurrencyRepository(db.Context)),
        db.Transactions, db.Categories, db.Counterparties, db.Tags);

    private static ICommand[] GuardedCommands(MainViewModel vm) =>
    [
        vm.OpenAddAccountCommand, vm.OpenCategoriesCommand, vm.OpenCounterpartiesCommand,
        vm.OpenTagsCommand, vm.UndoTransactionDeleteCommand, vm.ShowAboutCommand,
    ];

    private static ViewModelBase[] Overlays(TestDatabase db) =>
    [
        new CategoryManagementViewModel(db.Categories, () => { }),
        new CounterpartiesViewModel(db.Counterparties, () => { }),
        new TagManagementViewModel(db.Tags, () => { }),
        new AddEditTransactionViewModel(db.AccountId, "EUR", () => { }, db.Transactions, new FakeCurrencyAgent([Eur])),
        new ConfirmDeleteTransactionViewModel("10.00", "01.11.2026", () => { }, () => { }),
    ];

    [Fact]
    public Task WithoutAnOverlay_AllTheOpeningCommandsAreEnabled() => UiTest.Run(() =>
    {
        using var db = new TestDatabase();
        var vm = CreateMain(db);

        Assert.All(GuardedCommands(vm), c => Assert.True(c.CanExecute(null)));
        return Task.CompletedTask;
    });

    [Fact]
    public Task WithAnyOverlayOpen_TheOpeningCommandsAreDisabled() => UiTest.Run(() =>
    {
        using var db = new TestDatabase();
        foreach (var overlay in Overlays(db))
        {
            var vm = CreateMain(db);

            vm.ActiveOverlay = overlay;

            Assert.All(GuardedCommands(vm), c => Assert.False(c.CanExecute(null), overlay.GetType().Name));
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task ClosingTheOverlay_EnablesTheCommandsAgain() => UiTest.Run(() =>
    {
        using var db = new TestDatabase();
        var vm = CreateMain(db);
        vm.ActiveOverlay = Overlays(db)[3];

        vm.CloseOverlayCommand.Execute(null);

        Assert.Null(vm.ActiveOverlay);
        Assert.All(GuardedCommands(vm), c => Assert.True(c.CanExecute(null)));
        return Task.CompletedTask;
    });

    [Fact]
    public Task OpeningAndClosingAnOverlay_RaisesCanExecuteChanged_ForEveryGuardedCommand() => UiTest.Run(() =>
    {
        using var db = new TestDatabase();
        var vm = CreateMain(db);
        var raised = new Dictionary<ICommand, int>();
        foreach (var command in GuardedCommands(vm))
        {
            raised[command] = 0;
            var captured = command;
            command.CanExecuteChanged += (_, _) => raised[captured]++;
        }

        vm.ActiveOverlay = Overlays(db)[0];
        Assert.All(raised, pair => Assert.True(pair.Value >= 1));

        var afterOpen = raised.ToDictionary(p => p.Key, p => p.Value);
        vm.CloseOverlayCommand.Execute(null);
        Assert.All(raised, pair => Assert.True(pair.Value > afterOpen[pair.Key]));
        return Task.CompletedTask;
    });

    [Fact]
    public Task AnOpenTransactionDialog_KeepsItsUnsavedValues_WhenAMenuCommandIsTried() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var vm = CreateMain(db);
        var dialog = (AddEditTransactionViewModel)Overlays(db)[3];
        await dialog.LoadAsync();
        dialog.AmountText = "42.00";
        vm.ActiveOverlay = dialog;

        // A menu item or a shortcut only runs a command that reports CanExecute == true.
        foreach (var command in GuardedCommands(vm))
            if (command.CanExecute(null)) command.Execute(null);

        Assert.Same(dialog, vm.ActiveOverlay);
        Assert.Equal("42.00", dialog.AmountText);
    });

    [Fact]
    public Task TheMainLayout_IsDisabledWhileAnOverlayIsOpen_AndEnabledAfterwards() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var vm     = CreateMain(db);
        var window = new MainWindow { DataContext = vm };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var layout = window.FindControl<Grid>("MainLayout")!;
        Assert.True(layout.IsEffectivelyEnabled);

        vm.ActiveOverlay = Overlays(db)[0];
        Dispatcher.UIThread.RunJobs();
        Assert.False(layout.IsEffectivelyEnabled);

        vm.CloseOverlayCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(layout.IsEffectivelyEnabled);
        await Task.CompletedTask;
    });

    [Fact]
    public Task TheEditMenuItems_AreBoundToTheGuardedCommands() => UiTest.Run(() =>
    {
        using var db = new TestDatabase();
        var vm     = CreateMain(db);
        var window = new MainWindow { DataContext = vm };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var edit  = NativeMenu.GetMenu(window)!.Items.OfType<NativeMenuItem>().Single(i => i.Header == "Edit");
        var items = edit.Menu!.Items.OfType<NativeMenuItem>().ToList();

        Assert.Same(vm.OpenCategoriesCommand,     items.Single(i => i.Header == "Categories…").Command);
        Assert.Same(vm.OpenCounterpartiesCommand, items.Single(i => i.Header == "Counterparties…").Command);
        Assert.Same(vm.OpenTagsCommand,           items.Single(i => i.Header == "Tags…").Command);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheUndoShortcuts_AreBoundToTheGuardedCommand() => UiTest.Run(() =>
    {
        using var db = new TestDatabase();
        var vm     = CreateMain(db);
        var window = new MainWindow { DataContext = vm };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var undo = window.KeyBindings.Where(k => k.Gesture.Key == Avalonia.Input.Key.Z).ToList();

        Assert.Equal(2, undo.Count);
        Assert.All(undo, k => Assert.Same(vm.UndoTransactionDeleteCommand, k.Command));
        return Task.CompletedTask;
    });
}
