using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Desktop.Services;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>The dialog in which the JSON of an import is pasted or loaded from a file, as the user sees it (#99).</summary>
public class ImportInputViewTests
{
    private static (ImportInputView View, ImportInputViewModel Vm) Show(
        FakeFilePicker? picker = null, Func<string, Task<string?>>? onInspect = null, Action? onClose = null)
    {
        var vm   = new ImportInputViewModel(picker ?? new FakeFilePicker(), onInspect ?? (_ => Task.FromResult<string?>(null)), onClose ?? (() => { }));
        var view = new ImportInputView { DataContext = vm };
        new Window { Content = view, Width = 900, Height = 900 }.Show();
        Dispatcher.UIThread.RunJobs();
        return (view, vm);
    }

    private static T Find<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static bool Visible(Control root, string name) => Find<Control>(root, name).IsEffectivelyVisible;

    [Fact]
    public Task TheDialogHasATitle_AMultilineBox_AndThreeButtons() => UiTest.Run(() =>
    {
        var (view, _) = Show();

        Assert.Equal("Import Transactions", Find<TextBlock>(view, "TitleText").Text);
        var box = Find<TextBox>(view, "InputBox");
        Assert.True(box.AcceptsReturn);
        Assert.Equal("", box.Text ?? "");
        Assert.Equal("From file", Find<Button>(view, "FromFileButton").Content);
        Assert.Equal("Inspect",   Find<Button>(view, "InspectButton").Content);
        Assert.Equal("Cancel",    Find<Button>(view, "CancelButton").Content);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheBox_FollowsTheText_InBothDirections() => UiTest.Run(() =>
    {
        var (view, vm) = Show();
        var box = Find<TextBox>(view, "InputBox");

        vm.Text = "[1]";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("[1]", box.Text);

        box.Text = "[1, 2]";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("[1, 2]", vm.Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Inspect_IsDisabledWhileTheBoxIsBlank_AndEnabledWhenThereIsText() => UiTest.Run(() =>
    {
        var (view, vm) = Show();
        var button = Find<Button>(view, "InspectButton");
        Assert.False(button.IsEffectivelyEnabled);

        Find<TextBox>(view, "InputBox").Text = "   ";
        Dispatcher.UIThread.RunJobs();
        Assert.False(button.IsEffectivelyEnabled);

        Find<TextBox>(view, "InputBox").Text = "[]";
        Dispatcher.UIThread.RunJobs();
        Assert.True(button.IsEffectivelyEnabled);
        Assert.Equal("[]", vm.Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheButtons_AreWiredToTheCommands() => UiTest.Run(async () =>
    {
        var picker    = new FakeFilePicker { File = new PickedFile("a.json", "[]", null) };
        var inspected = new List<string>();
        var closed    = 0;
        var (view, vm) = Show(picker, text => { inspected.Add(text); return Task.FromResult<string?>(null); }, () => closed++);

        await vm.FromFileCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(vm.FromFileCommand, Find<Button>(view, "FromFileButton").Command);
        Assert.Same(vm.InspectCommand,  Find<Button>(view, "InspectButton").Command);
        Assert.Same(vm.CancelCommand,   Find<Button>(view, "CancelButton").Command);
        Assert.Equal("[]", Find<TextBox>(view, "InputBox").Text);

        Find<Button>(view, "InspectButton").Command!.Execute(null);
        Find<Button>(view, "CancelButton").Command!.Execute(null);

        Assert.Equal(["[]"], inspected);
        Assert.Equal(1, closed);
    });

    [Fact]
    public Task TheMessage_IsShownOnlyWhenThereIsOne() => UiTest.Run(async () =>
    {
        var (view, vm) = Show(onInspect: _ => Task.FromResult<string?>("It did not work."));
        Assert.False(Visible(view, "MessageText"));

        vm.Text = "[]";
        await vm.InspectCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();

        Assert.True(Visible(view, "MessageText"));
        Assert.Equal("It did not work.", Find<TextBlock>(view, "MessageText").Text);

        vm.Text = "[1]";
        Dispatcher.UIThread.RunJobs();
        Assert.False(Visible(view, "MessageText"));
    });

    [Fact]
    public Task TheMainWindow_ShowsTheDialogAsAnOverlay_AndTheBoxTakesTheFocus() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var vm = db.CreateMainViewModel(new FakeFilePicker());
        await vm.LoadAsync();
        var window = new MainWindow { DataContext = vm };
        window.DataTemplates.Add(new ViewLocator());   // the test application has none of the real one's data templates
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var row = vm.Groups.SelectMany(g => g.Accounts).Single(a => a.Id == db.AccountId);

        await vm.ImportTransactionsToAccountCommand.ExecuteAsync(row);
        Dispatcher.UIThread.RunJobs();

        var view = window.GetVisualDescendants().OfType<ImportInputView>().Single();
        Assert.False(window.GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "MainLayout").IsEnabled);
        Assert.Same(Find<TextBox>(view, "InputBox"), window.FocusManager?.GetFocusedElement());
    });
}
