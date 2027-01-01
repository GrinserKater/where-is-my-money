using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels.Tests;

public class TransactionEditorViewModelTests
{
    private static readonly Guid AccountId = Guid.NewGuid();

    private sealed class Setup
    {
        public PagedTransactionAgent Transactions   { get; } = new();
        public NamesOfCategories     Categories     { get; } = new();
        public NamesOfCounterparties Counterparties { get; } = new();
        public FakeTagAgent          Tags           { get; } = new();
        public FakeCurrencyAgent     Currencies     { get; } = new()
        {
            Currencies = [new Currency { Code = "CHF", Name = "Swiss franc" }, new Currency { Code = "EUR", Name = "Euro" }, new Currency { Code = "PLN", Name = "Polish złoty" }],
        };

        public int Saved     { get; private set; }
        public int Cancelled { get; private set; }
        public int Deleted   { get; private set; }

        public List<AccountChoice> Accounts { get; } = [new(AccountId, "Main", "CHF")];

        public TransactionEditorViewModel Editor(Transaction? edit = null, string currency = "CHF") => new(
            AccountId, currency, Transactions, Categories, Counterparties, Tags, Currencies, Accounts, () => Saved++, () => Cancelled++, edit, () => Deleted++);

        public async Task<TransactionEditorViewModel> Loaded(Transaction? edit = null)
        {
            var editor = Editor(edit);
            await editor.LoadCommand.ExecuteAsync(null);
            return editor;
        }

        /// <summary>A form that is loaded and has an amount, so that it can be saved.</summary>
        public async Task<TransactionEditorViewModel> Ready(string amount = "12.50")
        {
            var editor = await Loaded();
            editor.AmountText = amount;
            return editor;
        }
    }

    private static Transaction Expense() => new()
    {
        Id                  = Guid.NewGuid(),
        AccountId           = AccountId,
        Type                = TransactionType.Expense,
        Amount              = 20m,
        ConvertedAmount     = 20m,
        Currency            = new Currency { Code = "CHF", Name = "Swiss franc" },
        AccountCurrencyCode = "CHF",
        ExchangeRate        = 1m,
        IsDebit             = true,
        Description         = "lunch",
        Note                = "with Anna",
        Color               = "#FF9800",
        TransactionDate     = new DateTimeOffset(2026, 3, 15, 10, 30, 0, TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 3, 15))),
        CreatedAt           = new DateTimeOffset(2026, 3, 15, 11, 0, 0, TimeSpan.Zero),
        UpdatedAt           = new DateTimeOffset(2026, 3, 15, 11, 0, 0, TimeSpan.Zero),
        IsImported          = true,
        ImportedAt          = new DateTimeOffset(2026, 3, 16, 8, 0, 0, TimeSpan.Zero),
        ExternalSource      = "dc",
        ExternalId          = "42",
    };

    private static Category Cat(string name, Guid? parent = null, bool archived = false) =>
        new() { Id = Guid.NewGuid(), Name = name, ParentId = parent, IsArchived = archived };

    private static Counterparty Party(string name, CounterpartyKind kind, bool archived = false) =>
        new() { Id = Guid.NewGuid(), Name = name, Kind = kind, IsArchived = archived };

    // ── The form ────────────────────────────────────────────────────────────────────────

    [Fact]
    public void ANewTransaction_IsAnExpenseOfToday_WithTheTimeToTheMinute()
    {
        var editor = new Setup().Editor();

        Assert.Equal("New Transaction", editor.Title);
        Assert.False(editor.IsEditMode);
        Assert.True(editor.IsExpense);
        Assert.False(editor.IsIncome);
        Assert.Equal("Payee", editor.CounterpartyLabel);
        Assert.Equal("CHF", editor.CurrencyCode);
        Assert.Equal(DateTimeOffset.Now.Date, editor.Date!.Value.Date);
        Assert.Equal(0, editor.Time!.Value.Seconds);
    }

    [Fact]
    public async Task ThePayeeBecomesThePayer_WhenTheTypeIsIncome()
    {
        var editor = await new Setup().Loaded();

        editor.SelectIncomeCommand.Execute(null);

        Assert.True(editor.IsIncome);
        Assert.False(editor.IsExpense);
        Assert.Equal("Payer", editor.CounterpartyLabel);

        editor.SelectExpenseCommand.Execute(null);
        Assert.True(editor.IsExpense);
        Assert.Equal("Payee", editor.CounterpartyLabel);
    }

    [Fact]
    public void CancelingTheForm_CallsTheCancelAction()
    {
        var setup = new Setup();
        var editor = setup.Editor();

        editor.CancelCommand.Execute(null);

        Assert.Equal(1, setup.Cancelled);
        Assert.Equal(0, setup.Saved);
    }

    // ── Loading ─────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task BeforeItIsLoaded_TheFormCannotBeSaved()
    {
        var editor = new Setup().Editor();
        editor.AmountText = "5";

        Assert.False(editor.IsLoaded);
        Assert.False(editor.SaveCommand.CanExecute(null));

        await editor.LoadCommand.ExecuteAsync(null);

        Assert.True(editor.IsLoaded);
        Assert.True(editor.SaveCommand.CanExecute(null));
    }

    [Theory]
    [InlineData("categories")]
    [InlineData("counterparties")]
    [InlineData("tags")]
    [InlineData("currencies")]
    public async Task WhenSomethingCannotBeRead_TheFormSaysSo_AndCannotBeSaved_UntilItIsLoadedAgain(string failing)
    {
        var setup = new Setup();
        setup.Categories.Fails     = failing == "categories";
        setup.Counterparties.Fails = failing == "counterparties";
        setup.Tags.Fails           = failing == "tags";
        setup.Currencies.Fails     = failing == "currencies";
        var editor = setup.Editor();
        editor.AmountText = "5";

        await editor.LoadCommand.ExecuteAsync(null);

        Assert.Equal("Failed to read the data. Please try again.", editor.LoadError);
        Assert.False(editor.IsLoaded);
        Assert.False(editor.SaveCommand.CanExecute(null));

        setup.Categories.Fails = setup.Counterparties.Fails = setup.Tags.Fails = setup.Currencies.Fails = false;
        await editor.LoadCommand.ExecuteAsync(null);

        Assert.Null(editor.LoadError);
        Assert.True(editor.IsLoaded);
        Assert.True(editor.SaveCommand.CanExecute(null));
    }

    [Fact]
    public async Task TheCategoriesAreOffered_WithoutTheArchivedOnes_InOrderOfTheirParents()
    {
        var setup  = new Setup();
        var food   = Cat("Food");
        var travel = Cat("Travel");
        setup.Categories.Categories = [travel, Cat("Bread", food.Id), food, Cat("Gone", archived: true)];

        var editor = await setup.Loaded();

        Assert.Equal(["Food", "Bread", "Travel"], editor.CategoryField.Items.Select(i => i.Name));
        Assert.Equal("Food › Bread", editor.CategoryField.Items[1].Display);
    }

    [Fact]
    public async Task ThePayeesAreOfferedForAnExpense_AndThePayersForAnIncome()
    {
        var setup = new Setup();
        setup.Counterparties.Counterparties =
            [Party("Shop", CounterpartyKind.Payee), Party("Employer", CounterpartyKind.Payer), Party("Gone", CounterpartyKind.Payee, archived: true)];
        var editor = await setup.Loaded();

        Assert.Equal(["Shop"], editor.CounterpartyField.Items.Select(i => i.Name));

        editor.SelectIncomeCommand.Execute(null);

        Assert.Equal(["Employer"], editor.CounterpartyField.Items.Select(i => i.Name));
    }

    [Fact]
    public async Task ChangingTheType_EmptiesTheCounterparty()
    {
        var setup = new Setup();
        setup.Counterparties.Counterparties = [Party("Shop", CounterpartyKind.Payee)];
        var editor = await setup.Loaded();
        editor.CounterpartyField.Text = "Shop";

        editor.SelectIncomeCommand.Execute(null);

        Assert.Equal(string.Empty, editor.CounterpartyField.Text);
        Assert.False(editor.CounterpartyField.HasInput);
    }

    // ── The amount, the date and the time ───────────────────────────────────────────────

    [Fact]
    public async Task WithNoAmount_TheFormCannotBeSaved_AndSaysNothingYet()
    {
        var editor = await new Setup().Loaded();

        Assert.False(editor.SaveCommand.CanExecute(null));
        Assert.Null(editor.AmountError);
    }

    [Theory]
    [InlineData("abc", "Enter a valid amount.")]
    [InlineData("1,2,3", "Enter a valid amount.")]
    [InlineData("0", "Enter an amount greater than 0.")]
    [InlineData("-5", "Enter an amount greater than 0.")]
    public async Task ABadAmount_IsSaid_AndTheFormCannotBeSaved(string text, string message)
    {
        var editor = await new Setup().Loaded();

        editor.AmountText = text;

        Assert.Equal(message, editor.AmountError);
        Assert.False(editor.SaveCommand.CanExecute(null));
    }

    [Theory]
    [InlineData("12,5", 12.5)]
    [InlineData("12.5", 12.5)]
    [InlineData("1 234,50", 1234.5)]
    public async Task TheAmountMayUseACommaOrADot(string text, double expected)
    {
        var setup  = new Setup();
        var editor = await setup.Ready(text);

        await editor.SaveCommand.ExecuteAsync(null);

        var saved = Assert.Single(setup.Transactions.Added);
        Assert.Equal((decimal)expected, saved.Amount);
        Assert.Equal((decimal)expected, saved.ConvertedAmount);
    }

    [Fact]
    public async Task WithNoDate_TheFormCannotBeSaved()
    {
        var editor = await new Setup().Ready();

        editor.Date = null;

        Assert.False(editor.SaveCommand.CanExecute(null));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(24 * 60)]
    public async Task ATimeThatIsNotATimeOfDay_CannotBeSaved(int minutes)
    {
        var editor = await new Setup().Ready();

        editor.Time = TimeSpan.FromMinutes(minutes);

        Assert.False(editor.SaveCommand.CanExecute(null));
    }

    [Fact]
    public async Task WithNoTime_TheFormCannotBeSaved()
    {
        var editor = await new Setup().Ready();

        editor.Time = null;

        Assert.False(editor.SaveCommand.CanExecute(null));
    }

    // ── Saving a new transaction ────────────────────────────────────────────────────────

    [Fact]
    public async Task ANewExpense_IsSaved_InTheCurrencyOfTheAccount_AndTheFormIsClosed()
    {
        var setup  = new Setup();
        var editor = await setup.Ready("12,50");
        editor.Date = new DateTimeOffset(2026, 3, 15, 0, 0, 0, TimeSpan.Zero);
        editor.Time = new TimeSpan(10, 30, 0);

        await editor.SaveCommand.ExecuteAsync(null);

        var saved = Assert.Single(setup.Transactions.Added);
        Assert.Empty(setup.Transactions.Updated);
        Assert.NotEqual(Guid.Empty, saved.Id);
        Assert.Equal(AccountId, saved.AccountId);
        Assert.Equal(TransactionType.Expense, saved.Type);
        Assert.True(saved.IsDebit);
        Assert.Equal(12.5m, saved.Amount);
        Assert.Equal("CHF", saved.Currency.Code);
        Assert.Equal("CHF", saved.AccountCurrencyCode);
        Assert.Equal(1m, saved.ExchangeRate);
        Assert.Equal(TransactionTime.Compose(new DateTime(2026, 3, 15), 10, 30, TimeZoneInfo.Local), saved.TransactionDate);
        Assert.Null(saved.Description);
        Assert.Null(saved.Note);
        Assert.Null(saved.CategoryId);
        Assert.Null(saved.CounterpartyId);
        Assert.Empty(saved.TagIds);
        Assert.False(saved.IsImported);
        Assert.Equal(1, setup.Saved);
        Assert.Null(editor.SaveError);
        Assert.False(editor.IsSaving);
    }

    [Fact]
    public async Task AnIncome_IsNotADebit()
    {
        var setup  = new Setup();
        var editor = await setup.Ready();
        editor.SelectIncomeCommand.Execute(null);

        await editor.SaveCommand.ExecuteAsync(null);

        var saved = Assert.Single(setup.Transactions.Added);
        Assert.Equal(TransactionType.Income, saved.Type);
        Assert.False(saved.IsDebit);
    }

    [Fact]
    public async Task TheDescriptionAndTheNote_AreTrimmed_AndEmptyOnesAreNull()
    {
        var setup  = new Setup();
        var editor = await setup.Ready();
        editor.Description = "  lunch  ";
        editor.Note        = "   ";

        await editor.SaveCommand.ExecuteAsync(null);

        var saved = Assert.Single(setup.Transactions.Added);
        Assert.Equal("lunch", saved.Description);
        Assert.Null(saved.Note);
    }

    [Fact]
    public async Task ALongDescriptionAndNote_AreCut_AndTheFieldsSaySo()
    {
        var setup  = new Setup();
        var editor = await setup.Ready();
        editor.Description = new string('d', Transaction.MaxDescriptionLength + 5);
        editor.Note        = new string('n', Transaction.MaxNoteLength + 5);

        Assert.Contains("Longer text will be cut", editor.DescriptionMessage);
        Assert.Contains("Longer text will be cut", editor.NoteMessage);

        await editor.SaveCommand.ExecuteAsync(null);

        var saved = Assert.Single(setup.Transactions.Added);
        Assert.Equal(Transaction.MaxDescriptionLength, saved.Description!.Length);
        Assert.Equal(Transaction.MaxNoteLength, saved.Note!.Length);
    }

    [Fact]
    public async Task WhenTheTransactionCannotBeSaved_TheFormSaysSo_AndStaysOpen_AndCanBeSavedAgain()
    {
        var setup  = new Setup();
        var editor = await setup.Ready();
        setup.Transactions.FailsToSave = true;

        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Equal("Failed to save transaction. Please try again.", editor.SaveError);
        Assert.Equal(0, setup.Saved);
        Assert.False(editor.IsSaving);
        Assert.True(editor.SaveCommand.CanExecute(null));

        setup.Transactions.FailsToSave = false;
        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Null(editor.SaveError);
        Assert.Equal(1, setup.Saved);
    }

    [Fact]
    public async Task WhileTheTransactionIsSaved_TheFormCannotBeSavedAgain()
    {
        var setup  = new Setup();
        var editor = await setup.Ready();
        setup.Transactions.SaveGate = new TaskCompletionSource();

        var running = editor.SaveCommand.ExecuteAsync(null);

        Assert.True(editor.IsSaving);
        Assert.False(editor.SaveCommand.CanExecute(null));

        setup.Transactions.SaveGate.SetResult();
        await running;

        Assert.False(editor.IsSaving);
        Assert.Single(setup.Transactions.Added);
        Assert.Equal(1, setup.Saved);
    }

    // ── Category and counterparty ───────────────────────────────────────────────────────

    [Fact]
    public async Task APickedCategoryAndCounterparty_AreSavedByTheirIds()
    {
        var setup = new Setup();
        var food  = Cat("Food");
        var shop  = Party("Shop", CounterpartyKind.Payee);
        setup.Categories.Categories         = [food];
        setup.Counterparties.Counterparties = [shop];
        var editor = await setup.Ready();
        editor.CategoryField.Select(editor.CategoryField.Items[0]);
        editor.CounterpartyField.Select(editor.CounterpartyField.Items[0]);

        await editor.SaveCommand.ExecuteAsync(null);

        var saved = Assert.Single(setup.Transactions.Added);
        Assert.Equal(food.Id, saved.CategoryId);
        Assert.Equal(shop.Id, saved.CounterpartyId);
        Assert.Empty(setup.Categories.Added);
        Assert.Empty(setup.Counterparties.Added);
    }

    [Fact]
    public async Task ATypedNameOfAnExistingCategoryAndCounterparty_MeansThem_WhateverTheCase()
    {
        var setup = new Setup();
        var food  = Cat("Food");
        var shop  = Party("Shop", CounterpartyKind.Payee);
        setup.Categories.Categories         = [food];
        setup.Counterparties.Counterparties = [shop];
        var editor = await setup.Ready();
        editor.CategoryField.Text     = "  fOOD ";
        editor.CounterpartyField.Text = "SHOP";

        await editor.SaveCommand.ExecuteAsync(null);

        var saved = Assert.Single(setup.Transactions.Added);
        Assert.Equal(food.Id, saved.CategoryId);
        Assert.Equal(shop.Id, saved.CounterpartyId);
        Assert.Empty(setup.Categories.Added);
        Assert.Empty(setup.Counterparties.Added);
    }

    [Fact]
    public async Task ANewCategoryName_MakesATopLevelCategory_ThatTheTransactionGets()
    {
        var setup  = new Setup();
        var editor = await setup.Ready();
        editor.CategoryField.Text = "  Fresh ";

        await editor.SaveCommand.ExecuteAsync(null);

        var created = Assert.Single(setup.Categories.Added);
        Assert.Equal("Fresh", created.Name);
        Assert.Null(created.ParentId);
        Assert.Equal(created.Id, Assert.Single(setup.Transactions.Added).CategoryId);
    }

    [Fact]
    public async Task ANewPayeeName_MakesAPayee_AndANewPayerNameMakesAPayer()
    {
        var setup  = new Setup();
        var editor = await setup.Ready();
        editor.CounterpartyField.Text = "Shop";
        await editor.SaveCommand.ExecuteAsync(null);

        var income = await setup.Ready();
        income.SelectIncomeCommand.Execute(null);
        income.CounterpartyField.Text = "Employer";
        await income.SaveCommand.ExecuteAsync(null);

        Assert.Equal([(CounterpartyKind.Payee, "Shop"), (CounterpartyKind.Payer, "Employer")],
            setup.Counterparties.Added.Select(c => (c.Kind, c.Name)));
        Assert.Equal(setup.Counterparties.Added[0].Id, setup.Transactions.Added[0].CounterpartyId);
        Assert.Equal(setup.Counterparties.Added[1].Id, setup.Transactions.Added[1].CounterpartyId);
    }

    [Fact]
    public async Task ANewNameLongerThanTheLimit_IsCut()
    {
        var setup  = new Setup();
        var editor = await setup.Ready();
        editor.CategoryField.Text = new string('c', Category.MaxNameLength + 5);

        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Equal(Category.MaxNameLength, Assert.Single(setup.Categories.Added).Name.Length);
    }

    [Fact]
    public async Task TheNameOfAnArchivedCategory_IsRefused_AndNothingIsSaved()
    {
        var setup = new Setup();
        setup.Categories.Categories = [Cat("Old", archived: true)];
        var editor = await setup.Ready();
        editor.CategoryField.Text = "old";

        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Equal("A category named \"old\" is archived. Restore it in Categories first.", editor.SaveError);
        Assert.Empty(setup.Transactions.Added);
        Assert.Empty(setup.Categories.Added);
        Assert.Equal(0, setup.Saved);
        Assert.False(editor.IsSaving);
    }

    [Theory]
    [InlineData(false, "payee")]
    [InlineData(true, "payer")]
    public async Task TheNameOfAnArchivedCounterparty_IsRefused_ByItsKind(bool income, string noun)
    {
        var setup = new Setup();
        setup.Counterparties.Counterparties =
            [Party("Old", income ? CounterpartyKind.Payer : CounterpartyKind.Payee, archived: true)];
        var editor = await setup.Ready();
        if (income)
            editor.SelectIncomeCommand.Execute(null);
        editor.CounterpartyField.Text = "old";

        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Equal($"A {noun} named \"old\" is archived. Restore it in Counterparties first.", editor.SaveError);
        Assert.Empty(setup.Transactions.Added);
    }

    [Fact]
    public async Task ANewCategoryThatCannotBeMade_IsSaid_AndNothingIsSaved()
    {
        var setup = new Setup();
        setup.Categories.FailsToAdd = true;
        var editor = await setup.Ready();
        editor.CategoryField.Text = "Fresh";

        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Equal("Failed to create category.", editor.SaveError);
        Assert.Empty(setup.Transactions.Added);
    }

    [Fact]
    public async Task ANewCounterpartyThatCannotBeMade_IsSaid_AndNothingIsSaved()
    {
        var setup = new Setup();
        setup.Counterparties.FailsToAdd = true;
        var editor = await setup.Ready();
        editor.CounterpartyField.Text = "Shop";

        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Equal("Failed to create payee.", editor.SaveError);
        Assert.Empty(setup.Transactions.Added);
    }

    [Fact]
    public async Task WhenTheSaveFailsAfterACategoryWasMade_ASecondTryUsesIt_InsteadOfMakingItAgain()
    {
        var setup  = new Setup();
        var editor = await setup.Ready();
        editor.CategoryField.Text     = "Fresh";
        editor.CounterpartyField.Text = "Shop";
        setup.Transactions.FailsToSave = true;
        await editor.SaveCommand.ExecuteAsync(null);

        setup.Transactions.FailsToSave = false;
        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Single(setup.Categories.Added);
        Assert.Single(setup.Counterparties.Added);
        var saved = Assert.Single(setup.Transactions.Added);
        Assert.Equal(setup.Categories.Added[0].Id, saved.CategoryId);
        Assert.Equal(setup.Counterparties.Added[0].Id, saved.CounterpartyId);
    }

    [Fact]
    public async Task APayeeThatWasMade_IsStillThere_AfterTheTypeWasChangedAndChangedBack()
    {
        var setup  = new Setup();
        var editor = await setup.Ready();
        editor.CounterpartyField.Text  = "Shop";
        setup.Transactions.FailsToSave = true;
        await editor.SaveCommand.ExecuteAsync(null);

        editor.SelectIncomeCommand.Execute(null);
        editor.SelectExpenseCommand.Execute(null);
        editor.CounterpartyField.Text  = "Shop";
        setup.Transactions.FailsToSave = false;
        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Single(setup.Counterparties.Added);
        Assert.Equal(setup.Counterparties.Added[0].Id, Assert.Single(setup.Transactions.Added).CounterpartyId);
    }

    // ── Tags ────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheTagsOfTheTransaction_AreSaved_AndANewTagIsMadeFirst()
    {
        var setup = new Setup();
        var trip  = new Tag { Id = Guid.NewGuid(), Name = "trip" };
        setup.Tags.Tags = [trip];
        var editor = await setup.Ready();
        editor.TagsField.Input.Text = "trip";
        editor.TagsField.Commit();
        editor.TagsField.Input.Text = "fresh";
        editor.TagsField.Commit();

        await editor.SaveCommand.ExecuteAsync(null);

        var made = Assert.Single(setup.Tags.Added);
        Assert.Equal("fresh", made.Name);
        var saved = Assert.Single(setup.Transactions.Added);
        Assert.Equal(new[] { trip.Id, made.Id }.Order(), saved.TagIds.Order());
    }

    [Fact]
    public async Task ATagThatWasTypedButNotAdded_IsAddedWhenTheFormIsSaved()
    {
        var setup  = new Setup();
        var editor = await setup.Ready();
        editor.TagsField.Input.Text = "pending";

        await editor.SaveCommand.ExecuteAsync(null);

        var made = Assert.Single(setup.Tags.Added);
        Assert.Equal("pending", made.Name);
        Assert.Equal([made.Id], Assert.Single(setup.Transactions.Added).TagIds);
    }

    [Fact]
    public async Task ATypedTagThatCannotBeAdded_StopsTheSave_AndSaysWhy()
    {
        var setup = new Setup();
        setup.Tags.Tags = [new Tag { Id = Guid.NewGuid(), Name = "old", IsArchived = true }];
        var editor = await setup.Ready();
        editor.TagsField.Input.Text = "old";

        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Equal("A tag named \"old\" is archived. Restore it in Tags first.", editor.TagsField.Message);
        Assert.Empty(setup.Transactions.Added);
        Assert.Equal(0, setup.Saved);
        Assert.False(editor.IsSaving);
    }

    [Fact]
    public async Task ATagThatCannotBeMade_IsSaid_AndNothingIsSaved()
    {
        var setup = new Setup();
        setup.Tags.AddError = new IOException("disk");
        var editor = await setup.Ready();
        editor.TagsField.Input.Text = "fresh";
        editor.TagsField.Commit();

        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Equal("Failed to create tag \"fresh\".", editor.SaveError);
        Assert.Empty(setup.Transactions.Added);
    }

    [Fact]
    public async Task WhenTheTagAgentRefusesATag_ItsMessageIsSaid()
    {
        var setup = new Setup();
        setup.Tags.AddError = new InvalidOperationException("A tag with this name exists.");
        var editor = await setup.Ready();
        editor.TagsField.Input.Text = "fresh";
        editor.TagsField.Commit();

        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Equal("A tag with this name exists.", editor.SaveError);
        Assert.Empty(setup.Transactions.Added);
    }

    // ── Editing ─────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task AnEditedTransaction_FillsTheForm()
    {
        var setup = new Setup();
        var food  = Cat("Food");
        var shop  = Party("Shop", CounterpartyKind.Payee);
        var trip  = new Tag { Id = Guid.NewGuid(), Name = "trip" };
        setup.Categories.Categories         = [food];
        setup.Counterparties.Counterparties = [shop];
        setup.Tags.Tags                     = [trip];
        var edited = Expense() with { CategoryId = food.Id, CounterpartyId = shop.Id, TagIds = [trip.Id] };

        var editor = await setup.Loaded(edited);

        Assert.True(editor.IsEditMode);
        Assert.Equal("Edit Transaction", editor.Title);
        Assert.True(editor.IsExpense);
        Assert.Equal("20.00", editor.AmountText);
        Assert.Equal("lunch", editor.Description);
        Assert.Equal("with Anna", editor.Note);
        Assert.Equal(new DateTime(2026, 3, 15), editor.Date!.Value.Date);
        Assert.Equal(new TimeSpan(10, 30, 0), editor.Time);
        Assert.Equal(food.Id, editor.CategoryField.SelectedItem!.Id);
        Assert.Equal(shop.Id, editor.CounterpartyField.SelectedItem!.Id);
        Assert.Equal("Food", editor.CategoryField.Text);
        Assert.Equal("trip", Assert.Single(editor.TagsField.Chips).Name);
    }

    [Fact]
    public async Task AnEditedIncome_ShowsItsPayer()
    {
        var setup    = new Setup();
        var employer = Party("Employer", CounterpartyKind.Payer);
        setup.Counterparties.Counterparties = [employer, Party("Shop", CounterpartyKind.Payee)];

        var editor = await setup.Loaded(Expense() with { Type = TransactionType.Income, IsDebit = false, CounterpartyId = employer.Id });

        Assert.True(editor.IsIncome);
        Assert.Equal("Employer", editor.CounterpartyField.Text);
        Assert.Equal(["Employer"], editor.CounterpartyField.Items.Select(i => i.Name));
    }

    [Fact]
    public async Task AnEditedTransaction_CannotBeSaved_UntilSomethingIsChanged_AndNotAgainWhenItIsChangedBack()
    {
        var editor = await new Setup().Loaded(Expense());
        Assert.False(editor.SaveCommand.CanExecute(null));

        editor.Description = "dinner";
        Assert.True(editor.SaveCommand.CanExecute(null));

        editor.Description = "lunch";
        Assert.False(editor.SaveCommand.CanExecute(null));
    }

    [Theory]
    [InlineData("amount")]
    [InlineData("type")]
    [InlineData("date")]
    [InlineData("time")]
    [InlineData("note")]
    [InlineData("category")]
    [InlineData("counterparty")]
    [InlineData("tag")]
    public async Task AnyChange_OfAnEditedTransaction_AllowsTheSave(string change)
    {
        var editor = await new Setup().Loaded(Expense());

        switch (change)
        {
            case "amount":       editor.AmountText = "21"; break;
            case "type":         editor.SelectIncomeCommand.Execute(null); break;
            case "date":         editor.Date = editor.Date!.Value.AddDays(1); break;
            case "time":         editor.Time = new TimeSpan(10, 31, 0); break;
            case "note":         editor.Note = "alone"; break;
            case "category":     editor.CategoryField.Text = "Something"; break;
            case "counterparty": editor.CounterpartyField.Text = "Somebody"; break;
            case "tag":          editor.TagsField.Input.Text = "tagged"; break;
        }

        Assert.True(editor.SaveCommand.CanExecute(null));
    }

    [Fact]
    public async Task AnEditedTransaction_IsUpdated_WithItsId_AndKeepsWhatTheFormDoesNotShow()
    {
        var setup  = new Setup();
        var edited = Expense();
        var editor = await setup.Loaded(edited);
        editor.AmountText = "25,5";

        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Empty(setup.Transactions.Added);
        var saved = Assert.Single(setup.Transactions.Updated);
        Assert.Equal(edited.Id, saved.Id);
        Assert.Equal(25.5m, saved.Amount);
        Assert.Equal(edited.TransactionDate, saved.TransactionDate);
        Assert.Equal("#FF9800", saved.Color);
        Assert.Equal(edited.CreatedAt, saved.CreatedAt);
        Assert.True(saved.IsImported);
        Assert.Equal(edited.ImportedAt, saved.ImportedAt);
        Assert.Equal("dc", saved.ExternalSource);
        Assert.Equal("42", saved.ExternalId);
        Assert.Equal(1, setup.Saved);
    }

    [Fact]
    public async Task ChangingTheTypeOfAnEditedTransaction_ChangesItsDirection()
    {
        var setup  = new Setup();
        var editor = await setup.Loaded(Expense());
        editor.SelectIncomeCommand.Execute(null);

        await editor.SaveCommand.ExecuteAsync(null);

        var saved = Assert.Single(setup.Transactions.Updated);
        Assert.Equal(TransactionType.Income, saved.Type);
        Assert.False(saved.IsDebit);
    }

    [Fact]
    public async Task AnArchivedCategoryAndCounterpartyOfAnEditedTransaction_AreShown_AndKeptOnSave()
    {
        var setup = new Setup();
        var old   = Cat("Old", archived: true);
        var gone  = Party("Gone", CounterpartyKind.Payee, archived: true);
        setup.Categories.Categories         = [old];
        setup.Counterparties.Counterparties = [gone];
        var editor = await setup.Loaded(Expense() with { CategoryId = old.Id, CounterpartyId = gone.Id });

        Assert.Equal("Old", editor.CategoryField.Text);
        Assert.True(editor.CategoryField.SelectedItem!.IsArchived);
        Assert.Equal("Gone", editor.CounterpartyField.Text);

        editor.Description = "changed";
        await editor.SaveCommand.ExecuteAsync(null);

        var saved = Assert.Single(setup.Transactions.Updated);
        Assert.Equal(old.Id, saved.CategoryId);
        Assert.Equal(gone.Id, saved.CounterpartyId);
    }

    [Fact]
    public async Task EmptyingTheCategory_TakesItOffTheEditedTransaction()
    {
        var setup = new Setup();
        var food  = Cat("Food");
        setup.Categories.Categories = [food];
        var editor = await setup.Loaded(Expense() with { CategoryId = food.Id });

        editor.CategoryField.Clear();
        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Null(Assert.Single(setup.Transactions.Updated).CategoryId);
    }

    [Fact]
    public async Task ChangingTheTypeBackToTheOriginalOne_BringsTheCounterpartyBack()
    {
        var setup = new Setup();
        var shop  = Party("Shop", CounterpartyKind.Payee);
        setup.Counterparties.Counterparties = [shop];
        var editor = await setup.Loaded(Expense() with { CounterpartyId = shop.Id });

        editor.SelectIncomeCommand.Execute(null);
        Assert.False(editor.CounterpartyField.HasInput);

        editor.SelectExpenseCommand.Execute(null);

        Assert.Equal(shop.Id, editor.CounterpartyField.SelectedItem!.Id);
        Assert.False(editor.SaveCommand.CanExecute(null));
    }

    // ── Deleting ────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ANewTransaction_CannotBeDeleted()
    {
        var editor = await new Setup().Loaded();

        Assert.False(editor.DeleteCommand.CanExecute(null));
    }

    [Fact]
    public async Task Deleting_AsksFirst_AndDeletesNothingYet()
    {
        var setup  = new Setup();
        var edited = Expense();
        var editor = await setup.Loaded(edited);

        editor.DeleteCommand.Execute(null);

        Assert.NotNull(editor.DeleteDialog);
        Assert.Contains("Delete transaction:", editor.DeleteDialog!.Message);
        Assert.Empty(setup.Transactions.Deleted);
        Assert.Equal(0, setup.Deleted);
    }

    [Fact]
    public async Task ConfirmingTheQuestion_DeletesTheTransaction_ClosesTheQuestion_AndSaysSo()
    {
        var setup  = new Setup();
        var edited = Expense();
        var editor = await setup.Loaded(edited);
        editor.DeleteCommand.Execute(null);

        await editor.DeleteDialog!.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal(edited.Id, Assert.Single(setup.Transactions.Deleted).Id);
        Assert.Null(editor.DeleteDialog);
        Assert.Equal(1, setup.Deleted);
        Assert.Equal(0, setup.Saved);
    }

    [Fact]
    public async Task CancelingTheQuestion_KeepsTheTransaction()
    {
        var setup  = new Setup();
        var editor = await setup.Loaded(Expense());
        editor.DeleteCommand.Execute(null);

        editor.DeleteDialog!.CancelCommand.Execute(null);

        Assert.Null(editor.DeleteDialog);
        Assert.Empty(setup.Transactions.Deleted);
        Assert.Equal(0, setup.Deleted);
    }

    [Fact]
    public async Task Back_ClosesTheQuestionFirst_AndThenLeavesTheFormToTheShell()
    {
        var editor = await new Setup().Loaded(Expense());
        Assert.False(editor.TryGoBack());

        editor.DeleteCommand.Execute(null);

        Assert.True(editor.TryGoBack());
        Assert.Null(editor.DeleteDialog);
        Assert.False(editor.TryGoBack());
    }

    [Fact]
    public async Task WhileTheTransactionIsSaved_ItCannotBeDeleted()
    {
        var setup  = new Setup();
        var editor = await setup.Loaded(Expense());
        editor.Description = "changed";
        setup.Transactions.SaveGate = new TaskCompletionSource();

        var running = editor.SaveCommand.ExecuteAsync(null);

        Assert.False(editor.DeleteCommand.CanExecute(null));

        setup.Transactions.SaveGate.SetResult();
        await running;
    }

    // ── What can be edited ──────────────────────────────────────────────────────────────

    [Fact]
    public void OnlyAnIncomeOrAnExpense_CanBeEdited_InAnyCurrency()
    {
        Assert.True(TransactionEditorViewModel.CanEdit(Expense()));
        Assert.True(TransactionEditorViewModel.CanEdit(Expense() with { Type = TransactionType.Income }));
        Assert.True(TransactionEditorViewModel.CanEdit(Expense() with { Currency = new Currency { Code = "EUR" } }));
        Assert.False(TransactionEditorViewModel.CanEdit(Expense() with { Type = TransactionType.Transfer }));
        Assert.False(TransactionEditorViewModel.CanEdit(Expense() with { Type = TransactionType.BalanceAdjustment }));
        Assert.False(TransactionEditorViewModel.CanEdit(Expense() with { LinkedTransactionId = Guid.NewGuid() }));
    }

    [Fact]
    public void ATransactionThatCannotBeEdited_IsRefusedByTheForm()
    {
        var setup = new Setup();

        Assert.Throws<ArgumentException>(() => setup.Editor(Expense() with { Type = TransactionType.Transfer }));
        Assert.Throws<ArgumentException>(() => setup.Editor(Expense() with { Type = TransactionType.BalanceAdjustment }));
    }

    // ── Another currency than the account's ─────────────────────────────────────────────

    private static Currency Eur => new() { Code = "EUR", Name = "Euro" };

    [Fact]
    public async Task TheCurrencies_AreOffered_AndTheOneOfTheAccountIsChosen()
    {
        var editor = await new Setup().Loaded();

        Assert.Equal(["CHF", "EUR", "PLN"], editor.AvailableCurrencies.Select(c => c.Code));
        Assert.Equal("CHF", editor.SelectedCurrency!.Code);
        Assert.Equal("CHF", editor.CurrencyCode);
        Assert.Equal("CHF", editor.AccountCurrencyCode);
        Assert.False(editor.IsForeign);
        Assert.Equal(1m, editor.ExchangeRate);
        Assert.Null(editor.ExchangeRateError);
        Assert.Null(editor.ExchangeRateHint);
        Assert.Null(editor.AccountAmountDisplay);
    }

    [Fact]
    public async Task ACurrencyThatIsNotOnTheList_IsPutOnIt_SoTheFormCanShowIt()
    {
        var setup = new Setup();
        var editor = setup.Editor(currency: "USD");

        await editor.LoadCommand.ExecuteAsync(null);

        Assert.Equal("USD", editor.SelectedCurrency!.Code);
        Assert.Contains(editor.AvailableCurrencies, c => c.Code == "USD");
    }

    [Fact]
    public async Task AnotherCurrency_HasARate_ThatMustBeGreaterThanZero_AndTheFormSaysWhatTheAccountGets()
    {
        var editor = await new Setup().Ready("100");

        editor.SelectedCurrency = editor.AvailableCurrencies.Single(c => c.Code == "EUR");

        Assert.True(editor.IsForeign);
        Assert.Equal("EUR", editor.CurrencyCode);
        Assert.Equal("1.0000", editor.ExchangeRateText);   // the rate stays 1 until it is typed

        editor.ExchangeRateText = "0,94";
        Assert.Equal(0.94m, editor.ExchangeRate);
        Assert.Null(editor.ExchangeRateError);
        Assert.Equal("1 EUR = 0.94 CHF", editor.ExchangeRateHint);
        Assert.Equal($"{94m.ToString("N2", System.Globalization.CultureInfo.CurrentCulture)} CHF", editor.AccountAmountDisplay);
        Assert.True(editor.SaveCommand.CanExecute(null));
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-1")]
    public async Task ABadRate_IsSaid_AndTheFormCannotBeSaved(string text)
    {
        var editor = await new Setup().Ready();
        editor.SelectedCurrency = editor.AvailableCurrencies.Single(c => c.Code == "EUR");

        editor.ExchangeRateText = text;

        Assert.Equal(0m, editor.ExchangeRate);
        Assert.Equal("Enter a valid exchange rate.", editor.ExchangeRateError);
        Assert.Null(editor.ExchangeRateHint);
        Assert.Null(editor.AccountAmountDisplay);
        Assert.False(editor.SaveCommand.CanExecute(null));
    }

    [Fact]
    public async Task TheRateOfTheCurrencyOfTheAccount_IsNotAsked_AndANonsenseTextInItDoesNotMatter()
    {
        var editor = await new Setup().Ready();
        editor.ExchangeRateText = "abc";

        Assert.False(editor.IsForeign);
        Assert.Equal(1m, editor.ExchangeRate);
        Assert.Null(editor.ExchangeRateError);
        Assert.True(editor.SaveCommand.CanExecute(null));
    }

    [Fact]
    public async Task ChoosingTheCurrencyOfTheAccountAgain_PutsTheRateBackToOne()
    {
        var editor = await new Setup().Ready();
        editor.SelectedCurrency = editor.AvailableCurrencies.Single(c => c.Code == "EUR");
        editor.ExchangeRateText = "0.94";

        editor.SelectedCurrency = editor.AvailableCurrencies.Single(c => c.Code == "CHF");

        Assert.Equal(1m, editor.ExchangeRate);
        Assert.Equal("1.0000", editor.ExchangeRateText);
    }

    [Fact]
    public async Task ChangingFromOneForeignCurrencyToAnother_KeepsTheTypedRate()
    {
        var editor = await new Setup().Ready();
        editor.SelectedCurrency = editor.AvailableCurrencies.Single(c => c.Code == "EUR");
        editor.ExchangeRateText = "0.94";

        editor.SelectedCurrency = editor.AvailableCurrencies.Single(c => c.Code == "PLN");

        Assert.Equal(0.94m, editor.ExchangeRate);
    }

    [Fact]
    public async Task AnAmountInAnotherCurrency_IsSavedWithItsRate_AndTheAccountGetsTheConvertedAmount()
    {
        var setup  = new Setup();
        var editor = await setup.Ready("100");
        editor.SelectedCurrency = editor.AvailableCurrencies.Single(c => c.Code == "EUR");
        editor.ExchangeRateText = "0,9412";

        await editor.SaveCommand.ExecuteAsync(null);

        var saved = Assert.Single(setup.Transactions.Added);
        Assert.Equal(100m, saved.Amount);
        Assert.Equal("EUR", saved.Currency.Code);
        Assert.Equal("Euro", saved.Currency.Name);
        Assert.Equal(0.9412m, saved.ExchangeRate);
        Assert.Equal(94.12m, saved.ConvertedAmount);
        Assert.Equal("CHF", saved.AccountCurrencyCode);
    }

    [Fact]
    public async Task AnAmountInTheCurrencyOfTheAccount_HasTheRateOne()
    {
        var setup  = new Setup();
        var editor = await setup.Ready("12");

        await editor.SaveCommand.ExecuteAsync(null);

        var saved = Assert.Single(setup.Transactions.Added);
        Assert.Equal("CHF", saved.Currency.Code);
        Assert.Equal(1m, saved.ExchangeRate);
        Assert.Equal(12m, saved.ConvertedAmount);
    }

    [Fact]
    public async Task AnEditedAmountInAnotherCurrency_ShowsItsCurrencyAndRate_AndKeepsThemOnSave()
    {
        var setup  = new Setup();
        var edited = Expense() with { Amount = 50m, ConvertedAmount = 47m, Currency = Eur, ExchangeRate = 0.94m };
        var editor = await setup.Loaded(edited);

        Assert.Equal("EUR", editor.SelectedCurrency!.Code);
        Assert.True(editor.IsForeign);
        Assert.Equal("50.00", editor.AmountText);
        Assert.Equal(0.94m, editor.ExchangeRate);
        Assert.False(editor.SaveCommand.CanExecute(null));

        editor.Description = "changed";
        await editor.SaveCommand.ExecuteAsync(null);

        var saved = Assert.Single(setup.Transactions.Updated);
        Assert.Equal("EUR", saved.Currency.Code);
        Assert.Equal(0.94m, saved.ExchangeRate);
        Assert.Equal(47m, saved.ConvertedAmount);
    }

    [Fact]
    public async Task ChangingTheAmountOfAnEditedForeignTransaction_ConvertsItAgain()
    {
        var setup  = new Setup();
        var editor = await setup.Loaded(Expense() with { Amount = 50m, ConvertedAmount = 47m, Currency = Eur, ExchangeRate = 0.94m });

        editor.AmountText = "100";
        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Equal(94m, Assert.Single(setup.Transactions.Updated).ConvertedAmount);
    }

    [Theory]
    [InlineData("currency")]
    [InlineData("rate")]
    public async Task ChangingTheCurrencyOrTheRateOfAnEditedTransaction_AllowsTheSave(string change)
    {
        var editor = await new Setup().Loaded(Expense() with { Amount = 50m, ConvertedAmount = 47m, Currency = Eur, ExchangeRate = 0.94m });

        if (change == "currency")
            editor.SelectedCurrency = editor.AvailableCurrencies.Single(c => c.Code == "PLN");
        else
            editor.ExchangeRateText = "0.95";

        Assert.True(editor.SaveCommand.CanExecute(null));
    }

    [Fact]
    public async Task AnEditedTransactionInTheCurrencyOfTheAccount_ChangedToAnotherCurrency_ThenBack_CannotBeSavedAgain()
    {
        var editor = await new Setup().Loaded(Expense());

        editor.SelectedCurrency = editor.AvailableCurrencies.Single(c => c.Code == "EUR");
        Assert.True(editor.SaveCommand.CanExecute(null));

        editor.SelectedCurrency = editor.AvailableCurrencies.Single(c => c.Code == "CHF");
        Assert.False(editor.SaveCommand.CanExecute(null));
    }
}
