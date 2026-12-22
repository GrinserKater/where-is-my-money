using System.Globalization;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.ViewModels.Reports;

namespace WhereIsMyMoney.Desktop.Tests.Reports;

/// <summary>The report "Drain vs Gain" (#96) in the window: opening it, what it shows from the database, what it shares with the other reports.</summary>
public class DrainVsGainWindowTests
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
    public async Task OpeningTheReport_ShowsTheSpendingAndTheIncomeStoredInTheDatabase()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        await db.AddTransactionAsync();   // 10 EUR spent
        await db.AddIncomeAsync();        // 10 EUR received
        await db.AddIncomeAsync();        // and 10 more

        await vm.OpenDrainVsGainCommand.ExecuteAsync(null);

        var report = Assert.IsType<DrainVsGainViewModel>(vm.CurrentPage);
        var eur    = Assert.Single(report.Balances);
        Assert.Equal("EUR", eur.CurrencyCode);
        Assert.Equal(Money(10m), eur.SpentDisplay);
        Assert.Equal(Money(20m), eur.ReceivedDisplay);
        Assert.Equal("+" + Money(10m), eur.DifferenceDisplay);
    }

    [Fact]
    public async Task WithNothingInTheDatabase_TheReportIsEmpty()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;

        await vm.OpenDrainVsGainCommand.ExecuteAsync(null);

        var report = Assert.IsType<DrainVsGainViewModel>(vm.CurrentPage);
        Assert.True(report.IsEmpty);
    }

    [Fact]
    public async Task OpeningTheReport_OpensNoAccount()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        var row = vm.Groups.SelectMany(g => g.Accounts).Single(r => r.Id == db.AccountId);
        await vm.SelectAccountCommand.ExecuteAsync(row);
        Assert.True(row.IsSelected);

        await vm.OpenDrainVsGainCommand.ExecuteAsync(null);

        Assert.Null(vm.SelectedAccount);
        Assert.All(vm.Groups.SelectMany(g => g.Accounts), r => Assert.False(r.IsSelected));
    }

    [Fact]
    public async Task SelectingAnAccount_LeavesTheReport()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        await vm.OpenDrainVsGainCommand.ExecuteAsync(null);

        await vm.SelectAccountCommand.ExecuteAsync(vm.Groups.SelectMany(g => g.Accounts).Single(r => r.Id == db.AccountId));

        Assert.IsType<TransactionListViewModel>(vm.CurrentPage);
    }

    [Fact]
    public async Task TheReportCannotBeOpened_WhileADialogIsOpen_AndTheMenuItemIsToldWhenItChanges()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        var told = 0;
        vm.OpenDrainVsGainCommand.CanExecuteChanged += (_, _) => told++;
        Assert.True(vm.OpenDrainVsGainCommand.CanExecute(null));

        vm.ActiveOverlay = new AboutViewModel(() => { });
        Assert.False(vm.OpenDrainVsGainCommand.CanExecute(null));
        var afterOpening = told;
        Assert.True(afterOpening > 0);

        vm.ActiveOverlay = null;
        Assert.True(vm.OpenDrainVsGainCommand.CanExecute(null));
        Assert.True(told > afterOpening);
    }

    [Fact]
    public async Task TheReport_SharesThePeriodAndTheFiltersWithTheOtherReports()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);
        var first = Assert.IsType<DrainByCategoryViewModel>(vm.CurrentPage);

        await vm.OpenDrainVsGainCommand.ExecuteAsync(null);
        var second = Assert.IsType<DrainVsGainViewModel>(vm.CurrentPage);

        Assert.Same(first.Filters, second.Filters);
        Assert.Same(first.Period, second.Period);
    }

    [Fact]
    public async Task TheChosenFilters_StayWhenTheReportIsOpened_AndNarrowIt()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        var food = await db.AddCategoryAsync("Food");
        await db.AddTransactionAsync(categoryId: food.Id);
        await db.AddTransactionAsync();
        await db.AddIncomeAsync(categoryId: food.Id);
        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);
        var first = Assert.IsType<DrainByCategoryViewModel>(vm.CurrentPage);
        first.Filters.Categories.Single(c => c.Id == food.Id).IsChecked = true;
        await first.ReloadTask;

        await vm.OpenDrainVsGainCommand.ExecuteAsync(null);

        var report = Assert.IsType<DrainVsGainViewModel>(vm.CurrentPage);
        var eur    = Assert.Single(report.Balances);
        Assert.Equal(Money(10m), eur.SpentDisplay);      // only the expense in Food
        Assert.Equal(Money(10m), eur.ReceivedDisplay);
    }

    [Fact]
    public async Task TheOpenReport_OffersTheFiltersOfTheDatabase()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        await db.AddCategoryAsync("Food");
        await db.AddTagAsync("work");

        await vm.OpenDrainVsGainCommand.ExecuteAsync(null);

        var report = Assert.IsType<DrainVsGainViewModel>(vm.CurrentPage);
        Assert.Equal(["Food"], report.Filters.Categories.Select(c => c.Name));
        Assert.Equal(["work"], report.Filters.Tags.Select(t => t.Name));
        Assert.Equal(2, report.Filters.Accounts.Count);
    }

    [Fact]
    public async Task TheOpenReport_IsReloaded_WhenTheAccountsAreReloaded()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        await vm.OpenDrainVsGainCommand.ExecuteAsync(null);
        var report = (DrainVsGainViewModel)vm.CurrentPage!;
        Assert.True(report.IsEmpty);

        await db.AddTransactionAsync();
        await vm.LoadAsync();

        Assert.False(report.IsEmpty);
        Assert.Single(report.Balances);
    }
}
