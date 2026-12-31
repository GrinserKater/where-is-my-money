using System.Globalization;
using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels.Tests;

public class TransactionListItemTests
{
    private static Transaction Tx(
        TransactionType type = TransactionType.Expense, decimal amount = 12.5m, bool debit = true, string? description = null,
        DateTimeOffset? date = null, bool edited = false, bool imported = false) => new()
    {
        Id                  = Guid.NewGuid(),
        Type                = type,
        Amount              = amount,
        ConvertedAmount     = amount,
        AccountCurrencyCode = "CHF",
        IsDebit             = debit,
        Description         = description,
        TransactionDate     = date ?? new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero),
        IsEdited            = edited,
        IsImported          = imported,
    };

    private static string Money(decimal amount) => amount.ToString("N2", CultureInfo.CurrentCulture);

    [Fact]
    public void AnExpense_ShowsAMinusAndItsAmountInTheCurrencyOfTheAccount()
    {
        var item = new TransactionListItem(Tx(amount: 12.5m), "CHF");

        Assert.Equal($"-{Money(12.5m)} CHF", item.AmountDisplay);
        Assert.Equal("#EF5350", item.AmountColor);
        Assert.Equal("EXP", item.TypeLabel);
        Assert.Equal("#EF5350", item.TypeColor);
    }

    [Fact]
    public void AnIncome_ShowsAPlus()
    {
        var item = new TransactionListItem(Tx(TransactionType.Income, debit: false), "CHF");

        Assert.StartsWith("+", item.AmountDisplay);
        Assert.Equal("#4CAF50", item.AmountColor);
        Assert.Equal("INC", item.TypeLabel);
    }

    [Theory]
    [InlineData(TransactionType.Transfer, "TRF", "#7C6AF7")]
    [InlineData(TransactionType.BalanceAdjustment, "BAL", "#FF9800")]
    public void TheOtherTypes_HaveTheirLabelAndColour(TransactionType type, string label, string color)
    {
        var item = new TransactionListItem(Tx(type), "CHF");

        Assert.Equal(label, item.TypeLabel);
        Assert.Equal(color, item.TypeColor);
        Assert.Equal("#22" + color[1..], item.TypeBackground);
    }

    [Fact]
    public void TheAmountIsTheConvertedOne_InTheCurrencyOfTheAccount_NotTheOriginalOne()
    {
        var tx   = Tx(amount: 10m) with { ConvertedAmount = 9.3m, Currency = new Currency { Code = "EUR" } };
        var item = new TransactionListItem(tx, "CHF");

        Assert.Equal($"-{Money(9.3m)} CHF", item.AmountDisplay);
    }

    [Fact]
    public void TheDay_IsShownInTheLocalTime()
    {
        var date = new DateTimeOffset(2026, 3, 15, 23, 30, 0, TimeSpan.Zero);

        var item = new TransactionListItem(Tx(date: date), "CHF");

        Assert.Equal(date.LocalDateTime.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture), item.DateDisplay);
    }

    [Fact]
    public void ACategoryAndACounterparty_AreTheMainLine_AndTheDescriptionIsTheDimmedSecondOne()
    {
        var item = new TransactionListItem(Tx(description: "weekly shopping"), "CHF", "Food › Groceries", "Lidl");

        Assert.Equal("Food › Groceries", item.MainLead);
        Assert.Equal(", Lidl", item.MainTrail);
        Assert.Equal("weekly shopping", item.DetailLine);
        Assert.True(item.HasMainText);
        Assert.True(item.HasDetailLine);
    }

    [Fact]
    public void WithoutACategoryAndACounterparty_TheDescriptionIsTheMainLine()
    {
        var item = new TransactionListItem(Tx(description: "  lunch "), "CHF");

        Assert.Equal("lunch", item.MainLead);
        Assert.Null(item.MainTrail);
        Assert.Null(item.DetailLine);
        Assert.False(item.HasDetailLine);
    }

    [Fact]
    public void ARowWithNoTextAtAll_HasNoMainLine()
    {
        var item = new TransactionListItem(Tx(), "CHF");

        Assert.False(item.HasMainText);
        Assert.False(item.HasDetailLine);
    }

    [Fact]
    public void OnlyACounterparty_IsTheMainLine()
    {
        var item = new TransactionListItem(Tx(description: "x"), "CHF", counterpartyName: "Lidl");

        Assert.Equal("Lidl", item.MainLead);
        Assert.Null(item.MainTrail);
        Assert.Equal("x", item.DetailLine);
    }

    [Theory]
    [InlineData(true, "→ Savings")]
    [InlineData(false, "← Savings")]
    public void ALegOfATransfer_SaysWhereTheMoneyWentOrCameFrom(bool debit, string expected)
    {
        var item = new TransactionListItem(Tx(TransactionType.Transfer, debit: debit, description: "to savings"), "CHF", "Ignored", "Ignored", "Savings");

        Assert.Equal(expected, item.TransferText);
        Assert.True(item.HasTransferText);
        Assert.Equal("to savings", item.MainLead);   // a transfer shows its description, not a category
    }

    [Fact]
    public void ATransferWithoutTheOtherAccount_SaysNothingAboutIt_AndOtherTypesNeverDo()
    {
        Assert.False(new TransactionListItem(Tx(TransactionType.Transfer), "CHF").HasTransferText);
        Assert.False(new TransactionListItem(Tx(), "CHF", transferAccountName: "Savings").HasTransferText);
    }

    [Fact]
    public void TheMarksOfAnEditedAndOfAnImportedTransaction_AreThere()
    {
        var item = new TransactionListItem(Tx(edited: true, imported: true), "CHF");

        Assert.True(item.IsEdited);
        Assert.True(item.IsImported);
        Assert.False(new TransactionListItem(Tx(), "CHF").IsEdited);
        Assert.False(new TransactionListItem(Tx(), "CHF").IsImported);
    }

    [Theory]
    [InlineData("Fuel", "Cars", "Cars › Fuel")]
    [InlineData("Cars", null, "Cars")]
    [InlineData("Cars", " ", "Cars")]
    public void ThePathOfACategory_HasItsParentInFront(string name, string? parent, string expected)
    {
        Assert.Equal(expected, TransactionRowText.CategoryPath(name, parent));
    }
}
