using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>
/// The look of the window of the import from Debit&amp;Credit: the text of every button lies in the middle of the button. A button has
/// to say so: "Center" as the content alignment (the default of a content control is "Stretch", which leaves the text at the top).
/// </summary>
public class DebitAndCreditImportLayoutTests
{
    private static DebitAndCreditImportView Show(DebitAndCreditImportViewModel vm)
    {
        var view   = new DebitAndCreditImportView { DataContext = vm };
        var window = new Window { Content = view, Width = 1100, Height = 950 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return view;
    }

    /// <summary>Every visible button with a text, and how far the text lies from the middle of the button, horizontally and vertically.</summary>
    private static List<(string Name, double Across, double Down)> TextOffsets(Control root) =>
        root.GetVisualDescendants().OfType<Button>()
            .Where(b => b.IsEffectivelyVisible && b.Name?.StartsWith("PART_") != true)   // not the parts inside the templates of the controls (the date picker)
            .Select(b => (Button: b, Text: b.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => !string.IsNullOrEmpty(t.Text))))
            .Where(x => x.Text is not null)
            .Select(x =>
            {
                // Where the text is drawn: the box of the text block, as high as the text itself (a text block that is stretched
                // taller keeps its text at its top).
                var block  = x.Text!;
                var origin = block.TranslatePoint(new Point(0, 0), x.Button)!.Value;
                var text   = new Rect(origin, block.DesiredSize);
                return (x.Button.Name ?? "(no name)",
                        text.Center.X - x.Button.Bounds.Width / 2,
                        text.Center.Y - x.Button.Bounds.Height / 2);
            })
            .ToList();

    private static void AssertCentered(Control view)
    {
        var offsets = TextOffsets(view);
        Assert.NotEmpty(offsets);
        foreach (var (name, across, down) in offsets)
        {
            Assert.True(Math.Abs(across) <= 1, $"the text of {name} is {across:0.0} px from the middle across");
            Assert.True(Math.Abs(down) <= 1, $"the text of {name} is {down:0.0} px from the middle down");
        }
    }

    [Fact]
    public Task WhileReading_TheTextOfTheButtonsIsInTheMiddle() => UiTest.Run(() =>
    {
        using var f = new DebitAndCreditFixture();

        AssertCentered(Show(f.NewViewModel()));
        return Task.CompletedTask;
    });

    [Fact]
    public Task WhenTheReadingFailed_TheTextOfTheButtonsIsInTheMiddle() => UiTest.Run(async () =>
    {
        using var f = new DebitAndCreditFixture();
        var vm = f.NewViewModel();
        await vm.LoadAsync();

        AssertCentered(Show(vm));
    });

    [Fact]
    public Task WhileChoosing_TheTextOfTheButtonsIsInTheMiddle() => UiTest.Run(async () =>
    {
        using var f = new DebitAndCreditFixture();

        var view = Show(await f.OpenAsync());

        AssertCentered(view);
        Assert.Contains(TextOffsets(view), o => o.Name == "ChooseButton");   // the button of the screenshot is among those checked
    });

    [Fact]
    public Task WhenTheQuestionAboutTransfersIsOpen_TheTextOfItsButtonsIsInTheMiddle() => UiTest.Run(async () =>
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();
        vm.Accounts.Single(a => a.Name == "Cash").IsSelected = false;
        await vm.ImportCommand.ExecuteAsync(null);

        var view = Show(vm);

        AssertCentered(view);
        Assert.Contains(TextOffsets(view), o => o.Name == "AddSelectedButton");
    });

    [Fact]
    public Task AfterTheImport_TheTextOfTheButtonsIsInTheMiddle() => UiTest.Run(async () =>
    {
        using var f = new DebitAndCreditFixture();
        var vm = await f.OpenAsync();
        await vm.ImportCommand.ExecuteAsync(null);

        var view = Show(vm);

        AssertCentered(view);
        Assert.Contains(TextOffsets(view), o => o.Name == "ShowLogButton");
    });
}
