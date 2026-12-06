using WhereIsMyMoney.Core.Import.DebitAndCredit;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Importers.DebitAndCredit;

namespace WhereIsMyMoney.Core.Tests;

/// <summary>
/// Planning an import from Debit&amp;Credit: what the data of D&amp;C becomes in WIMM, what is left out and why, what is already
/// imported. The plan is a preview: nothing is stored.
/// </summary>
public class DebitAndCreditImportPlannerTests
{
    private static readonly Currency Chf = new() { Code = "CHF", Name = "Franc" };
    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };
    private static readonly Currency Pln = new() { Code = "PLN", Name = "Zloty" };

    private static readonly TimeZoneInfo Zurich = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");
    private static readonly DateTimeOffset Noon = new(2026, 3, 14, 12, 0, 0, TimeSpan.Zero);

    // ── Helpers ──────────────────────────────────────────────────────────────────────────

    private static DebitAndCreditAccount Src(string id, string name = "Main", string currency = "CHF", bool hidden = false) =>
        new(id, name, currency, hidden);

    private static DebitAndCreditTransaction Tx(
        string id, string account, DebitAndCreditTransactionType type, decimal amount, DateTimeOffset? date = null,
        string[]? path = null, string? payee = null, string? description = null, string? notes = null, string? tag = null,
        string? linked = null, bool upcoming = false) =>
        new(id, account, type, amount, date ?? Noon, path ?? [], payee, description, notes, tag, linked, upcoming);

    /// <summary>An expense: D&amp;C stores it as a negative amount.</summary>
    private static DebitAndCreditTransaction Exp(string id, string account, decimal amount, DateTimeOffset? date = null,
        string[]? path = null, string? payee = null, string? description = null, string? notes = null, string? tag = null) =>
        Tx(id, account, DebitAndCreditTransactionType.Expense, -amount, date, path, payee, description, notes, tag);

    private static DebitAndCreditTransaction Inc(string id, string account, decimal amount, DateTimeOffset? date = null,
        string[]? path = null, string? payee = null, string? description = null, string? notes = null, string? tag = null) =>
        Tx(id, account, DebitAndCreditTransactionType.Income, amount, date, path, payee, description, notes, tag);

    /// <summary>The two legs of a transfer: the first leaves its account (negative), the second arrives (positive).</summary>
    private static DebitAndCreditTransaction[] Transfer(
        string outId, string fromAccount, decimal outAmount, string inId, string toAccount, decimal inAmount,
        DateTimeOffset? date = null, DateTimeOffset? inDate = null) =>
    [
        Tx(outId, fromAccount, DebitAndCreditTransactionType.Transfer, -outAmount, date, linked: inId),
        Tx(inId, toAccount, DebitAndCreditTransactionType.Transfer, inAmount, inDate ?? date, linked: outId),
    ];

    private static DebitAndCreditData Data(
        IEnumerable<DebitAndCreditAccount> accounts, IEnumerable<DebitAndCreditTransaction> transactions,
        IEnumerable<string>? skipped = null) =>
        new(accounts.ToList(), transactions.ToList(), (skipped ?? []).ToList());

    private static DebitAndCreditImportContext Ctx(
        IEnumerable<Account>? accounts = null, IEnumerable<Category>? categories = null,
        IEnumerable<Counterparty>? counterparties = null, IEnumerable<Tag>? tags = null, IEnumerable<string>? imported = null) => new()
    {
        Accounts                = accounts?.ToList() ?? [],
        Currencies              = [Chf, Eur, Pln],
        Categories              = categories?.ToList() ?? [],
        Counterparties          = counterparties?.ToList() ?? [],
        Tags                    = tags?.ToList() ?? [],
        ImportedTransactionIds  = new HashSet<string>(imported ?? []),
    };

    /// <summary>Selects the accounts, each to be created new.</summary>
    private static DebitAndCreditImportRequest Select(params string[] ids) => new()
    {
        Accounts = ids.ToDictionary(id => id, _ => AccountChoice.CreateNew),
        TimeZone = Zurich,
    };

    private static DebitAndCreditImportPlan Plan(DebitAndCreditData data, DebitAndCreditImportContext context, DebitAndCreditImportRequest request) =>
        DebitAndCreditImportPlanner.Plan(data, context, request);

    private static DebitAndCreditImportPlan PlanOne(DebitAndCreditTransaction transaction, DebitAndCreditImportContext? context = null) =>
        Plan(Data([Src("a")], [transaction]), context ?? Ctx(), Select("a"));

    private static Account Existing(string name = "Main", Currency? currency = null, string? externalId = null, bool archived = false,
        int sortOrder = 0) => new()
    {
        Id = Guid.CreateVersion7(), Name = name, Currency = currency ?? Chf, IsArchived = archived, SortOrder = sortOrder,
        ExternalSource = externalId is null ? null : ExternalSources.DebitAndCredit, ExternalId = externalId,
    };

    private static DebitAndCreditAccountPlan AccountPlan(DebitAndCreditImportPlan plan, string id) =>
        plan.Accounts.Single(a => a.Source.Id == id);

    // ── Choosing the account ─────────────────────────────────────────────────────────────

    [Fact]
    public void WithoutAnExistingAccount_TheDefaultIsToCreateANewOne()
    {
        Assert.True(DebitAndCreditImportPlanner.DefaultChoice(Src("a"), []).IsNew);
    }

    [Theory]
    [InlineData("Main")]
    [InlineData("main")]
    [InlineData("  MAIN ")]
    public void AnAccountOfTheSameCurrencyAndTheSameName_IsTheDefault_IgnoringCaseAndSpaces(string name)
    {
        var existing = Existing(name);

        var choice = DebitAndCreditImportPlanner.DefaultChoice(Src("a", "Main", "CHF"), [existing]);

        Assert.Equal(existing.Id, choice.ExistingAccountId);
    }

    [Fact]
    public void TheSpacesAroundTheNameOfTheOriginal_DoNotMatter_Either()
    {
        var existing = Existing("Main");

        Assert.Equal(existing.Id, DebitAndCreditImportPlanner.DefaultChoice(Src("a", "  main  "), [existing]).ExistingAccountId);
    }

    [Fact]
    public void AnAccountOfTheSameNameButAnotherCurrency_IsNotTheDefault()
    {
        Assert.True(DebitAndCreditImportPlanner.DefaultChoice(Src("a", "Main", "CHF"), [Existing("Main", Eur)]).IsNew);
    }

    [Fact]
    public void AnAccountOfTheSameCurrencyButAnotherName_IsNotTheDefault()
    {
        Assert.True(DebitAndCreditImportPlanner.DefaultChoice(Src("a", "Main", "CHF"), [Existing("Savings")]).IsNew);
    }

    [Fact]
    public void AnArchivedAccountOfTheSameNameAndCurrency_IsNotTheDefault()
    {
        Assert.True(DebitAndCreditImportPlanner.DefaultChoice(Src("a", "Main", "CHF"), [Existing("Main", archived: true)]).IsNew);
    }

    [Fact]
    public void WhenSeveralAccountsHaveTheSameNameAndCurrency_TheFirstOneIsTheDefault()
    {
        var first  = Existing("Main");
        var second = Existing("Main");

        Assert.Equal(first.Id, DebitAndCreditImportPlanner.DefaultChoice(Src("a"), [first, second]).ExistingAccountId);
    }

    [Fact]
    public void AnAccountThatWasImportedBefore_IsRecognisedByItsExternalId_EvenWhenItWasRenamed()
    {
        var imported  = Existing("Renamed", externalId: "a");
        var sameName  = Existing("Main");

        var choice = DebitAndCreditImportPlanner.DefaultChoice(Src("a", "Main"), [sameName, imported]);

        Assert.Equal(imported.Id, choice.ExistingAccountId);
    }

    [Fact]
    public void WhenSeveralAccountsWereImported_TheOneOfThisIdIsChosen()
    {
        var first  = Existing("First", externalId: "x");
        var second = Existing("Second", externalId: "a");

        Assert.Equal(second.Id, DebitAndCreditImportPlanner.DefaultChoice(Src("a", "Zzz"), [first, second]).ExistingAccountId);
    }

    [Fact]
    public void AnAccountImportedBefore_IsRecognisedAlsoWhenItIsArchived_SoThePlanCanSayWhy()
    {
        var imported = Existing("Main", externalId: "a", archived: true);

        Assert.Equal(imported.Id, DebitAndCreditImportPlanner.DefaultChoice(Src("a"), [imported]).ExistingAccountId);
    }

    [Fact]
    public void TheExternalIdOfAnotherSource_DoesNotRecogniseAnAccount()
    {
        var other = Existing("Elsewhere") with { ExternalSource = "Other", ExternalId = "a" };

        Assert.True(DebitAndCreditImportPlanner.DefaultChoice(Src("a", "Main"), [other]).IsNew);
    }

    // ── The accounts of the plan ─────────────────────────────────────────────────────────

    [Fact]
    public void ANewAccount_HasTheNameTheCurrencyAndTheHiddenFlagOfTheOriginal_AndNoBalanceNoIconNoColour()
    {
        var plan = Plan(Data([Src("a", "Savings", "EUR", hidden: true), Src("b", "Cash")], []), Ctx(), Select("a", "b"));

        Assert.Equal(["Savings", "Cash"], plan.NewAccounts.Select(a => a.Name));
        var savings = plan.NewAccounts[0];
        Assert.Equal("EUR", savings.Currency.Code);
        Assert.True(savings.IsHidden);
        Assert.False(plan.NewAccounts[1].IsHidden);
        Assert.Equal(0m, savings.InitialBalance);
        Assert.Null(savings.Icon);
        Assert.Null(savings.Color);
        Assert.Null(savings.Group);
        Assert.False(savings.IsArchived);
        Assert.NotEqual(Guid.Empty, savings.Id);
    }

    [Fact]
    public void ANewAccount_RemembersWhereItCameFrom()
    {
        var plan = Plan(Data([Src("acc-uuid")], []), Ctx(), Select("acc-uuid"));

        var account = Assert.Single(plan.NewAccounts);
        Assert.Equal(ExternalSources.DebitAndCredit, account.ExternalSource);
        Assert.Equal("acc-uuid", account.ExternalId);
    }

    [Fact]
    public void NewAccounts_AreAddedAfterTheExistingOnes_InTheOrderOfTheOriginal()
    {
        var plan = Plan(
            Data([Src("a", "A"), Src("b", "B")], []),
            Ctx([Existing("X", sortOrder: 3), Existing("Y", sortOrder: 7)]),
            Select("a", "b"));

        Assert.Equal([8, 9], plan.NewAccounts.Select(a => a.SortOrder));
    }

    [Fact]
    public void WithoutAnyAccount_TheNewOnesStartAtTheBeginning()
    {
        var plan = Plan(Data([Src("a", "A"), Src("b", "B")], []), Ctx(), Select("a", "b"));

        Assert.Equal([0, 1], plan.NewAccounts.Select(a => a.SortOrder));
    }

    [Fact]
    public void ANewAccountWithoutTransactions_IsStillCreated()
    {
        var plan = Plan(Data([Src("a")], []), Ctx(), Select("a"));

        Assert.Single(plan.NewAccounts);
        Assert.Empty(plan.Transactions);
    }

    [Fact]
    public void ANewAccountThatIsTooLong_IsCutToTheLimit()
    {
        var plan = Plan(Data([Src("a", new string('x', 200))], []), Ctx(), Select("a"));

        Assert.Equal(Account.MaxNameLength, Assert.Single(plan.NewAccounts).Name.Length);
    }

    [Fact]
    public void ANameOfOnlySpaces_IsAProblemOfTheAccount()
    {
        var plan = Plan(Data([Src("a", "   ")], [Exp("t", "a", 5m)]), Ctx(), Select("a"));

        Assert.Empty(plan.NewAccounts);
        Assert.Empty(plan.Transactions);
        Assert.Contains("no name", AccountPlan(plan, "a").Problem, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AnExistingAccount_IsUsedAsItIs_AndNothingIsCreatedForIt()
    {
        var existing = Existing("Main");
        var request  = Select("a") with { Accounts = new Dictionary<string, AccountChoice> { ["a"] = AccountChoice.AssignTo(existing.Id) } };

        var plan = Plan(Data([Src("a")], [Exp("t", "a", 5m)]), Ctx([existing]), request);

        Assert.Empty(plan.NewAccounts);
        Assert.Equal(existing.Id, Assert.Single(plan.Transactions).AccountId);
    }

    [Fact]
    public void ANewAccount_IsTheAccountOfItsTransactions()
    {
        var plan = Plan(Data([Src("a")], [Exp("t", "a", 5m)]), Ctx(), Select("a"));

        Assert.Equal(Assert.Single(plan.NewAccounts).Id, Assert.Single(plan.Transactions).AccountId);
    }

    [Fact]
    public void ACurrencyThatTheApplicationDoesNotKnow_IsAProblemOfTheAccount_NotOfTheOthers()
    {
        var plan = Plan(
            Data([Src("a", "Odd", "XYZ"), Src("b", "Fine", "CHF")], [Exp("t1", "a", 5m), Exp("t2", "b", 6m)]),
            Ctx(), Select("a", "b"));

        Assert.Equal(["Fine"], plan.NewAccounts.Select(a => a.Name));
        Assert.Equal(["t2"], plan.Transactions.Select(t => t.ExternalId));
        Assert.Contains("XYZ", AccountPlan(plan, "a").Problem);
        var omitted = Assert.Single(plan.Omitted);
        Assert.Equal("Odd", omitted.Account);
        Assert.Contains("XYZ", omitted.Reason);
        Assert.Null(AccountPlan(plan, "b").Problem);
    }

    [Fact]
    public void AnArchivedAccount_CannotTakeTransactions()
    {
        var archived = Existing("Main", archived: true);
        var request  = Select("a") with { Accounts = new Dictionary<string, AccountChoice> { ["a"] = AccountChoice.AssignTo(archived.Id) } };

        var plan = Plan(Data([Src("a")], [Exp("t", "a", 5m)]), Ctx([archived]), request);

        Assert.Empty(plan.Transactions);
        Assert.Contains("archived", AccountPlan(plan, "a").Problem);
        Assert.Contains("archived", Assert.Single(plan.Omitted).Reason);
    }

    [Fact]
    public void AnExistingAccountThatIsNotThere_IsAProblemOfTheAccount()
    {
        var request = Select("a") with { Accounts = new Dictionary<string, AccountChoice> { ["a"] = AccountChoice.AssignTo(Guid.NewGuid()) } };

        var plan = Plan(Data([Src("a")], [Exp("t", "a", 5m)]), Ctx(), request);

        Assert.Empty(plan.Transactions);
        Assert.Contains("not found", AccountPlan(plan, "a").Problem);
    }

    [Fact]
    public void AnExistingAccountOfAnotherCurrency_IsAProblemOfTheAccount()
    {
        var eur     = Existing("Main", Eur);
        var request = Select("a") with { Accounts = new Dictionary<string, AccountChoice> { ["a"] = AccountChoice.AssignTo(eur.Id) } };

        var plan = Plan(Data([Src("a", "Main", "CHF")], [Exp("t", "a", 5m)]), Ctx([eur]), request);

        Assert.Empty(plan.Transactions);
        Assert.Contains("currency", AccountPlan(plan, "a").Problem);
    }

    [Fact]
    public void AnAccountThatIsNotSelected_IsListedButNothingOfItIsImported()
    {
        var plan = Plan(Data([Src("a"), Src("b", "Other")], [Exp("t1", "a", 5m), Exp("t2", "b", 6m)]), Ctx(), Select("a"));

        Assert.Equal(["a", "b"], plan.Accounts.Select(a => a.Source.Id));
        Assert.True(AccountPlan(plan, "a").IsSelected);
        Assert.False(AccountPlan(plan, "b").IsSelected);
        Assert.Equal(["t1"], plan.Transactions.Select(t => t.ExternalId));
        Assert.Single(plan.NewAccounts);
    }

    [Fact]
    public void ATransactionOfAnAccountThatTheDataDoesNotHave_IsNotPlanned_AndDoesNotBreakThePlan()
    {
        var plan = Plan(Data([Src("a")], [Exp("t", "ghost", 5m)]), Ctx(), Select("a", "ghost"));

        Assert.Empty(plan.Transactions);
        Assert.Empty(plan.Errors);
    }

    [Fact]
    public void TheChoiceOfAnAccount_IsKeptInThePlan_AndIsNothingForAnAccountThatIsNotSelected()
    {
        var existing = Existing("Main");
        var request = Select("a") with { Accounts = new Dictionary<string, AccountChoice>
        {
            ["a"] = AccountChoice.AssignTo(existing.Id), ["c"] = AccountChoice.CreateNew,
        } };

        var plan = Plan(Data([Src("a"), Src("b", "Other"), Src("c", "Third")], []), Ctx([existing]), request);

        Assert.Equal(existing.Id, AccountPlan(plan, "a").Choice!.ExistingAccountId);
        Assert.Null(AccountPlan(plan, "b").Choice);
        Assert.True(AccountPlan(plan, "c").Choice!.IsNew);
    }

    [Fact]
    public void ASelectionThatNamesAnUnknownAccount_IsIgnored()
    {
        var plan = Plan(Data([Src("a")], [Exp("t", "a", 5m)]), Ctx(), Select("a", "no-such"));

        Assert.Single(plan.NewAccounts);
        Assert.Single(plan.Transactions);
    }

    // ── Expenses and incomes ────────────────────────────────────────────────────────────

    [Fact]
    public void AnExpense_IsTheAbsoluteAmount_ADebit_InTheCurrencyOfTheAccount()
    {
        var plan = PlanOne(Exp("tx-1", "a", 25.5m));

        var transaction = Assert.Single(plan.Transactions);
        Assert.Equal(TransactionType.Expense, transaction.Type);
        Assert.Equal(25.5m, transaction.Amount);
        Assert.Equal(25.5m, transaction.ConvertedAmount);
        Assert.True(transaction.IsDebit);
        Assert.Equal("CHF", transaction.Currency.Code);
        Assert.Equal("CHF", transaction.AccountCurrencyCode);
        Assert.Equal(1m, transaction.ExchangeRate);
    }

    [Fact]
    public void AnIncome_IsAPositiveAmount_ACredit()
    {
        var transaction = Assert.Single(PlanOne(Inc("tx-1", "a", 100m)).Transactions);

        Assert.Equal(TransactionType.Income, transaction.Type);
        Assert.Equal(100m, transaction.Amount);
        Assert.False(transaction.IsDebit);
    }

    [Fact]
    public void TheType_FollowsTheSignOfTheAmount_NotTheTypeOfTheRow()
    {
        var plan = Plan(
            Data([Src("a")],
            [
                Tx("income-negative", "a", DebitAndCreditTransactionType.Income, -7m),
                Tx("expense-positive", "a", DebitAndCreditTransactionType.Expense, 8m),
            ]),
            Ctx(), Select("a"));

        var byId = plan.Transactions.ToDictionary(t => t.ExternalId!);
        Assert.Equal(TransactionType.Expense, byId["income-negative"].Type);
        Assert.Equal(TransactionType.Income, byId["expense-positive"].Type);
    }

    [Fact]
    public void AnImportedTransaction_RemembersWhereItCameFrom_AndIsMarkedAsImported()
    {
        var transaction = Assert.Single(PlanOne(Exp("the-uuid", "a", 5m)).Transactions);

        Assert.Equal(ExternalSources.DebitAndCredit, transaction.ExternalSource);
        Assert.Equal("the-uuid", transaction.ExternalId);
        Assert.True(transaction.IsImported);
        Assert.False(transaction.IsEdited);
        Assert.False(transaction.IsScheduled);
        Assert.Null(transaction.ImportedAt);   // stamped when it is stored
        Assert.NotEqual(Guid.Empty, transaction.Id);
    }

    [Fact]
    public void EveryTransaction_GetsItsOwnId()
    {
        var plan = Plan(Data([Src("a")], [Exp("t1", "a", 1m), Exp("t2", "a", 2m)]), Ctx(), Select("a"));

        Assert.Equal(2, plan.Transactions.Select(t => t.Id).Distinct().Count());
    }

    [Fact]
    public void TheTransactions_KeepTheOrderOfTheOriginal()
    {
        var plan = Plan(Data([Src("a")], [Exp("t1", "a", 1m), Exp("t2", "a", 2m), Exp("t3", "a", 3m)]), Ctx(), Select("a"));

        Assert.Equal(["t1", "t2", "t3"], plan.Transactions.Select(t => t.ExternalId));
    }

    [Fact]
    public void AnAmountOfZero_IsLeftOut_WithTheReason()
    {
        var plan = PlanOne(Tx("t", "a", DebitAndCreditTransactionType.Expense, 0m));

        Assert.Empty(plan.Transactions);
        var omitted = Assert.Single(plan.Omitted);
        Assert.Equal("Main", omitted.Account);
        Assert.Equal(0m, omitted.Amount);
        Assert.Contains("0", omitted.Reason);
    }

    [Fact]
    public void ATypeThatIsNotKnown_IsAnError_AndNothingIsImported()
    {
        var plan = PlanOne(Tx("t", "a", DebitAndCreditTransactionType.Unknown, -5m));

        Assert.Empty(plan.Transactions);
        var error = Assert.Single(plan.Errors);
        Assert.Contains("type", error.Reason, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Main", error.Account);
        Assert.Equal(-5m, error.Amount);
    }

    [Fact]
    public void AnUpcomingTransaction_IsImportedLikeAnyOther_WithItsOwnDate()
    {
        var future = new DateTimeOffset(2027, 1, 15, 9, 0, 0, TimeSpan.Zero);
        var plan = PlanOne(Tx("t", "a", DebitAndCreditTransactionType.Expense, -5m, date: future, upcoming: true));

        var transaction = Assert.Single(plan.Transactions);
        Assert.False(transaction.IsScheduled);
        Assert.Equal(future, transaction.TransactionDate);
    }

    // ── The date ────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("2026-03-14T08:30:45Z", "2026-03-14T09:30:00+01:00")]   // winter: UTC+1, the seconds are dropped
    [InlineData("2026-07-01T07:15:59Z", "2026-07-01T09:15:00+02:00")]   // summer: UTC+2
    [InlineData("2026-03-14T23:30:00Z", "2026-03-15T00:30:00+01:00")]   // past midnight in the local zone
    public void TheDate_IsInTheLocalTimeZone_WithoutSeconds(string utc, string expected)
    {
        var plan = PlanOne(Exp("t", "a", 5m, date: DateTimeOffset.Parse(utc)));

        var date = Assert.Single(plan.Transactions).TransactionDate;
        Assert.Equal(DateTimeOffset.Parse(expected), date);
        Assert.Equal(DateTimeOffset.Parse(expected).Offset, date.Offset);
    }

    // ── Texts ───────────────────────────────────────────────────────────────────────────

    [Fact]
    public void TheDescriptionAndTheNote_AreTrimmed_AndBlankOnesAreNothing()
    {
        var plan = Plan(
            Data([Src("a")],
            [
                Exp("full", "a", 1m, description: "  Milk  ", notes: " two bottles "),
                Exp("blank", "a", 1m, description: "   ", notes: ""),
            ]),
            Ctx(), Select("a"));

        var byId = plan.Transactions.ToDictionary(t => t.ExternalId!);
        Assert.Equal("Milk", byId["full"].Description);
        Assert.Equal("two bottles", byId["full"].Note);
        Assert.Null(byId["blank"].Description);
        Assert.Null(byId["blank"].Note);
    }

    [Fact]
    public void ATextThatIsTooLong_IsCutWithoutAWord()
    {
        var plan = PlanOne(Exp("t", "a", 1m, description: new string('d', 300), notes: new string('n', 600)));

        var transaction = Assert.Single(plan.Transactions);
        Assert.Equal(Transaction.MaxDescriptionLength, transaction.Description!.Length);
        Assert.Equal(Transaction.MaxNoteLength, transaction.Note!.Length);
        Assert.Empty(plan.Errors);
        Assert.Empty(plan.Omitted);
    }

    [Fact]
    public void ATag_IsTrimmed_CutToTheLimit_AndCreated()
    {
        var plan = PlanOne(Exp("t", "a", 1m, tag: "  " + new string('g', 40) + "  "));

        var tag = Assert.Single(plan.NewTags);
        Assert.Equal(Tag.MaxNameLength, tag.Name.Length);
        Assert.Equal([tag.Id], Assert.Single(plan.Transactions).TagIds);
    }

    [Fact]
    public void ATransaction_WithoutATag_HasNone()
    {
        var plan = PlanOne(Exp("t", "a", 1m, tag: "  "));

        Assert.Empty(Assert.Single(plan.Transactions).TagIds);
        Assert.Empty(plan.NewTags);
    }

    [Fact]
    public void TwoTagsThatAreTheSameAfterCutting_BecomeOneTag()
    {
        var plan = Plan(
            Data([Src("a")],
            [
                Exp("t1", "a", 1m, tag: new string('g', 30) + "one"),
                Exp("t2", "a", 1m, tag: new string('g', 30) + "two"),
            ]),
            Ctx(), Select("a"));

        Assert.Single(plan.NewTags);
        Assert.Equal(plan.Transactions[0].TagIds, plan.Transactions[1].TagIds);
    }

    [Fact]
    public void AnExistingTag_IsUsed_IgnoringTheCase()
    {
        var home = new Tag { Id = Guid.CreateVersion7(), Name = "Home" };

        var plan = PlanOne(Exp("t", "a", 1m, tag: "home"), Ctx(tags: [home]));

        Assert.Empty(plan.NewTags);
        Assert.Equal([home.Id], Assert.Single(plan.Transactions).TagIds);
    }

    // ── Payee and payer ─────────────────────────────────────────────────────────────────

    [Fact]
    public void AnExpense_GetsAPayee_AnIncomeAPayer_BothCreatedWhenMissing()
    {
        var plan = Plan(
            Data([Src("a")], [Exp("e", "a", 1m, payee: "Shop"), Inc("i", "a", 1m, payee: "Employer")]),
            Ctx(), Select("a"));

        Assert.Equal(
            [("Shop", CounterpartyKind.Payee), ("Employer", CounterpartyKind.Payer)],
            plan.NewCounterparties.Select(c => (c.Name, c.Kind)));
        var byId = plan.Transactions.ToDictionary(t => t.ExternalId!);
        Assert.Equal(plan.NewCounterparties[0].Id, byId["e"].CounterpartyId);
        Assert.Equal(plan.NewCounterparties[1].Id, byId["i"].CounterpartyId);
    }

    [Fact]
    public void AnExistingPayee_IsUsed_AndOneOfTheOtherKindIsNot()
    {
        var payer = new Counterparty { Id = Guid.CreateVersion7(), Name = "Shop", Kind = CounterpartyKind.Payer };
        var payee = new Counterparty { Id = Guid.CreateVersion7(), Name = "Shop", Kind = CounterpartyKind.Payee };

        var plan = Plan(
            Data([Src("a")], [Exp("e", "a", 1m, payee: "shop"), Inc("i", "a", 1m, payee: "SHOP")]),
            Ctx(counterparties: [payer, payee]), Select("a"));

        Assert.Empty(plan.NewCounterparties);
        var byId = plan.Transactions.ToDictionary(t => t.ExternalId!);
        Assert.Equal(payee.Id, byId["e"].CounterpartyId);
        Assert.Equal(payer.Id, byId["i"].CounterpartyId);
    }

    [Fact]
    public void ACounterpartyThatIsTooLong_IsCut()
    {
        var plan = PlanOne(Exp("t", "a", 1m, payee: new string('p', 200)));

        Assert.Equal(Counterparty.MaxNameLength, Assert.Single(plan.NewCounterparties).Name.Length);
    }

    // ── Categories ──────────────────────────────────────────────────────────────────────

    [Fact]
    public void ACategory_IsCreatedWithItsParent_AndGivenToTheTransaction()
    {
        var plan = PlanOne(Exp("t", "a", 1m, path: ["Cars", "Fuel"]));

        Assert.Equal(["Cars", "Fuel"], plan.NewCategories.Select(c => c.Name));
        Assert.Equal(["Cars", "Cars > Fuel"], plan.NewCategoryPaths);
        Assert.Equal(plan.NewCategories[1].Id, Assert.Single(plan.Transactions).CategoryId);
    }

    [Theory]
    [InlineData(new[] { "Cars", "Fuel", "Super Plus" }, new[] { "Cars", "Super Plus" })]
    [InlineData(new[] { "A", "B", "C", "D" }, new[] { "A", "D" })]
    public void AtThreeOrMoreLevels_TheRootAndTheDeepestAreTaken(string[] path, string[] expected)
    {
        var plan = PlanOne(Exp("t", "a", 1m, path: path));

        Assert.Equal(expected, plan.NewCategories.Select(c => c.Name));
    }

    [Fact]
    public void ExistingCategories_AreUsed_WithTheirHierarchy()
    {
        var cars = new Category { Id = Guid.CreateVersion7(), Name = "Cars" };
        var fuel = new Category { Id = Guid.CreateVersion7(), Name = "Fuel", ParentId = cars.Id };

        var plan = PlanOne(Exp("t", "a", 1m, path: ["cars", "FUEL"]), Ctx(categories: [cars, fuel]));

        Assert.Empty(plan.NewCategories);
        Assert.Equal(fuel.Id, Assert.Single(plan.Transactions).CategoryId);
    }

    [Fact]
    public void ACategoryThatSeveralTransactionsShare_IsCreatedOnce()
    {
        var plan = Plan(
            Data([Src("a")], [Exp("t1", "a", 1m, path: ["Food"]), Exp("t2", "a", 1m, path: ["food"])]),
            Ctx(), Select("a"));

        Assert.Single(plan.NewCategories);
        Assert.Equal(plan.Transactions[0].CategoryId, plan.Transactions[1].CategoryId);
    }

    [Fact]
    public void ACategoryPart_ThatIsTooLong_IsCut_AndABlankPartIsDropped()
    {
        var plan = PlanOne(Exp("t", "a", 1m, path: ["  ", new string('c', 200), "Sub"]));

        Assert.Equal(Category.MaxNameLength, plan.NewCategories[0].Name.Length);
        Assert.Equal("Sub", plan.NewCategories[1].Name);
        Assert.Equal(2, plan.NewCategories.Count);
    }

    [Fact]
    public void ABlankCategory_IsNoCategory()
    {
        var plan = PlanOne(Exp("t", "a", 1m, path: [" "]));

        Assert.Null(Assert.Single(plan.Transactions).CategoryId);
        Assert.Empty(plan.NewCategories);
    }

    [Fact]
    public void AnArchivedCategory_PayeeOrTag_IsAnErrorOfTheTransaction_AndItCreatesNothing()
    {
        var archivedTag = new Tag { Id = Guid.CreateVersion7(), Name = "old", IsArchived = true };

        var plan = PlanOne(Exp("t", "a", 1m, path: ["Brand new"], payee: "New payee", tag: "old"), Ctx(tags: [archivedTag]));

        Assert.Empty(plan.Transactions);
        Assert.Contains("archived", Assert.Single(plan.Errors).Reason);
        Assert.Empty(plan.NewCategories);
        Assert.Empty(plan.NewCounterparties);
        Assert.Empty(plan.NewTags);
    }

    [Fact]
    public void AnArchivedCategory_NamesItInTheError()
    {
        var archived = new Category { Id = Guid.CreateVersion7(), Name = "Old", IsArchived = true };

        var error = Assert.Single(PlanOne(Exp("t", "a", 1m, path: ["Old"]), Ctx(categories: [archived])).Errors);

        Assert.Equal("A category named \"Old\" is archived: restore \"Old\" in Categories first.", error.Reason);
    }

    [Fact]
    public void AnArchivedSubcategory_NamesTheWholePathInTheError()
    {
        var cars = new Category { Id = Guid.CreateVersion7(), Name = "Cars" };
        var fuel = new Category { Id = Guid.CreateVersion7(), Name = "Fuel", ParentId = cars.Id, IsArchived = true };

        var error = Assert.Single(PlanOne(Exp("t", "a", 1m, path: ["Cars", "Fuel"]), Ctx(categories: [cars, fuel])).Errors);

        Assert.Equal("A category named \"Cars > Fuel\" is archived: restore \"Fuel\" in Categories first.", error.Reason);
    }

    [Fact]
    public void AnArchivedPayee_NamesItsKindInTheError()
    {
        var archived = new Counterparty { Id = Guid.CreateVersion7(), Name = "Shop", Kind = CounterpartyKind.Payee, IsArchived = true };

        var error = Assert.Single(PlanOne(Exp("t", "a", 1m, payee: "Shop"), Ctx(counterparties: [archived])).Errors);

        Assert.Equal("A payee named \"Shop\" is archived: restore it in Counterparties first.", error.Reason);
    }

    // ── Corrections of the balance ──────────────────────────────────────────────────────

    [Theory]
    [InlineData(-30.25, true)]
    [InlineData(12.5, false)]
    public void ACorrectionOfTheBalance_IsABalanceAdjustment_WithoutCategoryPayeeAndTags(double amount, bool isDebit)
    {
        var plan = PlanOne(Tx("t", "a", DebitAndCreditTransactionType.Expense, (decimal)amount,
            path: ["Balancing transaction"], payee: "Someone", tag: "t", description: "fix"));

        var transaction = Assert.Single(plan.Transactions);
        Assert.Equal(TransactionType.BalanceAdjustment, transaction.Type);
        Assert.Equal(Math.Abs((decimal)amount), transaction.Amount);
        Assert.Equal(Math.Abs((decimal)amount), transaction.ConvertedAmount);
        Assert.Equal(isDebit, transaction.IsDebit);
        Assert.Equal(1m, transaction.ExchangeRate);
        Assert.Null(transaction.CategoryId);
        Assert.Null(transaction.CounterpartyId);
        Assert.Empty(transaction.TagIds);
        Assert.Equal("fix", transaction.Description);
        Assert.Empty(plan.NewCategories);
        Assert.Empty(plan.NewCounterparties);
        Assert.Empty(plan.NewTags);
    }

    [Theory]
    [InlineData("Balancing transaction")]
    [InlineData("balancing TRANSACTION")]
    [InlineData("  Balancing transaction  ")]
    public void TheCategoryOfACorrection_IsRecognisedIgnoringCaseAndSpaces(string name)
    {
        var transaction = Assert.Single(PlanOne(Exp("t", "a", 5m, path: [name])).Transactions);

        Assert.Equal(TransactionType.BalanceAdjustment, transaction.Type);
    }

    [Fact]
    public void ACategoryOfThatNameBelowAnotherOne_IsAnOrdinaryCategory()
    {
        var plan = PlanOne(Exp("t", "a", 5m, path: ["Other", "Balancing transaction"]));

        Assert.Equal(TransactionType.Expense, Assert.Single(plan.Transactions).Type);
        Assert.Equal(["Other", "Balancing transaction"], plan.NewCategories.Select(c => c.Name));
    }

    [Fact]
    public void ACorrectionOfZero_IsLeftOut()
    {
        var plan = PlanOne(Tx("t", "a", DebitAndCreditTransactionType.Expense, 0m, path: ["Balancing transaction"]));

        Assert.Empty(plan.Transactions);
        Assert.Single(plan.Omitted);
    }

    // ── Transfers ───────────────────────────────────────────────────────────────────────

    private static DebitAndCreditImportPlan PlanTransfer(
        DebitAndCreditTransaction[] legs, string[]? selected = null, DebitAndCreditImportContext? context = null,
        string fromCurrency = "CHF", string toCurrency = "CHF") =>
        Plan(
            Data([Src("a", "From", fromCurrency), Src("b", "To", toCurrency)], legs),
            context ?? Ctx(), Select(selected ?? ["a", "b"]));

    [Fact]
    public void ATransfer_IsTwoLinkedLegs_ADebitAndACredit()
    {
        var plan = PlanTransfer(Transfer("out", "a", 100m, "in", "b", 100m));

        Assert.Equal(2, plan.Transactions.Count);
        var debit  = plan.Transactions.Single(t => t.ExternalId == "out");
        var credit = plan.Transactions.Single(t => t.ExternalId == "in");
        Assert.All(plan.Transactions, t =>
        {
            Assert.Equal(TransactionType.Transfer, t.Type);
            Assert.Equal(100m, t.Amount);
            Assert.Equal(100m, t.ConvertedAmount);
            Assert.Equal(1m, t.ExchangeRate);
            Assert.True(t.IsImported);
            Assert.Equal(ExternalSources.DebitAndCredit, t.ExternalSource);
            Assert.Null(t.CategoryId);
            Assert.Null(t.CounterpartyId);
            Assert.Empty(t.TagIds);
        });
        Assert.True(debit.IsDebit);
        Assert.False(credit.IsDebit);
        Assert.Equal(credit.Id, debit.LinkedTransactionId);
        Assert.Equal(debit.Id, credit.LinkedTransactionId);
        Assert.NotEqual(debit.Id, credit.Id);
        Assert.Equal(plan.NewAccounts.Single(a => a.Name == "From").Id, debit.AccountId);
        Assert.Equal(plan.NewAccounts.Single(a => a.Name == "To").Id, credit.AccountId);
    }

    [Fact]
    public void ATransfer_IsPlannedOnce_WhicheverLegComesFirst()
    {
        var legs = Transfer("out", "a", 10m, "in", "b", 10m);

        Assert.Equal(2, PlanTransfer(legs).Transactions.Count);
        Assert.Equal(2, PlanTransfer([legs[1], legs[0]]).Transactions.Count);
    }

    [Fact]
    public void ATransferBetweenCurrencies_KeepsTheAmountOfEachLeg_AndTheRateCalculatedFromThem()
    {
        var plan = PlanTransfer(Transfer("out", "a", 100m, "in", "b", 95.5m), fromCurrency: "CHF", toCurrency: "EUR");

        var debit  = plan.Transactions.Single(t => t.ExternalId == "out");
        var credit = plan.Transactions.Single(t => t.ExternalId == "in");
        Assert.Equal(100m, debit.Amount);
        Assert.Equal(100m, debit.ConvertedAmount);
        Assert.Equal("CHF", debit.Currency.Code);
        Assert.Equal("CHF", debit.AccountCurrencyCode);
        Assert.Equal(95.5m, credit.Amount);
        Assert.Equal(95.5m, credit.ConvertedAmount);
        Assert.Equal("EUR", credit.Currency.Code);
        Assert.Equal("EUR", credit.AccountCurrencyCode);
        Assert.Equal(0.955m, debit.ExchangeRate);
        Assert.Equal(0.955m, credit.ExchangeRate);
    }

    [Fact]
    public void TheRateOfATransferBetweenCurrencies_IsRoundedToFourPlaces()
    {
        var plan = PlanTransfer(Transfer("out", "a", 3m, "in", "b", 1m), fromCurrency: "CHF", toCurrency: "EUR");

        Assert.All(plan.Transactions, t => Assert.Equal(0.3333m, t.ExchangeRate));
    }

    [Fact]
    public void ARateThatRoundsToZero_IsAnError()
    {
        var plan = PlanTransfer(Transfer("out", "a", 100000m, "in", "b", 0.01m), fromCurrency: "CHF", toCurrency: "EUR");

        Assert.Empty(plan.Transactions);
        Assert.Contains("rate", Assert.Single(plan.Errors).Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ATransfer_DropsCategoryPayeeAndTag_ButKeepsDescriptionAndNote()
    {
        var legs = new[]
        {
            Tx("out", "a", DebitAndCreditTransactionType.Transfer, -5m, path: ["Food"], payee: "P", tag: "T",
                description: "rent", notes: "march", linked: "in"),
            Tx("in", "b", DebitAndCreditTransactionType.Transfer, 5m, linked: "out"),
        };

        var plan = PlanTransfer(legs);

        Assert.Empty(plan.NewCategories);
        Assert.Empty(plan.NewCounterparties);
        Assert.Empty(plan.NewTags);
        Assert.All(plan.Transactions, t =>
        {
            Assert.Equal("rent", t.Description);
            Assert.Equal("march", t.Note);
        });
    }

    [Fact]
    public void ATransfer_TakesTheTextFromTheCreditLeg_WhenTheDebitLegHasNone()
    {
        var legs = new[]
        {
            Tx("out", "a", DebitAndCreditTransactionType.Transfer, -5m, linked: "in"),
            Tx("in", "b", DebitAndCreditTransactionType.Transfer, 5m, description: "from the other leg", linked: "out"),
        };

        Assert.All(PlanTransfer(legs).Transactions, t => Assert.Equal("from the other leg", t.Description));
    }

    [Fact]
    public void ATransfer_TakesTheNoteFromTheCreditLeg_WhenTheDebitLegHasNone()
    {
        var legs = new[]
        {
            Tx("out", "a", DebitAndCreditTransactionType.Transfer, -5m, linked: "in"),
            Tx("in", "b", DebitAndCreditTransactionType.Transfer, 5m, notes: "from the other leg", linked: "out"),
        };

        Assert.All(PlanTransfer(legs).Transactions, t => Assert.Equal("from the other leg", t.Note));
    }

    [Fact]
    public void ATransfer_KeepsTheDateOfEachLeg()
    {
        var later = Noon.AddMinutes(90);

        var plan = PlanTransfer(Transfer("out", "a", 5m, "in", "b", 5m, date: Noon, inDate: later));

        Assert.Equal(Noon, plan.Transactions.Single(t => t.ExternalId == "out").TransactionDate);
        Assert.Equal(later, plan.Transactions.Single(t => t.ExternalId == "in").TransactionDate);
    }

    [Fact]
    public void ATransferToAnAccountThatIsNotSelected_IsLeftOut_WithTheReason()
    {
        var plan = PlanTransfer(Transfer("out", "a", 100m, "in", "b", 100m), selected: ["a"]);

        Assert.Empty(plan.Transactions);
        Assert.Equal(1, plan.OmittedTransferCount);
        var omitted = Assert.Single(plan.Omitted);
        Assert.Equal("The other account was not selected.", omitted.Reason);
        Assert.Equal("From", omitted.Account);
        Assert.Equal(-100m, omitted.Amount);
    }

    [Fact]
    public void ATransferFromAnAccountThatIsNotSelected_IsLeftOutToo_OnceForTheTransfer()
    {
        var plan = PlanTransfer(Transfer("out", "a", 100m, "in", "b", 100m), selected: ["b"]);

        Assert.Empty(plan.Transactions);
        Assert.Equal(1, plan.OmittedTransferCount);
        Assert.Single(plan.Omitted);
    }

    [Fact]
    public void WhenNeitherAccountIsSelected_TheTransferIsNotMentioned()
    {
        var plan = PlanTransfer(Transfer("out", "a", 100m, "in", "b", 100m), selected: []);

        Assert.Empty(plan.Omitted);
        Assert.Equal(0, plan.OmittedTransferCount);
    }

    [Fact]
    public void ALegWhoseOtherLegIsMissing_IsLeftOut()
    {
        var leg = Tx("out", "a", DebitAndCreditTransactionType.Transfer, -5m, linked: "gone");
        var noLink = Tx("alone", "a", DebitAndCreditTransactionType.Transfer, -6m);

        var plan = Plan(Data([Src("a")], [leg, noLink]), Ctx(), Select("a"));

        Assert.Empty(plan.Transactions);
        Assert.Equal(2, plan.Omitted.Count);
        Assert.All(plan.Omitted, o => Assert.Contains("other leg", o.Reason));
        Assert.Equal(0, plan.OmittedTransferCount);
    }

    [Fact]
    public void ALegThatTheOtherOneDoesNotPointBackTo_HasNoPartner()
    {
        var legs = new[]
        {
            Tx("out", "a", DebitAndCreditTransactionType.Transfer, -5m, linked: "in"),
            Tx("in", "b", DebitAndCreditTransactionType.Transfer, 5m, linked: "somebody-else"),
        };

        var plan = PlanTransfer(legs);

        Assert.Empty(plan.Transactions);
        Assert.Equal(2, plan.Omitted.Count);
        Assert.All(plan.Omitted, o => Assert.Contains("other leg", o.Reason));
    }

    [Fact]
    public void ALegOfZeroAndALegOfSomething_AreNotATransferOfZero_TheyAreAnError()
    {
        var legs = new[]
        {
            Tx("out", "a", DebitAndCreditTransactionType.Transfer, 0m, linked: "in"),
            Tx("in", "b", DebitAndCreditTransactionType.Transfer, 5m, linked: "out"),
        };

        var plan = PlanTransfer(legs);

        Assert.Empty(plan.Transactions);
        Assert.Empty(plan.Omitted);
        Assert.Contains("opposite signs", Assert.Single(plan.Errors).Reason);
    }

    [Fact]
    public void TwoLegsOfTheSameSign_AreJudgedByTheirEarlierDate_ForTheRange()
    {
        var legs = new[]
        {
            Tx("one", "a", DebitAndCreditTransactionType.Transfer, -5m, Day(10), linked: "two"),
            Tx("two", "b", DebitAndCreditTransactionType.Transfer, -5m, Day(14), linked: "one"),
        };
        var data = Data([Src("a"), Src("b", "To")], legs);

        var late = Plan(data, Ctx(), Select("a", "b") with { From = new DateOnly(2026, 3, 12) });
        var all  = Plan(data, Ctx(), Select("a", "b"));

        Assert.Empty(late.Errors);   // both legs are before the range: neither of them is looked at
        Assert.Single(all.Errors);
    }

    [Fact]
    public void TwoLegsOfTheSameSign_AreAnError()
    {
        var legs = new[]
        {
            Tx("one", "a", DebitAndCreditTransactionType.Transfer, -5m, linked: "two"),
            Tx("two", "b", DebitAndCreditTransactionType.Transfer, -5m, linked: "one"),
        };

        var plan = PlanTransfer(legs);

        Assert.Empty(plan.Transactions);
        Assert.Single(plan.Errors);
    }

    [Fact]
    public void ATransferWithBothLegsInOneAccount_IsAnError()
    {
        var plan = Plan(Data([Src("a")], Transfer("out", "a", 5m, "in", "a", 5m)), Ctx(), Select("a"));

        Assert.Empty(plan.Transactions);
        Assert.Single(plan.Errors);
    }

    [Fact]
    public void ATransferInOneCurrencyWithTwoDifferentAmounts_IsAnError()
    {
        var plan = PlanTransfer(Transfer("out", "a", 100m, "in", "b", 99m));

        Assert.Empty(plan.Transactions);
        Assert.Contains("amounts", Assert.Single(plan.Errors).Reason);
    }

    [Fact]
    public void ATransferOfZero_IsLeftOut()
    {
        var legs = new[]
        {
            Tx("out", "a", DebitAndCreditTransactionType.Transfer, 0m, linked: "in"),
            Tx("in", "b", DebitAndCreditTransactionType.Transfer, 0m, linked: "out"),
        };

        var plan = PlanTransfer(legs);

        Assert.Empty(plan.Transactions);
        Assert.Single(plan.Omitted);
        Assert.Empty(plan.Errors);
    }

    [Fact]
    public void ATransfer_WhoseOtherAccountHasAProblem_IsLeftOut()
    {
        var plan = Plan(
            Data([Src("a", "From", "CHF"), Src("b", "Odd", "XYZ")], Transfer("out", "a", 5m, "in", "b", 5m)),
            Ctx(), Select("a", "b"));

        Assert.Empty(plan.Transactions);
        Assert.Contains(plan.Omitted, o => o.Reason.Contains("other account"));
    }

    [Fact]
    public void AnExpenseThatPointsToAnImportedTransferLeg_IsNotPartOfThatTransfer()
    {
        var legs = new[]
        {
            Tx("x", "a", DebitAndCreditTransactionType.Expense, -5m, linked: "y"),
            Tx("y", "b", DebitAndCreditTransactionType.Transfer, 5m, linked: "x"),
        };

        var plan = PlanTransfer(legs, context: Ctx(imported: ["y"]));

        Assert.Equal(["x"], plan.Transactions.Select(t => t.ExternalId));
        Assert.Equal(1, AccountPlan(plan, "b").AlreadyImportedCount);
        Assert.Equal(0, AccountPlan(plan, "a").AlreadyImportedCount);
    }

    [Fact]
    public void ATransferWithAnUnknownTypeOnOneLeg_IsAnError_NotATransfer()
    {
        var legs = new[]
        {
            Tx("out", "a", DebitAndCreditTransactionType.Transfer, -5m, linked: "in"),
            Tx("in", "b", DebitAndCreditTransactionType.Expense, 5m, linked: "out"),
        };

        var plan = PlanTransfer(legs);

        Assert.DoesNotContain(plan.Transactions, t => t.Type == TransactionType.Transfer);
    }

    // ── Idempotency ─────────────────────────────────────────────────────────────────────

    [Fact]
    public void ATransactionThatWasImported_IsNotImportedAgain_AndIsCounted()
    {
        var plan = Plan(Data([Src("a")], [Exp("t1", "a", 5m), Exp("t2", "a", 6m)]), Ctx(imported: ["t1"]), Select("a"));

        Assert.Equal(["t2"], plan.Transactions.Select(t => t.ExternalId));
        Assert.Equal(1, plan.AlreadyImportedCount);
    }

    [Fact]
    public void ASecondImport_OfTheSameData_HasNothingNewToImport_TransfersIncluded()
    {
        var existing = Existing("Main", externalId: "a");
        var other    = Existing("To", externalId: "b");
        var data = Data([Src("a", "Main"), Src("b", "To")],
            [Exp("e", "a", 5m), Inc("i", "b", 6m), .. Transfer("out", "a", 7m, "in", "b", 7m)]);
        var request = new DebitAndCreditImportRequest
        {
            Accounts = new Dictionary<string, AccountChoice>
            {
                ["a"] = AccountChoice.AssignTo(existing.Id), ["b"] = AccountChoice.AssignTo(other.Id),
            },
            TimeZone = Zurich,
        };

        var plan = Plan(data, Ctx([existing, other], imported: ["e", "i", "out", "in"]), request);

        Assert.Empty(plan.Transactions);
        Assert.Empty(plan.NewAccounts);
        Assert.Empty(plan.NewCategories);
        Assert.Equal(4, plan.AlreadyImportedCount);
        Assert.Empty(plan.Omitted);
        Assert.Empty(plan.Errors);
    }

    [Fact]
    public void ATransfer_WithOneLegAlreadyImported_IsNotImportedAgain()
    {
        var plan = PlanTransfer(Transfer("out", "a", 5m, "in", "b", 5m), context: Ctx(imported: ["in"]));

        Assert.Empty(plan.Transactions);
        Assert.Equal(2, plan.AlreadyImportedCount);
    }

    [Fact]
    public void ATransferOmittedBefore_IsImportedWhenItsAccountIsSelectedLater()
    {
        var legs = Transfer("out", "a", 5m, "in", "b", 5m);
        var first  = PlanTransfer(legs, selected: ["a"]);
        var second = PlanTransfer(legs, selected: ["a", "b"]);

        Assert.Empty(first.Transactions);
        Assert.Equal(2, second.Transactions.Count);
    }

    [Fact]
    public void ThePlan_DoesNotChangeWhatItIsGiven()
    {
        var categories = new List<Category>();
        var context = Ctx(categories: categories);
        var data = Data([Src("a")], [Exp("t", "a", 1m, path: ["Food"])]);

        Plan(data, context, Select("a"));

        Assert.Empty(categories);
        Assert.Empty(context.Categories);
        Assert.Empty(context.ImportedTransactionIds);
    }

    // ── The range of dates ──────────────────────────────────────────────────────────────

    private static DateTimeOffset Day(int day) => new(2026, 3, day, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void TheRange_IsInclusive_AndBothBoundsAreOptional()
    {
        var data = Data([Src("a")], [Exp("t10", "a", 1m, Day(10)), Exp("t12", "a", 1m, Day(12)), Exp("t14", "a", 1m, Day(14))]);

        var both = Plan(data, Ctx(), Select("a") with { From = new DateOnly(2026, 3, 12), To = new DateOnly(2026, 3, 14) });
        var from = Plan(data, Ctx(), Select("a") with { From = new DateOnly(2026, 3, 12) });
        var to   = Plan(data, Ctx(), Select("a") with { To = new DateOnly(2026, 3, 10) });
        var all  = Plan(data, Ctx(), Select("a"));

        Assert.Equal(["t12", "t14"], both.Transactions.Select(t => t.ExternalId));
        Assert.Equal(["t12", "t14"], from.Transactions.Select(t => t.ExternalId));
        Assert.Equal(["t10"], to.Transactions.Select(t => t.ExternalId));
        Assert.Equal(3, all.Transactions.Count);
    }

    [Fact]
    public void TheRange_IsMeasuredInTheLocalTimeZone()
    {
        // 23:30 UTC on the 14th is 00:30 on the 15th in Zurich
        var data = Data([Src("a")], [Exp("t", "a", 1m, new DateTimeOffset(2026, 3, 14, 23, 30, 0, TimeSpan.Zero))]);

        Assert.Empty(Plan(data, Ctx(), Select("a") with { To = new DateOnly(2026, 3, 14) }).Transactions);
        Assert.Single(Plan(data, Ctx(), Select("a") with { From = new DateOnly(2026, 3, 15) }).Transactions);
    }

    [Fact]
    public void ATransfer_BelongsToTheRangeByItsDebitLeg()
    {
        var legs = Transfer("out", "a", 5m, "in", "b", 5m, date: Day(14), inDate: Day(15));
        var data = Data([Src("a"), Src("b", "To")], legs);

        var untilTheDebitDay  = Plan(data, Ctx(), Select("a", "b") with { To = new DateOnly(2026, 3, 14) });
        var fromTheCreditDay  = Plan(data, Ctx(), Select("a", "b") with { From = new DateOnly(2026, 3, 15) });

        Assert.Equal(2, untilTheDebitDay.Transactions.Count);   // the credit leg follows although its date is after the range
        Assert.Empty(fromTheCreditDay.Transactions);            // the debit leg is before the range, so the credit leg does not count either
    }

    [Fact]
    public void ATransfer_BelongsToTheRangeByItsDebitLeg_EvenWhenTheCreditLegIsEarlier()
    {
        var legs = Transfer("out", "a", 5m, "in", "b", 5m, date: Day(15), inDate: Day(14));
        var data = Data([Src("a"), Src("b", "To")], legs);

        var untilTheCreditDay = Plan(data, Ctx(), Select("a", "b") with { To = new DateOnly(2026, 3, 14) });
        var fromTheDebitDay   = Plan(data, Ctx(), Select("a", "b") with { From = new DateOnly(2026, 3, 15) });

        Assert.Empty(untilTheCreditDay.Transactions);
        Assert.Equal(2, fromTheDebitDay.Transactions.Count);
    }

    [Fact]
    public void TheRangeOfTheData_IsGiven_WhateverTheSelectionAndTheRange()
    {
        var data = Data([Src("a"), Src("b", "Other")],
            [Exp("t1", "a", 1m, Day(10)), Exp("t2", "b", 1m, Day(2)),
             Exp("t3", "a", 1m, new DateTimeOffset(2026, 3, 31, 23, 30, 0, TimeSpan.Zero))]);

        var plan = Plan(data, Ctx(), Select("a") with { To = new DateOnly(2026, 3, 11) });

        Assert.Equal(new DateOnly(2026, 3, 2), plan.FirstDate);   // of an account that is not selected
        Assert.Equal(new DateOnly(2026, 4, 1), plan.LastDate);    // 23:30 UTC is already the next day in Zurich
    }

    [Fact]
    public void WithoutTransactions_ThereIsNoRange()
    {
        var plan = Plan(Data([Src("a")], []), Ctx(), Select("a"));

        Assert.Null(plan.FirstDate);
        Assert.Null(plan.LastDate);
    }

    // ── The numbers of the accounts ─────────────────────────────────────────────────────

    [Fact]
    public void TheCountsOfAnAccount_AreTheTransactionsInTheRange_AndTheOnesAlreadyImported()
    {
        var data = Data([Src("a"), Src("b", "Other")],
            [Exp("t10", "a", 1m, Day(10)), Exp("t12", "a", 1m, Day(12)), Exp("t13", "a", 1m, Day(13)), Exp("o", "b", 1m, Day(12))]);

        var plan = Plan(data, Ctx(imported: ["t12", "t10"]), Select("a") with { From = new DateOnly(2026, 3, 11) });

        Assert.Equal(2, AccountPlan(plan, "a").TransactionCount);
        Assert.Equal(1, AccountPlan(plan, "a").AlreadyImportedCount);
        Assert.Equal(1, AccountPlan(plan, "b").TransactionCount);   // counted although it is not selected
        Assert.Equal(0, AccountPlan(plan, "b").AlreadyImportedCount);
    }

    [Fact]
    public void TheCountsOfAnAccount_CountEveryLegOfATransfer_AlsoOfAnAccountThatIsNotSelected()
    {
        var plan = PlanTransfer(Transfer("out", "a", 5m, "in", "b", 5m), selected: ["a"]);

        Assert.Equal(1, AccountPlan(plan, "a").TransactionCount);
        Assert.Equal(1, AccountPlan(plan, "b").TransactionCount);
    }

    [Fact]
    public void AnAccountsAlreadyImportedCount_CountsATransferWhenEitherLegIsImported()
    {
        var plan = PlanTransfer(Transfer("out", "a", 5m, "in", "b", 5m), context: Ctx(imported: ["out"]));

        Assert.Equal(1, AccountPlan(plan, "a").AlreadyImportedCount);
        Assert.Equal(1, AccountPlan(plan, "b").AlreadyImportedCount);
    }

    // ── The note about transfers to accounts that are not selected ──────────────────────

    private static DebitAndCreditData ThreeAccounts(IEnumerable<DebitAndCreditTransaction> transactions) =>
        Data([Src("a", "A"), Src("b", "B", "EUR", hidden: true), Src("c", "C")], transactions);

    [Fact]
    public void AnAccount_ListsTheAccountsItHasTransfersTo_WhichAreNotSelected_WithTheCounts()
    {
        var data = ThreeAccounts([
            .. Transfer("t1", "a", 1m, "t1r", "b", 1m),
            .. Transfer("t2", "a", 1m, "t2r", "b", 1m),
            .. Transfer("t3", "c", 1m, "t3r", "a", 1m)]);

        var plan = Plan(data, Ctx(), Select("a"));

        var notes = AccountPlan(plan, "a").UnselectedTransfers;
        Assert.Equal(2, notes.Count);
        var toB = notes.Single(n => n.OtherAccount.Id == "b");
        Assert.Equal(2, toB.Count);
        Assert.Equal("EUR", toB.OtherAccount.CurrencyCode);
        Assert.True(toB.OtherAccount.IsHidden);
        Assert.Equal(1, notes.Single(n => n.OtherAccount.Id == "c").Count);   // a transfer FROM c counts as well
    }

    [Fact]
    public void TheNote_IsUpdatedWhenTheSelectionChanges()
    {
        var data = ThreeAccounts([
            .. Transfer("t1", "a", 1m, "t1r", "b", 1m),
            .. Transfer("t3", "c", 1m, "t3r", "a", 1m)]);

        var plan = Plan(data, Ctx(), Select("a", "b"));

        Assert.Equal(["c"], AccountPlan(plan, "a").UnselectedTransfers.Select(n => n.OtherAccount.Id));
        Assert.Empty(AccountPlan(plan, "b").UnselectedTransfers);
    }

    [Fact]
    public void TheNote_CountsOnlyTransfersOfTheRange_ThatAreNotImportedYet()
    {
        var data = ThreeAccounts([
            .. Transfer("old", "a", 1m, "oldr", "b", 1m, date: Day(5)),
            .. Transfer("done", "a", 1m, "doner", "b", 1m, date: Day(12)),
            .. Transfer("new", "a", 1m, "newr", "b", 1m, date: Day(13))]);

        var plan = Plan(data, Ctx(imported: ["done"]), Select("a") with { From = new DateOnly(2026, 3, 10) });

        Assert.Equal(1, Assert.Single(AccountPlan(plan, "a").UnselectedTransfers).Count);
    }

    [Fact]
    public void TheNote_IsEmptyForAnAccountThatIsNotSelected_AndForTransfersBetweenSelectedAccounts()
    {
        var data = ThreeAccounts(Transfer("t1", "a", 1m, "t1r", "b", 1m));

        var plan = Plan(data, Ctx(), Select("a", "b"));

        Assert.All(plan.Accounts, a => Assert.Empty(a.UnselectedTransfers));
        Assert.Empty(Plan(data, Ctx(), Select("c")).Accounts.SelectMany(a => a.UnselectedTransfers));
    }

    // ── What the reader could not use ───────────────────────────────────────────────────

    [Fact]
    public void TheRowsTheReaderSkipped_AreErrorsOfThePlan()
    {
        var plan = Plan(Data([Src("a")], [], skipped: ["Transaction #4: no date"]), Ctx(), Select("a"));

        var error = Assert.Single(plan.Errors);
        Assert.Equal("Transaction #4: no date", error.Reason);
        Assert.Null(error.Account);
        Assert.Null(error.Date);
        Assert.Null(error.Amount);
    }

    [Fact]
    public void ALeftOutTransaction_IsDescribedByItsAccountItsLocalDateAndItsAmount()
    {
        var plan = PlanOne(Tx("t", "a", DebitAndCreditTransactionType.Expense, 0m, date: new DateTimeOffset(2026, 3, 14, 23, 30, 0, TimeSpan.Zero)));

        var omitted = Assert.Single(plan.Omitted);
        Assert.Equal("Main", omitted.Account);
        Assert.Equal(new DateTimeOffset(2026, 3, 15, 0, 30, 0, TimeSpan.FromHours(1)), omitted.Date);
    }

    [Fact]
    public void WhenNothingIsWrong_ThereAreNoIssues()
    {
        var plan = Plan(Data([Src("a")], [Exp("t", "a", 1m)]), Ctx(), Select("a"));

        Assert.Empty(plan.Omitted);
        Assert.Empty(plan.Errors);
        Assert.Equal(0, plan.OmittedTransferCount);
        Assert.Equal(0, plan.AlreadyImportedCount);
    }
}
