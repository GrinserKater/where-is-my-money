using WhereIsMyMoney.Core.Agents;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Core.Import;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.Services;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>The import from the account menu, from choosing the file to the transactions on the list.</summary>
public class ImportTransactionsFlowTests
{
    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };

    private static string Row(string timestamp = "2026-03-14 09:30", string total = "25", string extra = "") =>
        $$"""{"Type":"Expense","Timestamp":"{{timestamp}}","Total":{{total}},"TransactionCurrency":"EUR","AccountCurrency":"EUR"{{extra}}}""";

    private static PickedFile Picked(params string[] rows) =>
        new("transactions.json", "[" + string.Join(",", rows) + "]", null);

    private static async Task<(MainViewModel Vm, FakeFilePicker Picker, AccountRowViewModel Main, AccountRowViewModel Savings)> OpenAsync(
        TestDatabase db, ITransactionImportAgent? import = null)
    {
        var picker = new FakeFilePicker();
        var vm     = db.CreateMainViewModel(picker, import);
        await vm.LoadAsync();
        var rows = vm.Groups.SelectMany(g => g.Accounts).ToList();
        return (vm, picker, rows.Single(a => a.Id == db.AccountId), rows.Single(a => a.Id == db.SecondAccountId));
    }

    private static (int Transactions, int Categories, int Counterparties, int Tags) Counts(TestDatabase db)
    {
        db.Context.ChangeTracker.Clear();
        return (db.Context.Transactions.Count(), db.Context.Categories.Count(),
                db.Context.Counterparties.Count(), db.Context.Tags.Count());
    }

    private static ImportTransactionsViewModel PreviewOf(MainViewModel vm) =>
        Assert.IsType<ImportTransactionsViewModel>(vm.ActiveOverlay);

    private static ImportInputViewModel InputOf(MainViewModel vm) =>
        Assert.IsType<ImportInputViewModel>(vm.ActiveOverlay);

    /// <summary>The user opens the dialog of the import, loads the file that the picker gives and presses "Inspect".</summary>
    private static async Task InspectAsync(MainViewModel vm, FakeFilePicker picker, AccountRowViewModel row)
    {
        await vm.ImportTransactionsToAccountCommand.ExecuteAsync(row);
        var input = InputOf(vm);
        await input.FromFileCommand.ExecuteAsync(null);
        await input.InspectCommand.ExecuteAsync(null);
    }

    // ── The command of the menu ──────────────────────────────────────────────────────────

    /// <summary>Builds a row the way the sidebar does (with its commands), without loading the accounts from the database.</summary>
    private static AccountRowViewModel ToRow(MainViewModel vm, Account account) =>
        (AccountRowViewModel)typeof(MainViewModel)
            .GetMethod("ToRow", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(vm, [account, new Dictionary<Guid, decimal>()])!;

    private static Account AccountOf(string name, bool archived = false, bool hidden = false) => new()
    {
        Id = Guid.CreateVersion7(), Name = name, Currency = Eur, IsArchived = archived, IsHidden = hidden,
    };

    [Fact]
    public Task ActiveAndHiddenAccounts_HaveTheCommand_ArchivedOnesDoNot() => UiTest.Run(() =>
    {
        using var db = new TestDatabase();
        var vm = db.CreateMainViewModel();

        Assert.NotNull(ToRow(vm, AccountOf("Main")).ImportTransactionsCommand);
        Assert.NotNull(ToRow(vm, AccountOf("Savings", hidden: true)).ImportTransactionsCommand);
        Assert.Null(ToRow(vm, AccountOf("Old", archived: true)).ImportTransactionsCommand);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheCommand_IsDisabledWhileAnOverlayIsOpen() => UiTest.Run(() =>
    {
        using var db = new TestDatabase();
        var vm  = db.CreateMainViewModel();
        var row = ToRow(vm, AccountOf("Main"));
        Assert.True(vm.ImportTransactionsToAccountCommand.CanExecute(row));

        vm.ActiveOverlay = new TagManagementViewModel(db.Tags, () => { });

        Assert.False(vm.ImportTransactionsToAccountCommand.CanExecute(row));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheCommand_ReportsThatItsAvailabilityChanged_WhenAnOverlayOpensAndCloses() => UiTest.Run(() =>
    {
        using var db = new TestDatabase();
        var vm      = db.CreateMainViewModel();
        var changes = 0;
        vm.ImportTransactionsToAccountCommand.CanExecuteChanged += (_, _) => changes++;

        vm.ActiveOverlay = new TagManagementViewModel(db.Tags, () => { });
        Assert.Equal(1, changes);

        vm.ActiveOverlay = null;
        Assert.Equal(2, changes);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheCommandOfTheRow_OpensTheDialogOfTheImport() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (vm, picker, main, _) = await OpenAsync(db);

        main.ImportTransactionsCommand!.Execute(null);
        for (var i = 0; i < 100 && vm.ActiveOverlay is null; i++) await Task.Delay(20);

        Assert.IsType<ImportInputViewModel>(vm.ActiveOverlay);
        Assert.Equal(0, picker.Calls);
    });

    // ── The dialog ───────────────────────────────────────────────────────────────────────

    [Fact]
    public Task TheCommand_OpensTheDialog_WithNoFileAskedForAndNoAccountOpened() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (vm, picker, main, _) = await OpenAsync(db);

        await vm.ImportTransactionsToAccountCommand.ExecuteAsync(main);

        var input = InputOf(vm);
        Assert.Equal("", input.Text);
        Assert.False(input.InspectCommand.CanExecute(null));
        Assert.Equal(0, picker.Calls);
        Assert.Null(vm.SelectedAccount);
        Assert.Null(vm.CurrentPage);
        Assert.Null(vm.Error);
        Assert.Equal((0, 0, 0, 0), Counts(db));
    });

    [Fact]
    public Task OpeningTheDialog_ClearsTheErrorOfAnEarlierAction() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (vm, _, main, _) = await OpenAsync(db);
        vm.Error = "An earlier error.";

        await vm.ImportTransactionsToAccountCommand.ExecuteAsync(main);

        Assert.Null(vm.Error);
    });

    [Fact]
    public Task CancellingTheDialog_ChangesNothing() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (vm, _, main, _) = await OpenAsync(db);
        await vm.ImportTransactionsToAccountCommand.ExecuteAsync(main);
        InputOf(vm).Text = "[" + Row() + "]";

        InputOf(vm).CancelCommand.Execute(null);

        Assert.Null(vm.ActiveOverlay);
        Assert.Null(vm.SelectedAccount);
        Assert.Null(vm.CurrentPage);
        Assert.Equal((0, 0, 0, 0), Counts(db));
    });

    [Fact]
    public Task Escape_ClosesTheDialog_ChangingNothing() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (vm, _, main, _) = await OpenAsync(db);
        await vm.ImportTransactionsToAccountCommand.ExecuteAsync(main);

        vm.CloseOverlayCommand.Execute(null);

        Assert.Null(vm.ActiveOverlay);
        Assert.Null(vm.SelectedAccount);
        Assert.Equal((0, 0, 0, 0), Counts(db));
    });

    [Fact]
    public Task APastedText_IsInspectedLikeAFile_AndNoFileIsAskedFor() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (vm, picker, _, savings) = await OpenAsync(db);
        await vm.ImportTransactionsToAccountCommand.ExecuteAsync(savings);
        InputOf(vm).Text = "[" + Row() + "," + Row("2026-03-15 10:00") + "]";

        await InputOf(vm).InspectCommand.ExecuteAsync(null);

        Assert.Equal(0, picker.Calls);
        Assert.Same(savings, vm.SelectedAccount);
        var preview = PreviewOf(vm);
        Assert.Equal("Savings", preview.AccountName);
        Assert.Equal(2, preview.TransactionCount);
        Assert.Equal((0, 0, 0, 0), Counts(db));
    });

    [Fact]
    public Task TheAgent_GetsTheTextExactlyAsItWasPasted() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        string? got = null;
        var agent = new FakeImportAgent
        {
            OnPrepare = (_, json) => { got = json; return Result<ImportPlan>.Success(new ImportPlan { FileError = "x" }); },
        };
        var (vm, _, main, _) = await OpenAsync(db, agent);
        await vm.ImportTransactionsToAccountCommand.ExecuteAsync(main);
        InputOf(vm).Text = "  [ " + Row() + " ]\n\n";

        await InputOf(vm).InspectCommand.ExecuteAsync(null);

        Assert.Equal("  [ " + Row() + " ]\n\n", got);
    });

    [Fact]
    public Task APastedText_IsImportedLikeAFile() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (vm, _, main, _) = await OpenAsync(db);
        await vm.ImportTransactionsToAccountCommand.ExecuteAsync(main);
        InputOf(vm).Text = "[" + Row(extra: ",\"Category\":\"Fun > Games\"") + "]";
        await InputOf(vm).InspectCommand.ExecuteAsync(null);

        await PreviewOf(vm).ImportCommand.ExecuteAsync(null);

        Assert.Equal("Imported 1 transaction.", PreviewOf(vm).ResultText);
        Assert.Equal((1, 2, 0, 0), Counts(db));
        var page = Assert.IsType<TransactionListViewModel>(vm.CurrentPage);
        Assert.True(Assert.Single(page.Transactions).OriginalTransaction.IsImported);
    });

    [Fact]
    public Task TheTextOfAFile_CanBeEditedBeforeItIsInspected() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (vm, picker, main, _) = await OpenAsync(db);
        picker.File = Picked(Row(), Row("2026-03-15 10:00"));
        await vm.ImportTransactionsToAccountCommand.ExecuteAsync(main);
        await InputOf(vm).FromFileCommand.ExecuteAsync(null);

        InputOf(vm).Text = "[" + Row("2026-04-01 12:00") + "]";
        await InputOf(vm).InspectCommand.ExecuteAsync(null);

        Assert.Equal(1, PreviewOf(vm).TransactionCount);
    });

    [Fact]
    public Task WhileTheDataAreRead_TheDialogCanBeClosed_AndThenNoPreviewAppears() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var gate  = new TaskCompletionSource<Result<ImportPlan>>();
        var agent = new FakeImportAgent();
        var (vm, _, main, _) = await OpenAsync(db, agent);
        agent.OnPrepareAsync = (_, _) => gate.Task;
        await vm.ImportTransactionsToAccountCommand.ExecuteAsync(main);
        InputOf(vm).Text = "[" + Row() + "]";

        var inspecting = InputOf(vm).InspectCommand.ExecuteAsync(null);
        vm.CloseOverlayCommand.Execute(null);
        gate.SetResult(Result<ImportPlan>.Success(new ImportPlan()));
        await inspecting;

        Assert.Null(vm.ActiveOverlay);
    });

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("[]")]
    public Task ATextThatIsNotAListOfTransactions_IsShownInThePreview_AsAnErrorOfTheText(string text) => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (vm, picker, main, _) = await OpenAsync(db);
        picker.File = new PickedFile("file.json", text, null);

        await InspectAsync(vm, picker, main);

        var preview = PreviewOf(vm);
        Assert.True(preview.HasFileError);
        Assert.False(preview.ImportCommand.CanExecute(null));
        Assert.Equal((0, 0, 0, 0), Counts(db));
    });

    // ── The preview ──────────────────────────────────────────────────────────────────────

    [Fact]
    public Task ThePreview_OpensTheAccount_AndStoresNothing() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (vm, picker, main, savings) = await OpenAsync(db);
        await vm.SelectAccountCommand.ExecuteAsync(main);
        picker.File = Picked(
            Row(extra: ",\"Category\":\"Fun > Games\",\"Counterparty\":\"Arcade\",\"Tags\":[\"new\"]"),
            Row("2026-03-15 10:00"));

        await InspectAsync(vm, picker, savings);

        Assert.Same(savings, vm.SelectedAccount);
        var page = Assert.IsType<TransactionListViewModel>(vm.CurrentPage);
        Assert.Equal("Savings", page.AccountName);
        var preview = PreviewOf(vm);
        Assert.Equal("Savings", preview.AccountName);
        Assert.Equal("EUR", preview.CurrencyCode);
        Assert.Equal(2, preview.TransactionCount);
        Assert.Equal(["Fun", "Fun > Games"], preview.NewCategories);
        Assert.Equal(["Arcade (payee)"], preview.NewCounterparties);
        Assert.Equal(["new"], preview.NewTags);
        Assert.False(preview.HasProblems);
        Assert.True(preview.ImportCommand.CanExecute(null));
        Assert.Equal((0, 0, 0, 0), Counts(db));
    });

    [Fact]
    public Task AFileWithProblems_ShowsThemAll_AndCannotBeImported() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (vm, picker, main, _) = await OpenAsync(db);
        picker.File = Picked(Row(total: "0"), Row(), Row(extra: ",\"Color\":\"red\""));

        await InspectAsync(vm, picker, main);

        var preview = PreviewOf(vm);
        Assert.Equal(2, preview.Errors.Count);
        Assert.StartsWith("Row 1 · Total", preview.Errors[0]);
        Assert.StartsWith("Row 3 · Color", preview.Errors[1]);
        Assert.False(preview.ImportCommand.CanExecute(null));
        Assert.Equal((0, 0, 0, 0), Counts(db));
    });

    [Fact]
    public Task TheFile_IsCheckedAgainstTheAccountOfTheRow() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (vm, picker, main, _) = await OpenAsync(db);
        picker.File = new PickedFile("f.json", "[" + Row().Replace("\"AccountCurrency\":\"EUR\"", "\"AccountCurrency\":\"CHF\"") + "]", null);

        await InspectAsync(vm, picker, main);

        var error = Assert.Single(PreviewOf(vm).Errors);
        Assert.StartsWith("Row 1 · AccountCurrency", error);
    });

    [Fact]
    public Task CancellingThePreview_StoresNothing_AndLeavesTheAccountOpen() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (vm, picker, main, _) = await OpenAsync(db);
        picker.File = Picked(Row());
        await InspectAsync(vm, picker, main);

        PreviewOf(vm).CloseCommand.Execute(null);

        Assert.Null(vm.ActiveOverlay);
        Assert.Same(main, vm.SelectedAccount);
        Assert.Equal((0, 0, 0, 0), Counts(db));
    });

    [Fact]
    public Task Escape_ClosesThePreview_WithoutImporting() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (vm, picker, main, _) = await OpenAsync(db);
        picker.File = Picked(Row());
        await InspectAsync(vm, picker, main);

        vm.CloseOverlayCommand.Execute(null);

        Assert.Null(vm.ActiveOverlay);
        Assert.Equal((0, 0, 0, 0), Counts(db));
    });

    [Fact]
    public Task WhenTheDataCannotBeRead_TheMessageIsShownInTheDialog_AndTheDialogStaysOpen() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var agent = new FakeImportAgent
        {
            OnPrepare = (_, _) => Result<ImportPlan>.Failure(new InvalidOperationException("db")),
        };
        var (vm, picker, main, _) = await OpenAsync(db, agent);
        picker.File = Picked(Row());

        await InspectAsync(vm, picker, main);

        var input = InputOf(vm);
        Assert.Equal("Failed to read the data for the import. Please try again.", input.Message);
        Assert.Equal("[" + Row() + "]", input.Text);
        Assert.Null(vm.Error);
    });

    [Fact]
    public Task TheMessageOfAnEarlierTry_IsClearedByTheNextInspect() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var fail  = true;
        var agent = new FakeImportAgent
        {
            OnPrepare = (_, _) => fail ? Result<ImportPlan>.Failure(new InvalidOperationException("db"))
                                       : Result<ImportPlan>.Success(new ImportPlan { FileError = "x" }),
        };
        var (vm, picker, main, _) = await OpenAsync(db, agent);
        picker.File = Picked(Row());
        await InspectAsync(vm, picker, main);
        var input = InputOf(vm);
        Assert.NotNull(input.Message);

        fail = false;
        await input.InspectCommand.ExecuteAsync(null);

        Assert.Null(input.Message);
        Assert.IsType<ImportTransactionsViewModel>(vm.ActiveOverlay);
    });

    // ── The import ───────────────────────────────────────────────────────────────────────

    [Fact]
    public Task TheImport_StoresTheTransactions_AndTheyAppearOnTheList() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (vm, picker, main, _) = await OpenAsync(db);
        picker.File = Picked(
            Row(extra: ",\"Category\":\"Fun > Games\",\"Counterparty\":\"Arcade\",\"Tags\":[\"new\"],\"Description\":\"Tokens\""),
            Row("2026-03-15 10:00", "10").Replace("\"Expense\"", "\"Income\""));
        await InspectAsync(vm, picker, main);

        await PreviewOf(vm).ImportCommand.ExecuteAsync(null);

        var preview = PreviewOf(vm);
        Assert.True(preview.IsDone);
        Assert.Equal("Imported 2 transactions.", preview.ResultText);
        Assert.Equal((2, 2, 1, 1), Counts(db));

        var page = Assert.IsType<TransactionListViewModel>(vm.CurrentPage);
        Assert.Equal(2, page.Transactions.Count);
        Assert.All(page.Transactions, r =>
        {
            Assert.True(r.OriginalTransaction.IsImported);
            Assert.NotNull(r.OriginalTransaction.ImportedAt);
            Assert.Equal(db.AccountId, r.OriginalTransaction.AccountId);
        });
        Assert.Single(page.Transactions, r => r.Description == "Tokens");
    });

    [Fact]
    public Task TheImport_UpdatesTheBalanceOfTheAccount_AndTheTotals() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (vm, picker, main, savings) = await OpenAsync(db);
        picker.File = Picked(Row(total: "25.50"), Row("2026-03-15 10:00", "1000").Replace("\"Expense\"", "\"Income\""));
        await InspectAsync(vm, picker, main);

        await PreviewOf(vm).ImportCommand.ExecuteAsync(null);

        var page = Assert.IsType<TransactionListViewModel>(vm.CurrentPage);
        Assert.Equal(974.50m, page.Balance);
        Assert.Equal(974.50m, main.Balance);
        Assert.Equal(0m, savings.Balance);
        Assert.Equal([("EUR", 974.50m)], vm.CurrencyTotals.Select(t => (t.CurrencyCode, t.Amount)));
    });

    [Fact]
    public Task TheImport_GoesToTheAccountOfTheRow_EvenWhenAnotherAccountWasOpen() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (vm, picker, main, savings) = await OpenAsync(db);
        await vm.SelectAccountCommand.ExecuteAsync(main);
        picker.File = Picked(Row(total: "40"));
        await InspectAsync(vm, picker, savings);

        await PreviewOf(vm).ImportCommand.ExecuteAsync(null);

        db.Context.ChangeTracker.Clear();
        var stored = await db.Context.Transactions.SingleAsync();
        Assert.Equal(db.SecondAccountId, stored.AccountId);
        Assert.Equal(-40m, savings.Balance);
        Assert.Equal(0m, main.Balance);
        var page = Assert.IsType<TransactionListViewModel>(vm.CurrentPage);
        Assert.Equal("Savings", page.AccountName);
        Assert.Single(page.Transactions);
    });

    [Fact]
    public Task AfterTheImport_TheSearchAndTheFiltersStartOver() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await db.AddTransactionAsync();
        var (vm, picker, main, _) = await OpenAsync(db);
        await vm.SelectAccountCommand.ExecuteAsync(main);
        var before = Assert.IsType<TransactionListViewModel>(vm.CurrentPage);
        before.SearchText = "nothing like this";
        before.FilterIncome = true;
        before.IsFilterPanelOpen = true;
        picker.File = Picked(Row(), Row("2026-03-15 10:00"));
        await InspectAsync(vm, picker, main);
        var page = Assert.IsType<TransactionListViewModel>(vm.CurrentPage);
        Assert.Equal("nothing like this", page.SearchText);   // the search stays while the preview is open
        Assert.Empty(page.Transactions);

        await PreviewOf(vm).ImportCommand.ExecuteAsync(null);

        Assert.Equal(string.Empty, page.SearchText);
        Assert.False(page.FilterIncome);
        Assert.Equal(3, page.Transactions.Count);
    });

    [Fact]
    public Task AfterTheImport_TheOverlayStaysUntilTheUserClosesIt_AndThenTheListIsThere() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (vm, picker, main, _) = await OpenAsync(db);
        picker.File = Picked(Row());
        await InspectAsync(vm, picker, main);
        var preview = PreviewOf(vm);
        await preview.ImportCommand.ExecuteAsync(null);
        Assert.Same(preview, vm.ActiveOverlay);

        preview.CloseCommand.Execute(null);

        Assert.Null(vm.ActiveOverlay);
        Assert.Single(Assert.IsType<TransactionListViewModel>(vm.CurrentPage).Transactions);
    });

    [Fact]
    public Task WhenTheImportFails_NothingIsStored_AndThePreviewStays() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var agent = new FakeImportAgent
        {
            OnPrepare = (_, json) => Result<ImportPlan>.Success(TransactionImportPlanner.Plan(
                TransactionImportParser.Parse(json),
                new ImportContext { Account = new Account { Id = db.AccountId, Name = "Main", Currency = Eur }, Currencies = [Eur] })),
            OnImport = _ => Task.FromResult(Result<int>.Failure(new InvalidOperationException("db"))),
        };
        var (vm, picker, main, _) = await OpenAsync(db, agent);
        picker.File = Picked(Row());
        await InspectAsync(vm, picker, main);

        await PreviewOf(vm).ImportCommand.ExecuteAsync(null);

        var preview = PreviewOf(vm);
        Assert.False(preview.IsDone);
        Assert.NotNull(preview.SaveError);
        Assert.Empty(Assert.IsType<TransactionListViewModel>(vm.CurrentPage).Transactions);
        Assert.Equal((0, 0, 0, 0), Counts(db));
    });

    [Fact]
    public Task TheImportedTransactions_CanBeEditedAndDeleted_LikeAnyOther() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (vm, picker, main, _) = await OpenAsync(db);
        picker.File = Picked(Row());
        await InspectAsync(vm, picker, main);
        await PreviewOf(vm).ImportCommand.ExecuteAsync(null);
        PreviewOf(vm).CloseCommand.Execute(null);
        var page = Assert.IsType<TransactionListViewModel>(vm.CurrentPage);
        var row  = Assert.Single(page.Transactions);

        await page.RequestEditTransactionCommand.ExecuteAsync(row);

        var dialog = Assert.IsType<AddEditTransactionViewModel>(vm.ActiveOverlay);
        Assert.True(dialog.IsEditMode);
        Assert.Equal("25.00", dialog.AmountText);
    });

    [Fact]
    public Task TheImportedRow_IsMarked_AndStaysMarkedWithTheSameDateAfterAnEdit() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (vm, picker, main, _) = await OpenAsync(db);
        picker.File = Picked(Row());
        await InspectAsync(vm, picker, main);
        await PreviewOf(vm).ImportCommand.ExecuteAsync(null);
        PreviewOf(vm).CloseCommand.Execute(null);
        var page = Assert.IsType<TransactionListViewModel>(vm.CurrentPage);
        var row  = Assert.Single(page.Transactions);
        Assert.True(row.IsImported);
        var tooltip = row.ImportedTooltip;
        Assert.StartsWith("Imported on ", tooltip);

        await page.RequestEditTransactionCommand.ExecuteAsync(row);
        var dialog = Assert.IsType<AddEditTransactionViewModel>(vm.ActiveOverlay);
        dialog.Description = "changed after the import";
        await dialog.SaveCommand.ExecuteAsync(null);

        var edited = Assert.Single(page.Transactions);
        Assert.Equal("changed after the import", edited.Description);
        Assert.True(edited.IsEdited);
        Assert.True(edited.IsImported);
        Assert.Equal(tooltip, edited.ImportedTooltip);
    });

    [Fact]
    public Task EditingAnImportedForeignCurrencyTransaction_KeepsItsRate_AndTheBalanceOfTheAccount() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        db.Context.Currencies.Add(new CurrencyEntity { Code = "CHF", Name = "Franc", Symbol = "CHF" });
        db.Context.SaveChanges();
        var (vm, picker, main, _) = await OpenAsync(db);
        picker.File = Picked(
            """{"Type":"Expense","Timestamp":"2026-03-14 09:30","Total":40,"TransactionCurrency":"CHF","AccountCurrency":"EUR","Ratio":1.05}""");
        await InspectAsync(vm, picker, main);
        await PreviewOf(vm).ImportCommand.ExecuteAsync(null);
        PreviewOf(vm).CloseCommand.Execute(null);
        var page = Assert.IsType<TransactionListViewModel>(vm.CurrentPage);
        var row  = Assert.Single(page.Transactions);
        Assert.Equal(1.05m, row.OriginalTransaction.ExchangeRate);
        Assert.Equal(42m, row.OriginalTransaction.ConvertedAmount);
        Assert.Equal(-42m, main.Balance);

        await page.RequestEditTransactionCommand.ExecuteAsync(row);
        var dialog = Assert.IsType<AddEditTransactionViewModel>(vm.ActiveOverlay);
        Assert.Equal("CHF", dialog.SelectedCurrency!.Code);
        Assert.Equal(1.05m, dialog.ExchangeRate);
        dialog.Description = "changed after the import";
        await dialog.SaveCommand.ExecuteAsync(null);

        db.Context.ChangeTracker.Clear();
        var stored = Assert.Single(db.Context.Transactions);
        Assert.Equal("changed after the import", stored.Description);
        Assert.Equal(1.05m, stored.ExchangeRate);
        Assert.Equal(42m, stored.ConvertedAmount);
        Assert.True(stored.IsImported);
        Assert.Equal(-42m, main.Balance);
    });

    [Fact]
    public Task ImportingTwice_AddsTheTransactionsTwice_ThereIsNoCheckForDuplicates() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (vm, picker, main, _) = await OpenAsync(db);
        picker.File = Picked(Row());
        for (var i = 0; i < 2; i++)
        {
            await InspectAsync(vm, picker, main);
            await PreviewOf(vm).ImportCommand.ExecuteAsync(null);
            PreviewOf(vm).CloseCommand.Execute(null);
        }

        Assert.Equal((2, 0, 0, 0), Counts(db));
        Assert.Equal(-50m, main.Balance);
    });
}
