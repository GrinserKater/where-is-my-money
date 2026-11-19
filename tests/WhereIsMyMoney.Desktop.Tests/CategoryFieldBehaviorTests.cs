using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;

namespace WhereIsMyMoney.Desktop.Tests;

public class CategoryFieldBehaviorTests
{
    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };

    private static Category Cat(string name, Guid? parentId = null, bool archived = false) => new()
    {
        Id         = Guid.CreateVersion7(),
        Name       = name,
        ParentId   = parentId,
        IsArchived = archived,
    };

    private static Transaction BuildTransaction(Guid? categoryId) => new()
    {
        Id                  = Guid.NewGuid(),
        AccountId           = Guid.NewGuid(),
        Type                = TransactionType.Expense,
        Amount              = 100m,
        ConvertedAmount     = 100m,
        Currency            = Eur,
        AccountCurrencyCode = "EUR",
        ExchangeRate        = 1m,
        CategoryId          = categoryId,
        IsDebit             = true,
        TransactionDate     = new DateTimeOffset(2026, 11, 1, 10, 30, 0, TimeSpan.Zero),
        CreatedAt           = DateTimeOffset.UtcNow,
        UpdatedAt           = DateTimeOffset.UtcNow,
    };

    private sealed record Harness(Window Window, AddEditTransactionView View, AddEditTransactionViewModel Vm, ComboBox Combo)
    {
        public TextBox Input => Combo.GetVisualDescendants().OfType<TextBox>().First();

        public void Flush() => Dispatcher.UIThread.RunJobs();

        public void Type(string text)
        {
            Window.KeyTextInput(text);
            Flush();
        }

        public void Press(Key key, PhysicalKey physicalKey)
        {
            Window.KeyPress(key, RawInputModifiers.None, physicalKey, null);
            Window.KeyRelease(key, RawInputModifiers.None, physicalKey, null);
            Flush();
        }

        public void Down()   => Press(Key.Down, PhysicalKey.ArrowDown);
        public void Enter()  => Press(Key.Return, PhysicalKey.Enter);
        public void Escape() => Press(Key.Escape, PhysicalKey.Escape);
    }

    private static async Task<Harness> ShowAsync(Transaction? edit, params Category[] categories)
    {
        var vm = new AddEditTransactionViewModel(
            Guid.NewGuid(), "EUR", () => { }, new FakeTransactionAgent(),
            new FakeCurrencyAgent([Eur]), new FakeCategoryAgent(categories), edit);
        await vm.LoadAsync();
        vm.IsDetailsExpanded = true;

        var view   = new AddEditTransactionView { DataContext = vm };
        var window = new Window { Content = view, Width = 600, Height = 900 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var combo = view.FindControl<SuggestionField>("CategoryField")!.ComboBox;
        combo.Focus();
        Dispatcher.UIThread.RunJobs();
        return new Harness(window, view, vm, combo);
    }

    private static Task<Harness> ShowAsync(params Category[] categories) => ShowAsync(null, categories);

    [Fact]
    public Task ArrowNavigation_DoesNotChangeTypedText() => UiTest.Run(async () =>
    {
        var h = await ShowAsync(Cat("Alpha"), Cat("Beta long name"));

        h.Type("Al");
        Assert.Equal("Al", h.Vm.CategoryField.Text);
        Assert.True(h.Combo.IsDropDownOpen);

        h.Down();
        h.Down();

        Assert.Equal("Al", h.Combo.Text);
        Assert.Equal("Al", h.Vm.CategoryField.Text);
    });

    [Fact]
    public Task ArrowNavigation_KeepsCaretAtEnd_WithoutSelection_ForLongerAndShorterItems() => UiTest.Run(async () =>
    {
        var h = await ShowAsync(Cat("Alpha"), Cat("Beta long name"), Cat("Cat"));

        h.Type("a");
        h.Down();
        h.Down();
        h.Down();
        h.Press(Key.Up, PhysicalKey.ArrowUp);

        Assert.Equal("a", h.Combo.Text);
        Assert.Equal(1, h.Input.CaretIndex);
        Assert.Equal(h.Input.SelectionStart, h.Input.SelectionEnd);
    });

    [Fact]
    public Task Typing_OpensListWithFilteredItems() => UiTest.Run(async () =>
    {
        var h = await ShowAsync(Cat("Alpha"), Cat("Beta"));

        h.Type("Al");

        Assert.True(h.Combo.IsDropDownOpen);
        Assert.Equal(1, h.Combo.ItemCount);
    });

    [Fact]
    public Task Typing_NameWithNoMatches_KeepsListClosed() => UiTest.Run(async () =>
    {
        var h = await ShowAsync(Cat("Alpha"), Cat("Beta"));

        h.Type("zzz");

        Assert.False(h.Combo.IsDropDownOpen);
        Assert.Equal("zzz", h.Vm.CategoryField.Text);
    });

    [Fact]
    public Task Typing_UntilNothingMatches_ClosesTheOpenList() => UiTest.Run(async () =>
    {
        var h = await ShowAsync(Cat("Alpha"), Cat("Beta"));

        h.Type("Al");
        Assert.True(h.Combo.IsDropDownOpen);

        h.Type("x");

        Assert.False(h.Combo.IsDropDownOpen);
        Assert.Equal("Alx", h.Vm.CategoryField.Text);
    });

    [Fact]
    public Task Enter_CommitsTheHighlightedItem() => UiTest.Run(async () =>
    {
        var h = await ShowAsync(Cat("Alpha"), Cat("Beta long name"));

        h.Type("a");
        h.Down();
        h.Enter();

        Assert.False(h.Combo.IsDropDownOpen);
        Assert.Equal("Alpha", h.Vm.CategoryField.Text);
        Assert.Equal("Alpha", h.Vm.CategoryField.SelectedItem?.Name);
    });

    [Fact]
    public Task Enter_WithoutNavigation_KeepsTypedTextAndClosesList() => UiTest.Run(async () =>
    {
        var h = await ShowAsync(Cat("Alpha"), Cat("Beta"));

        h.Type("Al");
        h.Enter();

        Assert.False(h.Combo.IsDropDownOpen);
        Assert.Equal("Al", h.Vm.CategoryField.Text);
        Assert.Null(h.Vm.CategoryField.SelectedItem);
    });

    [Fact]
    public Task Escape_ClosesTheListAndRestoresTypedText() => UiTest.Run(async () =>
    {
        var h = await ShowAsync(Cat("Alpha"), Cat("Beta long name"));

        h.Type("a");
        h.Down();
        h.Escape();

        Assert.False(h.Combo.IsDropDownOpen);
        Assert.Equal("a", h.Combo.Text);
        Assert.Equal("a", h.Vm.CategoryField.Text);
    });

    [Fact]
    public Task OpeningWithArrow_ShowsAllItems_WhenValueIsCommitted() => UiTest.Run(async () =>
    {
        var h = await ShowAsync(Cat("Alpha"), Cat("Beta"));

        h.Type("Al");
        h.Down();
        h.Enter();
        Assert.Equal("Alpha", h.Vm.CategoryField.Text);

        h.Down();

        Assert.True(h.Combo.IsDropDownOpen);
        Assert.Equal(2, h.Combo.ItemCount);
    });

    [Fact]
    public Task Escape_AfterHighlighting_KeepsTheCommittedSelection() => UiTest.Run(async () =>
    {
        var h = await ShowAsync(Cat("Alpha"), Cat("Beta long name"));

        h.Type("Al");
        h.Down();
        h.Enter();
        Assert.Equal("Alpha", h.Vm.CategoryField.SelectedItem?.Name);

        h.Down();
        h.Down();
        h.Escape();

        Assert.Equal("Alpha", h.Vm.CategoryField.SelectedItem?.Name);
        Assert.Equal("Alpha", h.Vm.CategoryField.Text);
    });

    [Fact]
    public Task Escape_AfterHighlighting_WithNothingCommitted_LeavesNothingSelected() => UiTest.Run(async () =>
    {
        var h = await ShowAsync(Cat("Alpha"), Cat("Beta long name"));

        h.Type("a");
        h.Down();
        h.Escape();

        Assert.Null(h.Vm.CategoryField.SelectedItem);
        Assert.Equal("a", h.Vm.CategoryField.Text);
    });

    private static bool ArchivedHintVisible(Harness h) =>
        h.View.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == "Archived category").IsEffectivelyVisible;

    [Fact]
    public Task ArchivedHint_StaysWhileHighlighting_AndGoesAfterCommittingAnotherCategory() => UiTest.Run(async () =>
    {
        var old = Cat("Old", archived: true);
        var h   = await ShowAsync(BuildTransaction(old.Id), Cat("Food"), old);
        Assert.Equal("Old", h.Vm.CategoryField.Text);
        Assert.True(ArchivedHintVisible(h));

        h.Press(Key.Up, PhysicalKey.ArrowUp);
        h.Press(Key.Up, PhysicalKey.ArrowUp);

        Assert.Equal("Old", h.Combo.Text);
        Assert.True(ArchivedHintVisible(h));

        h.Enter();

        Assert.Equal("Food", h.Vm.CategoryField.Text);
        Assert.False(ArchivedHintVisible(h));
    });

    [Fact]
    public Task EditedTransactionWithArchivedCategory_ShowsArchivedHint() => UiTest.Run(async () =>
    {
        var old = Cat("Old", archived: true);
        var h   = await ShowAsync(BuildTransaction(old.Id), Cat("Food"), old);

        var hint = h.View.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == "Archived category");

        Assert.True(hint.IsEffectivelyVisible);
        Assert.Equal("Old", h.Vm.CategoryField.SelectedItem?.Name);
    });

    [Fact]
    public Task EditedTransactionWithActiveCategory_HidesArchivedHint() => UiTest.Run(async () =>
    {
        var food = Cat("Food");
        var h    = await ShowAsync(BuildTransaction(food.Id), food, Cat("Old", archived: true));

        var hint = h.View.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == "Archived category");

        Assert.False(hint.IsEffectivelyVisible);
    });
}
