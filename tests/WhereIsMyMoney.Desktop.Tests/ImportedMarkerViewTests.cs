using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>The small "i" on the rows of imported transactions.</summary>
public class ImportedMarkerViewTests
{
    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };

    private static Transaction Tx(Guid accountId, string description, bool imported, DateTimeOffset? importedAt = null) => new()
    {
        Id = Guid.CreateVersion7(), AccountId = accountId, Type = TransactionType.Expense,
        Amount = 10m, ConvertedAmount = 10m, Currency = Eur, AccountCurrencyCode = "EUR",
        ExchangeRate = 1m, IsDebit = true, Description = description,
        TransactionDate = new DateTimeOffset(2026, 11, 20, 10, 30, 0, TimeSpan.Zero),
        IsImported = imported, ImportedAt = importedAt,
        CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow,
    };

    private static async Task<(TransactionListView View, TransactionListViewModel Vm)> ShowListAsync(TestDatabase db)
    {
        var vm = new TransactionListViewModel(
            db.AccountId, "Main", "EUR", 0m, false, db.Transactions, new FakeCurrencyAgent([Eur]),
            showOverlay: _ => { });
        await vm.LoadAsync();
        var view   = new TransactionListView { DataContext = vm };
        var window = new Window { Content = view, Width = 900, Height = 700 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (view, vm);
    }

    private static List<Border> VisibleMarkers(Control root) =>
        root.GetVisualDescendants().OfType<Border>()
            .Where(b => b.Name == "ImportedMarker" && b.IsEffectivelyVisible).ToList();

    private static string? LetterOf(Border marker) => marker.Child is TextBlock t ? t.Text : null;

    [Fact]
    public Task OnlyTheImportedRows_ShowTheMarker_WithTheImportDateAsTheTooltip() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var importedAt = new DateTimeOffset(2026, 3, 14, 9, 5, 0, TimeSpan.Zero);
        Assert.True((await db.Transactions.AddAsync(Tx(db.AccountId, "from the file", true, importedAt))).IsSuccess);
        Assert.True((await db.Transactions.AddAsync(Tx(db.AccountId, "typed by hand", false))).IsSuccess);
        db.Context.ChangeTracker.Clear();

        var (view, vm) = await ShowListAsync(db);

        Assert.Equal(2, vm.Transactions.Count);
        var marker = Assert.Single(VisibleMarkers(view));
        Assert.Equal("i", LetterOf(marker));
        var local = importedAt.LocalDateTime;
        Assert.Equal($"Imported on {local:dd.MM.yyyy} {local:HH}:{local:mm}", ToolTip.GetTip(marker));
    });

    [Fact]
    public Task AListWithoutImportedTransactions_ShowsNoMarker() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await db.AddTransactionAsync();

        var (view, _) = await ShowListAsync(db);

        Assert.Empty(VisibleMarkers(view));
    });

    [Fact]
    public Task EveryImportedRow_HasItsOwnMarkerWithItsOwnDate() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var first  = new DateTimeOffset(2026, 1, 2, 3, 4, 0, TimeSpan.Zero);
        var second = new DateTimeOffset(2026, 5, 6, 7, 8, 0, TimeSpan.Zero);
        await db.Transactions.AddAsync(Tx(db.AccountId, "a", true, first));
        await db.Transactions.AddAsync(Tx(db.AccountId, "b", true, second));
        db.Context.ChangeTracker.Clear();

        var (view, _) = await ShowListAsync(db);

        var tips = VisibleMarkers(view).Select(m => (string?)ToolTip.GetTip(m)).ToList();
        Assert.Equal(2, tips.Count);
        Assert.Equal(2, tips.Distinct().Count());
        Assert.All(tips, t => Assert.StartsWith("Imported on ", t));
    });
}
