using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>What a transaction row shows as text: the rules live in <see cref="TransactionRowContent"/>.</summary>
public class TransactionRowContentTests
{
    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };

    private static Transaction Tx(string? description = null, string? note = null, TransactionType type = TransactionType.Expense) => new()
    {
        Id = Guid.CreateVersion7(), AccountId = Guid.NewGuid(), Type = type, Amount = 10m, ConvertedAmount = 10m,
        Currency = Eur, AccountCurrencyCode = "EUR", ExchangeRate = 1m, IsDebit = true,
        Description = description, Note = note,
        TransactionDate = DateTimeOffset.UtcNow, CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow,
    };

    [Fact]
    public void CategoryAndCounterparty_AreOneLine_WithTheCounterpartyDimmedAfterAComma()
    {
        var content = TransactionRowContent.For(Tx(), "Groceries", "Shop");

        Assert.Equal("Groceries", content.MainLead);
        Assert.Equal(", Shop", content.MainTrail);
        Assert.Null(content.DetailLine);
        Assert.True(content.HasMainText);
        Assert.False(content.HasDetailLine);
    }

    [Fact]
    public void ADescription_FollowsAsADimmedSecondLine_WhenThereIsACategoryOrACounterparty()
    {
        var both     = TransactionRowContent.For(Tx("weekly shopping"), "Groceries", "Shop");
        var category = TransactionRowContent.For(Tx("weekly shopping"), "Groceries", null);
        var shop     = TransactionRowContent.For(Tx("weekly shopping"), null, "Shop");

        Assert.All(new[] { both, category, shop }, c =>
        {
            Assert.Equal("weekly shopping", c.DetailLine);
            Assert.True(c.HasDetailLine);
        });
    }

    [Fact]
    public void TheNote_IsNeverShown()
    {
        var withCategory = TransactionRowContent.For(Tx("desc", note: "secret note"), "Groceries", "Shop");
        var plain        = TransactionRowContent.For(Tx(null, note: "secret note"), null, null);

        Assert.DoesNotContain("secret", $"{withCategory.MainLead}{withCategory.MainTrail}{withCategory.DetailLine}");
        Assert.False(plain.HasMainText);
        Assert.False(plain.HasDetailLine);
    }

    [Fact]
    public void OnlyACategory_IsShownAlone_InTheNormalColour()
    {
        var content = TransactionRowContent.For(Tx(), "Food › Groceries", null);

        Assert.Equal("Food › Groceries", content.MainLead);
        Assert.Null(content.MainTrail);
    }

    [Fact]
    public void OnlyACounterparty_IsShownAlone_InTheNormalColour_NotDimmed()
    {
        var content = TransactionRowContent.For(Tx(), null, "Shop");

        Assert.Equal("Shop", content.MainLead);
        Assert.Null(content.MainTrail);
    }

    [Fact]
    public void WithoutACategoryOrACounterparty_TheDescriptionIsTheMainText()
    {
        var content = TransactionRowContent.For(Tx("  lunch with Anna  "), null, null);

        Assert.Equal("lunch with Anna", content.MainLead);
        Assert.Null(content.MainTrail);
        Assert.Null(content.DetailLine);
    }

    [Fact]
    public void WithNothingToShow_TheRowHasNoText()
    {
        var content = TransactionRowContent.For(Tx(), null, null);

        Assert.False(content.HasMainText);
        Assert.False(content.HasDetailLine);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void BlankNames_CountAsNone(string blank)
    {
        var content = TransactionRowContent.For(Tx("only the description"), blank, blank);

        Assert.Equal("only the description", content.MainLead);
        Assert.Null(content.DetailLine);
    }

    [Fact]
    public void ABlankDescription_IsNotShown()
    {
        var content = TransactionRowContent.For(Tx("   "), "Groceries", "Shop");

        Assert.Null(content.DetailLine);
    }

    [Fact]
    public void ATransfer_ShowsItsDescription_AndNothingElse()
    {
        var content = TransactionRowContent.For(Tx("monthly", type: TransactionType.Transfer), "Ignored", "Ignored");

        Assert.Equal("monthly", content.MainLead);
        Assert.Null(content.MainTrail);
        Assert.Null(content.DetailLine);
    }

    [Theory]
    [InlineData("Groceries", "Food", "Food › Groceries")]
    [InlineData("Food", null, "Food")]
    [InlineData("Food", "", "Food")]
    [InlineData("Food", "  ", "Food")]
    public void TheCategoryPath_IncludesTheParent_WhenThereIsOne(string name, string? parent, string expected)
    {
        Assert.Equal(expected, TransactionRowContent.CategoryPath(name, parent));
    }

    [Fact]
    public void TheSeparators_AreACommaAndAnArrowChevron()
    {
        Assert.Equal(", ", TransactionRowContent.CounterpartySeparator);
        Assert.Equal(" › ", TransactionRowContent.CategoryPathSeparator);
    }
}
