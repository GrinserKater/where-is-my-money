using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input.Platform;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.Controls;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;
using static WhereIsMyMoney.Desktop.Tests.LimitedListFieldsTests;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>
/// The tag field of the transaction dialog behaves like every limited field (#41): it stops at the limit (25), also when
/// pasting, and says so under the field; the maximum of 5 tags per transaction stays.
/// </summary>
public class LimitedTagFieldTests
{
    private const int Max = 25;   // written out here on purpose

    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };

    private sealed record Dialog(Window Window, AddEditTransactionViewModel Vm, TagsField View)
    {
        public SuggestionField Input => View.GetVisualDescendants().OfType<SuggestionField>().Single();
        public LimitedField Limited   => Input.GetVisualDescendants().OfType<LimitedField>().Single();
        public TextBox Box            => Input.ComboBox.GetVisualDescendants().OfType<TextBox>().First();
        public SuggestComboBox Combo  => Input.ComboBox;

        public TextBlock? Shown(string name) =>
            View.GetVisualDescendants().OfType<TextBlock>().SingleOrDefault(t => t.Name == name && t.IsEffectivelyVisible);
    }

    private static async Task<Dialog> OpenAsync(params string[] existingTags)
    {
        var vm = new AddEditTransactionViewModel(
            Guid.NewGuid(), "EUR", () => { }, new FakeTransactionAgent(), new FakeCurrencyAgent([Eur]),
            tagAgent: new FakeTagAgent(existingTags.Select(n => new Tag { Id = Guid.CreateVersion7(), Name = n }).ToList()));
        await vm.LoadAsync();
        vm.IsDetailsExpanded = true;

        var view   = new AddEditTransactionView { DataContext = vm };
        var window = new Window { Content = view, Width = 600, Height = 1100 };
        window.Show();
        Flush();
        return new Dialog(window, vm, view.GetVisualDescendants().OfType<TagsField>().Single());
    }

    private static void Type(Dialog d, string text)
    {
        d.Box.Focus();
        d.Box.CaretIndex = d.Box.Text?.Length ?? 0;
        Flush();
        foreach (var c in text)
            d.Window.KeyTextInput(c.ToString());
        Flush();
        Flush();
    }

    private static string? LimitMessage(Dialog d) =>
        d.Limited.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "LimitMessage") is { IsEffectivelyVisible: true } m ? m.Text : null;

    [Fact]
    public Task TheTagField_HasTheLimit() => UiTest.Run(async () =>
    {
        var d = await OpenAsync();

        Assert.Equal(Max, d.Limited.MaxLength);
        Assert.Equal(Max, d.Box.MaxLength);
    });

    [Fact]
    public Task Typing_StopsAtTheLimit_AndTheMessageSaysSo() => UiTest.Run(async () =>
    {
        var d = await OpenAsync();

        Type(d, new string('x', Max + 20));

        Assert.Equal(Max, d.Vm.TagsField.Input.Text.Length);
        Assert.Equal(Message(Max), LimitMessage(d));
    });

    [Fact]
    public Task Pasting_IsCutAtTheLimit_AndTheMessageSaysSo() => UiTest.Run(async () =>
    {
        var d = await OpenAsync();
        await d.Window.Clipboard!.SetTextAsync(new string('p', Max + 30));
        d.Box.Focus();
        Flush();

        d.Box.Paste();
        Flush();

        Assert.Equal(Max, d.Vm.TagsField.Input.Text.Length);
        Assert.Equal(Message(Max), LimitMessage(d));
    });

    [Fact]
    public Task NoMessage_WhileTheTextIsShorter() => UiTest.Run(async () =>
    {
        var d = await OpenAsync();

        Type(d, new string('x', Max - 1));

        Assert.Equal(Max - 1, d.Vm.TagsField.Input.Text.Length);
        Assert.Null(LimitMessage(d));
    });

    [Fact]
    public Task TheMessage_GoesWhenTheTagIsAdded() => UiTest.Run(async () =>
    {
        var d = await OpenAsync();
        Type(d, new string('x', Max));
        Assert.NotNull(LimitMessage(d));

        d.Vm.TagsField.Commit();
        Flush();

        Assert.Single(d.Vm.TagsField.Chips);
        Assert.Null(LimitMessage(d));
    });

    [Fact]
    public Task TheMessage_IsRightUnderTheField() => UiTest.Run(async () =>
    {
        var d = await OpenAsync();
        Type(d, new string('x', Max));

        var message = d.Limited.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "LimitMessage");
        Assert.InRange(Top(message, d.View) - Bottom(d.Input.ComboBox, d.View), 0, 8);
        Assert.Equal(Left(d.Input.ComboBox, d.View), Left(message, d.View), 1);
    });

    [Fact]
    public Task TheError_IsUnderTheMessageAboutTheLimit_WithoutOverlapping() => UiTest.Run(async () =>
    {
        var d = await OpenAsync();
        Type(d, new string('x', Max));
        d.Vm.TagsField.Commit();                       // adds the tag
        Type(d, new string('x', Max));
        d.Vm.TagsField.Commit();                       // the same name again: "already added", the text stays
        Flush();

        var message = d.Limited.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "LimitMessage");
        var error   = d.Shown("MessageBlock");

        Assert.True(message.IsEffectivelyVisible);
        Assert.Equal("This tag is already added.", error?.Text);
        Assert.InRange(Top(error!, d.View) - Bottom(message, d.View), 0, 20);
    });

    [Fact]
    public Task TheMaximumOfFiveTags_Stays() => UiTest.Run(async () =>
    {
        var d = await OpenAsync();
        for (var i = 1; i <= 5; i++)
        {
            Type(d, $"tag{i}");
            d.Vm.TagsField.Commit();
        }
        Flush();

        Assert.Equal(5, d.Vm.TagsField.Chips.Count);
        Assert.False(d.Input.IsEnabled);
        Assert.NotNull(d.Shown("FullNoteBlock"));
        Assert.Null(LimitMessage(d));
    });

    // ── Picking from the list ───────────────────────────────────────────────────

    private static void FlushAll()
    {
        for (var i = 0; i < 6; i++) Flush();   // the field posts its work in several hops
    }

    /// <summary>Opens the list, picks the first entry the way a click does (the entry is chosen, then the list closes).</summary>
    private static void PickFirst(Dialog d)
    {
        d.Combo.IsDropDownOpen = true;
        FlushAll();
        d.Combo.SelectedItem = d.Vm.TagsField.Input.Items.First();
        d.Combo.IsDropDownOpen = false;
        FlushAll();
    }

    private static Button? ClearButton(Dialog d) =>
        d.Input.GetVisualDescendants().OfType<Button>().SingleOrDefault(b => b.IsEffectivelyVisible && b.Command == d.Vm.TagsField.Input.ClearCommand);

    [Fact]
    public Task AfterAPick_TheListIsClosed_AndTheFieldIsEmpty_ForEveryTag() => UiTest.Run(async () =>
    {
        var d = await OpenAsync("t1", "t2", "t3", "t4", "t5", "t6");

        for (var n = 1; n <= Transaction.MaxTags; n++)
        {
            PickFirst(d);

            Assert.Equal(n, d.Vm.TagsField.Chips.Count);
            Assert.False(d.Combo.IsDropDownOpen, $"the list is open after tag {n}");
            Assert.Equal("", d.Vm.TagsField.Input.Text);
            Assert.Null(ClearButton(d));
            Assert.Null(d.Vm.TagsField.Message);
        }
    });

    [Fact]
    public Task AfterTheLastTag_TheFieldIsDisabled_Empty_WithoutAMessageOrAClearButton() => UiTest.Run(async () =>
    {
        var d = await OpenAsync("t1", "t2", "t3", "t4", "t5", "t6");
        for (var n = 1; n <= Transaction.MaxTags; n++)
            PickFirst(d);

        Assert.True(d.Vm.TagsField.IsFull);
        Assert.False(d.Input.IsEnabled);
        Assert.False(d.Combo.IsDropDownOpen);
        Assert.Equal("", d.Box.Text ?? "");
        Assert.Null(ClearButton(d));
        Assert.Null(d.Shown("MessageBlock"));
        Assert.NotNull(d.Shown("FullNoteBlock"));
    });

    [Fact]
    public Task AddingATagInCode_ClosesAnOpenList() => UiTest.Run(async () =>
    {
        var d = await OpenAsync("holiday", "work");
        d.Combo.IsDropDownOpen = true;
        FlushAll();
        Assert.True(d.Vm.TagsField.Input.IsDropDownOpen);

        d.Vm.TagsField.Input.Text = "brand new";
        d.Vm.TagsField.Commit();
        FlushAll();

        Assert.False(d.Combo.IsDropDownOpen);
        Assert.False(d.Vm.TagsField.Input.IsDropDownOpen);
        Assert.Single(d.Vm.TagsField.Chips);
    });

    [Fact]
    public Task Typing_StillOpensTheList_ForWhatMatches() => UiTest.Run(async () =>
    {
        var d = await OpenAsync("holiday", "work");

        Type(d, "ho");
        FlushAll();

        Assert.True(d.Combo.IsDropDownOpen);
        Assert.Equal(["holiday"], d.Vm.TagsField.Input.Items.Select(i => i.Name));
    });
}
