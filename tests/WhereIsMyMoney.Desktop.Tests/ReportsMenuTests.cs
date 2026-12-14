using System.Globalization;
using Avalonia.Controls;
using Avalonia.Threading;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>The "Reports" item of the application menu, and what opening the report does to the rest of the window (#84).</summary>
public class ReportsMenuTests
{
    private static async Task<(MainViewModel Vm, TestDatabase Db)> CreateAsync()
    {
        var db = new TestDatabase();
        var vm = db.CreateMainViewModel();
        await vm.LoadAsync();
        return (vm, db);
    }

    private static AccountRowViewModel RowOf(MainViewModel vm, Guid id) =>
        vm.Groups.SelectMany(g => g.Accounts).Concat(vm.HiddenAccounts).Concat(vm.ArchivedAccounts).Single(r => r.Id == id);

    private static string Money(decimal amount) => amount.ToString("N2", CultureInfo.CurrentCulture);

    // ── The menu ────────────────────────────────────────────────────────────────────────

    [Fact]
    public Task TheApplicationMenu_HasReportsDrainByCategory_AfterAccountAndEdit() => UiTest.Run(async () =>
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        var window = new MainWindow { DataContext = vm };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var menu = NativeMenu.GetMenu(window)!.Items.OfType<NativeMenuItem>().ToList();

        Assert.Equal(["Account", "Edit", "Reports"], menu.Select(i => i.Header ?? "").ToArray());
        var drain = Assert.Single(menu.Single(i => i.Header == "Reports").Menu!.Items.OfType<NativeMenuItem>());
        Assert.Equal("Drain", drain.Header);
        Assert.Null(drain.Command);                       // a submenu opens nothing itself
        var item = Assert.Single(drain.Menu!.Items.OfType<NativeMenuItem>());
        Assert.Equal("By category", item.Header);
        Assert.Same(vm.OpenDrainByCategoryCommand, item.Command);
    });

    // ── Opening the report ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task OpeningTheReport_ShowsTheSpendingStoredInTheDatabase()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        var food = await db.AddCategoryAsync("Food");
        await db.AddTransactionAsync(categoryId: food.Id);

        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);

        var report = Assert.IsType<ReportsViewModel>(vm.CurrentPage);
        var eur    = Assert.Single(report.Currencies);
        Assert.Equal("EUR", eur.CurrencyCode);
        Assert.Equal(Money(10m), eur.TotalDisplay);
        Assert.Equal(["Food"], eur.Rows.Select(r => r.Name).ToArray());
    }

    [Fact]
    public async Task OpeningTheReport_OpensNoAccount()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        var row = RowOf(vm, db.AccountId);
        await vm.SelectAccountCommand.ExecuteAsync(row);
        Assert.True(row.IsSelected);

        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);

        Assert.Null(vm.SelectedAccount);
        Assert.All(vm.Groups.SelectMany(g => g.Accounts), r => Assert.False(r.IsSelected));
    }

    [Fact]
    public async Task SelectingAnAccount_LeavesTheReport()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);

        await vm.SelectAccountCommand.ExecuteAsync(RowOf(vm, db.AccountId));

        Assert.IsType<TransactionListViewModel>(vm.CurrentPage);
        Assert.Equal(db.AccountId, vm.SelectedAccount!.Id);
    }

    [Fact]
    public async Task TheSearchOfTheTransactionList_SurvivesAVisitToTheReport()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        await vm.SelectAccountCommand.ExecuteAsync(RowOf(vm, db.AccountId));
        ((TransactionListViewModel)vm.CurrentPage!).SearchText = "dinner";

        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);
        await vm.SelectAccountCommand.ExecuteAsync(RowOf(vm, db.SecondAccountId));

        Assert.Equal("dinner", ((TransactionListViewModel)vm.CurrentPage!).SearchText);
    }

    [Fact]
    public async Task TheReportCannotBeOpened_WhileADialogIsOpen()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        Assert.True(vm.OpenDrainByCategoryCommand.CanExecute(null));

        vm.ActiveOverlay = new AboutViewModel(() => { });
        Assert.False(vm.OpenDrainByCategoryCommand.CanExecute(null));

        vm.ActiveOverlay = null;
        Assert.True(vm.OpenDrainByCategoryCommand.CanExecute(null));
    }

    [Fact]
    public async Task TheMenuItemIsToldWhenADialogOpensAndCloses()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        var told = 0;
        vm.OpenDrainByCategoryCommand.CanExecuteChanged += (_, _) => told++;

        vm.ActiveOverlay = new AboutViewModel(() => { });
        Assert.True(told > 0);
        var afterOpening = told;

        vm.ActiveOverlay = null;
        Assert.True(told > afterOpening);
    }

    [Fact]
    public async Task OpeningTheReportAgain_ShowsTheDataAsTheyAreNow()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);
        Assert.True(((ReportsViewModel)vm.CurrentPage!).IsEmpty);

        await db.AddTransactionAsync();
        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);

        Assert.Equal(Money(10m), ((ReportsViewModel)vm.CurrentPage!).Currencies[0].TotalDisplay);
    }

    [Fact]
    public async Task TheOpenReport_IsReloaded_WhenTheAccountsAreReloaded_AfterAnImportOrADeletion()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);
        var report = (ReportsViewModel)vm.CurrentPage!;
        Assert.True(report.IsEmpty);

        await db.AddTransactionAsync();
        await vm.LoadAsync();

        Assert.Same(report, vm.CurrentPage);
        Assert.Equal(Money(10m), report.Currencies[0].TotalDisplay);
    }

    [Fact]
    public async Task TheReport_IsGroupedAsTheCheckboxSays()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        var cars = await db.AddCategoryAsync("Cars");
        var fuel = await db.AddCategoryAsync("Fuel", cars.Id);
        await db.AddTransactionAsync(categoryId: fuel.Id);
        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);
        var report = (ReportsViewModel)vm.CurrentPage!;
        Assert.Equal(["Cars → Fuel"], report.Currencies[0].Rows.Select(r => r.Name).ToArray());

        report.GroupSubcategories = true;
        await report.ReloadTask;

        Assert.Equal(["Cars"], report.Currencies[0].Rows.Select(r => r.Name).ToArray());
    }
}
