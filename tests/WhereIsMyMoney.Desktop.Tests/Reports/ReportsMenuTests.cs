using System.Globalization;
using Avalonia.Controls;
using Avalonia.Threading;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.ViewModels.Reports;
using WhereIsMyMoney.Desktop.Views;

namespace WhereIsMyMoney.Desktop.Tests.Reports;

/// <summary>The "Reports" item of the application menu, and what opening a report does to the rest of the window (#84, #85).</summary>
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
    public Task TheApplicationMenu_HasReportsDrainGainAndDrainVsGain_AfterAccountAndEdit() => UiTest.Run(async () =>
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        var window = new MainWindow { DataContext = vm };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var menu = NativeMenu.GetMenu(window)!.Items.OfType<NativeMenuItem>().ToList();

        Assert.Equal(["Account", "Edit", "Reports"], menu.Select(i => i.Header ?? "").ToArray());
        var groups = menu.Single(i => i.Header == "Reports").Menu!.Items.OfType<NativeMenuItem>().ToList();
        Assert.Equal(["Drain", "Gain", "Drain vs Gain"], groups.Select(i => i.Header ?? "").ToArray());
        Assert.All(groups.Take(2), g => Assert.Null(g.Command));  // a submenu opens nothing itself
        Assert.Same(vm.OpenDrainVsGainCommand, groups[2].Command);
        Assert.Null(groups[2].Menu);                              // an item of its own, not a submenu
        var drain = groups[0].Menu!.Items.OfType<NativeMenuItem>().ToList();
        Assert.Equal(["By category", "By place"], drain.Select(i => i.Header ?? "").ToArray());
        Assert.Same(vm.OpenDrainByCategoryCommand, drain[0].Command);
        Assert.Same(vm.OpenDrainByPlaceCommand,    drain[1].Command);
        var gain = groups[1].Menu!.Items.OfType<NativeMenuItem>().ToList();
        Assert.Equal(["By category", "By payer"], gain.Select(i => i.Header ?? "").ToArray());
        Assert.Same(vm.OpenGainByCategoryCommand, gain[0].Command);
        Assert.Same(vm.OpenGainByPayerCommand,    gain[1].Command);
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

        var report = Assert.IsType<DrainByCategoryViewModel>(vm.CurrentPage);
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
        Assert.True(((DrainByCategoryViewModel)vm.CurrentPage!).IsEmpty);

        await db.AddTransactionAsync();
        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);

        Assert.Equal(Money(10m), ((DrainByCategoryViewModel)vm.CurrentPage!).Currencies[0].TotalDisplay);
    }

    [Fact]
    public async Task TheOpenReport_IsReloaded_WhenTheAccountsAreReloaded_AfterAnImportOrADeletion()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);
        var report = (DrainByCategoryViewModel)vm.CurrentPage!;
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
        var report = (DrainByCategoryViewModel)vm.CurrentPage!;
        Assert.Equal(["Cars → Fuel"], report.Currencies[0].Rows.Select(r => r.Name).ToArray());

        report.GroupSubcategories = true;
        await report.ReloadTask;

        Assert.Equal(["Cars"], report.Currencies[0].Rows.Select(r => r.Name).ToArray());
    }

    // ── The report by place (#85) ───────────────────────────────────────────────────────

    [Fact]
    public async Task OpeningTheReportByPlace_ShowsTheSpendingAtEachCounterpartyStoredInTheDatabase()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        var lidl = await db.AddCounterpartyAsync("Lidl");
        await db.AddTransactionAsync(counterpartyId: lidl.Id);
        await db.AddTransactionAsync();

        await vm.OpenDrainByPlaceCommand.ExecuteAsync(null);

        var report = Assert.IsType<DrainByPlaceViewModel>(vm.CurrentPage);
        var eur    = Assert.Single(report.Currencies);
        Assert.Equal(Money(20m), eur.TotalDisplay);
        Assert.Equal(["Lidl", "No payee"], eur.Rows.Select(r => r.Name).ToArray());
    }

    [Fact]
    public async Task OpeningTheReportByPlace_OpensNoAccount_AndTheSearchOfTheListSurvives()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        var row = RowOf(vm, db.AccountId);
        await vm.SelectAccountCommand.ExecuteAsync(row);
        ((TransactionListViewModel)vm.CurrentPage!).SearchText = "dinner";

        await vm.OpenDrainByPlaceCommand.ExecuteAsync(null);

        Assert.Null(vm.SelectedAccount);
        Assert.False(row.IsSelected);
        await vm.SelectAccountCommand.ExecuteAsync(RowOf(vm, db.SecondAccountId));
        Assert.Equal("dinner", ((TransactionListViewModel)vm.CurrentPage!).SearchText);
    }

    [Fact]
    public async Task TheReportByPlaceCannotBeOpened_WhileADialogIsOpen_AndTheMenuItemIsToldWhenItChanges()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        var told = 0;
        vm.OpenDrainByPlaceCommand.CanExecuteChanged += (_, _) => told++;
        Assert.True(vm.OpenDrainByPlaceCommand.CanExecute(null));

        vm.ActiveOverlay = new AboutViewModel(() => { });
        Assert.False(vm.OpenDrainByPlaceCommand.CanExecute(null));
        var afterOpening = told;
        Assert.True(afterOpening > 0);

        vm.ActiveOverlay = null;
        Assert.True(vm.OpenDrainByPlaceCommand.CanExecute(null));
        Assert.True(told > afterOpening);
    }

    [Fact]
    public async Task TheOpenReportByPlace_IsReloaded_WhenTheAccountsAreReloaded()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        await vm.OpenDrainByPlaceCommand.ExecuteAsync(null);
        var report = (DrainByPlaceViewModel)vm.CurrentPage!;
        Assert.True(report.IsEmpty);

        await db.AddTransactionAsync();
        await vm.LoadAsync();

        Assert.Same(report, vm.CurrentPage);
        Assert.Equal(Money(10m), report.Currencies[0].TotalDisplay);
    }

    [Fact]
    public async Task OpeningOneReportAfterTheOther_ReplacesIt()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;

        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);
        Assert.IsType<DrainByCategoryViewModel>(vm.CurrentPage);
        await vm.OpenDrainByPlaceCommand.ExecuteAsync(null);
        Assert.IsType<DrainByPlaceViewModel>(vm.CurrentPage);
        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);
        Assert.IsType<DrainByCategoryViewModel>(vm.CurrentPage);
    }
}

public class GainMenuTests
{
    private static async Task<(MainViewModel Vm, TestDatabase Db)> CreateAsync()
    {
        var db = new TestDatabase();
        var vm = db.CreateMainViewModel();
        await vm.LoadAsync();
        return (vm, db);
    }

    private static string Money(decimal amount) => amount.ToString("N2", CultureInfo.CurrentCulture);

    [Fact]
    public async Task OpeningTheReport_ShowsTheIncomeStoredInTheDatabase_NotTheExpenses()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        var salary = await db.AddCategoryAsync("Salary");
        var food   = await db.AddCategoryAsync("Food");
        await db.AddIncomeAsync(categoryId: salary.Id);
        await db.AddTransactionAsync(categoryId: food.Id);

        await vm.OpenGainByCategoryCommand.ExecuteAsync(null);

        var report = Assert.IsType<GainByCategoryViewModel>(vm.CurrentPage);
        var eur    = Assert.Single(report.Currencies);
        Assert.Equal(Money(10m), eur.TotalDisplay);
        Assert.Equal(["Salary"], eur.Rows.Select(r => r.Name).ToArray());
    }

    [Fact]
    public async Task TheReportOfDrain_DoesNotShowTheIncome()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        await db.AddIncomeAsync();

        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);

        Assert.True(((DrainByCategoryViewModel)vm.CurrentPage!).IsEmpty);
    }

    [Fact]
    public async Task OpeningTheReport_OpensNoAccount_AndTheSearchOfTheListSurvives()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        var row = vm.Groups.SelectMany(g => g.Accounts).Single(r => r.Id == db.AccountId);
        await vm.SelectAccountCommand.ExecuteAsync(row);
        ((TransactionListViewModel)vm.CurrentPage!).SearchText = "dinner";

        await vm.OpenGainByCategoryCommand.ExecuteAsync(null);

        Assert.Null(vm.SelectedAccount);
        Assert.False(row.IsSelected);
        var second = vm.Groups.SelectMany(g => g.Accounts).Single(r => r.Id == db.SecondAccountId);
        await vm.SelectAccountCommand.ExecuteAsync(second);
        Assert.Equal("dinner", ((TransactionListViewModel)vm.CurrentPage!).SearchText);
    }

    [Fact]
    public async Task TheReportCannotBeOpened_WhileADialogIsOpen_AndTheMenuItemIsToldWhenItChanges()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        var told = 0;
        vm.OpenGainByCategoryCommand.CanExecuteChanged += (_, _) => told++;
        Assert.True(vm.OpenGainByCategoryCommand.CanExecute(null));

        vm.ActiveOverlay = new AboutViewModel(() => { });
        Assert.False(vm.OpenGainByCategoryCommand.CanExecute(null));
        var afterOpening = told;
        Assert.True(afterOpening > 0);

        vm.ActiveOverlay = null;
        Assert.True(vm.OpenGainByCategoryCommand.CanExecute(null));
        Assert.True(told > afterOpening);
    }

    [Fact]
    public async Task TheOpenReport_IsReloaded_WhenTheAccountsAreReloaded()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        await vm.OpenGainByCategoryCommand.ExecuteAsync(null);
        var report = (GainByCategoryViewModel)vm.CurrentPage!;
        Assert.True(report.IsEmpty);

        await db.AddIncomeAsync();
        await vm.LoadAsync();

        Assert.Same(report, vm.CurrentPage);
        Assert.Equal(Money(10m), report.Currencies[0].TotalDisplay);
    }

    [Fact]
    public async Task TheReport_IsGroupedAsTheCheckboxSays()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        var work = await db.AddCategoryAsync("Work");
        var bonus = await db.AddCategoryAsync("Bonus", work.Id);
        await db.AddIncomeAsync(categoryId: bonus.Id);
        await vm.OpenGainByCategoryCommand.ExecuteAsync(null);
        var report = (GainByCategoryViewModel)vm.CurrentPage!;
        Assert.Equal(["Work → Bonus"], report.Currencies[0].Rows.Select(r => r.Name).ToArray());

        report.GroupSubcategories = true;
        await report.ReloadTask;

        Assert.Equal(["Work"], report.Currencies[0].Rows.Select(r => r.Name).ToArray());
    }

    [Fact]
    public async Task OpeningOneReportAfterTheOther_ReplacesIt()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;

        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);
        await vm.OpenGainByCategoryCommand.ExecuteAsync(null);
        Assert.IsType<GainByCategoryViewModel>(vm.CurrentPage);
        await vm.OpenDrainByPlaceCommand.ExecuteAsync(null);
        Assert.IsType<DrainByPlaceViewModel>(vm.CurrentPage);
        await vm.OpenGainByCategoryCommand.ExecuteAsync(null);
        Assert.IsType<GainByCategoryViewModel>(vm.CurrentPage);
    }

    // ── The report by payer (#94) ───────────────────────────────────────────────────────

    [Fact]
    public async Task OpeningTheReportByPayer_ShowsTheIncomeFromEachCounterpartyStoredInTheDatabase_NotTheSpending()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        var acme = await db.AddCounterpartyAsync("Acme", CounterpartyKind.Payer);
        var lidl = await db.AddCounterpartyAsync("Lidl");
        await db.AddIncomeAsync(counterpartyId: acme.Id);
        await db.AddIncomeAsync();
        await db.AddTransactionAsync(counterpartyId: lidl.Id);

        await vm.OpenGainByPayerCommand.ExecuteAsync(null);

        var report = Assert.IsType<GainByPayerViewModel>(vm.CurrentPage);
        var eur    = Assert.Single(report.Currencies);
        Assert.Equal(Money(20m), eur.TotalDisplay);
        Assert.Equal(["Acme", "No payer"], eur.Rows.Select(r => r.Name).ToArray());
    }

    [Fact]
    public async Task TheReportOfDrainByPlace_DoesNotShowTheIncome()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        var acme = await db.AddCounterpartyAsync("Acme", CounterpartyKind.Payer);
        await db.AddIncomeAsync(counterpartyId: acme.Id);

        await vm.OpenDrainByPlaceCommand.ExecuteAsync(null);

        Assert.True(((DrainByPlaceViewModel)vm.CurrentPage!).IsEmpty);
    }

    [Fact]
    public async Task OpeningTheReportByPayer_OpensNoAccount_AndTheSearchOfTheListSurvives()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        var row = vm.Groups.SelectMany(g => g.Accounts).Single(r => r.Id == db.AccountId);
        await vm.SelectAccountCommand.ExecuteAsync(row);
        ((TransactionListViewModel)vm.CurrentPage!).SearchText = "dinner";

        await vm.OpenGainByPayerCommand.ExecuteAsync(null);

        Assert.Null(vm.SelectedAccount);
        Assert.False(row.IsSelected);
        var second = vm.Groups.SelectMany(g => g.Accounts).Single(r => r.Id == db.SecondAccountId);
        await vm.SelectAccountCommand.ExecuteAsync(second);
        Assert.Equal("dinner", ((TransactionListViewModel)vm.CurrentPage!).SearchText);
    }

    [Fact]
    public async Task TheReportByPayerCannotBeOpened_WhileADialogIsOpen_AndTheMenuItemIsToldWhenItChanges()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        var told = 0;
        vm.OpenGainByPayerCommand.CanExecuteChanged += (_, _) => told++;
        Assert.True(vm.OpenGainByPayerCommand.CanExecute(null));

        vm.ActiveOverlay = new AboutViewModel(() => { });
        Assert.False(vm.OpenGainByPayerCommand.CanExecute(null));
        var afterOpening = told;
        Assert.True(afterOpening > 0);

        vm.ActiveOverlay = null;
        Assert.True(vm.OpenGainByPayerCommand.CanExecute(null));
        Assert.True(told > afterOpening);
    }

    [Fact]
    public async Task TheOpenReportByPayer_IsReloaded_WhenTheAccountsAreReloaded()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        await vm.OpenGainByPayerCommand.ExecuteAsync(null);
        var report = (GainByPayerViewModel)vm.CurrentPage!;
        Assert.True(report.IsEmpty);

        await db.AddIncomeAsync();
        await vm.LoadAsync();

        Assert.Same(report, vm.CurrentPage);
        Assert.Equal(Money(10m), report.Currencies[0].TotalDisplay);
    }

    [Fact]
    public async Task EveryReportReplacesTheOneThatWasOpen()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;

        await vm.OpenGainByPayerCommand.ExecuteAsync(null);
        Assert.IsType<GainByPayerViewModel>(vm.CurrentPage);
        await vm.OpenGainByCategoryCommand.ExecuteAsync(null);
        Assert.IsType<GainByCategoryViewModel>(vm.CurrentPage);
        await vm.OpenDrainByPlaceCommand.ExecuteAsync(null);
        Assert.IsType<DrainByPlaceViewModel>(vm.CurrentPage);
        await vm.OpenGainByPayerCommand.ExecuteAsync(null);
        Assert.IsType<GainByPayerViewModel>(vm.CurrentPage);
    }
}
