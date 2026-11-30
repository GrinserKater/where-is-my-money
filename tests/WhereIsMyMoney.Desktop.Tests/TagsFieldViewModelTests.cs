using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;

namespace WhereIsMyMoney.Desktop.Tests;

public class TagsFieldViewModelTests
{
    private static Tag T(string name, bool archived = false) => new()
    {
        Id = Guid.CreateVersion7(), Name = name, IsArchived = archived,
    };

    private static TagsFieldViewModel Field(IEnumerable<Tag> all, params Tag[] onTransaction)
    {
        var field = new TagsFieldViewModel();
        field.Load(all, onTransaction.Select(t => t.Id));
        return field;
    }

    private static string[] Names(TagsFieldViewModel field) => field.Chips.Select(c => c.Name).ToArray();

    [Fact]
    public Task Load_ShowsTheTransactionsTagsAlphabetically_WithArchivedOnesMarked() => UiTest.Run(() =>
    {
        var work = T("work"); var holiday = T("Holiday"); var old = T("old", archived: true); var other = T("gift");
        var field = Field([work, holiday, old, other], work, old, holiday);

        Assert.Equal(["Holiday", "old", "work"], Names(field));
        Assert.True(field.Chips.Single(c => c.Name == "old").IsArchived);
        Assert.DoesNotContain(field.Chips, c => c.IsNew);
        Assert.Equal("3/5", field.CountText);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Suggestions_ExcludeArchivedTags_AndTagsAlreadyAdded() => UiTest.Run(() =>
    {
        var holiday = T("holiday"); var work = T("work"); var old = T("old", archived: true);
        var field = Field([holiday, work, old], holiday);

        Assert.Equal(["work"], field.Input.Items.Select(i => i.Name));
        return Task.CompletedTask;
    });

    [Fact]
    public Task Commit_OfANewName_AddsANewChip_AndClearsTheInput() => UiTest.Run(() =>
    {
        var field = Field([T("holiday")]);
        field.Input.Text = "  Kiosk ";

        var added = field.Commit();

        Assert.True(added);
        var chip = Assert.Single(field.Chips);
        Assert.Equal("Kiosk", chip.Name);
        Assert.True(chip.IsNew);
        Assert.Equal(string.Empty, field.Input.Text);
        Assert.Equal([chip.Id], field.TagIds);
        Assert.Equal([chip], field.NewChips);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Commit_OfAnExistingName_InAnyCase_UsesTheExistingTag() => UiTest.Run(() =>
    {
        var holiday = T("holiday");
        var field   = Field([holiday]);
        field.Input.Text = "HOLIDAY";

        field.Commit();

        var chip = Assert.Single(field.Chips);
        Assert.Equal(holiday.Id, chip.Id);
        Assert.Equal("holiday", chip.Name);
        Assert.False(chip.IsNew);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Commit_OfAPickedSuggestion_AddsThatTag() => UiTest.Run(() =>
    {
        var holiday = T("holiday"); var work = T("work");
        var field   = Field([holiday, work]);
        field.Input.Select(field.Input.Items.Single(i => i.Name == "work"));

        field.Commit();

        Assert.Equal([work.Id], field.TagIds);
        Assert.Equal(string.Empty, field.Input.Text);
        Assert.Null(field.Input.SelectedItem);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Commit_OfTheNameOfAnArchivedTag_IsRejected_WithAHint_AndKeepsTheText() => UiTest.Run(() =>
    {
        var field = Field([T("holiday"), T("old", archived: true)]);
        field.Input.Text = "OLD";

        var added = field.Commit();

        Assert.False(added);
        Assert.Equal("A tag named \"OLD\" is archived. Restore it in Tags first.", field.Message);
        Assert.Empty(field.Chips);
        Assert.Equal("OLD", field.Input.Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Commit_AcceptsExactlyTheMaximumLength() => UiTest.Run(() =>
    {
        var field = Field([]);
        field.Input.Text = new string('a', Tag.MaxNameLength);

        Assert.True(field.Commit());
        Assert.Equal([new string('a', Tag.MaxNameLength)], Names(field));
        Assert.Null(field.Message);
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(40, "")]                      // a longer name is cut to the limit
    [InlineData(24, "😀x")]                   // an emoji is never cut in two
    [InlineData(24, " bbbb")]                 // no space is left at the cut
    public Task Commit_OfALongerName_AddsTheCutName(int letters, string tail) => UiTest.Run(() =>
    {
        var field = Field([]);
        field.Input.Text = new string('a', letters) + tail;

        Assert.True(field.Commit());
        Assert.Equal([new string('a', Math.Min(letters, Tag.MaxNameLength))], Names(field));
        Assert.Null(field.Message);
        Assert.True(Assert.Single(field.Chips).IsNew);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Commit_OfALongerName_IsComparedAfterTheCut_WithTheTagsAlreadyAdded() => UiTest.Run(() =>
    {
        var existing = T(new string('a', Tag.MaxNameLength));
        var field    = Field([existing], existing);
        field.Input.Text = new string('a', Tag.MaxNameLength + 10);

        Assert.False(field.Commit());
        Assert.Equal("This tag is already added.", field.Message);
        Assert.Single(field.Chips);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Commit_OfATagAlreadyAdded_IsRejected() => UiTest.Run(() =>
    {
        var holiday = T("holiday");
        var field   = Field([holiday], holiday);
        field.Input.Text = "Holiday";

        Assert.False(field.Commit());

        Assert.Equal("This tag is already added.", field.Message);
        Assert.Single(field.Chips);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Commit_WithNothingTyped_DoesNothing_AndSucceeds() => UiTest.Run(() =>
    {
        var field = Field([T("holiday")]);
        field.Input.Text = "   ";

        Assert.True(field.Commit());

        Assert.Empty(field.Chips);
        Assert.Null(field.Message);
        return Task.CompletedTask;
    });

    [Fact]
    public Task WithFiveTags_TheFieldIsFull_AndCannotAddMore() => UiTest.Run(() =>
    {
        var tags  = Enumerable.Range(0, 6).Select(i => T($"tag{i}")).ToList();
        var field = Field(tags, tags.Take(5).ToArray());

        Assert.True(field.IsFull);
        Assert.False(field.CanAdd);
        Assert.Equal("5/5", field.CountText);
        Assert.Equal("Maximum of 5 tags.", field.FullNote);

        field.Input.Text = "tag5";
        Assert.False(field.Commit());
        Assert.Equal("A transaction can have at most 5 tags.", field.Message);
        Assert.Equal(5, field.Chips.Count);
        return Task.CompletedTask;
    });

    [Fact]
    public Task WithFiveTags_ANewNameIsRejectedToo_AndCreatesNothing() => UiTest.Run(() =>
    {
        var tags  = Enumerable.Range(0, 5).Select(i => T($"tag{i}")).ToList();
        var field = Field(tags, tags.ToArray());
        field.Input.Text = "brand new";

        Assert.False(field.Commit());

        Assert.Equal("A transaction can have at most 5 tags.", field.Message);
        Assert.Equal(5, field.Chips.Count);
        Assert.Empty(field.NewChips);
        return Task.CompletedTask;
    });

    [Fact]
    public Task AddingTheFifthTag_FillsTheField_AndRemovingOneFreesIt() => UiTest.Run(() =>
    {
        var tags  = Enumerable.Range(0, 5).Select(i => T($"tag{i}")).ToList();
        var field = Field(tags, tags.Take(4).ToArray());
        var changed = new List<string?>();
        field.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        field.Input.Text = "tag4";
        field.Commit();

        Assert.True(field.IsFull);
        Assert.Contains(nameof(field.IsFull), changed);
        Assert.Contains(nameof(field.CanAdd), changed);
        Assert.Contains(nameof(field.CountText), changed);

        field.Chips.First().RemoveCommand!.Execute(null);

        Assert.False(field.IsFull);
        Assert.True(field.CanAdd);
        Assert.Equal("4/5", field.CountText);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Removing_AChip_ReturnsTheTagToTheSuggestions_AndClearsTheMessage() => UiTest.Run(() =>
    {
        var holiday = T("holiday"); var work = T("work");
        var field   = Field([holiday, work], holiday);
        field.Input.Text = "old";
        field.Input.Text = "holiday";
        field.Commit();
        Assert.NotNull(field.Message);

        field.Chips.Single().RemoveCommand!.Execute(null);

        Assert.Null(field.Message);
        Assert.Empty(field.Chips);
        Assert.Equal(["holiday", "work"], field.Input.Items.Select(i => i.Name).Order());
        return Task.CompletedTask;
    });

    [Fact]
    public Task Message_DisappearsWhenTheTextChanges() => UiTest.Run(() =>
    {
        var field = Field([T("old", archived: true)]);
        field.Input.Text = "old";
        field.Commit();
        Assert.NotNull(field.Message);

        field.Input.Text = "olde";

        Assert.Null(field.Message);
        return Task.CompletedTask;
    });

    [Fact]
    public Task MarkCreated_RemovesTheChipFromTheNewOnes() => UiTest.Run(() =>
    {
        var field = Field([]);
        field.Input.Text = "Kiosk";
        field.Commit();

        field.NewChips.Single().MarkCreated();

        Assert.Empty(field.NewChips);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Key_ChangesWithTheChipsAndThePendingText_ButNotWithTheirOrder() => UiTest.Run(() =>
    {
        var a = T("a"); var b = T("b");
        var field = Field([a, b]);
        var empty = field.Key;

        field.Input.Text = "a"; field.Commit();
        var withA = field.Key;
        field.Input.Text = "b"; field.Commit();
        var withAb = field.Key;
        field.Input.Text = "pending";
        var withPending = field.Key;

        Assert.Equal(4, new[] { empty, withA, withAb, withPending }.Distinct().Count());

        var reversed = Field([a, b]);
        reversed.Input.Text = "b"; reversed.Commit();
        reversed.Input.Text = "a"; reversed.Commit();
        Assert.Equal(withAb, reversed.Key);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Changed_IsRaised_ForChipsAndPendingTextChanges() => UiTest.Run(() =>
    {
        var field = Field([T("holiday")]);
        var count = 0;
        field.Changed += (_, _) => count++;

        field.Input.Text = "x";
        var afterTyping = count;
        field.Commit();

        Assert.True(afterTyping > 0);
        Assert.True(count > afterTyping);
        return Task.CompletedTask;
    });

    [Fact]
    public Task CommitCommand_RunsCommit() => UiTest.Run(() =>
    {
        var field = Field([]);
        field.Input.Text = "Kiosk";

        field.CommitCommand.Execute(null);

        Assert.Equal(["Kiosk"], Names(field));
        return Task.CompletedTask;
    });

    [Fact]
    public Task CloseSuggestions_ClosesTheList_AndReportsIfItWasOpen() => UiTest.Run(() =>
    {
        var field = Field([T("holiday")]);
        Assert.False(field.CloseSuggestions());

        field.Input.IsDropDownOpen = true;

        Assert.True(field.CloseSuggestions());
        Assert.False(field.Input.IsDropDownOpen);
        return Task.CompletedTask;
    });
}
