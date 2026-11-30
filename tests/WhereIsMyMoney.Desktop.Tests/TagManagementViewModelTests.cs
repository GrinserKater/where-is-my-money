using CommunityToolkit.Mvvm.Input;
using System.Windows.Input;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;

namespace WhereIsMyMoney.Desktop.Tests;

public class TagManagementViewModelTests
{
    private static async Task<(TagManagementViewModel Vm, TestDatabase Db)> CreateAsync(Action? onClose = null)
    {
        var db = new TestDatabase();
        var vm = new TagManagementViewModel(db.Tags, onClose ?? (() => { }));
        await vm.LoadAsync();
        return (vm, db);
    }

    private static Task Run(ICommand? command) => ((IAsyncRelayCommand)command!).ExecuteAsync(null);

    private static async Task AddAsync(TagManagementViewModel vm, string name)
    {
        vm.StartAddCommand.Execute(null);
        vm.NewName = name;
        await vm.ConfirmAddCommand.ExecuteAsync(null);
    }

    [Fact]
    public async Task Texts_UseTagWording()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;

        Assert.Equal("Tags", vm.Title);
        Assert.Equal("Add Tag", vm.AddButtonText);
        Assert.Equal("No tags yet. Add one below.", vm.EmptyText);
        Assert.Equal("Tag name", vm.NamePlaceholder);
        Assert.True(vm.IsEmpty);
    }

    [Fact]
    public async Task LoadAsync_ListsTagsAlphabetically_IncludingArchivedOnes()
    {
        using var db = new TestDatabase();
        await db.AddTagAsync("work");
        await db.AddTagAsync("Holiday");
        await db.AddTagAsync("gift", isArchived: true);
        var vm = new TagManagementViewModel(db.Tags, () => { });

        await vm.LoadAsync();

        Assert.Equal(["gift", "Holiday", "work"], vm.Items.Select(r => r.Name));
        Assert.True(vm.Items.Single(r => r.Name == "gift").IsArchived);
        Assert.False(vm.IsEmpty);
    }

    [Fact]
    public async Task Add_AppendsTheTag_AndClosesTheForm()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;

        await AddAsync(vm, "  holiday ");

        Assert.Equal(["holiday"], vm.Items.Select(r => r.Name));
        Assert.False(vm.IsAdding);
        Assert.Null(vm.Error);
    }

    [Theory]
    [InlineData("holiday")]
    [InlineData("HOLIDAY")]
    public async Task Add_RejectsADuplicate_InAnyCase_AndShowsAMessage(string duplicate)
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        await AddAsync(vm, "holiday");

        await AddAsync(vm, duplicate);

        Assert.Equal("A tag with this name already exists.", vm.Error);
        Assert.Single(vm.Items);
        Assert.True(vm.IsAdding);
    }

    [Fact]
    public async Task Add_RejectsTheNameOfAnArchivedTag()
    {
        using var db = new TestDatabase();
        await db.AddTagAsync("old", isArchived: true);
        var vm = new TagManagementViewModel(db.Tags, () => { });
        await vm.LoadAsync();

        await AddAsync(vm, "Old");

        Assert.Equal("A tag with this name already exists.", vm.Error);
        Assert.Single(vm.Items);
    }

    [Fact]
    public async Task Add_AcceptsAName_OfExactlyTheMaximumLength()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        var name = new string('a', Tag.MaxNameLength);

        await AddAsync(vm, name);

        Assert.Null(vm.Error);
        Assert.Equal([name], vm.Items.Select(r => r.Name));
    }

    [Fact]
    public async Task Add_CutsANameOverTheLimit_InsteadOfRejectingIt()
    {
        // the name box does not let the user type more; this is for a name that got there some other way (#41)
        var (vm, db) = await CreateAsync();
        using var _ = db;

        await AddAsync(vm, new string('a', Tag.MaxNameLength + 1));

        Assert.Null(vm.Error);
        Assert.Equal([new string('a', Tag.MaxNameLength)], vm.Items.Select(r => r.Name));
        Assert.False(vm.IsAdding);
    }

    [Fact]
    public async Task Add_MeasuresTheTrimmedName()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;

        await AddAsync(vm, "  " + new string('a', Tag.MaxNameLength) + "  ");

        Assert.Null(vm.Error);
        Assert.Single(vm.Items);
    }

    [Fact]
    public async Task Rename_ChangesTheName()
    {
        using var db = new TestDatabase();
        await db.AddTagAsync("holiday");
        var vm = new TagManagementViewModel(db.Tags, () => { });
        await vm.LoadAsync();
        var row = vm.Items.Single();

        row.StartEditCommand!.Execute(null);
        row.PendingName = "trip";
        await Run(row.ConfirmEditCommand);

        Assert.Equal(["trip"], vm.Items.Select(r => r.Name));
        Assert.False(vm.Items.Single().IsEditing);
    }

    [Fact]
    public async Task Rename_CutsANameOverTheLimit_InsteadOfRejectingIt()
    {
        using var db = new TestDatabase();
        await db.AddTagAsync("holiday");
        var vm = new TagManagementViewModel(db.Tags, () => { });
        await vm.LoadAsync();
        var row = vm.Items.Single();

        row.StartEditCommand!.Execute(null);
        row.PendingName = new string('b', Tag.MaxNameLength + 1);
        await Run(row.ConfirmEditCommand);

        Assert.Null(vm.Error);
        Assert.Equal([new string('b', Tag.MaxNameLength)], vm.Items.Select(r => r.Name));
        Assert.False(vm.Items.Single().IsEditing);
    }

    [Fact]
    public async Task Rename_RejectsTheNameOfAnotherTag_ButAllowsKeepingItsOwnInOtherCase()
    {
        using var db = new TestDatabase();
        await db.AddTagAsync("holiday");
        await db.AddTagAsync("work");
        var vm = new TagManagementViewModel(db.Tags, () => { });
        await vm.LoadAsync();
        var holiday = vm.Items.Single(r => r.Name == "holiday");

        holiday.StartEditCommand!.Execute(null);
        holiday.PendingName = "WORK";
        await Run(holiday.ConfirmEditCommand);
        Assert.Equal("A tag with this name already exists.", vm.Error);

        holiday.PendingName = "Holiday";
        await Run(holiday.ConfirmEditCommand);
        Assert.Null(vm.Error);
        Assert.Contains(vm.Items, r => r.Name == "Holiday");
    }

    [Fact]
    public async Task Delete_RemovesAnUnusedTag()
    {
        using var db = new TestDatabase();
        await db.AddTagAsync("holiday");
        var vm = new TagManagementViewModel(db.Tags, () => { });
        await vm.LoadAsync();
        var row = vm.Items.Single();
        Assert.False(row.ArchivesOnDelete);

        await Run(row.DeleteCommand);

        Assert.Empty(vm.Items);
        Assert.True(vm.IsEmpty);
    }

    [Fact]
    public async Task Delete_ArchivesATagUsedByATransaction()
    {
        using var db = new TestDatabase();
        var tag = await db.AddTagAsync("holiday");
        await db.AddTransactionAsync(tagIds: tag.Id);
        var vm = new TagManagementViewModel(db.Tags, () => { });
        await vm.LoadAsync();
        var row = vm.Items.Single();
        Assert.True(row.ArchivesOnDelete);

        await Run(row.DeleteCommand);

        var archived = vm.Items.Single();
        Assert.True(archived.IsArchived);
        Assert.Null(vm.Error);
    }

    [Fact]
    public async Task Unarchive_RestoresTheTag()
    {
        using var db = new TestDatabase();
        await db.AddTagAsync("old", isArchived: true);
        var vm = new TagManagementViewModel(db.Tags, () => { });
        await vm.LoadAsync();

        await Run(vm.Items.Single().UnarchiveCommand);

        Assert.False(vm.Items.Single().IsArchived);
    }

    [Fact]
    public async Task CancelAdd_ClearsTheFormAndTheError()
    {
        var (vm, db) = await CreateAsync();
        using var _ = db;
        await AddAsync(vm, new string('a', 30));

        vm.CancelAddCommand.Execute(null);

        Assert.False(vm.IsAdding);
        Assert.Equal(string.Empty, vm.NewName);
        Assert.Null(vm.Error);
    }

    [Fact]
    public async Task CloseCommand_InvokesTheCloseCallback()
    {
        var closed = 0;
        var (vm, db) = await CreateAsync(() => closed++);
        using var _ = db;

        vm.CloseCommand.Execute(null);

        Assert.Equal(1, closed);
    }

    [Fact]
    public async Task OtherManagementScreens_StillAcceptLongNames()
    {
        using var db = new TestDatabase();
        var vm = new CounterpartiesViewModel(db.Counterparties, () => { });
        await vm.LoadAsync();

        vm.Payees.StartAddCommand.Execute(null);
        vm.Payees.NewName = new string('x', 60);
        await vm.Payees.ConfirmAddCommand.ExecuteAsync(null);

        Assert.Null(vm.Payees.Error);
        Assert.Single(vm.Payees.Items);
    }
}
