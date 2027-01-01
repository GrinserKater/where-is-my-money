namespace WhereIsMyMoney.ViewModels.Tests;

public class ImportPromptViewModelTests
{
    private const string Polish = "Przeczytaj zdjęcie paragonu i odpowiedz samym JSON-em.\nKategorie: Żywność > Piekarnia, Zdrowie.\nWszystkie kwoty w złotych (zł), np. „12,50”.";

    private sealed class Setup
    {
        public FakePromptStore Store  { get; } = new();
        public List<string>    Copied { get; } = [];
        public bool CopyWorks { get; set; } = true;
        public int  Closed    { get; private set; }

        public ImportPromptViewModel Prompt(FakePromptStore? store = null) => new(store ?? Store, text =>
        {
            Copied.Add(text);
            return Task.FromResult(CopyWorks);
        }, () => Closed++);

        public async Task<ImportPromptViewModel> Loaded(FakePromptStore? store = null)
        {
            var prompt = Prompt(store);
            await prompt.LoadCommand.ExecuteAsync(null);
            return prompt;
        }
    }

    // ── Reading the kept prompt ─────────────────────────────────────────────────────────

    [Fact]
    public async Task TheKeptPrompt_IsReadIntoTheField()
    {
        var setup = new Setup();
        setup.Store.Stored = Polish;

        var prompt = await setup.Loaded();

        Assert.True(prompt.IsLoaded);
        Assert.Null(prompt.LoadError);
        Assert.Equal(Polish, prompt.Text);
        Assert.Equal("Prompt for AI", prompt.Title);
    }

    [Fact]
    public async Task WithNoKeptPrompt_TheFieldIsEmpty()
    {
        var prompt = await new Setup().Loaded();

        Assert.True(prompt.IsLoaded);
        Assert.Equal(string.Empty, prompt.Text);
    }

    [Fact]
    public async Task TheTextThatWasRead_IsNotKeptAgain()
    {
        var setup = new Setup();
        setup.Store.Stored = Polish;

        var prompt = await setup.Loaded();
        await prompt.FlushAsync();

        Assert.Empty(setup.Store.Saves);
    }

    [Fact]
    public async Task WhenTheKeptPromptCannotBeRead_TheScreenSaysSo_AndNothingCanBeKept_SoTheKeptOneIsNotLost()
    {
        var setup = new Setup();
        setup.Store.Stored    = Polish;
        setup.Store.LoadFails = true;
        var prompt = await setup.Loaded();

        Assert.False(prompt.IsLoaded);
        Assert.Equal("Failed to read the saved prompt. Please try again.", prompt.LoadError);

        prompt.Text = "something else";
        await prompt.FlushAsync();

        Assert.Empty(setup.Store.Saves);
        Assert.Equal(Polish, setup.Store.Stored);
        Assert.False(prompt.CopyCommand.CanExecute(null));
    }

    [Fact]
    public async Task ReadingAgainAfterAFailure_GivesTheKeptPrompt()
    {
        var setup = new Setup();
        setup.Store.Stored    = Polish;
        setup.Store.LoadFails = true;
        var prompt = await setup.Loaded();

        setup.Store.LoadFails = false;
        await prompt.LoadCommand.ExecuteAsync(null);

        Assert.True(prompt.IsLoaded);
        Assert.Null(prompt.LoadError);
        Assert.Equal(Polish, prompt.Text);
    }

    // ── Keeping the prompt ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task WhatIsTyped_IsKept()
    {
        var setup  = new Setup();
        var prompt = await setup.Loaded();

        prompt.Text = Polish;
        await prompt.FlushAsync();

        Assert.Equal(Polish, setup.Store.Stored);
        Assert.Null(prompt.SaveError);
    }

    [Fact]
    public async Task ThePromptThatWasKept_IsReadTheNextTime_InTheWayItWasWritten_AndAChangeIsReadToo()
    {
        var setup = new Setup();
        var first = await setup.Loaded();
        first.Text = Polish;
        await first.FlushAsync();

        var second = await setup.Loaded();
        Assert.Equal(Polish, second.Text);

        second.Text = Polish + "\nNowa reguła: opis zostaw pusty.";
        await second.FlushAsync();

        var third = await setup.Loaded();
        Assert.Equal(Polish + "\nNowa reguła: opis zostaw pusty.", third.Text);
    }

    [Fact]
    public async Task EmptyingTheField_KeepsAnEmptyPrompt()
    {
        var setup = new Setup();
        setup.Store.Stored = Polish;
        var prompt = await setup.Loaded();

        prompt.Text = string.Empty;
        await prompt.FlushAsync();

        Assert.Equal(string.Empty, setup.Store.Stored);
        Assert.Equal([string.Empty], setup.Store.Saves);
    }

    [Fact]
    public async Task WhileATextIsBeingKept_ALaterOneWaitsForIt_AndOnlyTheLastOfTheTextsTypedMeanwhileIsKept()
    {
        var setup  = new Setup();
        var prompt = await setup.Loaded();
        setup.Store.SaveGate = new TaskCompletionSource();

        prompt.Text = "a";
        prompt.Text = "ab";
        prompt.Text = "abc";
        Assert.Empty(setup.Store.Saves);

        setup.Store.SaveGate.SetResult();
        await prompt.FlushAsync();

        Assert.Equal(["a", "abc"], setup.Store.Saves);
        Assert.Equal("abc", setup.Store.Stored);
    }

    [Fact]
    public async Task WhenThePromptCannotBeKept_TheScreenSaysSo_AndALaterTryThatWorksTakesItAway()
    {
        var setup  = new Setup();
        var prompt = await setup.Loaded();
        setup.Store.SaveFails = true;

        prompt.Text = "a";
        await prompt.FlushAsync();
        Assert.Equal("Failed to save the prompt on this phone.", prompt.SaveError);
        Assert.True(prompt.HasSaveError);

        setup.Store.SaveFails = false;
        prompt.Text = "ab";
        await prompt.FlushAsync();

        Assert.Null(prompt.SaveError);
        Assert.Equal("ab", setup.Store.Stored);
    }

    // ── Copying ─────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Copy_PutsTheTextInTheClipboard_AndSaysSo()
    {
        var setup  = new Setup();
        var prompt = await setup.Loaded();
        prompt.Text = Polish;

        await prompt.CopyCommand.ExecuteAsync(null);

        Assert.Equal([Polish], setup.Copied);
        Assert.Equal("Prompt copied", prompt.CopyMessage);
    }

    [Fact]
    public async Task WhenTheClipboardRefuses_TheScreenSaysSo()
    {
        var setup  = new Setup { CopyWorks = false };
        var prompt = await setup.Loaded();
        prompt.Text = "x";

        await prompt.CopyCommand.ExecuteAsync(null);

        Assert.Equal("The prompt could not be copied.", prompt.CopyMessage);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \n ")]
    public async Task AnEmptyPrompt_CannotBeCopied(string text)
    {
        var prompt = await new Setup().Loaded();

        prompt.Text = text;

        Assert.False(prompt.CopyCommand.CanExecute(null));
    }

    [Fact]
    public async Task TheMessageOfACopy_GoesAwayWhenTheTextChanges()
    {
        var setup  = new Setup();
        var prompt = await setup.Loaded();
        prompt.Text = "x";
        await prompt.CopyCommand.ExecuteAsync(null);

        prompt.Text = "xy";

        Assert.Null(prompt.CopyMessage);
    }

    // ── Leaving ─────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Closing_LeavesTheScreenOnlyWhenTheTextIsKept()
    {
        var setup  = new Setup();
        var prompt = await setup.Loaded();
        setup.Store.SaveGate = new TaskCompletionSource();
        prompt.Text = "last words";

        var closing = prompt.CloseCommand.ExecuteAsync(null);
        Assert.Equal(0, setup.Closed);

        setup.Store.SaveGate.SetResult();
        await closing;

        Assert.Equal(1, setup.Closed);
        Assert.Equal("last words", setup.Store.Stored);
    }
}
