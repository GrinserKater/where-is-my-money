using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>What the question before an account is deleted looks like.</summary>
public class ConfirmDeleteAccountViewTests
{
    private static ConfirmDeleteAccountViewModel Window(string name, int transactions, params AccountLegCount[] others) =>
        new(name, new AccountDeletionInfo(transactions, others), onConfirm: () => Task.CompletedTask, onCancel: () => { });

    private static ConfirmDeleteAccountView Show(ConfirmDeleteAccountViewModel vm)
    {
        var view   = new ConfirmDeleteAccountView { DataContext = vm };
        var window = new Window { Content = view, Width = 700, Height = 600 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return view;
    }

    private static T Named<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static bool IsShown(Control root, string name) =>
        root.GetVisualDescendants().OfType<Control>().Any(c => c.Name == name && c.IsEffectivelyVisible);

    [Fact]
    public Task TheViewLocator_FindsTheView() => UiTest.Run(() =>
    {
        Assert.IsType<ConfirmDeleteAccountView>(new ViewLocator().Build(Window("Cash", 0)));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheWindow_ShowsTheTitleTheQuestionAndTheTwoButtons() => UiTest.Run(() =>
    {
        var view = Show(Window("Cash", 12));

        Assert.Equal("Delete Account", Named<TextBlock>(view, "ConfirmTitleText").Text);
        Assert.Equal("Delete the account \"Cash\" and its 12 transactions? This cannot be undone.", Named<TextBlock>(view, "ConfirmMessageText").Text);
        Assert.Equal("Cancel", Named<Button>(view, "CancelButton").Content);
        Assert.Equal("Delete", Named<Button>(view, "DeleteButton").Content);
        Assert.True(Named<Button>(view, "CancelButton").IsEffectivelyEnabled);
        Assert.True(Named<Button>(view, "DeleteButton").IsEffectivelyEnabled);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheParagraphAboutTransfers_IsOnlyThereWhenThereAreTransfers() => UiTest.Run(() =>
    {
        var without = Show(Window("Cash", 3));
        var with    = Show(Window("Cash", 3, new AccountLegCount(Guid.NewGuid(), "Savings", 2)));

        Assert.False(IsShown(without, "TransfersMessageText"));
        Assert.True(IsShown(with, "TransfersMessageText"));
        Assert.Equal(
            "2 of them are transfers: their other legs in the account Savings (2) are deleted too, and the balance of that account changes.",
            Named<TextBlock>(with, "TransfersMessageText").Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheButtons_DoWhatTheyAreCalled() => UiTest.Run(async () =>
    {
        var confirmed = 0;
        var cancelled = 0;
        var vm = new ConfirmDeleteAccountViewModel("Cash", new AccountDeletionInfo(0, []),
            onConfirm: () => { confirmed++; return Task.CompletedTask; }, onCancel: () => cancelled++);
        var view = Show(vm);

        Named<Button>(view, "CancelButton").Command!.Execute(null);
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)Named<Button>(view, "DeleteButton").Command!).ExecuteAsync(null);

        Assert.Equal((1, 1), (confirmed, cancelled));
    });

    [Fact]
    public Task TheTextOfTheButtons_IsInTheMiddle() => UiTest.Run(() =>
    {
        var view = Show(Window("Cash", 3, new AccountLegCount(Guid.NewGuid(), "Savings", 2)));

        foreach (var name in new[] { "CancelButton", "DeleteButton" })
        {
            var button = Named<Button>(view, name);
            var text   = button.GetVisualDescendants().OfType<TextBlock>().First();
            var origin = text.TranslatePoint(new Point(0, 0), button)!.Value;
            var drawn  = new Rect(origin, text.DesiredSize);
            Assert.InRange(drawn.Center.Y - button.Bounds.Height / 2, -1, 1);
            Assert.InRange(drawn.Center.X - button.Bounds.Width / 2, -1, 1);
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task AFullNameOfAnAccount_WrapsInsteadOfBeingCut() => UiTest.Run(() =>
    {
        var view = Show(Window(new string('x', 120), 3));

        var text = Named<TextBlock>(view, "ConfirmMessageText");
        Assert.Equal(TextWrapping.Wrap, text.TextWrapping);
        Assert.True(text.Bounds.Width <= view.Bounds.Width);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheQuestion_IsShownByTheMainWindowAsAnOverlay() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var vm = db.CreateMainViewModel();
        await vm.LoadAsync();
        var window = new MainWindow { DataContext = vm };
        window.DataTemplates.Add(new ViewLocator());   // the application registers it in App.axaml
        window.Show();

        await vm.DeleteAccountCommand.ExecuteAsync(vm.Groups.SelectMany(g => g.Accounts).First());
        Dispatcher.UIThread.RunJobs();

        Assert.Contains(window.GetVisualDescendants().OfType<ConfirmDeleteAccountView>(), v => v.IsEffectivelyVisible);
    });
}
