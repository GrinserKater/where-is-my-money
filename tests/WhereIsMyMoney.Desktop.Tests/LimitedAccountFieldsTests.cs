using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input.Platform;
using Avalonia.VisualTree;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.Controls;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;
using WhereIsMyMoney.Persistence.Repositories;
using static WhereIsMyMoney.Desktop.Tests.LimitedListFieldsTests;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>
/// The name of an account and the names of account groups (#41): the account dialog (name, group typed in the group box)
/// and the accounts panel (new group, renamed group) behave like every limited field. A name that is still too long
/// when saved is cut.
/// </summary>
public class LimitedAccountFieldsTests
{
    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };

    // the four fields and their limits (written out here on purpose)
    public static TheoryData<string, int> DialogFields => new()
    {
        { "Name",  128 },
        { "Group", 100 },
    };

    public static TheoryData<string, int> PanelFields => new()
    {
        { "NewGroup",    100 },
        { "RenameGroup", 100 },
    };

    private static string Long(char c, int n) => new(c, n);

    private static string? Shown(Control root, TextBox box)
    {
        var block = MessageBlockUnder(root, box);
        return block.IsEffectivelyVisible ? block.Text : null;
    }

    // ── The account dialog ──────────────────────────────────────────────────────

    private sealed record Dialog(Window Window, AddEditAccountView View, AddEditAccountViewModel Vm, TestDatabase Db) : IDisposable
    {
        public TextBox NameBox  => View.GetVisualDescendants().OfType<TextBox>().Single(t => t.PlaceholderText == "Account name");
        public TextBox GroupBox => View.FindControl<AutoCompleteBox>("GroupBox")!.GetVisualDescendants().OfType<TextBox>().First();
        public TextBox Box(string field) => field == "Name" ? NameBox : GroupBox;
        public void Dispose() => Db.Dispose();
    }

    private static Dialog OpenDialog(Account? edit = null, TestDatabase? database = null, params AccountGroup[] groups)
    {
        var db = database ?? new TestDatabase();
        var vm = new AddEditAccountViewModel(
            new AccountAgent(new AccountRepository(db.Context)),
            new AccountGroupAgent(new AccountGroupRepository(db.Context)),
            () => { }, groups, [Eur], edit);
        var view   = new AddEditAccountView { DataContext = vm };
        var window = new Window { Content = view, Width = 600, Height = 1300 };
        window.Show();
        Flush();
        return new Dialog(window, view, vm, db);
    }

    [Theory]
    [MemberData(nameof(DialogFields))]
    public Task Dialog_TheField_HasItsLimit(string field, int max) => UiTest.Run(() =>
    {
        using var d = OpenDialog();
        var box = d.Box(field);

        Assert.Equal(max, box.GetVisualAncestors().OfType<LimitedField>().First().MaxLength);
        Assert.Equal(max, box.MaxLength);
        return Task.CompletedTask;
    });

    [Theory]
    [MemberData(nameof(DialogFields))]
    public Task Dialog_Typing_StopsAtTheLimit_AndTheMessageSaysSo(string field, int max) => UiTest.Run(() =>
    {
        using var d = OpenDialog();
        var box = d.Box(field);

        Type(d.Window, box, Long('x', max + 20));

        Assert.Equal(max, box.Text!.Length);
        Assert.Equal(Message(max), Shown(d.View, box));
        return Task.CompletedTask;
    });

    [Theory]
    [MemberData(nameof(DialogFields))]
    public Task Dialog_Pasting_IsCutAtTheLimit_AndTheMessageSaysSo(string field, int max) => UiTest.Run(async () =>
    {
        using var d = OpenDialog();
        var box = d.Box(field);
        await d.Window.Clipboard!.SetTextAsync(Long('p', max + 30));
        box.Focus();
        Flush();

        box.Paste();
        Flush();

        Assert.Equal(max, box.Text!.Length);
        Assert.Equal(Message(max), Shown(d.View, box));
    });

    [Theory]
    [MemberData(nameof(DialogFields))]
    public Task Dialog_NoMessage_WhileTheTextIsShorter_AndItGoesWhenTheTextIsCleared(string field, int max) => UiTest.Run(() =>
    {
        using var d = OpenDialog();
        var box = d.Box(field);

        Type(d.Window, box, Long('x', max - 1));
        Assert.Null(Shown(d.View, box));

        Type(d.Window, box, "x");
        Assert.NotNull(Shown(d.View, box));

        box.Text = "";
        Flush();
        Assert.Null(Shown(d.View, box));
        return Task.CompletedTask;
    });

    [Fact]
    public Task Dialog_AStoredNameLongerThanTheLimit_IsShownInFull_WithTheMessage() => UiTest.Run(() =>
    {
        var group = new AccountGroup { Id = Guid.CreateVersion7(), Name = Long('g', 120) };
        var edit  = new Account { Id = Guid.CreateVersion7(), Name = Long('a', 150), Currency = Eur, Group = group };
        using var d = OpenDialog(edit, null, group);

        Assert.Equal(Long('a', 150), d.NameBox.Text);
        Assert.Equal(Message(128, 150), Shown(d.View, d.NameBox));
        Assert.Equal(Long('g', 120), d.GroupBox.Text);
        Assert.Equal(Message(100, 120), Shown(d.View, d.GroupBox));
        return Task.CompletedTask;
    });

    [Fact]
    public Task Dialog_TheMessageOfTheName_IsRightUnderTheBox() => UiTest.Run(() =>
    {
        using var d = OpenDialog();
        Type(d.Window, d.NameBox, Long('x', 128));

        var message = MessageBlockUnder(d.View, d.NameBox);
        Assert.InRange(Top(message, d.View) - Bottom(d.NameBox, d.View), 0, 8);
        Assert.Equal(Left(d.NameBox, d.View), Left(message, d.View), 1);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Dialog_TheGroupButtons_StayInLineWithTheBox_WhenTheMessageShows() => UiTest.Run(() =>
    {
        using var d = OpenDialog();
        Type(d.Window, d.GroupBox, "x");
        var confirm = d.View.GetVisualDescendants().OfType<Button>().Single(b => ReferenceEquals(b.Command, d.Vm.ConfirmGroupCommand));
        var before  = Top(confirm, d.View);
        Assert.Null(Shown(d.View, d.GroupBox));

        Type(d.Window, d.GroupBox, Long('x', 99));

        Assert.NotNull(Shown(d.View, d.GroupBox));
        Assert.Equal(before, Top(confirm, d.View), 1);

        // and the box is as tall as the buttons beside it, as it was before the message could show
        var box = d.View.FindControl<AutoCompleteBox>("GroupBox")!;
        Assert.Equal(confirm.Bounds.Height, box.Bounds.Height, 1);
        Assert.Equal(Top(box, d.View), Top(confirm, d.View), 1);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Dialog_TheNameHasNoFixedHintAboutItsLength() => UiTest.Run(() =>
    {
        using var d = OpenDialog();

        Assert.DoesNotContain(d.View.GetVisualDescendants().OfType<TextBlock>(),
            t => t.Text is { } text && text.StartsWith("max. ", StringComparison.OrdinalIgnoreCase));
        return Task.CompletedTask;
    });

    // ── Saving the dialog ───────────────────────────────────────────────────────

    private static async Task<AccountEntityShot> SaveAsync(Dialog d)
    {
        d.Vm.CurrencyCode = "EUR";
        await d.Vm.SaveCommand.ExecuteAsync(null);
        var saved = await d.Db.Context.Accounts.AsNoTracking()
            .SingleAsync(a => a.Id != d.Db.AccountId && a.Id != d.Db.SecondAccountId);
        var group = await d.Db.Context.AccountGroups.AsNoTracking().SingleOrDefaultAsync();
        return new AccountEntityShot(saved.Name, group?.Name);
    }

    private sealed record AccountEntityShot(string Name, string? Group);

    [Theory]
    [InlineData("  Cash  ", "Cash")]                                   // trimmed
    public Task Save_TrimsTheName(string typed, string expected) => UiTest.Run(async () =>
    {
        using var d = OpenDialog();
        d.Vm.Name = typed;

        Assert.Equal(expected, (await SaveAsync(d)).Name);
    });

    [Fact]
    public Task Save_CutsALongName_AndTrimsIt() => UiTest.Run(async () =>
    {
        using var d = OpenDialog();
        d.Vm.Name = "  " + Long('n', 150) + "  ";

        Assert.Equal(Long('n', 128), (await SaveAsync(d)).Name);
    });

    [Fact]
    public Task Save_LeavesNoSpaceAtTheCut_OfTheName() => UiTest.Run(async () =>
    {
        using var d = OpenDialog();
        d.Vm.Name = Long('n', 127) + " tail";

        Assert.Equal(Long('n', 127), (await SaveAsync(d)).Name);
    });

    [Fact]
    public Task Save_CutsALongNewGroup() => UiTest.Run(async () =>
    {
        using var d = OpenDialog();
        d.Vm.Name = "Cash";
        d.Vm.GroupNameInput = "  " + Long('g', 130);

        Assert.Equal(Long('g', 100), (await SaveAsync(d)).Group);
    });

    [Fact]
    public Task Save_KeepsAGroupThatIsAlreadyLongerThanTheLimit() => UiTest.Run(async () =>
    {
        var db = new TestDatabase();
        var groupAgent = new AccountGroupAgent(new AccountGroupRepository(db.Context));
        var group = new AccountGroup { Id = Guid.CreateVersion7(), Name = Long('g', 120) };
        Assert.True((await groupAgent.AddAsync(group)).IsSuccess);
        db.Context.ChangeTracker.Clear();

        using var d = OpenDialog(null, db, group);
        d.Vm.Name = "Cash";
        d.Vm.SelectedGroup = group;
        d.Vm.CurrencyCode  = "EUR";
        await d.Vm.SaveCommand.ExecuteAsync(null);

        var saved = await d.Db.Context.Accounts.AsNoTracking().SingleAsync(a => a.Name == "Cash");
        Assert.Equal(group.Id, saved.GroupId);
    });

    // ── The accounts panel ──────────────────────────────────────────────────────

    private sealed record Panel(Window Window, AccountsView View, MainViewModel Vm, TestDatabase Db) : IDisposable
    {
        public TextBox NewGroupBox    => View.FindControl<TextBox>("NewGroupNameBox")!;
        public AccountGroupViewModel Group => Vm.Groups.Single(g => g.IsUserGroup);
        public TextBox RenameBox      => View.GetVisualDescendants().OfType<TextBox>().Single(t => t.IsEffectivelyVisible && t.Text == Group.RenameText);
        public TextBox Box(string field) => field == "NewGroup" ? NewGroupBox : RenameBox;
        public void Dispose() => Db.Dispose();
    }

    private static async Task<Panel> OpenPanelAsync(string field, string groupName = "old")
    {
        var db = new TestDatabase();
        var groups = new AccountGroupAgent(new AccountGroupRepository(db.Context));
        Assert.True((await groups.AddAsync(new AccountGroup { Id = Guid.CreateVersion7(), Name = groupName })).IsSuccess);
        db.Context.ChangeTracker.Clear();

        var vm = db.CreateMainViewModel();
        await vm.LoadAsync();
        var view   = new AccountsView { DataContext = vm };
        var window = new Window { Content = view, Width = 400, Height = 900 };
        window.Show();
        Flush();

        var panel = new Panel(window, view, vm, db);
        if (field == "NewGroup") vm.StartAddGroupCommand.Execute(null);
        else                     panel.Group.StartRenameCommand.Execute(null);
        Flush();
        return panel;
    }

    [Theory]
    [MemberData(nameof(PanelFields))]
    public Task Panel_TheField_HasItsLimit(string field, int max) => UiTest.Run(async () =>
    {
        using var p = await OpenPanelAsync(field);
        var box = p.Box(field);

        Assert.Equal(max, box.GetVisualAncestors().OfType<LimitedField>().First().MaxLength);
        Assert.Equal(max, box.MaxLength);
    });

    [Theory]
    [MemberData(nameof(PanelFields))]
    public Task Panel_Typing_StopsAtTheLimit_AndTheMessageSaysSo(string field, int max) => UiTest.Run(async () =>
    {
        using var p = await OpenPanelAsync(field);
        var box = p.Box(field);
        box.Text = "";
        Flush();

        Type(p.Window, box, Long('x', max + 20));

        Assert.Equal(max, box.Text!.Length);
        Assert.Equal(Message(max), Shown(p.View, box));
    });

    [Theory]
    [MemberData(nameof(PanelFields))]
    public Task Panel_Pasting_IsCutAtTheLimit_AndTheMessageSaysSo(string field, int max) => UiTest.Run(async () =>
    {
        using var p = await OpenPanelAsync(field);
        var box = p.Box(field);
        box.Text = "";
        await p.Window.Clipboard!.SetTextAsync(Long('p', max + 30));
        box.Focus();
        Flush();

        box.Paste();
        Flush();

        Assert.Equal(max, box.Text!.Length);
        Assert.Equal(Message(max), Shown(p.View, box));
    });

    [Theory]
    [MemberData(nameof(PanelFields))]
    public Task Panel_NoMessage_WhileTheTextIsShorter_AndItGoesWhenTheTextIsCleared(string field, int max) => UiTest.Run(async () =>
    {
        using var p = await OpenPanelAsync(field);
        var box = p.Box(field);
        box.Text = "";
        Flush();

        Type(p.Window, box, Long('x', max - 1));
        Assert.Null(Shown(p.View, box));

        Type(p.Window, box, "x");
        Assert.NotNull(Shown(p.View, box));

        box.Text = "";
        Flush();
        Assert.Null(Shown(p.View, box));
    });

    [Theory]
    [MemberData(nameof(PanelFields))]
    public Task Panel_TheMessage_IsRightUnderTheBox(string field, int max) => UiTest.Run(async () =>
    {
        using var p = await OpenPanelAsync(field);
        var box = p.Box(field);
        box.Text = "";
        Flush();
        Type(p.Window, box, Long('x', max));

        var message = MessageBlockUnder(p.View, box);
        Assert.True(message.IsEffectivelyVisible);
        Assert.InRange(Top(message, p.View) - Bottom(box, p.View), 0, 8);
        Assert.Equal(Left(box, p.View), Left(message, p.View), 1);
    });

    [Fact]
    public Task Panel_TheRenameField_IsHidden_WhenTheGroupIsNotBeingRenamed() => UiTest.Run(async () =>
    {
        using var p = await OpenPanelAsync("RenameGroup");
        Assert.Contains(p.View.GetVisualDescendants().OfType<LimitedField>(), f => f.IsEffectivelyVisible);

        p.Group.CancelRenameCommand.Execute(null);
        Flush();

        Assert.DoesNotContain(p.View.GetVisualDescendants().OfType<LimitedField>(), f => f.IsEffectivelyVisible);
    });

    [Fact]
    public Task Panel_AStoredGroupNameLongerThanTheLimit_IsShownInFull_WhenRenaming() => UiTest.Run(async () =>
    {
        using var p = await OpenPanelAsync("RenameGroup", Long('g', 120));

        Assert.Equal(Long('g', 120), p.RenameBox.Text);
        Assert.Equal(Message(100, 120), Shown(p.View, p.RenameBox));
    });

    // ── The group names of the panel are cut when confirmed ─────────────────────

    [Fact]
    public Task ConfirmNewGroup_CutsALongName() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var vm = db.CreateMainViewModel();
        vm.StartAddGroupCommand.Execute(null);
        vm.NewGroupName = "  " + Long('g', 130);

        await vm.ConfirmNewGroupCommand.ExecuteAsync(null);

        Assert.Equal(Long('g', 100), (await db.Context.AccountGroups.AsNoTracking().SingleAsync()).Name);
    });

    [Fact]
    public Task ConfirmNewGroup_LeavesNoSpaceAtTheCut() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var vm = db.CreateMainViewModel();
        vm.NewGroupName = Long('g', 99) + " tail";

        await vm.ConfirmNewGroupCommand.ExecuteAsync(null);

        Assert.Equal(Long('g', 99), (await db.Context.AccountGroups.AsNoTracking().SingleAsync()).Name);
    });

    [Fact]
    public Task ConfirmRename_CutsALongName() => UiTest.Run(() =>
    {
        string? confirmed = null;
        var group = new AccountGroupViewModel { Id = Guid.CreateVersion7(), Name = "old", OnRenameConfirmed = (_, name) => confirmed = name };
        group.StartRenameCommand.Execute(null);
        group.RenameText = "  " + Long('r', 130);

        group.ConfirmRenameCommand.Execute(null);

        Assert.Equal(Long('r', 100), confirmed);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ConfirmRename_LeavesNoSpaceAtTheCut() => UiTest.Run(() =>
    {
        string? confirmed = null;
        var group = new AccountGroupViewModel { Id = Guid.CreateVersion7(), Name = "old", OnRenameConfirmed = (_, name) => confirmed = name };
        group.StartRenameCommand.Execute(null);
        group.RenameText = Long('r', 99) + " tail";

        group.ConfirmRenameCommand.Execute(null);

        Assert.Equal(Long('r', 99), confirmed);
        return Task.CompletedTask;
    });
}
