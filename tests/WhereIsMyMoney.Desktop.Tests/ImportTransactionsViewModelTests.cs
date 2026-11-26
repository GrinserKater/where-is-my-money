using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Import;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>The preview of an import: what it shows, when "Import" can be pressed, and what happens when it is.</summary>
public class ImportTransactionsViewModelTests
{
    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };

    private static string R(params (string Key, string? Json)[] set)
    {
        var fields = new Dictionary<string, string>
        {
            ["Type"] = "\"Expense\"", ["Timestamp"] = "\"2026-03-14 09:30\"", ["Total"] = "25",
            ["TransactionCurrency"] = "\"EUR\"", ["AccountCurrency"] = "\"EUR\"",
        };
        foreach (var (key, json) in set)
        {
            if (json is null) fields.Remove(key);
            else fields[key] = json;
        }
        return "{" + string.Join(",", fields.Select(f => $"\"{f.Key}\":{f.Value}")) + "}";
    }

    private static ImportPlan PlanOf(params string[] rows) => TransactionImportPlanner.Plan(
        TransactionImportParser.Parse("[" + string.Join(",", rows) + "]"),
        new ImportContext
        {
            Account    = new Account { Id = Guid.CreateVersion7(), Name = "Main", Currency = Eur },
            Currencies = [Eur],
            TimeZone   = TimeZoneInfo.Utc,
        });

    private static ImportTransactionsViewModel Vm(
        ImportPlan plan, ITransactionImportAgent? agent = null, Action? onClose = null, Func<Task>? onImported = null) =>
        new("transactions.json", "Main", "EUR", plan, agent ?? new FakeImportAgent(), onClose ?? (() => { }),
            onImported ?? (() => Task.CompletedTask));

    // ── What the preview says ────────────────────────────────────────────────────────────

    [Fact]
    public void TheFileAndTheAccount_AreShown()
    {
        var vm = Vm(PlanOf(R()));

        Assert.Equal("Import Transactions", vm.Title);
        Assert.Equal("transactions.json", vm.FileName);
        Assert.Equal("Main", vm.AccountName);
        Assert.Equal("EUR", vm.CurrencyCode);
    }

    [Theory]
    [InlineData(1, 0, "1 transaction to import: 0 income, 1 expense")]
    [InlineData(0, 1, "1 transaction to import: 1 income, 0 expenses")]
    [InlineData(2, 3, "5 transactions to import: 3 income, 2 expenses")]
    public void TheSummary_CountsTheTransactions_ByType(int expenses, int incomes, string expected)
    {
        var rows = Enumerable.Repeat(R(), expenses)
            .Concat(Enumerable.Repeat(R(("Type", "\"Income\"")), incomes))
            .ToArray();

        var vm = Vm(PlanOf(rows));

        Assert.Equal(expenses + incomes, vm.TransactionCount);
        Assert.Equal(expected, vm.SummaryText);
        Assert.True(vm.HasSummary);
    }

    [Fact]
    public void TheDateRange_RunsFromTheFirstToTheLastTransaction()
    {
        var vm = Vm(PlanOf(
            R(("Timestamp", "\"2026-03-14 09:30\"")),
            R(("Timestamp", "\"2026-05-20 23:59\"")),
            R(("Timestamp", "\"2026-01-02 08:05\""))));

        Assert.True(vm.HasDateRange);
        Assert.Equal("02.01.2026 08:05 – 20.05.2026 23:59", vm.DateRangeText);
    }

    [Fact]
    public void TheDateRange_OfOneMoment_IsShownOnce()
    {
        var vm = Vm(PlanOf(R(), R()));

        Assert.Equal("14.03.2026 09:30", vm.DateRangeText);
    }

    [Fact]
    public void WithoutAnyCorrectTransaction_ThereIsNoDateRange_AndTheSummarySaysSo()
    {
        var vm = Vm(PlanOf(R(("Total", "0"))));

        Assert.False(vm.HasDateRange);
        Assert.Null(vm.DateRangeText);
        Assert.Equal("No transaction can be imported.", vm.SummaryText);
    }

    [Fact]
    public void WhatWouldBeCreated_IsListed()
    {
        var vm = Vm(PlanOf(
            R(("Category", "\"Travel > Hotels\""), ("Counterparty", "\"Hotel\""), ("Tags", "[\"trip\",\"work\"]")),
            R(("Type", "\"Income\""), ("Category", "\"Salary\""), ("Counterparty", "\"Employer\""))));

        Assert.Equal(["Travel", "Travel > Hotels", "Salary"], vm.NewCategories);
        Assert.Equal(["Hotel (payee)", "Employer (payer)"], vm.NewCounterparties);
        Assert.Equal(["trip", "work"], vm.NewTags);
        Assert.True(vm.HasNewCategories);
        Assert.True(vm.HasNewCounterparties);
        Assert.True(vm.HasNewTags);
        Assert.Equal("New categories (3)", vm.NewCategoriesHeader);
        Assert.Equal("New counterparties (2)", vm.NewCounterpartiesHeader);
        Assert.Equal("New tags (2)", vm.NewTagsHeader);
    }

    [Fact]
    public void WhenNothingIsCreated_NothingIsListed()
    {
        var vm = Vm(PlanOf(R()));

        Assert.Empty(vm.NewCategories);
        Assert.Empty(vm.NewCounterparties);
        Assert.Empty(vm.NewTags);
        Assert.False(vm.HasNewCategories);
        Assert.False(vm.HasNewCounterparties);
        Assert.False(vm.HasNewTags);
    }

    [Fact]
    public void TheWarnings_AreGroupedBySubject_WithTheRowsTheyConcern()
    {
        var vm = Vm(PlanOf(
            R(("Foo", "1")),
            R(("Foo", "1"), ("Timestamp", "\"2026-03-14T09:30:00Z\"")),
            R(("Bar", "1")),
            R(("Foo", "1"))));

        Assert.True(vm.HasWarnings);
        Assert.Equal(
        [
            "The unknown property \"Foo\" is ignored (rows 1, 2, 4).",
            "The time zone is ignored: the date and the time are used as written (row 2).",
            "The unknown property \"Bar\" is ignored (row 3).",
        ], vm.Warnings);
    }

    [Fact]
    public void ManyRowsInAWarning_AreCutShort()
    {
        var vm = Vm(PlanOf([.. Enumerable.Range(0, 11).Select(_ => R(("Foo", "1")))]));

        Assert.Equal(["The unknown property \"Foo\" is ignored (rows 1, 2, 3, 4, 5, 6, 7, 8 and 3 more)."], vm.Warnings);
    }

    [Fact]
    public void WithoutWarnings_NothingIsShown()
    {
        var vm = Vm(PlanOf(R()));

        Assert.False(vm.HasWarnings);
        Assert.Empty(vm.Warnings);
    }

    [Fact]
    public void TheErrors_AreListedWithTheRowAndTheField_InTheOrderOfTheFile()
    {
        var plan = TransactionImportPlanner.Plan(
            TransactionImportParser.Parse($"[{R(("Total", "0"))}, 42, {R()}, {R(("Type", "\"Expence\""))}]"),
            new ImportContext { Account = new Account { Id = Guid.NewGuid(), Name = "Main", Currency = Eur }, Currencies = [Eur] });

        var vm = Vm(plan);

        Assert.True(vm.HasProblems);
        Assert.Equal(
        [
            "Row 1 · Total: Total must be greater than 0 (it is rounded to 2 decimal places).",
            "Row 2: The transaction must be a JSON object.",
            "Row 4 · Type: Type must be \"Income\" or \"Expense\", not \"Expence\".",
        ], vm.Errors);
        Assert.Equal("3 problems found. Nothing can be imported until they are fixed.", vm.ErrorsHeader);
    }

    [Fact]
    public void OneError_IsNamedInTheSingular()
    {
        var vm = Vm(PlanOf(R(("Total", "0"))));

        Assert.Equal("1 problem found. Nothing can be imported until it is fixed.", vm.ErrorsHeader);
    }

    [Fact]
    public void EveryError_IsListed_NotOnlyTheFirst()
    {
        var vm = Vm(PlanOf([.. Enumerable.Range(0, 500).Select(_ => R(("Total", "0")))]));

        Assert.Equal(500, vm.Errors.Count);
        Assert.Equal("500 problems found. Nothing can be imported until they are fixed.", vm.ErrorsHeader);
    }

    [Fact]
    public void AFileThatCouldNotBeRead_IsShownAsSuch_WithoutASummary()
    {
        var vm = Vm(new ImportPlan { FileError = "The file is empty." });

        Assert.True(vm.HasFileError);
        Assert.Equal("The file is empty.", vm.FileError);
        Assert.False(vm.HasSummary);
        Assert.False(vm.HasProblems);
        Assert.False(vm.ImportCommand.CanExecute(null));
    }

    // ── When "Import" can be pressed ─────────────────────────────────────────────────────

    [Fact]
    public void ACorrectFile_CanBeImported()
    {
        var vm = Vm(PlanOf(R()));

        Assert.True(vm.ImportCommand.CanExecute(null));
        Assert.True(vm.IsPreview);
        Assert.False(vm.IsDone);
    }

    [Fact]
    public void APlanWithNothingToImport_CannotBeImported_EvenWithoutProblems()
    {
        var vm = Vm(new ImportPlan());

        Assert.False(vm.HasProblems);
        Assert.False(vm.HasFileError);
        Assert.Equal(0, vm.TransactionCount);
        Assert.False(vm.ImportCommand.CanExecute(null));
    }

    [Fact]
    public void AFileWithProblems_CannotBeImported_EvenIfSomeRowsAreCorrect()
    {
        var vm = Vm(PlanOf(R(), R(("Total", "0"))));

        Assert.Equal(1, vm.TransactionCount);
        Assert.False(vm.ImportCommand.CanExecute(null));
    }

    [Fact]
    public async Task WhenImportIsNotPossible_NothingIsSent()
    {
        var agent = new FakeImportAgent();
        var vm    = Vm(PlanOf(R(("Total", "0"))), agent);

        await vm.ImportCommand.ExecuteAsync(null);

        Assert.Empty(agent.Imported);
        Assert.False(vm.IsDone);
    }

    // ── Doing it ─────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(1, "Imported 1 transaction.")]
    [InlineData(3, "Imported 3 transactions.")]
    public async Task Import_SendsThePlan_AndShowsTheResult(int count, string expected)
    {
        var plan  = PlanOf([.. Enumerable.Range(0, count).Select(_ => R())]);
        var agent = new FakeImportAgent();
        var vm    = Vm(plan, agent);

        await vm.ImportCommand.ExecuteAsync(null);

        Assert.Same(plan, Assert.Single(agent.Imported));
        Assert.True(vm.IsDone);
        Assert.False(vm.IsPreview);
        Assert.Equal(expected, vm.ResultText);
        Assert.Null(vm.SaveError);
        Assert.False(vm.IsImporting);
    }

    [Fact]
    public async Task TheResult_ReportsWhatTheAgentSays()
    {
        var agent = new FakeImportAgent { OnImport = _ => Task.FromResult(Result<int>.Success(7)) };
        var vm    = Vm(PlanOf(R()), agent);

        await vm.ImportCommand.ExecuteAsync(null);

        Assert.Equal("Imported 7 transactions.", vm.ResultText);
    }

    [Fact]
    public async Task AfterTheImport_TheDataIsReloaded_WhenTheResultIsAlreadyShown()
    {
        var calls = 0;
        var seenDone = false;
        ImportTransactionsViewModel? vm = null;
        vm = Vm(PlanOf(R()), onImported: () =>
        {
            calls++;
            seenDone = vm!.IsDone;
            return Task.CompletedTask;
        });

        await vm.ImportCommand.ExecuteAsync(null);

        Assert.Equal(1, calls);
        Assert.True(seenDone);
    }

    [Fact]
    public async Task AfterTheImport_ItCannotBeDoneAgain()
    {
        var agent = new FakeImportAgent();
        var vm    = Vm(PlanOf(R()), agent);
        await vm.ImportCommand.ExecuteAsync(null);

        Assert.False(vm.ImportCommand.CanExecute(null));
        await vm.ImportCommand.ExecuteAsync(null);

        Assert.Single(agent.Imported);
    }

    [Fact]
    public async Task WhenTheImportFails_NothingIsReloaded_AndItCanBeTriedAgain()
    {
        var fail   = true;
        var agent  = new FakeImportAgent
        {
            OnImport = plan => Task.FromResult(fail
                ? Result<int>.Failure(new InvalidOperationException("db"))
                : Result<int>.Success(plan.Transactions.Count)),
        };
        var reloads = 0;
        var vm      = Vm(PlanOf(R(), R()), agent, onImported: () => { reloads++; return Task.CompletedTask; });

        await vm.ImportCommand.ExecuteAsync(null);

        Assert.False(vm.IsDone);
        Assert.True(vm.IsPreview);
        Assert.Equal("Failed to import the transactions. Nothing was saved. Please try again.", vm.SaveError);
        Assert.Equal(0, reloads);
        Assert.False(vm.IsImporting);
        Assert.True(vm.ImportCommand.CanExecute(null));

        fail = false;
        await vm.ImportCommand.ExecuteAsync(null);

        Assert.True(vm.IsDone);
        Assert.Null(vm.SaveError);
        Assert.Equal("Imported 2 transactions.", vm.ResultText);
        Assert.Equal(1, reloads);
    }

    [Fact]
    public async Task WhileTheImportRuns_ItCannotBeStartedAgain()
    {
        var gate  = new TaskCompletionSource<Result<int>>();
        var agent = new FakeImportAgent { OnImport = _ => gate.Task };
        var vm    = Vm(PlanOf(R()), agent);

        var running = vm.ImportCommand.ExecuteAsync(null);

        Assert.True(vm.IsImporting);
        Assert.False(vm.ImportCommand.CanExecute(null));
        vm.ImportCommand.Execute(null);
        Assert.Single(agent.Imported);

        gate.SetResult(Result<int>.Success(1));
        await running;

        Assert.False(vm.IsImporting);
        Assert.True(vm.IsDone);
    }

    [Fact]
    public async Task AnErrorFromAPreviousTry_IsClearedWhenTryingAgain()
    {
        var fail  = true;
        var agent = new FakeImportAgent
        {
            OnImport = plan => Task.FromResult(fail
                ? Result<int>.Failure(new InvalidOperationException("db"))
                : Result<int>.Success(1)),
        };
        var vm = Vm(PlanOf(R()), agent);
        await vm.ImportCommand.ExecuteAsync(null);
        Assert.NotNull(vm.SaveError);

        fail = false;
        await vm.ImportCommand.ExecuteAsync(null);

        Assert.Null(vm.SaveError);
    }

    // ── Closing ──────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Closing_ClosesTheOverlay_WithoutImporting()
    {
        var closed = 0;
        var agent  = new FakeImportAgent();
        var vm     = Vm(PlanOf(R()), agent, onClose: () => closed++);

        vm.CloseCommand.Execute(null);

        Assert.Equal(1, closed);
        Assert.Empty(agent.Imported);
    }

    [Fact]
    public async Task Closing_AfterTheImport_ClosesTheOverlay()
    {
        var closed = 0;
        var vm     = Vm(PlanOf(R()), onClose: () => closed++);
        await vm.ImportCommand.ExecuteAsync(null);

        vm.CloseCommand.Execute(null);

        Assert.Equal(1, closed);
    }
}
