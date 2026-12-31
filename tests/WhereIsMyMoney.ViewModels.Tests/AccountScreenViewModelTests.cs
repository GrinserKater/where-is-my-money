using System.Globalization;
using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels.Tests;

public class AccountScreenViewModelTests
{
    private static readonly Account Main = new()
    {
        Id       = Guid.NewGuid(),
        Name     = "Main",
        Currency = new Currency { Code = "CHF" },
        Icon     = "card",
    };

    private sealed class Setup
    {
        public PagedTransactionAgent Transactions { get; } = new();
        public NamesOfCategories     Categories   { get; } = new();
        public NamesOfCounterparties Counterparties { get; } = new();
        public Dictionary<Guid, string> AccountNames { get; } = [];

        public int Backs { get; set; }

        public AccountScreenViewModel Screen(Account? account = null, decimal balance = 100m) => new(
            new AccountListItem(account ?? Main, balance), Transactions, Categories, Counterparties, id => AccountNames.GetValueOrDefault(id), () => Backs++);

        public void Fill(int count, Guid? categoryId = null, Guid? counterpartyId = null)
        {
            for (var i = 0; i < count; i++)
                Transactions.Transactions.Add(Tx(count - i, categoryId, counterpartyId));
        }
    }

    private static Transaction Tx(int number, Guid? categoryId = null, Guid? counterpartyId = null, TransactionType type = TransactionType.Expense, Guid? linked = null) => new()
    {
        Id                  = Guid.NewGuid(),
        AccountId           = Main.Id,
        Type                = type,
        Amount              = number,
        ConvertedAmount     = number,
        AccountCurrencyCode = "CHF",
        IsDebit             = true,
        Description         = $"tx {number}",
        CategoryId          = categoryId,
        CounterpartyId      = counterpartyId,
        LinkedTransactionId = linked,
        TransactionDate     = new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero).AddMinutes(number),
    };

    // ── The header ──────────────────────────────────────────────────────────────────────

    [Fact]
    public void TheScreen_SaysTheNameTheCurrencyTheIconAndTheBalance()
    {
        var screen = new Setup().Screen(balance: 1234.5m);

        Assert.Equal("Main", screen.Name);
        Assert.Equal("CHF", screen.CurrencyCode);
        Assert.Equal("💳", screen.IconText);
        Assert.Equal($"{1234.5m.ToString("N2", CultureInfo.CurrentCulture)} CHF", screen.BalanceDisplay);
        Assert.False(screen.IsReadOnly);
    }

    [Fact]
    public void AnArchivedAccount_IsForReadingOnly()
    {
        var screen = new Setup().Screen(Main with { IsArchived = true });

        Assert.True(screen.IsReadOnly);
    }

    [Fact]
    public void TheArrow_LeavesTheScreen()
    {
        var s      = new Setup();
        var screen = s.Screen();

        screen.BackCommand.Execute(null);

        Assert.Equal(1, s.Backs);
    }

    // ── The first page ──────────────────────────────────────────────────────────────────

    [Fact]
    public void ANewScreen_IsLoading_AndSaysNothingElse()
    {
        var screen = new Setup().Screen();

        Assert.True(screen.IsLoading);
        Assert.False(screen.IsEmpty);
        Assert.False(screen.HasError);
        Assert.Empty(screen.Items);
    }

    [Fact]
    public async Task Load_ShowsTheTransactionsInTheOrderOfTheAgent_AndAsksForTheFirstPage()
    {
        var s = new Setup();
        s.Fill(3);
        var screen = s.Screen();

        await screen.LoadCommand.ExecuteAsync(null);

        Assert.Equal(["tx 3", "tx 2", "tx 1"], screen.Items.Select(i => i.MainLead!).ToArray());
        Assert.Equal([(0, AccountScreenViewModel.PageSize)], s.Transactions.Requests);
        Assert.False(screen.IsLoading);
        Assert.False(screen.IsEmpty);
        Assert.False(screen.HasMore);
    }

    [Fact]
    public async Task AnAccountWithoutTransactions_SaysThatThereIsNone()
    {
        var screen = new Setup().Screen();

        await screen.LoadCommand.ExecuteAsync(null);

        Assert.True(screen.IsEmpty);
        Assert.False(screen.IsLoading);
        Assert.False(screen.HasError);
    }

    [Fact]
    public async Task WhenTheFirstPageCannotBeRead_TheErrorIsSaid_AndTryingAgainClearsIt()
    {
        var s = new Setup();
        s.Fill(2);
        s.Transactions.FailsToFetch = true;
        var screen = s.Screen();

        await screen.LoadCommand.ExecuteAsync(null);

        Assert.Equal("Failed to load the transactions. Please try again.", screen.Error);
        Assert.True(screen.HasError);
        Assert.False(screen.IsEmpty);
        Assert.False(screen.IsLoading);

        s.Transactions.FailsToFetch = false;
        await screen.LoadCommand.ExecuteAsync(null);

        Assert.Null(screen.Error);
        Assert.Equal(2, screen.Items.Count);
    }

    [Fact]
    public async Task Load_Twice_DoesNotListTheTransactionsTwice()
    {
        var s = new Setup();
        s.Fill(2);
        var screen = s.Screen();

        await screen.LoadCommand.ExecuteAsync(null);
        await screen.LoadCommand.ExecuteAsync(null);

        Assert.Equal(2, screen.Items.Count);
    }

    [Fact]
    public async Task Load_OnlyShowsTheTransactionsOfThisAccount()
    {
        var s = new Setup();
        s.Fill(2);
        s.Transactions.Transactions.Add(Tx(9) with { AccountId = Guid.NewGuid() });
        var screen = s.Screen();

        await screen.LoadCommand.ExecuteAsync(null);

        Assert.Equal(2, screen.Items.Count);
    }

    // ── More pages ──────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task AFullPage_MeansThatThereMayBeMore_AndLoadMoreAddsTheNextPage()
    {
        var size = AccountScreenViewModel.PageSize;
        var s    = new Setup();
        s.Fill(size + 20);
        var screen = s.Screen();
        await screen.LoadCommand.ExecuteAsync(null);

        Assert.Equal(size, screen.Items.Count);
        Assert.True(screen.HasMore);

        await screen.LoadMoreCommand.ExecuteAsync(null);

        Assert.Equal(size + 20, screen.Items.Count);
        Assert.Equal([(0, size), (size, size)], s.Transactions.Requests);
        Assert.False(screen.HasMore);
        Assert.False(screen.LoadMoreCommand.CanExecute(null));
        Assert.Equal(s.Transactions.Transactions.Select(t => t.Id).ToArray(), screen.Items.Select(i => i.Id).ToArray());
    }

    [Fact]
    public async Task ExactlyOnePage_AsksOnceMoreAndThenKnowsThereIsNoMore()
    {
        var size = AccountScreenViewModel.PageSize;
        var s    = new Setup();
        s.Fill(size);
        var screen = s.Screen();
        await screen.LoadCommand.ExecuteAsync(null);
        Assert.True(screen.HasMore);

        await screen.LoadMoreCommand.ExecuteAsync(null);

        Assert.False(screen.HasMore);
        Assert.Equal(size, screen.Items.Count);
    }

    [Fact]
    public async Task LoadMoreIfNeeded_AsksForTheNextPage_ButNotWhileOneIsBeingRead_AndNotWhenThereIsNoMore()
    {
        var size = AccountScreenViewModel.PageSize;
        var s    = new Setup();
        s.Fill(size * 2 + 5);
        var screen = s.Screen();
        await screen.LoadCommand.ExecuteAsync(null);

        var gate = new TaskCompletionSource();
        s.Transactions.Gate = gate;
        screen.LoadMoreIfNeeded();
        screen.LoadMoreIfNeeded();   // the list may ask many times while it is scrolled
        screen.LoadMoreIfNeeded();

        Assert.True(screen.IsLoadingMore);
        Assert.Equal(2, s.Transactions.Requests.Count);   // the first page and one more: the others were not asked for

        gate.SetResult();
        await Task.Yield();
        Assert.Equal(size * 2, screen.Items.Count);
        Assert.False(screen.IsLoadingMore);

        s.Transactions.Gate = null;
        screen.LoadMoreIfNeeded();
        Assert.Equal(size * 2 + 5, screen.Items.Count);
        var requests = s.Transactions.Requests.Count;
        screen.LoadMoreIfNeeded();   // nothing is left
        Assert.Equal(requests, s.Transactions.Requests.Count);
    }

    [Fact]
    public async Task WhenAnotherPageCannotBeRead_TheListStays_TheErrorIsSaid_AndTheListDoesNotTryByItself()
    {
        var size = AccountScreenViewModel.PageSize;
        var s    = new Setup();
        s.Fill(size + 5);
        var screen = s.Screen();
        await screen.LoadCommand.ExecuteAsync(null);
        s.Transactions.FailsToFetch = true;

        await screen.LoadMoreCommand.ExecuteAsync(null);

        Assert.Equal("Failed to load the transactions. Please try again.", screen.MoreError);
        Assert.True(screen.HasMoreError);
        Assert.False(screen.HasError);
        Assert.Equal(size, screen.Items.Count);

        var requests = s.Transactions.Requests.Count;
        screen.LoadMoreIfNeeded();
        Assert.Equal(requests, s.Transactions.Requests.Count);   // only the button tries again

        s.Transactions.FailsToFetch = false;
        await screen.LoadMoreCommand.ExecuteAsync(null);

        Assert.Null(screen.MoreError);
        Assert.Equal(size + 5, screen.Items.Count);
    }

    [Fact]
    public async Task WhileTheFirstPageIsBeingRead_ThereIsNoLoadingOfMore()
    {
        var s = new Setup();
        s.Fill(AccountScreenViewModel.PageSize + 1);
        var screen = s.Screen();

        Assert.False(screen.LoadMoreCommand.CanExecute(null));
        screen.LoadMoreIfNeeded();

        Assert.Empty(s.Transactions.Requests);
        await screen.LoadCommand.ExecuteAsync(null);
        Assert.True(screen.LoadMoreCommand.CanExecute(null));
    }

    // ── The names ───────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheRows_SayTheCategoryWithItsParent_AndTheCounterparty()
    {
        var s      = new Setup();
        var cars   = new Category { Id = Guid.NewGuid(), Name = "Cars" };
        var fuel   = new Category { Id = Guid.NewGuid(), Name = "Fuel", ParentId = cars.Id };
        var shell  = new Counterparty { Id = Guid.NewGuid(), Name = "Shell" };
        s.Categories.Categories     = [cars, fuel];
        s.Counterparties.Counterparties = [shell];
        s.Fill(1, fuel.Id, shell.Id);
        var screen = s.Screen();

        await screen.LoadCommand.ExecuteAsync(null);

        var row = Assert.Single(screen.Items);
        Assert.Equal("Cars › Fuel", row.MainLead);
        Assert.Equal(", Shell", row.MainTrail);
        Assert.Equal("tx 1", row.DetailLine);
    }

    [Fact]
    public async Task TheNamesAreReadOnce_NotWithEveryPage_AndNotAtAllWhenNoRowNeedsThem()
    {
        var size = AccountScreenViewModel.PageSize;
        var s    = new Setup();
        var food = new Category { Id = Guid.NewGuid(), Name = "Food" };
        s.Categories.Categories = [food];
        s.Fill(size + 1, food.Id);
        var screen = s.Screen();

        await screen.LoadCommand.ExecuteAsync(null);
        await screen.LoadMoreCommand.ExecuteAsync(null);

        Assert.Equal(1, s.Categories.FetchAllCalls);
        Assert.Equal(0, s.Counterparties.FetchAllCalls);   // no row has a counterparty
    }

    [Fact]
    public async Task WhenTheNamesCannotBeRead_TheRowsStillShow_WithoutThem()
    {
        var s = new Setup();
        s.Categories.Fails = true;
        s.Counterparties.Fails = true;
        s.Fill(1, Guid.NewGuid(), Guid.NewGuid());
        var screen = s.Screen();

        await screen.LoadCommand.ExecuteAsync(null);

        Assert.False(screen.HasError);
        Assert.Equal("tx 1", Assert.Single(screen.Items).MainLead);
    }

    [Fact]
    public async Task ALegOfATransfer_SaysTheAccountOnTheOtherSide()
    {
        var s       = new Setup();
        var otherLeg = Guid.NewGuid();
        var savings = Guid.NewGuid();
        s.AccountNames[savings] = "Savings";
        s.Transactions.AccountOfLeg[otherLeg] = savings;
        s.Transactions.Transactions.Add(Tx(1, type: TransactionType.Transfer, linked: otherLeg));
        var screen = s.Screen();

        await screen.LoadCommand.ExecuteAsync(null);

        Assert.Equal("→ Savings", Assert.Single(screen.Items).TransferText);
    }

    [Fact]
    public async Task WhenTheOtherAccountOfATransferCannotBeFound_TheRowStillShows()
    {
        var s = new Setup();
        s.Transactions.FailsToFindAccounts = true;
        s.Transactions.Transactions.Add(Tx(1, type: TransactionType.Transfer, linked: Guid.NewGuid()));
        var screen = s.Screen();

        await screen.LoadCommand.ExecuteAsync(null);

        Assert.False(screen.HasError);
        Assert.Null(Assert.Single(screen.Items).TransferText);
    }
}
