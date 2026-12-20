using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WhereIsMyMoney.Core.Reports;

namespace WhereIsMyMoney.Desktop.ViewModels.Reports;

/// <summary>
/// The period that the reports count: one choice for all of them, so that it stays when another report is opened. It is the preset
/// that the user chose, or the range of days that they typed; a range that starts after it ends is reported and is not applied.
/// </summary>
public sealed partial class ReportPeriodSelection : ObservableObject
{
    private const string BackwardsRangeMessage = "The start date is after the end date.";

    private readonly TimeProvider _time;

    private ReportPeriod _period = ReportPeriod.ThisMonth;
    private string       _description = string.Empty;
    private bool         _isAllTime;
    private string?      _error;

    public ReportPeriodSelection(TimeProvider? time = null)
    {
        _time = time ?? TimeProvider.System;
        Describe();
    }

    /// <summary>The period that the reports count has changed (not when a range is typed that cannot be applied).</summary>
    public event EventHandler? PeriodChanged;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCustom))]
    public partial ReportPeriodKind Kind { get; set; } = ReportPeriodKind.ThisMonth;

    /// <summary>The first day of the custom range; empty is no limit. Counts only while the range is the chosen period.</summary>
    [ObservableProperty]
    public partial DateTime? From { get; set; }

    /// <summary>The last day of the custom range; empty is no limit. Counts only while the range is the chosen period.</summary>
    [ObservableProperty]
    public partial DateTime? To { get; set; }

    public bool IsCustom => Kind == ReportPeriodKind.Custom;

    /// <summary>The period that the reports count now.</summary>
    public ReportPeriod Period
    {
        get => _period;
        private set => SetProperty(ref _period, value);
    }

    /// <summary>The days that the reports count, as the user reads them ("20 Sep 2026 – 20 Dec 2026", "All time").</summary>
    public string Description
    {
        get => _description;
        private set => SetProperty(ref _description, value);
    }

    /// <summary>The period has no limit, so the reports have no period to speak of.</summary>
    public bool IsAllTime
    {
        get => _isAllTime;
        private set => SetProperty(ref _isAllTime, value);
    }

    /// <summary>Why the custom range is not applied; null when it is.</summary>
    public string? Error
    {
        get => _error;
        private set => SetProperty(ref _error, value);
    }

    [RelayCommand]
    private void Select(ReportPeriodKind kind) => Kind = kind;

    partial void OnKindChanged(ReportPeriodKind value) => Apply();

    partial void OnFromChanged(DateTime? value) => Apply();

    partial void OnToChanged(DateTime? value) => Apply();

    private void Apply()
    {
        var chosen = Kind switch
        {
            ReportPeriodKind.ThisMonth   => ReportPeriod.ThisMonth,
            ReportPeriodKind.LastMonth   => ReportPeriod.LastMonth,
            ReportPeriodKind.Last3Months => ReportPeriod.Last3Months,
            ReportPeriodKind.ThisYear    => ReportPeriod.ThisYear,
            ReportPeriodKind.AllTime     => ReportPeriod.AllTime,
            _                            => ReportPeriod.Custom(DayOf(From), DayOf(To)),
        };

        if (!chosen.IsValid)
        {
            Error = BackwardsRangeMessage;
            return;
        }

        Error = null;
        if (chosen == Period)
            return;

        Period = chosen;
        Describe();
        PeriodChanged?.Invoke(this, EventArgs.Empty);
    }

    private static DateOnly? DayOf(DateTime? date) => date is { } value ? DateOnly.FromDateTime(value) : null;

    private void Describe()
    {
        var days = Period.Resolve(DateOnly.FromDateTime(_time.GetLocalNow().DateTime));

        IsAllTime   = days is { From: null, To: null };
        Description = days switch
        {
            { From: null, To: null }                   => "All time",
            { From: { } from, To: null }               => $"From {FormatDay(from)}",
            { From: null, To: { } to }                 => $"Until {FormatDay(to)}",
            { From: { } from, To: { } to } when from == to => FormatDay(from),
            _                                          => $"{FormatDay(days.From!.Value)} – {FormatDay(days.To!.Value)}",
        };
    }

    /// <summary>A day as the reports show it ("5 Mar 2026").</summary>
    public static string FormatDay(DateOnly day) => day.ToString("d MMM yyyy", CultureInfo.CurrentCulture);
}
