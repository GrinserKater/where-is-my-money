using WhereIsMyMoney.Desktop.Services;
using WhereIsMyMoney.Desktop.ViewModels;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>The dialog in which the JSON of an import is pasted or loaded from a file (#99).</summary>
public class ImportInputViewModelTests
{
    private static ImportInputViewModel Vm(
        FakeFilePicker? picker = null, Func<string, Task<string?>>? onInspect = null, Action? onClose = null) =>
        new(picker ?? new FakeFilePicker(), onInspect ?? (_ => Task.FromResult<string?>(null)), onClose ?? (() => { }));

    [Fact]
    public void TheDialogStartsEmpty_AndHasATitle()
    {
        var vm = Vm();

        Assert.Equal("Import Transactions", vm.Title);
        Assert.Equal("", vm.Text);
        Assert.Null(vm.Message);
        Assert.False(vm.HasMessage);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData(" \r\n\t ", false)]
    [InlineData("[]", true)]
    [InlineData("  x ", true)]
    public void Inspect_IsPossibleOnlyForATextThatIsNotBlank(string text, bool expected)
    {
        var vm = Vm();

        vm.Text = text;

        Assert.Equal(expected, vm.InspectCommand.CanExecute(null));
    }

    [Fact]
    public void TheButtonIsToldWhenTheTextChanges()
    {
        var vm      = Vm();
        var changes = 0;
        vm.InspectCommand.CanExecuteChanged += (_, _) => changes++;

        vm.Text = "[]";
        Assert.True(changes > 0);
        var after = changes;
        vm.Text = "";
        Assert.True(changes > after);
    }

    [Fact]
    public async Task Inspect_GivesTheTextAsItIs_ToTheOneWhoInspects()
    {
        string? got = null;
        var vm = Vm(onInspect: text => { got = text; return Task.FromResult<string?>(null); });
        vm.Text = "  [ {} ]\n";

        await vm.InspectCommand.ExecuteAsync(null);

        Assert.Equal("  [ {} ]\n", got);
    }

    [Fact]
    public async Task Inspect_OfABlankText_DoesNothing_EvenWhenTheCommandIsRunDirectly()
    {
        var called = 0;
        var vm = Vm(onInspect: _ => { called++; return Task.FromResult<string?>(null); });
        vm.Text = "   ";

        await vm.InspectCommand.ExecuteAsync(null);

        Assert.Equal(0, called);
    }

    [Fact]
    public async Task WhenInspectingFails_TheMessageIsShown_AndTheTextStays()
    {
        var vm = Vm(onInspect: _ => Task.FromResult<string?>("It did not work."));
        vm.Text = "[]";

        await vm.InspectCommand.ExecuteAsync(null);

        Assert.Equal("It did not work.", vm.Message);
        Assert.True(vm.HasMessage);
        Assert.Equal("[]", vm.Text);
    }

    [Fact]
    public async Task TheMessage_GoesAway_WhenTheTextIsEdited()
    {
        var vm = Vm(onInspect: _ => Task.FromResult<string?>("It did not work."));
        vm.Text = "[]";
        await vm.InspectCommand.ExecuteAsync(null);

        vm.Text = "[{}]";

        Assert.Null(vm.Message);
        Assert.False(vm.HasMessage);
    }

    [Fact]
    public async Task TheMessage_GoesAway_WhenInspectingAgain()
    {
        string? answer = "It did not work.";
        var vm = Vm(onInspect: _ => Task.FromResult<string?>(answer));
        vm.Text = "[]";
        await vm.InspectCommand.ExecuteAsync(null);
        Assert.NotNull(vm.Message);

        answer = null;
        await vm.InspectCommand.ExecuteAsync(null);

        Assert.Null(vm.Message);
    }

    [Fact]
    public async Task WhileInspecting_NeitherInspectNorFromFile_CanBeStartedAgain()
    {
        var gate = new TaskCompletionSource<string?>();
        var vm   = Vm(onInspect: _ => gate.Task);
        vm.Text = "[]";

        var running = vm.InspectCommand.ExecuteAsync(null);

        Assert.True(vm.IsBusy);
        Assert.False(vm.InspectCommand.CanExecute(null));
        Assert.False(vm.FromFileCommand.CanExecute(null));
        gate.SetResult(null);
        await running;
        Assert.False(vm.IsBusy);
        Assert.True(vm.InspectCommand.CanExecute(null));
        Assert.True(vm.FromFileCommand.CanExecute(null));
    }

    [Fact]
    public async Task TheButtonOfTheFile_IsToldWhenInspectingStartsAndEnds()
    {
        var gate    = new TaskCompletionSource<string?>();
        var vm      = Vm(onInspect: _ => gate.Task);
        vm.Text = "[]";
        var changes = 0;
        vm.FromFileCommand.CanExecuteChanged += (_, _) => changes++;

        var running = vm.InspectCommand.ExecuteAsync(null);
        Assert.Equal(1, changes);
        gate.SetResult(null);
        await running;

        Assert.Equal(2, changes);
    }

    [Fact]
    public async Task IfInspectingThrows_TheDialogIsNotLeftBusy()
    {
        var vm = Vm(onInspect: _ => throw new InvalidOperationException("boom"));
        vm.Text = "[]";

        await Assert.ThrowsAsync<InvalidOperationException>(() => vm.InspectCommand.ExecuteAsync(null));

        Assert.False(vm.IsBusy);
    }

    // ── From file ────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task FromFile_PutsTheTextOfTheFileInTheBox_ReplacingWhatWasThere()
    {
        var picker = new FakeFilePicker { File = new PickedFile("orders.json", "[{\"a\":1}]", null) };
        var vm     = Vm(picker);
        vm.Text = "old text";

        await vm.FromFileCommand.ExecuteAsync(null);

        Assert.Equal(1, picker.Calls);
        Assert.Equal("[{\"a\":1}]", vm.Text);
        Assert.Null(vm.Message);
        Assert.True(vm.InspectCommand.CanExecute(null));
    }

    [Fact]
    public async Task CancellingTheChoiceOfTheFile_ChangesNothing()
    {
        var picker = new FakeFilePicker { File = null };
        var vm     = Vm(picker);
        vm.Text = "typed text";

        await vm.FromFileCommand.ExecuteAsync(null);

        Assert.Equal(1, picker.Calls);
        Assert.Equal("typed text", vm.Text);
        Assert.Null(vm.Message);
    }

    [Fact]
    public async Task AFileThatCannotBeRead_ShowsAMessage_AndTheTextStays()
    {
        var picker = new FakeFilePicker { File = new PickedFile("broken.json", null, "Access denied.") };
        var vm     = Vm(picker);
        vm.Text = "typed text";

        await vm.FromFileCommand.ExecuteAsync(null);

        Assert.Equal("The file could not be read: Access denied.", vm.Message);
        Assert.Equal("typed text", vm.Text);
    }

    [Fact]
    public async Task ALaterFileThatIsRead_ClearsTheMessageOfAnEarlierOne()
    {
        var picker = new FakeFilePicker { File = new PickedFile("broken.json", null, "Access denied.") };
        var vm     = Vm(picker);
        await vm.FromFileCommand.ExecuteAsync(null);
        Assert.NotNull(vm.Message);

        picker.File = new PickedFile("ok.json", "[]", null);
        await vm.FromFileCommand.ExecuteAsync(null);

        Assert.Null(vm.Message);
        Assert.Equal("[]", vm.Text);
    }

    [Fact]
    public async Task ALoadedFile_WithTheSameTextAsBefore_StillClearsTheMessage()
    {
        var picker = new FakeFilePicker { File = new PickedFile("ok.json", "[]", null) };
        var vm     = Vm(picker, onInspect: _ => Task.FromResult<string?>("It did not work."));
        await vm.FromFileCommand.ExecuteAsync(null);
        await vm.InspectCommand.ExecuteAsync(null);
        Assert.NotNull(vm.Message);

        await vm.FromFileCommand.ExecuteAsync(null);   // the same text again: no change of the text to clear the message

        Assert.Null(vm.Message);
    }

    // ── Cancel ───────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Cancel_ClosesTheDialog()
    {
        var closed = 0;
        var vm = Vm(onClose: () => closed++);

        vm.CancelCommand.Execute(null);

        Assert.Equal(1, closed);
    }
}
