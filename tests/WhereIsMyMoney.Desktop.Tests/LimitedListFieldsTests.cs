using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.Controls;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>
/// The limited fields of the category and the payee/payer boxes of the transaction dialog, and of the name boxes of the
/// Categories, Payees, Payers and Tags windows (#41): the same behaviour as every limited field. In the windows the message
/// is shown on the line under the list, where the errors are.
/// </summary>
public class LimitedListFieldsTests
{
    internal static string Message(int max)        => $"Max {max} chars. Longer text will be cut.";
    internal static string Message(int max, int n) => $"Max {max} chars (now {n}). Longer text will be cut.";

    internal static void Flush() => Dispatcher.UIThread.RunJobs();

    internal static void Type(Window window, TextBox box, string text)
    {
        box.Focus();
        box.CaretIndex = box.Text?.Length ?? 0;
        Flush();
        foreach (var c in text)
            window.KeyTextInput(c.ToString());
        Flush();
        Flush();
    }

    private static string? ShownMessage(Control root) =>
        root.GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.IsEffectivelyVisible && t.Text is { } text && text.StartsWith("Max ", StringComparison.Ordinal))
            .Select(t => t.Text).SingleOrDefault();

    // ── The message and the cut ─────────────────────────────────────────────────

    [Theory]
    [InlineData(0, 5, null)]
    [InlineData(4, 5, null)]
    [InlineData(5, 5, "Max 5 chars. Longer text will be cut.")]
    [InlineData(6, 5, "Max 5 chars (now 6). Longer text will be cut.")]
    [InlineData(400, 256, "Max 256 chars (now 400). Longer text will be cut.")]
    [InlineData(10, 0, null)]
    public void TheMessage_ForALengthAndALimit(int length, int max, string? expected) =>
        Assert.Equal(expected, FieldLimit.Message(length, max));

    [Theory]
    [InlineData("abcdef", 3, "abc")]
    [InlineData("abc", 3, "abc")]
    [InlineData("ab", 3, "ab")]
    [InlineData("ab ", 3, "ab ")]        // what fits is left as it is
    [InlineData("ab  cd", 3, "ab")]      // no spaces are left at the cut
    [InlineData("aa😀bb", 3, "aa")]      // an emoji is never cut in two
    [InlineData("aa😀bb", 4, "aa😀")]
    [InlineData("abcdef", 0, "abcdef")]  // no limit
    public void TheCut_ForATextAndALimit(string text, int max, string expected) =>
        Assert.Equal(expected, FieldLimit.Cut(text, max));

    // ── The category and the payee/payer of the transaction dialog ─────────────

    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };

    private sealed record Dialog(Window Window, AddEditTransactionViewModel Vm, AddEditTransactionView View)
    {
        public SuggestionField Field(string name) => View.GetVisualDescendants().OfType<SuggestionField>().Single(f => f.Name == name);
        public LimitedField Limited(string name) => Field(name).GetVisualDescendants().OfType<LimitedField>().Single();
        public TextBox Box(string name) => Field(name).ComboBox.GetVisualDescendants().OfType<TextBox>().First();
        public string TextOf(string name) => name == "CategoryField" ? Vm.CategoryField.Text : Vm.CounterpartyField.Text;
    }

    private static async Task<Dialog> OpenAsync(string? longCategory = null, string? longCounterparty = null)
    {
        var category     = longCategory is null ? null : new Category { Id = Guid.CreateVersion7(), Name = longCategory };
        var counterparty = longCounterparty is null ? null : new Counterparty { Id = Guid.CreateVersion7(), Name = longCounterparty, Kind = CounterpartyKind.Payee };
        var edit = category is null && counterparty is null ? null : new Transaction
        {
            Id = Guid.NewGuid(), AccountId = Guid.NewGuid(), Type = TransactionType.Expense,
            Amount = 100m, ConvertedAmount = 100m, Currency = Eur, AccountCurrencyCode = "EUR", ExchangeRate = 1m, IsDebit = true,
            CategoryId = category?.Id, CounterpartyId = counterparty?.Id,
            TransactionDate = new DateTimeOffset(2026, 11, 1, 10, 30, 0, TimeSpan.Zero),
            CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow,
        };
        var vm = new AddEditTransactionViewModel(
            edit?.AccountId ?? Guid.NewGuid(), "EUR", () => { }, new FakeTransactionAgent(), new FakeCurrencyAgent([Eur]),
            new FakeCategoryAgent(category is null ? [] : [category]), editTransaction: edit,
            counterpartyAgent: new FakeCounterpartyAgent(counterparty is null ? [] : [counterparty]), tagAgent: new FakeTagAgent([]));
        await vm.LoadAsync();
        vm.IsDetailsExpanded = true;

        var view   = new AddEditTransactionView { DataContext = vm };
        var window = new Window { Content = view, Width = 600, Height = 1100 };
        window.Show();
        Flush();
        return new Dialog(window, vm, view);
    }

    // the two fields, their limits (written out here on purpose)
    public static TheoryData<string, int> SuggestionFields => new()
    {
        { "CategoryField",     128 },
        { "CounterpartyField", 128 },
    };

    [Theory]
    [MemberData(nameof(SuggestionFields))]
    public Task TheField_HasItsLimit(string field, int max) => UiTest.Run(async () =>
    {
        var d = await OpenAsync();

        Assert.Equal(max, d.Limited(field).MaxLength);
        Assert.Equal(max, d.Box(field).MaxLength);
    });

    [Theory]
    [MemberData(nameof(SuggestionFields))]
    public Task Typing_StopsAtTheLimit_AndTheMessageSaysSo(string field, int max) => UiTest.Run(async () =>
    {
        var d = await OpenAsync();

        Type(d.Window, d.Box(field), new string('x', max + 20));

        Assert.Equal(max, d.TextOf(field).Length);
        Assert.Equal(Message(max), ShownMessage(d.Field(field)));
    });

    [Theory]
    [MemberData(nameof(SuggestionFields))]
    public Task NoMessage_WhileTheTextIsShorter(string field, int max) => UiTest.Run(async () =>
    {
        var d = await OpenAsync();

        Type(d.Window, d.Box(field), new string('x', max - 1));

        Assert.Equal(max - 1, d.TextOf(field).Length);
        Assert.Null(ShownMessage(d.Field(field)));
    });

    [Theory]
    [MemberData(nameof(SuggestionFields))]
    public Task TheMessage_GoesWhenTheFieldIsCleared(string field, int max) => UiTest.Run(async () =>
    {
        var d = await OpenAsync();
        Type(d.Window, d.Box(field), new string('x', max));
        Assert.NotNull(ShownMessage(d.Field(field)));

        if (field == "CategoryField") d.Vm.CategoryField.Clear(); else d.Vm.CounterpartyField.Clear();
        Flush();

        Assert.Null(ShownMessage(d.Field(field)));
    });

    [Theory]
    [MemberData(nameof(SuggestionFields))]
    public Task AStoredNameLongerThanTheLimit_IsShownInFull_WithTheMessage(string field, int max) => UiTest.Run(async () =>
    {
        var longName = new string('y', max + 22);
        var d = await OpenAsync(
            longCategory:     field == "CategoryField" ? longName : null,
            longCounterparty: field == "CounterpartyField" ? longName : null);

        Assert.Equal(longName, d.TextOf(field));
        Assert.Equal(Message(max, max + 22), ShownMessage(d.Field(field)));
    });

    [Fact]
    public Task TheTwoFields_ShowTheirOwnMessages() => UiTest.Run(async () =>
    {
        var d = await OpenAsync();

        Type(d.Window, d.Box("CategoryField"), new string('x', 128));

        Assert.Equal(Message(128), ShownMessage(d.Field("CategoryField")));
        Assert.Null(ShownMessage(d.Field("CounterpartyField")));
    });

    // ── The Categories, Payees, Payers and Tags windows ─────────────────────────

    // the four windows and the limits of their names (written out here on purpose)
    public static TheoryData<string, int> Windows => new()
    {
        { "Categories", 128 },
        { "Payees",     128 },
        { "Payers",     128 },
        { "Tags",       25 },
    };

    internal sealed record Screen(IArchivableListViewModel Vm, Control View, Window Host, TestDatabase Db) : IDisposable
    {
        public TextBox NewNameBox  => View.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "NewNameBox");
        public TextBox EditNameBox => View.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "EditNameBox");
        public ArchivableRowViewModel Row   => Vm.Rows.Single(r => r.Name == "old");
        public ArchivableRowViewModel Other => Vm.Rows.Single(r => r.Name == "other");
        public void Dispose() => Db.Dispose();
    }

    internal static async Task<Screen> OpenWindowAsync(string kind, bool withOther = false)
    {
        var db = new TestDatabase();
        IArchivableListViewModel vm;
        Control view;
        switch (kind)
        {
            case "Categories":
            {
                await db.AddCategoryAsync("old");
                if (withOther) await db.AddCategoryAsync("other");
                var m = new CategoryManagementViewModel(db.Categories, () => { });
                await m.LoadAsync();
                (vm, view) = (m, new CategoryManagementView { DataContext = m });
                break;
            }
            case "Tags":
            {
                await db.AddTagAsync("old");
                if (withOther) await db.AddTagAsync("other");
                var m = new TagManagementViewModel(db.Tags, () => { });
                await m.LoadAsync();
                (vm, view) = (m, new TagManagementView { DataContext = m });
                break;
            }
            default:
            {
                var counterpartyKind = kind == "Payees" ? CounterpartyKind.Payee : CounterpartyKind.Payer;
                await db.AddCounterpartyAsync("old", counterpartyKind);
                if (withOther) await db.AddCounterpartyAsync("other", counterpartyKind);
                var m = new CounterpartiesViewModel(db.Counterparties, () => { });
                await m.LoadAsync();
                if (counterpartyKind == CounterpartyKind.Payer) m.ShowPayersCommand.Execute(null);
                (vm, view) = (m.SelectedList, new CounterpartiesView { DataContext = m });
                break;
            }
        }

        var window = new Window { Content = view, Width = 700, Height = 800 };
        window.Show();
        Flush();
        return new Screen(vm, view, window, db);
    }

    private static List<Button> ButtonsWith(Control root, object? command) =>
        root.GetVisualDescendants().OfType<Button>().Where(b => ReferenceEquals(b.Command, command)).ToList();

    internal static double Top(Control c, Control root)    => c.TranslatePoint(new Point(0, 0), root)!.Value.Y;
    internal static double Bottom(Control c, Control root) => Top(c, root) + c.Bounds.Height;
    internal static double Left(Control c, Control root)   => c.TranslatePoint(new Point(0, 0), root)!.Value.X;

    /// <summary>The message block of the limited field that holds the given text box.</summary>
    internal static TextBlock MessageBlockUnder(Control root, TextBox box)
    {
        var field = box.GetVisualAncestors().OfType<LimitedField>().First();
        return field.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "LimitMessage");
    }

    internal static Task ConfirmAddAsync(Screen s) => s.Vm.ConfirmAddCommand.ExecuteAsync(null);
    internal static Task ConfirmEditAsync(ArchivableRowViewModel row) => ((IAsyncRelayCommand)row.ConfirmEditCommand!).ExecuteAsync(null);

    internal static void StartAdd(Screen s)
    {
        s.Vm.StartAddCommand.Execute(null);
        Flush();
    }

    internal static void StartEdit(Screen s)
    {
        s.Row.StartEditCommand!.Execute(null);
        Flush();
    }

    /// <summary>The distance between what stands beside the name box of the row being renamed (the parent picker) and the confirm button.</summary>
    private static double GapBeforeConfirm(Screen s)
    {
        var picker = s.View.GetVisualDescendants().OfType<ComboBox>().Single(c => c.PlaceholderText == "No parent" && c.IsEffectivelyVisible);
        var extras = (Control)picker.GetVisualParent()!;
        var right  = extras.GetVisualDescendants().OfType<Control>()
            .Where(c => (c is ComboBox || c is Button) && c.IsEffectivelyVisible)
            .Max(c => Left(c, s.View) + c.Bounds.Width);
        var confirm = ButtonsWith(s.View, s.Row.ConfirmEditCommand).Single(b => b.IsEffectivelyVisible);
        return Left(confirm, s.View) - right;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Categories_TheParentPickerOfARowBeingRenamed_IsNotGluedToTheConfirmButton(bool withParent) => UiTest.Run(async () =>
    {
        using var s = await OpenWindowAsync("Categories", withOther: true);
        StartEdit(s);
        if (withParent)
        {
            ((CategoryRowViewModel)s.Row).PendingParent = (CategoryRowViewModel)s.Other;
            Flush();
        }

        Assert.True(GapBeforeConfirm(s) >= 8, $"gap {GapBeforeConfirm(s)}");
    });

    [Theory]
    [MemberData(nameof(Windows))]
    public Task TheNameBoxes_HaveTheLimit(string kind, int max) => UiTest.Run(async () =>
    {
        using var s = await OpenWindowAsync(kind);
        StartAdd(s);
        StartEdit(s);

        Assert.Equal(max, s.Vm.NameMaxLength);
        Assert.Equal(max, s.NewNameBox.MaxLength);
        Assert.Equal(max, s.EditNameBox.MaxLength);
    });

    [Theory]
    [MemberData(nameof(Windows))]
    public Task Add_Typing_StopsAtTheLimit_AndTheMessageIsOnTheErrorLine(string kind, int max) => UiTest.Run(async () =>
    {
        using var s = await OpenWindowAsync(kind);
        StartAdd(s);

        Type(s.Host, s.NewNameBox, new string('x', max + 10));

        Assert.Equal(max, s.Vm.NewName.Length);
        Assert.Equal(Message(max), ShownMessage(s.View));
        Assert.Null(s.Vm.Error);
    });

    [Theory]
    [MemberData(nameof(Windows))]
    public Task Add_NoMessage_WhileTheTextIsShorter(string kind, int max) => UiTest.Run(async () =>
    {
        using var s = await OpenWindowAsync(kind);
        StartAdd(s);

        Type(s.Host, s.NewNameBox, new string('x', max - 1));

        Assert.Null(ShownMessage(s.View));
    });

    [Theory]
    [MemberData(nameof(Windows))]
    public Task Add_TheMessage_GoesWhenTheTextGetsShorter(string kind, int max) => UiTest.Run(async () =>
    {
        using var s = await OpenWindowAsync(kind);
        StartAdd(s);
        Type(s.Host, s.NewNameBox, new string('x', max));
        Assert.NotNull(ShownMessage(s.View));

        s.Vm.NewName = new string('x', max - 1);
        Flush();

        Assert.Null(ShownMessage(s.View));
    });

    [Theory]
    [MemberData(nameof(Windows))]
    public Task Add_TheMessage_GoesWhenTheFormIsCancelled(string kind, int max) => UiTest.Run(async () =>
    {
        using var s = await OpenWindowAsync(kind);
        StartAdd(s);
        Type(s.Host, s.NewNameBox, new string('x', max));
        Assert.NotNull(ShownMessage(s.View));

        s.Vm.CancelAddCommand.Execute(null);
        Flush();

        Assert.Null(ShownMessage(s.View));
    });

    [Theory]
    [MemberData(nameof(Windows))]
    public Task Add_TheMessage_GoesWhenTheNameIsAdded(string kind, int max) => UiTest.Run(async () =>
    {
        using var s = await OpenWindowAsync(kind);
        StartAdd(s);
        Type(s.Host, s.NewNameBox, new string('x', max));

        await ConfirmAddAsync(s);
        Flush();

        Assert.Null(s.Vm.Error);
        Assert.Null(ShownMessage(s.View));
        Assert.Equal(2, s.Vm.Rows.Count());
    });

    [Theory]
    [MemberData(nameof(Windows))]
    public Task Add_AnErrorAndTheMessage_CanBeShownTogether(string kind, int max) => UiTest.Run(async () =>
    {
        using var s = await OpenWindowAsync(kind);
        StartAdd(s);
        s.Vm.NewName = "old";   // exists already
        await ConfirmAddAsync(s);
        Assert.NotNull(s.Vm.Error);

        s.Vm.NewName = new string('x', max);
        Flush();

        // the error is on its line under the list, the message under the name box: they do not share a place
        Assert.NotNull(s.Vm.Error);
        Assert.Equal(Message(max), ShownMessage(s.View));
    });

    [Theory]
    [MemberData(nameof(Windows))]
    public Task Add_TheMessage_IsRightUnderTheNameBox_InTheWarningColour(string kind, int max) => UiTest.Run(async () =>
    {
        using var s = await OpenWindowAsync(kind);
        StartAdd(s);
        var block = MessageBlockUnder(s.View, s.NewNameBox);
        Assert.False(block.IsEffectivelyVisible);

        s.Vm.NewName = new string('x', max);
        Flush();

        Assert.True(block.IsEffectivelyVisible);
        var below = Top(block, s.View) - Bottom(s.NewNameBox, s.View);
        Assert.InRange(below, 0, 8);                                              // directly under the box
        Assert.Equal(Left(s.NewNameBox, s.View), Left(block, s.View), 1);         // and in line with it
        var brush = Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(block.Foreground);
        Assert.Equal(Avalonia.Media.Color.Parse("#FFB74D"), brush.Color);         // not the red of the errors
        Assert.Equal(12, block.FontSize);
    });

    [Theory]
    [MemberData(nameof(Windows))]
    public Task Rename_TheMessage_IsRightUnderTheNameBox_AndWhatStandsBesideTheBoxStaysInLine(string kind, int max) => UiTest.Run(async () =>
    {
        using var s = await OpenWindowAsync(kind);
        StartEdit(s);
        var block   = MessageBlockUnder(s.View, s.EditNameBox);
        var confirm = ButtonsWith(s.View, s.Row.ConfirmEditCommand).Single(b => b.IsEffectivelyVisible);
        var cancel  = ButtonsWith(s.View, s.Row.CancelEditCommand).Single(b => b.IsEffectivelyVisible);
        var pickers    = s.View.GetVisualDescendants().OfType<ComboBox>().Where(c => c.IsEffectivelyVisible).ToList();   // the parent picker of a category
        var pickerTops = pickers.Select(c => Top(c, s.View)).ToList();
        Assert.Equal(kind == "Categories" ? 1 : 0, pickers.Count);   // only the categories have a parent picker
        var confirmTop = Top(confirm, s.View);
        var cancelTop  = Top(cancel, s.View);
        var boxTop     = Top(s.EditNameBox, s.View);
        Assert.False(block.IsEffectivelyVisible);

        s.Row.PendingName = new string('x', max);
        Flush();

        Assert.True(block.IsEffectivelyVisible);
        Assert.InRange(Top(block, s.View) - Bottom(s.EditNameBox, s.View), 0, 8);
        Assert.Equal(boxTop,     Top(s.EditNameBox, s.View), 1);   // nothing beside the box moved
        Assert.Equal(confirmTop, Top(confirm, s.View), 1);
        Assert.Equal(cancelTop,  Top(cancel, s.View), 1);
        Assert.Equal(pickerTops, pickers.Select(c => Top(c, s.View)).ToList());
    });

    [Theory]
    [MemberData(nameof(Windows))]
    public Task Rename_Typing_StopsAtTheLimit_AndTheMessageIsOnTheErrorLine(string kind, int max) => UiTest.Run(async () =>
    {
        using var s = await OpenWindowAsync(kind);
        StartEdit(s);
        s.EditNameBox.Text = string.Empty;
        Flush();

        Type(s.Host, s.EditNameBox, new string('x', max + 10));

        Assert.Equal(max, s.Row.PendingName.Length);
        Assert.Equal(Message(max), ShownMessage(s.View));
    });

    [Theory]
    [MemberData(nameof(Windows))]
    public Task Rename_NoMessage_WhileTheTextIsShorter_AndItGoesWhenTheEditEnds(string kind, int max) => UiTest.Run(async () =>
    {
        using var s = await OpenWindowAsync(kind);
        StartEdit(s);
        Assert.Null(ShownMessage(s.View));

        s.Row.PendingName = new string('x', max);
        Flush();
        Assert.Equal(Message(max), ShownMessage(s.View));

        s.Row.CancelEditCommand!.Execute(null);
        Flush();
        Assert.Null(ShownMessage(s.View));
    });

    [Theory]
    [MemberData(nameof(Windows))]
    public Task Rename_TheMessage_GoesWhenTheNameIsSaved(string kind, int max) => UiTest.Run(async () =>
    {
        using var s = await OpenWindowAsync(kind);
        StartEdit(s);
        s.Row.PendingName = new string('r', max);
        Flush();
        Assert.Equal(Message(max), ShownMessage(s.View));

        await ConfirmEditAsync(s.Row);
        Flush();

        Assert.Null(s.Vm.Error);
        Assert.Null(ShownMessage(s.View));
    });

    [Theory]
    [MemberData(nameof(Windows))]
    public Task Rename_AStoredNameLongerThanTheLimit_OpensInFull_WithTheMessage(string kind, int max) => UiTest.Run(async () =>
    {
        using var s = await OpenWindowAsync(kind);
        StartEdit(s);
        s.Row.PendingName = new string('y', max + 9);   // what a stored name longer than the limit looks like
        Flush();

        Assert.Equal(new string('y', max + 9), s.EditNameBox.Text);
        Assert.Equal(Message(max, max + 9), ShownMessage(s.View));
    });

    [Theory]
    [MemberData(nameof(Windows))]
    public Task Add_CutsATooLongName_InsteadOfRejectingIt(string kind, int max) => UiTest.Run(async () =>
    {
        using var s = await OpenWindowAsync(kind);
        StartAdd(s);
        s.Vm.NewName = new string('n', max + 7);

        await ConfirmAddAsync(s);

        Assert.Null(s.Vm.Error);
        Assert.Contains(new string('n', max), s.Vm.Rows.Select(r => r.Name));
        Assert.Equal(2, s.Vm.Rows.Count());
    });

    [Theory]
    [MemberData(nameof(Windows))]
    public Task Add_AcceptsAName_OfExactlyTheLimit(string kind, int max) => UiTest.Run(async () =>
    {
        using var s = await OpenWindowAsync(kind);
        StartAdd(s);
        s.Vm.NewName = "  " + new string('n', max) + "  ";

        await ConfirmAddAsync(s);

        Assert.Null(s.Vm.Error);
        Assert.Contains(new string('n', max), s.Vm.Rows.Select(r => r.Name));
    });

    [Theory]
    [MemberData(nameof(Windows))]
    public Task Add_CutsNoSpacesIntoTheName(string kind, int max) => UiTest.Run(async () =>
    {
        using var s = await OpenWindowAsync(kind);
        StartAdd(s);
        s.Vm.NewName = new string('n', max - 1) + "  tail";   // the cut falls right after the spaces

        await ConfirmAddAsync(s);

        Assert.Contains(new string('n', max - 1), s.Vm.Rows.Select(r => r.Name));
    });

    [Theory]
    [MemberData(nameof(Windows))]
    public Task Rename_CutsATooLongName_InsteadOfRejectingIt(string kind, int max) => UiTest.Run(async () =>
    {
        using var s = await OpenWindowAsync(kind);
        StartEdit(s);
        s.Row.PendingName = new string('r', max + 7);

        await ConfirmEditAsync(s.Row);

        Assert.Null(s.Vm.Error);
        Assert.Equal([new string('r', max)], s.Vm.Rows.Select(r => r.Name));
    });
}
