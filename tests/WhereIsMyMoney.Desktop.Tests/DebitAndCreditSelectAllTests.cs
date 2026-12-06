using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>"Select all" and "Deselect all" under the heading "Accounts" of the list of the accounts of Debit&amp;Credit.</summary>
public class DebitAndCreditSelectAllTests
{
    private static DebitAndCreditAccountRowViewModel Row(DebitAndCreditImportViewModel vm, string name) =>
        vm.Accounts.Single(a => a.Name == name);

    // ── What the buttons do ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task SelectAll_SelectsEveryAccount_WhateverWasSelectedBefore()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();
        Row(vm, "Main").IsSelected  = false;
        Row(vm, "Swiss").IsSelected = false;

        vm.SelectAllCommand.Execute(null);

        Assert.All(vm.Accounts, a => Assert.True(a.IsSelected));
        Assert.Equal("To import: 5 transactions", vm.ToImportText);
    }

    [Fact]
    public async Task SelectAll_AlsoSelectsAnAccountThatCannotBeImported()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();
        Row(vm, "Swiss").IsSelected = false;   // its currency is not known to WIMM

        vm.SelectAllCommand.Execute(null);

        Assert.True(Row(vm, "Swiss").IsSelected);
        Assert.True(Row(vm, "Swiss").HasProblem);
    }

    [Fact]
    public async Task DeselectAll_RemovesAllTheChecks_AndNothingIsLeftToImport()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();

        vm.DeselectAllCommand.Execute(null);

        Assert.All(vm.Accounts, a => Assert.False(a.IsSelected));
        Assert.Equal("To import: 0 transactions", vm.ToImportText);
        Assert.Equal("New: 0 accounts, 0 categories, 0 payees and payers, 0 tags", vm.CreatedText);
        Assert.False(vm.CanImport);
    }

    [Fact]
    public async Task TheChoicesOfTheAccounts_AreKeptBySelectingAndDeselecting()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();
        var main = Row(vm, "Main");
        Assert.Equal("Use existing account \"Main\"", main.SelectedChoice.Text);

        vm.DeselectAllCommand.Execute(null);
        vm.SelectAllCommand.Execute(null);

        Assert.Equal("Use existing account \"Main\"", main.SelectedChoice.Text);
        Assert.Equal("To import: 5 transactions", vm.ToImportText);
    }

    [Fact]
    public async Task TheNotesAboutTransfers_FollowTheSelection()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();
        Row(vm, "Cash").IsSelected = false;
        Assert.True(Row(vm, "Main").HasNote);

        vm.SelectAllCommand.Execute(null);
        Assert.All(vm.Accounts, a => Assert.False(a.HasNote));

        vm.DeselectAllCommand.Execute(null);
        Assert.All(vm.Accounts, a => Assert.False(a.HasNote));
    }

    [Fact]
    public async Task Either_RecalculatesOnce_NotOncePerAccount()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync(f.Steerable);
        var plans = f.Steerable.PlanCalls;

        vm.DeselectAllCommand.Execute(null);
        Assert.Equal(plans + 1, f.Steerable.PlanCalls);

        vm.SelectAllCommand.Execute(null);
        Assert.Equal(plans + 2, f.Steerable.PlanCalls);
    }

    // ── When they are available ─────────────────────────────────────────────────────────

    [Fact]
    public async Task EachButton_IsDisabled_WhenItWouldChangeNothing()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();
        Assert.False(vm.SelectAllCommand.CanExecute(null));    // all are selected
        Assert.True(vm.DeselectAllCommand.CanExecute(null));

        Row(vm, "Cash").IsSelected = false;
        Assert.True(vm.SelectAllCommand.CanExecute(null));
        Assert.True(vm.DeselectAllCommand.CanExecute(null));

        vm.DeselectAllCommand.Execute(null);
        Assert.True(vm.SelectAllCommand.CanExecute(null));
        Assert.False(vm.DeselectAllCommand.CanExecute(null));  // none is selected
    }

    [Fact]
    public async Task TheCommands_TellTheButtonsWhenTheyChange()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();
        var selectAll = 0;
        var deselectAll = 0;
        vm.SelectAllCommand.CanExecuteChanged += (_, _) => selectAll++;
        vm.DeselectAllCommand.CanExecuteChanged += (_, _) => deselectAll++;

        Row(vm, "Cash").IsSelected = false;

        Assert.True(selectAll > 0);
        Assert.True(deselectAll > 0);
    }

    [Fact]
    public async Task TheButtons_AreNotAvailable_OutsideTheChoice()
    {
        using var f = new DebitAndCreditFixture();
        var reading = f.NewViewModel();
        Assert.False(reading.SelectAllCommand.CanExecute(null));
        Assert.False(reading.DeselectAllCommand.CanExecute(null));

        var vm = await f.OpenAsync();
        await vm.ImportCommand.ExecuteAsync(null);   // done
        Assert.False(vm.SelectAllCommand.CanExecute(null));
        Assert.False(vm.DeselectAllCommand.CanExecute(null));
    }

    [Fact]
    public async Task AfterTheImport_SelectAllIsNotAvailable_EvenWhenAnAccountWasNotSelected()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();
        Row(vm, "Swiss").IsSelected = false;   // no transfer to ask about: it is imported at once

        await vm.ImportCommand.ExecuteAsync(null);

        Assert.Equal(DebitAndCreditImportStage.Done, vm.Stage);
        Assert.False(vm.SelectAllCommand.CanExecute(null));
        Assert.False(vm.DeselectAllCommand.CanExecute(null));
    }

    [Fact]
    public async Task TheCommands_TellTheButtonsWhenTheImportStartsAndEnds()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();
        var selectAll = 0;
        var deselectAll = 0;
        vm.SelectAllCommand.CanExecuteChanged += (_, _) => selectAll++;
        vm.DeselectAllCommand.CanExecuteChanged += (_, _) => deselectAll++;

        await vm.ImportCommand.ExecuteAsync(null);

        Assert.True(selectAll > 0);
        Assert.True(deselectAll > 0);
    }

    [Fact]
    public async Task TheCommands_TellTheButtonsWhenTheQuestionOpensAndCloses()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();
        Row(vm, "Cash").IsSelected = false;
        var selectAll = 0;
        var deselectAll = 0;
        vm.SelectAllCommand.CanExecuteChanged += (_, _) => selectAll++;
        vm.DeselectAllCommand.CanExecuteChanged += (_, _) => deselectAll++;

        await vm.ImportCommand.ExecuteAsync(null);   // the question opens
        Assert.Equal((1, 1), (selectAll, deselectAll));

        vm.Prompt!.CancelCommand.Execute(null);      // and closes
        Assert.Equal((2, 2), (selectAll, deselectAll));
    }

    [Fact]
    public async Task TheButtons_AreNotAvailable_WhileTheQuestionAboutTransfersIsOpen()
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();
        Row(vm, "Cash").IsSelected = false;
        Assert.True(vm.SelectAllCommand.CanExecute(null));

        await vm.ImportCommand.ExecuteAsync(null);   // the question is open

        Assert.False(vm.SelectAllCommand.CanExecute(null));
        Assert.False(vm.DeselectAllCommand.CanExecute(null));

        vm.Prompt!.CancelCommand.Execute(null);
        Assert.True(vm.SelectAllCommand.CanExecute(null));
        Assert.True(vm.DeselectAllCommand.CanExecute(null));
    }

    // ── What the window shows ───────────────────────────────────────────────────────────

    private static DebitAndCreditImportView Show(DebitAndCreditImportViewModel vm)
    {
        var view   = new DebitAndCreditImportView { DataContext = vm };
        var window = new Window { Content = view, Width = 1100, Height = 950 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return view;
    }

    private static T Named<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    [Fact]
    public Task TheButtons_AreUnderTheHeadingOfTheList_OnTheLeft() => UiTest.Run(async () =>
    {
        using var f = new DebitAndCreditFixture();
        var view = Show(await f.OpenAsync());

        var heading = Named<TextBlock>(view, "AccountsHeading");
        var select  = Named<Button>(view, "SelectAllButton");
        var deselect = Named<Button>(view, "DeselectAllButton");
        var list    = Named<ItemsControl>(view, "AccountList");

        Assert.Equal("ACCOUNTS", heading.Text);
        Assert.Equal("Select all", select.Content);
        Assert.Equal("Deselect all", deselect.Content);
        Point At(Control c) => c.TranslatePoint(new Point(0, 0), view)!.Value;
        var headingBottom = At(heading).Y + heading.Bounds.Height;
        Assert.True(At(select).Y >= headingBottom - 0.5, "Select all is under the heading");
        Assert.True(At(deselect).Y >= headingBottom - 0.5, "Deselect all is under the heading");
        Assert.InRange(At(select).X, At(heading).X - 1, At(heading).X + 1);   // on the left, in line with the heading
        Assert.True(At(deselect).X > At(select).X, "Deselect all comes after Select all");
        Assert.True(At(list).Y >= At(select).Y + select.Bounds.Height - 0.5, "the list is under the buttons");
    });

    [Fact]
    public Task TheButtons_DoWhatTheyAreCalled_AndFollowTheSelectionInTheWindow() => UiTest.Run(async () =>
    {
        using var f = new DebitAndCreditFixture();
        var vm   = await f.OpenAsync();
        var view = Show(vm);
        var select   = Named<Button>(view, "SelectAllButton");
        var deselect = Named<Button>(view, "DeselectAllButton");
        var boxes    = Named<ItemsControl>(view, "AccountList").GetVisualDescendants().OfType<CheckBox>().ToList();
        Assert.False(select.IsEffectivelyEnabled);
        Assert.True(deselect.IsEffectivelyEnabled);

        deselect.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.All(boxes, b => Assert.False(b.IsChecked));
        Assert.True(select.IsEffectivelyEnabled);
        Assert.False(deselect.IsEffectivelyEnabled);

        select.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.All(boxes, b => Assert.True(b.IsChecked));
        Assert.False(select.IsEffectivelyEnabled);
        Assert.True(deselect.IsEffectivelyEnabled);
    });

    [Fact]
    public Task TheButtons_AreNotShownOutsideTheChoice() => UiTest.Run(async () =>
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();
        await vm.ImportCommand.ExecuteAsync(null);

        var view = Show(vm);

        Assert.DoesNotContain(view.GetVisualDescendants().OfType<Button>(), b => b.Name is "SelectAllButton" or "DeselectAllButton" && b.IsEffectivelyVisible);
    });

    [Fact]
    public Task TheButtonsOfTheList_AreSmallLikeTheButtonOfTheSourceAndTheirTextIsInTheMiddle() => UiTest.Run(async () =>
    {
        using var f = new DebitAndCreditFixture();
        var view = Show(await f.OpenAsync());

        foreach (var name in new[] { "SelectAllButton", "DeselectAllButton" })
        {
            var button = Named<Button>(view, name);
            var text   = button.GetVisualDescendants().OfType<TextBlock>().First();
            var origin = text.TranslatePoint(new Point(0, 0), button)!.Value;
            var drawn  = new Rect(origin, text.DesiredSize);
            Assert.InRange(drawn.Center.Y - button.Bounds.Height / 2, -1, 1);
            Assert.InRange(drawn.Center.X - button.Bounds.Width / 2, -1, 1);
            Assert.Equal(Named<Button>(view, "ChooseButton").Height, button.Height);
        }
    });
}
