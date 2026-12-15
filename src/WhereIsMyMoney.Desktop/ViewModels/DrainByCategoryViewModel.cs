using CommunityToolkit.Mvvm.ComponentModel;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Desktop.ViewModels;

/// <summary>The report "Drain · By category": the spending by category.</summary>
public partial class DrainByCategoryViewModel(IReportAgent reportAgent) : SpendingReportViewModel
{
    public override string Title => "Drain · By category";

    /// <summary>Counts the spending of a subcategory in its category of the top level; the report is read again when it changes.</summary>
    [ObservableProperty]
    public partial bool GroupSubcategories { get; set; }

    /// <summary>The reload that the checkbox started (to wait for it).</summary>
    public Task ReloadTask { get; private set; } = Task.CompletedTask;

    partial void OnGroupSubcategoriesChanged(bool value) => ReloadTask = LoadAsync();

    protected override Task<Result<IReadOnlyList<CurrencySpending>>> FetchAsync() =>
        reportAgent.FetchSpendingByCategoryAsync(GroupSubcategories);
}
