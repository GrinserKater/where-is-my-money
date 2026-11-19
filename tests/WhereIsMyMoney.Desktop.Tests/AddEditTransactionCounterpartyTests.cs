using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;

namespace WhereIsMyMoney.Desktop.Tests;

public class AddEditTransactionCounterpartyTests
{
    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };

    private static Counterparty Party(string name, CounterpartyKind kind, bool archived = false) => new()
    {
        Id         = Guid.CreateVersion7(),
        Name       = name,
        Kind       = kind,
        IsArchived = archived,
    };

    private static Transaction BuildTransaction(TransactionType type, Guid? counterpartyId) => new()
    {
        Id                  = Guid.NewGuid(),
        AccountId           = Guid.NewGuid(),
        Type                = type,
        Amount              = 100m,
        ConvertedAmount     = 100m,
        Currency            = Eur,
        AccountCurrencyCode = "EUR",
        ExchangeRate        = 1m,
        CounterpartyId      = counterpartyId,
        IsDebit             = type == TransactionType.Expense,
        TransactionDate     = new DateTimeOffset(2026, 11, 1, 10, 30, 0, TimeSpan.Zero),
        CreatedAt           = DateTimeOffset.UtcNow,
        UpdatedAt           = DateTimeOffset.UtcNow,
    };

    private static AddEditTransactionViewModel CreateNew(
        FakeCounterpartyAgent counterparties, FakeTransactionAgent? transactions = null) =>
        new(Guid.NewGuid(), "EUR", () => { }, transactions ?? new FakeTransactionAgent(),
            new FakeCurrencyAgent([Eur]), counterpartyAgent: counterparties);

    private static AddEditTransactionViewModel CreateEdit(
        Transaction tx, FakeCounterpartyAgent counterparties, FakeTransactionAgent? transactions = null) =>
        new(tx.AccountId, "EUR", () => { }, transactions ?? new FakeTransactionAgent(),
            new FakeCurrencyAgent([Eur]), editTransaction: tx, counterpartyAgent: counterparties);

    private static readonly Counterparty Shop     = Party("Shop", CounterpartyKind.Payee);
    private static readonly Counterparty Bakery   = Party("Bakery", CounterpartyKind.Payee);
    private static readonly Counterparty OldShop  = Party("Old shop", CounterpartyKind.Payee, archived: true);
    private static readonly Counterparty Employer = Party("Employer", CounterpartyKind.Payer);
    private static readonly Counterparty OldBoss  = Party("Old boss", CounterpartyKind.Payer, archived: true);

    private static FakeCounterpartyAgent Agent() => new([Shop, Bakery, OldShop, Employer, OldBoss]);

    [Fact]
    public Task NewExpense_ShowsPayeeLabel_AndOnlyActivePayees() => UiTest.Run(async () =>
    {
        var vm = CreateNew(Agent());

        await vm.LoadAsync();

        Assert.Equal("PAYEE", vm.CounterpartyLabel);
        Assert.Equal("Archived payee", vm.CounterpartyArchivedHint);
        Assert.Equal(["Bakery", "Shop"], vm.CounterpartyField.Items.Select(i => i.Name));
    });

    [Fact]
    public Task SwitchingToIncome_ShowsPayerLabel_AndOnlyActivePayers() => UiTest.Run(async () =>
    {
        var vm = CreateNew(Agent());
        await vm.LoadAsync();

        vm.SelectIncomeCommand.Execute(null);

        Assert.Equal("PAYER", vm.CounterpartyLabel);
        Assert.Equal("Archived payer", vm.CounterpartyArchivedHint);
        Assert.Equal(["Employer"], vm.CounterpartyField.Items.Select(i => i.Name));
    });

    [Fact]
    public Task SwitchingType_RaisesNotificationsForLabelAndHint() => UiTest.Run(async () =>
    {
        var vm = CreateNew(Agent());
        await vm.LoadAsync();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.SelectIncomeCommand.Execute(null);

        Assert.Contains(nameof(vm.CounterpartyLabel), changed);
        Assert.Contains(nameof(vm.CounterpartyArchivedHint), changed);
    });

    [Fact]
    public Task SwitchingType_ClearsThePickedOrTypedValue() => UiTest.Run(async () =>
    {
        var vm = CreateNew(Agent());
        await vm.LoadAsync();
        vm.CounterpartyField.Select(vm.CounterpartyField.Items.First(i => i.Name == "Shop"));

        vm.SelectIncomeCommand.Execute(null);

        Assert.Null(vm.CounterpartyField.SelectedItem);
        Assert.Equal(string.Empty, vm.CounterpartyField.Text);

        vm.CounterpartyField.Text = "Typed";
        vm.SelectExpenseCommand.Execute(null);

        Assert.Equal(string.Empty, vm.CounterpartyField.Text);
    });

    [Fact]
    public Task SwitchingType_DoesNotTouchTheCategoryField() => UiTest.Run(async () =>
    {
        var food = new Category { Id = Guid.CreateVersion7(), Name = "Food" };
        var vm = new AddEditTransactionViewModel(Guid.NewGuid(), "EUR", () => { }, new FakeTransactionAgent(),
            new FakeCurrencyAgent([Eur]), new FakeCategoryAgent([food]), counterpartyAgent: Agent());
        await vm.LoadAsync();
        vm.CategoryField.Select(vm.CategoryField.Items.Single());

        vm.SelectIncomeCommand.Execute(null);

        Assert.Equal("Food", vm.CategoryField.Text);
    });

    [Fact]
    public Task Edit_ShowsTheTransactionsCounterparty() => UiTest.Run(async () =>
    {
        var vm = CreateEdit(BuildTransaction(TransactionType.Expense, Shop.Id), Agent());

        await vm.LoadAsync();

        Assert.Equal(Shop.Id, vm.CounterpartyField.SelectedItem?.Id);
        Assert.Equal("Shop", vm.CounterpartyField.Text);
        Assert.True(vm.IsDetailsExpanded);
    });

    [Fact]
    public Task Edit_GoingBackToTheOriginalType_RestoresTheOriginalValue() => UiTest.Run(async () =>
    {
        var vm = CreateEdit(BuildTransaction(TransactionType.Expense, Shop.Id), Agent());
        await vm.LoadAsync();

        vm.SelectIncomeCommand.Execute(null);
        Assert.Equal(string.Empty, vm.CounterpartyField.Text);

        vm.SelectExpenseCommand.Execute(null);

        Assert.Equal(Shop.Id, vm.CounterpartyField.SelectedItem?.Id);
        Assert.Equal("Shop", vm.CounterpartyField.Text);
    });

    [Fact]
    public Task Edit_OfAnIncome_RestoresThePayerOnlyForIncome() => UiTest.Run(async () =>
    {
        var vm = CreateEdit(BuildTransaction(TransactionType.Income, Employer.Id), Agent());
        await vm.LoadAsync();
        Assert.Equal("Employer", vm.CounterpartyField.Text);

        vm.SelectExpenseCommand.Execute(null);
        Assert.Equal(string.Empty, vm.CounterpartyField.Text);

        vm.SelectIncomeCommand.Execute(null);
        Assert.Equal("Employer", vm.CounterpartyField.Text);
    });

    [Fact]
    public Task Edit_WithAnArchivedCounterparty_KeepsItOnTheList_AndShowsTheHint() => UiTest.Run(async () =>
    {
        var vm = CreateEdit(BuildTransaction(TransactionType.Expense, OldShop.Id), Agent());

        await vm.LoadAsync();

        Assert.Contains(vm.CounterpartyField.Items, i => i.Id == OldShop.Id && i.IsArchived);
        Assert.Equal(OldShop.Id, vm.CounterpartyField.SelectedItem?.Id);
        Assert.True(vm.CounterpartyField.IsTextArchived);
    });

    [Fact]
    public Task Edit_WithAnArchivedCounterparty_RestoresItAfterSwitchingBack() => UiTest.Run(async () =>
    {
        var vm = CreateEdit(BuildTransaction(TransactionType.Expense, OldShop.Id), Agent());
        await vm.LoadAsync();

        vm.SelectIncomeCommand.Execute(null);
        Assert.DoesNotContain(vm.CounterpartyField.Items, i => i.Id == OldShop.Id);

        vm.SelectExpenseCommand.Execute(null);

        Assert.Equal(OldShop.Id, vm.CounterpartyField.SelectedItem?.Id);
        Assert.True(vm.CounterpartyField.IsTextArchived);
    });

    [Fact]
    public Task Edit_ChangingOnlyTheCounterparty_MakesTheTransactionSavable() => UiTest.Run(async () =>
    {
        var vm = CreateEdit(BuildTransaction(TransactionType.Expense, Shop.Id), Agent());
        await vm.LoadAsync();
        Assert.False(vm.SaveCommand.CanExecute(null));

        vm.CounterpartyField.Select(vm.CounterpartyField.Items.First(i => i.Name == "Bakery"));

        Assert.True(vm.SaveCommand.CanExecute(null));
    });

    [Fact]
    public Task Edit_ClearingTheCounterparty_MakesTheTransactionSavable() => UiTest.Run(async () =>
    {
        var vm = CreateEdit(BuildTransaction(TransactionType.Expense, Shop.Id), Agent());
        await vm.LoadAsync();

        vm.CounterpartyField.ClearCommand.Execute(null);

        Assert.True(vm.SaveCommand.CanExecute(null));
    });

    [Fact]
    public Task Save_WithANewName_CreatesAPayee_ForAnExpense() => UiTest.Run(async () =>
    {
        var counterparties = Agent();
        var transactions   = new FakeTransactionAgent();
        var vm = CreateNew(counterparties, transactions);
        await vm.LoadAsync();
        vm.AmountText = "10.00";
        vm.CounterpartyField.Text = "  Kiosk ";

        await vm.SaveCommand.ExecuteAsync(null);

        var created = Assert.Single(counterparties.Added);
        Assert.Equal("Kiosk", created.Name);
        Assert.Equal(CounterpartyKind.Payee, created.Kind);
        Assert.Equal(created.Id, Assert.Single(transactions.Added).CounterpartyId);
    });

    [Fact]
    public Task Save_WithANewName_CreatesAPayer_ForAnIncome() => UiTest.Run(async () =>
    {
        var counterparties = Agent();
        var transactions   = new FakeTransactionAgent();
        var vm = CreateNew(counterparties, transactions);
        await vm.LoadAsync();
        vm.SelectIncomeCommand.Execute(null);
        vm.AmountText = "10.00";
        vm.CounterpartyField.Text = "Landlord";

        await vm.SaveCommand.ExecuteAsync(null);

        var created = Assert.Single(counterparties.Added);
        Assert.Equal(CounterpartyKind.Payer, created.Kind);
        Assert.Equal(created.Id, Assert.Single(transactions.Added).CounterpartyId);
    });

    [Fact]
    public Task Save_WithAnExistingNameInOtherCase_ReusesTheEntry() => UiTest.Run(async () =>
    {
        var counterparties = Agent();
        var transactions   = new FakeTransactionAgent();
        var vm = CreateNew(counterparties, transactions);
        await vm.LoadAsync();
        vm.AmountText = "10.00";
        vm.CounterpartyField.Text = "sHoP";

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Empty(counterparties.Added);
        Assert.Equal(Shop.Id, Assert.Single(transactions.Added).CounterpartyId);
    });

    [Fact]
    public Task Save_WithAPickedEntry_UsesIt() => UiTest.Run(async () =>
    {
        var transactions = new FakeTransactionAgent();
        var vm = CreateNew(Agent(), transactions);
        await vm.LoadAsync();
        vm.AmountText = "10.00";
        vm.CounterpartyField.Select(vm.CounterpartyField.Items.First(i => i.Name == "Bakery"));

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal(Bakery.Id, Assert.Single(transactions.Added).CounterpartyId);
    });

    [Fact]
    public Task Save_WithAnEmptyField_StoresNoCounterparty() => UiTest.Run(async () =>
    {
        var counterparties = Agent();
        var transactions   = new FakeTransactionAgent();
        var vm = CreateNew(counterparties, transactions);
        await vm.LoadAsync();
        vm.AmountText = "10.00";

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Empty(counterparties.Added);
        Assert.Null(Assert.Single(transactions.Added).CounterpartyId);
    });

    [Theory]
    [InlineData(TransactionType.Expense, "old SHOP", "payee")]
    [InlineData(TransactionType.Income, "Old Boss", "payer")]
    public Task Save_IsBlocked_WhenTheNameBelongsToAnArchivedEntryOfTheSameKind(
        TransactionType type, string typed, string noun) => UiTest.Run(async () =>
    {
        var counterparties = Agent();
        var transactions   = new FakeTransactionAgent();
        var vm = CreateNew(counterparties, transactions);
        await vm.LoadAsync();
        if (type == TransactionType.Income) vm.SelectIncomeCommand.Execute(null);
        vm.AmountText = "10.00";
        vm.CounterpartyField.Text = typed;

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal($"A {noun} named \"{typed}\" is archived. Restore it in Counterparties first.", vm.SaveError);
        Assert.Empty(counterparties.Added);
        Assert.Empty(transactions.Added);
    });

    [Fact]
    public Task Save_AllowsANameThatIsArchivedOnlyInTheOtherList() => UiTest.Run(async () =>
    {
        var counterparties = Agent();
        var vm = CreateNew(counterparties);
        await vm.LoadAsync();
        vm.AmountText = "10.00";
        vm.CounterpartyField.Text = "Old boss";

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Null(vm.SaveError);
        Assert.Equal(CounterpartyKind.Payee, Assert.Single(counterparties.Added).Kind);
    });

    [Fact]
    public Task Edit_Save_KeepsTheArchivedCounterpartyOfTheTransaction() => UiTest.Run(async () =>
    {
        var transactions = new FakeTransactionAgent();
        var tx = BuildTransaction(TransactionType.Expense, OldShop.Id);
        var vm = CreateEdit(tx, Agent(), transactions);
        await vm.LoadAsync();
        vm.AmountText = "55.00";

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Null(vm.SaveError);
        Assert.Equal(OldShop.Id, Assert.Single(transactions.Updated).CounterpartyId);
    });

    [Fact]
    public Task CloseOpenSuggestions_ClosesWhicheverListIsOpen() => UiTest.Run(async () =>
    {
        var vm = CreateNew(Agent());
        await vm.LoadAsync();
        Assert.False(vm.CloseOpenSuggestions());

        vm.CounterpartyField.IsDropDownOpen = true;
        Assert.True(vm.CloseOpenSuggestions());
        Assert.False(vm.CounterpartyField.IsDropDownOpen);

        vm.CategoryField.IsDropDownOpen = true;
        Assert.True(vm.CloseOpenSuggestions());
        Assert.False(vm.CategoryField.IsDropDownOpen);
    });
}
