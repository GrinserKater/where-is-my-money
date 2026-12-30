using CommunityToolkit.Mvvm.ComponentModel;

namespace WhereIsMyMoney.Desktop.ViewModels.Reports;

/// <summary>What the reports by category have in common: the checkbox that groups the subcategories.</summary>
public abstract partial class CategoryReportViewModelBase(ReportPeriodSelection? period, ReportFilters? filters, ReportDisplay? display) : CurrencyReportViewModelBase(period, filters, display)
{
    /// <summary>Counts the amounts of a subcategory in its category of the top level; the report is read again when it changes.</summary>
    [ObservableProperty]
    public partial bool GroupSubcategories { get; set; }

    protected override ReportRowKind RowKind => ReportRowKind.Category;

    protected override bool RowsGrouped => GroupSubcategories;

    partial void OnGroupSubcategoriesChanged(bool value) => ReloadTask = LoadAsync();
}
