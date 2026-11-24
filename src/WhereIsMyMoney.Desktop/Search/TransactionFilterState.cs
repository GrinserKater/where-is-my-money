namespace WhereIsMyMoney.Desktop.Search;

/// <summary>
/// The search, the filters and the state of the filter panel of a transaction list, carried over to the list of another account
/// (the lists are separate view models).
/// </summary>
public sealed record TransactionFilterState(
    string    SearchText,
    bool      Income,
    bool      Expense,
    bool      Transfer,
    bool      BalanceAdjustment,
    DateTime? FromDate,
    bool      FromHasTime,
    int       FromHour,
    int       FromMinute,
    DateTime? ToDate,
    bool      ToHasTime,
    int       ToHour,
    int       ToMinute,
    bool      IsFilterPanelOpen);
