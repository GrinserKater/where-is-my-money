using System.Reflection;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Import;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>What the user sees: the item of the account menu and the preview of the import.</summary>
public class ImportTransactionsViewTests
{
    private const string MenuHeader = "Import transactions from JSON…";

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

    private static ImportTransactionsView Show(ImportTransactionsViewModel vm)
    {
        var view = new ImportTransactionsView { DataContext = vm };
        new Window { Content = view, Width = 900, Height = 900 }.Show();
        Dispatcher.UIThread.RunJobs();
        return view;
    }

    private static ImportTransactionsViewModel Vm(ImportPlan plan, FakeImportAgent? agent = null) =>
        new("Main", "EUR", plan, agent ?? new FakeImportAgent(), () => { }, () => Task.CompletedTask);

    private static T Find<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static bool Visible(Control root, string name) => Find<Control>(root, name).IsEffectivelyVisible;

    private static string TextOf(TextBlock block) =>
        block.Inlines is { Count: > 0 } inlines
            ? string.Concat(inlines.OfType<Run>().Select(r => r.Text))
            : block.Text ?? string.Empty;

    private static IEnumerable<string> RealizedTexts(Control list) =>
        list.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? string.Empty);

    // ── The menu of the account ──────────────────────────────────────────────────────────

    private static AccountRowViewModel ToRow(MainViewModel vm, Account account) =>
        (AccountRowViewModel)typeof(MainViewModel)
            .GetMethod("ToRow", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(vm, [account, new Dictionary<Guid, decimal>()])!;

    private static (MenuItem Item, bool Visible) MenuItemOf(AccountsView view, AccountRowViewModel row)
    {
        var button = view.GetVisualDescendants().OfType<Button>()
            .Single(b => b.ContextMenu is not null && ReferenceEquals(b.DataContext, row));
        // The items get their bindings when the menu is opened.
        button.ContextMenu!.Open(button);
        Dispatcher.UIThread.RunJobs();
        var item = button.ContextMenu.Items.OfType<MenuItem>().Single(i => (string?)i.Header == MenuHeader);
        var visible = item.IsEffectivelyVisible;
        button.ContextMenu.Close();
        return (item, visible);
    }

    [Fact]
    public Task TheAccountMenu_HasTheImportItem_ForAnActiveAccount_NotForOneWithoutTheCommand() => UiTest.Run(() =>
    {
        using var db = new TestDatabase();
        var vm      = db.CreateMainViewModel();
        var active  = ToRow(vm, new Account { Id = Guid.CreateVersion7(), Name = "Main", Currency = Eur });
        var archived = ToRow(vm, new Account { Id = Guid.CreateVersion7(), Name = "Old", Currency = Eur, IsArchived = true });
        var group   = new AccountGroupViewModel { Id = Guid.Empty, Name = "Ungrouped" };
        group.Accounts.Add(active);
        group.Accounts.Add(archived);
        vm.Groups.Add(group);
        var view = new AccountsView { DataContext = vm };
        new Window { Content = view, Width = 400, Height = 900 }.Show();
        Dispatcher.UIThread.RunJobs();

        var (activeItem, activeVisible) = MenuItemOf(view, active);
        Assert.Same(active.ImportTransactionsCommand, activeItem.Command);
        Assert.True(activeVisible);

        var (_, archivedVisible) = MenuItemOf(view, archived);
        Assert.False(archivedVisible);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheMenuOfAHiddenAccount_HasNoImportItem_WhenTheRowHasNoCommand() => UiTest.Run(() =>
    {
        using var db = new TestDatabase();
        var vm = db.CreateMainViewModel();
        var without = new AccountRowViewModel { Id = Guid.CreateVersion7(), Name = "Plain", CurrencyCode = "EUR", InitialBalance = 0m };
        vm.HiddenAccounts.Add(without);
        vm.HasHiddenAccounts       = true;
        vm.IsHiddenSectionExpanded = true;
        var view = new AccountsView { DataContext = vm };
        new Window { Content = view, Width = 400, Height = 900 }.Show();
        Dispatcher.UIThread.RunJobs();

        var (_, visible) = MenuItemOf(view, without);

        Assert.False(visible);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheMenuOfAHiddenAccount_HasTheImportItemToo() => UiTest.Run(() =>
    {
        using var db = new TestDatabase();
        var vm     = db.CreateMainViewModel();
        var hidden = ToRow(vm, new Account { Id = Guid.CreateVersion7(), Name = "Hidden", Currency = Eur, IsHidden = true });
        vm.HiddenAccounts.Add(hidden);
        vm.HasHiddenAccounts        = true;
        vm.IsHiddenSectionExpanded = true;
        var view = new AccountsView { DataContext = vm };
        new Window { Content = view, Width = 400, Height = 900 }.Show();
        Dispatcher.UIThread.RunJobs();

        var (item, visible) = MenuItemOf(view, hidden);

        Assert.Same(hidden.ImportTransactionsCommand, item.Command);
        Assert.True(visible);
        return Task.CompletedTask;
    });

    // ── The preview ──────────────────────────────────────────────────────────────────────

    [Fact]
    public Task ThePreview_ShowsTheAccount_AndTheSummary_AndNoFileName() => UiTest.Run(() =>
    {
        var view = Show(Vm(PlanOf(R(), R(("Type", "\"Income\""), ("Timestamp", "\"2026-05-20 23:59\""))))) ;

        Assert.Equal("Import Transactions", Find<TextBlock>(view, "TitleText").Text);
        Assert.DoesNotContain(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Name == "FileText");
        Assert.Equal("Into the account: Main (EUR)", TextOf(Find<TextBlock>(view, "AccountText")));
        Assert.True(Visible(view, "SummaryPanel"));
        Assert.Equal("2 transactions to import: 1 income, 1 expense", Find<TextBlock>(view, "SummaryText").Text);
        Assert.Equal("14.03.2026 09:30 – 20.05.2026 23:59", Find<TextBlock>(view, "DateRangeText").Text);
        Assert.False(Visible(view, "FileErrorBox"));
        Assert.False(Visible(view, "ErrorsPanel"));
        Assert.False(Visible(view, "WarningsPanel"));
        Assert.False(Visible(view, "ResultBox"));
        Assert.False(Visible(view, "DoneButton"));
        Assert.True(Visible(view, "CancelButton"));
        Assert.True(Visible(view, "ImportButton"));
        Assert.True(Find<Button>(view, "ImportButton").Command!.CanExecute(null));
        return Task.CompletedTask;
    });

    [Fact]
    public Task WithoutACorrectTransaction_ThePreviewHasNoDateRange() => UiTest.Run(() =>
    {
        var view = Show(Vm(PlanOf(R(("Total", "0")))));

        Assert.Equal("No transaction can be imported.", Find<TextBlock>(view, "SummaryText").Text);
        Assert.False(Visible(view, "DateRangeText"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task ThePreview_ListsWhatWouldBeCreated_OnlyWhenThereIsSomething() => UiTest.Run(() =>
    {
        var view = Show(Vm(PlanOf(R(("Category", "\"Travel > Hotels\""), ("Counterparty", "\"Hotel\"")))));

        Assert.True(Visible(view, "NewCategoriesPanel"));
        Assert.True(Visible(view, "NewCounterpartiesPanel"));
        Assert.False(Visible(view, "NewTagsPanel"));
        Assert.Equal(["Travel", "Travel > Hotels"], RealizedTexts(Find<ItemsControl>(view, "NewCategoriesList")));
        Assert.Equal(["Hotel (payee)"], RealizedTexts(Find<ItemsControl>(view, "NewCounterpartiesList")));
        var headers = view.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.Contains("New categories (2)", headers);
        Assert.Contains("New counterparties (1)", headers);
        return Task.CompletedTask;
    });

    [Fact]
    public Task EachListOfNewData_IsShownByItself_WithItsOwnItems() => UiTest.Run(() =>
    {
        var onlyCounterparty = Show(Vm(PlanOf(R(("Counterparty", "\"Hotel\"")))));
        Assert.False(Visible(onlyCounterparty, "NewCategoriesPanel"));
        Assert.True(Visible(onlyCounterparty, "NewCounterpartiesPanel"));
        Assert.False(Visible(onlyCounterparty, "NewTagsPanel"));

        var onlyTags = Show(Vm(PlanOf(R(("Tags", "[\"trip\",\"work\"]")))));
        Assert.False(Visible(onlyTags, "NewCategoriesPanel"));
        Assert.False(Visible(onlyTags, "NewCounterpartiesPanel"));
        Assert.True(Visible(onlyTags, "NewTagsPanel"));
        Assert.Equal(["trip", "work"], RealizedTexts(Find<ItemsControl>(onlyTags, "NewTagsList")));

        var onlyCategory = Show(Vm(PlanOf(R(("Category", "\"Fun\"")))));
        Assert.True(Visible(onlyCategory, "NewCategoriesPanel"));
        Assert.False(Visible(onlyCategory, "NewCounterpartiesPanel"));
        Assert.False(Visible(onlyCategory, "NewTagsPanel"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task ThePreview_ShowsTheWarnings_ButTheImportStaysPossible() => UiTest.Run(() =>
    {
        var view = Show(Vm(PlanOf(R(("Foo", "1")))));

        Assert.True(Visible(view, "WarningsPanel"));
        Assert.Equal(["The unknown property \"Foo\" is ignored (row 1)."], RealizedTexts(Find<ItemsControl>(view, "WarningsList")));
        Assert.True(Find<Button>(view, "ImportButton").Command!.CanExecute(null));
        return Task.CompletedTask;
    });

    [Fact]
    public Task ThePreview_ShowsTheProblems_AndTheImportIsOff() => UiTest.Run(() =>
    {
        var view = Show(Vm(PlanOf(R(), R(("Total", "0")))));

        Assert.True(Visible(view, "ErrorsPanel"));
        Assert.Equal("1 problem found. Nothing can be imported until it is fixed.", Find<TextBlock>(view, "ErrorsHeaderText").Text);
        var error = Assert.Single(RealizedTexts(Find<ItemsControl>(view, "ErrorsList")));
        Assert.StartsWith("Row 2 · Total", error);
        Assert.False(Find<Button>(view, "ImportButton").IsEffectivelyEnabled);
        Assert.True(Find<Button>(view, "CancelButton").IsEffectivelyEnabled);
        return Task.CompletedTask;
    });

    [Fact]
    public Task AFileThatCouldNotBeRead_ShowsTheReason_InsteadOfASummary() => UiTest.Run(() =>
    {
        var view = Show(Vm(new ImportPlan { FileError = "The file is empty." }));

        Assert.True(Visible(view, "FileErrorBox"));
        Assert.Equal("The file is empty.", Find<TextBlock>(view, "FileErrorText").Text);
        Assert.False(Visible(view, "SummaryPanel"));
        Assert.False(Visible(view, "ErrorsPanel"));
        Assert.False(Find<Button>(view, "ImportButton").IsEffectivelyEnabled);
        return Task.CompletedTask;
    });

    [Fact]
    public Task AThousandProblems_AreAllInTheList_ButOnlyThoseInViewAreBuilt() => UiTest.Run(() =>
    {
        var view = Show(Vm(PlanOf([.. Enumerable.Range(0, 1000).Select(_ => R(("Total", "0")))])));

        var list = Find<ItemsControl>(view, "ErrorsList");

        Assert.Equal(1000, ((IReadOnlyCollection<string>)list.ItemsSource!).Count);
        Assert.Equal("1000 problems found. Nothing can be imported until they are fixed.", Find<TextBlock>(view, "ErrorsHeaderText").Text);
        var built = RealizedTexts(list).Count();
        Assert.InRange(built, 1, 150);
        return Task.CompletedTask;
    });

    [Fact]
    public Task WhenTheImportFails_TheErrorIsShown_AndThePreviewStays() => UiTest.Run(async () =>
    {
        var agent = new FakeImportAgent
        {
            OnImport = _ => Task.FromResult(WhereIsMyMoney.Shared.Results.Result<int>.Failure(new InvalidOperationException("db"))),
        };
        var vm   = Vm(PlanOf(R()), agent);
        var view = Show(vm);
        Assert.False(Visible(view, "SaveErrorText"));

        await vm.ImportCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();

        Assert.True(Visible(view, "SaveErrorText"));
        Assert.Equal("Failed to import the transactions. Nothing was saved. Please try again.", Find<TextBlock>(view, "SaveErrorText").Text);
        Assert.True(Visible(view, "ImportButton"));
        Assert.True(Find<Button>(view, "ImportButton").Command!.CanExecute(null));
    });

    [Fact]
    public Task AfterTheImport_TheResultAndOkReplaceThePreview() => UiTest.Run(async () =>
    {
        var vm   = Vm(PlanOf(R(), R()));
        var view = Show(vm);

        await vm.ImportCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();

        Assert.True(Visible(view, "ResultBox"));
        Assert.Equal("Imported 2 transactions.", Find<TextBlock>(view, "ResultText").Text);
        Assert.True(Visible(view, "DoneButton"));
        Assert.False(Visible(view, "ImportButton"));
        Assert.False(Visible(view, "CancelButton"));
        Assert.False(Visible(view, "SummaryPanel"));
        Assert.False(Visible(view, "SaveErrorText"));
    });

    [Fact]
    public Task TheButtons_CloseThePreview() => UiTest.Run(async () =>
    {
        var closed = 0;
        var vm = new ImportTransactionsViewModel("Main", "EUR", PlanOf(R()), new FakeImportAgent(),
            () => closed++, () => Task.CompletedTask);
        var view = Show(vm);

        Find<Button>(view, "CancelButton").Command!.Execute(null);
        Assert.Equal(1, closed);

        await vm.ImportCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        Find<Button>(view, "DoneButton").Command!.Execute(null);
        Assert.Equal(2, closed);
    });

    [Fact]
    public Task TheMainWindow_ShowsThePreviewAsAnOverlay() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var picker = new FakeFilePicker { File = new Services.PickedFile("orders.json", "[" + R() + "]", null) };
        var vm = db.CreateMainViewModel(picker);
        await vm.LoadAsync();
        var window = new MainWindow { DataContext = vm };
        window.DataTemplates.Add(new ViewLocator());   // the test application has none of the real one's data templates
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var row = vm.Groups.SelectMany(g => g.Accounts).Single(a => a.Id == db.AccountId);

        await vm.ImportTransactionsToAccountCommand.ExecuteAsync(row);
        var input = Assert.IsType<ImportInputViewModel>(vm.ActiveOverlay);
        await input.FromFileCommand.ExecuteAsync(null);
        await input.InspectCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();

        var view = window.GetVisualDescendants().OfType<ImportTransactionsView>().Single();
        Assert.Equal("1 transaction to import: 0 income, 1 expense", Find<TextBlock>(view, "SummaryText").Text);
        Assert.False(window.GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "MainLayout").IsEnabled);
    });
}
