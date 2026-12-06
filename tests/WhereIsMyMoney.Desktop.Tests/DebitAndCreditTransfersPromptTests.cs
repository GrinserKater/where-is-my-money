using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;
using WhereIsMyMoney.Persistence.Tests;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>
/// The question that is asked when the selected accounts have transfers to accounts that are not selected: add them,
/// import without those transfers, or go back.
/// </summary>
public class DebitAndCreditTransfersPromptTests
{
    private const string PromptText =
        "The selected accounts have transfers to other accounts. If those accounts are not selected, these transfers will be omitted.";

    private static DebitAndCreditAccountRowViewModel Row(DebitAndCreditImportViewModel vm, string name) =>
        vm.Accounts.Single(a => a.Name == name);

    /// <summary>The fixture without its accounts; accounts A, B and C (EUR) with transfers between them are added by the test.</summary>
    private static (DebitAndCreditFixture Fixture, long A, long B, long C) Chain()
    {
        var f = new DebitAndCreditFixture(seed: false);
        var a = f.Dc.AddAccount("A", "EUR", uuid: "acc-a");
        var b = f.Dc.AddAccount("B", "EUR", uuid: "acc-b");
        var c = f.Dc.AddAccount("C", "EUR", uuid: "acc-c");
        return (f, a, b, c);
    }

    private static void Transfer(DebitAndCreditFixture f, string id, long from, long to, int day = 12)
    {
        var date = DebitAndCreditFixture.Day(day);
        f.Dc.Link(f.Dc.AddTransaction(from, 2, -5L, date, uuid: id), f.Dc.AddTransaction(to, 2, 5L, date, uuid: id + "r"));
    }

    private static void SelectOnly(DebitAndCreditImportViewModel vm, params string[] names)
    {
        foreach (var account in vm.Accounts) account.IsSelected = names.Contains(account.Name);
    }

    // ── When the question is asked ──────────────────────────────────────────────────────

    [Fact]
    public async Task WhenNoSelectedAccountHasTransfersToAnAccountThatIsNotSelected_ThereIsNoQuestion()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();

        await vm.ImportCommand.ExecuteAsync(null);

        Assert.Null(vm.Prompt);
        Assert.Equal(DebitAndCreditImportStage.Done, vm.Stage);
    }

    [Fact]
    public async Task WhenTheyHaveSome_TheImportAsksFirst_AndStoresNothing()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();
        Row(vm, "Cash").IsSelected = false;

        await vm.ImportCommand.ExecuteAsync(null);

        Assert.NotNull(vm.Prompt);
        Assert.True(vm.IsPromptOpen);
        Assert.Equal(DebitAndCreditImportStage.Choosing, vm.Stage);
        Assert.Equal(0, f.StoredTransactions());
    }

    [Fact]
    public async Task TheQuestion_SaysWhatHappensToTheTransfers_AndListsTheAccountsWithCheckboxesChecked()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();
        Row(vm, "Cash").IsSelected = false;

        await vm.ImportCommand.ExecuteAsync(null);

        var prompt = vm.Prompt!;
        Assert.Equal(PromptText, prompt.Text);
        var item = Assert.Single(prompt.Accounts);
        Assert.Equal(("Cash", "EUR", true, "1 transfer", true), (item.Name, item.CurrencyCode, item.IsHidden, item.TransfersText, item.IsChecked));
    }

    [Fact]
    public async Task TheQuestion_CountsTheTransfersOfAllTheSelectedAccountsToTheSameAccount()
    {
        var (f, a, b, c) = Chain();
        using var _ = f;
        Transfer(f, "t1", a, c);
        Transfer(f, "t2", b, c);
        var vm = await f.OpenAsync();
        SelectOnly(vm, "A", "B");

        await vm.ImportCommand.ExecuteAsync(null);

        var item = Assert.Single(vm.Prompt!.Accounts);
        Assert.Equal("C", item.Name);
        Assert.Equal("2 transfers", item.TransfersText);
    }

    [Fact]
    public async Task WhileTheQuestionIsOpen_TheImportCannotBeStartedAgain()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();
        Row(vm, "Cash").IsSelected = false;

        await vm.ImportCommand.ExecuteAsync(null);

        Assert.False(vm.CanImport);
        Assert.False(vm.ImportCommand.CanExecute(null));
    }

    // ── The three answers ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task Cancel_GoesBackToTheWindowUnchanged()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();
        Row(vm, "Cash").IsSelected = false;
        await vm.ImportCommand.ExecuteAsync(null);

        vm.Prompt!.CancelCommand.Execute(null);

        Assert.Null(vm.Prompt);
        Assert.False(vm.IsPromptOpen);
        Assert.False(Row(vm, "Cash").IsSelected);
        Assert.Equal(DebitAndCreditImportStage.Choosing, vm.Stage);
        Assert.Equal(0, f.StoredTransactions());
        Assert.True(vm.CanImport);
    }

    [Fact]
    public async Task Proceed_ImportsWithoutThoseTransfers_AndSaysHowManyWereLeftOut()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();
        Row(vm, "Cash").IsSelected = false;
        await vm.ImportCommand.ExecuteAsync(null);

        await vm.Prompt!.ProceedCommand.ExecuteAsync(null);

        Assert.Null(vm.Prompt);
        Assert.Equal(DebitAndCreditImportStage.Done, vm.Stage);
        Assert.Equal(2, f.StoredTransactions());   // the expense and the income of Main; the transfer is left out
        Assert.Contains("Transfers left out, the other account was not selected: 1", vm.ResultLines);
    }

    [Fact]
    public async Task Add_SelectsTheCheckedAccounts_AndGoesBackToTheWindow_WithoutImporting()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();
        Row(vm, "Cash").IsSelected = false;
        await vm.ImportCommand.ExecuteAsync(null);

        vm.Prompt!.AddSelectedCommand.Execute(null);

        Assert.Null(vm.Prompt);
        Assert.True(Row(vm, "Cash").IsSelected);
        Assert.Equal(DebitAndCreditImportStage.Choosing, vm.Stage);
        Assert.Equal(0, f.StoredTransactions());
        Assert.Equal("To import: 5 transactions", vm.ToImportText);   // the transfer is in the preview again
        Assert.False(Row(vm, "Main").HasNote);
    }

    [Fact]
    public async Task AfterAdding_TheImportDoesNotAskAgain()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();
        Row(vm, "Cash").IsSelected = false;
        await vm.ImportCommand.ExecuteAsync(null);
        vm.Prompt!.AddSelectedCommand.Execute(null);

        await vm.ImportCommand.ExecuteAsync(null);

        Assert.Null(vm.Prompt);
        Assert.Equal(DebitAndCreditImportStage.Done, vm.Stage);
        Assert.Equal(5, f.StoredTransactions());
    }

    // ── The check is repeated ───────────────────────────────────────────────────────────

    [Fact]
    public async Task AfterAdding_TheQuestionComesAgain_UntilTheListIsComplete()
    {
        var (f, a, b, c) = Chain();
        using var _ = f;
        Transfer(f, "ab", a, b);
        Transfer(f, "bc", b, c);
        var vm = await f.OpenAsync();
        SelectOnly(vm, "A");
        await vm.ImportCommand.ExecuteAsync(null);
        var first = vm.Prompt!;
        Assert.Equal(["B"], first.Accounts.Select(x => x.Name));

        first.AddSelectedCommand.Execute(null);   // B has a transfer to C, which is not selected

        var second = vm.Prompt;
        Assert.NotNull(second);
        Assert.NotSame(first, second);
        Assert.Equal(["C"], second.Accounts.Select(x => x.Name));
        Assert.True(Row(vm, "B").IsSelected);

        second.AddSelectedCommand.Execute(null);   // C has no transfer to an account that is not selected

        Assert.Null(vm.Prompt);
        Assert.All(vm.Accounts, x => Assert.True(x.IsSelected));
        Assert.Equal(DebitAndCreditImportStage.Choosing, vm.Stage);
        Assert.Equal(0, f.StoredTransactions());
    }

    [Fact]
    public async Task AccountsThatAreNotChecked_AreNotAdded_AndAreAskedAboutAgain()
    {
        var (f, a, b, c) = Chain();
        using var _ = f;
        Transfer(f, "ab", a, b);
        Transfer(f, "ac", a, c);
        var vm = await f.OpenAsync();
        SelectOnly(vm, "A");
        await vm.ImportCommand.ExecuteAsync(null);
        Assert.Equal(["B", "C"], vm.Prompt!.Accounts.Select(x => x.Name));
        vm.Prompt.Accounts.Single(x => x.Name == "B").IsChecked = false;

        vm.Prompt.AddSelectedCommand.Execute(null);

        Assert.True(Row(vm, "C").IsSelected);
        Assert.False(Row(vm, "B").IsSelected);
        Assert.Equal(["B"], vm.Prompt!.Accounts.Select(x => x.Name));   // still not selected, still has a transfer from A
        Assert.True(vm.Prompt.Accounts[0].IsChecked);
    }

    [Fact]
    public async Task AddingSeveralAccounts_PlansOnce_NotOncePerAccount()
    {
        var (f, a, b, c) = Chain();
        using var _ = f;
        Transfer(f, "ab", a, b);
        Transfer(f, "ac", a, c);
        var vm = await f.OpenAsync(f.Steerable);
        SelectOnly(vm, "A");
        await vm.ImportCommand.ExecuteAsync(null);
        var plans = f.Steerable.PlanCalls;

        vm.Prompt!.AddSelectedCommand.Execute(null);

        Assert.Equal(plans + 1, f.Steerable.PlanCalls);
        Assert.Null(vm.Prompt);
    }

    [Fact]
    public async Task WithNothingChecked_NothingCanBeAdded_ButTheImportCanProceed()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();
        Row(vm, "Cash").IsSelected = false;
        await vm.ImportCommand.ExecuteAsync(null);
        var prompt = vm.Prompt!;
        Assert.True(prompt.AddSelectedCommand.CanExecute(null));

        prompt.Accounts[0].IsChecked = false;

        Assert.False(prompt.AddSelectedCommand.CanExecute(null));
        Assert.True(prompt.ProceedCommand.CanExecute(null));
        Assert.True(prompt.CancelCommand.CanExecute(null));
    }

    [Fact]
    public async Task AddingAnAccount_ThatIsAlreadyImportedPartly_DoesNotAskAboutTransfersThatAreInWimm()
    {
        using var f = new DebitAndCreditFixture();
        var first = await f.OpenAsync();
        await first.ImportCommand.ExecuteAsync(null);   // everything is imported, the transfer too
        var vm = await f.OpenAsync();
        Row(vm, "Cash").IsSelected = false;

        await vm.ImportCommand.ExecuteAsync(null);

        Assert.Null(vm.Prompt);   // the transfer is in WIMM already: nothing would be omitted
    }

    // ── Closing ─────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Close_ClosesTheQuestionFirst_AndNotTheWholeWindow()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();
        Row(vm, "Cash").IsSelected = false;
        await vm.ImportCommand.ExecuteAsync(null);

        await vm.CloseCommand.ExecuteAsync(null);

        Assert.Null(vm.Prompt);
        Assert.Equal(0, f.Closed);

        await vm.CloseCommand.ExecuteAsync(null);
        Assert.Equal(1, f.Closed);
    }

    [Fact]
    public async Task Escape_InTheMainWindow_ClosesTheQuestionFirst()
    {
        using var f = new DebitAndCreditFixture();
        f.PlaceLiveDatabase();
        var main = f.Wimm.CreateMainViewModel(debitAndCredit: f.Agent);
        await main.ImportFromDebitAndCreditCommand.ExecuteAsync(null);
        var window = (DebitAndCreditImportViewModel)main.ActiveOverlay!;
        Row(window, "Cash").IsSelected = false;
        await window.ImportCommand.ExecuteAsync(null);

        main.CloseOverlayCommand.Execute(null);

        Assert.Null(window.Prompt);
        Assert.Same(window, main.ActiveOverlay);
    }

    // ── What the window shows ───────────────────────────────────────────────────────────

    private static DebitAndCreditImportView Show(DebitAndCreditImportViewModel vm)
    {
        var view   = new DebitAndCreditImportView { DataContext = vm };
        var window = new Window { Content = view, Width = 1100, Height = 950 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return view;
    }

    private static T Named<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static bool IsShown(Control root, string name) =>
        root.GetVisualDescendants().OfType<Control>().Any(c => c.Name == name && c.IsEffectivelyVisible);

    [Fact]
    public Task TheQuestion_IsNotThere_UntilItIsAsked() => UiTest.Run(async () =>
    {
        using var f = new DebitAndCreditFixture();
        var view = Show(await f.OpenAsync());

        Assert.False(IsShown(view, "PromptLayer"));
        Assert.True(Named<Control>(view, "ChoosingPanel").IsEffectivelyEnabled);
    });

    [Fact]
    public Task TheQuestion_ShowsTheTextTheAccountsAndTheThreeButtons_OverTheWindow() => UiTest.Run(async () =>
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();
        var view = Show(vm);
        Row(vm, "Cash").IsSelected = false;

        await vm.ImportCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();

        Assert.True(IsShown(view, "PromptLayer"));
        Assert.Equal(PromptText, Named<TextBlock>(view, "PromptText").Text);
        var list = Named<ItemsControl>(view, "PromptList");
        var box = Assert.Single(list.GetVisualDescendants().OfType<CheckBox>());
        Assert.True(box.IsChecked);
        var texts = list.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
        Assert.Contains("Cash", texts);
        Assert.Contains("EUR", texts);
        Assert.Contains("hidden", texts);
        Assert.Contains("1 transfer", texts);
        Assert.Equal("Add selected accounts", Named<Button>(view, "AddSelectedButton").Content);
        Assert.Equal("Proceed with the accounts selected", Named<Button>(view, "ProceedButton").Content);
        Assert.Equal("Cancel", Named<Button>(view, "PromptCancelButton").Content);
        Assert.False(Named<Control>(view, "ChoosingPanel").IsEffectivelyEnabled);   // nothing under the question can be touched
        Assert.False(Named<Button>(view, "ImportButton").IsEffectivelyEnabled);   // and the import is not started twice
    });

    [Fact]
    public Task TheButtonsOfTheQuestion_FollowTheCheckboxes_AndTheAnswersCloseIt() => UiTest.Run(async () =>
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();
        var view = Show(vm);
        Row(vm, "Cash").IsSelected = false;
        await vm.ImportCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(Named<Button>(view, "AddSelectedButton").IsEffectivelyEnabled);

        vm.Prompt!.Accounts[0].IsChecked = false;
        Dispatcher.UIThread.RunJobs();
        Assert.False(Named<Button>(view, "AddSelectedButton").IsEffectivelyEnabled);
        Assert.True(Named<Button>(view, "ProceedButton").IsEffectivelyEnabled);

        Named<Button>(view, "PromptCancelButton").Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.False(IsShown(view, "PromptLayer"));
        Assert.True(Named<Control>(view, "ChoosingPanel").IsEffectivelyEnabled);
        Assert.True(Named<Button>(view, "ImportButton").IsEffectivelyEnabled);
    });
}
