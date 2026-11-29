using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.Controls;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>
/// A text field with a limit (#41): the text cannot get longer than the limit (typing and pasting), and a message under the
/// field says so, as soon as the limit is reached.
/// </summary>
public class LimitedFieldTests
{
    private static string Message(int max)        => $"Max {max} chars. Longer text will be cut.";
    private static string Message(int max, int n) => $"Max {max} chars (now {n}). Longer text will be cut.";

    private static void Flush() => Dispatcher.UIThread.RunJobs();

    private static TextBlock MessageOf(Control root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "LimitMessage");

    private static string? ShownMessage(Control root) =>
        MessageOf(root) is { IsEffectivelyVisible: true } m ? m.Text : null;

    private static void Type(Window window, TextBox box, string text)
    {
        box.Focus();
        box.CaretIndex = box.Text?.Length ?? 0;
        Flush();
        foreach (var c in text)
            window.KeyTextInput(c.ToString());
        Flush();
    }

    private static (Window Window, LimitedField Field, TextBox Box) Show(int max, string? text = null)
    {
        var box    = new TextBox { Text = text };
        var field  = new LimitedField { MaxLength = max, Content = box };
        var window = new Window { Content = new StackPanel { Children = { field } }, Width = 600, Height = 300 };   // as tall as its content
        window.Show();
        Flush();
        return (window, field, box);
    }

    // ── The field itself ────────────────────────────────────────────────────────

    [Theory]
    [InlineData(5)]
    [InlineData(25)]
    [InlineData(256)]
    public Task TheBoxInsideIsLimited_ToTheMaxLength(int max) => UiTest.Run(() =>
    {
        var (_, _, box) = Show(max);

        Assert.Equal(max, box.MaxLength);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Typing_StopsAtTheLimit() => UiTest.Run(() =>
    {
        var (window, _, box) = Show(5);

        Type(window, box, "abcdefgh");

        Assert.Equal("abcde", box.Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Pasting_IsCutAtTheLimit() => UiTest.Run(async () =>
    {
        var (window, _, box) = Show(5, "ab");
        await window.Clipboard!.SetTextAsync("123456789");
        box.Focus();
        box.CaretIndex = 2;
        Flush();

        box.Paste();
        for (var i = 0; i < 50 && box.Text!.Length < 5; i++)
        {
            await Task.Delay(20);
            Flush();
        }

        Assert.Equal("ab123", box.Text);
    });

    [Fact]
    public Task TheMessage_IsHidden_WhileTheTextIsShorterThanTheLimit() => UiTest.Run(() =>
    {
        var (window, field, box) = Show(5);

        Assert.Null(ShownMessage(field));
        Type(window, box, "abcd");
        Assert.Null(ShownMessage(field));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheMessage_AppearsWhenTheLimitIsReached_AndSaysWhatHappens() => UiTest.Run(() =>
    {
        var (window, field, box) = Show(5);

        Type(window, box, "abcde");

        Assert.Equal(Message(5), ShownMessage(field));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheMessage_StaysWhenMoreIsTyped_AndGoesWhenTheTextGetsShorter() => UiTest.Run(() =>
    {
        var (window, field, box) = Show(5);

        Type(window, box, "abcdefg");
        Assert.Equal("abcde", box.Text);
        Assert.Equal(Message(5), ShownMessage(field));

        box.Text = "abcd";
        Flush();
        Assert.Null(ShownMessage(field));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheMessage_IsThere_WhenTheTextOfExactlyTheLimitIsShown() => UiTest.Run(() =>
    {
        var (_, field, _) = Show(5, "abcde");

        Assert.Equal(Message(5), ShownMessage(field));
        return Task.CompletedTask;
    });

    [Fact]
    public Task AnEmptyField_ShowsNoMessage() => UiTest.Run(() =>
    {
        var (_, field, box) = Show(5);

        Assert.Null(ShownMessage(field));
        box.Text = null;
        Flush();
        Assert.Null(ShownMessage(field));
        return Task.CompletedTask;
    });

    [Fact]
    public Task AText_LongerThanTheLimit_IsShownInFull_AndTheMessageSaysHowLongItIs() => UiTest.Run(() =>
    {
        var (_, field, box) = Show(5, "abcdefghij");

        Assert.Equal("abcdefghij", box.Text);   // opening a transaction never changes what is stored
        Assert.Equal(Message(5, 10), ShownMessage(field));
        return Task.CompletedTask;
    });

    [Fact]
    public Task AText_LongerThanTheLimit_KeepsTheMessage_WhileItIsShortened_UntilItFits() => UiTest.Run(() =>
    {
        var (window, field, box) = Show(5, "abcdefghij");

        box.Focus();
        box.CaretIndex = 10;
        Flush();
        window.KeyPress(Avalonia.Input.Key.Back, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.Backspace, null);
        window.KeyRelease(Avalonia.Input.Key.Back, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.Backspace, null);
        Flush();
        Assert.Equal("abcdefghi", box.Text);
        Assert.Equal(Message(5, 9), ShownMessage(field));

        box.Text = "abcdef";
        Flush();
        Assert.Equal(Message(5, 6), ShownMessage(field));

        box.Text = "abcd";
        Flush();
        Assert.Null(ShownMessage(field));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheMessage_FollowsATextSetAfterTheFieldWasShown() => UiTest.Run(() =>
    {
        var (_, field, box) = Show(5);

        box.Text = "abcdefgh";
        Flush();

        Assert.Equal(Message(5, 8), ShownMessage(field));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheMessage_TakesNoRoomWhileItIsHidden() => UiTest.Run(() =>
    {
        var (_, field, box) = Show(5);
        var without = field.Bounds.Height;

        box.Text = "abcde";
        Flush();
        var with = field.Bounds.Height;

        Assert.True(with > without, $"{with} vs {without}");
        Assert.Equal(box.Bounds.Height, without, 1);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheMessage_IsAWarning_NotAnError() => UiTest.Run(() =>
    {
        var (_, field, _) = Show(5, "abcde");

        var brush = Assert.IsAssignableFrom<ISolidColorBrush>(MessageOf(field).Foreground);
        Assert.Equal(Color.Parse("#FFB74D"), brush.Color);
        Assert.Equal(12, MessageOf(field).FontSize);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ChangingTheMaxLength_AppliesToTheBoxAndTheMessage() => UiTest.Run(() =>
    {
        var (_, field, box) = Show(10, "abcde");
        Assert.Null(ShownMessage(field));

        field.MaxLength = 5;
        Flush();

        Assert.Equal(5, box.MaxLength);
        Assert.Equal(Message(5), ShownMessage(field));
        return Task.CompletedTask;
    });

    [Fact]
    public Task NoLimit_MeansNoMessageAndNoLimitOnTheBox() => UiTest.Run(() =>
    {
        var (_, field, box) = Show(0, "abcdefghij");

        Assert.Equal(0, box.MaxLength);
        Assert.Null(ShownMessage(field));
        return Task.CompletedTask;
    });

    [Fact]
    public Task AnyContent_WithATextBoxInside_IsLimited() => UiTest.Run(() =>
    {
        // the fields that are made of several controls (the category, the tags) have their text box somewhere inside
        var box    = new TextBox();
        var inner  = new StackPanel { Children = { new TextBlock { Text = "label" }, new Border { Child = box } } };
        var field  = new LimitedField { MaxLength = 5, Content = inner };
        var window = new Window { Content = field, Width = 600, Height = 300 };
        window.Show();
        Flush();

        Assert.Equal(5, box.MaxLength);
        Type(window, box, "abcdefgh");
        Assert.Equal("abcde", box.Text);
        Assert.Equal(Message(5), ShownMessage(field));
        return Task.CompletedTask;
    });

    [Fact]
    public Task WhenTheContentIsReplaced_TheNewBoxIsLimited_AndTheOldOneIsLetGo() => UiTest.Run(() =>
    {
        var (window, field, first) = Show(5, "abcde");
        Assert.Equal(Message(5), ShownMessage(field));

        var second = new TextBox { Text = "ab" };
        field.Content = second;
        Flush();

        Assert.Equal(5, second.MaxLength);
        Assert.Null(ShownMessage(field));
        first.Text = "abcdefgh";   // no longer ours
        Flush();
        Assert.Null(ShownMessage(field));
        Type(window, second, "cdefg");
        Assert.Equal("abcde", second.Text);
        Assert.Equal(Message(5), ShownMessage(field));
        return Task.CompletedTask;
    });

    [Fact]
    public Task WhenTheContentHasNoBoxAnyMore_TheMessageGoes() => UiTest.Run(() =>
    {
        var (_, field, _) = Show(5, "abcde");
        Assert.NotNull(ShownMessage(field));

        field.Content = new TextBlock { Text = "no text box here" };
        Flush();

        Assert.Null(ShownMessage(field));
        return Task.CompletedTask;
    });

    [Fact]
    public Task ABoxThatIsBuiltLater_IsLimitedAsSoonAsItExists() => UiTest.Run(() =>
    {
        // a field made of a template (a combo box, a user control) has its text box only once the template has been applied
        var host   = new ContentControl();
        var field  = new LimitedField { MaxLength = 5, Content = host };
        var window = new Window { Content = field, Width = 600, Height = 300 };
        window.Show();
        Flush();

        var box = new TextBox();
        host.Content = box;
        Flush();
        Flush();

        Assert.Equal(5, box.MaxLength);
        return Task.CompletedTask;
    });

    // ── The Add/Edit transaction dialog ─────────────────────────────────────────

    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };

    private sealed record Dialog(Window Window, AddEditTransactionView View, AddEditTransactionViewModel Vm, FakeTransactionAgent Transactions)
    {
        public LimitedField Field(string name) => View.GetVisualDescendants().OfType<LimitedField>().Single(f => f.Name == name);
        public TextBox Box(string name) => Field(name).GetVisualDescendants().OfType<TextBox>().First();
    }

    private static Transaction Stored(string? description = null, string? note = null) => new()
    {
        Id = Guid.NewGuid(), AccountId = Guid.NewGuid(), Type = TransactionType.Expense,
        Amount = 100m, ConvertedAmount = 100m, Currency = Eur, AccountCurrencyCode = "EUR", ExchangeRate = 1m, IsDebit = true,
        Description = description, Note = note,
        TransactionDate = new DateTimeOffset(2026, 11, 1, 10, 30, 0, TimeSpan.Zero),
        CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow,
    };

    private static async Task<Dialog> OpenAsync(Transaction? edit = null)
    {
        var transactions = new FakeTransactionAgent();
        var vm = new AddEditTransactionViewModel(
            edit?.AccountId ?? Guid.NewGuid(), "EUR", () => { }, transactions, new FakeCurrencyAgent([Eur]),
            new FakeCategoryAgent([]), editTransaction: edit, counterpartyAgent: new FakeCounterpartyAgent([]),
            tagAgent: new FakeTagAgent([]));
        await vm.LoadAsync();
        vm.IsDetailsExpanded = true;

        var view   = new AddEditTransactionView { DataContext = vm };
        var window = new Window { Content = view, Width = 600, Height = 1100 };
        window.Show();
        Flush();
        return new Dialog(window, view, vm, transactions);
    }

    // the two limited fields of the dialog: the name of the field, its limit (written out here on purpose) and the property it edits
    public static TheoryData<string, int> DialogFields => new()
    {
        { "DescriptionField", 256 },
        { "NoteField",        512 },
    };

    private static string TextOf(AddEditTransactionViewModel vm, string field) => (field == "DescriptionField" ? vm.Description : vm.Note) ?? "";

    private static void SetText(AddEditTransactionViewModel vm, string field, string text)
    {
        if (field == "DescriptionField") vm.Description = text; else vm.Note = text;
    }

    [Theory]
    [MemberData(nameof(DialogFields))]
    public Task TheField_HasItsLimit(string field, int max) => UiTest.Run(async () =>
    {
        var d = await OpenAsync();

        Assert.Equal(max, d.Field(field).MaxLength);
        Assert.Equal(max, d.Box(field).MaxLength);
    });

    [Theory]
    [MemberData(nameof(DialogFields))]
    public Task Typing_StopsAtTheLimit_AndTheMessageSaysSo(string field, int max) => UiTest.Run(async () =>
    {
        var d = await OpenAsync();

        Type(d.Window, d.Box(field), new string('x', max + 20));

        Assert.Equal(max, TextOf(d.Vm, field).Length);
        Assert.Equal(Message(max), ShownMessage(d.Field(field)));
    });

    [Theory]
    [MemberData(nameof(DialogFields))]
    public Task NoMessage_WhileTheTextIsShorter(string field, int max) => UiTest.Run(async () =>
    {
        var d = await OpenAsync();

        Type(d.Window, d.Box(field), new string('x', max - 1));

        Assert.Null(ShownMessage(d.Field(field)));
    });

    [Theory]
    [MemberData(nameof(DialogFields))]
    public Task TheMessage_GoesWhenTheTextGetsShorter(string field, int max) => UiTest.Run(async () =>
    {
        var d = await OpenAsync();
        Type(d.Window, d.Box(field), new string('x', max));
        Assert.NotNull(ShownMessage(d.Field(field)));

        SetText(d.Vm, field, new string('x', max - 1));
        Flush();

        Assert.Null(ShownMessage(d.Field(field)));
    });

    [Theory]
    [MemberData(nameof(DialogFields))]
    public Task AStoredTextLongerThanTheLimit_OpensInFull_WithTheMessage(string field, int max) => UiTest.Run(async () =>
    {
        var longText = new string('y', max + 44);
        var d = await OpenAsync(field == "DescriptionField" ? Stored(description: longText) : Stored(note: longText));

        Assert.Equal(longText, TextOf(d.Vm, field));
        Assert.Equal(longText, d.Box(field).Text);
        Assert.Equal(Message(max, max + 44), ShownMessage(d.Field(field)));
    });

    [Fact]
    public Task TheTwoFields_ShowTheirOwnMessages() => UiTest.Run(async () =>
    {
        var d = await OpenAsync();

        Type(d.Window, d.Box("DescriptionField"), new string('x', 256));

        Assert.Equal(Message(256), ShownMessage(d.Field("DescriptionField")));
        Assert.Null(ShownMessage(d.Field("NoteField")));
    });

    // ── Saving: a text that is too long is cut (stored text longer than the limit) ──

    private static string Long(char c, int length) => new(c, length);

    [Fact]
    public Task Save_CutsTheDescriptionAndTheNote_OfANewTransaction() => UiTest.Run(async () =>
    {
        var d = await OpenAsync();
        d.Vm.AmountText   = "10.00";
        d.Vm.Description  = Long('d', 300);
        d.Vm.Note         = Long('n', 600);

        await d.Vm.SaveCommand.ExecuteAsync(null);

        var saved = Assert.Single(d.Transactions.Added);
        Assert.Equal(Long('d', 256), saved.Description);
        Assert.Equal(Long('n', 512), saved.Note);
    });

    [Fact]
    public Task Save_CutsAStoredTextThatWasLongerThanTheLimit_OnAnEditedTransaction() => UiTest.Run(async () =>
    {
        var d = await OpenAsync(Stored(Long('d', 400), Long('n', 1000)));
        d.Vm.SelectedType = TransactionType.Income;   // something to save

        await d.Vm.SaveCommand.ExecuteAsync(null);

        var saved = Assert.Single(d.Transactions.Updated);
        Assert.Equal(256, saved.Description!.Length);
        Assert.Equal(512, saved.Note!.Length);
    });

    [Fact]
    public Task Save_LeavesATextWithinTheLimits_AsItIs() => UiTest.Run(async () =>
    {
        var d = await OpenAsync();
        d.Vm.AmountText  = "10.00";
        d.Vm.Description = Long('d', 256);
        d.Vm.Note        = Long('n', 512);

        await d.Vm.SaveCommand.ExecuteAsync(null);

        var saved = Assert.Single(d.Transactions.Added);
        Assert.Equal(Long('d', 256), saved.Description);
        Assert.Equal(Long('n', 512), saved.Note);
    });

    [Fact]
    public Task Save_TrimsFirst_ThenCuts() => UiTest.Run(async () =>
    {
        var d = await OpenAsync();
        d.Vm.AmountText  = "10.00";
        d.Vm.Description = "   " + Long('d', 256) + "   ";   // 262 characters, 256 of them without the spaces

        await d.Vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal(Long('d', 256), Assert.Single(d.Transactions.Added).Description);
    });

    [Fact]
    public Task Save_StoresNothing_ForATextOfSpacesOnly() => UiTest.Run(async () =>
    {
        var d = await OpenAsync();
        d.Vm.AmountText  = "10.00";
        d.Vm.Description = "     ";
        d.Vm.Note        = "  ";

        await d.Vm.SaveCommand.ExecuteAsync(null);

        var saved = Assert.Single(d.Transactions.Added);
        Assert.Null(saved.Description);
        Assert.Null(saved.Note);
    });

    [Fact]
    public Task Save_DoesNotSplitAnEmoji_WhenCutting() => UiTest.Run(async () =>
    {
        var d = await OpenAsync();
        d.Vm.AmountText  = "10.00";
        d.Vm.Description = Long('d', 255) + "😀" + "tail";   // the emoji (2 UTF-16 units) would straddle the limit

        await d.Vm.SaveCommand.ExecuteAsync(null);

        var description = Assert.Single(d.Transactions.Added).Description!;
        Assert.Equal(Long('d', 255), description);
        Assert.False(char.IsHighSurrogate(description[^1]));
    });

    [Fact]
    public Task Save_DoesNotLeaveSpacesAtTheCut() => UiTest.Run(async () =>
    {
        var d = await OpenAsync();
        d.Vm.AmountText  = "10.00";
        d.Vm.Description = Long('d', 255) + "  tail";   // the cut falls right after the spaces

        await d.Vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal(Long('d', 255), Assert.Single(d.Transactions.Added).Description);
    });

    [Fact]
    public Task Save_CutsAlsoBothLegsOfATransfer() => UiTest.Run(async () =>
    {
        var main    = new AccountPickerItem(Guid.Parse("00000000-0000-0000-0000-000000000001"), "Main", "EUR");
        var savings = new AccountPickerItem(Guid.Parse("00000000-0000-0000-0000-000000000002"), "Savings", "EUR");
        var transactions = new FakeTransactionAgent();
        var vm = new AddEditTransactionViewModel(
            main.Id, "EUR", () => { }, transactions, new FakeCurrencyAgent([Eur]), accountsProvider: () => [main, savings]);
        await vm.LoadAsync();
        vm.SelectTransferCommand.Execute(null);
        vm.TargetAccount = savings;
        vm.AmountText    = "10";
        vm.Description   = Long('d', 300);
        vm.Note          = Long('n', 600);

        await vm.SaveCommand.ExecuteAsync(null);

        var (debit, credit) = Assert.Single(transactions.AddedTransfers);
        Assert.Equal(Long('d', 256), debit.Description);
        Assert.Equal(Long('n', 512), debit.Note);
        Assert.Equal(Long('d', 256), credit.Description);
        Assert.Equal(Long('n', 512), credit.Note);
    });
}
