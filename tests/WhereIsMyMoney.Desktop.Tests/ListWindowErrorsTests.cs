using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.Controls;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;
using WhereIsMyMoney.Shared.Results;
using static WhereIsMyMoney.Desktop.Tests.LimitedListFieldsTests;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>
/// The errors of adding and renaming a name in the Categories, Payees, Payers and Tags windows are shown right under the name
/// box they are about (#41). The line under the list is for the errors that belong to no field.
/// </summary>
public class ListWindowErrorsTests
{
    private const string Red = "#EF5350";

    public static TheoryData<string, int> Windows => LimitedListFieldsTests.Windows;

    private static TextBlock? Shown(Control root, string name) =>
        root.GetVisualDescendants().OfType<TextBlock>().SingleOrDefault(t => t.Name == name && t.IsEffectivelyVisible);

    private static LimitedField FieldOf(TextBox box) => box.GetVisualAncestors().OfType<LimitedField>().First();

    private static void AssertRightUnder(TextBlock error, Control above, Control root)
    {
        Assert.InRange(Top(error, root) - Bottom(above, root), 0, 8);
        Assert.Equal(Left(above, root), Left(error, root), 1);
    }

    private static void AssertRed(TextBlock error)
    {
        var brush = Assert.IsAssignableFrom<ISolidColorBrush>(error.Foreground);
        Assert.Equal(Color.Parse(Red), brush.Color);
        Assert.Equal(12, error.FontSize);
    }

    // ── Adding ──────────────────────────────────────────────────────────────────

    private static async Task<Screen> OpenWithAddErrorAsync(string kind)
    {
        var s = await OpenWindowAsync(kind);
        StartAdd(s);
        s.Vm.NewName = "old";   // exists already
        await ConfirmAddAsync(s);
        Flush();
        return s;
    }

    [Theory]
    [MemberData(nameof(Windows))]
    public Task Add_AnError_IsShownRightUnderTheNameBox_NotOnTheListLine(string kind, int _) => UiTest.Run(async () =>
    {
        using var s = await OpenWithAddErrorAsync(kind);

        Assert.NotNull(s.Vm.Error);
        var error = Shown(s.View, "AddFormErrorText");
        Assert.NotNull(error);
        Assert.Equal(s.Vm.Error, error.Text);
        AssertRightUnder(error, FieldOf(s.NewNameBox), s.View);
        AssertRed(error);
        Assert.Null(Shown(s.View, "ListErrorText"));
    });

    [Theory]
    [MemberData(nameof(Windows))]
    public Task Add_WithoutAnError_ShowsNoErrorLine(string kind, int _) => UiTest.Run(async () =>
    {
        using var s = await OpenWindowAsync(kind);

        StartAdd(s);

        Assert.Null(Shown(s.View, "AddFormErrorText"));
        Assert.Null(Shown(s.View, "ListErrorText"));
        Assert.Null(s.Vm.AddFormError);
    });

    [Theory]
    [MemberData(nameof(Windows))]
    public Task Add_TheError_IsUnderTheLimitMessage_WhenBothAreShown(string kind, int max) => UiTest.Run(async () =>
    {
        using var s = await OpenWithAddErrorAsync(kind);

        s.Vm.NewName = new string('x', max);   // the error stays until the next action; the limit is reached now
        Flush();

        var message = MessageBlockUnder(s.View, s.NewNameBox);
        var error   = Shown(s.View, "AddFormErrorText");
        Assert.True(message.IsEffectivelyVisible);
        Assert.NotNull(error);
        Assert.InRange(Top(error, s.View) - Bottom(message, s.View), 0, 8);
    });

    [Theory]
    [MemberData(nameof(Windows))]
    public Task Add_TheError_GoesWhenTheFormIsCancelled(string kind, int _) => UiTest.Run(async () =>
    {
        using var s = await OpenWithAddErrorAsync(kind);

        s.Vm.CancelAddCommand.Execute(null);
        Flush();

        Assert.Null(s.Vm.Error);
        Assert.Null(s.Vm.AddFormError);
        Assert.Null(Shown(s.View, "AddFormErrorText"));
    });

    [Theory]
    [MemberData(nameof(Windows))]
    public Task Add_TheError_GoesWhenTheNameIsAdded(string kind, int _) => UiTest.Run(async () =>
    {
        using var s = await OpenWithAddErrorAsync(kind);

        s.Vm.NewName = "fresh";
        await ConfirmAddAsync(s);
        Flush();

        Assert.Null(s.Vm.Error);
        Assert.Null(Shown(s.View, "AddFormErrorText"));
        Assert.Contains("fresh", s.Vm.Rows.Select(r => r.Name));
    });

    [Theory]
    [MemberData(nameof(Windows))]
    public Task Add_TheError_IsNotShownInARow_OrOnTheListLine(string kind, int _) => UiTest.Run(async () =>
    {
        using var s = await OpenWithAddErrorAsync(kind);

        Assert.Null(s.Row.EditError);
        Assert.Null(s.Vm.ListError);
        Assert.Null(Shown(s.View, "EditErrorText"));
    });

    [Fact]
    public Task Add_ASubcategoryNamedLikeItsParent_IsShownUnderTheNameBox() => UiTest.Run(async () =>
    {
        using var s = await OpenWindowAsync("Categories");
        var vm = (CategoryManagementViewModel)s.Vm;
        StartAdd(s);
        vm.SelectedNewParent = vm.Items.Single(r => r.Name == "old");
        vm.NewName           = "old";

        await ConfirmAddAsync(s);
        Flush();

        var error = Shown(s.View, "AddFormErrorText");
        Assert.NotNull(error);
        Assert.Equal("A subcategory cannot have the same name as its parent.", error.Text);
        AssertRightUnder(error, FieldOf(s.NewNameBox), s.View);
    });

    // ── Renaming ────────────────────────────────────────────────────────────────

    private static async Task<Screen> OpenWithRenameErrorAsync(string kind)
    {
        var s = await OpenWindowAsync(kind, withOther: true);
        StartEdit(s);
        s.Row.PendingName = "other";   // exists already
        await ConfirmEditAsync(s.Row);
        Flush();
        return s;
    }

    [Theory]
    [MemberData(nameof(Windows))]
    public Task Rename_AnError_IsShownRightUnderTheNameBoxOfTheRow_NotOnTheListLine(string kind, int _) => UiTest.Run(async () =>
    {
        using var s = await OpenWithRenameErrorAsync(kind);

        Assert.NotNull(s.Vm.Error);
        Assert.Equal(s.Vm.Error, s.Row.EditError);
        var error = Shown(s.View, "EditErrorText");
        Assert.NotNull(error);
        Assert.Equal(s.Vm.Error, error.Text);
        AssertRightUnder(error, FieldOf(s.EditNameBox), s.View);
        AssertRed(error);
        Assert.Null(s.Vm.ListError);
        Assert.Null(s.Vm.AddFormError);
        Assert.Null(Shown(s.View, "ListErrorText"));
        Assert.Null(Shown(s.View, "AddFormErrorText"));
    });

    [Theory]
    [MemberData(nameof(Windows))]
    public Task Rename_TheError_IsUnderTheLimitMessage_WhenBothAreShown(string kind, int max) => UiTest.Run(async () =>
    {
        using var s = await OpenWithRenameErrorAsync(kind);

        s.Row.PendingName = new string('x', max);
        Flush();

        var message = MessageBlockUnder(s.View, s.EditNameBox);
        var error   = Shown(s.View, "EditErrorText");
        Assert.True(message.IsEffectivelyVisible);
        Assert.NotNull(error);
        Assert.InRange(Top(error, s.View) - Bottom(message, s.View), 0, 8);
    });

    [Theory]
    [MemberData(nameof(Windows))]
    public Task Rename_TheError_StaysWithItsRow(string kind, int _) => UiTest.Run(async () =>
    {
        using var s = await OpenWithRenameErrorAsync(kind);

        s.Other.StartEditCommand!.Execute(null);   // another row is edited as well
        Flush();

        Assert.NotNull(s.Row.EditError);
        Assert.Null(s.Other.EditError);
        Assert.Single(s.View.GetVisualDescendants().OfType<TextBlock>(), t => t.Name == "EditErrorText" && t.IsEffectivelyVisible);
    });

    [Theory]
    [MemberData(nameof(Windows))]
    public Task Rename_TheError_GoesWhenTheEditIsCancelled(string kind, int _) => UiTest.Run(async () =>
    {
        using var s = await OpenWithRenameErrorAsync(kind);

        s.Row.CancelEditCommand!.Execute(null);
        Flush();

        Assert.Null(s.Vm.Error);
        Assert.Null(s.Row.EditError);
        Assert.Null(Shown(s.View, "EditErrorText"));
    });

    [Theory]
    [MemberData(nameof(Windows))]
    public Task Rename_TheError_GoesWhenTheNameIsSaved(string kind, int _) => UiTest.Run(async () =>
    {
        using var s = await OpenWithRenameErrorAsync(kind);

        s.Row.PendingName = "renamed";
        await ConfirmEditAsync(s.Row);
        Flush();

        Assert.Null(s.Vm.Error);
        Assert.Null(Shown(s.View, "EditErrorText"));
        Assert.Contains("renamed", s.Vm.Rows.Select(r => r.Name));
    });

    [Theory]
    [MemberData(nameof(Windows))]
    public Task Rename_ANewError_MovesFromOneRowToTheOther(string kind, int _) => UiTest.Run(async () =>
    {
        using var s = await OpenWithRenameErrorAsync(kind);
        var first = s.Row;

        s.Other.StartEditCommand!.Execute(null);
        s.Other.PendingName = "old";   // exists already
        await ConfirmEditAsync(s.Other);
        Flush();

        Assert.Null(first.EditError);
        Assert.NotNull(s.Other.EditError);
        Assert.Single(s.View.GetVisualDescendants().OfType<TextBlock>(), t => t.Name == "EditErrorText" && t.IsEffectivelyVisible);
    });

    // ── The errors that belong to no field, and the failures of the agent ──────

    /// <summary>An agent of tags with one tag, whose writes fail.</summary>
    private sealed class FailingTagAgent : ITagAgent
    {
        private static readonly Tag One = new() { Id = Guid.CreateVersion7(), Name = "old" };

        public Task<Result<IReadOnlyList<Tag>>> FetchAllAsync() => Task.FromResult(Result<IReadOnlyList<Tag>>.Success([One]));
        public Task<Result<IReadOnlyDictionary<Guid, int>>> FetchTransactionCountsAsync() =>
            Task.FromResult(Result<IReadOnlyDictionary<Guid, int>>.Success(new Dictionary<Guid, int>()));
        public Task<Result> AddAsync(Tag item)       => Task.FromResult(Result.Failure(new Exception("add failed")));
        public Task<Result> UpdateAsync(Tag item)    => Task.FromResult(Result.Failure(new Exception("update failed")));
        public Task<Result> DeleteAsync(Tag item)    => Task.FromResult(Result.Failure(new Exception("The tag cannot be deleted.")));
        public Task<Result> UnarchiveAsync(Tag item) => Task.FromResult(Result.Failure(new Exception("The tag cannot be restored.")));
        public Task<Result<int>> CountTransactionsAsync(Guid id) => throw new NotImplementedException();
        public Task<Result> ArchiveAsync(Tag item) => throw new NotImplementedException();
    }

    private static async Task<(TagManagementViewModel Vm, TagManagementView View)> OpenFailingTagsAsync()
    {
        var vm = new TagManagementViewModel(new FailingTagAgent(), () => { });
        await vm.LoadAsync();
        var view   = new TagManagementView { DataContext = vm };
        var window = new Window { Content = view, Width = 700, Height = 800 };
        window.Show();
        Flush();
        return (vm, view);
    }

    [Fact]
    public Task Delete_AnError_StaysOnTheListLine() => UiTest.Run(async () =>
    {
        var (vm, view) = await OpenFailingTagsAsync();

        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)vm.Items.Single().DeleteCommand!).ExecuteAsync(null);
        Flush();

        var line = Shown(view, "ListErrorText");
        Assert.NotNull(line);
        Assert.Equal("The tag cannot be deleted.", line.Text);
        Assert.Equal(vm.Error, vm.ListError);
        Assert.Null(vm.AddFormError);
        Assert.Null(vm.Items.Single().EditError);
        Assert.Null(Shown(view, "AddFormErrorText"));
        Assert.Null(Shown(view, "EditErrorText"));
    });

    [Fact]
    public Task Add_AFailureOfTheAgent_IsShownUnderTheNameBox() => UiTest.Run(async () =>
    {
        var (vm, view) = await OpenFailingTagsAsync();
        vm.StartAddCommand.Execute(null);
        vm.NewName = "fresh";

        await vm.ConfirmAddCommand.ExecuteAsync(null);
        Flush();

        Assert.Equal("Failed to add tag.", Shown(view, "AddFormErrorText")?.Text);
        Assert.Null(Shown(view, "ListErrorText"));
    });

    [Fact]
    public Task Rename_AFailureOfTheAgent_IsShownUnderTheNameBoxOfTheRow() => UiTest.Run(async () =>
    {
        var (vm, view) = await OpenFailingTagsAsync();
        var row = vm.Items.Single();
        row.StartEditCommand!.Execute(null);
        row.PendingName = "renamed";

        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)row.ConfirmEditCommand!).ExecuteAsync(null);
        Flush();

        Assert.Equal("Failed to update tag.", Shown(view, "EditErrorText")?.Text);
        Assert.Null(Shown(view, "ListErrorText"));
        Assert.Null(vm.AddFormError);
        Assert.Null(vm.ListError);
    });

    [Fact]
    public Task AnErrorOfTheList_GoesWhenAnotherActionStarts() => UiTest.Run(async () =>
    {
        var (vm, view) = await OpenFailingTagsAsync();
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)vm.Items.Single().DeleteCommand!).ExecuteAsync(null);
        Assert.NotNull(vm.ListError);

        vm.StartAddCommand.Execute(null);
        Flush();

        Assert.Null(vm.Error);
        Assert.Null(Shown(view, "ListErrorText"));
    });
}
