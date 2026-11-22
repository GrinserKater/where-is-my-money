using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>The transfer dialog against a real database: what is stored, and what is not.</summary>
public class AddEditTransactionTransferDataTests
{
    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };

    private static IReadOnlyList<AccountPickerItem> Accounts(TestDatabase db) =>
        [new(db.AccountId, "Main", "EUR"), new(db.SecondAccountId, "Savings", "EUR")];

    private static async Task<AddEditTransactionViewModel> OpenAsync(TestDatabase db, Action onClose)
    {
        var vm = new AddEditTransactionViewModel(
            db.AccountId, "EUR", onClose, db.Transactions, new FakeCurrencyAgent([Eur]),
            categoryAgent: db.Categories, counterpartyAgent: db.Counterparties, tagAgent: db.Tags,
            accountsProvider: () => Accounts(db));
        await vm.LoadAsync();
        return vm;
    }

    [Fact]
    public Task ATransfer_IsStoredAsTwoLinkedLegs_WithNoCategoryPayeeOrTags_AndNothingIsCreatedForThem() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var closed = 0;
        var vm = await OpenAsync(db, () => closed++);
        vm.AmountText = "25";
        vm.CategoryField.Text     = "Food";
        vm.CounterpartyField.Text = "Shop";
        vm.TagsField.Input.Text   = "holiday";
        vm.TagsField.Commit();
        vm.TagsField.Input.Text   = "pending";

        vm.SelectTransferCommand.Execute(null);
        vm.TargetAccount = vm.AvailableAccounts.Single(a => a.Id == db.SecondAccountId);
        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Null(vm.SaveError);
        Assert.Equal(1, closed);
        var stored = await db.Context.Set<TransactionEntity>().AsNoTracking().Include(t => t.TransactionTags).ToListAsync();
        Assert.Equal(2, stored.Count);
        Assert.All(stored, t =>
        {
            Assert.Equal("Transfer", t.Type);
            Assert.Null(t.CategoryId);
            Assert.Null(t.CounterpartyId);
            Assert.Empty(t.TransactionTags);
        });
        var debit  = stored.Single(t => t.IsDebit);
        var credit = stored.Single(t => !t.IsDebit);
        Assert.Equal((db.AccountId, credit.Id), (debit.AccountId, debit.LinkedTransactionId));
        Assert.Equal((db.SecondAccountId, debit.Id), (credit.AccountId, credit.LinkedTransactionId));
        Assert.Equal(0, await db.Context.Set<CategoryEntity>().CountAsync());
        Assert.Equal(0, await db.Context.Set<CounterpartyEntity>().CountAsync());
        Assert.Equal(0, await db.Context.Set<TagEntity>().CountAsync());
    });

    [Fact]
    public Task AnExpense_OfTheSameDialog_StillCreatesItsCategoryPayeeAndTags() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var vm = await OpenAsync(db, () => { });
        vm.AmountText = "25";
        vm.CategoryField.Text     = "Food";
        vm.CounterpartyField.Text = "Shop";
        vm.TagsField.Input.Text   = "holiday";
        vm.TagsField.Commit();

        vm.SelectTransferCommand.Execute(null);
        vm.SelectExpenseCommand.Execute(null);
        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal(1, await db.Context.Set<CategoryEntity>().CountAsync());
        Assert.Equal(1, await db.Context.Set<CounterpartyEntity>().CountAsync());
        Assert.Equal(1, await db.Context.Set<TagEntity>().CountAsync());
        var stored = await db.Context.Set<TransactionEntity>().AsNoTracking().Include(t => t.TransactionTags).SingleAsync();
        Assert.Equal("Expense", stored.Type);
        Assert.NotNull(stored.CategoryId);
        Assert.Single(stored.TransactionTags);
    });

    [Fact]
    public Task EditingATransfer_UpdatesBothStoredLegs() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var debit  = new Transaction { Id = Guid.CreateVersion7(), AccountId = db.AccountId, Type = TransactionType.Transfer, Amount = 10m, ConvertedAmount = 10m, Currency = Eur, AccountCurrencyCode = "EUR", ExchangeRate = 1m, IsDebit = true, TransactionDate = DateTimeOffset.UtcNow, CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow };
        var credit = debit with { Id = Guid.CreateVersion7(), AccountId = db.SecondAccountId, IsDebit = false };
        Assert.True((await db.Transactions.AddTransferAsync(debit, credit)).IsSuccess);
        db.Context.ChangeTracker.Clear();
        var fromList = (await db.Transactions.FetchByIdAsync(credit.Id)).Value!;
        var other    = (await db.Transactions.FetchByIdAsync(fromList.LinkedTransactionId!.Value)).Value!;
        var vm = new AddEditTransactionViewModel(
            db.SecondAccountId, "EUR", () => { }, db.Transactions, new FakeCurrencyAgent([Eur]),
            editTransaction: fromList, accountsProvider: () => Accounts(db), editOtherLeg: other);
        await vm.LoadAsync();

        vm.AmountText = "75";
        vm.Description = "rent";
        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Null(vm.SaveError);
        var stored = await db.Context.Set<TransactionEntity>().AsNoTracking().ToListAsync();
        Assert.Equal(2, stored.Count);
        Assert.All(stored, t =>
        {
            Assert.Equal(75m, t.Amount);
            Assert.Equal("rent", t.Description);
            Assert.True(t.IsEdited);
        });
    });
}
