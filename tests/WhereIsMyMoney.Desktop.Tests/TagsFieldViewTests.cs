using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.Controls;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;

namespace WhereIsMyMoney.Desktop.Tests;

public class TagsFieldViewTests
{
    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };

    private static Tag T(string name, bool archived = false) => new()
    {
        Id = Guid.CreateVersion7(), Name = name, IsArchived = archived,
    };

    private sealed record Harness(Window Window, AddEditTransactionView View, AddEditTransactionViewModel Vm)
    {
        public TagsField Field => View.FindControl<TagsField>("TagsFieldView")!;
        public SuggestComboBox Box => Field.ComboBox;
        public TagsFieldViewModel Tags => Vm.TagsField;

        public void Flush() => Dispatcher.UIThread.RunJobs();

        public bool HasText(string text) =>
            Field.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == text && t.IsEffectivelyVisible);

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

        public void ClickRemove(TagChipViewModel chip)
        {
            var button = Field.GetVisualDescendants().OfType<Button>().Single(b => ReferenceEquals(b.Command, chip.RemoveCommand));
            button.BringIntoView();
            Flush();
            var point  = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), Window)!.Value;
            Window.MouseDown(point, MouseButton.Left);
            Window.MouseUp(point, MouseButton.Left);
            Flush();
        }
    }

    private static async Task<Harness> ShowAsync(Transaction? edit, params Tag[] tags)
    {
        var vm = new AddEditTransactionViewModel(
            Guid.NewGuid(), "EUR", () => { }, new FakeTransactionAgent(),
            new FakeCurrencyAgent([Eur]), editTransaction: edit, tagAgent: new FakeTagAgent(tags));
        await vm.LoadAsync();
        vm.IsDetailsExpanded = true;

        var view   = new AddEditTransactionView { DataContext = vm };
        var window = new Window { Content = view, Width = 600, Height = 1000 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var harness = new Harness(window, view, vm);
        harness.Box.Focus();
        harness.Flush();
        return harness;
    }

    private static Transaction Tx(params Tag[] tags) => new()
    {
        Id = Guid.NewGuid(), AccountId = Guid.NewGuid(), Type = TransactionType.Expense,
        Amount = 10m, ConvertedAmount = 10m, Currency = Eur, AccountCurrencyCode = "EUR",
        ExchangeRate = 1m, IsDebit = true, TagIds = tags.Select(t => t.Id).ToList(),
        TransactionDate = new DateTimeOffset(2026, 11, 1, 10, 30, 0, TimeSpan.Zero),
        CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow,
    };

    [Fact]
    public Task Edit_ShowsChipsWithArchivedMarker_AndTheCount() => UiTest.Run(async () =>
    {
        var holiday = T("holiday"); var old = T("old", archived: true);
        var h = await ShowAsync(Tx(holiday, old), holiday, old, T("work"));

        Assert.True(h.HasText("holiday"));
        Assert.True(h.HasText("old"));
        Assert.True(h.HasText("(archived)"));
        Assert.True(h.HasText("2/5"));
        Assert.True(h.HasText("TAGS"));
    });

    [Fact]
    public Task HighlightingASuggestionAndPressingEnter_AddsTheTag_AndEmptiesTheBox() => UiTest.Run(async () =>
    {
        var h = await ShowAsync(null, T("holiday"), T("work"));

        h.Type("Ho");
        Assert.True(h.Box.IsDropDownOpen);
        h.Down();
        h.Enter();

        Assert.Equal(["holiday"], h.Tags.Chips.Select(c => c.Name));
        Assert.Equal(string.Empty, h.Tags.Input.Text);
        Assert.False(h.Box.IsDropDownOpen);
        Assert.True(h.HasText("1/5"));
    });

    [Fact]
    public Task EnterOnATypedNameWithNoSuggestions_AddsANewTag() => UiTest.Run(async () =>
    {
        var h = await ShowAsync(null, T("holiday"));

        h.Type("Kiosk");
        h.Enter();

        var chip = Assert.Single(h.Tags.Chips);
        Assert.Equal("Kiosk", chip.Name);
        Assert.True(chip.IsNew);
        Assert.Equal(string.Empty, h.Tags.Input.Text);
    });

    [Fact]
    public Task EnterWithTheListOpenButNothingHighlighted_AddsTheTypedTextAsANewTag() => UiTest.Run(async () =>
    {
        var h = await ShowAsync(null, T("holiday"));

        h.Type("Ho");
        Assert.True(h.Box.IsDropDownOpen);
        h.Enter();

        var chip = Assert.Single(h.Tags.Chips);
        Assert.Equal("Ho", chip.Name);
        Assert.True(chip.IsNew);
    });

    [Fact]
    public Task ArrowPreview_DoesNotAddATag() => UiTest.Run(async () =>
    {
        var h = await ShowAsync(null, T("holiday"), T("work"));

        h.Type("o");
        h.Down();
        h.Down();
        Assert.Empty(h.Tags.Chips);

        h.Escape();
        Assert.Empty(h.Tags.Chips);
        Assert.Equal("o", h.Tags.Input.Text);
    });

    [Fact]
    public Task TypingTheFullNameOfATag_DoesNotAddItUntilEnter() => UiTest.Run(async () =>
    {
        var h = await ShowAsync(null, T("holiday"));

        h.Type("holiday");
        h.Flush();
        Assert.Empty(h.Tags.Chips);

        h.Enter();
        Assert.Equal(["holiday"], h.Tags.Chips.Select(c => c.Name));
    });

    [Fact]
    public Task TypingTheFullNameInAnotherCase_DoesNotAddItUntilEnter() => UiTest.Run(async () =>
    {
        var h = await ShowAsync(null, T("holiday"));

        h.Type("HOLIDAY");
        h.Flush();
        Assert.Empty(h.Tags.Chips);

        h.Enter();
        Assert.Equal(["holiday"], h.Tags.Chips.Select(c => c.Name));
    });

    [Fact]
    public Task PickingASuggestion_WithoutTheKeyboard_AddsTheTag() => UiTest.Run(async () =>
    {
        var h = await ShowAsync(null, T("holiday"), T("work"));
        h.Type("wo");
        Assert.True(h.Box.IsDropDownOpen);

        // The same path a mouse click on a suggestion takes: the selected item changes while no key navigation is going on.
        h.Box.SelectedItem = h.Tags.Input.Items.Single(i => i.Name == "work");
        h.Flush();

        Assert.Equal(["work"], h.Tags.Chips.Select(c => c.Name));
        Assert.Equal(string.Empty, h.Tags.Input.Text);
    });

    [Fact]
    public Task TheRemoveButtonOfAChip_RemovesIt() => UiTest.Run(async () =>
    {
        var holiday = T("holiday"); var work = T("work");
        var h = await ShowAsync(Tx(holiday, work), holiday, work);

        h.ClickRemove(h.Tags.Chips.Single(c => c.Name == "holiday"));

        Assert.Equal(["work"], h.Tags.Chips.Select(c => c.Name));
        Assert.True(h.HasText("1/5"));
        Assert.False(h.HasText("holiday"));
    });

    [Fact]
    public Task WithFiveTags_TheBoxIsDisabled_AndANoteIsShown_UntilATagIsRemoved() => UiTest.Run(async () =>
    {
        var tags = Enumerable.Range(0, 6).Select(i => T($"tag{i}")).ToArray();
        var h = await ShowAsync(Tx(tags.Take(5).ToArray()), tags);

        Assert.False(h.Box.IsEffectivelyEnabled);
        Assert.True(h.HasText("Maximum of 5 tags."));
        Assert.True(h.HasText("5/5"));

        h.ClickRemove(h.Tags.Chips.First());

        Assert.True(h.Box.IsEffectivelyEnabled);
        Assert.False(h.HasText("Maximum of 5 tags."));
        Assert.True(h.HasText("4/5"));
    });

    [Fact]
    public Task AddingTheFifthTag_DisablesTheBox() => UiTest.Run(async () =>
    {
        var tags = Enumerable.Range(0, 5).Select(i => T($"tag{i}")).ToArray();
        var h = await ShowAsync(Tx(tags.Take(4).ToArray()), tags);
        Assert.True(h.Box.IsEffectivelyEnabled);

        h.Type("tag4");
        h.Enter();

        Assert.Equal(5, h.Tags.Chips.Count);
        Assert.False(h.Box.IsEffectivelyEnabled);
    });

    [Fact]
    public Task AnArchivedTagName_ShowsTheHintUnderTheBox_AndKeepsTheText() => UiTest.Run(async () =>
    {
        var h = await ShowAsync(null, T("holiday"), T("old", archived: true));

        h.Type("old");
        h.Enter();

        Assert.True(h.HasText("A tag named \"old\" is archived. Restore it in Tags first."));
        Assert.Empty(h.Tags.Chips);
        Assert.Equal("old", h.Tags.Input.Text);

        h.Type("e");
        Assert.False(h.HasText("A tag named \"old\" is archived. Restore it in Tags first."));
    });

    [Fact]
    public Task EnterInTheTagBox_DoesNotChangeTheCategoryOrCounterpartyFields() => UiTest.Run(async () =>
    {
        var h = await ShowAsync(null, T("holiday"));

        h.Type("Kiosk");
        h.Enter();

        Assert.Equal(string.Empty, h.Vm.CategoryField.Text);
        Assert.Equal(string.Empty, h.Vm.CounterpartyField.Text);
    });
}
