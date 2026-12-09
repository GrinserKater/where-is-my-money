using WhereIsMyMoney.Desktop.ViewModels;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>The widget "Total by currency" (#69): the balances of the accounts added up per currency, never across currencies.</summary>
public class TotalsByCurrencyTests
{
    private static AccountRowViewModel Row(string currency, decimal balance, bool archived = false, bool hidden = false) => new()
    {
        Id = Guid.CreateVersion7(), Name = $"{currency} {balance}", CurrencyCode = currency, InitialBalance = 0m,
        Balance = balance, IsArchived = archived, IsHidden = hidden,
    };

    private static List<(string Code, decimal Amount)> Totals(params AccountRowViewModel[] rows) =>
        TotalsByCurrency.Compute(rows).Select(t => (t.CurrencyCode, t.Amount)).ToList();

    [Fact]
    public void TheBalances_AreAddedUp_PerCurrency()
    {
        var totals = Totals(Row("EUR", 100m), Row("CHF", 40m), Row("EUR", 25.50m), Row("CHF", 10m), Row("PLN", 1m));

        Assert.Equal(3, totals.Count);
        Assert.Contains(("EUR", 125.50m), totals);
        Assert.Contains(("CHF", 50m), totals);
        Assert.Contains(("PLN", 1m), totals);
    }

    [Fact]
    public void TheCurrencies_AreNeverAddedUpTogether()
    {
        var totals = Totals(Row("EUR", 100m), Row("CHF", 100m));

        Assert.DoesNotContain(totals, t => t.Amount == 200m);
        Assert.Equal(2, totals.Count);
    }

    [Fact]
    public void TheLargestAbsoluteValue_ComesFirst_AndANegativeSumCountsByItsSize()
    {
        var totals = Totals(Row("EUR", 100m), Row("CHF", -300m), Row("PLN", 200m), Row("USD", -50m));

        Assert.Equal(["CHF", "PLN", "EUR", "USD"], totals.Select(t => t.Code));
    }

    [Fact]
    public void EqualValues_AreOrderedByTheCodeOfTheCurrency()
    {
        var totals = Totals(Row("PLN", 100m), Row("EUR", -100m), Row("CHF", 100m));

        Assert.Equal(["CHF", "EUR", "PLN"], totals.Select(t => t.Code));
    }

    [Fact]
    public void ArchivedAccounts_AreNotCounted_HiddenOnesAre()
    {
        var totals = Totals(Row("EUR", 100m), Row("EUR", 30m, hidden: true), Row("EUR", 999m, archived: true), Row("USD", 5m, archived: true));

        Assert.Equal([("EUR", 130m)], totals);
    }

    [Fact]
    public void AnArchivedAndHiddenAccount_IsNotCounted()
    {
        var totals = Totals(Row("EUR", 100m), Row("EUR", 50m, archived: true, hidden: true));

        Assert.Equal([("EUR", 100m)], totals);
    }

    [Fact]
    public void ACurrencyWithASumOfZero_StillHasALine()
    {
        var totals = Totals(Row("EUR", 100m), Row("CHF", 40m), Row("CHF", -40m), Row("PLN", 0m));

        Assert.Equal(3, totals.Count);
        Assert.Contains(("CHF", 0m), totals);
        Assert.Contains(("PLN", 0m), totals);
    }

    [Fact]
    public void ACurrencyThatHasOnlyArchivedAccounts_HasNoLine()
    {
        var totals = Totals(Row("EUR", 100m), Row("USD", 5m, archived: true));

        Assert.Equal(["EUR"], totals.Select(t => t.Code));
    }

    [Fact]
    public void TheCurrencyCode_IsMatchedWithoutRegardToTheCase_AndWrittenInCapitals()
    {
        var totals = Totals(Row("eur", 10m), Row("EUR", 5m), Row("Chf", 1m));

        Assert.Equal(2, totals.Count);
        Assert.Contains(("EUR", 15m), totals);
        Assert.Contains(("CHF", 1m), totals);
    }

    [Fact]
    public void WithoutAccounts_ThereAreNoLines()
    {
        Assert.Empty(TotalsByCurrency.Compute([]));
        Assert.Empty(TotalsByCurrency.Compute([Row("EUR", 1m, archived: true)]));
    }

    [Fact]
    public void TheAmountIsShownLikeTheBalanceOfAnAccount_WithTwoDecimalPlaces()
    {
        var total = new CurrencyTotalViewModel("EUR", 1234.5m);

        Assert.Equal(1234.5m.ToString("N2"), total.AmountDisplay);
        Assert.Equal((-0.5m).ToString("N2"), new CurrencyTotalViewModel("EUR", -0.5m).AmountDisplay);
    }
}
