using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels.Tests;

public class TagsFieldViewModelTests
{
    private static readonly Tag Trip    = new() { Id = Guid.NewGuid(), Name = "trip" };
    private static readonly Tag Work    = new() { Id = Guid.NewGuid(), Name = "Work" };
    private static readonly Tag Old     = new() { Id = Guid.NewGuid(), Name = "old", IsArchived = true };

    private static TagsFieldViewModel Field(params Guid[] onTransaction)
    {
        var field = new TagsFieldViewModel();
        field.Load([Trip, Work, Old], onTransaction);
        return field;
    }

    [Fact]
    public void TheTagsOfTheTransaction_AreChips_InAlphabeticalOrder()
    {
        var field = Field(Work.Id, Trip.Id, Old.Id);

        Assert.Equal(["old", "trip", "Work"], field.Chips.Select(c => c.Name));
        Assert.True(field.Chips[0].IsArchived);
        Assert.Equal("3/5", field.CountText);
    }

    [Fact]
    public void TheTagsThatAreAdded_AreNotOfferedAgain_AndTheArchivedOnesAreNeverOffered()
    {
        var field = Field(Trip.Id);

        Assert.Equal(["Work"], field.Input.Items.Select(i => i.Name));
    }

    [Fact]
    public void ATypedExistingName_AddsThatTag_WhateverTheCase()
    {
        var field = Field();
        field.Input.Text = "WORK";

        Assert.True(field.Commit());

        var chip = Assert.Single(field.Chips);
        Assert.Equal(Work.Id, chip.Id);
        Assert.False(chip.IsNew);
        Assert.Equal(string.Empty, field.Input.Text);
    }

    [Fact]
    public void APickedEntry_AddsThatTag()
    {
        var field = Field();
        field.Input.Select(field.Input.Items.First(i => i.Name == "trip"));

        Assert.True(field.Commit());

        Assert.Equal(Trip.Id, Assert.Single(field.Chips).Id);
    }

    [Fact]
    public void ANewName_AddsANewTag_ThatIsCreatedLater()
    {
        var field = Field();
        field.Input.Text = "  fresh ";

        Assert.True(field.Commit());

        var chip = Assert.Single(field.Chips);
        Assert.Equal("fresh", chip.Name);
        Assert.True(chip.IsNew);
        Assert.Equal([chip], field.NewChips);

        chip.MarkCreated();
        Assert.Empty(field.NewChips);
    }

    [Fact]
    public void ANameThatIsAlreadyAdded_IsRefused_AndTheTextStays()
    {
        var field = Field(Trip.Id);
        field.Input.Text = "TRIP";

        Assert.False(field.Commit());

        Assert.Equal("This tag is already added.", field.Message);
        Assert.Equal("TRIP", field.Input.Text);
        Assert.Single(field.Chips);
    }

    [Fact]
    public void TheNameOfAnArchivedTag_IsRefused()
    {
        var field = Field();
        field.Input.Text = "OLD";

        Assert.False(field.Commit());

        Assert.Equal("A tag named \"OLD\" is archived. Restore it in Tags first.", field.Message);
        Assert.Empty(field.Chips);
    }

    [Fact]
    public void ASixthTag_IsRefused()
    {
        var field = Field();
        for (var i = 1; i <= Transaction.MaxTags; i++)
        {
            field.Input.Text = $"tag {i}";
            Assert.True(field.Commit());
        }

        Assert.True(field.IsFull);
        Assert.False(field.CanAdd);
        field.Input.Text = "one more";

        Assert.False(field.Commit());

        Assert.Equal("A transaction can have at most 5 tags.", field.Message);
        Assert.Equal(Transaction.MaxTags, field.Chips.Count);
    }

    [Fact]
    public void ASixthTagThatExists_IsRefusedToo()
    {
        var field = Field();
        for (var i = 1; i < Transaction.MaxTags; i++)
        {
            field.Input.Text = $"tag {i}";
            field.Commit();
        }
        field.Input.Text = "trip";
        field.Commit();

        field.Input.Text = "Work";

        Assert.False(field.Commit());
        Assert.Equal("A transaction can have at most 5 tags.", field.Message);
    }

    [Fact]
    public void NothingTyped_IsNothingToAdd()
    {
        var field = Field();
        field.Input.Text = "   ";

        Assert.True(field.Commit());

        Assert.Empty(field.Chips);
        Assert.False(field.HasPendingText);
    }

    [Fact]
    public void ANameLongerThanTheLimit_IsCut()
    {
        var field = Field();
        field.Input.Text = new string('x', Tag.MaxNameLength + 10);

        field.Commit();

        Assert.Equal(Tag.MaxNameLength, Assert.Single(field.Chips).Name.Length);
    }

    [Fact]
    public void RemovingAChip_OffersItsTagAgain_AndTakesAwayTheMessage()
    {
        var field = Field(Trip.Id);
        field.Input.Text = "trip";
        field.Commit();
        Assert.NotNull(field.Message);

        field.Chips[0].RemoveCommand!.Execute(null);

        Assert.Empty(field.Chips);
        Assert.Null(field.Message);
        Assert.Contains(field.Input.Items, i => i.Id == Trip.Id);
    }

    [Fact]
    public void TypingInTheField_TakesAwayTheMessage()
    {
        var field = Field(Trip.Id);
        field.Input.Text = "trip";
        field.Commit();

        field.Input.Text = "other";

        Assert.Null(field.Message);
    }

    [Fact]
    public void TheKey_ChangesWithTheChipsAndWithThePendingText()
    {
        var field = Field();
        var empty = field.Key;

        field.Input.Text = "abc";
        var pending = field.Key;
        field.Commit();
        var added = field.Key;

        Assert.NotEqual(empty, pending);
        Assert.NotEqual(pending, added);
    }

    [Fact]
    public void Changed_IsRaisedWhenTheChipsOrTheTextChange()
    {
        var field = Field();
        var raised = 0;
        field.Changed += (_, _) => raised++;

        field.Input.Text = "abc";
        field.Commit();
        field.Chips[0].RemoveCommand!.Execute(null);

        Assert.True(raised >= 3);
    }

    [Fact]
    public void TheIdsOfTheTags_AreThoseOfTheChips()
    {
        var field = Field(Trip.Id, Work.Id);

        Assert.Equal(new[] { Trip.Id, Work.Id }.Order(), field.TagIds.Order());
    }
}
