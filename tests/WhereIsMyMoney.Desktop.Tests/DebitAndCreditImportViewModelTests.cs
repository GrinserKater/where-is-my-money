using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Import.DebitAndCredit;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Importers.DebitAndCredit;
using WhereIsMyMoney.Persistence.Tests;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>
/// The agent of the import with what the tests of the window need to change: what the import does (it follows the real agent
/// unless the test says otherwise).
/// </summary>
internal sealed class SteerableDebitAndCreditAgent(IDebitAndCreditImportAgent real) : IDebitAndCreditImportAgent
{
    public Func<Task<Result<DebitAndCreditImportSummary>>>? OnImport { get; set; }

    /// <summary>How many times the window has asked for a preview.</summary>
    public int PlanCalls { get; private set; }

    public Task<Result<DebitAndCreditSource>> ReadAsync(string? path = null) => real.ReadAsync(path);

    public DebitAndCreditImportPlan Plan(DebitAndCreditSource source, DebitAndCreditImportRequest request)
    {
        PlanCalls++;
        return real.Plan(source, request);
    }

    public Task<Result<DebitAndCreditImportSummary>> ImportAsync(DebitAndCreditSource source, DebitAndCreditImportRequest request) =>
        OnImport is { } hook ? hook() : real.ImportAsync(source, request);
}

/// <summary>
/// WIMM (in memory, with "Main" and "Savings" in EUR) next to a synthetic database of Debit&amp;Credit:
/// "Main" (EUR, the same as in WIMM), "Cash" (EUR, hidden) and "Swiss" (CHF, which WIMM does not know).
/// Main has an expense (10 March), an income (12 March) and a transfer of 20 to Cash (14 March); Cash an expense (16 March);
/// Swiss an expense (11 March).
/// </summary>
internal sealed class DebitAndCreditFixture : IDisposable
{
    public static readonly TimeZoneInfo Zurich = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    public TestDatabase               Wimm     { get; } = new();
    public DebitAndCreditTestDatabase Dc       { get; } = new();
    public FakeFilePicker             Picker   { get; } = new();
    public FakeFileRevealer           Revealer { get; } = new();
    public string                     Root     { get; } = Directory.CreateTempSubdirectory("wimm-dc-ui-").FullName;
    public DebitAndCreditImportAgent  Agent    { get; }
    public SteerableDebitAndCreditAgent Steerable { get; }

    public int Closed   { get; private set; }
    public int Reloaded { get; private set; }

    public string Home      => Path.Combine(Root, "home");
    public string LogFolder => Path.Combine(Root, "logs");

    public DebitAndCreditFixture(bool seed = true)
    {
        Agent     = Wimm.CreateDebitAndCreditAgent(Home, LogFolder);
        Steerable = new SteerableDebitAndCreditAgent(Agent);
        if (seed) Seed();
    }

    public void Dispose()
    {
        Dc.Dispose();
        Wimm.Dispose();
        try { Directory.Delete(Root, recursive: true); } catch (IOException) { }
    }

    public static double Day(int day) => DebitAndCreditTestDatabase.Seconds(new DateTimeOffset(2026, 3, day, 10, 0, 0, TimeSpan.Zero));

    private void Seed()
    {
        var main  = Dc.AddAccount("Main", "EUR", uuid: "acc-main");
        var cash  = Dc.AddAccount("Cash", "EUR", hidden: true, uuid: "acc-cash");
        var swiss = Dc.AddAccount("Swiss", "CHF", uuid: "acc-swiss");
        Dc.AddTransaction(main, 0, -10L, Day(10), uuid: "e1");
        Dc.AddTransaction(main, 1, 50L, Day(12), uuid: "i1");
        var outLeg = Dc.AddTransaction(main, 2, -20L, Day(14), uuid: "out");
        var inLeg  = Dc.AddTransaction(cash, 2, 20L, Day(14), uuid: "in");
        Dc.Link(outLeg, inLeg);
        Dc.AddTransaction(cash, 0, -5L, Day(16), uuid: "c1");
        Dc.AddTransaction(swiss, 0, -3L, Day(11), uuid: "s1");
    }

    /// <summary>Puts the database where the application looks for the live one.</summary>
    public void PlaceLiveDatabase()
    {
        Dc.CloseWriter();
        var locator = new DebitAndCreditLocator(Home);
        Directory.CreateDirectory(Path.GetDirectoryName(locator.DatabasePath)!);
        File.Copy(Dc.Path, locator.DatabasePath);
    }

    public DebitAndCreditImportViewModel NewViewModel(IDebitAndCreditImportAgent? agent = null) =>
        new(agent ?? Agent, Picker, Revealer,
            onClose: () => Closed++,
            onImported: () => { Reloaded++; return Task.CompletedTask; },
            Zurich);

    public async Task<DebitAndCreditImportViewModel> OpenAsync(IDebitAndCreditImportAgent? agent = null)
    {
        var vm = NewViewModel(agent);
        await vm.LoadAsync(Dc.Path);
        Assert.Equal(DebitAndCreditImportStage.Choosing, vm.Stage);
        return vm;
    }

    public int StoredTransactions()
    {
        Wimm.Context.ChangeTracker.Clear();
        return Wimm.Context.Transactions.Count(t => t.ExternalSource != null);
    }
}

/// <summary>The window of the import from Debit&amp;Credit: its states, the accounts, the range, the preview, and the import.</summary>
public class DebitAndCreditImportViewModelTests
{
    private static DebitAndCreditAccountRowViewModel Row(DebitAndCreditImportViewModel vm, string name) =>
        vm.Accounts.Single(a => a.Name == name);

    // ── Reading ─────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheWindow_StartsByReading()
    {
        using var f = new DebitAndCreditFixture();

        var vm = f.NewViewModel();

        Assert.Equal(DebitAndCreditImportStage.Loading, vm.Stage);
        Assert.True(vm.IsLoading);
        Assert.False(vm.IsChoosing);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task AfterReading_TheAccountsAreListed_AllSelected_InTheOrderOfTheOriginal()
    {
        using var f = new DebitAndCreditFixture();

        var vm = await f.OpenAsync();

        Assert.Equal(f.Dc.Path, vm.SourcePath);
        Assert.Equal(["Main", "Cash", "Swiss"], vm.Accounts.Select(a => a.Name));
        Assert.All(vm.Accounts, a => Assert.True(a.IsSelected));
        Assert.Equal(["EUR", "EUR", "CHF"], vm.Accounts.Select(a => a.CurrencyCode));
        Assert.Equal([false, true, false], vm.Accounts.Select(a => a.IsHidden));
    }

    [Fact]
    public async Task Reading_PlansTwice_NotOnceForEveryValueItSets()
    {
        using var f = new DebitAndCreditFixture();
        var vm = f.NewViewModel(f.Steerable);

        await vm.LoadAsync(f.Dc.Path);

        Assert.Equal(2, f.Steerable.PlanCalls);   // the whole range and the accounts, then the preview
    }

    [Fact]
    public async Task EveryAccountWithTheSameNameAndCurrency_IsOffered_IgnoringTheCaseAndTheSpaces()
    {
        using var f = new DebitAndCreditFixture(seed: false);
        f.Dc.AddAccount("  Spare ", "EUR", uuid: "acc-spare");
        AddWimmAccount(f, "spare");
        AddWimmAccount(f, " SPARE");

        var vm = await f.OpenAsync();

        var choices = vm.Accounts.Single().Choices;
        Assert.Equal(3, choices.Count);
        var texts = choices.Select(c => c.Text).ToList();
        Assert.Contains("Create new account", texts);
        Assert.Contains("Use existing account \"spare\"", texts);
        Assert.Contains("Use existing account \" SPARE\"", texts);
    }

    [Fact]
    public async Task EveryAccount_ShowsHowManyTransactionsItHasInTheRange_AndHowManyAreImported()
    {
        using var f = new DebitAndCreditFixture();

        var vm = await f.OpenAsync();

        Assert.Equal("3 transactions in the range · 0 already imported", Row(vm, "Main").CountsText);
        Assert.Equal("2 transactions in the range · 0 already imported", Row(vm, "Cash").CountsText);
        Assert.Equal("1 transaction in the range · 0 already imported", Row(vm, "Swiss").CountsText);
    }

    [Fact]
    public async Task TheRange_IsTheWholeRangeOfTheDatabase_ByDefault()
    {
        using var f = new DebitAndCreditFixture();

        var vm = await f.OpenAsync();

        Assert.Equal(new DateTime(2026, 3, 10), vm.From);
        Assert.Equal(new DateTime(2026, 3, 16), vm.To);
        Assert.Null(vm.RangeError);
    }

    // ── What every account becomes ──────────────────────────────────────────────────────

    [Fact]
    public async Task AnAccountThatWimmHas_IsOfferedAsTheTarget_AndIsTheDefault()
    {
        using var f = new DebitAndCreditFixture();

        var vm = await f.OpenAsync();

        var main = Row(vm, "Main");
        Assert.True(main.HasChoices);
        Assert.Equal(["Create new account", "Use existing account \"Main\""], main.Choices.Select(c => c.Text));
        Assert.Equal("Use existing account \"Main\"", main.SelectedChoice.Text);
        Assert.Equal(f.Wimm.AccountId, main.SelectedChoice.Choice.ExistingAccountId);
    }

    [Fact]
    public async Task AnAccountThatWimmDoesNotHave_CanOnlyBeCreated()
    {
        using var f = new DebitAndCreditFixture();

        var vm = await f.OpenAsync();

        var cash = Row(vm, "Cash");
        Assert.False(cash.HasChoices);
        Assert.Equal("Create new account", cash.SelectedChoice.Text);
        Assert.True(cash.SelectedChoice.Choice.IsNew);
    }

    [Fact]
    public async Task TheUserCanChooseToCreateANewAccount_InsteadOfTheExistingOne()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();
        var main = Row(vm, "Main");

        main.SelectedChoice = main.Choices[0];
        await vm.ImportCommand.ExecuteAsync(null);

        f.Wimm.Context.ChangeTracker.Clear();
        Assert.Equal(["Cash", "Main"], f.Wimm.Context.Accounts.Where(a => a.ExternalSource != null).Select(a => a.Name).ToList().Order());   // a new "Main" too
        Assert.DoesNotContain(f.Wimm.Context.Transactions.AsNoTracking().Where(t => t.ExternalSource != null), t => t.AccountId == f.Wimm.AccountId);
    }

    private static void AddWimmAccount(DebitAndCreditFixture f, string name, string currency = "EUR", bool archived = false, string? externalId = null)
    {
        f.Wimm.Context.Add(new AccountEntity
        {
            Id = Guid.CreateVersion7(), Name = name, CurrencyCode = currency, IsArchived = archived, SortOrder = 5,
            ExternalSource = externalId is null ? null : ExternalSources.DebitAndCredit, ExternalId = externalId,
        });
        f.Wimm.Context.SaveChanges();
        f.Wimm.Context.ChangeTracker.Clear();
    }

    [Fact]
    public async Task AnAccountThatWasImportedBefore_IsOffered_AndIsTheDefault_WhateverItsNameIsNow()
    {
        using var f = new DebitAndCreditFixture();
        AddWimmAccount(f, "Renamed", externalId: "acc-cash");

        var vm = await f.OpenAsync();

        var cash = Row(vm, "Cash");
        Assert.Equal(["Create new account", "Use existing account \"Renamed\""], cash.Choices.Select(c => c.Text));
        Assert.Equal("Use existing account \"Renamed\"", cash.SelectedChoice.Text);
    }

    [Fact]
    public async Task AnAccountWithTheSameNameIgnoringTheCaseAndTheSpaces_IsOffered()
    {
        using var f = new DebitAndCreditFixture();
        AddWimmAccount(f, "  cASH ");

        var vm = await f.OpenAsync();

        Assert.Equal(["Create new account", "Use existing account \"  cASH \""], Row(vm, "Cash").Choices.Select(c => c.Text));
    }

    [Fact]
    public async Task AnArchivedAccount_AndAnAccountOfAnotherCurrency_AreNotOffered()
    {
        using var f = new DebitAndCreditFixture();
        AddWimmAccount(f, "Cash", archived: true);
        AddWimmAccount(f, "Swiss", "EUR");   // the Swiss account of Debit&Credit is in CHF

        var vm = await f.OpenAsync();

        Assert.False(Row(vm, "Cash").HasChoices);
        Assert.False(Row(vm, "Swiss").HasChoices);
    }

    [Fact]
    public async Task ChoosingAnotherTarget_ChangesThePreview()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();
        Assert.Equal("New: 1 account, 0 categories, 0 payees and payers, 0 tags", vm.CreatedText);

        var main = Row(vm, "Main");
        main.SelectedChoice = main.Choices[0];

        Assert.Equal("New: 2 accounts, 0 categories, 0 payees and payers, 0 tags", vm.CreatedText);
    }

    [Fact]
    public async Task AnAccountThatCannotBeImported_SaysWhy()
    {
        using var f = new DebitAndCreditFixture();

        var vm = await f.OpenAsync();

        var swiss = Row(vm, "Swiss");
        Assert.True(swiss.HasProblem);
        Assert.Equal("The currency CHF is not in the list of currencies of the application.", swiss.Problem);
        Assert.False(Row(vm, "Main").HasProblem);
    }

    // ── The note about transfers ────────────────────────────────────────────────────────

    [Fact]
    public async Task WhenAllTheAccountsAreSelected_ThereIsNoNoteAboutTransfers()
    {
        using var f = new DebitAndCreditFixture();

        var vm = await f.OpenAsync();

        Assert.All(vm.Accounts, a => Assert.False(a.HasNote));
    }

    [Fact]
    public async Task AnAccountWithTransfersToAnAccountThatIsNotSelected_SaysTheyWillBeOmitted()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();

        Row(vm, "Cash").IsSelected = false;

        var main = Row(vm, "Main");
        Assert.True(main.HasNote);
        Assert.Equal("Transfers to 1 account that is not selected: they will be omitted", main.Note);
        Assert.Equal("Cash (1)", main.NoteDetails);
        Assert.False(Row(vm, "Cash").HasNote);   // an account that is not selected has no note
    }

    [Fact]
    public async Task TheNote_IsGoneWhenTheAccountIsSelectedAgain()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();
        Row(vm, "Cash").IsSelected = false;

        Row(vm, "Cash").IsSelected = true;

        Assert.False(Row(vm, "Main").HasNote);
        Assert.Null(Row(vm, "Main").Note);
        Assert.Null(Row(vm, "Main").NoteDetails);
    }

    [Fact]
    public async Task TheNote_SaysHowManyAccountsInThePlural()
    {
        using var f = new DebitAndCreditFixture(seed: false);
        var a = f.Dc.AddAccount("A", "EUR", uuid: "a");
        var b = f.Dc.AddAccount("B", "EUR", uuid: "b");
        var c = f.Dc.AddAccount("C", "EUR", uuid: "c");
        var day = DebitAndCreditTestDatabase.Seconds(new DateTimeOffset(2026, 3, 10, 10, 0, 0, TimeSpan.Zero));
        f.Dc.Link(f.Dc.AddTransaction(a, 2, -1L, day, uuid: "t1"), f.Dc.AddTransaction(b, 2, 1L, day, uuid: "t1r"));
        f.Dc.Link(f.Dc.AddTransaction(a, 2, -1L, day, uuid: "t2"), f.Dc.AddTransaction(c, 2, 1L, day, uuid: "t2r"));
        f.Dc.Link(f.Dc.AddTransaction(a, 2, -1L, day, uuid: "t3"), f.Dc.AddTransaction(c, 2, 1L, day, uuid: "t3r"));
        var vm = await f.OpenAsync();

        Row(vm, "B").IsSelected = false;
        Row(vm, "C").IsSelected = false;

        Assert.Equal("Transfers to 2 accounts that are not selected: they will be omitted", Row(vm, "A").Note);
        Assert.Equal("B (1), C (2)", Row(vm, "A").NoteDetails);
    }

    // ── The preview ─────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ThePreview_SaysWhatWouldBeDone()
    {
        using var f = new DebitAndCreditFixture();

        var vm = await f.OpenAsync();

        Assert.Equal("To import: 5 transactions", vm.ToImportText);
        Assert.Equal("Already imported: 0", vm.AlreadyImportedText);
        Assert.True(vm.HasOmitted);
        Assert.Equal("Left out: 1", vm.OmittedHeader);
        Assert.Equal(["1 × The currency CHF is not in the list of currencies of the application."], vm.OmittedReasons);
        Assert.False(vm.HasErrorReasons);
        Assert.Equal("New: 1 account, 0 categories, 0 payees and payers, 0 tags", vm.CreatedText);
        Assert.True(vm.CanImport);
    }

    [Fact]
    public async Task ThePreview_IsRecalculated_WhenTheSelectionChanges()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();

        Row(vm, "Cash").IsSelected = false;

        Assert.Equal("To import: 2 transactions", vm.ToImportText);   // the transfer and the expense of Cash are gone
        Assert.Equal("Left out: 2", vm.OmittedHeader);
        Assert.Contains("1 × The other account was not selected.", vm.OmittedReasons);
        Assert.Equal("New: 0 accounts, 0 categories, 0 payees and payers, 0 tags", vm.CreatedText);
    }

    [Fact]
    public async Task ThePreview_AndTheCounts_AreRecalculated_WhenTheRangeChanges()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();

        vm.From = new DateTime(2026, 3, 12);

        Assert.Equal("2 transactions in the range · 0 already imported", Row(vm, "Main").CountsText);
        Assert.Equal("0 transactions in the range · 0 already imported", Row(vm, "Swiss").CountsText);
        Assert.Equal("To import: 4 transactions", vm.ToImportText);
    }

    [Fact]
    public async Task AnEmptyBoundOfTheRange_MeansNoLimit()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();
        vm.From = new DateTime(2026, 3, 15);

        vm.From = null;

        Assert.Equal("To import: 5 transactions", vm.ToImportText);
    }

    [Fact]
    public async Task ARangeThatEndsBeforeItStarts_IsAnError_AndStopsTheImport()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();

        vm.From = new DateTime(2026, 3, 16);
        vm.To   = new DateTime(2026, 3, 12);

        Assert.Equal("The first day is after the last day.", vm.RangeError);
        Assert.False(vm.CanImport);
    }

    [Fact]
    public async Task ARangeOfOneDay_IsFine()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();

        vm.From = new DateTime(2026, 3, 14);
        vm.To   = new DateTime(2026, 3, 14);

        Assert.Null(vm.RangeError);
        Assert.Equal("To import: 2 transactions", vm.ToImportText);   // the transfer
        Assert.True(vm.CanImport);
    }

    [Fact]
    public async Task ANewAccountAloneIsEnoughToImport_AndSoAreTransactionsAloneInAnExistingAccount()
    {
        using var f = new DebitAndCreditFixture(seed: false);
        f.Dc.AddAccount("Empty", "EUR", uuid: "acc-empty");
        f.Dc.AddAccount("Main", "EUR", uuid: "acc-main");
        f.Dc.AddTransaction(2, 0, -5L, DebitAndCreditFixture.Day(11), uuid: "m1");
        var vm = await f.OpenAsync();

        Row(vm, "Main").IsSelected = false;
        Assert.Equal("To import: 0 transactions", vm.ToImportText);
        Assert.True(vm.CanImport);   // only the new account "Empty"

        Row(vm, "Main").IsSelected = true;
        Row(vm, "Empty").IsSelected = false;
        Assert.Equal("New: 0 accounts, 0 categories, 0 payees and payers, 0 tags", vm.CreatedText);
        Assert.Equal("To import: 1 transaction", vm.ToImportText);
        Assert.True(vm.CanImport);   // only the transaction, into the account that exists
    }

    [Fact]
    public async Task ACategoryThatIsCreated_IsCountedInTheSingular()
    {
        using var f = new DebitAndCreditFixture(seed: false);
        var main = f.Dc.AddAccount("Main", "EUR", uuid: "acc-main");
        f.Dc.AddTransaction(main, 0, -5L, DebitAndCreditFixture.Day(11), category: f.Dc.AddCategory("Food"), uuid: "m1");

        var vm = await f.OpenAsync();

        Assert.Equal("New: 0 accounts, 1 category, 0 payees and payers, 0 tags", vm.CreatedText);
    }

    [Fact]
    public async Task WithNoAccountSelected_ThereIsNothingToImport()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();

        foreach (var account in vm.Accounts) account.IsSelected = false;

        Assert.Equal("To import: 0 transactions", vm.ToImportText);
        Assert.False(vm.CanImport);
    }

    [Fact]
    public async Task WhatIsWrong_IsShownInThePreview_ButDoesNotStopTheImport()
    {
        using var f = new DebitAndCreditFixture();
        var archived = f.Dc.AddCategory("Old category");
        f.Dc.AddTransaction(1, 0, -4L, DebitAndCreditFixture.Day(11), category: archived, uuid: "bad");
        f.Dc.AddTransaction(1, 0, -6L, DebitAndCreditFixture.Day(12), category: archived, uuid: "bad2");
        f.Wimm.Context.Add(new CategoryEntity { Id = Guid.CreateVersion7(), Name = "Old category", IsArchived = true });
        f.Wimm.Context.SaveChanges();
        f.Wimm.Context.ChangeTracker.Clear();

        var vm = await f.OpenAsync();

        Assert.True(vm.HasErrorReasons);
        Assert.Equal("Errors: 2", vm.ErrorsHeader);
        Assert.Equal("Left out: 1", vm.OmittedHeader);
        Assert.Single(vm.ErrorReasons);
        Assert.StartsWith("2 × ", vm.ErrorReasons[0]);
        Assert.Contains("archived", vm.ErrorReasons[0]);
        Assert.True(vm.CanImport);
    }

    // ── Importing ───────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Import_StoresWhatThePreviewShowed_AndShowsTheResult()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();

        await vm.ImportCommand.ExecuteAsync(null);

        Assert.Equal(DebitAndCreditImportStage.Done, vm.Stage);
        Assert.Equal(5, f.StoredTransactions());
        f.Wimm.Context.ChangeTracker.Clear();
        Assert.True(f.Wimm.Context.Accounts.Single(a => a.ExternalId == "acc-cash").IsHidden);
        Assert.Equal(
            ["Imported: 5 transactions", "Already imported: 0", "Left out: 1", "Errors: 0",
             "Created: 1 account, 0 categories, 0 payees and payers, 0 tags"],
            vm.ResultLines);
        Assert.False(vm.CanImport);   // there is nothing to choose any more
        Assert.False(vm.ImportCommand.CanExecute(null));
        Assert.True(vm.HasLog);   // the account that cannot be imported is in the log
        Assert.StartsWith(f.LogFolder, vm.Summary!.LogPath);
    }

    [Fact]
    public async Task TheResult_SaysHowManyTransfersWereLeftOutForAMissingAccount()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();
        Row(vm, "Cash").IsSelected = false;

        await vm.ImportCommand.ExecuteAsync(null);
        await vm.Prompt!.ProceedCommand.ExecuteAsync(null);   // the question about the transfers: go on without them

        Assert.Contains("Transfers left out, the other account was not selected: 1", vm.ResultLines);
    }

    [Fact]
    public async Task ASecondImport_ImportsNothing()
    {
        using var f = new DebitAndCreditFixture();
        var first = await f.OpenAsync();
        await first.ImportCommand.ExecuteAsync(null);

        var second = await f.OpenAsync();

        Assert.Equal("Already imported: 5", second.AlreadyImportedText);
        Assert.Equal("To import: 0 transactions", second.ToImportText);
        Assert.False(second.CanImport);
        Assert.Equal("3 transactions in the range · 3 already imported", Row(second, "Main").CountsText);
    }

    [Fact]
    public async Task WhenTheImportFails_NothingChanges_AndTheWindowGoesBackToTheChoice()
    {
        using var f = new DebitAndCreditFixture();
        f.Steerable.OnImport = () => Task.FromResult(Result<DebitAndCreditImportSummary>.Failure(new InvalidOperationException("boom")));
        var vm = await f.OpenAsync(f.Steerable);

        await vm.ImportCommand.ExecuteAsync(null);

        Assert.Equal(DebitAndCreditImportStage.Choosing, vm.Stage);
        Assert.Equal("Failed to import. Nothing was imported. Please try again.", vm.SaveError);
        Assert.True(vm.CanImport);
        Assert.Equal(0, f.StoredTransactions());
    }

    [Fact]
    public async Task WhileImporting_TheWindowCannotBeClosed()
    {
        using var f = new DebitAndCreditFixture();
        var gate = new TaskCompletionSource<Result<DebitAndCreditImportSummary>>();
        f.Steerable.OnImport = () => gate.Task;
        var vm = await f.OpenAsync(f.Steerable);

        var running = vm.ImportCommand.ExecuteAsync(null);
        Assert.Equal(DebitAndCreditImportStage.Importing, vm.Stage);
        await vm.CloseCommand.ExecuteAsync(null);

        Assert.Equal(0, f.Closed);
        gate.SetResult(Result<DebitAndCreditImportSummary>.Success(new DebitAndCreditImportSummary { Imported = 1 }));
        await running;
        Assert.Equal(DebitAndCreditImportStage.Done, vm.Stage);
    }

    [Fact]
    public async Task ClosingAfterAnImport_ReloadsTheApplication_ClosingWithoutOneDoesNot()
    {
        using var f = new DebitAndCreditFixture();
        var without = await f.OpenAsync();
        await without.CloseCommand.ExecuteAsync(null);
        Assert.Equal((1, 0), (f.Closed, f.Reloaded));

        var with = await f.OpenAsync();
        await with.ImportCommand.ExecuteAsync(null);
        await with.CloseCommand.ExecuteAsync(null);

        Assert.Equal((2, 1), (f.Closed, f.Reloaded));
    }

    [Fact]
    public async Task TheLog_CanBeShownInFinder_WhenThereIsOne()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();
        await vm.ImportCommand.ExecuteAsync(null);

        vm.ShowLogCommand.Execute(null);

        Assert.Equal([vm.Summary!.LogPath!], f.Revealer.Revealed);
    }

    [Fact]
    public async Task WithoutALog_ThereIsNothingToShow()
    {
        using var f = new DebitAndCreditFixture(seed: false);
        var main = f.Dc.AddAccount("Cash", "EUR", uuid: "acc-cash");
        f.Dc.AddTransaction(main, 0, -5L, DebitAndCreditFixture.Day(11), uuid: "c1");
        var vm = await f.OpenAsync();
        await vm.ImportCommand.ExecuteAsync(null);

        Assert.False(vm.HasLog);
        Assert.False(vm.ShowLogCommand.CanExecute(null));
        Assert.Null(vm.LogError);
    }

    [Fact]
    public async Task ALogThatCouldNotBeWritten_IsSaidInTheResult()
    {
        using var f = new DebitAndCreditFixture();
        File.WriteAllText(f.LogFolder, "a file where the folder should be");
        var vm = await f.OpenAsync();

        await vm.ImportCommand.ExecuteAsync(null);

        Assert.False(vm.HasLog);
        Assert.StartsWith("The log could not be written: ", vm.LogError);
        Assert.Equal(DebitAndCreditImportStage.Done, vm.Stage);
    }

    // ── When the database cannot be read ────────────────────────────────────────────────

    [Fact]
    public async Task WhenTheDatabaseIsNotThere_TheWindowSaysSo_AndOffersAnotherFile()
    {
        using var f = new DebitAndCreditFixture();
        var vm = f.NewViewModel();

        await vm.LoadAsync();

        Assert.Equal(DebitAndCreditImportStage.Failed, vm.Stage);
        Assert.Contains("not found", vm.FailureText);
        Assert.Contains("choose the file yourself", vm.FailureText);
        Assert.True(vm.ChooseAnotherFileCommand.CanExecute(null));
    }

    [Fact]
    public async Task AFileThatIsNotADatabase_IsDamaged_AndNothingIsChanged()
    {
        using var f = new DebitAndCreditFixture();
        var bad = Path.Combine(f.Root, "text.sqlite");
        File.WriteAllText(bad, new string('x', 500));
        var vm = f.NewViewModel();

        await vm.LoadAsync(bad);

        Assert.Equal(DebitAndCreditImportStage.Failed, vm.Stage);
        Assert.Contains("damaged", vm.FailureText);
        Assert.Contains("Nothing was changed.", vm.FailureText);
    }

    [Fact]
    public async Task ADatabaseOfAnUnknownFormat_SaysWhatIsMissing_AndNothingIsChanged()
    {
        using var f = new DebitAndCreditFixture();
        var empty = Path.Combine(f.Root, "empty.sqlite");
        File.WriteAllBytes(empty, []);
        var vm = f.NewViewModel();

        await vm.LoadAsync(empty);

        Assert.Equal(DebitAndCreditImportStage.Failed, vm.Stage);
        Assert.Contains("format that is not known", vm.FailureText);
        Assert.Contains("ZTRANSACTION", vm.FailureText);
        Assert.Contains("Nothing was changed.", vm.FailureText);
    }

    [Fact]
    public async Task ADatabaseThatCannotBeOpened_SuggestsTheSettingsOfTheSystem()
    {
        using var f = new DebitAndCreditFixture();
        var failing = new SteerableReadFailure(DebitAndCreditSourceError.Unreadable, "The Debit&Credit database could not be read: unable to open database file.");
        var vm = f.NewViewModel(failing);

        await vm.LoadAsync();

        Assert.Equal(DebitAndCreditImportStage.Failed, vm.Stage);
        Assert.Contains("unable to open database file", vm.FailureText);
        Assert.Contains("System Settings", vm.FailureText);
    }

    [Fact]
    public async Task AFailureThatIsNotOfTheDatabase_HasAGeneralMessage()
    {
        using var f = new DebitAndCreditFixture();
        var vm = f.NewViewModel(new SteerableReadFailure(null, "disk on fire"));

        await vm.LoadAsync();

        Assert.Equal(DebitAndCreditImportStage.Failed, vm.Stage);
        Assert.Equal("Failed to read the data. Please try again.", vm.FailureText);
    }

    [Fact]
    public async Task ChoosingAnotherFile_ReadsIt()
    {
        using var f = new DebitAndCreditFixture();
        var vm = f.NewViewModel();
        await vm.LoadAsync();
        Assert.Equal(DebitAndCreditImportStage.Failed, vm.Stage);
        f.Picker.DatabasePath = f.Dc.Path;

        await vm.ChooseAnotherFileCommand.ExecuteAsync(null);

        Assert.Equal(DebitAndCreditImportStage.Choosing, vm.Stage);
        Assert.Equal(f.Dc.Path, vm.SourcePath);
        Assert.Equal(1, f.Picker.DatabaseCalls);
    }

    [Fact]
    public async Task AnotherFile_CanBeChosenOnlyWhenTheWindowHasFailedOrIsChoosing()
    {
        using var f = new DebitAndCreditFixture();
        var vm = f.NewViewModel();
        Assert.False(vm.ChooseAnotherFileCommand.CanExecute(null));   // reading

        await vm.LoadAsync(f.Dc.Path);
        Assert.True(vm.ChooseAnotherFileCommand.CanExecute(null));    // choosing

        await vm.ImportCommand.ExecuteAsync(null);
        Assert.False(vm.ChooseAnotherFileCommand.CanExecute(null));   // done
    }

    [Fact]
    public async Task ChoosingNoFile_ChangesNothing()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();
        f.Picker.DatabasePath = null;

        await vm.ChooseAnotherFileCommand.ExecuteAsync(null);

        Assert.Equal(DebitAndCreditImportStage.Choosing, vm.Stage);
        Assert.Equal(f.Dc.Path, vm.SourcePath);
        Assert.All(vm.Accounts, a => Assert.True(a.IsSelected));
    }

    [Fact]
    public async Task ChoosingAnotherFile_WhileTheAccountsAreShown_StartsFromTheNewFile()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();
        Row(vm, "Cash").IsSelected = false;
        var other = new DebitAndCreditTestDatabase();
        try
        {
            other.AddAccount("Only", "EUR", uuid: "only");
            f.Picker.DatabasePath = other.Path;

            await vm.ChooseAnotherFileCommand.ExecuteAsync(null);

            Assert.Equal(["Only"], vm.Accounts.Select(a => a.Name));
            Assert.True(vm.Accounts[0].IsSelected);
        }
        finally { other.Dispose(); }
    }

    /// <summary>An agent whose reading fails: with a failure of the database of the given kind, or with another failure when the kind is null.</summary>
    private sealed class SteerableReadFailure(DebitAndCreditSourceError? kind, string message) : IDebitAndCreditImportAgent
    {
        public Task<Result<DebitAndCreditSource>> ReadAsync(string? path = null) => Task.FromResult(Result<DebitAndCreditSource>.Failure(
            kind is { } k ? new DebitAndCreditSourceException(k, message) : new InvalidOperationException(message)));

        public DebitAndCreditImportPlan Plan(DebitAndCreditSource source, DebitAndCreditImportRequest request) => throw new NotSupportedException();

        public Task<Result<DebitAndCreditImportSummary>> ImportAsync(DebitAndCreditSource source, DebitAndCreditImportRequest request) =>
            throw new NotSupportedException();
    }
}
