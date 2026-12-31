namespace WhereIsMyMoney.ViewModels.Tests;

public class SuggestionFieldViewModelTests
{
    private static readonly SuggestionItem Food    = new(Guid.NewGuid(), "Food");
    private static readonly SuggestionItem Bread   = new(Guid.NewGuid(), "Bread", "Food");
    private static readonly SuggestionItem Travel  = new(Guid.NewGuid(), "Travel");
    private static readonly SuggestionItem Old     = new(Guid.NewGuid(), "Old", IsArchived: true);

    private static SuggestionFieldViewModel Field(int max = 0)
    {
        var field = new SuggestionFieldViewModel(max);
        field.SetItems([Food, Bread, Travel], ["Gone"]);
        return field;
    }

    [Fact]
    public void WithNoText_EveryEntryIsOffered()
    {
        Assert.Equal([Food, Bread, Travel], Field().Items);
    }

    [Fact]
    public void TheTypedText_FiltersByTheNameWhateverTheCase()
    {
        var field = Field();

        field.Text = "tRa";

        Assert.Equal([Travel], field.Items);
    }

    [Fact]
    public void TheTypedText_AlsoMatchesTheNameOfTheParent()
    {
        var field = Field();

        field.Text = "foo";

        Assert.Equal([Food, Bread], field.Items);
    }

    [Fact]
    public void ClearingTheText_OffersEveryEntryAgain()
    {
        var field = Field();
        field.Text = "tra";

        field.Text = string.Empty;

        Assert.Equal(3, field.Items.Count);
    }

    [Fact]
    public void AnEntryWithAParent_IsShownWithItsParent()
    {
        Assert.Equal("Food › Bread", Bread.Display);
        Assert.Equal("Food", Food.Display);
    }

    [Fact]
    public void PickingAnEntry_ShowsItsNameAndKeepsTheEntry()
    {
        var field = Field();

        field.Select(Travel);

        Assert.Same(Travel, field.SelectedItem);
        Assert.Equal("Travel", field.Text);
        Assert.True(field.HasInput);
    }

    [Fact]
    public void TypingSomethingElse_TakesThePickedEntryBack()
    {
        var field = Field();
        field.Select(Travel);

        field.Text = "Travel agency";

        Assert.Null(field.SelectedItem);
        Assert.True(field.HasInput);
    }

    [Fact]
    public void TypingTheNameOfThePickedEntry_KeepsIt()
    {
        var field = Field();
        field.Select(Travel);

        field.Text = "Travel";

        Assert.Same(Travel, field.SelectedItem);
    }

    [Fact]
    public void Clearing_TakesTheEntryAndTheTextBack()
    {
        var field = Field();
        field.Select(Travel);

        field.Clear();

        Assert.Null(field.SelectedItem);
        Assert.Equal(string.Empty, field.Text);
        Assert.False(field.HasInput);
        Assert.Equal(3, field.Items.Count);
    }

    [Fact]
    public void AnEntryIsFoundByItsName_WhateverTheCase()
    {
        var field = Field();

        Assert.Same(Travel, field.FindByName("TRAVEL"));
        Assert.Null(field.FindByName("Nothing"));
    }

    [Fact]
    public void TheNameOfAnArchivedEntry_IsRecognisedWhateverTheCase()
    {
        var field = Field();

        Assert.True(field.IsArchivedName("GONE"));
        Assert.False(field.IsArchivedName("Travel"));
    }

    [Fact]
    public void TheTextThatNamesAnArchivedEntryOnTheList_IsSaidToBeArchived()
    {
        var field = new SuggestionFieldViewModel();
        field.SetItems([Old, Food]);

        field.Text = "old";
        Assert.True(field.IsTextArchived);

        field.Text = "Food";
        Assert.False(field.IsTextArchived);
    }

    [Fact]
    public void TheKey_IsThePickedEntryOrTheNormalisedText()
    {
        var field = Field();
        Assert.Null(field.Key);

        field.Text = "  New Name ";
        Assert.Equal("new name", field.Key);

        field.Select(Travel);
        Assert.Equal(Travel.Id.ToString(), field.Key);
    }

    [Fact]
    public void ATextAsLongAsTheLimit_SaysSo_AndAShorterOneSaysNothing()
    {
        var field = Field(max: 5);

        field.Text = "1234";
        Assert.Null(field.Message);

        field.Text = "12345";
        Assert.Equal("Max 5 chars. Longer text will be cut.", field.Message);

        field.Text = "123456";
        Assert.Equal("Max 5 chars (now 6). Longer text will be cut.", field.Message);
    }

    [Fact]
    public void AnAddedEntry_IsOfferedAndFound()
    {
        var field = Field();
        var created = new SuggestionItem(Guid.NewGuid(), "Fresh");

        field.Add(created);

        Assert.Contains(created, field.Items);
        Assert.Same(created, field.FindByName("fresh"));
    }

    [Fact]
    public void ReplacingTheList_KeepsTheFilterOfTheTypedText()
    {
        var field = Field();
        field.Text = "tra";

        field.SetItems([Travel, Food]);

        Assert.Equal([Travel], field.Items);
    }
}
