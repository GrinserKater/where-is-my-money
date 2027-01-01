using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels.Tests;

public class ImportDuplicatesTests
{
    private static readonly DateTimeOffset Moment = new(2026, 3, 14, 9, 30, 0, TimeSpan.FromHours(1));

    private static Transaction Tx(DateTimeOffset? at = null, TransactionType type = TransactionType.Expense, decimal amount = 12.5m, string currency = "CHF") => new()
    {
        Id = Guid.NewGuid(), Type = type, Amount = amount, Currency = new Currency { Code = currency }, TransactionDate = at ?? Moment,
    };

    [Fact]
    public void ATransactionWithTheSameMomentTypeAmountAndCurrency_LooksAlreadyImported()
    {
        Assert.Equal(1, ImportDuplicates.Count([Tx()], [Tx()]));
    }

    [Fact]
    public void TheSecondsDoNotMatter_AndNeitherDoesTheOffsetOfTheSameInstant()
    {
        var sameInstantElsewhere = Moment.ToOffset(TimeSpan.FromHours(-5)).AddSeconds(42);

        Assert.Equal(1, ImportDuplicates.Count([Tx()], [Tx(sameInstantElsewhere)]));
    }

    [Fact]
    public void TheCurrencyIsComparedWhateverTheCase_AndTheAmountByItsValue()
    {
        Assert.Equal(1, ImportDuplicates.Count([Tx(currency: "chf", amount: 12.50m)], [Tx(currency: "CHF", amount: 12.5m)]));
    }

    [Theory]
    [InlineData("minute")]
    [InlineData("type")]
    [InlineData("amount")]
    [InlineData("currency")]
    public void AnythingThatDiffers_IsNotAlreadyImported(string difference)
    {
        var other = difference switch
        {
            "minute"   => Tx(Moment.AddMinutes(1)),
            "type"     => Tx(type: TransactionType.Income),
            "amount"   => Tx(amount: 12.51m),
            _          => Tx(currency: "EUR"),
        };

        Assert.Equal(0, ImportDuplicates.Count([Tx()], [other]));
    }

    [Fact]
    public void EveryPlannedTransactionThatMatchesIsCounted_OnceEach()
    {
        var planned  = new[] { Tx(), Tx(Moment.AddDays(1)), Tx(Moment.AddDays(2)) };
        var existing = new[] { Tx(), Tx(Moment.AddDays(2)), Tx(Moment.AddDays(2)), Tx(Moment.AddDays(9)) };

        Assert.Equal(2, ImportDuplicates.Count(planned, existing));
    }

    [Fact]
    public void WithNothingToCompare_NothingIsCounted()
    {
        Assert.Equal(0, ImportDuplicates.Count([Tx()], []));
        Assert.Equal(0, ImportDuplicates.Count([], [Tx()]));
    }

    [Theory]
    [InlineData(0, 5, null)]
    [InlineData(1, 1, "The transaction looks already imported (the same date and time, type, amount and currency).")]
    [InlineData(3, 3, "All 3 transactions look already imported (the same date and time, type, amount and currency).")]
    [InlineData(1, 5, "1 of the 5 transactions looks already imported (the same date and time, type, amount and currency).")]
    [InlineData(2, 5, "2 of the 5 transactions look already imported (the same date and time, type, amount and currency).")]
    public void TheWarning_SaysHowManyLookAlreadyImported(int count, int total, string? expected)
    {
        Assert.Equal(expected, ImportDuplicates.Warning(count, total));
    }

    [Fact]
    public void WhenTheExistingTransactionsCannotBeRead_ThePreviewSaysThatNothingWasChecked()
    {
        Assert.Equal("The existing transactions could not be read, so it was not checked whether these were already imported.", ImportDuplicates.NotChecked);
    }
}
