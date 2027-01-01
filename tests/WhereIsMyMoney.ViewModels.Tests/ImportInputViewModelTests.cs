namespace WhereIsMyMoney.ViewModels.Tests;

public class ImportInputViewModelTests
{
    private sealed class Setup
    {
        public FakeFilePicker Picker   { get; } = new();
        public List<string>   Inspected { get; } = [];
        public string?        InspectAnswer { get; set; }
        public int Prompts { get; private set; }
        public int Closed  { get; private set; }

        /// <summary>While it is set, an inspection waits until the test completes it.</summary>
        public TaskCompletionSource? Gate { get; set; }

        public ImportInputViewModel Input() => new("Main", Picker, async text =>
        {
            Inspected.Add(text);
            if (Gate is { } gate)
                await gate.Task;
            return InspectAnswer;
        }, () => Prompts++, () => Closed++);
    }

    [Fact]
    public void TheScreen_SaysTheAccountItImportsInto()
    {
        var input = new Setup().Input();

        Assert.Equal("Main", input.AccountName);
        Assert.Equal("Import Transactions", input.Title);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  \n ")]
    public void WithNoText_ThereIsNothingToInspect(string text)
    {
        var input = new Setup().Input();

        input.Text = text;

        Assert.False(input.InspectCommand.CanExecute(null));
    }

    [Fact]
    public async Task Inspect_HandsTheTextOver_AndShowsNothingWhenItWorked()
    {
        var setup = new Setup();
        var input = setup.Input();
        input.Text = "[ ]";

        Assert.True(input.InspectCommand.CanExecute(null));
        await input.InspectCommand.ExecuteAsync(null);

        Assert.Equal(["[ ]"], setup.Inspected);
        Assert.Null(input.Message);
        Assert.False(input.HasMessage);
        Assert.False(input.IsBusy);
    }

    [Fact]
    public async Task WhenTheInspectionSaysWhatWentWrong_ItIsShown_AndGoesAwayWhenTheTextChanges()
    {
        var setup = new Setup { InspectAnswer = "Failed to read the data. Please try again." };
        var input = setup.Input();
        input.Text = "[ ]";

        await input.InspectCommand.ExecuteAsync(null);

        Assert.Equal("Failed to read the data. Please try again.", input.Message);
        Assert.True(input.HasMessage);

        input.Text = "[ {} ]";
        Assert.Null(input.Message);
    }

    [Fact]
    public async Task WhileTheTextIsInspected_NeitherAnotherInspectionNorAFileIsPossible()
    {
        var setup = new Setup { Gate = new TaskCompletionSource() };
        var input = setup.Input();
        input.Text = "[ ]";

        var running = input.InspectCommand.ExecuteAsync(null);

        Assert.True(input.IsBusy);
        Assert.False(input.InspectCommand.CanExecute(null));
        Assert.False(input.FromFileCommand.CanExecute(null));

        setup.Gate.SetResult();
        await running;

        Assert.False(input.IsBusy);
        Assert.True(input.FromFileCommand.CanExecute(null));
    }

    // ── From file ───────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task FromFile_PutsTheTextOfTheFileInTheBox_AndAsksForAtMostTwoMegabytes()
    {
        var setup = new Setup();
        setup.Picker.Next = new PickedFile("[ { \"Total\": 1 } ]");
        var input = setup.Input();

        await input.FromFileCommand.ExecuteAsync(null);

        Assert.Equal("[ { \"Total\": 1 } ]", input.Text);
        Assert.Equal([2 * 1024 * 1024], setup.Picker.Requests);
        Assert.Equal(ImportInputViewModel.MaxFileBytes, setup.Picker.Requests[0]);
    }

    [Fact]
    public async Task WhenTheUserCancelsTheChoiceOfAFile_NothingChanges()
    {
        var setup = new Setup();
        var input = setup.Input();
        input.Text = "mine";

        await input.FromFileCommand.ExecuteAsync(null);

        Assert.Equal("mine", input.Text);
        Assert.Null(input.Message);
    }

    [Fact]
    public async Task AFileThatIsTooLarge_IsNotReadIntoTheBox_AndTheScreenSaysSo()
    {
        var setup = new Setup();
        setup.Picker.Next = new PickedFile(null, IsTooLarge: true);
        var input = setup.Input();
        input.Text = "mine";

        await input.FromFileCommand.ExecuteAsync(null);

        Assert.Equal("mine", input.Text);
        Assert.Equal("The file is too large (max 2 MB).", input.Message);
    }

    [Fact]
    public async Task AFileThatCannotBeRead_IsNotReadIntoTheBox_AndTheScreenSaysWhy()
    {
        var setup = new Setup();
        setup.Picker.Next = new PickedFile(null, "Access denied.");
        var input = setup.Input();

        await input.FromFileCommand.ExecuteAsync(null);

        Assert.Equal(string.Empty, input.Text);
        Assert.Equal("The file could not be read: Access denied.", input.Message);
    }

    [Fact]
    public async Task ALaterFileThatWorks_TakesTheMessageAway_EvenWhenItsTextIsTheSameAsBefore()
    {
        var setup = new Setup { InspectAnswer = "Failed." };
        setup.Picker.Next = new PickedFile("[ ]");
        var input = setup.Input();
        await input.FromFileCommand.ExecuteAsync(null);
        await input.InspectCommand.ExecuteAsync(null);
        Assert.NotNull(input.Message);

        await input.FromFileCommand.ExecuteAsync(null);   // the same text: the property does not change

        Assert.Null(input.Message);
    }

    // ── The prompt, and leaving ─────────────────────────────────────────────────────────

    [Fact]
    public void ThePromptButton_OpensThePromptScreen_AndCancelLeavesTheScreen()
    {
        var setup = new Setup();
        var input = setup.Input();

        input.OpenPromptCommand.Execute(null);
        input.CancelCommand.Execute(null);

        Assert.Equal(1, setup.Prompts);
        Assert.Equal(1, setup.Closed);
    }
}
