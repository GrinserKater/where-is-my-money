using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;
using WhereIsMyMoney.Persistence.Repositories;
using static WhereIsMyMoney.Desktop.Tests.LimitedListFieldsTests;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>
/// The icon of an account is a single emoji (#41). Every standard emoji fits (the longest one of the Unicode list has 15
/// UTF-16 units, the stored length is 20); a symbol longer than that is refused with a message that says it cannot be used as
/// an icon, not that it is "too long": to the user an emoji is one symbol, whatever it is made of.
/// </summary>
public class AccountIconTests
{
    private const string TooLongMessage = "This symbol can't be used as an icon. Please pick a different emoji.";
    private const string AsciiMessage   = "Please enter an emoji character.";

    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };

    // emoji written out as escapes, with their length in UTF-16 units
    private const string Smile    = "\U0001F600";                                                                         // 2
    private const string Swiss    = "\U0001F1E8\U0001F1ED";                                                               // 4
    private const string Keycap   = "1️⃣";                                                                      // 3
    private const string Family   = "\U0001F468‍\U0001F469‍\U0001F467‍\U0001F466";                         // 11
    private const string England  = "\U0001F3F4\U000E0067\U000E0062\U000E0065\U000E006E\U000E0067\U000E007F";            // 14
    private const string Kiss     = "\U0001F9D1\U0001F3FF‍❤️‍\U0001F48B‍\U0001F9D1\U0001F3FE";   // 15, the longest of the list

    private static string WithMarks(int units) => Smile + new string('́', units - 2);   // one symbol made of `units` units

    public static TheoryData<string, int> Accepted => new()
    {
        { Smile, 2 }, { Swiss, 4 }, { Keycap, 3 }, { Family, 11 }, { England, 14 }, { Kiss, 15 },
        { WithMarks(20), 20 },   // the stored length
    };

    private static AddEditAccountViewModel Create(TestDatabase db, Account? edit = null) => new(
        new AccountAgent(new AccountRepository(db.Context)),
        new AccountGroupAgent(new AccountGroupRepository(db.Context)),
        () => { }, [], [Eur], edit);

    [Theory]
    [MemberData(nameof(Accepted))]
    public void AnEmojiUpToTheStoredLength_IsTaken_AsItIs(string emoji, int units)
    {
        Assert.Equal(units, emoji.Length);
        using var db = new TestDatabase();
        var vm = Create(db);
        vm.OpenEmojiInputCommand.Execute(null);
        vm.EmojiInput = emoji;

        vm.ConfirmEmojiCommand.Execute(null);

        Assert.Equal(emoji, vm.Icon);
        Assert.Null(vm.EmojiError);
        Assert.False(vm.IsEmojiInputVisible);
    }

    [Fact]
    public void ASymbolLongerThanTheStoredLength_IsRefused_WithAMessageThatDoesNotSayItIsLong()
    {
        using var db = new TestDatabase();
        var vm = Create(db);
        vm.Icon = "🏠";
        vm.OpenEmojiInputCommand.Execute(null);
        vm.EmojiInput = WithMarks(21);

        vm.ConfirmEmojiCommand.Execute(null);

        Assert.Equal(TooLongMessage, vm.EmojiError);
        Assert.DoesNotContain("long", vm.EmojiError!, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("🏠", vm.Icon);               // the icon is as it was
        Assert.True(vm.IsEmojiInputVisible);        // and the box stays open to choose another one
    }

    [Fact]
    public void ALimitOf20_IsTheStoredLength() => Assert.Equal(20, Account.MaxIconLength);

    [Theory]
    [InlineData("a")]
    [InlineData("abc")]
    [InlineData("1")]
    public void ASymbolOfAsciiOnly_IsRefused(string text)
    {
        using var db = new TestDatabase();
        var vm = Create(db);
        vm.OpenEmojiInputCommand.Execute(null);
        vm.EmojiInput = text;

        vm.ConfirmEmojiCommand.Execute(null);

        Assert.Equal(AsciiMessage, vm.EmojiError);
        Assert.Null(vm.Icon);
        Assert.True(vm.IsEmojiInputVisible);
    }

    [Theory]
    [InlineData("  ")]
    [InlineData("")]
    public void AnEmptyBox_ClearsTheIcon_AndClosesTheBox(string text)
    {
        using var db = new TestDatabase();
        var vm = Create(db);
        vm.Icon = Smile;
        vm.OpenEmojiInputCommand.Execute(null);
        vm.EmojiInput = text;

        vm.ConfirmEmojiCommand.Execute(null);

        Assert.Null(vm.Icon);
        Assert.False(vm.IsEmojiInputVisible);
    }

    [Fact]
    public void MoreTextAfterTheEmoji_GivesTheFirstSymbol()
    {
        using var db = new TestDatabase();
        var vm = Create(db);
        vm.OpenEmojiInputCommand.Execute(null);
        vm.EmojiInput = " " + Smile + "abc" + Swiss;

        vm.ConfirmEmojiCommand.Execute(null);

        Assert.Equal(Smile, vm.Icon);
    }

    // ── The error goes away ─────────────────────────────────────────────────────

    private static AddEditAccountViewModel WithError(TestDatabase db)
    {
        var vm = Create(db);
        vm.OpenEmojiInputCommand.Execute(null);
        vm.EmojiInput = WithMarks(21);
        vm.ConfirmEmojiCommand.Execute(null);
        Assert.NotNull(vm.EmojiError);
        return vm;
    }

    [Fact]
    public void TheError_GoesWhenTheBoxIsCancelled()
    {
        using var db = new TestDatabase();
        var vm = WithError(db);

        vm.CancelEmojiInputCommand.Execute(null);

        Assert.Null(vm.EmojiError);
    }

    [Fact]
    public void TheError_GoesWhenTheBoxIsOpenedAgain()
    {
        using var db = new TestDatabase();
        var vm = WithError(db);

        vm.OpenEmojiInputCommand.Execute(null);

        Assert.Null(vm.EmojiError);
    }

    [Fact]
    public void TheError_GoesWhenAnEmojiIsChosen()
    {
        using var db = new TestDatabase();
        var vm = WithError(db);
        vm.EmojiInput = Smile;

        vm.ConfirmEmojiCommand.Execute(null);

        Assert.Null(vm.EmojiError);
        Assert.Equal(Smile, vm.Icon);
    }

    // ── Nothing else changes ────────────────────────────────────────────────────

    [Fact]
    public async Task SavingAnAccount_KeepsAnIconThatIsLongerThanTheStoredLength()
    {
        using var db = new TestDatabase();
        var longIcon = WithMarks(25);                           // stored before, never chosen now
        var edit = new Account { Id = db.AccountId, Name = "Main", Currency = Eur, Icon = longIcon };
        var vm = Create(db, edit);

        await vm.SaveCommand.ExecuteAsync(null);

        var saved = (await new AccountAgent(new AccountRepository(db.Context)).FetchAllAccountsAsync()).Value!.Single(a => a.Id == db.AccountId);
        Assert.Equal(longIcon, saved.Icon);
    }

    // ── What the dialog shows ───────────────────────────────────────────────────

    [Fact]
    public Task TheDialog_ShowsTheMessageInRedUnderTheEmojiBox_AndKeepsTheBoxOpen() => UiTest.Run(() =>
    {
        using var db = new TestDatabase();
        var vm   = Create(db);
        var view = new AddEditAccountView { DataContext = vm };
        var window = new Window { Content = view, Width = 600, Height = 1300 };
        window.Show();
        Flush();
        vm.OpenEmojiInputCommand.Execute(null);
        vm.EmojiInput = WithMarks(21);
        Flush();

        vm.ConfirmEmojiCommand.Execute(null);
        Flush();

        var box   = view.FindControl<TextBox>("EmojiTextBox")!;
        var error = view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == TooLongMessage);
        Assert.True(box.IsEffectivelyVisible);
        Assert.True(error.IsEffectivelyVisible);
        Assert.Equal(Color.Parse("#EF5350"), Assert.IsAssignableFrom<ISolidColorBrush>(error.Foreground).Color);
        Assert.True(Top(error, view) >= Bottom(box, view));
        // the message wraps inside the dialog instead of running over its edge
        Assert.True(Left(error, view) + error.Bounds.Width <= view.Bounds.Width + 1);

        vm.EmojiInput = Smile;
        vm.ConfirmEmojiCommand.Execute(null);
        Flush();

        Assert.False(box.IsEffectivelyVisible);
        Assert.DoesNotContain(view.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible && t.Text == TooLongMessage);
        return Task.CompletedTask;
    });
}
