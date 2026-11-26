using System.Text.Json;
using WhereIsMyMoney.Core.Import;
using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.Core.Tests;

/// <summary>Planning an import: the rules that depend on the account, the currencies and the data that already exist.</summary>
public class TransactionImportPlannerTests
{
    private static readonly Currency Chf = new() { Code = "CHF", Name = "Franc" };
    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };
    private static readonly Currency Usd = new() { Code = "USD", Name = "Dollar" };

    private static readonly TimeZoneInfo Zurich = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");
    private static readonly TimeZoneInfo Tokyo  = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tokyo");

    private static readonly Account AccountInChf = new() { Id = Guid.CreateVersion7(), Name = "Main", Currency = Chf };

    // ── Helpers ──────────────────────────────────────────────────────────────────────────

    private static ImportContext Ctx(
        IEnumerable<Category>? categories = null,
        IEnumerable<Counterparty>? counterparties = null,
        IEnumerable<Tag>? tags = null,
        Account? account = null,
        TimeZoneInfo? zone = null) => new()
    {
        Account        = account ?? AccountInChf,
        Currencies     = [Chf, Eur, Usd],
        Categories     = categories?.ToList() ?? [],
        Counterparties = counterparties?.ToList() ?? [],
        Tags           = tags?.ToList() ?? [],
        TimeZone       = zone ?? Zurich,
    };

    /// <summary>One transaction: a plain expense in the currency of the account, with the given properties changed (null removes one).</summary>
    private static string R(params (string Key, string? Json)[] set)
    {
        var fields = new Dictionary<string, string>
        {
            ["Type"]                = "\"Expense\"",
            ["Timestamp"]           = "\"2026-03-14 09:30\"",
            ["Total"]               = "25",
            ["TransactionCurrency"] = "\"CHF\"",
            ["AccountCurrency"]     = "\"CHF\"",
        };
        foreach (var (key, json) in set)
        {
            if (json is null) fields.Remove(key);
            else fields[key] = json;
        }
        return "{" + string.Join(",", fields.Select(f => $"\"{f.Key}\":{f.Value}")) + "}";
    }

    private static string Q(string text) => JsonSerializer.Serialize(text);

    private static ImportPlan Plan(ImportContext context, params string[] rows) =>
        TransactionImportPlanner.Plan(TransactionImportParser.Parse("[" + string.Join(",", rows) + "]"), context);

    private static ImportPlan Plan(params string[] rows) => Plan(Ctx(), rows);

    private static Transaction Only(ImportPlan plan)
    {
        Assert.Empty(plan.Errors);
        return Assert.Single(plan.Transactions);
    }

    private static ImportIssue OnlyError(ImportPlan plan)
    {
        Assert.Empty(plan.Transactions);
        return Assert.Single(plan.Errors);
    }

    private static Category Cat(string name, Guid? parent = null, bool archived = false) =>
        new() { Id = Guid.CreateVersion7(), Name = name, ParentId = parent, IsArchived = archived };

    private static Counterparty Cp(string name, CounterpartyKind kind, bool archived = false) =>
        new() { Id = Guid.CreateVersion7(), Name = name, Kind = kind, IsArchived = archived };

    private static Tag Tg(string name, bool archived = false) =>
        new() { Id = Guid.CreateVersion7(), Name = name, IsArchived = archived };

    // ── The file and the account ─────────────────────────────────────────────────────────

    [Fact]
    public void AnErrorOfTheFile_IsPassedOn_AndNothingIsPlanned()
    {
        var plan = TransactionImportPlanner.Plan(TransactionImportParser.Parse(""), Ctx());

        Assert.Equal("The file is empty.", plan.FileError);
        Assert.True(plan.HasErrors);
        Assert.Empty(plan.Transactions);
    }

    [Fact]
    public void AnArchivedAccount_IsAnErrorOfTheWholeImport()
    {
        var plan = Plan(Ctx(account: AccountInChf with { IsArchived = true }), R());

        Assert.Equal("The account is archived: transactions cannot be imported into it.", plan.FileError);
        Assert.True(plan.HasErrors);
        Assert.Empty(plan.Transactions);
        Assert.Empty(plan.Errors);
    }

    [Fact]
    public void ACorrectFile_HasNoErrors()
    {
        var plan = Plan(R());

        Assert.False(plan.HasErrors);
        Assert.Null(plan.FileError);
    }

    // ── A plain transaction ──────────────────────────────────────────────────────────────

    [Fact]
    public void APlainExpense_BecomesATransactionOfTheAccount()
    {
        var tx = Only(Plan(R()));

        Assert.NotEqual(Guid.Empty, tx.Id);
        Assert.Equal(AccountInChf.Id, tx.AccountId);
        Assert.Equal(TransactionType.Expense, tx.Type);
        Assert.True(tx.IsDebit);
        Assert.Equal(25m, tx.Amount);
        Assert.Equal(25m, tx.ConvertedAmount);
        Assert.Equal("CHF", tx.Currency.Code);
        Assert.Equal("CHF", tx.AccountCurrencyCode);
        Assert.Equal(1m, tx.ExchangeRate);
        Assert.Null(tx.Description);
        Assert.Null(tx.Note);
        Assert.Null(tx.Color);
        Assert.Null(tx.CategoryId);
        Assert.Null(tx.CounterpartyId);
        Assert.Empty(tx.TagIds);
        Assert.True(tx.IsImported);
        Assert.Null(tx.ImportedAt);
        Assert.False(tx.IsEdited);
        Assert.False(tx.IsScheduled);
        Assert.Null(tx.LinkedTransactionId);
    }

    [Fact]
    public void AnIncome_IsNotADebit()
    {
        var tx = Only(Plan(R(("Type", "\"Income\""))));

        Assert.Equal(TransactionType.Income, tx.Type);
        Assert.False(tx.IsDebit);
    }

    [Fact]
    public void EveryTransaction_GetsItsOwnId()
    {
        var plan = Plan(R(), R(), R());

        Assert.Equal(3, plan.Transactions.Select(t => t.Id).Distinct().Count());
    }

    [Fact]
    public void TheTexts_AndTheColour_AreCarriedOver()
    {
        var tx = Only(Plan(R(("Description", "\"Milk\""), ("Note", "\"Fresh\""), ("Color", "\"#7C6AF7\""))));

        Assert.Equal("Milk", tx.Description);
        Assert.Equal("Fresh", tx.Note);
        Assert.Equal("#7C6AF7", tx.Color);
    }

    // ── Total ────────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("25", 25.00)]
    [InlineData("0.01", 0.01)]
    [InlineData("0.005", 0.01)]
    [InlineData("2.675", 2.68)]
    [InlineData("1.004", 1.00)]
    [InlineData("25.456", 25.46)]
    [InlineData("25.454", 25.45)]
    [InlineData("99999999.995", 100000000.00)]
    [InlineData("\"7.125\"", 7.13)]
    public void TheTotal_IsRoundedTo2DecimalPlaces_HalfAwayFromZero(string written, double expected)
    {
        var tx = Only(Plan(R(("Total", written))));

        Assert.Equal((decimal)expected, tx.Amount);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("0.004")]
    [InlineData("-5")]
    [InlineData("-0.005")]
    [InlineData("\"-1\"")]
    public void ATotal_ThatIsNotAbove0_AfterRounding_IsAnError(string written)
    {
        var error = OnlyError(Plan(R(("Total", written))));

        Assert.Equal("Total", error.Field);
        Assert.Equal("Total must be greater than 0 (it is rounded to 2 decimal places).", error.Message);
    }

    [Fact]
    public void TheAmountInTheAccountCurrency_IsTheRoundedTotalTimesTheRatio_NotRoundedAgain()
    {
        var tx = Only(Plan(R(("Total", "25.456"), ("TransactionCurrency", "\"EUR\""), ("Ratio", "0.9"))));

        Assert.Equal(25.46m, tx.Amount);
        Assert.Equal(25.46m * 0.9m, tx.ConvertedAmount);
        Assert.Equal(22.914m, tx.ConvertedAmount);
    }

    // ── Currencies and the ratio ─────────────────────────────────────────────────────────

    [Theory]
    [InlineData("eur")]
    [InlineData("EUR")]
    [InlineData("Eur")]
    public void TheCurrency_IsMatchedWithoutRegardToTheCase_AndTakenFromTheList(string written)
    {
        var tx = Only(Plan(R(("TransactionCurrency", Q(written)), ("Ratio", "0.9"))));

        Assert.Equal(Eur, tx.Currency);
        Assert.Equal("Euro", tx.Currency.Name);
    }

    [Fact]
    public void ACurrencyThatIsNotInTheList_IsAnError()
    {
        var error = OnlyError(Plan(R(("TransactionCurrency", "\"XXX\""), ("Ratio", "0.9"))));

        Assert.Equal("TransactionCurrency", error.Field);
        Assert.Equal("The currency \"XXX\" is not in the list of currencies of the application.", error.Message);
    }

    [Theory]
    [InlineData("CHF")]
    [InlineData("chf")]
    public void TheAccountCurrency_MustBeTheCurrencyOfTheAccount(string written)
    {
        var tx = Only(Plan(R(("AccountCurrency", Q(written)))));

        Assert.Equal("CHF", tx.AccountCurrencyCode);
    }

    [Fact]
    public void AnAccountCurrency_ThatIsNotTheOneOfTheAccount_IsAnError()
    {
        var error = OnlyError(Plan(R(("AccountCurrency", "\"EUR\""))));

        Assert.Equal("AccountCurrency", error.Field);
        Assert.Equal("AccountCurrency \"EUR\" is not the currency of the account (CHF).", error.Message);
    }

    [Fact]
    public void TheAccountCurrency_IsComparedWithTheAccount_NotWithTheTransactionCurrency()
    {
        // EUR in both fields is consistent in itself, but the account is in CHF.
        var plan = Plan(R(("TransactionCurrency", "\"EUR\""), ("AccountCurrency", "\"EUR\""), ("Ratio", "0.9")));

        var error = OnlyError(plan);
        Assert.Equal("AccountCurrency", error.Field);
    }

    [Fact]
    public void WhenTheCurrenciesDiffer_TheRatioIsStored()
    {
        var tx = Only(Plan(R(("TransactionCurrency", "\"EUR\""), ("Ratio", "0.9"))));

        Assert.Equal(0.9m, tx.ExchangeRate);
        Assert.Equal(22.5m, tx.ConvertedAmount);
        Assert.Equal("CHF", tx.AccountCurrencyCode);
    }

    [Fact]
    public void WhenTheCurrenciesDiffer_TheRatioIsRequired()
    {
        var error = OnlyError(Plan(R(("TransactionCurrency", "\"EUR\""))));

        Assert.Equal("Ratio", error.Field);
        Assert.Equal("Ratio is required when the currency of the transaction is not the currency of the account.", error.Message);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("-0.0001")]
    public void ARatio_ThatIsNotAbove0_IsAnError(string written)
    {
        var different = OnlyError(Plan(R(("TransactionCurrency", "\"EUR\""), ("Ratio", written))));
        var same      = OnlyError(Plan(R(("Ratio", written))));

        Assert.Equal("Ratio must be greater than 0.", different.Message);
        Assert.Equal("Ratio must be greater than 0.", same.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("1")]
    [InlineData("1.0")]
    [InlineData("1.000")]
    [InlineData("\"1\"")]
    public void WhenTheCurrenciesAreTheSame_TheRatioMayBeLeftOutOrBe1(string? written)
    {
        var tx = Only(Plan(written is null ? R() : R(("Ratio", written))));

        Assert.Equal(1m, tx.ExchangeRate);
        Assert.Equal(tx.Amount, tx.ConvertedAmount);
    }

    [Theory]
    [InlineData("2")]
    [InlineData("0.9")]
    [InlineData("1.0001")]
    public void WhenTheCurrenciesAreTheSame_ARatioOtherThan1_IsAnError(string written)
    {
        var error = OnlyError(Plan(R(("Ratio", written))));

        Assert.Equal("Ratio", error.Field);
        Assert.Equal("Ratio must be 1 (or left out) when the currency of the transaction is the currency of the account.", error.Message);
    }

    [Fact]
    public void AnUnknownCurrency_IsNotAlsoBlamedForTheMissingRatio()
    {
        var plan = Plan(R(("TransactionCurrency", "\"XXX\"")));

        Assert.Equal(["TransactionCurrency"], plan.Errors.Select(e => e.Field!));
    }

    // ── The date ─────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("2026-01-15 10:30", 1)]
    [InlineData("2026-07-15 10:30", 2)]
    public void TheDate_KeepsTheTimeAsWritten_AndGetsTheOffsetOfThatDay(string written, int offsetHours)
    {
        var tx = Only(Plan(R(("Timestamp", Q(written)))));

        Assert.Equal(DateTime.Parse(written, System.Globalization.CultureInfo.InvariantCulture), tx.TransactionDate.DateTime);
        Assert.Equal(TimeSpan.FromHours(offsetHours), tx.TransactionDate.Offset);
    }

    [Fact]
    public void TheDate_FollowsTheTimeZoneOfTheContext()
    {
        var tx = Only(Plan(Ctx(zone: Tokyo), R(("Timestamp", "\"2026-03-14 23:45\""))));

        Assert.Equal(new DateTime(2026, 3, 14, 23, 45, 0), tx.TransactionDate.DateTime);
        Assert.Equal(TimeSpan.FromHours(9), tx.TransactionDate.Offset);
    }

    [Theory]
    [InlineData("2026-03-29 02:00")]
    [InlineData("2026-03-29 02:30")]
    [InlineData("2026-03-29 02:59")]
    public void ATimeThatDoesNotExistInTheTimeZone_IsAnError(string written)
    {
        var error = OnlyError(Plan(R(("Timestamp", Q(written)))));

        Assert.Equal("Timestamp", error.Field);
        Assert.StartsWith("This time does not exist in the time zone of this computer", error.Message);
    }

    [Theory]
    [InlineData("2026-03-29 01:59")]
    [InlineData("2026-03-29 03:00")]
    public void TheTimesAroundTheMissingHour_AreFine(string written)
    {
        var tx = Only(Plan(R(("Timestamp", Q(written)))));

        Assert.Equal(DateTime.Parse(written, System.Globalization.CultureInfo.InvariantCulture), tx.TransactionDate.DateTime);
    }

    [Fact]
    public void ATimeThatHappensTwice_IsAccepted_WithTheTimeAsWritten()
    {
        var tx = Only(Plan(R(("Timestamp", "\"2026-10-25 02:30\""))));

        Assert.Equal(new DateTime(2026, 10, 25, 2, 30, 0), tx.TransactionDate.DateTime);
    }

    // ── Lengths ──────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Description", 512)]
    [InlineData("Note", 2048)]
    [InlineData("Counterparty", 128)]
    public void ATextOfTheMaximumLength_IsAccepted_OneLongerIsNot(string field, int max)
    {
        Assert.Empty(Plan(R((field, Q(new string('x', max))))).Errors);

        var error = OnlyError(Plan(R((field, Q(new string('x', max + 1))))));

        Assert.Equal(field, error.Field);
        Assert.Contains($"at most {max} characters", error.Message);
        Assert.Contains($"{max + 1}", error.Message);
    }

    [Fact]
    public void TheLengthIsCounted_InCharacters_OfTheTrimmedText()
    {
        var plan = Plan(R(("Description", Q("  " + new string('x', 512) + "  "))));

        Assert.Empty(plan.Errors);
    }

    [Theory]
    [InlineData("x", 128)]
    [InlineData("Parent > x", 128)]
    [InlineData("x > Child", 128)]
    public void ACategoryNameOfTheMaximumLength_IsAccepted_OneLongerIsNot(string pattern, int max)
    {
        string Write(int length) => pattern.Replace("x", new string('x', length));

        Assert.Empty(Plan(R(("Category", Q(Write(max))))).Errors);

        var error = OnlyError(Plan(R(("Category", Q(Write(max + 1))))));

        Assert.Equal("Category", error.Field);
        Assert.Contains($"at most {max} characters", error.Message);
    }

    [Fact]
    public void BothPartsOfACategory_AreCheckedForTheLength()
    {
        var plan = Plan(R(("Category", Q(new string('a', 129) + " > " + new string('b', 129)))));

        Assert.Equal(2, plan.Errors.Count);
        Assert.All(plan.Errors, e => Assert.Equal("Category", e.Field));
    }

    [Fact]
    public void ATagOf25Characters_IsAccepted_OneLongerIsNot()
    {
        Assert.Empty(Plan(R(("Tags", $"[{Q(new string('t', 25))}]"))).Errors);

        var error = OnlyError(Plan(R(("Tags", $"[{Q(new string('t', 26))}]"))));

        Assert.Equal("Tags", error.Field);
        Assert.Contains("at most 25 characters", error.Message);
    }

    [Fact]
    public void FiveTags_AreAccepted_SixAreNot()
    {
        Assert.Empty(Plan(R(("Tags", "[\"1\",\"2\",\"3\",\"4\",\"5\"]"))).Errors);

        var error = OnlyError(Plan(R(("Tags", "[\"1\",\"2\",\"3\",\"4\",\"5\",\"6\"]"))));

        Assert.Equal("Tags", error.Field);
        Assert.Equal("A transaction can have at most 5 tags.", error.Message);
    }

    [Fact]
    public void ATagGivenTwice_IsAnError_AlsoWhenTheCaseDiffers()
    {
        var error = OnlyError(Plan(R(("Tags", "[\"Food\",\"a\",\"FOOD\"]"))));

        Assert.Equal("Tags", error.Field);
        Assert.Equal("The tag \"FOOD\" is given more than once.", error.Message);
    }

    // ── Colour ───────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("#7C6AF7", "#7C6AF7")]
    [InlineData("#c96fdd", "#C96FDD")]
    [InlineData("#5b8cf5", "#5B8CF5")]
    public void AColour_OfThePalette_IsStoredAsThePaletteSpellsIt(string written, string expected)
    {
        var tx = Only(Plan(R(("Color", Q(written)))));

        Assert.Equal(expected, tx.Color);
    }

    [Theory]
    [InlineData("#000000")]
    [InlineData("red")]
    [InlineData("7C6AF7")]
    [InlineData("#7C6AF")]
    public void AColour_NotInThePalette_IsAnError(string written)
    {
        var error = OnlyError(Plan(R(("Color", Q(written)))));

        Assert.Equal("Color", error.Field);
        Assert.StartsWith("Color must be one of the colours of the application: #7C6AF7", error.Message);
    }

    // ── Categories ───────────────────────────────────────────────────────────────────────

    private static (Category Food, Category Groceries, IReadOnlyList<Category> All) SomeCategories()
    {
        var food      = Cat("Food");
        var groceries = Cat("Groceries", food.Id);
        var other     = Cat("Other");
        return (food, groceries, [food, groceries, other]);
    }

    [Theory]
    [InlineData("Food")]
    [InlineData("food")]
    [InlineData("FOOD")]
    [InlineData("  Food  ")]
    public void AMainCategory_ThatExists_IsUsed(string written)
    {
        var (food, _, all) = SomeCategories();

        var plan = Plan(Ctx(all), R(("Category", Q(written))));

        Assert.Equal(food.Id, Only(plan).CategoryId);
        Assert.Empty(plan.NewCategories);
        Assert.Empty(plan.NewCategoryPaths);
    }

    [Fact]
    public void AMainCategory_ThatDoesNotExist_IsCreated()
    {
        var (_, _, all) = SomeCategories();

        var plan = Plan(Ctx(all), R(("Category", "\"Fun\"")));

        var created = Assert.Single(plan.NewCategories);
        Assert.Equal("Fun", created.Name);
        Assert.Null(created.ParentId);
        Assert.NotEqual(Guid.Empty, created.Id);
        Assert.Equal(["Fun"], plan.NewCategoryPaths);
        Assert.Equal(created.Id, Only(plan).CategoryId);
    }

    [Fact]
    public void ASingleName_AlwaysMeansAMainCategory_EvenWhenASubcategoryHasThatName()
    {
        var (_, groceries, all) = SomeCategories();

        var plan = Plan(Ctx(all), R(("Category", "\"Groceries\"")));

        var created = Assert.Single(plan.NewCategories);
        Assert.Equal("Groceries", created.Name);
        Assert.Null(created.ParentId);
        Assert.NotEqual(groceries.Id, Only(plan).CategoryId);
        Assert.Equal(created.Id, Only(plan).CategoryId);
    }

    [Theory]
    [InlineData("Food > Groceries")]
    [InlineData("food>groceries")]
    [InlineData("  FOOD   >   GROCERIES  ")]
    public void ASubcategory_ThatExists_IsUsed(string written)
    {
        var (_, groceries, all) = SomeCategories();

        var plan = Plan(Ctx(all), R(("Category", Q(written))));

        Assert.Equal(groceries.Id, Only(plan).CategoryId);
        Assert.Empty(plan.NewCategories);
    }

    [Fact]
    public void ASubcategory_ThatDoesNotExist_IsCreatedUnderTheExistingParent()
    {
        var (food, _, all) = SomeCategories();

        var plan = Plan(Ctx(all), R(("Category", "\"Food > Snacks\"")));

        var created = Assert.Single(plan.NewCategories);
        Assert.Equal("Snacks", created.Name);
        Assert.Equal(food.Id, created.ParentId);
        Assert.Equal(["Food > Snacks"], plan.NewCategoryPaths);
        Assert.Equal(created.Id, Only(plan).CategoryId);
    }

    [Fact]
    public void WhenTheParentIsWrittenInAnotherCase_TheExistingParentIsUsed_NotAnotherOneCreated()
    {
        var (food, _, all) = SomeCategories();

        var plan = Plan(Ctx(all), R(("Category", "\"FOOD > Snacks\"")));

        Assert.Equal(food.Id, Assert.Single(plan.NewCategories).ParentId);
        Assert.Equal(["Food > Snacks"], plan.NewCategoryPaths);
    }

    [Fact]
    public void WhenNeitherPartExists_TheParentAndTheSubcategoryAreCreated_TheParentFirst()
    {
        var plan = Plan(Ctx(), R(("Category", "\"Travel > Hotels\"")));

        Assert.Equal(["Travel", "Hotels"], plan.NewCategories.Select(c => c.Name));
        Assert.Null(plan.NewCategories[0].ParentId);
        Assert.Equal(plan.NewCategories[0].Id, plan.NewCategories[1].ParentId);
        Assert.Equal(["Travel", "Travel > Hotels"], plan.NewCategoryPaths);
        Assert.Equal(plan.NewCategories[1].Id, Only(plan).CategoryId);
    }

    [Fact]
    public void ASubcategoryNameMayExistUnderAnotherParent()
    {
        var food  = Cat("Food");
        var home  = Cat("Home");
        var other = Cat("Other", food.Id);

        var plan = Plan(Ctx([food, home, other]), R(("Category", "\"Home > Other\"")));

        var created = Assert.Single(plan.NewCategories);
        Assert.Equal(home.Id, created.ParentId);
        Assert.NotEqual(other.Id, Only(plan).CategoryId);
    }

    [Theory]
    [InlineData("A > B > C")]
    [InlineData("A > B > C > D")]
    [InlineData("Parent -> Sub > Child")]
    public void ADeeperCategory_IsAnError(string written)
    {
        var plan = Plan(R(("Category", Q(written))));

        var error = OnlyError(plan);
        Assert.Equal("Category", error.Field);
        Assert.Equal("A category can have only two levels (\"Parent > Child\").", error.Message);
        Assert.Empty(plan.NewCategories);
    }

    [Theory]
    [InlineData("Food >")]
    [InlineData("> Groceries")]
    [InlineData("Food >   ")]
    [InlineData(">")]
    [InlineData("  >  ")]
    public void ACategory_WithAnEmptyPart_IsAnError(string written)
    {
        var error = OnlyError(Plan(R(("Category", Q(written)))));

        Assert.Equal("Category", error.Field);
        Assert.Equal("A part of the category is empty (use \"Parent > Child\").", error.Message);
    }

    [Fact]
    public void AnArchivedMainCategory_IsAnError()
    {
        var old = Cat("Old", archived: true);

        var plan = Plan(Ctx([old]), R(("Category", "\"old\"")));

        var error = OnlyError(plan);
        Assert.Equal("Category", error.Field);
        Assert.Equal("A category named \"old\" is archived: restore \"old\" in Categories first.", error.Message);
        Assert.Empty(plan.NewCategories);
    }

    [Fact]
    public void AnArchivedParent_IsAnError_AndNoSubcategoryIsCreatedUnderIt()
    {
        var old = Cat("Old", archived: true);

        var plan = Plan(Ctx([old]), R(("Category", "\"Old > Child\"")));

        var error = OnlyError(plan);
        Assert.Equal("Category", error.Field);
        Assert.Contains("archived", error.Message);
        Assert.Empty(plan.NewCategories);
    }

    [Fact]
    public void AnArchivedSubcategory_IsAnError()
    {
        var food = Cat("Food");
        var old  = Cat("Old", food.Id, archived: true);

        var plan = Plan(Ctx([food, old]), R(("Category", "\"Food > Old\"")));

        var error = OnlyError(plan);
        Assert.Equal("Category", error.Field);
        Assert.Contains("archived", error.Message);
        Assert.Empty(plan.NewCategories);
    }

    [Fact]
    public void AnActiveCategory_IsPreferred_ToAnArchivedOneOfTheSameName()
    {
        var archived = Cat("Food", archived: true);
        var active   = Cat("Food");

        var plan = Plan(Ctx([archived, active]), R(("Category", "\"Food\"")));

        Assert.Equal(active.Id, Only(plan).CategoryId);
    }

    [Fact]
    public void ACategoryCreatedByOneRow_IsUsedByTheNextOnes_WhateverTheCase_AndKeepsTheFirstSpelling()
    {
        var plan = Plan(Ctx(), R(("Category", "\"Fun\"")), R(("Category", "\"fun\"")), R(("Category", "\"FUN\"")));

        var created = Assert.Single(plan.NewCategories);
        Assert.Equal("Fun", created.Name);
        Assert.Equal(3, plan.Transactions.Count);
        Assert.All(plan.Transactions, t => Assert.Equal(created.Id, t.CategoryId));
    }

    [Fact]
    public void AParentCreatedByOneRow_IsUsedByTheNextOnes()
    {
        var plan = Plan(Ctx(),
            R(("Category", "\"Travel > Hotels\"")),
            R(("Category", "\"travel > Flights\"")),
            R(("Category", "\"Travel\"")),
            R(("Category", "\"Travel > hotels\"")));

        Assert.Equal(["Travel", "Hotels", "Flights"], plan.NewCategories.Select(c => c.Name));
        Assert.Equal(["Travel", "Travel > Hotels", "Travel > Flights"], plan.NewCategoryPaths);
        var travel = plan.NewCategories[0];
        Assert.Equal(travel.Id, plan.NewCategories[1].ParentId);
        Assert.Equal(travel.Id, plan.NewCategories[2].ParentId);
        Assert.Equal(travel.Id, plan.Transactions[2].CategoryId);
        Assert.Equal(plan.NewCategories[1].Id, plan.Transactions[3].CategoryId);
    }

    // ── Counterparties ───────────────────────────────────────────────────────────────────

    [Fact]
    public void AnExpense_UsesAnExistingPayee_WhateverTheCase()
    {
        var shop = Cp("Shop", CounterpartyKind.Payee);

        var plan = Plan(Ctx(counterparties: [shop]), R(("Counterparty", "\"SHOP\"")));

        Assert.Equal(shop.Id, Only(plan).CounterpartyId);
        Assert.Empty(plan.NewCounterparties);
    }

    [Fact]
    public void AnIncome_UsesAnExistingPayer()
    {
        var employer = Cp("Employer", CounterpartyKind.Payer);

        var plan = Plan(Ctx(counterparties: [employer]), R(("Type", "\"Income\""), ("Counterparty", "\"employer\"")));

        Assert.Equal(employer.Id, Only(plan).CounterpartyId);
        Assert.Empty(plan.NewCounterparties);
    }

    [Fact]
    public void ACounterpartyThatDoesNotExist_IsCreated_AsAPayeeForAnExpense_AndAPayerForAnIncome()
    {
        var plan = Plan(Ctx(),
            R(("Counterparty", "\"Shop\"")),
            R(("Type", "\"Income\""), ("Counterparty", "\"Employer\"")));

        Assert.Equal([("Shop", CounterpartyKind.Payee), ("Employer", CounterpartyKind.Payer)],
            plan.NewCounterparties.Select(c => (c.Name, c.Kind)));
        Assert.Equal(plan.NewCounterparties[0].Id, plan.Transactions[0].CounterpartyId);
        Assert.Equal(plan.NewCounterparties[1].Id, plan.Transactions[1].CounterpartyId);
    }

    [Fact]
    public void APayee_IsNotUsedAsAPayer_AndTheOtherWayRound()
    {
        var shop = Cp("Shop", CounterpartyKind.Payee);

        var plan = Plan(Ctx(counterparties: [shop]), R(("Type", "\"Income\""), ("Counterparty", "\"Shop\"")));

        var created = Assert.Single(plan.NewCounterparties);
        Assert.Equal(CounterpartyKind.Payer, created.Kind);
        Assert.NotEqual(shop.Id, Only(plan).CounterpartyId);
    }

    [Fact]
    public void TheSameName_AsAPayeeAndAsAPayer_GivesTwoCounterparties()
    {
        var plan = Plan(Ctx(), R(("Counterparty", "\"Bob\"")), R(("Type", "\"Income\""), ("Counterparty", "\"Bob\"")));

        Assert.Equal([CounterpartyKind.Payee, CounterpartyKind.Payer], plan.NewCounterparties.Select(c => c.Kind));
    }

    [Fact]
    public void AnArchivedCounterparty_IsAnError()
    {
        var old = Cp("Old", CounterpartyKind.Payee, archived: true);

        var plan = Plan(Ctx(counterparties: [old]), R(("Counterparty", "\"old\"")));

        var error = OnlyError(plan);
        Assert.Equal("Counterparty", error.Field);
        Assert.Equal("A payee named \"old\" is archived: restore it in Counterparties first.", error.Message);
        Assert.Empty(plan.NewCounterparties);
    }

    [Fact]
    public void AnArchivedPayer_IsNamedAPayer_InTheError()
    {
        var old = Cp("Old", CounterpartyKind.Payer, archived: true);

        var error = OnlyError(Plan(Ctx(counterparties: [old]), R(("Type", "\"Income\""), ("Counterparty", "\"Old\""))));

        Assert.Equal("A payer named \"Old\" is archived: restore it in Counterparties first.", error.Message);
    }

    [Fact]
    public void AnArchivedPayee_DoesNotBlockAPayerOfTheSameName()
    {
        var old = Cp("Old", CounterpartyKind.Payee, archived: true);

        var plan = Plan(Ctx(counterparties: [old]), R(("Type", "\"Income\""), ("Counterparty", "\"Old\"")));

        Assert.Equal(CounterpartyKind.Payer, Assert.Single(plan.NewCounterparties).Kind);
    }

    [Fact]
    public void AnActiveCounterparty_IsPreferred_ToAnArchivedOneOfTheSameName()
    {
        var archived = Cp("Shop", CounterpartyKind.Payee, archived: true);
        var active   = Cp("Shop", CounterpartyKind.Payee);

        var plan = Plan(Ctx(counterparties: [archived, active]), R(("Counterparty", "\"Shop\"")));

        Assert.Equal(active.Id, Only(plan).CounterpartyId);
    }

    [Fact]
    public void ACounterpartyCreatedByOneRow_IsUsedByTheNextOnes_AndKeepsTheFirstSpelling()
    {
        var plan = Plan(Ctx(), R(("Counterparty", "\"Shop\"")), R(("Counterparty", "\"SHOP\"")));

        var created = Assert.Single(plan.NewCounterparties);
        Assert.Equal("Shop", created.Name);
        Assert.All(plan.Transactions, t => Assert.Equal(created.Id, t.CounterpartyId));
    }

    // ── Tags ─────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void TheTags_UseTheExistingOnes_WhateverTheCase_AndCreateTheMissingOnes_InTheOrderGiven()
    {
        var food = Tg("food");
        var trip = Tg("Trip");

        var plan = Plan(Ctx(tags: [food, trip]), R(("Tags", "[\"New\",\"FOOD\",\"trip\",\"Other\"]")));

        var tx = Only(plan);
        Assert.Equal(["New", "Other"], plan.NewTags.Select(t => t.Name));
        Assert.Equal([plan.NewTags[0].Id, food.Id, trip.Id, plan.NewTags[1].Id], tx.TagIds);
    }

    [Fact]
    public void AnArchivedTag_IsAnError_AndAnActiveOneOfTheSameNameIsPreferred()
    {
        var old = Tg("Old", archived: true);

        var plan = Plan(Ctx(tags: [old]), R(("Tags", "[\"old\"]")));

        var error = OnlyError(plan);
        Assert.Equal("Tags", error.Field);
        Assert.Equal("A tag named \"old\" is archived: restore it in Tags first.", error.Message);
        Assert.Empty(plan.NewTags);

        var active = Tg("Old");
        var fine   = Plan(Ctx(tags: [old, active]), R(("Tags", "[\"old\"]")));
        Assert.Equal([active.Id], Only(fine).TagIds);
    }

    [Fact]
    public void ATagCreatedByOneRow_IsUsedByTheNextOnes_AndKeepsTheFirstSpelling()
    {
        var plan = Plan(Ctx(), R(("Tags", "[\"Trip\"]")), R(("Tags", "[\"TRIP\",\"x\"]")));

        Assert.Equal(["Trip", "x"], plan.NewTags.Select(t => t.Name));
        Assert.Equal(plan.NewTags[0].Id, plan.Transactions[0].TagIds[0]);
        Assert.Equal(plan.NewTags[0].Id, plan.Transactions[1].TagIds[0]);
    }

    // ── A row with a problem creates nothing ─────────────────────────────────────────────

    [Fact]
    public void ARowWithAProblem_CreatesNothing()
    {
        var plan = Plan(Ctx(), R(
            ("Total", "0"),
            ("Category", "\"Ghost > Child\""),
            ("Counterparty", "\"Ghost\""),
            ("Tags", "[\"ghost\"]")));

        Assert.Single(plan.Errors);
        Assert.Empty(plan.Transactions);
        Assert.Empty(plan.NewCategories);
        Assert.Empty(plan.NewCategoryPaths);
        Assert.Empty(plan.NewCounterparties);
        Assert.Empty(plan.NewTags);
    }

    [Fact]
    public void ARowWithAProblemOfTheParser_InAnOptionalField_IsNotPlanned()
    {
        var plan = Plan(Ctx(), R(("Description", "5"), ("Category", "\"Ghost\"")));

        var error = Assert.Single(plan.Errors);
        Assert.Equal("Description", error.Field);
        Assert.Empty(plan.Transactions);
        Assert.Empty(plan.NewCategories);
    }

    [Fact]
    public void ARowWithAProblem_ThatCameFromTheParser_CreatesNothing()
    {
        var plan = Plan(Ctx(), R(("Type", "\"Expence\""), ("Category", "\"Ghost\""), ("Tags", "[\"ghost\"]")));

        Assert.Single(plan.Errors);
        Assert.Empty(plan.NewCategories);
        Assert.Empty(plan.NewTags);
    }

    [Fact]
    public void AProblemInOneField_DoesNotLetTheOtherFieldsOfThatRowCreateAnything()
    {
        var plan = Plan(Ctx(), R(("Category", "\"Ghost\""), ("Tags", $"[\"ghost\",{Q(new string('t', 26))}]")));

        Assert.Single(plan.Errors);
        Assert.Empty(plan.NewCategories);
        Assert.Empty(plan.NewTags);
    }

    [Fact]
    public void WhatAFailedRowWouldHaveCreated_IsNotFoundByTheNextRows()
    {
        var plan = Plan(Ctx(),
            R(("Total", "0"), ("Category", "\"Ghost\""), ("Tags", "[\"ghost\"]")),
            R(("Category", "\"ghost\""), ("Tags", "[\"GHOST\"]")));

        // The second row creates them itself, with its own spelling.
        Assert.Equal("ghost", Assert.Single(plan.NewCategories).Name);
        Assert.Equal("GHOST", Assert.Single(plan.NewTags).Name);
        Assert.Single(plan.Transactions);
        Assert.Single(plan.Errors);
    }

    [Fact]
    public void TheCorrectRows_ArePlanned_AlsoWhenAnotherRowHasAProblem()
    {
        var plan = Plan(Ctx(), R(), R(("Total", "0")), R());

        Assert.True(plan.HasErrors);
        Assert.Equal(2, plan.Transactions.Count);
        Assert.Equal([2], plan.Errors.Select(e => e.Row));
    }

    // ── All the problems are reported ────────────────────────────────────────────────────

    [Fact]
    public void EveryProblemOfARow_IsReported()
    {
        var plan = Plan(Ctx(), R(
            ("Total", "-1"),
            ("TransactionCurrency", "\"XXX\""),
            ("AccountCurrency", "\"EUR\""),
            ("Timestamp", "\"2026-03-29 02:30\""),
            ("Color", "\"red\""),
            ("Category", "\"A > B > C\""),
            ("Tags", "[\"a\",\"A\"]")));

        Assert.Equal(
            ["Total", "TransactionCurrency", "AccountCurrency", "Timestamp", "Color", "Category", "Tags"],
            plan.Errors.Select(e => e.Field!));
        Assert.All(plan.Errors, e => Assert.Equal(1, e.Row));
    }

    [Fact]
    public void TheProblemsOfTheParser_AndOfThePlanner_AreReportedTogether_InTheOrderOfTheRows()
    {
        var plan = Plan(Ctx(),
            R(("Type", "\"Expence\""), ("TransactionCurrency", "\"XXX\"")),
            R(),
            R(("Total", "\"abc\""), ("Color", "\"red\"")));

        Assert.Equal(
            [(1, "Type"), (1, "TransactionCurrency"), (3, "Total"), (3, "Color")],
            plan.Errors.Select(e => (e.Row, e.Field!)));
    }

    [Fact]
    public void AValueTheParserCouldNotRead_DoesNotStopTheOtherChecks()
    {
        var plan = Plan(Ctx(), R(("Total", "\"abc\""), ("Description", Q(new string('x', 513)))));

        Assert.Equal(["Total", "Description"], plan.Errors.Select(e => e.Field!));
    }

    // ── Warnings and the summary ─────────────────────────────────────────────────────────

    [Fact]
    public void TheWarningsOfTheParser_ArePassedOn()
    {
        var plan = Plan(Ctx(), R(("Foo", "1")), R(("Timestamp", "\"2026-03-14T09:30:00Z\"")));

        Assert.False(plan.HasErrors);
        Assert.Equal([(1, "Foo"), (2, "Timestamp")], plan.Warnings.Select(w => (w.Row, w.Field!)));
    }

    [Fact]
    public void TheSummary_CountsTheTransactions_AndGivesTheFirstAndTheLastDate()
    {
        var plan = Plan(Ctx(),
            R(("Timestamp", "\"2026-03-14 09:30\"")),
            R(("Type", "\"Income\""), ("Timestamp", "\"2026-01-02 08:00\"")),
            R(("Timestamp", "\"2026-05-20 23:59\"")),
            R(("Type", "\"Income\""), ("Timestamp", "\"2026-04-01 00:00\"")),
            R(("Timestamp", "\"2026-03-01 12:00\"")));

        Assert.Equal(3, plan.ExpenseCount);
        Assert.Equal(2, plan.IncomeCount);
        Assert.Equal(new DateTime(2026, 1, 2, 8, 0, 0), plan.FirstDate);
        Assert.Equal(new DateTime(2026, 5, 20, 23, 59, 0), plan.LastDate);
    }

    [Fact]
    public void TheSummary_CountsOnlyTheCorrectRows()
    {
        var plan = Plan(Ctx(),
            R(("Timestamp", "\"2026-03-14 09:30\"")),
            R(("Timestamp", "\"2020-01-01 09:30\""), ("Total", "0")),
            R(("Type", "\"Income\""), ("Timestamp", "\"2030-01-01 09:30\""), ("Color", "\"red\"")));

        Assert.Equal(1, plan.ExpenseCount);
        Assert.Equal(0, plan.IncomeCount);
        Assert.Equal(new DateTime(2026, 3, 14, 9, 30, 0), plan.FirstDate);
        Assert.Equal(new DateTime(2026, 3, 14, 9, 30, 0), plan.LastDate);
    }

    [Fact]
    public void WithoutAnyCorrectRow_ThereAreNoDates()
    {
        var plan = Plan(Ctx(), R(("Total", "0")));

        Assert.Null(plan.FirstDate);
        Assert.Null(plan.LastDate);
        Assert.Equal(0, plan.ExpenseCount);
        Assert.Equal(0, plan.IncomeCount);
    }

    [Fact]
    public void TheContext_IsNotChanged_ByPlanning()
    {
        var categories = new List<Category>();
        var tags       = new List<Tag>();
        var context    = Ctx(categories, tags: tags);

        Plan(context, R(("Category", "\"Fun\""), ("Tags", "[\"x\"]")));

        Assert.Empty(categories);
        Assert.Empty(tags);
        Assert.Empty(context.Categories);
        Assert.Empty(context.Tags);
    }
}
