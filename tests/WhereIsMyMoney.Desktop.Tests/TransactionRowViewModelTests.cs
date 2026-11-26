using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;

namespace WhereIsMyMoney.Desktop.Tests;

public class TransactionRowViewModelTests
{
    private static Transaction BuildTransaction(
        TransactionType type        = TransactionType.Income,
        bool            isDebit     = false,
        decimal         amount      = 100m,
        string?         description = null,
        bool            isEdited    = false,
        bool            isImported  = false,
        DateTimeOffset? importedAt  = null) => new()
    {
        IsImported          = isImported,
        ImportedAt          = importedAt,
        Id                  = Guid.NewGuid(),
        AccountId           = Guid.NewGuid(),
        Type                = type,
        Amount              = amount,
        ConvertedAmount     = amount,
        Currency            = new Currency { Code = "EUR", Name = "Euro" },
        AccountCurrencyCode = "EUR",
        ExchangeRate        = 1m,
        IsDebit             = isDebit,
        IsEdited            = isEdited,
        TransactionDate     = DateTimeOffset.UtcNow,
        Description         = description,
        CreatedAt           = DateTimeOffset.UtcNow,
        UpdatedAt           = DateTimeOffset.UtcNow,
    };

    [Fact]
    public void AmountDisplay_ShowsPlus_ForIncome()
    {
        var vm = new TransactionRowViewModel(
            BuildTransaction(TransactionType.Income, isDebit: false, amount: 100m), "EUR");

        Assert.StartsWith("+", vm.AmountDisplay);
        Assert.Contains("100.00", vm.AmountDisplay);
        Assert.Contains("EUR", vm.AmountDisplay);
    }

    [Fact]
    public void AmountDisplay_ShowsMinus_ForExpense()
    {
        var vm = new TransactionRowViewModel(
            BuildTransaction(TransactionType.Expense, isDebit: true, amount: 100m), "EUR");

        Assert.StartsWith("-", vm.AmountDisplay);
        Assert.Contains("100.00", vm.AmountDisplay);
    }

    [Fact]
    public void IsEdited_IsFalse_WhenNotEdited()
    {
        var vm = new TransactionRowViewModel(
            BuildTransaction(isEdited: false), "EUR");

        Assert.False(vm.IsEdited);
    }

    [Fact]
    public void IsEdited_IsTrue_WhenEdited()
    {
        var vm = new TransactionRowViewModel(
            BuildTransaction(isEdited: true), "EUR");

        Assert.True(vm.IsEdited);
    }

    [Fact]
    public void ANormalTransaction_IsNotMarkedAsImported_AndHasNoTooltip()
    {
        var vm = new TransactionRowViewModel(BuildTransaction(), "EUR");

        Assert.False(vm.IsImported);
        Assert.Null(vm.ImportedTooltip);
    }

    [Fact]
    public void ANormalTransaction_WithAStrayImportDate_IsStillNotMarked()
    {
        var vm = new TransactionRowViewModel(
            BuildTransaction(isImported: false, importedAt: DateTimeOffset.UtcNow), "EUR");

        Assert.False(vm.IsImported);
        Assert.Null(vm.ImportedTooltip);
    }

    [Fact]
    public void AnImportedTransaction_IsMarked_AndTheTooltipShowsTheImportTimeInLocalTime()
    {
        // The offset in the value is deliberately not the local one: the tooltip must show local time.
        // 15:45 local time: an afternoon hour, so a 12-hour format would show it differently.
        var instant     = TimeZoneInfo.ConvertTimeToUtc(
            new DateTime(2026, 3, 14, 15, 45, 0, DateTimeKind.Unspecified), TimeZoneInfo.Local);
        var localOffset = TimeZoneInfo.Local.GetUtcOffset(instant);
        var importedAt  = new DateTimeOffset(instant).ToOffset(localOffset + TimeSpan.FromHours(1));

        var vm = new TransactionRowViewModel(BuildTransaction(isImported: true, importedAt: importedAt), "EUR");

        var local = TimeZoneInfo.ConvertTimeFromUtc(instant, TimeZoneInfo.Local);
        Assert.True(vm.IsImported);
        Assert.Equal("Imported on 14.03.2026 15:45", vm.ImportedTooltip);
        Assert.Equal(new DateTime(2026, 3, 14, 15, 45, 0), local);
    }

    [Fact]
    public void TheTooltip_DoesNotDependOnTheCulture()
    {
        var instant    = new DateTimeOffset(2026, 3, 14, 9, 5, 0, TimeSpan.Zero);
        var previous   = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("th-TH");
            var vm = new TransactionRowViewModel(BuildTransaction(isImported: true, importedAt: instant), "EUR");

            var local = instant.LocalDateTime;
            Assert.Equal(
                $"Imported on {local.ToString("dd.MM.yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture)}",
                vm.ImportedTooltip);
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = previous; }
    }

    [Fact]
    public void AnImportedTransaction_WithoutAnImportDate_HasAPlainTooltip()
    {
        var vm = new TransactionRowViewModel(BuildTransaction(isImported: true, importedAt: null), "EUR");

        Assert.True(vm.IsImported);
        Assert.Equal("Imported", vm.ImportedTooltip);
    }

    [Fact]
    public void Description_IsEmpty_WhenNull()
    {
        var vm = new TransactionRowViewModel(
            BuildTransaction(TransactionType.Income, description: null), "EUR");

        Assert.Equal("", vm.Description);
    }
}
