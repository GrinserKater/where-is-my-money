namespace WhereIsMyMoney.ViewModels.Tests;

public class AmountInputTests
{
    [Theory]
    [InlineData("12", 12)]
    [InlineData("12.5", 12.5)]
    [InlineData("12,5", 12.5)]
    [InlineData(" 1 234,56 ", 1234.56)]
    [InlineData("1,234.56", 1234.56)]
    [InlineData("1.234,56", 1234.56)]
    [InlineData("-3", -3)]
    [InlineData("0", 0)]
    [InlineData(".5", 0.5)]
    public void AnAmount_IsReadWhicheverSeparatorTheDecimalOneIs(string text, double expected)
    {
        Assert.True(AmountInput.TryRead(text, out var value));
        Assert.Equal((decimal)expected, value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("1,2,3")]
    [InlineData("1.2.3")]
    [InlineData("12 CHF")]
    [InlineData("1e3")]
    public void WhatIsNoAmount_IsNotRead(string? text)
    {
        Assert.False(AmountInput.TryRead(text, out _));
    }
}
