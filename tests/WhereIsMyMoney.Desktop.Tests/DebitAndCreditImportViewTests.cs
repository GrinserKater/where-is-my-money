using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>What the window of the import from Debit&amp;Credit shows in each of its states.</summary>
public class DebitAndCreditImportViewTests
{
    private static DebitAndCreditImportView Show(DebitAndCreditImportViewModel vm)
    {
        var view   = new DebitAndCreditImportView { DataContext = vm };
        var window = new Window { Content = view, Width = 1100, Height = 900 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return view;
    }

    private static T Named<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static bool IsShown(Control root, string name) =>
        root.GetVisualDescendants().OfType<Control>().Any(c => c.Name == name && c.IsEffectivelyVisible);

    private static List<string?> Texts(Control root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();

    [Fact]
    public Task TheViewLocator_FindsTheView() => UiTest.Run(() =>
    {
        using var f = new DebitAndCreditFixture();

        Assert.IsType<DebitAndCreditImportView>(new ViewLocator().Build(f.NewViewModel()));
        return Task.CompletedTask;
    });

    [Fact]
    public Task WhileReading_TheWindowSaysSo() => UiTest.Run(() =>
    {
        using var f = new DebitAndCreditFixture();

        var view = Show(f.NewViewModel());

        Assert.True(IsShown(view, "LoadingText"));
        Assert.False(IsShown(view, "AccountList"));
        Assert.False(IsShown(view, "ImportButton"));
        Assert.True(IsShown(view, "CancelButton"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheButtons_WorkWhenTheWindowWasShownWhileItWasStillReading() => UiTest.Run(async () =>
    {
        using var f = new DebitAndCreditFixture();
        var vm = f.NewViewModel();
        var view = Show(vm);   // as the application does: the window opens, then the database is read

        await vm.LoadAsync(f.Dc.Path);
        Dispatcher.UIThread.RunJobs();

        Assert.True(Named<Button>(view, "ImportButton").IsEffectivelyEnabled);
        Assert.True(Named<Button>(view, "ChooseButton").IsEffectivelyEnabled);
    });

    [Fact]
    public Task TheButtonToAnotherFile_WorksWhenTheReadingFailedInAWindowThatWasShownAlready() => UiTest.Run(async () =>
    {
        using var f = new DebitAndCreditFixture();
        var vm = f.NewViewModel();
        var view = Show(vm);

        await vm.LoadAsync();   // there is no live database
        Dispatcher.UIThread.RunJobs();

        Assert.True(Named<Button>(view, "FailedChooseButton").IsEffectivelyEnabled);
    });

    [Fact]
    public Task WhenTheDatabaseCannotBeRead_TheWindowShowsTheReason_AndTheWayToAnotherFile() => UiTest.Run(async () =>
    {
        using var f = new DebitAndCreditFixture();
        var vm = f.NewViewModel();
        await vm.LoadAsync();

        var view = Show(vm);

        Assert.True(IsShown(view, "FailureBox"));
        Assert.Equal(vm.FailureText, Named<TextBlock>(view, "FailureText").Text);
        Assert.True(IsShown(view, "FailedChooseButton"));
        Assert.True(IsShown(view, "FailedCancelButton"));
        Assert.False(IsShown(view, "AccountList"));
        Assert.False(IsShown(view, "LoadingText"));
    });

    [Fact]
    public Task TheChoice_ListsTheAccounts_WithCheckboxesAndTheirNumbers() => UiTest.Run(async () =>
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();

        var view = Show(vm);

        var list = Named<ItemsControl>(view, "AccountList");
        var boxes = list.GetVisualDescendants().OfType<CheckBox>().ToList();
        Assert.Equal(3, boxes.Count);
        Assert.All(boxes, b => Assert.True(b.IsChecked));
        var texts = Texts(list);
        Assert.Contains("Main", texts);
        Assert.Contains("Cash", texts);
        Assert.Contains("Swiss", texts);
        Assert.Contains("3 transactions in the range · 0 already imported", texts);
        Assert.Single(texts, t => t == "hidden");   // only Cash is hidden in Debit&Credit
        Assert.Contains("The currency CHF is not in the list of currencies of the application.", texts);
        Assert.Single(list.GetVisualDescendants().OfType<ComboBox>(), c => c.IsEffectivelyVisible);   // only Main has an account to use
    });

    [Fact]
    public Task TheChoice_ShowsTheRangeThePreviewAndTheButtons() => UiTest.Run(async () =>
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();

        var view = Show(vm);

        Assert.Equal(new DateTime(2026, 3, 10), Named<CalendarDatePicker>(view, "FromPicker").SelectedDate);
        Assert.Equal(new DateTime(2026, 3, 16), Named<CalendarDatePicker>(view, "ToPicker").SelectedDate);
        Assert.Equal("To import: 5 transactions", Named<TextBlock>(view, "ToImportText").Text);
        Assert.Equal("Already imported: 0", Named<TextBlock>(view, "AlreadyImportedText").Text);
        Assert.Equal("Left out: 1", Named<TextBlock>(view, "OmittedHeaderText").Text);
        Assert.Equal("New: 1 account, 0 categories, 0 payees and payers, 0 tags", Named<TextBlock>(view, "CreatedText").Text);
        Assert.False(IsShown(view, "ErrorsHeaderText"));
        Assert.False(IsShown(view, "RangeErrorText"));
        Assert.True(Named<Button>(view, "ImportButton").IsEffectivelyEnabled);
        Assert.True(IsShown(view, "CancelButton"));
        Assert.True(IsShown(view, "ChooseButton"));
        Assert.Equal($"Source: {f.Dc.Path}", string.Concat(Named<TextBlock>(view, "SourceText").Inlines!.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text)));
    });

    [Fact]
    public Task AnAccountThatIsNotSelected_ChangesTheNotes_AndTheButtonFollowsWhatCanBeImported() => UiTest.Run(async () =>
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();
        var view = Show(vm);

        vm.Accounts.Single(a => a.Name == "Cash").IsSelected = false;
        Dispatcher.UIThread.RunJobs();

        Assert.Contains("Transfers to 1 account that is not selected: they will be omitted", Texts(view));
        Assert.Contains("Cash (1)", Texts(view));
        Assert.Equal("To import: 2 transactions", Named<TextBlock>(view, "ToImportText").Text);

        foreach (var account in vm.Accounts) account.IsSelected = false;
        Dispatcher.UIThread.RunJobs();
        Assert.False(Named<Button>(view, "ImportButton").IsEffectivelyEnabled);
    });

    [Fact]
    public Task ARangeThatIsWrong_ShowsTheMessage() => UiTest.Run(async () =>
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();
        var view = Show(vm);

        vm.From = new DateTime(2026, 3, 16);
        vm.To   = new DateTime(2026, 3, 12);
        Dispatcher.UIThread.RunJobs();

        Assert.True(IsShown(view, "RangeErrorText"));
        Assert.Equal("The first day is after the last day.", Named<TextBlock>(view, "RangeErrorText").Text);
        Assert.False(Named<Button>(view, "ImportButton").IsEffectivelyEnabled);
    });

    [Fact]
    public Task WhenTheImportFailed_ThePreviewStaysAndTheMessageIsShown() => UiTest.Run(async () =>
    {
        using var f = new DebitAndCreditFixture();
        f.Steerable.OnImport = () => Task.FromResult(WhereIsMyMoney.Shared.Results.Result<WhereIsMyMoney.Core.Import.DebitAndCredit.DebitAndCreditImportSummary>.Failure(new InvalidOperationException("x")));
        var vm = await f.OpenAsync(f.Steerable);
        var view = Show(vm);

        await vm.ImportCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();

        Assert.True(IsShown(view, "AccountList"));
        Assert.Equal("Failed to import. Nothing was imported. Please try again.", Named<TextBlock>(view, "SaveErrorText").Text);
    });

    [Fact]
    public Task WhileImporting_TheWindowSaysSo_AndHasNoButtons() => UiTest.Run(async () =>
    {
        using var f = new DebitAndCreditFixture();
        var gate = new TaskCompletionSource<WhereIsMyMoney.Shared.Results.Result<WhereIsMyMoney.Core.Import.DebitAndCredit.DebitAndCreditImportSummary>>();
        f.Steerable.OnImport = () => gate.Task;
        var vm = await f.OpenAsync(f.Steerable);
        var view = Show(vm);

        var running = vm.ImportCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();

        Assert.True(IsShown(view, "ImportingText"));
        Assert.False(IsShown(view, "ImportButton"));
        Assert.False(IsShown(view, "CancelButton"));
        Assert.False(IsShown(view, "AccountList"));

        gate.SetResult(WhereIsMyMoney.Shared.Results.Result<WhereIsMyMoney.Core.Import.DebitAndCredit.DebitAndCreditImportSummary>.Success(new()));
        await running;
    });

    [Fact]
    public Task AfterTheImport_TheResultAndTheLogAreShown() => UiTest.Run(async () =>
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();
        await vm.ImportCommand.ExecuteAsync(null);

        var view = Show(vm);

        Assert.True(IsShown(view, "ResultBox"));
        var lines = Named<ItemsControl>(view, "ResultList").GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text!).ToList();
        Assert.Equal(vm.ResultLines, lines);
        Assert.True(IsShown(view, "ShowLogButton"));
        Assert.True(IsShown(view, "DoneButton"));
        Assert.False(IsShown(view, "AccountList"));
        Assert.False(IsShown(view, "ImportButton"));
        Assert.False(IsShown(view, "LogErrorText"));
    });

    [Fact]
    public Task TheButtonOfTheLog_WorksWhenTheResultAppearsInAWindowThatWasShownAlready() => UiTest.Run(async () =>
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();
        var view = Show(vm);   // shown before the import

        await vm.ImportCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();

        var button = Named<Button>(view, "ShowLogButton");
        Assert.True(button.IsEffectivelyVisible);
        Assert.True(button.IsEffectivelyEnabled);
        button.Command!.Execute(null);
        Assert.Single(f.Revealer.Revealed);
    });

    [Fact]
    public Task AfterAnImportWithoutALog_ThereIsNoButtonForIt() => UiTest.Run(async () =>
    {
        using var f = new DebitAndCreditFixture(seed: false);
        f.Dc.AddTransaction(f.Dc.AddAccount("Cash", "EUR", uuid: "acc-cash"), 0, -5L, DebitAndCreditFixture.Day(11), uuid: "c1");
        var vm = await f.OpenAsync();
        await vm.ImportCommand.ExecuteAsync(null);

        var view = Show(vm);

        Assert.False(IsShown(view, "ShowLogButton"));
        Assert.True(IsShown(view, "DoneButton"));
    });

    [Fact]
    public Task ALogThatCouldNotBeWritten_IsExplained() => UiTest.Run(async () =>
    {
        using var f = new DebitAndCreditFixture();
        File.WriteAllText(f.LogFolder, "a file where the folder should be");
        var vm = await f.OpenAsync();
        await vm.ImportCommand.ExecuteAsync(null);

        var view = Show(vm);

        Assert.True(IsShown(view, "LogErrorText"));
        Assert.Equal(vm.LogError, Named<TextBlock>(view, "LogErrorText").Text);
        Assert.False(IsShown(view, "ShowLogButton"));
    });
}
