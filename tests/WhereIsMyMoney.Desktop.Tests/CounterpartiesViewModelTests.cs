using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;

namespace WhereIsMyMoney.Desktop.Tests;

public class CounterpartiesViewModelTests
{
    private static async Task<(CounterpartiesViewModel Vm, TestDatabase Db)> CreateAsync(Action? onClose = null)
    {
        var db = new TestDatabase();
        await db.AddCounterpartyAsync("Shop");
        await db.AddCounterpartyAsync("Employer", CounterpartyKind.Payer);

        var vm = new CounterpartiesViewModel(db.Counterparties, onClose ?? (() => { }));
        await vm.LoadAsync();
        return (vm, db);
    }

    [Fact]
    public async Task Title_IsCounterparties_AndPayeesTabIsSelectedFirst()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;

        Assert.Equal("Counterparties", vm.Title);
        Assert.Equal(CounterpartyKind.Payee, vm.SelectedKind);
        Assert.Same(vm.Payees, vm.SelectedList);
    }

    [Fact]
    public async Task LoadAsync_FillsBothLists_EachWithItsOwnKind()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;

        Assert.Equal(["Shop"], vm.Payees.Items.Select(r => r.Name));
        Assert.Equal(["Employer"], vm.Payers.Items.Select(r => r.Name));
    }

    [Fact]
    public async Task ShowPayersAndShowPayees_SwitchTheSelectedList()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;

        vm.ShowPayersCommand.Execute(null);
        Assert.Equal(CounterpartyKind.Payer, vm.SelectedKind);
        Assert.Same(vm.Payers, vm.SelectedList);

        vm.ShowPayeesCommand.Execute(null);
        Assert.Same(vm.Payees, vm.SelectedList);
    }

    [Fact]
    public async Task SwitchingTab_RaisesChangeNotificationsForTheListAndTheTabColors()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.ShowPayersCommand.Execute(null);

        Assert.Contains(nameof(CounterpartiesViewModel.SelectedList), changed);
        Assert.Contains(nameof(CounterpartiesViewModel.PayeesTabBackground), changed);
        Assert.Contains(nameof(CounterpartiesViewModel.PayersTabBackground), changed);
    }

    [Fact]
    public async Task TabColors_HighlightOnlyTheSelectedTab()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;

        Assert.NotEqual(vm.PayeesTabBackground, vm.PayersTabBackground);
        var payeesActive = vm.PayeesTabBackground;

        vm.ShowPayersCommand.Execute(null);

        Assert.Equal(payeesActive, vm.PayersTabBackground);
        Assert.NotEqual(payeesActive, vm.PayeesTabBackground);
    }

    [Fact]
    public async Task SwitchingTab_DiscardsTheUnfinishedAddFormOfTheTabItLeaves()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        vm.Payees.StartAddCommand.Execute(null);
        vm.Payees.NewName = "Draft";

        vm.ShowPayersCommand.Execute(null);

        Assert.False(vm.Payees.IsAdding);
        Assert.Equal(string.Empty, vm.Payees.NewName);
    }

    [Fact]
    public async Task SwitchingTab_CancelsRowEditAndClearsTheErrorOfTheTabItLeaves()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        var row = vm.Payees.Items.Single();
        row.StartEditCommand!.Execute(null);
        row.PendingName = "Changed";
        vm.Payees.StartAddCommand.Execute(null);
        vm.Payees.NewName = "Shop";
        await vm.Payees.ConfirmAddCommand.ExecuteAsync(null);
        Assert.NotNull(vm.Payees.Error);

        vm.ShowPayersCommand.Execute(null);

        Assert.False(row.IsEditing);
        Assert.Equal("Shop", row.PendingName);
        Assert.Null(vm.Payees.Error);
    }

    [Fact]
    public async Task SwitchingToTheAlreadySelectedTab_KeepsTheUnfinishedAddForm()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        vm.Payees.StartAddCommand.Execute(null);
        vm.Payees.NewName = "Draft";

        vm.ShowPayeesCommand.Execute(null);

        Assert.True(vm.Payees.IsAdding);
        Assert.Equal("Draft", vm.Payees.NewName);
    }

    [Fact]
    public async Task AddingInOneTab_DoesNotAddToTheOther()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        vm.ShowPayersCommand.Execute(null);

        vm.Payers.StartAddCommand.Execute(null);
        vm.Payers.NewName = "Landlord";
        await vm.Payers.ConfirmAddCommand.ExecuteAsync(null);

        Assert.Contains(vm.Payers.Items, r => r.Name == "Landlord");
        Assert.DoesNotContain(vm.Payees.Items, r => r.Name == "Landlord");
    }

    [Fact]
    public async Task CloseCommand_InvokesTheCloseCallback()
    {
        var closed = 0;
        var (vm, db) = await CreateAsync(() => closed++);
        using var _ = db;

        vm.CloseCommand.Execute(null);

        Assert.Equal(1, closed);
    }
}
