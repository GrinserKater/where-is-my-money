using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels.Tests;

public class TransferAmountsTests
{
    [Theory]
    [InlineData(1.005, 1.01)]
    [InlineData(1.004, 1.00)]
    [InlineData(2.5, 2.5)]
    [InlineData(0.125, 0.13)]
    public void Amounts_AreRoundedToTwoDecimals_TheMiddleAwayFromZero(double value, double expected)
    {
        Assert.Equal((decimal)expected, TransferAmounts.Round2((decimal)value));
    }

    [Fact]
    public void TheAmountThatArrives_IsTheAmountThatLeavesTimesTheRate()
    {
        Assert.Equal(94.12m, TransferAmounts.TargetFrom(100m, 0.9412m));
        Assert.Equal(1.01m, TransferAmounts.TargetFrom(1.005m, 1m));
    }

    [Fact]
    public void TheAmountThatLeaves_IsTheAmountThatArrivesDividedByTheRate()
    {
        Assert.Equal(100m, TransferAmounts.SourceFrom(94m, 0.94m));
        Assert.Equal(33.33m, TransferAmounts.SourceFrom(100m, 3m));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-5, 1)]
    [InlineData(10, 0)]
    [InlineData(10, -1)]
    public void WithoutAPositiveAmountAndRate_NothingIsWorkedOut(double amount, double rate)
    {
        Assert.Null(TransferAmounts.TargetFrom((decimal)amount, (decimal)rate));
        Assert.Null(TransferAmounts.SourceFrom((decimal)amount, (decimal)rate));
    }

    [Fact]
    public void AnAmount_IsShownWithTwoDecimals_AndADot()
    {
        Assert.Equal("12.50", TransferAmounts.Format(12.5m));
        Assert.Equal("0.00", TransferAmounts.Format(0m));
    }

    [Fact]
    public void ALegInTheCurrencyOfItsAccount_StoresTheRate()
    {
        var debit = new Transaction { Currency = new Currency { Code = "CHF" }, AccountCurrencyCode = "CHF", ExchangeRate = 1.0625m };

        Assert.Equal(1.0625m, TransferAmounts.RateOf(debit, 100m, 106.25m));
    }

    [Fact]
    public void AnOlderTransfer_HasItsRateWorkedOutFromTheTwoAmounts()
    {
        var debit = new Transaction { Currency = new Currency { Code = "EUR" }, AccountCurrencyCode = "CHF", ExchangeRate = 1m };

        Assert.Equal(1.0625m, TransferAmounts.RateOf(debit, 100m, 106.25m));
        Assert.Equal(1m, TransferAmounts.RateOf(debit, 0m, 5m));
        Assert.Equal(1m, TransferAmounts.RateOf(null, 0m, 5m));
    }
}
