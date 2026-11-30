using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;

namespace WhereIsMyMoney.Desktop.Tests;

public class AddEditTransactionTagsTests
{
    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };

    private static Tag T(string name, bool archived = false) => new()
    {
        Id = Guid.CreateVersion7(), Name = name, IsArchived = archived,
    };

    private static Transaction Tx(params Guid[] tagIds) => new()
    {
        Id = Guid.NewGuid(), AccountId = Guid.NewGuid(), Type = TransactionType.Expense,
        Amount = 100m, ConvertedAmount = 100m, Currency = Eur, AccountCurrencyCode = "EUR",
        ExchangeRate = 1m, IsDebit = true, TagIds = tagIds,
        TransactionDate = new DateTimeOffset(2026, 11, 1, 10, 30, 0, TimeSpan.Zero),
        CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow,
    };

    private static readonly Tag Holiday = T("holiday");
    private static readonly Tag Work    = T("work");
    private static readonly Tag Gift    = T("gift");
    private static readonly Tag Old     = T("old", archived: true);

    private static FakeTagAgent Tags() => new([Holiday, Work, Gift, Old]);

    private static AddEditTransactionViewModel CreateNew(FakeTagAgent tags, FakeTransactionAgent transactions) =>
        new(Guid.NewGuid(), "EUR", () => { }, transactions, new FakeCurrencyAgent([Eur]), tagAgent: tags);

    private static AddEditTransactionViewModel CreateEdit(Transaction tx, FakeTagAgent? tags, FakeTransactionAgent transactions) =>
        new(tx.AccountId, "EUR", () => { }, transactions, new FakeCurrencyAgent([Eur]), editTransaction: tx, tagAgent: tags);

    [Fact]
    public Task Edit_ShowsTheTagsOfTheTransaction_Alphabetically_AndExpandsTheDetails() => UiTest.Run(async () =>
    {
        var vm = CreateEdit(Tx(Work.Id, Old.Id, Gift.Id), Tags(), new FakeTransactionAgent());

        await vm.LoadAsync();

        Assert.Equal(["gift", "old", "work"], vm.TagsField.Chips.Select(c => c.Name));
        Assert.True(vm.TagsField.Chips.Single(c => c.Name == "old").IsArchived);
        Assert.True(vm.IsDetailsExpanded);
    });

    [Fact]
    public Task NewTransaction_OffersOnlyActiveTags() => UiTest.Run(async () =>
    {
        var vm = CreateNew(Tags(), new FakeTransactionAgent());

        await vm.LoadAsync();

        Assert.Empty(vm.TagsField.Chips);
        Assert.Equal(["gift", "holiday", "work"], vm.TagsField.Input.Items.Select(i => i.Name).Order());
    });

    [Fact]
    public Task Edit_WithoutChanges_CannotBeSaved_ButAddingOrRemovingATagEnablesSave() => UiTest.Run(async () =>
    {
        var vm = CreateEdit(Tx(Holiday.Id), Tags(), new FakeTransactionAgent());
        await vm.LoadAsync();
        Assert.False(vm.SaveCommand.CanExecute(null));

        vm.TagsField.Input.Text = "work";
        Assert.True(vm.SaveCommand.CanExecute(null));
        vm.TagsField.Commit();
        Assert.True(vm.SaveCommand.CanExecute(null));

        vm.TagsField.Chips.Single(c => c.Name == "holiday").RemoveCommand!.Execute(null);
        Assert.True(vm.SaveCommand.CanExecute(null));
    });

    [Fact]
    public Task Edit_AddingAndRemovingTheSameTag_BringsBackTheUnchangedState() => UiTest.Run(async () =>
    {
        var vm = CreateEdit(Tx(Holiday.Id), Tags(), new FakeTransactionAgent());
        await vm.LoadAsync();

        vm.TagsField.Input.Text = "work";
        vm.TagsField.Commit();
        vm.TagsField.Chips.Single(c => c.Name == "work").RemoveCommand!.Execute(null);

        Assert.False(vm.SaveCommand.CanExecute(null));
    });

    [Fact]
    public Task Save_StoresTheChosenTags_OnANewTransaction() => UiTest.Run(async () =>
    {
        var transactions = new FakeTransactionAgent();
        var vm = CreateNew(Tags(), transactions);
        await vm.LoadAsync();
        vm.AmountText = "10.00";
        vm.TagsField.Input.Text = "holiday"; vm.TagsField.Commit();
        vm.TagsField.Input.Text = "work";    vm.TagsField.Commit();

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equivalent(new[] { Holiday.Id, Work.Id }, Assert.Single(transactions.Added).TagIds);
    });

    [Fact]
    public Task Save_CreatesNewTags_WithTheIdUsedOnTheTransaction() => UiTest.Run(async () =>
    {
        var tags         = Tags();
        var transactions = new FakeTransactionAgent();
        var vm = CreateNew(tags, transactions);
        await vm.LoadAsync();
        vm.AmountText = "10.00";
        vm.TagsField.Input.Text = "Kiosk";
        vm.TagsField.Commit();

        await vm.SaveCommand.ExecuteAsync(null);

        var created = Assert.Single(tags.Added);
        Assert.Equal("Kiosk", created.Name);
        Assert.Equal([created.Id], Assert.Single(transactions.Added).TagIds);
    });

    [Fact]
    public Task Save_TreatsPendingText_AsEnter() => UiTest.Run(async () =>
    {
        var tags         = Tags();
        var transactions = new FakeTransactionAgent();
        var vm = CreateNew(tags, transactions);
        await vm.LoadAsync();
        vm.AmountText = "10.00";
        vm.TagsField.Input.Text = "Gift";

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal([Gift.Id], Assert.Single(transactions.Added).TagIds);
        Assert.Empty(tags.Added);
    });

    [Fact]
    public Task Save_IsBlocked_WhenThePendingTextIsAnArchivedTagName() => UiTest.Run(async () =>
    {
        var transactions = new FakeTransactionAgent();
        var vm = CreateNew(Tags(), transactions);
        await vm.LoadAsync();
        vm.AmountText = "10.00";
        vm.TagsField.Input.Text = "old";

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Empty(transactions.Added);
        Assert.Equal("A tag named \"old\" is archived. Restore it in Tags first.", vm.TagsField.Message);
        Assert.Null(vm.SaveError);
    });

    [Fact]
    public Task Save_WithAPendingTextLongerThanTheLimit_CreatesTheCutTag() => UiTest.Run(async () =>
    {
        var tags         = Tags();
        var transactions = new FakeTransactionAgent();
        var vm = CreateNew(tags, transactions);
        await vm.LoadAsync();
        vm.AmountText = "10.00";
        vm.TagsField.Input.Text = new string('x', Tag.MaxNameLength + 10);

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Single(transactions.Added);
        Assert.Equal([new string('x', Tag.MaxNameLength)], tags.Added.Select(t => t.Name));
        Assert.Null(vm.TagsField.Message);
    });

    [Fact]
    public Task Save_WhenCreatingATagFails_StopsWithAMessage_AndDoesNotSaveTheTransaction() => UiTest.Run(async () =>
    {
        var tags         = Tags();
        var transactions = new FakeTransactionAgent();
        var vm = CreateNew(tags, transactions);
        await vm.LoadAsync();
        vm.AmountText = "10.00";
        vm.TagsField.Input.Text = "Kiosk";
        vm.TagsField.Commit();
        tags.FailNextAddWith = new InvalidOperationException("boom");

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal("boom", vm.SaveError);
        Assert.Empty(transactions.Added);
    });

    [Fact]
    public Task Save_AfterAFailedAttempt_DoesNotCreateAlreadyCreatedTagsAgain() => UiTest.Run(async () =>
    {
        var tags         = Tags();
        var transactions = new FakeTransactionAgent();
        var vm = CreateNew(tags, transactions);
        await vm.LoadAsync();
        vm.AmountText = "10.00";
        vm.TagsField.Input.Text = "First";  vm.TagsField.Commit();
        vm.TagsField.Input.Text = "Second"; vm.TagsField.Commit();
        tags.FailAddCall = 2;

        await vm.SaveCommand.ExecuteAsync(null);
        Assert.NotNull(vm.SaveError);
        Assert.Empty(transactions.Added);
        Assert.Equal(["First"], tags.Added.Select(t => t.Name));

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal(["First", "Second"], tags.Added.Select(t => t.Name));
        Assert.Equal(2, Assert.Single(transactions.Added).TagIds.Count);
    });

    [Fact]
    public Task Edit_Save_KeepsAnArchivedTagOfTheTransaction() => UiTest.Run(async () =>
    {
        var transactions = new FakeTransactionAgent();
        var vm = CreateEdit(Tx(Holiday.Id, Old.Id), Tags(), transactions);
        await vm.LoadAsync();
        vm.AmountText = "55.00";

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equivalent(new[] { Holiday.Id, Old.Id }, Assert.Single(transactions.Updated).TagIds);
    });

    [Fact]
    public Task Edit_Save_RemovesTheTagsTheUserRemoved() => UiTest.Run(async () =>
    {
        var transactions = new FakeTransactionAgent();
        var vm = CreateEdit(Tx(Holiday.Id, Work.Id), Tags(), transactions);
        await vm.LoadAsync();
        vm.TagsField.Chips.Single(c => c.Name == "work").RemoveCommand!.Execute(null);

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal([Holiday.Id], Assert.Single(transactions.Updated).TagIds);
    });

    [Fact]
    public Task WithoutATagAgent_EditSave_KeepsTheTagsOfTheTransaction() => UiTest.Run(async () =>
    {
        var transactions = new FakeTransactionAgent();
        var vm = CreateEdit(Tx(Holiday.Id, Work.Id), null, transactions);
        await vm.LoadAsync();
        vm.AmountText = "55.00";

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equivalent(new[] { Holiday.Id, Work.Id }, Assert.Single(transactions.Updated).TagIds);
    });

    [Fact]
    public Task CloseOpenSuggestions_AlsoClosesTheTagList() => UiTest.Run(async () =>
    {
        var vm = CreateNew(Tags(), new FakeTransactionAgent());
        await vm.LoadAsync();
        vm.TagsField.Input.IsDropDownOpen = true;

        Assert.True(vm.CloseOpenSuggestions());

        Assert.False(vm.TagsField.Input.IsDropDownOpen);
        Assert.False(vm.CloseOpenSuggestions());
    });
}
