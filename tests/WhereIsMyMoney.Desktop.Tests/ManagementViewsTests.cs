using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;

namespace WhereIsMyMoney.Desktop.Tests;

public class ManagementViewsTests
{
    private static void Flush() => Dispatcher.UIThread.RunJobs();

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            Flush();
            await Task.Delay(20);
        }
        Flush();
        Assert.True(condition(), "Condition was not met in time.");
    }

    private static Window Show(Control view)
    {
        var window = new Window { Content = view, Width = 700, Height = 800 };
        window.Show();
        Flush();
        return window;
    }

    private static List<T> All<T>(Control root) where T : Visual => root.GetVisualDescendants().OfType<T>().ToList();

    private static bool HasText(Control root, string text) => All<TextBlock>(root).Any(t => t.Text == text);

    private static List<Button> ButtonsWith(Control root, object? command) =>
        All<Button>(root).Where(b => ReferenceEquals(b.Command, command)).ToList();

    private static async Task<(CounterpartiesViewModel Window, CounterpartiesView View, Window Host)> ShowCounterpartiesWindowAsync(
        TestDatabase db, CounterpartyKind kind = CounterpartyKind.Payee)
    {
        var vm = new CounterpartiesViewModel(db.Counterparties, () => { });
        await vm.LoadAsync();
        if (kind == CounterpartyKind.Payer)
            vm.ShowPayersCommand.Execute(null);
        var view = new CounterpartiesView { DataContext = vm };
        return (vm, view, Show(view));
    }

    /// <summary>The counterparties window, returning the view model of the selected tab.</summary>
    private static async Task<(CounterpartyManagementViewModel Vm, CounterpartiesView View, Window Window)> ShowCounterpartiesAsync(
        TestDatabase db, CounterpartyKind kind = CounterpartyKind.Payee)
    {
        var (window, view, host) = await ShowCounterpartiesWindowAsync(db, kind);
        return (window.SelectedList, view, host);
    }

    private static async Task<(TagManagementViewModel Vm, TagManagementView View, Window Window)> ShowTagsAsync(TestDatabase db)
    {
        var vm = new TagManagementViewModel(db.Tags, () => { });
        await vm.LoadAsync();
        var view = new TagManagementView { DataContext = vm };
        return (vm, view, Show(view));
    }

    private static async Task<(CategoryManagementViewModel Vm, CategoryManagementView View, Window Window)> ShowCategoriesAsync(TestDatabase db)
    {
        var vm = new CategoryManagementViewModel(db.Categories, () => { });
        await vm.LoadAsync();
        var view = new CategoryManagementView { DataContext = vm };
        return (vm, view, Show(view));
    }

    [Fact]
    public Task CounterpartyView_ShowsTitleRowsAndAddButton_ForItsKindOnly() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await db.AddCounterpartyAsync("Shop");
        await db.AddCounterpartyAsync("Bakery");
        await db.AddCounterpartyAsync("Employer", CounterpartyKind.Payer);

        var (_, view, _) = await ShowCounterpartiesAsync(db);

        Assert.True(HasText(view, "Counterparties"));
        Assert.True(HasText(view, "Bakery"));
        Assert.True(HasText(view, "Shop"));
        Assert.False(HasText(view, "Employer"));
        Assert.True(HasText(view, "Add Payee"));
    });

    [Fact]
    public Task PayersView_UsesPayerWording() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();

        var (_, view, _) = await ShowCounterpartiesAsync(db, CounterpartyKind.Payer);

        Assert.True(HasText(view, "Payers"));
        Assert.True(HasText(view, "Add Payer"));
        Assert.True(HasText(view, "No payers yet. Add one below."));
    });

    [Fact]
    public Task CategoryView_StillShowsItsOwnWording() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();

        var (_, view, _) = await ShowCategoriesAsync(db);

        Assert.True(HasText(view, "Categories"));
        Assert.True(HasText(view, "Add Category"));
        Assert.True(HasText(view, "No categories yet. Add one below."));
    });

    [Fact]
    public Task AddForm_Counterparty_HasOnlyTheNameField() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (vm, view, _) = await ShowCounterpartiesAsync(db);

        vm.StartAddCommand.Execute(null);
        Flush();

        Assert.Contains(All<TextBox>(view), t => t.Name == "NewNameBox" && t.IsEffectivelyVisible);
        Assert.DoesNotContain(All<ComboBox>(view), c => c.PlaceholderText == "None");
    });

    [Fact]
    public Task AddForm_Category_HasTheParentPicker() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await db.AddCategoryAsync("Food");
        var (vm, view, _) = await ShowCategoriesAsync(db);

        vm.StartAddCommand.Execute(null);
        Flush();

        Assert.Contains(All<ComboBox>(view), c => c.PlaceholderText == "None" && c.IsEffectivelyVisible);
        Assert.True(HasText(view, "PARENT"));
    });

    [Fact]
    public Task AddForm_FocusesTheNameBox_AndEnterAddsTheItem() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (vm, view, window) = await ShowCounterpartiesAsync(db);

        vm.StartAddCommand.Execute(null);
        Flush();
        var nameBox = All<TextBox>(view).First(t => t.Name == "NewNameBox");
        Assert.True(nameBox.IsFocused);

        window.KeyTextInput("Employer");
        Flush();
        Assert.Equal("Employer", vm.NewName);

        window.KeyPress(Key.Return, RawInputModifiers.None, PhysicalKey.Enter, null);
        window.KeyRelease(Key.Return, RawInputModifiers.None, PhysicalKey.Enter, null);

        await WaitUntilAsync(() => vm.Items.Any(r => r.Name == "Employer"));
        Assert.False(vm.IsAdding);
    });

    [Fact]
    public Task AddForm_EscapeCancels() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (vm, _, window) = await ShowCounterpartiesAsync(db);
        vm.StartAddCommand.Execute(null);
        Flush();
        window.KeyTextInput("Draft");
        Flush();

        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Flush();

        Assert.False(vm.IsAdding);
        Assert.Equal(string.Empty, vm.NewName);
    });

    [Fact]
    public Task ArchivedRow_ShowsOnlyTheUnarchiveButton() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await db.AddCounterpartyAsync("Old shop", isArchived: true);
        var (vm, view, _) = await ShowCounterpartiesAsync(db);
        var row = vm.Items.Single();

        Assert.True(ButtonsWith(view, row.UnarchiveCommand).Single().IsEffectivelyVisible);
        Assert.All(ButtonsWith(view, row.StartEditCommand), b => Assert.False(b.IsEffectivelyVisible));
        Assert.All(ButtonsWith(view, row.DeleteCommand), b => Assert.False(b.IsEffectivelyVisible));
    });

    [Fact]
    public Task UsedRow_ShowsTheArchiveButton_AndUnusedRowTheTrash() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var used = await db.AddCounterpartyAsync("Shop");
        await db.AddCounterpartyAsync("Bakery");
        await db.AddTransactionAsync(counterpartyId: used.Id);
        var (vm, view, _) = await ShowCounterpartiesAsync(db);

        var usedVisible   = ButtonsWith(view, vm.Items.Single(r => r.Name == "Shop").DeleteCommand).Single(b => b.IsEffectivelyVisible);
        var unusedVisible = ButtonsWith(view, vm.Items.Single(r => r.Name == "Bakery").DeleteCommand).Single(b => b.IsEffectivelyVisible);

        Assert.Equal("Archive", ToolTip.GetTip(usedVisible));
        Assert.Null(ToolTip.GetTip(unusedVisible));
    });

    [Fact]
    public Task EditRow_Category_ShowsTheParentPicker_ButCounterpartyDoesNot() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await db.AddCategoryAsync("Food");
        await db.AddCategoryAsync("Transport");
        await db.AddCounterpartyAsync("Shop");

        var (categories, categoryView, _) = await ShowCategoriesAsync(db);
        categories.Items.First(r => r.Name == "Food").StartEditCommand!.Execute(null);
        Flush();
        Assert.Contains(All<ComboBox>(categoryView), c => c.PlaceholderText == "No parent" && c.IsEffectivelyVisible);

        var (payees, payeeView, _) = await ShowCounterpartiesAsync(db);
        payees.Items.Single().StartEditCommand!.Execute(null);
        Flush();
        Assert.Contains(All<TextBox>(payeeView), t => t.Name == "EditNameBox" && t.IsEffectivelyVisible);
        Assert.DoesNotContain(All<ComboBox>(payeeView), c => c.PlaceholderText == "No parent");
    });

    [Fact]
    public Task EditRow_EnterConfirmsTheRename_AndEscapeCancels() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await db.AddCounterpartyAsync("Shop");
        var (vm, view, window) = await ShowCounterpartiesAsync(db);
        var row = vm.Items.Single();

        row.StartEditCommand!.Execute(null);
        Flush();
        var editBox = All<TextBox>(view).First(t => t.Name == "EditNameBox" && t.IsEffectivelyVisible);
        editBox.Focus();
        editBox.Text = "Market";
        Flush();
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Flush();
        Assert.False(row.IsEditing);
        Assert.Equal("Shop", row.Name);

        row.StartEditCommand!.Execute(null);
        Flush();
        editBox = All<TextBox>(view).First(t => t.Name == "EditNameBox" && t.IsEffectivelyVisible);
        editBox.Focus();
        editBox.Text = "Market";
        Flush();
        window.KeyPress(Key.Return, RawInputModifiers.None, PhysicalKey.Enter, null);
        window.KeyRelease(Key.Return, RawInputModifiers.None, PhysicalKey.Enter, null);

        await WaitUntilAsync(() => vm.Items.Any(r => r.Name == "Market"));
    });

    [Fact]
    public Task CategoryRows_AreIndentedUnderTheirParent() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var food = await db.AddCategoryAsync("Food");
        await db.AddCategoryAsync("Groceries", parentId: food.Id);
        var (vm, view, _) = await ShowCategoriesAsync(db);

        var rootRow  = All<ArchivableRowView>(view).Single(r => ((ArchivableRowViewModel)r.DataContext!).Name == "Food");
        var childRow = All<ArchivableRowView>(view).Single(r => ((ArchivableRowViewModel)r.DataContext!).Name == "Groceries");

        Assert.Equal(0, rootRow.Margin.Left);
        Assert.Equal(20, childRow.Margin.Left);
    });

    /// <summary>Clicks the named button with a real mouse click at its centre.</summary>
    private static void Click(Control root, string name)
    {
        var button = All<Button>(root).Single(b => b.Name == name);
        var window = TopLevel.GetTopLevel(root)!;
        var point  = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Flush();
    }

    [Fact]
    public Task CounterpartiesWindow_ShowsBothTabs_AndPayeesFirst() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await db.AddCounterpartyAsync("Shop");
        await db.AddCounterpartyAsync("Employer", CounterpartyKind.Payer);

        var (_, view, _) = await ShowCounterpartiesAsync(db);

        Assert.Contains(All<Button>(view), b => b.Name == "PayeesTab" && b.IsEffectivelyVisible);
        Assert.Contains(All<Button>(view), b => b.Name == "PayersTab" && b.IsEffectivelyVisible);
        Assert.True(HasText(view, "Shop"));
        Assert.False(HasText(view, "Employer"));
        Assert.True(HasText(view, "Add Payee"));
    });

    [Fact]
    public Task CounterpartiesWindow_ClickingTheTabs_SwitchesTheList() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await db.AddCounterpartyAsync("Shop");
        await db.AddCounterpartyAsync("Employer", CounterpartyKind.Payer);
        var (window, view, _) = await ShowCounterpartiesWindowAsync(db);

        Click(view, "PayersTab");
        Flush();

        Assert.Equal(CounterpartyKind.Payer, window.SelectedKind);
        Assert.True(HasText(view, "Employer"));
        Assert.False(HasText(view, "Shop"));
        Assert.True(HasText(view, "Add Payer"));

        Click(view, "PayeesTab");
        Flush();

        Assert.True(HasText(view, "Shop"));
        Assert.False(HasText(view, "Employer"));
        Assert.True(HasText(view, "Add Payee"));
    });

    [Fact]
    public Task CounterpartiesWindow_ShowsTheEmptyTextOfTheSelectedTab() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (_, view, _) = await ShowCounterpartiesWindowAsync(db);
        Assert.True(HasText(view, "No payees yet. Add one below."));

        Click(view, "PayersTab");
        Flush();

        Assert.True(HasText(view, "No payers yet. Add one below."));
    });

    [Fact]
    public Task CounterpartiesWindow_AddFormOfTheSecondTab_GetsFocus_AndAddsAPayer() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (window, view, host) = await ShowCounterpartiesWindowAsync(db);
        Click(view, "PayersTab");
        Flush();

        window.Payers.StartAddCommand.Execute(null);
        Flush();
        var nameBox = All<TextBox>(view).First(t => t.Name == "NewNameBox");
        Assert.True(nameBox.IsFocused);

        host.KeyTextInput("Employer");
        Flush();
        host.KeyPress(Key.Return, RawInputModifiers.None, PhysicalKey.Enter, null);
        host.KeyRelease(Key.Return, RawInputModifiers.None, PhysicalKey.Enter, null);

        await WaitUntilAsync(() => window.Payers.Items.Any(r => r.Name == "Employer"));
        Assert.Empty(window.Payees.Items);
    });

    [Fact]
    public Task CounterpartiesWindow_SwitchingTab_ClosesTheUnfinishedAddForm() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (window, view, _) = await ShowCounterpartiesWindowAsync(db);
        window.Payees.StartAddCommand.Execute(null);
        Flush();
        Assert.Contains(All<TextBox>(view), t => t.Name == "NewNameBox" && t.IsEffectivelyVisible);

        Click(view, "PayersTab");
        Flush();

        Assert.DoesNotContain(All<TextBox>(view), t => t.Name == "NewNameBox" && t.IsEffectivelyVisible);
        Assert.False(window.Payees.IsAdding);
    });

    [Fact]
    public Task TagsView_ShowsTitleRowsAndTagWording() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (_, emptyView, _) = await ShowTagsAsync(db);
        Assert.True(HasText(emptyView, "Tags"));
        Assert.True(HasText(emptyView, "Add Tag"));
        Assert.True(HasText(emptyView, "No tags yet. Add one below."));

        await db.AddTagAsync("holiday");
        await db.AddTagAsync("work");
        var (_, view, _) = await ShowTagsAsync(db);

        Assert.True(HasText(view, "holiday"));
        Assert.True(HasText(view, "work"));
        Assert.DoesNotContain(All<TextBlock>(view),
            t => t.Text == "No tags yet. Add one below." && t.IsEffectivelyVisible);
    });

    [Fact]
    public Task TagsAddForm_HasOnlyTheNameField_WithTagPlaceholder() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (vm, view, _) = await ShowTagsAsync(db);

        vm.StartAddCommand.Execute(null);
        Flush();

        var nameBox = All<TextBox>(view).First(t => t.Name == "NewNameBox");
        Assert.True(nameBox.IsEffectivelyVisible);
        Assert.Equal("Tag name", nameBox.PlaceholderText);
        Assert.DoesNotContain(All<ComboBox>(view), c => c.IsEffectivelyVisible);
    });

    [Fact]
    public Task TagsAddForm_EnterAddsATag() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (vm, view, window) = await ShowTagsAsync(db);
        vm.StartAddCommand.Execute(null);
        Flush();
        Assert.True(All<TextBox>(view).First(t => t.Name == "NewNameBox").IsFocused);

        window.KeyTextInput("holiday");
        Flush();
        window.KeyPress(Key.Return, RawInputModifiers.None, PhysicalKey.Enter, null);
        window.KeyRelease(Key.Return, RawInputModifiers.None, PhysicalKey.Enter, null);

        await WaitUntilAsync(() => vm.Items.Any(r => r.Name == "holiday"));
        Assert.False(vm.IsAdding);
    });

    [Fact]
    public Task TagsAddForm_ATooLongName_IsStoppedAtTheLimit_WithTheMessage_AndAddsTheShortenedName() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (vm, view, window) = await ShowTagsAsync(db);
        vm.StartAddCommand.Execute(null);
        Flush();

        window.KeyTextInput(new string('a', 26));
        Flush();

        Assert.Equal(new string('a', 25), vm.NewName);
        Assert.True(HasText(view, "Max 25 chars. Longer text will be cut."));

        window.KeyPress(Key.Return, RawInputModifiers.None, PhysicalKey.Enter, null);
        window.KeyRelease(Key.Return, RawInputModifiers.None, PhysicalKey.Enter, null);

        await WaitUntilAsync(() => vm.Items.Count == 1);
        Assert.Equal(new string('a', 25), vm.Items.Single().Name);
        Assert.Null(vm.Error);
    });

    [Fact]
    public Task TagRows_ArchivedShowsOnlyUnarchive_UsedShowsArchive_UnusedShowsTrash() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await db.AddTagAsync("old", isArchived: true);
        var used = await db.AddTagAsync("holiday");
        await db.AddTagAsync("spare");
        await db.AddTransactionAsync(tagIds: used.Id);
        var (vm, view, _) = await ShowTagsAsync(db);

        var archived = vm.Items.Single(r => r.Name == "old");
        Assert.True(ButtonsWith(view, archived.UnarchiveCommand).Single().IsEffectivelyVisible);
        Assert.All(ButtonsWith(view, archived.DeleteCommand), b => Assert.False(b.IsEffectivelyVisible));

        var usedButton   = ButtonsWith(view, vm.Items.Single(r => r.Name == "holiday").DeleteCommand).Single(b => b.IsEffectivelyVisible);
        var unusedButton = ButtonsWith(view, vm.Items.Single(r => r.Name == "spare").DeleteCommand).Single(b => b.IsEffectivelyVisible);
        Assert.Equal("Archive", ToolTip.GetTip(usedButton));
        Assert.Null(ToolTip.GetTip(unusedButton));
    });

    [Fact]
    public Task TagRows_EditRowHasNoParentPicker_AndShowsTheLimitMessage_AndCutsALongerName() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await db.AddTagAsync("holiday");
        var (vm, view, window) = await ShowTagsAsync(db);
        var row = vm.Items.Single();

        row.StartEditCommand!.Execute(null);
        Flush();
        var editBox = All<TextBox>(view).First(t => t.Name == "EditNameBox" && t.IsEffectivelyVisible);
        Assert.DoesNotContain(All<ComboBox>(view), c => c.IsEffectivelyVisible);

        editBox.Focus();
        editBox.Text = new string('b', 26);
        Flush();
        Assert.True(HasText(view, "Max 25 chars (now 26). Longer text will be cut."));   // set from code: it is not stopped

        window.KeyPress(Key.Return, RawInputModifiers.None, PhysicalKey.Enter, null);
        window.KeyRelease(Key.Return, RawInputModifiers.None, PhysicalKey.Enter, null);

        await WaitUntilAsync(() => row.Name == new string('b', 25));
        Assert.Null(vm.Error);
    });

    private static void AssertEditBoxReadyForTyping(Control view, string expectedText)
    {
        var editBox = All<TextBox>(view).First(t => t.Name == "EditNameBox" && t.IsEffectivelyVisible);
        Assert.True(editBox.IsFocused);
        Assert.Equal(expectedText, editBox.Text);
        Assert.Equal(expectedText.Length, editBox.CaretIndex);
        Assert.Equal(editBox.SelectionStart, editBox.SelectionEnd);
    }

    [Fact]
    public Task EditRow_Tag_FocusesTheNameBox_WithCaretAtEnd_AndNothingSelected() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await db.AddTagAsync("holiday");
        var (vm, view, _) = await ShowTagsAsync(db);

        vm.Items.Single().StartEditCommand!.Execute(null);
        Flush();

        AssertEditBoxReadyForTyping(view, "holiday");
    });

    [Fact]
    public Task EditRow_Counterparty_FocusesTheNameBox_WithCaretAtEnd_AndNothingSelected() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await db.AddCounterpartyAsync("Shop");
        var (vm, view, _) = await ShowCounterpartiesAsync(db);

        vm.Items.Single().StartEditCommand!.Execute(null);
        Flush();

        AssertEditBoxReadyForTyping(view, "Shop");
    });

    [Fact]
    public Task EditRow_Category_FocusesTheNameBox_WithCaretAtEnd_AndNothingSelected() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await db.AddCategoryAsync("Food");
        var (vm, view, _) = await ShowCategoriesAsync(db);

        vm.Items.Single().StartEditCommand!.Execute(null);
        Flush();

        AssertEditBoxReadyForTyping(view, "Food");
    });

    [Fact]
    public Task EditRow_StartingTheEditAgain_FocusesTheNameBoxAgain() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await db.AddTagAsync("holiday");
        var (vm, view, _) = await ShowTagsAsync(db);
        var row = vm.Items.Single();

        row.StartEditCommand!.Execute(null);
        Flush();
        row.CancelEditCommand!.Execute(null);
        Flush();

        row.StartEditCommand!.Execute(null);
        Flush();

        AssertEditBoxReadyForTyping(view, "holiday");
    });

    [Fact]
    public Task EditRow_TypingRightAfterStartingTheEdit_AppendsToTheName() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await db.AddTagAsync("holiday");
        var (vm, view, window) = await ShowTagsAsync(db);
        var row = vm.Items.Single();

        row.StartEditCommand!.Execute(null);
        Flush();
        window.KeyTextInput("s");
        Flush();

        Assert.Equal("holidays", row.PendingName);
    });
}
