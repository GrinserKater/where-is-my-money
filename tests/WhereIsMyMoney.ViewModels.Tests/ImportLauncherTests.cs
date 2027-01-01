using WhereIsMyMoney.Core.Import;
using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels.Tests;

public class ImportLauncherTests
{
    internal sealed class FirstScreen : ViewModelBase
    {
    }

    private static readonly Account Main = new() { Id = Guid.NewGuid(), Name = "Main", Currency = new Currency { Code = "CHF" } };

    private static readonly DateTimeOffset Moment = new(2026, 3, 14, 9, 30, 0, TimeSpan.Zero);

    private static Transaction Tx(DateTimeOffset? at = null) => new()
    {
        Id = Guid.NewGuid(), AccountId = Main.Id, Type = TransactionType.Expense, Amount = 12.5m, Currency = new Currency { Code = "CHF" },
        TransactionDate = at ?? Moment,
    };

    private sealed class Wired
    {
        public FirstScreen           First        { get; } = new();
        public ShellViewModel        Shell        { get; }
        public FakeImportAgent       Import       { get; } = new();
        public PagedTransactionAgent Transactions { get; } = new();
        public FakeFilePicker        Picker       { get; } = new();
        public FakePromptStore       Prompts      { get; } = new();
        public List<string>          Copied       { get; } = [];
        public ImportLauncher        Launcher     { get; }
        public int Refreshed { get; private set; }

        public Wired()
        {
            Shell    = new ShellViewModel(First);
            Launcher = new ImportLauncher(Shell, Import, Transactions, Picker, Prompts, text =>
            {
                Copied.Add(text);
                return Task.FromResult(true);
            }, () =>
            {
                Refreshed++;
                return Task.CompletedTask;
            });
            Import.Plan = new ImportPlan { Transactions = [Tx(), Tx(Moment.AddDays(1))], ExpenseCount = 2 };
        }

        public ImportInputViewModel OpenInput()
        {
            Launcher.Open(new AccountListItem(Main));
            return Assert.IsType<ImportInputViewModel>(Shell.Current);
        }

        /// <summary>The screen of the text with a text in it, inspected: the preview is on top.</summary>
        public async Task<(ImportInputViewModel Input, ImportPreviewViewModel Preview)> Inspected(string text = "[ ]")
        {
            var input = OpenInput();
            input.Text = text;
            await input.InspectCommand.ExecuteAsync(null);
            return (input, Assert.IsType<ImportPreviewViewModel>(Shell.Current));
        }
    }

    // ── The text, and what it leads to ──────────────────────────────────────────────────

    [Fact]
    public void Open_ShowsTheScreenOfTheTextOverTheList_WithTheNameOfTheAccount()
    {
        var wired = new Wired();

        var input = wired.OpenInput();

        Assert.Equal("Main", input.AccountName);
        Assert.Equal(2, wired.Shell.Depth);
    }

    [Fact]
    public void Cancel_ReturnsToTheList()
    {
        var wired = new Wired();
        var input = wired.OpenInput();

        input.CancelCommand.Execute(null);

        Assert.Same(wired.First, wired.Shell.Current);
    }

    [Fact]
    public async Task Inspect_ShowsThePreviewOfThePlan_OverTheScreenOfTheText()
    {
        var wired = new Wired();

        var (input, preview) = await wired.Inspected("[ { } ]");

        Assert.Equal([(Main.Id, "[ { } ]")], wired.Import.Prepared);
        Assert.Null(input.Message);
        Assert.Equal(3, wired.Shell.Depth);
        Assert.Equal("2 transactions to import: 0 income, 2 expenses", preview.SummaryText);
        Assert.Equal("Main", preview.AccountName);
        Assert.Equal("CHF", preview.CurrencyCode);
    }

    [Fact]
    public async Task WhenTheDataCannotBeRead_TheScreenOfTheTextSaysSo_AndThereIsNoPreview()
    {
        var wired = new Wired();
        wired.Import.PrepareFails = true;
        var input = wired.OpenInput();
        input.Text = "[ ]";

        await input.InspectCommand.ExecuteAsync(null);

        Assert.Equal("Failed to read the data for the import. Please try again.", input.Message);
        Assert.Same(input, wired.Shell.Current);
    }

    [Fact]
    public async Task AFileThatIsNotAList_IsShownInThePreview_AsItsError()
    {
        var wired = new Wired();
        wired.Import.Plan = new ImportPlan { FileError = "The JSON must contain an array of transactions." };

        var (_, preview) = await wired.Inspected();

        Assert.True(preview.HasFileError);
        Assert.Equal("The JSON must contain an array of transactions.", preview.FileError);
    }

    [Fact]
    public async Task WhenTheUserLeavesTheScreenWhileTheTextIsInspected_NoPreviewIsShown()
    {
        var wired = new Wired();
        wired.Import.PrepareGate = new TaskCompletionSource();
        var input = wired.OpenInput();
        input.Text = "[ ]";
        var inspecting = input.InspectCommand.ExecuteAsync(null);

        input.CancelCommand.Execute(null);
        wired.Import.PrepareGate.SetResult();
        await inspecting;

        Assert.Same(wired.First, wired.Shell.Current);
        Assert.Null(input.Message);
    }

    [Fact]
    public async Task WhenTheUserLeavesTheScreenWhileTheTextIsInspected_AFailureIsNotShownOnTheScreenThatIsGone()
    {
        var wired = new Wired();
        wired.Import.PrepareFails = true;
        wired.Import.PrepareGate  = new TaskCompletionSource();
        var input = wired.OpenInput();
        input.Text = "[ ]";
        var inspecting = input.InspectCommand.ExecuteAsync(null);

        input.CancelCommand.Execute(null);
        wired.Import.PrepareGate.SetResult();
        await inspecting;

        Assert.Null(input.Message);
    }

    [Fact]
    public async Task WhenTheUserLeavesTheScreenWhileTheExistingTransactionsAreRead_NoPreviewIsShown()
    {
        var wired = new Wired();
        wired.Transactions.FetchAllGate = new TaskCompletionSource();
        var input = wired.OpenInput();
        input.Text = "[ ]";
        var inspecting = input.InspectCommand.ExecuteAsync(null);

        input.CancelCommand.Execute(null);
        wired.Transactions.FetchAllGate.SetResult();
        await inspecting;

        Assert.Same(wired.First, wired.Shell.Current);
    }

    // ── Already imported ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TransactionsThatTheAccountAlreadyHas_AreWarnedAbout_InThePreview()
    {
        var wired = new Wired();
        wired.Transactions.Transactions.Add(Tx());   // the same as the first of the two

        var (_, preview) = await wired.Inspected();

        Assert.Equal(["1 of the 2 transactions looks already imported (the same date and time, type, amount and currency)."], preview.Warnings);
        Assert.True(preview.ImportCommand.CanExecute(null));   // only a warning
    }

    [Fact]
    public async Task WithNothingInCommon_TheresNoWarning()
    {
        var wired = new Wired();
        wired.Transactions.Transactions.Add(Tx(Moment.AddDays(30)));

        var (_, preview) = await wired.Inspected();

        Assert.False(preview.HasWarnings);
    }

    [Fact]
    public async Task WhenTheExistingTransactionsCannotBeRead_ThePreviewSaysThatNothingWasChecked_AndStillAllowsTheImport()
    {
        var wired = new Wired();
        wired.Transactions.FailsToFetchAll = true;

        var (_, preview) = await wired.Inspected();

        Assert.Equal([ImportDuplicates.NotChecked], preview.Warnings);
        Assert.True(preview.ImportCommand.CanExecute(null));
    }

    [Fact]
    public async Task WhenThereIsNothingToImport_TheExistingTransactionsAreNotRead()
    {
        var wired = new Wired();
        wired.Import.Plan = new ImportPlan { FileError = "The text is empty." };
        wired.Transactions.FailsToFetchAll = true;

        var (_, preview) = await wired.Inspected();

        Assert.False(preview.HasWarnings);
    }

    // ── Doing the import, and leaving ───────────────────────────────────────────────────

    [Fact]
    public async Task Import_StoresThePlan_ReadsTheListAgainAtOnce_AndLeavesThePreviewAndTheTextTogetherOnOk()
    {
        var wired = new Wired();
        var (_, preview) = await wired.Inspected();

        await preview.ImportCommand.ExecuteAsync(null);

        Assert.Single(wired.Import.Imported);
        Assert.Equal(1, wired.Refreshed);
        Assert.Same(preview, wired.Shell.Current);   // the result is shown until OK
        Assert.Equal("Imported 2 transactions.", preview.ResultText);

        preview.CloseCommand.Execute(null);

        Assert.Same(wired.First, wired.Shell.Current);
        Assert.Equal(1, wired.Shell.Depth);
    }

    [Fact]
    public async Task BackAfterTheImport_LeavesTheTextToo_SoTheSameImportIsNotOfferedAgain()
    {
        var wired = new Wired();
        var (_, preview) = await wired.Inspected();
        await preview.ImportCommand.ExecuteAsync(null);

        Assert.True(wired.Shell.GoBack());

        Assert.Same(wired.First, wired.Shell.Current);
    }

    [Fact]
    public async Task BackBeforeTheImport_ReturnsToTheText_WithTheTextStillInIt()
    {
        var wired = new Wired();
        var (input, _) = await wired.Inspected("[ { } ]");

        Assert.True(wired.Shell.GoBack());

        Assert.Same(input, wired.Shell.Current);
        Assert.Equal("[ { } ]", input.Text);
        Assert.Equal(0, wired.Refreshed);
    }

    [Fact]
    public async Task ClosingThePreviewWithoutAnImport_ReturnsToTheText()
    {
        var wired = new Wired();
        var (input, preview) = await wired.Inspected();

        preview.CloseCommand.Execute(null);

        Assert.Same(input, wired.Shell.Current);
        Assert.Empty(wired.Import.Imported);
    }

    [Fact]
    public async Task AnImportThatFails_KeepsThePreviewAndDoesNotReadTheListAgain()
    {
        var wired = new Wired();
        var (_, preview) = await wired.Inspected();
        wired.Import.ImportFails = true;

        await preview.ImportCommand.ExecuteAsync(null);

        Assert.Same(preview, wired.Shell.Current);
        Assert.Equal(0, wired.Refreshed);
        Assert.True(preview.HasSaveError);
    }

    // ── The prompt ──────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ThePromptButton_ShowsThePromptScreen_WithTheKeptPrompt()
    {
        var wired = new Wired();
        wired.Prompts.Stored = "Przeczytaj paragon.";
        var input = wired.OpenInput();

        input.OpenPromptCommand.Execute(null);
        await Task.Yield();

        var prompt = Assert.IsType<ImportPromptViewModel>(wired.Shell.Current);
        Assert.True(prompt.IsLoaded);
        Assert.Equal("Przeczytaj paragon.", prompt.Text);
        Assert.Equal(3, wired.Shell.Depth);
    }

    [Fact]
    public async Task ThePromptScreen_CopiesThePrompt_KeepsWhatIsTyped_AndReturnsToTheText()
    {
        var wired = new Wired();
        var input = wired.OpenInput();
        input.OpenPromptCommand.Execute(null);
        await Task.Yield();
        var prompt = (ImportPromptViewModel)wired.Shell.Current;

        prompt.Text = "Nowy prompt";
        await prompt.CopyCommand.ExecuteAsync(null);
        await prompt.CloseCommand.ExecuteAsync(null);

        Assert.Equal(["Nowy prompt"], wired.Copied);
        Assert.Equal("Nowy prompt", wired.Prompts.Stored);
        Assert.Same(input, wired.Shell.Current);
    }
}
