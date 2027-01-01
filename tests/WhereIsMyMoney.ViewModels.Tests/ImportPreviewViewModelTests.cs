using WhereIsMyMoney.Core.Import;
using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels.Tests;

public class ImportPreviewViewModelTests
{
    private static Transaction Tx(TransactionType type = TransactionType.Expense) => new() { Id = Guid.NewGuid(), Type = type };

    private static ImportPlan Plan(int income = 2, int expense = 3) => new()
    {
        Transactions = [.. Enumerable.Repeat(Tx(TransactionType.Income), income), .. Enumerable.Repeat(Tx(), expense)],
        IncomeCount  = income,
        ExpenseCount = expense,
        FirstDate    = new DateTime(2026, 3, 3, 9, 30, 0),
        LastDate     = new DateTime(2026, 3, 14, 9, 30, 0),
    };

    private sealed class Setup
    {
        public FakeImportAgent Agent { get; } = new();
        public int Closed   { get; private set; }
        public int Imported { get; private set; }

        public ImportPreviewViewModel Preview(ImportPlan plan, params string[] extraWarnings) => new(
            "Main", "CHF", plan, Agent, extraWarnings, () => Closed++, () =>
            {
                Imported++;
                return Task.CompletedTask;
            });
    }

    // ── What the file contains ──────────────────────────────────────────────────────────

    [Fact]
    public void TheSummary_SaysHowManyTransactionsAreImportedAndWhatKind()
    {
        var preview = new Setup().Preview(Plan(income: 2, expense: 3));

        Assert.Equal("Import Transactions", preview.Title);
        Assert.Equal("Main", preview.AccountName);
        Assert.Equal("CHF", preview.CurrencyCode);
        Assert.Equal("5 transactions to import: 2 income, 3 expenses", preview.SummaryText);
        Assert.Equal(5, preview.TransactionCount);
        Assert.True(preview.HasSummary);
    }

    [Fact]
    public void OneTransaction_IsSaidInTheSingular()
    {
        var preview = new Setup().Preview(Plan(income: 0, expense: 1));

        Assert.Equal("1 transaction to import: 0 income, 1 expense", preview.SummaryText);
    }

    [Fact]
    public void TheDatesOfTheFile_AreSaidAsARange_OrAsOneDate()
    {
        var setup = new Setup();

        Assert.Equal("03.03.2026 09:30 – 14.03.2026 09:30", setup.Preview(Plan()).DateRangeText);
        Assert.True(setup.Preview(Plan()).HasDateRange);
        Assert.Equal("03.03.2026 09:30", setup.Preview(Plan() with { LastDate = new DateTime(2026, 3, 3, 9, 30, 0) }).DateRangeText);
        Assert.Null(setup.Preview(new ImportPlan()).DateRangeText);
        Assert.False(setup.Preview(new ImportPlan()).HasDateRange);
    }

    [Fact]
    public void WhatTheImportWouldCreate_IsListedWithItsCounts()
    {
        var plan = Plan() with
        {
            NewCategoryPaths  = ["Food", "Food > Bakery"],
            NewCounterparties = [new Counterparty { Name = "Corner Bakery", Kind = CounterpartyKind.Payee }, new Counterparty { Name = "Employer", Kind = CounterpartyKind.Payer }],
            NewTags           = [new Tag { Name = "weekly" }],
        };

        var preview = new Setup().Preview(plan);

        Assert.Equal(["Food", "Food > Bakery"], preview.NewCategories);
        Assert.Equal(["Corner Bakery (payee)", "Employer (payer)"], preview.NewCounterparties);
        Assert.Equal(["weekly"], preview.NewTags);
        Assert.Equal("New categories (2)", preview.NewCategoriesHeader);
        Assert.Equal("New counterparties (2)", preview.NewCounterpartiesHeader);
        Assert.Equal("New tags (1)", preview.NewTagsHeader);
        Assert.True(preview.HasNewCategories);
        Assert.True(preview.HasNewCounterparties);
        Assert.True(preview.HasNewTags);
    }

    [Fact]
    public void WithNothingNewToCreate_TheListsAreEmpty()
    {
        var preview = new Setup().Preview(Plan());

        Assert.False(preview.HasNewCategories);
        Assert.False(preview.HasNewCounterparties);
        Assert.False(preview.HasNewTags);
    }

    // ── Warnings and problems ───────────────────────────────────────────────────────────

    [Fact]
    public void TheWarningsOfTheSameKind_AreSaidOnce_WithTheirRows()
    {
        var plan = Plan() with
        {
            Warnings =
            [
                new ImportIssue(3, "Timestamp", "The time zone is ignored: the date and the time are used as written."),
                new ImportIssue(5, "Timestamp", "The time zone is ignored: the date and the time are used as written."),
                new ImportIssue(2, "Foo", "The unknown property \"Foo\" is ignored."),
            ],
        };

        var preview = new Setup().Preview(plan);

        Assert.Equal(
            [
                "The time zone is ignored: the date and the time are used as written (rows 3, 5).",
                "The unknown property \"Foo\" is ignored (row 2).",
            ],
            preview.Warnings);
        Assert.True(preview.HasWarnings);
    }

    [Fact]
    public void ManyRowsOfAWarning_AreCutAfterEight()
    {
        var plan = Plan() with { Warnings = [.. Enumerable.Range(1, 12).Select(i => new ImportIssue(i, "Timestamp", "The time zone is ignored."))] };

        var preview = new Setup().Preview(plan);

        Assert.Equal(["The time zone is ignored (rows 1, 2, 3, 4, 5, 6, 7, 8 and 4 more)."], preview.Warnings);
    }

    [Fact]
    public void TheWarningsOfTheApp_FollowThoseOfThePlan()
    {
        var plan = Plan() with { Warnings = [new ImportIssue(1, "Foo", "The unknown property \"Foo\" is ignored.")] };

        var preview = new Setup().Preview(plan, "2 of the 5 transactions look already imported.");

        Assert.Equal(["The unknown property \"Foo\" is ignored (row 1).", "2 of the 5 transactions look already imported."], preview.Warnings);
    }

    [Fact]
    public void WithoutWarnings_ThereAreNone()
    {
        Assert.False(new Setup().Preview(Plan()).HasWarnings);
    }

    [Fact]
    public void TheProblems_AreSaidWithTheirRowAndField_AndNothingCanBeImportedUntilTheyAreFixed()
    {
        var plan = Plan() with
        {
            Errors = [new ImportIssue(3, "Total", "Total is required."), new ImportIssue(5, null, "The transaction must be a JSON object.")],
        };

        var preview = new Setup().Preview(plan);

        Assert.Equal(["Row 3 · Total: Total is required.", "Row 5: The transaction must be a JSON object."], preview.Errors);
        Assert.True(preview.HasProblems);
        Assert.Equal("2 problems found. Nothing can be imported until they are fixed.", preview.ErrorsHeader);
        Assert.False(preview.ImportCommand.CanExecute(null));
    }

    [Fact]
    public void OneProblem_IsSaidInTheSingular()
    {
        var plan = Plan() with { Errors = [new ImportIssue(1, "Total", "Total is required.")] };

        Assert.Equal("1 problem found. Nothing can be imported until it is fixed.", new Setup().Preview(plan).ErrorsHeader);
    }

    [Fact]
    public void AFileThatIsNotAList_HasNoSummary_AndCannotBeImported()
    {
        var preview = new Setup().Preview(new ImportPlan { FileError = "The JSON must contain an array of transactions." });

        Assert.True(preview.HasFileError);
        Assert.Equal("The JSON must contain an array of transactions.", preview.FileError);
        Assert.False(preview.HasSummary);
        Assert.False(preview.ImportCommand.CanExecute(null));
    }

    [Fact]
    public void WhenNoTransactionCanBeImported_TheSummarySaysSo_AndThereIsNothingToImport()
    {
        var preview = new Setup().Preview(new ImportPlan());

        Assert.Equal("No transaction can be imported.", preview.SummaryText);
        Assert.False(preview.ImportCommand.CanExecute(null));
    }

    // ── Doing the import ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Import_StoresThePlan_SaysTheResult_AndTellsWhoListens()
    {
        var setup   = new Setup();
        var plan    = Plan();
        var preview = setup.Preview(plan);
        Assert.True(preview.ImportCommand.CanExecute(null));
        Assert.True(preview.IsPreview);

        await preview.ImportCommand.ExecuteAsync(null);

        Assert.Same(plan, Assert.Single(setup.Agent.Imported));
        Assert.Equal("Imported 5 transactions.", preview.ResultText);
        Assert.True(preview.IsDone);
        Assert.False(preview.IsPreview);
        Assert.False(preview.IsImporting);
        Assert.Equal(1, setup.Imported);
        Assert.False(preview.ImportCommand.CanExecute(null));   // the same plan is not stored twice
    }

    [Fact]
    public async Task OneTransactionImported_IsSaidInTheSingular()
    {
        var preview = new Setup().Preview(Plan(income: 0, expense: 1));

        await preview.ImportCommand.ExecuteAsync(null);

        Assert.Equal("Imported 1 transaction.", preview.ResultText);
    }

    [Fact]
    public async Task WhenTheImportFails_ThePreviewSaysSo_NothingIsDone_AndItCanBeTriedAgain()
    {
        var setup   = new Setup { };
        var preview = setup.Preview(Plan());
        setup.Agent.ImportFails = true;

        await preview.ImportCommand.ExecuteAsync(null);

        Assert.Equal("Failed to import the transactions. Nothing was saved. Please try again.", preview.SaveError);
        Assert.True(preview.HasSaveError);
        Assert.False(preview.IsDone);
        Assert.Equal(0, setup.Imported);
        Assert.True(preview.ImportCommand.CanExecute(null));

        setup.Agent.ImportFails = false;
        await preview.ImportCommand.ExecuteAsync(null);

        Assert.Null(preview.SaveError);
        Assert.True(preview.IsDone);
    }

    [Fact]
    public async Task WhileTheImportRuns_ItCannotBeStartedAgain()
    {
        var setup   = new Setup();
        var preview = setup.Preview(Plan());
        setup.Agent.ImportGate = new TaskCompletionSource();

        var running = preview.ImportCommand.ExecuteAsync(null);

        Assert.True(preview.IsImporting);
        Assert.False(preview.ImportCommand.CanExecute(null));

        setup.Agent.ImportGate.SetResult();
        await running;

        Assert.Single(setup.Agent.Imported);
    }

    // ── Leaving ─────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Close_LeavesThePreview()
    {
        var setup   = new Setup();
        var preview = setup.Preview(Plan());

        preview.CloseCommand.Execute(null);

        Assert.Equal(1, setup.Closed);
    }

    [Fact]
    public async Task Back_IsLeftToTheShellBeforeTheImport_AndLeavesThePreviewAfterIt()
    {
        var setup   = new Setup();
        var preview = setup.Preview(Plan());

        Assert.False(preview.TryGoBack());
        Assert.Equal(0, setup.Closed);

        await preview.ImportCommand.ExecuteAsync(null);

        Assert.True(preview.TryGoBack());
        Assert.Equal(1, setup.Closed);
    }
}
