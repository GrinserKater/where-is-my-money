using System.Globalization;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Desktop.ViewModels.Reports;
using WhereIsMyMoney.Desktop.Views.Reports;

namespace WhereIsMyMoney.Desktop.Tests.Reports;

/// <summary>The report "Gain · By payer" as the user sees it (#94).</summary>
public class GainByPayerViewTests
{
    private sealed record Shown(GainByPayerView View, GainByPayerViewModel Vm)
    {
        public T Find<T>(string name) where T : Control => View.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

        public List<T> All<T>(string cssClass) where T : Control =>
            View.GetVisualDescendants().OfType<T>().Where(c => c.Classes.Contains(cssClass)).ToList();

        public bool Visible(string name) =>
            View.GetVisualDescendants().OfType<Control>().Where(c => c.Name == name).Any(c => c.IsEffectivelyVisible);

        public string[] Texts(string cssClass) => All<TextBlock>(cssClass).Select(t => t.Text ?? "").ToArray();
    }

    private static async Task<Shown> ShowAsync(IReportAgent? agent = null)
    {
        agent ??= new FakeReportAgent { Spending = [DrainByPlaceViewModelTests.Eur(), DrainByPlaceViewModelTests.Chf()] };
        var vm     = new GainByPayerViewModel(agent);
        var view   = new GainByPayerView { DataContext = vm };
        var window = new Window { Content = view, Width = 900, Height = 700 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        await vm.LoadAsync();
        Dispatcher.UIThread.RunJobs();
        return new Shown(view, vm);
    }

    private static string Money(decimal amount) => amount.ToString("N2", CultureInfo.CurrentCulture);

    [Fact]
    public Task TheReportHasATitle_AndNoCheckboxOfSubcategories() => UiTest.Run(async () =>
    {
        var s = await ShowAsync();

        Assert.Equal("Gain · By payer", s.Find<TextBlock>("ReportsTitle").Text);
        Assert.Empty(s.View.GetVisualDescendants().OfType<CheckBox>());
    });

    [Fact]
    public Task EachCurrencyHasItsOwnTile_WithThePayersTheirAmountsAndBars() => UiTest.Run(async () =>
    {
        var s = await ShowAsync();

        Assert.Equal(["EUR", "CHF"], s.Texts("currencyCode"));
        Assert.Equal([Money(1500m), Money(40m)], s.Texts("currencyTotal"));
        Assert.Equal(2, s.All<Border>("currencyTile").Count);
        Assert.Equal(["Lidl", "No payee", "Migros"], s.Texts("tileRowName"));
        Assert.Equal([Money(1000m), Money(500m), Money(40m)], s.Texts("tileRowAmount"));
        Assert.Equal(3, s.All<ProgressBar>("tileRowBar").Count);
    });

    [Fact]
    public Task TheBarsAreGreen_AsInTheOtherReportsOfGain() => UiTest.Run(async () =>
    {
        var s = await ShowAsync();

        var bars = s.All<ProgressBar>("tileRowBar");
        Assert.NotEmpty(bars);
        Assert.All(bars, b => Assert.Equal(Color.Parse("#6FCF97"), Assert.IsAssignableFrom<ISolidColorBrush>(b.Foreground).Color));
    });

    [Fact]
    public Task WithoutIncome_TheReportSaysSo() => UiTest.Run(async () =>
    {
        var s = await ShowAsync(new FakeReportAgent());

        Assert.True(s.Visible("EmptyReportText"));
        Assert.Equal("No income in this period.", s.Find<TextBlock>("EmptyReportText").Text);
        Assert.False(s.Visible("ReportErrorText"));
    });

    [Fact]
    public Task AFailureShowsItsMessage() => UiTest.Run(async () =>
    {
        var s = await ShowAsync(new FakeReportAgent { Fail = true });

        Assert.True(s.Visible("ReportErrorText"));
        Assert.Equal("Failed to load the report. Please try again.", s.Find<TextBlock>("ReportErrorText").Text);
        Assert.False(s.Visible("EmptyReportText"));
    });
}
